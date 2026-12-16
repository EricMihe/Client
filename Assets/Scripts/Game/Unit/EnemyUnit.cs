using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 敌方单位
    /// 与我方单位类似但只有释放技能的能力，
    /// 每回合只释放一次技能，没有能量和法力值机制，行动由AI自动驱动（两层加权决策）：
    /// 每回合开始时从统一技能池按概率权重抽取本回合要使用的技能
    /// （第一层：先由决策表按当前战场形势调整各候选行动的抽取权重），
    /// 并立刻依据此时的战场情况权重随机锁定作用对象（第二层：单体行动再由决策表调整各候选目标的选取权重），
    /// 得到意图可供UI提前展示；
    /// 若锁定的行动届时落空（无法执行/目标丢失），则在已确定的技能下
    /// 回退为依据当前战场重新加权评估目标并使出
    /// </summary>
    public class EnemyUnit : BattleUnit
    {
        public override E_Camp Camp => E_Camp.Enemy;

        /// <summary>
        /// 本回合的行动意图（回合开始时从技能池抽中的行动）
        /// UI展示与正式行动都以它为准；为空表示本回合无行动（无可用技能）
        /// </summary>
        public ActionConfig Intent { get; private set; }

        /// <summary>
        /// 意图的锁定作用对象（回合开始时依据当时战场情况权重随机选定）
        /// 行动时优先对这些对象使出（已阵亡的会被过滤）；
        /// 落空时由战斗流程回退为按当前战场重新加权选取
        /// </summary>
        public List<BattleUnit> IntentTargets { get; } = new List<BattleUnit>();

        public EnemyUnit(UnitConfig config) : base(config) { }

        /// <summary>
        /// 从统一技能池按概率权重随机抽取本回合要释放的技能，
        /// 并立刻依据此刻的战场情况定型具体行动：
        /// 收集基础权重 → 第一层决策按战场形势调整权重 → 加权随机抽一个
        /// → 权重随机锁定作用对象并记录
        /// </summary>
        /// <param name="field">当前战场（锁定作用对象需要）</param>
        public void DrawIntent(BattleField field)
        {
            Intent = null;
            IntentTargets.Clear();

            List<SkillPoolEntry> pool = Config.GetEnemyPool();
            if (pool == null || pool.Count == 0)
            {
                Debug.LogWarning($"[AI] 敌方单位 {Name} 未配置技能池 本回合无行动");
                return;
            }

            //收集各条目的抽取权重（可被条目权重覆盖）
            List<ActionConfig> actions = new List<ActionConfig>();
            List<float> weights = new List<float>();
            for (int i = 0; i < pool.Count; ++i)
            {
                ActionConfig action = TBConfigMgr.Instance.GetAction(pool[i].actionId);
                if (action == null)
                    continue;
                actions.Add(action);
                weights.Add(pool[i].weightOverride > 0f ? pool[i].weightOverride : action.drawWeight);
            }

            //技能池为空或全部条目查无行动配置时 本回合无行动
            if (actions.Count == 0)
            {
                Debug.LogWarning($"[AI] 敌方单位 {Name} 技能池中没有可用的技能 本回合无行动");
                return;
            }

            //第一层决策：按当前战场形势调整各候选行动的抽取权重
            //（如本单位配了“残血数量”决策 且场上残血目标已达数量要求 则范围技能的权重被覆盖为配置值）
            DrawWeightSelector.ApplyModifiers(field, this, actions, weights);

            int hitIndex = RandomEx.WeightedIndex(weights);
            if (hitIndex < 0)
                return;

            Intent = actions[hitIndex];

            //依据此刻的战场情况锁定作用对象（单体按权重随机选一个 自身/群体记录全部候选）
            //单体的权重随机中会应用第二层决策（如“残血单位”决策让最残血的候选更容易被选中）
            List<BattleUnit> candidates = TargetSelector.GetCandidates(field, this, Intent);
            switch (Intent.targetType)
            {
                case E_TargetType.Self:
                case E_TargetType.AllyAll:
                case E_TargetType.EnemyAll:
                    IntentTargets.AddRange(candidates);
                    break;
                default:
                    BattleUnit target = TargetSelector.PickWeighted(Intent, this, candidates);
                    if (target != null)
                        IntentTargets.Add(target);
                    break;
            }

            //抽取时无合法目标也保留意图 行动时会回退为按当时战场重新评估
            string targetNames = "";
            for (int i = 0; i < IntentTargets.Count; ++i)
                targetNames += (i > 0 ? "、" : "") + IntentTargets[i].Name;
            Debug.Log($"[AI] {Name} 本回合意图：{Intent.name}" +
                      (IntentTargets.Count > 0 ? $" → {targetNames}" : "（当前无合法目标）"));
        }

        /// <summary>
        /// 清除意图与锁定的作用对象（行动结束后调用）
        /// </summary>
        public void ClearIntent()
        {
            Intent = null;
            IntentTargets.Clear();
        }

        /// <summary>
        /// 多条生命的敌人被打空一条生命时：
        /// 若本回合还没把行动使出（意图仍在），该次行动直接取消；
        /// 已经使出过行动的（意图已清空）则不受影响
        /// </summary>
        protected override void OnLifeDepleted()
        {
            //意图还在说明本回合尚未行动
            bool actionPending = Intent != null;
            base.OnLifeDepleted();

            if (!actionPending || !IsWaitingRevive)
                return;

            string log = $"{Name} 本回合的行动[{Intent.name}]因失去一条生命而取消";
            Debug.Log($"[AI] {log}");
            BattleLog.Add(log);
            ClearIntent();
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 战场（场上单位管理）
    /// 提供敌我双方单位列表与各种单位查询
    /// </summary>
    public class BattleField
    {
        /// <summary>我方参战单位（最多三个）</summary>
        public List<PlayerUnit> PlayerUnits { get; private set; } = new List<PlayerUnit>();

        /// <summary>敌方参战单位（最多三个）</summary>
        public List<EnemyUnit> EnemyUnits { get; private set; } = new List<EnemyUnit>();

        /// <summary>
        /// 布置双方单位入场
        /// </summary>
        public void Setup(List<PlayerUnit> players, List<EnemyUnit> enemies)
        {
            PlayerUnits.Clear();
            EnemyUnits.Clear();
            PlayerUnits.AddRange(players);
            EnemyUnits.AddRange(enemies);
        }

        #region 单位查询

        /// <summary>
        /// 获取指定阵营的所有存活单位
        /// </summary>
        public List<BattleUnit> GetAliveUnits(E_Camp camp)
        {
            List<BattleUnit> result = new List<BattleUnit>();
            if (camp == E_Camp.Player)
            {
                for (int i = 0; i < PlayerUnits.Count; ++i)
                    if (PlayerUnits[i].IsAlive) result.Add(PlayerUnits[i]);
            }
            else
            {
                for (int i = 0; i < EnemyUnits.Count; ++i)
                    if (EnemyUnits[i].IsAlive) result.Add(EnemyUnits[i]);
            }
            return result;
        }

        /// <summary>
        /// 获取全部存活单位（用于速度排序出手）
        /// </summary>
        public List<BattleUnit> GetAllAliveUnits()
        {
            List<BattleUnit> result = GetAliveUnits(E_Camp.Player);
            result.AddRange(GetAliveUnits(E_Camp.Enemy));
            return result;
        }

        /// <summary>
        /// 获取场上全部单位（含已阵亡与待复活的 用于回合开始结算复活等场景）
        /// </summary>
        public List<BattleUnit> GetAllUnits()
        {
            List<BattleUnit> result = new List<BattleUnit>();
            result.AddRange(PlayerUnits);
            result.AddRange(EnemyUnits);
            return result;
        }

        /// <summary>
        /// 指定阵营是否全灭
        /// 待复活的单位（多条生命被打空一条）下回合还会满血回来 不算被消灭
        /// </summary>
        public bool IsCampWiped(E_Camp camp)
        {
            if (camp == E_Camp.Player)
            {
                for (int i = 0; i < PlayerUnits.Count; ++i)
                    if (PlayerUnits[i].IsInBattle) return false;
            }
            else
            {
                for (int i = 0; i < EnemyUnits.Count; ++i)
                    if (EnemyUnits[i].IsInBattle) return false;
            }
            return true;
        }

        #endregion
    }

    /// <summary>
    /// 目标权重修改器接口（AI第二层决策：已确定要使出的行动下 决定打谁）
    /// 用于在AI权重随机选取目标时修改各候选目标的基础权重
    /// （如内置的 LowHpUnitDecision：技能释放时查找场上候选各单位血量，血量低的权重更高）
    /// 扩展点：后续可实现多种修改基础权重的机制并注册进 TargetSelector
    /// </summary>
    public interface ITargetWeightModifier
    {
        /// <summary>
        /// 修改候选目标权重
        /// </summary>
        /// <param name="action">正在使用的行动</param>
        /// <param name="caster">施放者</param>
        /// <param name="candidates">候选目标列表</param>
        /// <param name="weights">与候选目标一一对应的权重列表（就地修改）</param>
        void ModifyWeights(ActionConfig action, BattleUnit caster, List<BattleUnit> candidates, List<float> weights);
    }

    /// <summary>
    /// 目标选择器
    /// 根据行动配置的作用对象类型筛选合法目标；
    /// AI的单体目标按基础等权重 + 权重修改器随机选取（即AI的第二层决策），
    /// 无加成情况下每个合法候选单位被选中概率均等
    /// </summary>
    public static class TargetSelector
    {
        //已注册的权重修改器（内置第二层决策 具体是否生效由各敌方单位自己的决策表决定）
        private static List<ITargetWeightModifier> weightModifiers = new List<ITargetWeightModifier>
        {
            new LowHpUnitDecision(),
            new LowSpeedUnitDecision(),
        };

        /// <summary>
        /// 注册一个目标权重修改器（扩展接口）
        /// </summary>
        public static void RegisterWeightModifier(ITargetWeightModifier modifier)
        {
            if (modifier != null && !weightModifiers.Contains(modifier))
                weightModifiers.Add(modifier);
        }

        /// <summary>
        /// 获取行动的全部合法候选目标（已按作用对象类型过滤）
        /// </summary>
        public static List<BattleUnit> GetCandidates(BattleField field, BattleUnit caster, ActionConfig action)
        {
            return GetCandidates(field, caster, action.targetType);
        }

        /// <summary>
        /// 获取指定作用对象类型（AI决策中即行动标签）的全部合法候选目标
        /// AI决策评估战场时也用它取标签所指向的单位 保证与实际作用对象的认定一致 故对外公开
        /// </summary>
        public static List<BattleUnit> GetCandidates(BattleField field, BattleUnit caster, E_TargetType targetType)
        {
            List<BattleUnit> candidates = new List<BattleUnit>();
            //敌我关系以施放者阵营为基准
            E_Camp allyCamp = caster.Camp;
            E_Camp enemyCamp = allyCamp == E_Camp.Player ? E_Camp.Enemy : E_Camp.Player;

            switch (targetType)
            {
                case E_TargetType.Self:
                    candidates.Add(caster);
                    break;
                case E_TargetType.AllySingle:
                case E_TargetType.AllyAll:
                    candidates.AddRange(field.GetAliveUnits(allyCamp));
                    break;
                case E_TargetType.AllyOtherSingle:
                    foreach (BattleUnit unit in field.GetAliveUnits(allyCamp))
                        if (unit != caster) candidates.Add(unit);
                    break;
                case E_TargetType.EnemySingle:
                case E_TargetType.EnemyAll:
                    candidates.AddRange(field.GetAliveUnits(enemyCamp));
                    break;
            }

            return candidates;
        }

        /// <summary>
        /// 从候选目标中按权重随机选取一个（AI用）
        /// 基础权重均等，之后由已注册的权重修改器（AI第二层决策）逐个调整
        /// </summary>
        public static BattleUnit PickWeighted(ActionConfig action, BattleUnit caster, List<BattleUnit> candidates)
        {
            if (candidates == null || candidates.Count == 0)
                return null;

            //基础权重：所有候选等权
            List<float> weights = new List<float>();
            for (int i = 0; i < candidates.Count; ++i)
                weights.Add(1f);

            //应用权重修改器（如内置的“残血单位”决策：让最残血的候选更容易被选中）
            for (int i = 0; i < weightModifiers.Count; ++i)
                weightModifiers[i].ModifyWeights(action, caster, candidates, weights);

            int hitIndex = RandomEx.WeightedIndex(weights);
            return hitIndex >= 0 ? candidates[hitIndex] : null;
        }
    }
}

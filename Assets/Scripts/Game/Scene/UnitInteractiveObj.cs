using UnityEngine;
using UnityEngine.Events;

namespace TBGame
{
    /// <summary>
    /// 单位交互物（type=Unit）：我方单位、敌方单位与中立单位（宝箱/路标/全体效果）
    /// 三种子类型的交互门控完全不同 故重写 CanInteractNow（基类默认的场景交互门在这里不适用）：
    ///   我方/敌方单位 —— 必须在战斗状态且处于行动预释放期间才可点击 且当前行动的作用对象类型要匹配本单位阵营，
    ///                     点击即把绑定的战斗单位交给 ActionPanel.ConfirmPreCast 确认行动目标；
    ///                     群体行动点任意一个同阵营单位即代表全体释放（群体结算忽略传入的具体目标
    ///                     直接把全部合法候选作为作用对象 见 ActionExecutor.ResolveTargets）
    ///   中立单位 —— 必须在非战斗状态下才可点击（战斗中不可交互）具体行为由 neutralKind 决定
    ///                     宝箱开箱掉落/路标展示说明/全体效果恢复我方全体生命或法力 统一由 InteractiveObjMgr 执行
    ///
    /// consumeOnInteract（交互完是否消失）只对中立单位这一支生效：我方/敌方单位是战斗单位的表现体
    /// 存活与移除由战斗系统按阵亡规则处置 “被选为行动目标”不是消耗它的理由 故那一支刻意不调 FinishInteract
    /// </summary>
    public class UnitInteractiveObj : InteractiveObj
    {
        /// <summary>
        /// 本交互物代表的战斗单位（我方/敌方单位用 由生成单位表现体的一侧绑定）
        /// 中立单位不需要绑定；未绑定时点击我方/敌方单位只给一条日志不做任何事
        /// （本轮不做场景表现 单位表现体与这里的绑定留下一轮接入）
        /// </summary>
        public BattleUnit BoundUnit { get; set; }

        //门控：按单位子类型走两套完全不同的准入规则
        protected override bool CanInteractNow()
        {
            if (RuntimeAction != null) return !SceneInputGate.IsInBattle && SceneInputGate.CanInteractScene;
            if (BoundUnit != null)
                return BoundUnit.IsAlive && SceneInputGate.CanInteractUnit && TargetTypeMatches(ActionPanel.PreCastTargetType,
                    BoundUnit is EnemyUnit ? E_InteractiveUnitKind.Enemy : E_InteractiveUnitKind.Ally);
            InteractiveObjConfig config = Config;
            if (config == null)
                return false;
            if (config.unitKind == E_InteractiveUnitKind.Neutral)
            {
                //中立单位只在非战斗状态下可交互 对话演出中与指针在UI上时同样不响应
                if (SceneInputGate.IsInBattle)
                    return false;
                return SceneInputGate.CanInteractScene;
            }
            //我方/敌方单位只在行动预释放期间可点击（该门已含战斗状态、对话演出与UI覆盖判定）
            if (!SceneInputGate.CanInteractUnit)
                return false;
            //还要求当前预释放行动的作用对象类型允许点这一类单位（否则点击会被结算忽略或误选随机目标）
            return TargetTypeMatches(ActionPanel.PreCastTargetType, config.unitKind);
        }

        //当前预释放行动的作用对象类型是否允许点这一类单位（不匹配即视为“非法单位” 点击不做任何处理）
        private bool TargetTypeMatches(E_TargetType targetType, E_InteractiveUnitKind unitKind)
        {
            //敌方单位：只有作用对象含敌方的行动能点（单体或全体敌方）
            if (unitKind == E_InteractiveUnitKind.Enemy)
                return targetType == E_TargetType.EnemySingle || targetType == E_TargetType.EnemyAll;
            //以下均为我方单位
            switch (targetType)
            {
                //只作用于自己：只能点当前正在行动的那个单位
                case E_TargetType.Self:
                    return BoundUnit != null && BoundUnit == BattleMgr.Instance.ActingUnit;
                //“我方除自己以外”：不能点当前正在行动的那个单位
                case E_TargetType.AllyOtherSingle:
                    return BoundUnit != null && BoundUnit != BattleMgr.Instance.ActingUnit;
                //我方单体/我方全体：任意我方单位都可点（全体点任意一个即代表全体释放）
                case E_TargetType.AllySingle:
                case E_TargetType.AllyAll:
                    return true;
                //敌方类作用对象不能点我方单位
                default:
                    return false;
            }
        }

        protected override void OnInteract()
        {
            InteractiveObjConfig config = Config;
            if (BoundUnit == null && config == null)
                return;
            if (BoundUnit == null && config.unitKind == E_InteractiveUnitKind.Neutral)
            {
                //宝箱要收尾、全体效果要锁交互 故传本对象而不只传配置（成功路径的收尾统一由 InteractiveObjMgr 调 FinishInteract）
                InteractiveObjMgr.Instance.UseNeutralUnit(this);
                return;
            }
            if (BoundUnit == null)
            {
                Debug.LogWarning($"[交互物] 单位交互物[{config.id}]未绑定战斗单位 无法确认行动目标（绑定由单位表现体生成侧完成）");
                return;
            }
            if (!BoundUnit.IsAlive)
            {
                Debug.Log($"[交互物] [{BoundUnit.Name}]已阵亡 不能作为行动目标");
                return;
            }
            //行动面板是UGUI面板 取实例统一走UIMgr（预释放期间它必然已加载并激活）
            UIMgr.Instance.GetPanel<ActionPanel>((UnityAction<ActionPanel>)(panel =>
            {
                if (panel != null)
                    panel.ConfirmPreCast(BoundUnit);
            }));
        }
    }
}

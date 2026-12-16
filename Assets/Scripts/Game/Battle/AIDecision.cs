using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 抽取权重修改器接口（AI第一层决策：决定这回合抽出哪个技能）
    /// 用于敌方AI在回合开始按权重抽取意图技能之前，先评估当前战场形势再修改各候选行动的抽取权重
    /// （如内置的 LowHpCountDecision：场上残血的我方单位达到两个时，让作用对象为“我方全体”的范围技能更容易被抽中）
    /// 扩展点：后续可实现多种战场评估决策并注册进 DrawWeightSelector
    /// </summary>
    public interface IDrawWeightModifier
    {
        /// <summary>
        /// 修改候选行动的抽取权重
        /// </summary>
        /// <param name="field">当前战场（评估形势需要）</param>
        /// <param name="caster">正在抽取意图的敌方单位（决策表挂在它的配置上）</param>
        /// <param name="actions">候选行动列表</param>
        /// <param name="weights">与候选行动一一对应的权重列表（就地修改）</param>
        void ModifyWeights(BattleField field, EnemyUnit caster, List<ActionConfig> actions, List<float> weights);
    }

    /// <summary>
    /// 抽取权重选择器（AI第一层决策的加工入口）
    /// 敌方AI抽取意图技能时：基础权重（技能池的 weightOverride / 行动的 drawWeight）
    /// 先经已注册的修改器逐个调整，再交给加权随机抽取
    /// </summary>
    public static class DrawWeightSelector
    {
        //已注册的抽取权重修改器（内置第一层决策 具体是否生效由各敌方单位自己的决策表决定）
        private static List<IDrawWeightModifier> weightModifiers = new List<IDrawWeightModifier>
        {
            new LowHpCountDecision(),
            new SelfLowHpDecision(),
            new AllyAliveCountDecision(),
        };

        /// <summary>
        /// 注册一个抽取权重修改器（扩展接口）
        /// </summary>
        public static void RegisterWeightModifier(IDrawWeightModifier modifier)
        {
            if (modifier != null && !weightModifiers.Contains(modifier))
                weightModifiers.Add(modifier);
        }

        /// <summary>
        /// 依次应用所有已注册的修改器，就地调整候选行动的抽取权重
        /// </summary>
        public static void ApplyModifiers(BattleField field, EnemyUnit caster, List<ActionConfig> actions, List<float> weights)
        {
            if (field == null || caster == null || actions == null || weights == null)
                return;
            for (int i = 0; i < weightModifiers.Count; ++i)
                weightModifiers[i].ModifyWeights(field, caster, actions, weights);
        }
    }

    /// <summary>
    /// AI决策通用工具（残血判定、行动标签匹配与展示名 两层决策共用）
    /// </summary>
    public static class AIDecisionUtil
    {
        /// <summary>
        /// 算：单位当前的生命比例（0~1 生命上限为0时按满血处理）
        /// 残血判定统一用比例，使不同血量上限的单位可以共用同一套决策配置
        /// </summary>
        public static float HpRatio(BattleUnit unit)
        {
            if (unit == null)
                return 1f;
            int maxHp = unit.Attributes.MaxHp;
            return maxHp > 0 ? (float)unit.CurrentHp / maxHp : 1f;
        }

        /// <summary>
        /// 查：一条决策是否可参与本层的加权（类型匹配且配了大于0的覆盖值）
        /// </summary>
        public static bool IsUsable(AIDecisionEntry decision, E_AIDecisionType type)
        {
            return decision != null && decision.type == type && decision.weightOverride > 0f;
        }

        /// <summary>
        /// 查：行动标签的展示名（供决策日志与调试面板展示，以施放者为基准）
        /// </summary>
        public static string TagName(E_TargetType tag)
        {
            switch (tag)
            {
                case E_TargetType.Self: return "自身";
                case E_TargetType.AllySingle: return "我方单体";
                case E_TargetType.AllyOtherSingle: return "我方他人单体";
                case E_TargetType.AllyAll: return "我方全体";
                case E_TargetType.EnemySingle: return "敌方单体";
                default: return "敌方全体";
            }
        }
    }

    /// <summary>
    /// “残血数量”决策（AI第一层 抽取技能）
    /// 回合开始抽取意图前评估战场：标签所指向的场上候选中，生命比例低于 lowHpRatio 的数量
    /// 达到 requireCount 时决策命中，把命中该标签的候选行动权重覆盖为配置值
    /// （配大值让范围技能在多人残血时更容易被抽中；配小值则让该类技能更不容易被抽中）
    /// </summary>
    public class LowHpCountDecision : IDrawWeightModifier
    {
        public void ModifyWeights(BattleField field, EnemyUnit caster, List<ActionConfig> actions, List<float> weights)
        {
            List<AIDecisionEntry> decisions = caster.Config.aiDecisions;
            if (decisions == null || decisions.Count == 0)
                return;

            for (int d = 0; d < decisions.Count; ++d)
            {
                AIDecisionEntry decision = decisions[d];
                if (!AIDecisionUtil.IsUsable(decision, E_AIDecisionType.LowHpCount))
                    continue;

                //统计标签所指向的场上候选中有几个残血
                List<BattleUnit> candidates = TargetSelector.GetCandidates(field, caster, decision.targetTag);
                int lowHpCount = 0;
                for (int i = 0; i < candidates.Count; ++i)
                {
                    if (AIDecisionUtil.HpRatio(candidates[i]) < decision.lowHpRatio)
                        ++lowHpCount;
                }
                if (lowHpCount < decision.requireCount)
                    continue;

                //决策命中：把标签匹配的候选行动权重覆盖为配置值（第一层决策共三处 逐个行动直接比对标签）
                int hitCount = 0;
                for (int i = 0; i < actions.Count; ++i)
                {
                    if (actions[i].targetType != decision.targetTag)
                        continue;
                    weights[i] = decision.weightOverride;
                    ++hitCount;
                }
                if (hitCount <= 0)
                    continue;

                string log = $"{caster.Name} 决策[残血数量]命中：场上有{lowHpCount}个目标生命低于{decision.lowHpRatio:P0}，" +
                             $"[{AIDecisionUtil.TagName(decision.targetTag)}]类技能的抽取权重调整为{decision.weightOverride:0.#}";
                Debug.Log($"[AI] {log}");
                BattleLog.Add(log);
            }
        }
    }

    /// <summary>
    /// “自身残血”决策（AI第一层 抽取技能）
    /// 施放者自己的生命比例低于 lowHpRatio 时决策命中，把命中标签的候选行动权重覆盖为配置值
    /// （如残血时更倾向于拼命对单体下狠手；配小值则可做“残血时更不要放某类技能”）
    /// <para>
    /// 只看施放者自身状态：对每个候选目标真假完全一样 无法区分候选 故只能作第一层
    /// </para>
    /// </summary>
    public class SelfLowHpDecision : IDrawWeightModifier
    {
        public void ModifyWeights(BattleField field, EnemyUnit caster, List<ActionConfig> actions, List<float> weights)
        {
            List<AIDecisionEntry> decisions = caster.Config.aiDecisions;
            if (decisions == null || decisions.Count == 0)
                return;

            for (int d = 0; d < decisions.Count; ++d)
            {
                AIDecisionEntry decision = decisions[d];
                if (!AIDecisionUtil.IsUsable(decision, E_AIDecisionType.SelfLowHp))
                    continue;

                //触发条件：施放者自己残血
                float selfRatio = AIDecisionUtil.HpRatio(caster);
                if (selfRatio >= decision.lowHpRatio)
                    continue;

                //决策命中：把标签匹配的候选行动权重覆盖为配置值
                int hitCount = 0;
                for (int i = 0; i < actions.Count; ++i)
                {
                    if (actions[i].targetType != decision.targetTag)
                        continue;
                    weights[i] = decision.weightOverride;
                    ++hitCount;
                }
                if (hitCount <= 0)
                    continue;

                string log = $"{caster.Name} 决策[自身残血]命中：自身生命仅剩{selfRatio:P0}（低于{decision.lowHpRatio:P0}），" +
                             $"[{AIDecisionUtil.TagName(decision.targetTag)}]类技能的抽取权重调整为{decision.weightOverride:0.#}";
                Debug.Log($"[AI] {log}");
                BattleLog.Add(log);
            }
        }
    }

    /// <summary>
    /// “同伴数量”决策（AI第一层 抽取技能）
    /// 施放者一方的存活数量（含自身）不超过 requireCount 时决策命中，
    /// 把命中标签的候选行动权重覆盖为配置值（如孤身一人时背水一战更倾向于范围技能）
    /// <para>看的是场上人数而非某个候选的状态 无法区分候选 故只能作第一层</para>
    /// </summary>
    public class AllyAliveCountDecision : IDrawWeightModifier
    {
        public void ModifyWeights(BattleField field, EnemyUnit caster, List<ActionConfig> actions, List<float> weights)
        {
            List<AIDecisionEntry> decisions = caster.Config.aiDecisions;
            if (decisions == null || decisions.Count == 0)
                return;

            for (int d = 0; d < decisions.Count; ++d)
            {
                AIDecisionEntry decision = decisions[d];
                if (!AIDecisionUtil.IsUsable(decision, E_AIDecisionType.AllyAliveCount))
                    continue;

                //触发条件：施放者一方的存活数（含自身）不超过要求值
                int aliveCount = field.GetAliveUnits(caster.Camp).Count;
                if (aliveCount > decision.requireCount)
                    continue;

                //决策命中：把标签匹配的候选行动权重覆盖为配置值
                int hitCount = 0;
                for (int i = 0; i < actions.Count; ++i)
                {
                    if (actions[i].targetType != decision.targetTag)
                        continue;
                    weights[i] = decision.weightOverride;
                    ++hitCount;
                }
                if (hitCount <= 0)
                    continue;

                string log = $"{caster.Name} 决策[同伴数量]命中：己方仅存活{aliveCount}个（不超过{decision.requireCount}），" +
                             $"[{AIDecisionUtil.TagName(decision.targetTag)}]类技能的抽取权重调整为{decision.weightOverride:0.#}";
                Debug.Log($"[AI] {log}");
                BattleLog.Add(log);
            }
        }
    }

    /// <summary>
    /// “残血单位”决策（AI第二层 选取目标）
    /// 第一层抽出的行动命中标签时（如仍然抽到了单体技能），把候选中生命比例最低者的选取权重覆盖为配置值，
    /// 让AI更倾向于集火收掉残血目标
    /// <para>
    /// 场上总存在一个最残血的候选，故本决策恒命中（无需数量/阈值条件）；
    /// 若多个候选的生命比例并列最低，则一并加权，由加权随机从中任取一个
    /// </para>
    /// </summary>
    public class LowHpUnitDecision : ITargetWeightModifier
    {
        public void ModifyWeights(ActionConfig action, BattleUnit caster, List<BattleUnit> candidates, List<float> weights)
        {
            //决策表挂在敌方单位配置上（我方单位的目标由玩家自己指定 不参与AI决策）
            EnemyUnit enemy = caster as EnemyUnit;
            if (enemy == null || candidates.Count <= 1)
                return;
            List<AIDecisionEntry> decisions = enemy.Config.aiDecisions;
            if (decisions == null || decisions.Count == 0)
                return;

            for (int d = 0; d < decisions.Count; ++d)
            {
                AIDecisionEntry decision = decisions[d];
                if (!AIDecisionUtil.IsUsable(decision, E_AIDecisionType.LowHpUnit))
                    continue;
                //此处的 action 即本次使出的行动 直接比对标签
                if (action.targetType != decision.targetTag)
                    continue;

                //找出最低的生命比例
                float minRatio = float.MaxValue;
                for (int i = 0; i < candidates.Count; ++i)
                {
                    float ratio = AIDecisionUtil.HpRatio(candidates[i]);
                    if (ratio < minRatio)
                        minRatio = ratio;
                }

                //为最残血者加权（并列最低时一并加权 交由加权随机从中任取一个）
                string hitNames = "";
                for (int i = 0; i < candidates.Count; ++i)
                {
                    if (!Mathf.Approximately(AIDecisionUtil.HpRatio(candidates[i]), minRatio))
                        continue;
                    weights[i] = decision.weightOverride;
                    hitNames += (hitNames.Length > 0 ? "、" : "") + candidates[i].Name;
                }

                string log = $"{caster.Name} 决策[残血单位]命中：{hitNames} 生命比例最低（{minRatio:P0}），" +
                             $"其被选为[{action.name}]作用对象的权重调整为{decision.weightOverride:0.#}";
                Debug.Log($"[AI] {log}");
                BattleLog.Add(log);
            }
        }
    }

    /// <summary>
    /// “迟缓单位”决策（AI第二层 选取目标）
    /// 抽出的行动命中标签时，把候选中速度最低者（闪避最差 最容易被命中）的选取权重覆盖为配置值，
    /// 让AI更倾向于打稳稳能命中的迟缓目标
    /// <para>
    /// 场上总存在一个速度最低的候选，故本决策恒命中（无需数量/阈值条件）；
    /// 若多个候选的速度并列最低，则一并加权，由加权随机从中任取一个
    /// </para>
    /// </summary>
    public class LowSpeedUnitDecision : ITargetWeightModifier
    {
        public void ModifyWeights(ActionConfig action, BattleUnit caster, List<BattleUnit> candidates, List<float> weights)
        {
            //决策表挂在敌方单位配置上（我方单位的目标由玩家自己指定 不参与AI决策）
            EnemyUnit enemy = caster as EnemyUnit;
            if (enemy == null || candidates.Count <= 1)
                return;
            List<AIDecisionEntry> decisions = enemy.Config.aiDecisions;
            if (decisions == null || decisions.Count == 0)
                return;

            for (int d = 0; d < decisions.Count; ++d)
            {
                AIDecisionEntry decision = decisions[d];
                if (!AIDecisionUtil.IsUsable(decision, E_AIDecisionType.LowSpeedUnit))
                    continue;
                //此处的 action 即本次使出的行动 直接比对标签
                if (action.targetType != decision.targetTag)
                    continue;

                //找出最低的速度
                int minSpeed = int.MaxValue;
                for (int i = 0; i < candidates.Count; ++i)
                {
                    int speed = candidates[i].Attributes.Speed;
                    if (speed < minSpeed)
                        minSpeed = speed;
                }

                //为最迟缓者加权（并列最低时一并加权 交由加权随机从中任取一个）
                string hitNames = "";
                for (int i = 0; i < candidates.Count; ++i)
                {
                    if (candidates[i].Attributes.Speed != minSpeed)
                        continue;
                    weights[i] = decision.weightOverride;
                    hitNames += (hitNames.Length > 0 ? "、" : "") + candidates[i].Name;
                }

                string log = $"{caster.Name} 决策[迟缓单位]命中：{hitNames} 速度最低（{minSpeed}），" +
                             $"其被选为[{action.name}]作用对象的权重调整为{decision.weightOverride:0.#}";
                Debug.Log($"[AI] {log}");
                BattleLog.Add(log);
            }
        }
    }
}

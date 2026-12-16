using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 行动执行器
    /// 负责一次行动从校验、消耗、目标结算到效果落地的完整流程，
    /// 释放技能/道具使用/特殊招式/敌方技能全部走同一套执行逻辑；
    /// 同时负责“n次使用”待续行动在后续回合的自动结算
    /// </summary>
    public class ActionExecutor
    {
        //当前战场引用（目标筛选需要）
        private BattleField field;

        public ActionExecutor(BattleField field)
        {
            this.field = field;
        }

        /// <summary>
        /// 执行一次行动
        /// </summary>
        /// <param name="caster">施放者</param>
        /// <param name="action">行动配置</param>
        /// <param name="chosenTarget">
        /// 玩家为单体行动手动指定的目标（须在合法候选内）；
        /// 传null时单体目标按权重随机选取
        /// </param>
        /// <param name="lockedTargets">
        /// 提前锁定的作用对象（敌方AI在回合开始时已定型的意图目标）；
        /// 非null时直接对其中仍存活的对象使出，不再重新选取目标（action须为已定型的行动）
        /// </param>
        /// <returns>是否执行成功（校验失败/无合法目标等返回false，不产生任何消耗）</returns>
        public bool Execute(BattleUnit caster, ActionConfig action, BattleUnit chosenTarget = null, List<BattleUnit> lockedTargets = null)
        {
            if (caster == null || action == null || !caster.IsAlive)
                return false;

            //消耗校验（敌方单位无消耗机制 恒通过）
            if (!caster.CanAfford(action))
            {
                Debug.Log($"[行动] {caster.Name} 能量或法力不足 无法使用[{action.name}]");
                BattleLog.Add($"{caster.Name} 能量或法力不足 无法使用[{action.name}]");
                return false;
            }

            //结算目标列表：优先使用回合开始时锁定的作用对象（过滤已阵亡） 否则即时结算
            List<BattleUnit> targets = lockedTargets != null
                ? lockedTargets.FindAll(t => t.IsAlive)
                : ResolveTargets(caster, action, chosenTarget);
            if (targets == null || targets.Count == 0)
            {
                //锁定目标模式下目标已全部阵亡/抽取时就无目标则本次落空
                //（由战斗流程捕获false后回退为不带锁定目标重新执行）
                string reason = lockedTargets != null ? "锁定的作用对象已不存在" : "没有合法的作用目标";
                Debug.Log($"[行动] {caster.Name} 的[{action.name}] {reason}");
                BattleLog.Add($"{caster.Name} 的[{action.name}] {reason}");
                return false;
            }

            //支付消耗（吃到“下一个临场技能强化”的技能能量消耗按倍率放大）
            int energyCost = caster.GetEnergyCost(action);
            caster.PayCost(action);
            Debug.Log($"[行动] {caster.Name} 使用[{action.name}] 消耗能量{energyCost} 法力{action.manaCost}");
            //行动摘要写入战斗日志（供UI展示 如：野狼 使用[撕咬] 作用对象：术士）
            BattleLog.Add($"{caster.Name} 使用[{action.name}] 作用对象：{BuildTargetNames(targets)}");

            //消耗“下一个临场技能强化”并取得本次结算的伤害倍率（只有临场技能吃得到 用掉即失效）
            int damageMultiplier = caster.ConsumeSkillEmpower(action);
            if (damageMultiplier > 1)
            {
                string empowerLog = $"{caster.Name} 的[{action.name}]受临场强化加持（伤害{damageMultiplier}倍 本次能量消耗{energyCost}）";
                Debug.Log($"[行动] {empowerLog}");
                BattleLog.Add(empowerLog);
            }

            //结算第一次使用的全部段效果（技能招式的等级与升级加成以 action 本身为准）
            ApplyHits(caster, action, action.GetHits(0), targets, damageMultiplier, action);

            //武器耐久：除道具行动外 施放者每次行动都递减所穿戴武器的耐久
            //（“n次使用”的自动追击属于同一次行动的延续 不重复递减）
            ConsumeWeaponDurability(caster, action);

            //“n次使用”：注册待续行动 之后每次轮到施放者行动时自动对锁定目标再次结算
            if (action.repeatTimes > 1)
                caster.PendingRepeats.Add(new PendingRepeatAction(action, targets, action));

            return true;
        }

        /// <summary>
        /// 结算施放者身上的所有待续行动（在其每次行动开始时调用）
        /// 自动对首次锁定的目标结算效果，不重新选目标、无额外消耗
        /// </summary>
        public void ExecutePendingRepeats(BattleUnit caster)
        {
            for (int i = caster.PendingRepeats.Count - 1; i >= 0; --i)
            {
                PendingRepeatAction pending = caster.PendingRepeats[i];

                //过滤已阵亡的锁定目标
                List<BattleUnit> targets = pending.LockedTargets.FindAll(t => t.IsAlive);
                if (targets.Count > 0)
                {
                    Debug.Log($"[行动] {caster.Name} 的[{pending.Config.name}]自动追击（第{pending.UsedTimes + 1}次）");
                    BattleLog.Add($"{caster.Name} 的[{pending.Config.name}]自动追击（第{pending.UsedTimes + 1}次） 作用对象：{BuildTargetNames(targets)}");
                    ApplyHits(caster, pending.Config, pending.Config.GetHits(pending.UsedTimes), targets, 1, pending.LevelOwner);
                }

                ++pending.UsedTimes;
                --pending.RemainTimes;
                if (pending.RemainTimes <= 0 || targets.Count == 0)
                    caster.PendingRepeats.RemoveAt(i);
            }
        }

        #region 内部流程

        //递减施放者所穿戴武器的耐久：仅我方单位的招式类行动（技能/特殊招式）递减 道具行动不递减
        private void ConsumeWeaponDurability(BattleUnit caster, ActionConfig action)
        {
            if (action.category == E_ActionCategory.Item)
                return;
            PlayerUnit player = caster as PlayerUnit;
            if (player != null)
                player.ConsumeWeaponDurability();
        }

        //拼接目标名字列表（用于日志展示 如：术士、剑士）
        private string BuildTargetNames(List<BattleUnit> targets)
        {
            string names = "";
            for (int i = 0; i < targets.Count; ++i)
                names += (i > 0 ? "、" : "") + targets[i].Name;
            return names;
        }

        //结算本次行动的目标列表
        private List<BattleUnit> ResolveTargets(BattleUnit caster, ActionConfig action, BattleUnit chosenTarget)
        {
            List<BattleUnit> candidates = TargetSelector.GetCandidates(field, caster, action);
            if (candidates.Count == 0)
                return null;

            switch (action.targetType)
            {
                //自身与群体行动：直接作用全部候选
                case E_TargetType.Self:
                case E_TargetType.AllyAll:
                case E_TargetType.EnemyAll:
                    return candidates;

                //单体行动：优先用玩家指定的合法目标 否则按权重随机选取（AI）
                default:
                    BattleUnit target = chosenTarget != null && candidates.Contains(chosenTarget)
                        ? chosenTarget
                        : TargetSelector.PickWeighted(action, caster, candidates);
                    if (target == null)
                        return null;
                    return new List<BattleUnit> { target };
            }
        }

        //结算一组段效果：先结算施放者自身效果（整次使用只一次），再对每个目标依次结算作用对象效果
        //damageMultiplier 为本次结算的伤害倍率（临场强化赋予 默认1倍；“n次使用”的自动追击不享受强化）
        //levelOwner 为技能等级的归属行动（基础行动 为空时取 action 本身）
        private void ApplyHits(BattleUnit caster, ActionConfig action, List<HitConfig> hits, List<BattleUnit> targets, int damageMultiplier = 1, ActionConfig levelOwner = null)
        {
            //本次结算适用的技能招式等级（只有我方角色已习得的技能招式才有等级 敌方与道具效果恒为1级无加成）
            if (levelOwner == null)
                levelOwner = action;
            int skillLevel = GetActionLevel(caster, levelOwner);

            //施放者自身效果（如突刺的“自身前进”）在作用对象效果之前结算，且整次使用只结算一次
            ApplyCasterEffects(caster, hits, damageMultiplier, levelOwner, skillLevel);

            for (int t = 0; t < targets.Count; ++t)
            {
                BattleUnit target = targets[t];
                if (!target.IsAlive)
                    continue;

                //对对方使用招式时进行命中/闪避判定（一次使用判定一次 未命中则全部段落空）
                //命中率只由目标自身的闪避概率决定（速度越快越难被命中）
                if (target.Camp != caster.Camp && !target.RollHit(caster))
                {
                    BattleLog.Add($"{caster.Name} 的[{action.name}] 未命中 {target.Name}");
                    continue;
                }

                //连续结算n段效果（仅结算落在作用对象上的效果 施放者效果已在前面统一结算）
                for (int h = 0; h < hits.Count; ++h)
                {
                    if (!target.IsAlive)
                        break;
                    List<EffectConfig> effects = hits[h].effects;
                    for (int e = 0; e < effects.Count; ++e)
                    {
                        if (effects[e].applyTo == E_EffectApplyTo.Caster)
                            continue;
                        ApplyEffect(caster, target, effects[e], damageMultiplier, levelOwner, skillLevel);
                    }
                }

                //本次行动实际作用到了这个单位：记作用次数与服装耐久（段数不计 每个单位只计一次）
                OnUnitAffected(caster, target);
            }
        }

        //一次行动实际作用到一个单位后的统计与磨损：
        //  施放者为我方角色时累加副本作用次数（敌我双方都算 供副本经验结算）；
        //  作用对象为我方角色且不是施放者自己时 递减其服装耐久（任意其它单位对其作用均磨损服装）
        private void OnUnitAffected(BattleUnit caster, BattleUnit target)
        {
            PlayerUnit casterPlayer = caster as PlayerUnit;
            if (casterPlayer != null)
                casterPlayer.AddDungeonActCount();

            if (target == caster)
                return;
            PlayerUnit targetPlayer = target as PlayerUnit;
            if (targetPlayer != null)
                targetPlayer.ConsumeClothingDurability();
        }

        //取得本次结算适用的技能招式等级：
        //我方角色取其技能账本中该行动的当前等级；敌方单位与道具效果等无等级概念 一律视为1级（无加成）
        private int GetActionLevel(BattleUnit caster, ActionConfig levelOwner)
        {
            PlayerUnit player = caster as PlayerUnit;
            if (player == null || levelOwner == null)
                return 1;
            int level = player.SkillBook.GetLevel(levelOwner.id);
            return level > 1 ? level : 1;
        }

        //结算所有落在施放者自身的效果（整次使用只结算一次 不随作用对象数量重复）
        private void ApplyCasterEffects(BattleUnit caster, List<HitConfig> hits, int damageMultiplier, ActionConfig levelOwner, int skillLevel)
        {
            if (!caster.IsAlive)
                return;
            for (int h = 0; h < hits.Count; ++h)
            {
                List<EffectConfig> effects = hits[h].effects;
                for (int e = 0; e < effects.Count; ++e)
                {
                    if (effects[e].applyTo != E_EffectApplyTo.Caster)
                        continue;
                    ApplyEffect(caster, caster, effects[e], damageMultiplier, levelOwner, skillLevel);
                }
            }
        }

        //落地单个效果（target 为该效果实际落到的单位：作用对象或施放者自身 同时写入战斗日志供UI展示）
        //效果数值先叠加技能招式等级带来的永久加成 再乘临场强化的伤害倍率
        private void ApplyEffect(BattleUnit caster, BattleUnit target, EffectConfig effect, int damageMultiplier, ActionConfig levelOwner, int skillLevel)
        {
            //技能招式升级带来的永久属性加成（1级或未配置时为0）
            int levelBonus = levelOwner != null ? levelOwner.GetLevelBonus(effect.type, skillLevel) : 0;
            switch (effect.type)
            {
                case E_EffectType.Damage:
                    //吃到临场强化的技能伤害按倍率放大
                    int damage = (effect.value + levelBonus) * damageMultiplier;
                    target.TakeDamage(damage);
                    //多条生命的单位被打空一条生命不算阵亡（日志区分两种结果）
                    BattleLog.Add($"{target.Name} 受到 {damage} 点伤害{LevelBonusLog(levelBonus, skillLevel)}{(damageMultiplier > 1 ? $"（强化{damageMultiplier}倍）" : "")}（HP {target.CurrentHp}/{target.Attributes.MaxHp}）" +
                                  (target.IsAlive ? ""
                                      : target.IsWaitingRevive ? $" 失去一条生命（剩余{target.RemainLifeCount}条）！" : " 阵亡！"));
                    break;
                case E_EffectType.Heal:
                    int heal = effect.value + levelBonus;
                    target.Heal(heal);
                    BattleLog.Add($"{target.Name} 恢复 {heal} 点生命{LevelBonusLog(levelBonus, skillLevel)}（HP {target.CurrentHp}/{target.Attributes.MaxHp}）");
                    break;
                case E_EffectType.RestoreMana:
                    int mana = effect.value + levelBonus;
                    target.RestoreMana(mana);
                    BattleLog.Add($"{target.Name} 恢复 {mana} 点法力{LevelBonusLog(levelBonus, skillLevel)}");
                    break;
                case E_EffectType.RestoreEnergy:
                    int energy = effect.value + levelBonus;
                    target.RestoreEnergy(energy);
                    BattleLog.Add($"{target.Name} 恢复 {energy} 点能量{LevelBonusLog(levelBonus, skillLevel)}");
                    break;
                case E_EffectType.AddStatus:
                    target.Statuses.AddStatus(effect.statusId);
                    BattleLog.Add($"{target.Name} 获得状态[{TBConfigMgr.Instance.GetStatus(effect.statusId)?.name}]");
                    break;
                case E_EffectType.EmpowerNextSkill:
                    //强化本回合内释放的下一个临场技能（用掉一个技能即失效 回合结束未用也失效）
                    target.GrantSkillEmpower(effect.damageMultiplier, effect.energyCostMultiplier);
                    string grantLog = $"{target.Name} 进入临场强化：本回合内释放的下一个技能伤害提升至{effect.damageMultiplier}倍" +
                                      $"（该技能能量消耗变为{effect.energyCostMultiplier}倍）";
                    Debug.Log($"[战斗] {grantLog}");
                    BattleLog.Add(grantLog);
                    break;
            }
        }

        //技能招式等级加成的日志后缀（本次结算存在等级加成时才拼接）
        private string LevelBonusLog(int levelBonus, int skillLevel)
        {
            return levelBonus != 0 ? $"（含{skillLevel}级加成{levelBonus:+#;-#;0}）" : "";
        }

        #endregion
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 行动运行时条目
    /// 把一条行动配置包装成运行时对象，附带使用次数计数
    /// CD与原来的“多份”合并为同一套“次数-回合”计数：cdRounds 回合的窗口内可用 cdTimes+追加次数 次，
    /// 回数不跨回合保存：某回合只要使出过（哪怕仅用1次）剩余次数即作废视同用尽并进入CD，
    /// 等满 cdRounds 回合后一次性充能回窗口上限（如2-3=充能后当回合内最多连用2次 之后等3回合再充能），
    /// 回充一律以窗口上限封顶不会溢出；
    /// 次数为负=每回合不限次，次数为0=本场战斗不可使用，回合为负=每场战斗限n次（开战时重置）；
    /// 技能池/特殊招式池都由它承载（技能池中同ID唯一 追加习得的次数并入该条目的窗口上限）
    /// </summary>
    public class ActionRuntimeEntry
    {
        /// <summary>行动配置</summary>
        public ActionConfig Config { get; private set; }

        /// <summary>
        /// 额外使用次数（原“复制习得多份”已并入CD次数：每追加习得一次+1 窗口可用次数随之+1）
        /// </summary>
        public int ExtraTimes { get; private set; }

        /// <summary>
        /// CD窗口内可用次数上限（配置次数+额外次数；次数为负的不限次条目该值无意义）
        /// </summary>
        public int MaxUseCount => Config.cdTimes + ExtraTimes;

        /// <summary>
        /// 使用次数（当前还能使出几次 存量仅限当回合 不跨回合保存）：
        /// ≥1 表示本回合还能释放这么多次（上回合使出过的剩余次数会在回合推进时作废转入CD）；
        /// ≤0 表示还需再等 (1-使用次数) 个回合才充能完成（如-1即还要等两个回合）
        /// </summary>
        public int UseCount { get; private set; }

        /// <summary>是否不限次数（cdTimes为负：每回合可用无数次 不消耗也不充能）</summary>
        public bool IsUnlimitedTimes => Config.cdTimes < 0;

        /// <summary>是否本场战斗不可使用（cdTimes为0且无追加次数：窗口上限为0 永不就绪）</summary>
        public bool IsDisabledThisBattle => !IsUnlimitedTimes && MaxUseCount <= 0;

        /// <summary>是否“每场战斗限n次”（cdRounds为负：本场战斗内不回充 开战时重置）</summary>
        public bool IsPerBattle => Config.cdRounds < 0 && !IsUnlimitedTimes;

        /// <summary>抽取权重覆盖（小于等于0时使用配置的基础权重）</summary>
        public float WeightOverride { get; set; }

        /// <summary>实际参与抽取的权重</summary>
        public float DrawWeight => WeightOverride > 0f ? WeightOverride : Config.drawWeight;

        /// <summary>当前是否可用（不限次数 或 使用次数至少还剩1次）</summary>
        public bool IsReady => IsUnlimitedTimes || UseCount >= 1;

        /// <summary>使用次数的展示文本（不限次数显示∞ 本场禁用显示不可用 其余显示 当前/窗口上限）</summary>
        public string UseCountText => IsUnlimitedTimes ? "∞" : (IsDisabledThisBattle ? "不可用" : $"{UseCount}/{MaxUseCount}");

        public ActionRuntimeEntry(ActionConfig config, float weightOverride = 0f)
        {
            Config = config;
            WeightOverride = weightOverride;
            UseCount = config.cdTimes < 0 ? 0 : config.cdTimes;
        }

        /// <summary>
        /// 追加习得一次：窗口可用次数+1 当前使用次数同步+1（新次数立即可用 回充不溢出：至多回到窗口上限）
        /// 不限次数的条目无可追加
        /// </summary>
        /// <returns>是否追加成功</returns>
        public bool AddExtraTime()
        {
            if (IsUnlimitedTimes)
                return false;
            ++ExtraTimes;
            UseCount = Mathf.Min(UseCount + 1, MaxUseCount);
            return true;
        }

        /// <summary>
        /// 成功使出一次后消耗一次使用次数（同一回合内可连用至存量耗尽）：
        /// 不限次数的条目不消耗（本回合可反复使用）；
        /// 用掉最后一次时进入CD——次数落到 (1-cdRounds)，等满 cdRounds 个回合后一次性充能回窗口上限；
        /// 只用了部分次数的剩余存量在回合推进时同样作废转入CD（见 TickCd）；
        /// 无穷回合（每场战斗限n次）落到0且不再充能 等下一场开战时重置
        /// </summary>
        public void ConsumeUse()
        {
            if (IsUnlimitedTimes)
                return;
            --UseCount;
            if (UseCount <= 0)
                UseCount = Config.cdRounds < 0 ? 0 : 1 - Config.cdRounds;
        }

        /// <summary>
        /// 每回合开始时推进充能：
        /// 回数不跨回合保存——上回合使出过（存量未满）即视同用掉了全部次数 剩余存量作废当场转入CD；
        /// CD中的条目每回合推进1点 等满 cdRounds 回合后一次性充能到窗口上限（封顶不溢出）；
        /// 存量满（上回合没有使出）的条目不充能也不会溢出累积；
        /// （不限次数、本场禁用的条目不充能；无穷回合的每场限n次条目作废剩余存量后本场不再充能）
        /// </summary>
        public void TickCd()
        {
            if (IsUnlimitedTimes || IsDisabledThisBattle)
                return;
            //回数不跨回合保存：上回合只用掉了部分次数也视同用尽 当场转入CD（与用尽全部次数同一时间轴）
            if (UseCount > 0 && UseCount < MaxUseCount)
                UseCount = Config.cdRounds < 0 ? 0 : 1 - Config.cdRounds;
            //每场战斗限n次：本场战斗内不充能（剩余存量已在上面作废）
            if (Config.cdRounds < 0)
                return;
            //存量满（上回合没有使出）：不充能
            if (UseCount > 0)
                return;
            ++UseCount;
            //CD走满：一次性充能到窗口上限
            if (UseCount >= 1)
                UseCount = MaxUseCount;
        }

        /// <summary>
        /// 每场战斗开始时调用：“每场战斗限n次”的条目把使用次数回满（其余条目CD跨战斗延续 不受影响）
        /// </summary>
        public void ResetForNewBattle()
        {
            if (IsPerBattle)
                UseCount = MaxUseCount;
        }
    }

    /// <summary>
    /// 待续行动（“n次使用”的后续自动结算记录）
    /// 例如凌迟：释放时攻击两段，之后每次轮到施放者行动时自动对首次锁定的目标再攻击两段
    /// </summary>
    public class PendingRepeatAction
    {
        /// <summary>触发的行动配置</summary>
        public ActionConfig Config { get; private set; }

        /// <summary>首次使出时锁定的目标（后续自动结算不再重新选目标）</summary>
        public List<BattleUnit> LockedTargets { get; private set; }

        /// <summary>已经结算过的次数（用于取每次独立配置的段效果）</summary>
        public int UsedTimes { get; set; }

        /// <summary>剩余自动结算次数</summary>
        public int RemainTimes { get; set; }

        /// <summary>
        /// 技能等级的归属行动（技能招式的等级与升级加成以该行动为准）
        /// </summary>
        public ActionConfig LevelOwner { get; private set; }

        public PendingRepeatAction(ActionConfig config, List<BattleUnit> targets, ActionConfig levelOwner = null)
        {
            Config = config;
            LockedTargets = new List<BattleUnit>(targets);
            UsedTimes = 1;                          //使出的当次算第一次
            RemainTimes = config.repeatTimes - 1;   //剩余的自动结算次数
            LevelOwner = levelOwner != null ? levelOwner : config;
        }
    }

    /// <summary>
    /// 战斗单位基类（敌我单位的公共部分）
    /// 持有属性集、状态容器、场上位置、生命/法力等运行时数据，
    /// 并提供受击（含闪避判定）、治疗、资源消耗等基础能力
    /// </summary>
    public abstract class BattleUnit
    {
        /// <summary>单位静态配置</summary>
        public UnitConfig Config { get; private set; }

        /// <summary>单位名称</summary>
        public string Name => Config.name;

        /// <summary>阵营</summary>
        public abstract E_Camp Camp { get; }

        /// <summary>属性集（基础属性 + 装备/饰品/状态修改器）</summary>
        public UnitAttributes Attributes { get; private set; }

        /// <summary>状态容器（Buff/Debuff）</summary>
        public UnitStatusContainer Statuses { get; private set; }

        #region 运行时资源

        /// <summary>当前生命值（在整个关卡期间维持，不随战斗结束自动回满）</summary>
        public int CurrentHp { get; protected set; }

        /// <summary>当前法力值（在整个关卡期间维持，不随战斗结束自动回满）</summary>
        public int CurrentMp { get; protected set; }

        /// <summary>当前能量值（每回合开始重置为最大能量，敌方单位不使用该资源）</summary>
        public int CurrentEnergy { get; protected set; }

        /// <summary>是否存活（当前生命条被打空即为false 待复活期间同样不可被选取）</summary>
        public bool IsAlive => CurrentHp > 0;

        #endregion

        #region 多条生命（复活）

        /// <summary>生命条数上限（来自配置 大于1表示打空一条生命后还能复活继续战斗）</summary>
        public int MaxLifeCount => Mathf.Max(1, Config.lifeCount);

        /// <summary>剩余生命条数（含正在使用的这一条 归零表示彻底阵亡）</summary>
        public int RemainLifeCount { get; private set; }

        /// <summary>当前正在使用的是第几条生命（从1开始）</summary>
        public int CurrentLifeIndex => MaxLifeCount - RemainLifeCount + 1;

        /// <summary>
        /// 是否处于待复活状态
        /// 当前生命条被打空但仍有后续生命：本回合不可被选取、行动被取消（状态全部保留），
        /// 下一回合开始时满血复活
        /// </summary>
        public bool IsWaitingRevive { get; private set; }

        /// <summary>
        /// 是否仍在这场战斗中（存活 或 待复活）
        /// 阵营全灭判定用它：待复活的单位还会回来 不算被消灭
        /// </summary>
        public bool IsInBattle => IsAlive || IsWaitingRevive;

        /// <summary>
        /// 回合开始时结算待复活：以满血形式启用下一条生命（身上所有状态保留）
        /// </summary>
        /// <returns>本次是否发生了复活</returns>
        public bool TryReviveForNewRound()
        {
            if (!IsWaitingRevive)
                return false;

            IsWaitingRevive = false;
            CurrentHp = Attributes.MaxHp;
            string log = $"{Name} 以满血复活（第{CurrentLifeIndex}/{MaxLifeCount}条生命 HP {CurrentHp}/{Attributes.MaxHp}）";
            Debug.Log($"[战斗] {log}");
            BattleLog.Add(log);
            return true;
        }

        /// <summary>
        /// 当前生命条被打空时的处理：
        /// 仍有后续生命则消耗一条并转为待复活，否则彻底阵亡
        /// </summary>
        protected virtual void OnLifeDepleted()
        {
            if (RemainLifeCount > 0)
                --RemainLifeCount;

            //还有后续生命：本回合不可被选取（IsAlive为false） 下回合开始满血复活
            if (RemainLifeCount > 0)
            {
                IsWaitingRevive = true;
                string log = $"{Name} 失去一条生命（剩余{RemainLifeCount}条 下回合开始时满血复活）";
                Debug.Log($"[战斗] {log}");
                BattleLog.Add(log);
                return;
            }

            Debug.Log($"[战斗] {Name} 阵亡");
        }

        #endregion

        #region 下一个临场技能强化

        /// <summary>
        /// 是否已获得“下一个临场技能强化”
        /// 由特殊招式赋予：本回合内释放的下一个临场技能（释放技能类行动）伤害与能量消耗按倍率放大；
        /// 用掉一个技能即失效，本回合没用则在下一回合开始时失效
        /// </summary>
        public bool HasSkillEmpower { get; private set; }

        /// <summary>强化的伤害倍率（未强化时为1）</summary>
        public int EmpowerDamageMultiplier { get; private set; } = 1;

        /// <summary>强化的能量消耗倍率（未强化时为1）</summary>
        public int EmpowerEnergyCostMultiplier { get; private set; } = 1;

        /// <summary>
        /// 获得“下一个临场技能强化”（重复获得时以最后一次的倍率为准）
        /// </summary>
        public void GrantSkillEmpower(int damageMultiplier, int energyCostMultiplier)
        {
            HasSkillEmpower = true;
            EmpowerDamageMultiplier = Mathf.Max(1, damageMultiplier);
            EmpowerEnergyCostMultiplier = Mathf.Max(1, energyCostMultiplier);
        }

        /// <summary>
        /// 指定行动是否会吃到强化
        /// 只作用于临场技能（释放技能类行动），特殊招式/道具/调整位置都不受影响
        /// </summary>
        public bool IsSkillEmpowerAppliedTo(ActionConfig action)
        {
            return HasSkillEmpower && action != null && action.category == E_ActionCategory.Skill;
        }

        /// <summary>
        /// 取得一次行动实际需要支付的能量消耗（吃到强化的临场技能按倍率放大）
        /// </summary>
        public int GetEnergyCost(ActionConfig action)
        {
            if (action == null)
                return 0;
            return IsSkillEmpowerAppliedTo(action) ? action.energyCost * EmpowerEnergyCostMultiplier : action.energyCost;
        }

        /// <summary>
        /// 消耗“下一个临场技能强化”并取得本次结算的伤害倍率
        /// 只有临场技能会吃到并消耗强化（未强化时返回1且不做任何改变）
        /// </summary>
        public int ConsumeSkillEmpower(ActionConfig action)
        {
            if (!IsSkillEmpowerAppliedTo(action))
                return 1;

            int multiplier = EmpowerDamageMultiplier;
            ClearSkillEmpower();
            return multiplier;
        }

        //清除强化（用掉 / 回合结束未使用 / 战斗结束）
        private void ClearSkillEmpower()
        {
            HasSkillEmpower = false;
            EmpowerDamageMultiplier = 1;
            EmpowerEnergyCostMultiplier = 1;
        }

        #endregion

        /// <summary>待续行动列表（“n次使用”在后续回合的自动结算记录）</summary>
        public List<PendingRepeatAction> PendingRepeats { get; private set; } = new List<PendingRepeatAction>();

        protected BattleUnit(UnitConfig config)
        {
            Config = config;
            Attributes = new UnitAttributes(config);
            Statuses = new UnitStatusContainer(this);
        }

        /// <summary>
        /// 进入关卡时初始化生命/法力为最大值（关卡内跨战斗不再自动重置）
        /// 同时重置多条生命机制的运行时状态
        /// </summary>
        public virtual void InitForDungeon()
        {
            CurrentHp = Attributes.MaxHp;
            CurrentMp = Attributes.MaxMp;
            RemainLifeCount = MaxLifeCount;
            IsWaitingRevive = false;
        }

        #region 受击 / 治疗 / 资源

        /// <summary>
        /// 尝试对该单位命中一次（命中判定只由本单位的闪避概率决定：速度越快越难被命中）
        /// </summary>
        /// <param name="attacker">攻击方</param>
        /// <returns>是否命中</returns>
        public bool RollHit(BattleUnit attacker)
        {
            if (RandomEx.Chance(Attributes.DodgeChance))
            {
                Debug.Log($"[战斗] {Name} 闪避了 {attacker.Name} 的招式");
                return false;
            }
            return true;
        }

        /// <summary>
        /// 受到伤害
        /// </summary>
        /// <param name="damage">伤害值</param>
        /// <param name="ignoreDodge">是否无视闪避（状态类持续伤害为true）</param>
        public void TakeDamage(int damage, bool ignoreDodge = false)
        {
            if (!IsAlive || damage <= 0)
                return;

            CurrentHp -= damage;
            if (CurrentHp < 0)
                CurrentHp = 0;

            Debug.Log($"[战斗] {Name} 受到 {damage} 点伤害 剩余生命 {CurrentHp}");
            //当前生命条被打空：有多条生命则消耗一条转为待复活 否则阵亡
            if (!IsAlive)
                OnLifeDepleted();
        }

        /// <summary>
        /// 治疗生命（不超过最大生命值，阵亡单位不可被普通治疗）
        /// </summary>
        public void Heal(int amount)
        {
            if (!IsAlive || amount <= 0)
                return;
            CurrentHp = Mathf.Min(CurrentHp + amount, Attributes.MaxHp);
        }

        /// <summary>
        /// 以1点生命复活（战斗结束后我方阵亡单位复活用）
        /// 复活后至少保有一条生命 以便继续参与后续战斗
        /// </summary>
        public void ReviveWithOneHp()
        {
            if (IsAlive)
                return;
            CurrentHp = 1;
            IsWaitingRevive = false;
            if (RemainLifeCount < 1)
                RemainLifeCount = 1;
            Debug.Log($"[战斗] {Name} 以1点生命复活");
        }

        /// <summary>
        /// 恢复法力值（不超过最大法力值）
        /// </summary>
        public void RestoreMana(int amount)
        {
            if (amount <= 0)
                return;
            CurrentMp = Mathf.Min(CurrentMp + amount, Attributes.MaxMp);
        }

        /// <summary>
        /// 恢复能量值（不超过每回合最大能量）
        /// </summary>
        public void RestoreEnergy(int amount)
        {
            if (amount <= 0)
                return;
            CurrentEnergy = Mathf.Min(CurrentEnergy + amount, Attributes.MaxEnergy);
        }

        /// <summary>
        /// 判断能否支付一次行动的消耗（敌方单位无能量/法力机制，恒为true）
        /// </summary>
        public virtual bool CanAfford(ActionConfig action) => true;

        /// <summary>
        /// 支付一次行动的消耗（敌方单位无消耗）
        /// </summary>
        public virtual void PayCost(ActionConfig action) { }

        #endregion

        #region 回合与战斗生命周期

        /// <summary>
        /// 每回合开始时的通用处理（结算状态、推进待续行动之外的计时）
        /// 注意：状态结算由战斗管理器统一在回合开始时调用
        /// </summary>
        public virtual void OnRoundStart()
        {
            //“下一个临场技能强化”只在获得它的那个回合内有效 新回合开始时未使用即失效
            if (HasSkillEmpower)
            {
                string log = $"{Name} 的临场技能强化本回合未使用 已失效";
                Debug.Log($"[战斗] {log}");
                BattleLog.Add(log);
                ClearSkillEmpower();
            }

            Statuses.OnRoundStart();
        }

        /// <summary>
        /// 战斗结束时的清理：
        /// 所有临时状态（除装备饰品效果）消失、待续行动清空，
        /// 当前生命值与法力值保持现状（在整个关卡期间维持）
        /// </summary>
        public virtual void OnBattleEnd()
        {
            Statuses.Clear();
            Attributes.RemoveModifiersBySource(E_ModifierSource.Status);
            PendingRepeats.Clear();
            ClearSkillEmpower();
        }

        #endregion
    }
}

using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 单个效果配置（一段中的一个具体作用）
    /// 每一段（每一次命中）都由若干个 EffectConfig 组成，可独立配置数值与作用方
    /// 例如“第一段造成10伤害，第二段造成5伤害”即为两个 HitConfig，各含一个伤害 EffectConfig；
    /// 又如突刺：同一段内配置“对作用对象造成伤害 + 施放者自身前进 + 作用对象后退”三个效果
    /// </summary>
    [System.Serializable]
    public class EffectConfig
    {
        /// <summary>效果类型</summary>
        public E_EffectType type;

        /// <summary>效果数值（伤害量/治疗量/恢复量等）</summary>
        public int value;

        /// <summary>附加状态时指向的状态配置ID（仅 AddStatus 类型使用）</summary>
        public int statusId;

        /// <summary>
        /// 本效果落在谁身上（默认落在作用对象上）
        /// 配为施放者时，该效果在一次使用中只结算一次（不随作用对象数量重复），
        /// 且在作用对象的效果之前结算（如突刺：先冲到前排再造成伤害）
        /// </summary>
        public E_EffectApplyTo applyTo = E_EffectApplyTo.Target;

        /// <summary>伤害倍率（仅 EmpowerNextSkill 使用：被强化的技能伤害放大多少倍）</summary>
        public int damageMultiplier = 1;

        /// <summary>能量消耗倍率（仅 EmpowerNextSkill 使用：被强化的技能能量消耗放大多少倍）</summary>
        public int energyCostMultiplier = 1;

        public EffectConfig() { }

        public EffectConfig(E_EffectType type, int value = 0, int statusId = 0, E_EffectApplyTo applyTo = E_EffectApplyTo.Target)
        {
            this.type = type;
            this.value = value;
            this.statusId = statusId;
            this.applyTo = applyTo;
        }

        /// <summary>
        /// 便捷构造：无数值的效果直接指定作用方
        /// </summary>
        public EffectConfig(E_EffectType type, E_EffectApplyTo applyTo)
        {
            this.type = type;
            this.applyTo = applyTo;
        }
    }

    /// <summary>
    /// 一段效果的配置（“n段使用”中的一段）
    /// 使出行动时按顺序连续结算所有段，每段可包含多个效果
    /// </summary>
    [System.Serializable]
    public class HitConfig
    {
        /// <summary>本段包含的所有效果（按顺序结算）</summary>
        public List<EffectConfig> effects = new List<EffectConfig>();

        public HitConfig() { }

        public HitConfig(params EffectConfig[] effectArr)
        {
            effects.AddRange(effectArr);
        }
    }

    /// <summary>
    /// 技能招式的单条升级加成配置（每升一级 为指定效果类型的数值带来的永久加成）
    /// 例如配 Damage +3 表示该技能每升一级 其所有伤害效果的数值永久 +3（2级 +3、3级 +6 以此类推）
    /// </summary>
    [System.Serializable]
    public class ActionLevelBonus
    {
        /// <summary>本条加成作用的效果类型（只有该类型的效果数值会被加成）</summary>
        public E_EffectType effectType;

        /// <summary>每升一级带来的数值加成</summary>
        public int valuePerLevel;

        public ActionLevelBonus() { }

        public ActionLevelBonus(E_EffectType effectType, int valuePerLevel)
        {
            this.effectType = effectType;
            this.valuePerLevel = valuePerLevel;
        }
    }

    /// <summary>
    /// 技能招式的单条升级等级门槛配置（把本技能招式升到 toLevel 级时 角色自身需要达到的等级）
    /// 例如突刺配 (2, 3) 表示突刺要升到2级 角色必须先达到3级才能在公会中升级
    /// </summary>
    [System.Serializable]
    public class ActionLevelRequire
    {
        /// <summary>本条门槛适用的目标等级（技能招式将要升到的等级 从2级起）</summary>
        public int toLevel;

        /// <summary>升到该目标等级所需的角色最低等级</summary>
        public int requireUnitLevel;

        public ActionLevelRequire() { }

        public ActionLevelRequire(int toLevel, int requireUnitLevel)
        {
            this.toLevel = toLevel;
            this.requireUnitLevel = requireUnitLevel;
        }
    }

    /// <summary>
    /// 行动配置（招式类行动的统一配置结构）
    /// 释放技能 / 特殊招式 / 道具效果 / 敌方技能 全部复用此结构，
    /// 便于后期统一走配置表，只需区分 category 即可
    /// </summary>
    [System.Serializable]
    public class ActionConfig
    {
        /// <summary>行动唯一ID</summary>
        public int id;

        /// <summary>行动名称</summary>
        public string name;

        /// <summary>行动描述（用于UI展示）</summary>
        public string tips;

        /// <summary>行动大类</summary>
        public E_ActionCategory category;

        #region 消耗与CD

        /// <summary>使用消耗的能量值</summary>
        public int energyCost;

        /// <summary>使用消耗的法力值（道具类通常为0）</summary>
        public int manaCost;

        /// <summary>
        /// CD窗口内可使用的次数（“次数-回合”CD 与 cdRounds 配对）：
        /// 1-1 表示一回合只能用一次；1-2 表示两回合用一次；2-3 表示充能后当回合内最多连用2次 之后等3回合再充能2次；
        /// 回数不跨回合保存：某回合只要使出过（哪怕仅用1次）剩余次数即作废视同用尽并进入CD；
        /// 次数为负表示无穷（∞-1 即每回合能用无数次）；0-n 表示0次可用——这场战斗不再能使用此技能；
        /// 可被追加习得提升（每追加一次 窗口次数+1 原“多份”概念已并入本计数）
        /// </summary>
        public int cdTimes = 1;

        /// <summary>
        /// CD窗口回合数：使出后需等待多少回合 才一次性充能回 cdTimes 次（如2-3=使出后等3回合充能2次；哪怕只用了部分次数也视同用尽，没有使出则不充能，回充以窗口上限封顶不会溢出）
        /// 负数表示无穷回合——本场战斗内不再充能（1-∞ 即每场战斗只能用一次 每场开战时重置）；
        /// 0 表示用后立即回满（等效不限次数）
        /// </summary>
        public int cdRounds = 1;

        #endregion

        #region 抽取与施放条件

        /// <summary>在技能池中被抽取的基础权重（权重越大越容易被抽到）</summary>
        public float drawWeight = 1f;

        #endregion

        #region 作用对象

        /// <summary>作用对象类型</summary>
        public E_TargetType targetType;

        #endregion

        #region 段数与次数

        /// <summary>
        /// 每次使出时结算的段配置列表（“n段使用”）
        /// 列表长度即段数，每段效果独立配置
        /// </summary>
        public List<HitConfig> hits = new List<HitConfig>();

        /// <summary>
        /// 使用次数（“n次使用”）：包括当前回合在内，接下来 n 个回合内每次轮到施放者行动时，
        /// 自动对首次锁定的目标再次结算全部段；
        /// 1 表示只在使出时生效一次（无后续自动追击）
        /// </summary>
        public int repeatTimes = 1;

        /// <summary>
        /// 各次使用的段配置覆盖（可选）：
        /// 若不为空，第 i 次自动结算时使用 repeatHits[i] 中的段配置，实现“每次效果独立配置”；
        /// 为空则每次都使用 hits
        /// </summary>
        public List<List<HitConfig>> repeatHits = new List<List<HitConfig>>();

        #endregion

        #region 升级（我方技能招式）

        /// <summary>
        /// 技能招式的最大等级（可配置）
        /// 小于等于1表示本行动不可升级（如道具效果/敌方技能）
        /// </summary>
        public int maxLevel = 1;

        /// <summary>
        /// 每升一级带来的作用属性加成（永久性加成 可配置多条 分别作用于不同效果类型）
        /// </summary>
        public List<ActionLevelBonus> levelBonuses = new List<ActionLevelBonus>();

        /// <summary>
        /// 各级升级的角色等级门槛（可配置 一条对应一个目标等级）
        /// 只有角色自身等级达到门槛后 才能在公会中把本技能招式升到对应等级；
        /// 未配置到的目标等级不设门槛（已习得且代价够就能直接升）
        /// </summary>
        public List<ActionLevelRequire> levelRequires = new List<ActionLevelRequire>();

        /// <summary>本行动是否可以升级（配了大于1的最大等级才可升级）</summary>
        public bool CanLevelUp => maxLevel > 1;

        /// <summary>
        /// 取得指定等级下 某种效果类型的数值加成总量（1级为0 每高一级累加一份配置量）
        /// </summary>
        public int GetLevelBonus(E_EffectType effectType, int level)
        {
            if (levelBonuses == null || level <= 1)
                return 0;
            int add = 0;
            for (int i = 0; i < levelBonuses.Count; ++i)
                if (levelBonuses[i].effectType == effectType)
                    add += levelBonuses[i].valuePerLevel * (level - 1);
            return add;
        }

        /// <summary>
        /// 取得把本技能招式升到指定等级所需的角色最低等级
        /// </summary>
        /// <returns>所需的角色等级；该级未配置门槛时返回0（表示不设门槛）</returns>
        public int GetUpgradeRequireLevel(int toLevel)
        {
            if (levelRequires == null)
                return 0;
            for (int i = 0; i < levelRequires.Count; ++i)
                if (levelRequires[i] != null && levelRequires[i].toLevel == toLevel)
                    return levelRequires[i].requireUnitLevel;
            return 0;
        }

        /// <summary>
        /// 取得从当前等级升到下一级时 各效果类型的加成增量描述（供UI展示“下一级加成”）
        /// </summary>
        public string NextLevelBonusText()
        {
            if (levelBonuses == null || levelBonuses.Count == 0)
                return "无属性加成";
            string text = "";
            for (int i = 0; i < levelBonuses.Count; ++i)
            {
                if (i > 0)
                    text += " ";
                text += $"{EffectTypeName(levelBonuses[i].effectType)}+{levelBonuses[i].valuePerLevel}";
            }
            return text;
        }

        /// <summary>
        /// 升级加成所作用的效果类型名称（供UI展示）
        /// </summary>
        private static string EffectTypeName(E_EffectType type)
        {
            switch (type)
            {
                case E_EffectType.Damage: return "伤害";
                case E_EffectType.Heal: return "治疗";
                case E_EffectType.RestoreMana: return "回复法力";
                case E_EffectType.RestoreEnergy: return "回复能量";
                default: return type.ToString();
            }
        }

        #endregion

        /// <summary>
        /// 取得第 useIndex 次（从0开始）使用时应结算的段列表
        /// </summary>
        public List<HitConfig> GetHits(int useIndex)
        {
            if (repeatHits != null && useIndex < repeatHits.Count && repeatHits[useIndex] != null && repeatHits[useIndex].Count > 0)
                return repeatHits[useIndex];
            return hits;
        }
    }

    /// <summary>
    /// 状态配置（Buff/Debuff）
    /// 状态分为“n个回合的效果”（附加后从本回合就开始结算）
    /// 和“下n个回合的效果”（从下一回合开始结算，如中毒的下5个回合每回合扣1滴血）
    /// 状态效果统一在每回合开始时结算
    /// </summary>
    [System.Serializable]
    public class StatusConfig
    {
        [TBResourcePath(typeof(UnityEngine.Sprite), "Icon")]
        public string icon;

        /// <summary>状态唯一ID</summary>
        public int id;

        /// <summary>状态名称</summary>
        public string name;

        /// <summary>状态描述</summary>
        public string tips;

        /// <summary>状态每回合结算的效果类型</summary>
        public E_StatusEffectType effectType;

        /// <summary>效果数值（每回合伤害/治疗量；属性修改时为修改量，可为负）</summary>
        public int value;

        /// <summary>属性修改类状态所修改的属性（仅 AttributeModify 使用）</summary>
        public E_AttributeType attributeType;

        /// <summary>持续回合数 n</summary>
        public int durationRounds;

        /// <summary>
        /// 是否从下一回合才开始生效：
        /// true 表示“下n个回合的效果”；false 表示“n个回合的效果”（附加当回合就算一回合）
        /// </summary>
        public bool startNextRound;
    }
}

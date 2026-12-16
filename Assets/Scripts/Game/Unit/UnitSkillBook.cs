using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 角色的技能招式账本（每个角色各自持有一份 挂在 PlayerUnit 上）
    /// 记录本角色专属技能招式表（UnitConfig.learnActions）中每一项的习得情况与当前等级：
    /// 角色等级达到条目的 requireLevel 时自动习得（等级记为1级）；
    /// 之后可在对应的技能公会中逐级升级 每升一级获得行动配置中的永久属性加成，
    /// 直到达到行动配置的 maxLevel（满级后不可再升级）；
    /// 升级还受行动配置的角色等级门槛（ActionConfig.levelRequires）限制：
    /// 角色自身等级未达门槛时，即使已习得且代价充足也不能升到下一级
    /// </summary>
    public class UnitSkillBook
    {
        //所属角色的配置（专属技能招式表从这里取）
        private UnitConfig config;

        //所属角色的等级信息（升级技能招式的角色等级门槛据此实时判定）
        private UnitLevel unitLevel;

        //角色名（仅用于日志）
        private string unitName;

        //已习得的技能招式当前等级（行动ID → 等级 未收录即为未习得 收录后至少1级）
        private Dictionary<int, int> levels = new Dictionary<int, int>();

        public UnitSkillBook(UnitConfig config, UnitLevel unitLevel)
        {
            this.config = config;
            this.unitLevel = unitLevel;
            unitName = config != null ? config.name : "";
        }

        //所属角色的当前等级（等级信息缺失时视为0级 此时任何门槛都过不了）
        private int OwnerLevel => unitLevel != null ? unitLevel.Level : 0;

        /// <summary>本角色专属的全部技能招式习得表（只读 供UI展示全部技能招式及其习得条件）</summary>
        public IReadOnlyList<ActionLearnEntry> LearnTable =>
            config != null && config.learnActions != null ? (IReadOnlyList<ActionLearnEntry>)config.learnActions : new List<ActionLearnEntry>();

        /// <summary>已习得的全部技能招式及其等级（只读 供存档系统写档）</summary>
        public IReadOnlyDictionary<int, int> AllLevels => levels;

        #region 查询

        /// <summary>
        /// 查：是否已习得指定技能招式
        /// </summary>
        public bool HasLearned(int actionId)
        {
            return levels.ContainsKey(actionId);
        }

        /// <summary>
        /// 查：指定技能招式的当前等级（未习得返回0）
        /// </summary>
        public int GetLevel(int actionId)
        {
            return levels.TryGetValue(actionId, out int level) ? level : 0;
        }

        /// <summary>
        /// 查：指定技能招式的最大等级（取行动配置 未配置或不可升级时为1）
        /// </summary>
        public int GetMaxLevel(int actionId)
        {
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            return action != null && action.maxLevel > 1 ? action.maxLevel : 1;
        }

        /// <summary>
        /// 查：指定技能招式是否已满级（未习得视为未满级）
        /// </summary>
        public bool IsMaxLevel(int actionId)
        {
            int level = GetLevel(actionId);
            return level > 0 && level >= GetMaxLevel(actionId);
        }

        /// <summary>
        /// 查：指定技能招式升往下一级所需的角色等级（供UI提前展示升级门槛）
        /// 未习得时按“习得后再升到2级”的门槛展示
        /// </summary>
        /// <returns>所需的角色等级；不可升级、已满级或该级不设门槛时返回0</returns>
        public int GetNextRequireUnitLevel(int actionId)
        {
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            if (action == null || !action.CanLevelUp || IsMaxLevel(actionId))
                return 0;
            int level = GetLevel(actionId);
            return action.GetUpgradeRequireLevel((level > 0 ? level : 1) + 1);
        }

        /// <summary>
        /// 查：指定技能招式当前能否升级（必须已习得、未满级且角色等级达到本级门槛）
        /// </summary>
        /// <param name="actionId">技能招式的行动配置ID</param>
        /// <param name="failTips">不能升级的原因（可升级时为空）</param>
        public bool CanLevelUp(int actionId, out string failTips)
        {
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            if (action == null)
            {
                failTips = "技能招式不存在";
                return false;
            }
            //必须先习得技能招式才能升级
            if (!HasLearned(actionId))
            {
                failTips = $"尚未习得[{action.name}]";
                return false;
            }
            if (!action.CanLevelUp)
            {
                failTips = $"[{action.name}]不可升级";
                return false;
            }
            //已满级时不可再升级
            if (IsMaxLevel(actionId))
            {
                failTips = $"[{action.name}]已满级（{GetMaxLevel(actionId)}级）";
                return false;
            }
            //角色等级门槛：升往下一级需角色自身先达到配置的等级（该级未配门槛时不限）
            int toLevel = GetLevel(actionId) + 1;
            int requireUnitLevel = action.GetUpgradeRequireLevel(toLevel);
            if (requireUnitLevel > 0 && OwnerLevel < requireUnitLevel)
            {
                failTips = $"[{action.name}]升到{toLevel}级需角色达到{requireUnitLevel}级（当前{OwnerLevel}级）";
                return false;
            }
            failTips = null;
            return true;
        }

        /// <summary>
        /// 查：本角色已习得的全部指定大类的行动ID（临场技能/特殊招式）
        /// </summary>
        public List<int> GetLearnedActionIds(E_ActionCategory category)
        {
            List<int> result = new List<int>();
            if (config == null || config.learnActions == null)
                return result;
            //按配置表顺序输出 保证UI展示顺序稳定
            for (int i = 0; i < config.learnActions.Count; ++i)
            {
                int actionId = config.learnActions[i].actionId;
                if (!HasLearned(actionId) || result.Contains(actionId))
                    continue;
                ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
                if (action != null && action.category == category)
                    result.Add(actionId);
            }
            return result;
        }

        #endregion

        #region 习得与升级

        /// <summary>
        /// 按当前角色等级检查并自动习得所有达到等级要求的技能招式
        /// （角色创建时与每次升级后调用 可一次补齐跨级连升期间的多项）
        /// </summary>
        /// <param name="currentLevel">角色的当前等级</param>
        /// <returns>本次新习得的行动配置列表（供调用方分发到技能池/招式携带候选）</returns>
        public List<ActionConfig> LearnByLevel(int currentLevel)
        {
            List<ActionConfig> learned = new List<ActionConfig>();
            if (config == null || config.learnActions == null)
                return learned;

            for (int i = 0; i < config.learnActions.Count; ++i)
            {
                ActionLearnEntry entry = config.learnActions[i];
                if (entry.requireLevel > currentLevel || HasLearned(entry.actionId))
                    continue;
                ActionConfig action = TBConfigMgr.Instance.GetAction(entry.actionId);
                if (action == null)
                    continue;
                levels[entry.actionId] = 1;
                learned.Add(action);
                Debug.Log($"[技能] {unitName} 达到{entry.requireLevel}级 自动习得[{action.name}]（{ActionCategoryName(action.category)}）");
            }
            return learned;
        }

        /// <summary>
        /// 将已习得的技能招式升一级（调用前应已通过 CanLevelUp 判定与代价扣除）
        /// </summary>
        /// <returns>升级后的等级；不满足条件时返回0且不做任何改动</returns>
        public int LevelUp(int actionId)
        {
            if (!CanLevelUp(actionId, out string failTips))
            {
                Debug.Log($"[技能] {unitName} 不能升级：{failTips}");
                return 0;
            }
            int level = levels[actionId] + 1;
            levels[actionId] = level;
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            Debug.Log($"[技能] {unitName} 的[{action.name}]升级到 {level}/{GetMaxLevel(actionId)} 级（当前加成 {LevelBonusText(actionId)}）");
            return level;
        }

        /// <summary>
        /// 直接习得指定技能招式（调试/读档用 不校验等级要求）
        /// </summary>
        /// <returns>此前未习得而本次习得成功返回对应行动配置；已习得或配置不存在返回null</returns>
        public ActionConfig Learn(int actionId)
        {
            if (HasLearned(actionId))
                return null;
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            if (action == null)
                return null;
            levels[actionId] = 1;
            Debug.Log($"[技能] {unitName} 习得[{action.name}]");
            return action;
        }

        /// <summary>
        /// 读档用：直接写入一条习得记录及其等级（不校验升级门槛与代价 不产生日志）
        /// </summary>
        public void LoadLevel(int actionId, int level)
        {
            if (TBConfigMgr.Instance.GetAction(actionId) == null)
                return;
            //等级收拢到合法区间（至少1级 不超过配置的最大等级）
            int max = GetMaxLevel(actionId);
            levels[actionId] = Mathf.Clamp(level, 1, max);
        }

        #endregion

        #region 加成结算

        /// <summary>
        /// 算：指定技能招式在当前等级下 对某种效果类型的永久数值加成（未习得或1级时为0）
        /// 战斗结算时由 ActionExecutor 取用
        /// </summary>
        public int GetEffectBonus(int actionId, E_EffectType effectType)
        {
            int level = GetLevel(actionId);
            if (level <= 1)
                return 0;
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            return action != null ? action.GetLevelBonus(effectType, level) : 0;
        }

        /// <summary>
        /// 指定技能招式在当前等级下的全部加成描述（供UI展示 如“伤害+6”）
        /// </summary>
        public string LevelBonusText(int actionId)
        {
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            int level = GetLevel(actionId);
            if (action == null || action.levelBonuses == null || action.levelBonuses.Count == 0 || level <= 1)
                return "无加成";
            string text = "";
            for (int i = 0; i < action.levelBonuses.Count; ++i)
            {
                int add = action.levelBonuses[i].valuePerLevel * (level - 1);
                if (add == 0)
                    continue;
                if (text.Length > 0)
                    text += " ";
                text += $"{EffectBonusName(action.levelBonuses[i].effectType)}+{add}";
            }
            return text.Length > 0 ? text : "无加成";
        }

        #endregion

        //行动大类名称（仅用于日志与UI提示）
        private static string ActionCategoryName(E_ActionCategory category)
        {
            switch (category)
            {
                case E_ActionCategory.Skill: return "临场技能";
                case E_ActionCategory.Special: return "特殊招式";
                default: return category.ToString();
            }
        }

        //加成作用的效果类型名称（仅用于日志与UI提示）
        private static string EffectBonusName(E_EffectType type)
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
    }
}

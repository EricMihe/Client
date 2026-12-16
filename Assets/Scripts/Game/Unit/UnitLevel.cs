using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 角色的等级与经验（每个角色各自持有一份 挂在 PlayerUnit 上）
    /// 升到下一级所需的最大经验优先取 UnitConfig.levelUpExpTable 的独立配置，
    /// 未做独立配置的等级按 UnitConfig 的固定算法增长；最大等级由 UnitConfig.maxLevel 配置。
    /// 等级用于装备穿戴门槛（角色等级 ≥ 装备的 requireLevel 才能穿戴）
    /// </summary>
    public class UnitLevel
    {
        //所属角色的配置（等级上限与每级所需经验都从这里取）
        private UnitConfig config;

        //角色名（仅用于日志）
        private string unitName;

        /// <summary>当前等级（从1级起）</summary>
        public int Level { get; private set; } = 1;

        /// <summary>当前等级内已累积的经验</summary>
        public int Exp { get; private set; }

        public UnitLevel(UnitConfig config)
        {
            this.config = config;
            unitName = config != null ? config.name : "";
        }

        /// <summary>最大等级（配置值 至少1级）</summary>
        public int MaxLevel => config != null && config.maxLevel > 1 ? config.maxLevel : 1;

        /// <summary>是否已满级（满级后不再累积经验）</summary>
        public bool IsMaxLevel => Level >= MaxLevel;

        /// <summary>
        /// 当前等级升到下一级所需的最大经验（满级时为0）
        /// 有独立配置取独立配置 没有则按固定算法增长
        /// </summary>
        public int ExpToNextLevel => IsMaxLevel || config == null ? 0 : config.GetLevelUpExp(Level);

        /// <summary>
        /// 增加经验（可跨多级连升 满级后不再累积）
        /// </summary>
        /// <returns>本次实际提升的等级数</returns>
        public int AddExp(int amount)
        {
            if (amount <= 0 || config == null)
                return 0;
            if (IsMaxLevel)
            {
                Debug.Log($"[等级] {unitName} 已达最大等级{MaxLevel} 不再累积经验");
                return 0;
            }

            Exp += amount;
            int upCount = 0;
            //逐级判定升级（一次结算可能连升多级）
            while (!IsMaxLevel)
            {
                int need = config.GetLevelUpExp(Level);
                if (Exp < need)
                    break;
                Exp -= need;
                ++Level;
                ++upCount;
                Debug.Log($"[等级] {unitName} 升级到 {Level} 级");
            }
            //满级后经验清零（不再保留溢出经验）
            if (IsMaxLevel)
                Exp = 0;

            Debug.Log($"[等级] {unitName} 获得经验 {amount}（当前 {Level} 级 {Exp}/{ExpToNextLevel}）");
            return upCount;
        }

        /// <summary>
        /// 直接设置等级（调试/读档用 会清空当前等级内的经验）
        /// </summary>
        public void SetLevel(int level)
        {
            if (level < 1)
                level = 1;
            if (level > MaxLevel)
                level = MaxLevel;
            Level = level;
            Exp = 0;
        }

        /// <summary>
        /// 读档用：直接写入等级与等级内经验（不触发升级结算与日志）
        /// </summary>
        public void LoadLevelExp(int level, int exp)
        {
            SetLevel(level);
            //满级不保留经验 未满级时经验收拢到升级所需上限以内
            if (!IsMaxLevel && exp > 0)
                Exp = Mathf.Min(exp, Mathf.Max(0, ExpToNextLevel - 1));
        }

        /// <summary>
        /// 算：一次副本结算为单个派遣单位带来的经验
        /// 公式：副本基础 * (1 + 通过房间数 * roomExpRate) * 此单位在本副本的作用次数 * actExpRate
        /// 未通关时副本基础按 failExpRate 折算（默认减半），并以当时的通过房间数与当时的作用次数计算
        /// </summary>
        /// <param name="dungeon">本次挑战的副本配置</param>
        /// <param name="clearedRoomCount">本次已通过的房间数（未通关时为当时的房间数）</param>
        /// <param name="actCount">此单位在本副本对所有单位的作用次数（段数不计 敌我双方都算）</param>
        /// <param name="success">是否通关</param>
        public static int CalcDungeonExp(DungeonConfig dungeon, int clearedRoomCount, int actCount, bool success)
        {
            if (dungeon == null || actCount <= 0)
                return 0;
            //未通关：副本基础数值减半
            float baseExp = dungeon.baseExp * (success ? 1f : dungeon.failExpRate);
            float exp = baseExp * (1f + clearedRoomCount * dungeon.roomExpRate) * (actCount * dungeon.actExpRate);
            return exp > 0f ? Mathf.RoundToInt(exp) : 0;
        }
    }
}

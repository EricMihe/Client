using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 装备（含饰品）的运行时实例——装备不可叠加的最小单位
    /// 每一件装备都是一个独立实例：即使配置ID相同（同名同属性的两把剑），
    /// 也是两件互不相干的装备，各自拥有独立的运行时状态（剩余耐久）。
    /// 因此凡是"持有一件装备"的地方（角色身上、装备箱页签、仓库饰品栏、战利品背包、商家台账）
    /// 一律存实例引用而不是配置ID；实例只在装备真正诞生的地方创建（商店购入/合成/改造产出/战利品拾取/角色初始装备）。
    /// 耐久的递减入口在 ActionExecutor（武器随穿戴者行动递减 服装随被作用递减），
    /// 恢复入口在商家的保养功能（见 VendorInstance.Maintain）
    /// </summary>
    public class EquipInstance
    {
        //全局自增的实例编号种子（保证同一次运行内每件装备的 Uid 唯一）
        private static int uidSeed;

        /// <summary>本件装备的唯一运行时编号（同配置的两件装备靠它区分）</summary>
        public int Uid { get; private set; }

        /// <summary>装备配置（多件同类装备共享同一份配置 只读不改）</summary>
        public EquipConfig Config { get; private set; }

        /// <summary>当前剩余耐久（不参与耐久机制的装备恒为0）</summary>
        public int Durability { get; private set; }

        private EquipInstance(EquipConfig config)
        {
            Uid = ++uidSeed;
            Config = config;
            //新诞生的装备一律满耐久
            Durability = MaxDurability;
        }

        #region 配置直读（便于各处少写一层 Config）

        /// <summary>装备配置ID（同配置ID的两件装备仍是两件不同的装备）</summary>
        public int ConfigId => Config.id;

        /// <summary>装备名称</summary>
        public string Name => Config.name;

        /// <summary>装备图标资源名（Resources下的完整路径 留空表示沿用格子预制体的默认图）</summary>
        public string Icon => Config.icon;

        /// <summary>装备种类（装备 / 饰品）</summary>
        public E_EquipKind Kind => Config.kind;

        /// <summary>装备部位（仅装备类有意义 换装时只能同部位互换）</summary>
        public E_EquipPart Part => Config.part;

        /// <summary>专属角色的单位配置ID（仅装备类使用 装备没有通用机制）</summary>
        public int OwnerUnitId => Config.ownerUnitId;

        /// <summary>穿戴要求的角色等级</summary>
        public int RequireLevel => Config.requireLevel;

        #endregion

        #region 耐久

        /// <summary>总耐久（饰品与未配置耐久的装备返回0 表示不参与耐久机制）</summary>
        public int MaxDurability => Config.kind == E_EquipKind.Equip && Config.maxDurability > 0 ? Config.maxDurability : 0;

        /// <summary>当前剩余耐久比例（0~1 不参与耐久机制的装备返回1）</summary>
        public float DurabilityRatio
        {
            get
            {
                int max = MaxDurability;
                return max <= 0 ? 1f : (float)Durability / max;
            }
        }

        /// <summary>当前所处的耐久档位（不参与耐久机制的装备恒为完好）</summary>
        public E_EquipDurabilityTier Tier => MaxDurability <= 0 ? E_EquipDurabilityTier.Good : Config.GetTier(Durability);

        /// <summary>是否已满耐久（保养功能据此判断有没有必要保养）</summary>
        public bool IsFullDurability
        {
            get
            {
                int max = MaxDurability;
                return max <= 0 || Durability >= max;
            }
        }

        /// <summary>
        /// 算：一条加成在本件装备当前耐久档位下的实际生效数值
        /// </summary>
        public int GetBonusValue(int baseValue)
        {
            return Config.GetBonusValue(baseValue, Tier);
        }

        /// <summary>
        /// 递减本件装备的耐久（武器随穿戴者行动递减 服装随被其它单位作用递减 最低减到0）
        /// </summary>
        /// <returns>本次递减是否导致耐久档位发生变化（档位变化时穿戴者需要重挂这件装备的加成）</returns>
        public bool Consume(int amount = 1)
        {
            int max = MaxDurability;
            if (max <= 0 || amount <= 0)
                return false;

            int before = Durability;
            int after = before - amount;
            if (after < 0)
                after = 0;
            Durability = after;

            E_EquipDurabilityTier beforeTier = Config.GetTier(before);
            E_EquipDurabilityTier afterTier = Config.GetTier(after);
            if (beforeTier == afterTier)
                return false;
            Debug.Log($"[耐久] [{Name}]耐久 {after}/{max} 进入{TierName(afterTier)}状态 加成保留{Config.GetBonusPercent(afterTier)}%");
            return true;
        }

        /// <summary>
        /// 恢复本件装备的耐久（保养功能使用 上限为总耐久）
        /// </summary>
        /// <returns>实际恢复的耐久点数（已满耐久时返回0）</returns>
        public int Restore(int amount)
        {
            int max = MaxDurability;
            if (max <= 0 || amount <= 0)
                return 0;
            int before = Durability;
            if (before >= max)
                return 0;
            int after = before + amount;
            if (after > max)
                after = max;
            Durability = after;
            Debug.Log($"[耐久] [{Name}]恢复 {after - before} 点耐久（{after}/{max} {TierName(Config.GetTier(after))}）");
            return after - before;
        }

        /// <summary>
        /// 耐久档位的中文文案（供日志与UI展示复用）
        /// </summary>
        public static string TierName(E_EquipDurabilityTier tier)
        {
            switch (tier)
            {
                case E_EquipDurabilityTier.Broken: return "破损";
                case E_EquipDurabilityTier.Worn: return "磨损";
                default: return "完好";
            }
        }

        #endregion

        #region 创建

        /// <summary>
        /// 造：按配置新建一件装备（满耐久 拥有全新的唯一编号）
        /// </summary>
        /// <returns>装备实例；配置为空返回null</returns>
        public static EquipInstance Create(EquipConfig config)
        {
            if (config == null)
                return null;
            return new EquipInstance(config);
        }

        /// <summary>
        /// 造：按配置ID新建一件装备（满耐久 拥有全新的唯一编号）
        /// </summary>
        /// <returns>装备实例；配置不存在返回null</returns>
        public static EquipInstance Create(int equipId)
        {
            EquipConfig config = TBConfigMgr.Instance.GetEquip(equipId);
            if (config == null)
            {
                Debug.LogWarning($"[装备] 装备配置不存在 无法创建实例：{equipId}");
                return null;
            }
            return new EquipInstance(config);
        }

        /// <summary>
        /// 读档用：按配置ID重建一件装备并还原其剩余耐久（Uid 为运行时编号 重建时重新分配）
        /// </summary>
        /// <returns>装备实例；配置不存在返回null</returns>
        public static EquipInstance CreateForLoad(int equipId, int durability)
        {
            EquipInstance equip = Create(equipId);
            if (equip == null)
                return null;
            int max = equip.MaxDurability;
            //参与耐久机制的装备按存档还原剩余耐久（越界值收拢到合法区间）
            if (max > 0)
                equip.Durability = Mathf.Clamp(durability, 0, max);
            return equip;
        }

        #endregion
    }
}

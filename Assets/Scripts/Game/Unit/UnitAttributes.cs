using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 单条属性修改器
    /// 装备、饰品、状态等都通过挂修改器的方式影响单位最终属性，
    /// 便于按来源整体添加/移除（如脱下饰品、战斗结束清空状态类修改）
    /// </summary>
    public class AttributeModifier
    {
        /// <summary>修改的属性类型</summary>
        public E_AttributeType attributeType;

        /// <summary>修改数值（可为负）</summary>
        public int value;

        /// <summary>修改器来源（装备/饰品/状态）</summary>
        public E_ModifierSource source;

        /// <summary>来源标识（装备ID/状态实例ID等，用于精确移除）</summary>
        public object sourceKey;

        public AttributeModifier(E_AttributeType attributeType, int value, E_ModifierSource source, object sourceKey)
        {
            this.attributeType = attributeType;
            this.value = value;
            this.source = source;
            this.sourceKey = sourceKey;
        }
    }

    /// <summary>
    /// 单位属性集
    /// 维护初始四维属性（来自单位配置的逐角色独立配置）和一组修改器，最终属性 = 初始四维 + 所有修改器之和
    /// 装备/饰品的加成全部叠加在初始四维之上；装备可完全脱下，脱下后回落为初始值
    /// 属性含义：
    ///   体力 —— 每回合的最大能量值
    ///   生命 —— 进入关卡时的最大生命值
    ///   法力 —— 进入关卡时的最大法力值
    ///   速度 —— 每回合优先行动的顺序，同时决定闪避概率（每点速度提供固定闪避）
    /// </summary>
    public class UnitAttributes
    {
        /// <summary>每点速度提供的闪避概率（闪避已并入速度 速度越快越难被命中）</summary>
        public const float DodgePerSpeed = 0.025f;

        //初始四维属性值（逐角色配置）
        private Dictionary<E_AttributeType, int> baseValues = new Dictionary<E_AttributeType, int>();

        //当前生效的所有修改器
        private List<AttributeModifier> modifiers = new List<AttributeModifier>();

        /// <summary>
        /// 用单位配置初始化初始四维属性
        /// </summary>
        public UnitAttributes(UnitConfig config)
        {
            baseValues[E_AttributeType.Stamina] = config.stamina;
            baseValues[E_AttributeType.Life] = config.life;
            baseValues[E_AttributeType.Mana] = config.mana;
            baseValues[E_AttributeType.Speed] = config.speed;
        }

        #region 属性读取

        /// <summary>
        /// 获取最终属性值 = 初始四维 + 所有修改器之和（不小于0）
        /// </summary>
        public int Get(E_AttributeType type)
        {
            int value = baseValues.TryGetValue(type, out int baseValue) ? baseValue : 0;
            for (int i = 0; i < modifiers.Count; ++i)
            {
                if (modifiers[i].attributeType == type)
                    value += modifiers[i].value;
            }
            return value < 0 ? 0 : value;
        }

        /// <summary>
        /// 获取初始四维属性值（不含任何修改器加成 供 UI 展示“初始+加成”分解使用）
        /// </summary>
        public int GetBase(E_AttributeType type)
        {
            return baseValues.TryGetValue(type, out int baseValue) ? baseValue : 0;
        }
        
        /// <summary>
        /// 永久修改一项初始四维属性（相当于改写该角色的天赋 不是可清除的修改器）
        /// 由事件的"修改某一角色的某个基础属性"变化驱动（见 WorldStateStore.ApplyAttrDeltas）；
        /// 增减量可为负 结果不低于0
        /// </summary>
        public void ModifyBase(E_AttributeType type, int delta)
        {
            if (delta == 0)
                return;
            int value = GetBase(type) + delta;
            baseValues[type] = value < 0 ? 0 : value;
        }

        /// <summary>
        /// 闪避概率（0~1）：由速度换算（每点速度提供 DodgePerSpeed 的闪避 上限100%）
        /// 速度类加成（装备/饰品/状态）会同时提升行动顺序与闪避
        /// </summary>
        public float DodgeChance
        {
            get
            {
                float chance = Speed * DodgePerSpeed;
                return chance > 1f ? 1f : chance;
            }
        }

        /// <summary>每回合最大能量值（由体力决定）</summary>
        public int MaxEnergy => Get(E_AttributeType.Stamina);

        /// <summary>最大生命值（由生命决定）</summary>
        public int MaxHp => Get(E_AttributeType.Life);

        /// <summary>最大法力值（由法力决定）</summary>
        public int MaxMp => Get(E_AttributeType.Mana);

        /// <summary>速度（决定行动顺序）</summary>
        public int Speed => Get(E_AttributeType.Speed);

        #endregion

        #region 修改器管理

        /// <summary>
        /// 添加一个属性修改器
        /// </summary>
        public void AddModifier(AttributeModifier modifier)
        {
            modifiers.Add(modifier);
        }

        /// <summary>
        /// 移除指定来源标识的所有修改器（如脱下某件饰品）
        /// </summary>
        public void RemoveModifiersByKey(object sourceKey)
        {
            modifiers.RemoveAll(m => Equals(m.sourceKey, sourceKey));
        }

        /// <summary>
        /// 移除指定来源类型的所有修改器（如战斗结束清空所有状态类修改）
        /// </summary>
        public void RemoveModifiersBySource(E_ModifierSource source)
        {
            modifiers.RemoveAll(m => m.source == source);
        }

        #endregion
    }
}

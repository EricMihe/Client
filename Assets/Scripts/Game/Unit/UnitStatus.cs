using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 状态实例（挂在单位身上的一个运行时Buff/Debuff）
    /// 由 StatusConfig 创建，记录剩余延迟回合与剩余持续回合
    /// </summary>
    public class StatusInstance
    {
        //全局自增序号 用于生成唯一实例ID
        private static int nextInstanceId = 1;

        /// <summary>状态实例唯一ID（用作属性修改器的来源标识）</summary>
        public int InstanceId { get; private set; }

        /// <summary>状态配置</summary>
        public StatusConfig Config { get; private set; }

        /// <summary>
        /// 剩余延迟回合：大于0时本回合不结算效果，每回合开始减1
        /// “下n个回合的效果”初始为1，“n个回合的效果”初始为0
        /// </summary>
        public int DelayRounds { get; private set; }

        /// <summary>剩余持续回合数（每次结算后减1，为0时状态移除）</summary>
        public int RemainRounds { get; private set; }

        /// <summary>属性修改类状态是否已把修改器挂到单位身上</summary>
        public bool ModifierApplied { get; set; }

        public StatusInstance(StatusConfig config)
        {
            InstanceId = nextInstanceId++;
            Config = config;
            DelayRounds = config.startNextRound ? 1 : 0;
            RemainRounds = config.durationRounds;
        }

        /// <summary>
        /// 回合开始时推进一次状态计时
        /// </summary>
        /// <returns>本回合是否应结算该状态的效果</returns>
        public bool TickRound()
        {
            if (DelayRounds > 0)
            {
                --DelayRounds;
                return false;
            }
            --RemainRounds;
            return true;
        }

        /// <summary>状态是否已结束（应从单位身上移除）</summary>
        public bool IsFinished => DelayRounds <= 0 && RemainRounds <= 0;
    }

    /// <summary>
    /// 单位身上的状态容器
    /// 负责状态的添加、每回合开始时的统一结算、战斗结束时的清空
    /// 状态效果统一在每回合开始时发生
    /// </summary>
    public class UnitStatusContainer
    {
        //持有该容器的单位
        private BattleUnit owner;

        //当前身上的所有状态实例
        private List<StatusInstance> statuses = new List<StatusInstance>();

        /// <summary>当前所有状态（只读，供UI展示）</summary>
        public IReadOnlyList<StatusInstance> All => statuses;

        public UnitStatusContainer(BattleUnit owner)
        {
            this.owner = owner;
        }

        /// <summary>
        /// 给单位附加一个状态
        /// </summary>
        /// <param name="statusId">状态配置ID</param>
        public void AddStatus(int statusId)
        {
            StatusConfig config = TBConfigMgr.Instance.GetStatus(statusId);
            if (config == null)
                return;

            StatusInstance instance = new StatusInstance(config);
            statuses.Add(instance);

            //属性修改类状态：附加时立刻挂上属性修改器 生效期间持续影响属性
            if (config.effectType == E_StatusEffectType.AttributeModify)
            {
                owner.Attributes.AddModifier(new AttributeModifier(
                    config.attributeType, config.value, E_ModifierSource.Status, instance.InstanceId));
                instance.ModifierApplied = true;
            }

            Debug.Log($"[状态] {owner.Name} 获得状态[{config.name}] 持续{config.durationRounds}回合" +
                      (config.startNextRound ? "（下回合开始生效）" : ""));
        }

        /// <summary>
        /// 每回合开始时结算所有状态效果，并移除到期状态
        /// </summary>
        public void OnRoundStart()
        {
            //倒序遍历 便于安全移除
            for (int i = statuses.Count - 1; i >= 0; --i)
            {
                StatusInstance status = statuses[i];

                //推进计时 判断本回合是否结算
                if (status.TickRound())
                {
                    switch (status.Config.effectType)
                    {
                        case E_StatusEffectType.Damage:
                            //持续伤害类（如中毒每回合扣血）不受闪避影响
                            owner.TakeDamage(status.Config.value, ignoreDodge: true);
                            Debug.Log($"[状态] {owner.Name} 受到状态[{status.Config.name}]伤害 {status.Config.value}");
                            break;
                        case E_StatusEffectType.Heal:
                            owner.Heal(status.Config.value);
                            Debug.Log($"[状态] {owner.Name} 受到状态[{status.Config.name}]治疗 {status.Config.value}");
                            break;
                        case E_StatusEffectType.AttributeModify:
                            //属性修改类在附加时已生效 此处仅推进持续时间
                            break;
                    }
                }

                //到期移除状态（属性修改类需同步摘掉修改器）
                if (status.IsFinished)
                {
                    RemoveStatusAt(i);
                    Debug.Log($"[状态] {owner.Name} 的状态[{status.Config.name}]已结束");
                }
            }
        }

        /// <summary>
        /// 清空所有状态（每场战斗结束后所有临时状态消失）
        /// </summary>
        public void Clear()
        {
            for (int i = statuses.Count - 1; i >= 0; --i)
                RemoveStatusAt(i);
        }

        //移除指定下标的状态 并清理其挂载的属性修改器
        private void RemoveStatusAt(int index)
        {
            StatusInstance status = statuses[index];
            if (status.ModifierApplied)
                owner.Attributes.RemoveModifiersByKey(status.InstanceId);
            statuses.RemoveAt(index);
        }
    }
}

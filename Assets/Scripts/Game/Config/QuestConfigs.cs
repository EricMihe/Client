using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 一条任务目标（一个任务可配置多条目标 全部达成才算任务完成）
    /// </summary>
    [System.Serializable]
    public class QuestGoal
    {
        /// <summary>目标类型（决定进度统计方式 见 E_QuestGoalType）</summary>
        public E_QuestGoalType goalType;

        /// <summary>
        /// 目标对象的配置ID（含义随目标类型变化：敌方单位/副本/道具/角色单位ID 0表示任意）
        /// Custom 类型时为业务自定义的事件ID（与 QuestMgr.Notify 上报的ID对应）
        /// </summary>
        public int targetId;

        /// <summary>需求数量（ReachLevel 类型时表示目标等级）</summary>
        public int count = 1;

        public QuestGoal() { }

        public QuestGoal(E_QuestGoalType goalType, int targetId, int count)
        {
            this.goalType = goalType;
            this.targetId = targetId;
            this.count = count;
        }
    }

    /// <summary>
    /// 一条任务道具奖励（道具ID + 数量）
    /// </summary>
    [System.Serializable]
    public class QuestRewardItem
    {
        /// <summary>奖励的道具配置ID</summary>
        public int itemId;

        /// <summary>奖励数量</summary>
        public int count = 1;

        public QuestRewardItem() { }

        public QuestRewardItem(int itemId, int count)
        {
            this.itemId = itemId;
            this.count = count;
        }
    }

    /// <summary>
    /// 任务配置
    /// 常见RPG任务的最小配置结构：前置解锁 → 接取 → 达成多条目标 → 交付领取奖励；
    /// 交付奖励支持金币/团队全员经验/道具/装备饰品四类
    /// </summary>
    [System.Serializable]
    public class QuestConfig
    {
        /// <summary>任务唯一ID</summary>
        public int id;

        /// <summary>任务名称</summary>
        public string name;

        /// <summary>任务描述（供任务板/详情UI展示）</summary>
        public string tips;

        /// <summary>任务大类（主线/支线/日常）</summary>
        public E_QuestType type;

        /// <summary>是否自动接取（前置满足后无需玩家操作直接进入进行中 常用于主线）</summary>
        public bool autoAccept;

        /// <summary>前置任务ID列表（全部交付后本任务才可接取 空表示无前置）</summary>
        public List<int> preQuestIds = new List<int>();

        /// <summary>前置游戏事件ID列表（全部触发后本任务才可接取 空表示无要求 与前置任务是"且"的关系 见 GameEventMgr.IsTriggered）</summary>
        public List<int> preEventIds = new List<int>();

        /// <summary>
        /// 是否需要先被投放才能接取（true=本任务默认不在任务板上
        /// 必须由事件的"某一任务出现"变化投放后才可接取 见 E_EventChangeType.QuestAppear）
        /// </summary>
        public bool requireAppear;

        /// <summary>任务目标列表（全部达成才可交付）</summary>
        public List<QuestGoal> goals = new List<QuestGoal>();

        /// <summary>交付奖励：金币（0表示不奖励）</summary>
        public int rewardGold;

        /// <summary>交付奖励：团队全员经验（0表示不奖励 走角色经验入口 升级自动习得技能）</summary>
        public int rewardExp;

        /// <summary>交付奖励：道具列表（材料按组叠加入仓库 消耗品一件占一格）</summary>
        public List<QuestRewardItem> rewardItems = new List<QuestRewardItem>();

        /// <summary>
        /// 交付奖励：装备/饰品配置ID列表（每个ID新建一件独立实例：
        /// 饰品存入仓库饰品栏 装备存入其专属角色的装备箱页签）
        /// </summary>
        public List<int> rewardEquipIds = new List<int>();
    }
}

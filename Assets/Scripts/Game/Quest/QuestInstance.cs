using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 一条已接取任务的运行时实例
    /// 维护各条目标的达成进度：
    ///   击杀/通关/自定义目标为累计计数（由 QuestMgr 在事件钩子中上报累加）；
    ///   收集道具/角色练级目标为实时统计（每次查询时按仓库持有量/成员等级现算 不做累计）；
    ///   接取即达成目标恒为满进度（接取的那一刻就满足 QuestMgr.Accept 随即广播达成）
    /// </summary>
    public class QuestInstance
    {
        /// <summary>任务配置</summary>
        public QuestConfig Config { get; private set; }

        /// <summary>是否已交付（奖励已发放）</summary>
        public bool IsDelivered { get; private set; }

        /// <summary>是否已广播过“任务达成”事件（避免进度反复触顶时重复广播）</summary>
        public bool CompletedAnnounced { get; set; }

        //各条目标的累计进度（与 Config.goals 一一对应 实时统计类目标不使用该计数）
        private int[] progress;

        public QuestInstance(QuestConfig config)
        {
            Config = config;
            progress = new int[config.goals.Count];
        }

        /// <summary>任务当前状态（已交付/已达成待交付/进行中）</summary>
        public E_QuestState State
        {
            get
            {
                if (IsDelivered)
                    return E_QuestState.Delivered;
                return IsAllGoalsDone ? E_QuestState.Completed : E_QuestState.InProgress;
            }
        }

        /// <summary>是否所有目标都已达成（可交付）</summary>
        public bool IsAllGoalsDone
        {
            get
            {
                for (int i = 0; i < Config.goals.Count; ++i)
                    if (GetProgress(i) < Config.goals[i].count)
                        return false;
                return true;
            }
        }

        /// <summary>
        /// 获取指定目标的当前进度（不超过需求数量）
        /// 收集道具按仓库当前持有量、角色练级按符合条件成员的最高等级实时统计
        /// </summary>
        /// <param name="goalIndex">目标下标（对应 Config.goals）</param>
        public int GetProgress(int goalIndex)
        {
            if (goalIndex < 0 || goalIndex >= Config.goals.Count)
                return 0;
            QuestGoal goal = Config.goals[goalIndex];
            switch (goal.goalType)
            {
                //收集道具：按仓库当前持有量实时统计（中途卖掉/消耗会回退进度）
                case E_QuestGoalType.CollectItem:
                    return Mathf.Min(TeamMgr.Instance.Warehouse.GetCount(goal.targetId), goal.count);
                //角色练级：取符合条件成员（targetId为0时任意成员）的最高等级
                case E_QuestGoalType.ReachLevel:
                {
                    int maxLevel = 0;
                    var members = TeamMgr.Instance.Members;
                    for (int i = 0; i < members.Count; ++i)
                    {
                        if (goal.targetId != 0 && members[i].Config.id != goal.targetId)
                            continue;
                        if (members[i].LevelInfo.Level > maxLevel)
                            maxLevel = members[i].LevelInfo.Level;
                    }
                    return Mathf.Min(maxLevel, goal.count);
                }
                //接取即达成：进度恒等于要求数（不查任何外部状态 也不走累计上报 接取的那一刻就已满足 见 QuestMgr.Accept 的即时达成检查）
                case E_QuestGoalType.AutoCompleteOnAccept:
                    return goal.count;
                //击杀/通关/自定义：累计计数
                default:
                    return progress[goalIndex];
            }
        }

        /// <summary>
        /// 上报一次进度（仅累计计数类目标响应 实时统计类目标忽略）
        /// 目标的 targetId 为0时表示任意对象 任何上报都计入
        /// </summary>
        /// <param name="goalType">发生的目标类型</param>
        /// <param name="targetId">发生的目标对象配置ID</param>
        /// <param name="count">本次累加的次数</param>
        /// <returns>是否有目标的进度发生了变化</returns>
        public bool AddProgress(E_QuestGoalType goalType, int targetId, int count)
        {
            if (IsDelivered || count <= 0)
                return false;

            bool changed = false;
            for (int i = 0; i < Config.goals.Count; ++i)
            {
                QuestGoal goal = Config.goals[i];
                //实时统计类与接取即达成类目标都不走累计上报（前者每次查询时现算 后者在接取时就已满足）
                if (goal.goalType == E_QuestGoalType.CollectItem || goal.goalType == E_QuestGoalType.ReachLevel
                    || goal.goalType == E_QuestGoalType.AutoCompleteOnAccept)
                    continue;
                if (goal.goalType != goalType)
                    continue;
                if (goal.targetId != 0 && goal.targetId != targetId)
                    continue;
                if (progress[i] >= goal.count)
                    continue;
                progress[i] = Mathf.Min(progress[i] + count, goal.count);
                changed = true;
            }
            return changed;
        }

        /// <summary>
        /// 标记任务已交付（由 QuestMgr 在奖励发放完毕后调用）
        /// </summary>
        public void MarkDelivered() => IsDelivered = true;

        /// <summary>
        /// 读档用：直写各条目标的累计进度与达成广播标记
        /// 实时统计类目标（收集道具/角色练级）读档后按现状现算 存入的计数不生效；
        /// 存档进度条数与当前配置目标数不一致时（配置改版）按下标能对上多少还原多少
        /// </summary>
        /// <param name="savedProgress">存档中的各条目标累计进度（与存档时的 goals 一一对应）</param>
        /// <param name="completedAnnounced">存档时是否已广播过"任务达成"</param>
        public void LoadProgress(IReadOnlyList<int> savedProgress, bool completedAnnounced)
        {
            if (savedProgress != null)
            {
                int count = Mathf.Min(savedProgress.Count, progress.Length);
                for (int i = 0; i < count; ++i)
                    progress[i] = Mathf.Clamp(savedProgress[i], 0, Config.goals[i].count);
            }
            CompletedAnnounced = completedAnnounced;
        }

        /// <summary>
        /// 指定目标的进度描述（供任务板/日志展示 如“击杀[野狼] 2/3”）
        /// </summary>
        /// <param name="goalIndex">目标下标（对应 Config.goals）</param>
        public string GoalDesc(int goalIndex)
        {
            if (goalIndex < 0 || goalIndex >= Config.goals.Count)
                return string.Empty;
            QuestGoal goal = Config.goals[goalIndex];
            string current = $"{GetProgress(goalIndex)}/{goal.count}";
            switch (goal.goalType)
            {
                case E_QuestGoalType.KillEnemy:
                    return goal.targetId == 0
                        ? $"击杀任意敌人 {current}"
                        : $"击杀[{TBConfigMgr.Instance.GetUnit(goal.targetId)?.name}] {current}";
                case E_QuestGoalType.ClearDungeon:
                    return goal.targetId == 0
                        ? $"通关任意副本 {current}"
                        : $"通关副本[{TBConfigMgr.Instance.GetDungeon(goal.targetId)?.name}] {current}";
                case E_QuestGoalType.CollectItem:
                    return $"收集[{TBConfigMgr.Instance.GetItem(goal.targetId)?.name}] {current}（交付时收走）";
                case E_QuestGoalType.ReachLevel:
                    string who = goal.targetId == 0 ? "任意成员" : TBConfigMgr.Instance.GetUnit(goal.targetId)?.name;
                    return $"[{who}]等级达到{goal.count}级 当前{GetProgress(goalIndex)}级";
                case E_QuestGoalType.AutoCompleteOnAccept:
                    return $"接取即达成 {current}（到承接该任务的NPC处交互即可交付）";
                default:
                    return $"完成指定事件（{goal.targetId}） {current}";
            }
        }
    }
}

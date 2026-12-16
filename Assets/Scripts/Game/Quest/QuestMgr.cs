using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 任务管理器
    /// 标准RPG任务事件流程：前置解锁 → 接取（主线可自动接取）→ 目标进度追踪 → 达成 → 交付领取奖励；
    /// 进度追踪通过挂接现有系统事件驱动（战斗结束统计击杀、副本结束统计通关），
    /// 收集/练级类目标按仓库持有量与成员等级实时统计，
    /// 其它业务节点（对话/探索等）可调用 Notify 上报自定义事件进度；
    /// 使用前需在配置注册完成后调用一次 Init 挂接事件（见 TBDebugView.Start）
    /// </summary>
    public class QuestMgr : BaseManager<QuestMgr>
    {
        //已接取的任务实例（含已达成待交付的 不含已交付的）
        private List<QuestInstance> activeQuests = new List<QuestInstance>();

        //已交付归档的任务ID集合（作为后续任务的前置判断依据）
        private HashSet<int> deliveredIds = new HashSet<int>();

        //是否已完成事件挂接（避免重复订阅）
        private bool inited;

        #region 对外事件（供UI监听）

        /// <summary>任务被接取事件</summary>
        public event Action<QuestInstance> OnQuestAccepted;

        /// <summary>任务进度变化事件</summary>
        public event Action<QuestInstance> OnQuestProgressChanged;

        /// <summary>任务达成事件（所有目标完成 等待交付）</summary>
        public event Action<QuestInstance> OnQuestCompleted;

        /// <summary>任务交付事件（奖励已发放）</summary>
        public event Action<QuestInstance> OnQuestDelivered;

        #endregion

        private QuestMgr() { }

        #region 初始化与重置

        /// <summary>
        /// 初始化任务系统：挂接战斗/副本事件驱动进度追踪 并自动接取已解锁的自动任务
        /// 需在配置注册（TBDemoData.Install）完成后调用一次 重复调用只补做自动接取
        /// </summary>
        public void Init()
        {
            if (!inited)
            {
                inited = true;
                BattleMgr.Instance.OnBattleEnded += OnBattleEnded;
                DungeonMgr.Instance.OnDungeonEnded += OnDungeonEnded;
                //游戏事件触发可能解锁以其为前置的自动任务 补做一次自动接取
                GameEventMgr.Instance.OnEventTriggered += OnGameEventTriggered;
            }
            AutoAcceptQuests();
        }

        /// <summary>
        /// 清空全部任务进度与归档（重新加载配置表/重开存档用 事件挂接保留）
        /// </summary>
        public void Clear()
        {
            activeQuests.Clear();
            deliveredIds.Clear();
        }

        #endregion

        #region 查询接口

        /// <summary>已接取的任务列表（只读 含已达成待交付的）</summary>
        public IReadOnlyList<QuestInstance> ActiveQuests => activeQuests;

        /// <summary>已交付归档的任务ID集合（只读 写档用）</summary>
        public IReadOnlyCollection<int> DeliveredIds => deliveredIds;

        /// <summary>指定任务是否已交付归档</summary>
        public bool IsDelivered(int questId) => deliveredIds.Contains(questId);

        /// <summary>
        /// 获取指定任务在玩家视角下的状态（未注册的任务视为不可接取）
        /// </summary>
        public E_QuestState GetState(int questId)
        {
            if (deliveredIds.Contains(questId))
                return E_QuestState.Delivered;
            QuestInstance quest = FindActive(questId);
            if (quest != null)
                return quest.State;
            QuestConfig config = TBConfigMgr.Instance.GetQuest(questId);
            if (config == null)
                return E_QuestState.Locked;
            return IsUnlocked(config) ? E_QuestState.Acceptable : E_QuestState.Locked;
        }

        /// <summary>
        /// 收集当前可接取的任务配置列表（前置已满足且未接取未交付 供任务板展示）
        /// </summary>
        public List<QuestConfig> GetAcceptableQuests()
        {
            List<QuestConfig> result = new List<QuestConfig>();
            foreach (var pair in TBConfigMgr.Instance.AllQuests)
            {
                if (GetState(pair.Key) == E_QuestState.Acceptable)
                    result.Add(pair.Value);
            }
            //按ID排序保证展示顺序稳定
            result.Sort((a, b) => a.id.CompareTo(b.id));
            return result;
        }

        //在已接取列表中查找指定任务
        private QuestInstance FindActive(int questId)
        {
            for (int i = 0; i < activeQuests.Count; ++i)
                if (activeQuests[i].Config.id == questId)
                    return activeQuests[i];
            return null;
        }

        //前置条件是否全部满足（需“出现”的任务已出现 且前置任务全部交付 且前置游戏事件全部触发）
        private bool IsUnlocked(QuestConfig config)
        {
            //标了需要出现的任务：必须先由事件的“某一任务出现”变化投下才上任务板
            if (config.requireAppear && !WorldStateStore.Instance.GetSwitch(WorldStateKey.QuestAppear(config.id)))
                return false;
            for (int i = 0; i < config.preQuestIds.Count; ++i)
                if (!deliveredIds.Contains(config.preQuestIds[i]))
                    return false;
            //前置事件：全部触发过才解锁（如"看过长老的嘱托过场后 才能接长老的托付"）
            for (int i = 0; i < config.preEventIds.Count; ++i)
                if (!GameEventMgr.Instance.IsTriggered(config.preEventIds[i]))
                    return false;
            return true;
        }

        #endregion

        #region 接取与放弃

        /// <summary>
        /// 接取一个任务（须处于可接取状态）
        /// </summary>
        /// <returns>接取出的任务实例；不可接取时返回null</returns>
        public QuestInstance Accept(int questId)
        {
            if (GetState(questId) != E_QuestState.Acceptable)
            {
                Debug.Log($"[任务] 任务{questId}当前不可接取");
                return null;
            }

            QuestConfig config = TBConfigMgr.Instance.GetQuest(questId);
            QuestInstance quest = new QuestInstance(config);
            activeQuests.Add(quest);
            Debug.Log($"[任务] 接取任务[{config.name}]");
            OnQuestAccepted?.Invoke(quest);
            //收集/练级类目标可能在接取时就已满足 立即检查达成
            AnnounceIfCompleted(quest);
            return quest;
        }

        /// <summary>
        /// 放弃一个已接取的任务（回到可接取状态 累计进度作废）
        /// </summary>
        public bool Abandon(int questId)
        {
            QuestInstance quest = FindActive(questId);
            if (quest == null)
                return false;
            activeQuests.Remove(quest);
            Debug.Log($"[任务] 放弃任务[{quest.Config.name}]");
            return true;
        }

        //自动接取所有已解锁的自动任务（初始化与每次交付后调用 驱动主线任务链）
        private void AutoAcceptQuests()
        {
            //先收集再接取 避免接取过程修改遍历中的配置字典
            List<int> toAccept = new List<int>();
            foreach (var pair in TBConfigMgr.Instance.AllQuests)
            {
                if (pair.Value.autoAccept && GetState(pair.Key) == E_QuestState.Acceptable)
                    toAccept.Add(pair.Key);
            }
            toAccept.Sort();
            for (int i = 0; i < toAccept.Count; ++i)
                Accept(toAccept[i]);
        }

        #endregion

        #region 进度追踪

        /// <summary>
        /// 上报一次任务进度（累计计数类目标 KillEnemy/ClearDungeon/Custom）
        /// 战斗与副本进度由本管理器自动挂接上报；
        /// 其它业务节点（如对话/探索）达成时调用本方法上报 Custom 事件即可接入任务系统
        /// </summary>
        /// <param name="goalType">发生的目标类型</param>
        /// <param name="targetId">发生的目标对象配置ID（Custom 时为业务自定义事件ID）</param>
        /// <param name="count">本次累加的次数</param>
        public void Notify(E_QuestGoalType goalType, int targetId, int count = 1)
        {
            for (int i = 0; i < activeQuests.Count; ++i)
            {
                QuestInstance quest = activeQuests[i];
                if (!quest.AddProgress(goalType, targetId, count))
                    continue;
                OnQuestProgressChanged?.Invoke(quest);
                AnnounceIfCompleted(quest);
            }
        }

        //战斗结束钩子：按本场阵亡（且无剩余生命）的敌方单位逐个上报击杀
        private void OnBattleEnded(bool victory)
        {
            BattleField field = BattleMgr.Instance.Field;
            if (field == null)
                return;
            for (int i = 0; i < field.EnemyUnits.Count; ++i)
            {
                EnemyUnit enemy = field.EnemyUnits[i];
                //多条生命的单位只有全部生命耗尽（不在待复活中）才算被击杀
                if (!enemy.IsInBattle)
                    Notify(E_QuestGoalType.KillEnemy, enemy.Config.id);
            }
        }

        //副本结束钩子：通关成功（撤退返回大厅）上报一次通关
        private void OnDungeonEnded(bool success)
        {
            if (!success)
                return;
            DungeonConfig config = DungeonMgr.Instance.Config;
            if (config != null)
                Notify(E_QuestGoalType.ClearDungeon, config.id);
        }

        //游戏事件触发钩子：事件可能是某些任务的前置条件（preEventIds）触发后补做自动接取
        private void OnGameEventTriggered(GameEventConfig config)
        {
            AutoAcceptQuests();
        }

        //任务首次达成时广播达成事件（进行中→达成的时机通知 供UI弹提示）
        private void AnnounceIfCompleted(QuestInstance quest)
        {
            if (quest.CompletedAnnounced || !quest.IsAllGoalsDone)
                return;
            quest.CompletedAnnounced = true;
            Debug.Log($"[任务] 任务[{quest.Config.name}]已达成 可交付领取奖励");
            OnQuestCompleted?.Invoke(quest);
        }

        #endregion

        #region 交付与奖励

        /// <summary>
        /// 交付一个已达成的任务：收走收集类目标的上交道具 → 发放奖励 → 归档 → 解锁后续自动任务
        /// 道具/装备奖励存放处格子不够时能收多少收多少（放不下的部分丢失并给出警告日志 金币经验不受影响）
        /// </summary>
        /// <returns>是否交付成功（未接取/目标未全部达成都返回false）</returns>
        public bool Deliver(int questId)
        {
            QuestInstance quest = FindActive(questId);
            if (quest == null)
            {
                Debug.Log($"[任务] 任务{questId}未接取 无法交付");
                return false;
            }
            if (!quest.IsAllGoalsDone)
            {
                Debug.Log($"[任务] 任务[{quest.Config.name}]目标尚未全部达成 无法交付");
                return false;
            }

            QuestConfig config = quest.Config;
            //收集类目标：交付时从仓库收走上交的道具
            for (int i = 0; i < config.goals.Count; ++i)
            {
                QuestGoal goal = config.goals[i];
                if (goal.goalType == E_QuestGoalType.CollectItem)
                    TeamMgr.Instance.Warehouse.RemoveItems(goal.targetId, goal.count);
            }

            GrantRewards(config);

            //归档：移出进行中列表 计入已交付集合
            quest.MarkDelivered();
            activeQuests.Remove(quest);
            deliveredIds.Add(config.id);
            Debug.Log($"[任务] 任务[{config.name}]交付完成");
            OnQuestDelivered?.Invoke(quest);

            //交付可能解锁后续任务 补做一次自动接取（驱动主线任务链）
            AutoAcceptQuests();
            return true;
        }

        //发放交付奖励（金币/团队全员经验/道具/装备饰品）
        private void GrantRewards(QuestConfig config)
        {
            //金币入账
            if (config.rewardGold > 0)
                TeamMgr.Instance.AddGold(config.rewardGold);

            //团队全员经验（走角色经验入口 升级自动习得新达等级要求的技能招式）
            if (config.rewardExp > 0)
            {
                var members = TeamMgr.Instance.Members;
                for (int i = 0; i < members.Count; ++i)
                    members[i].AddExp(config.rewardExp);
            }

            //道具奖励：材料按组叠加入仓库 消耗品一件占一格（格子不够时能收多少收多少）
            for (int i = 0; i < config.rewardItems.Count; ++i)
            {
                QuestRewardItem reward = config.rewardItems[i];
                int stored = TeamMgr.Instance.Warehouse.AddItem(reward.itemId, reward.count);
                if (stored < reward.count)
                    Debug.LogWarning($"[任务] 仓库格子不足 奖励[{TBConfigMgr.Instance.GetItem(reward.itemId)?.name}]只收下{stored}/{reward.count}件 其余丢失");
            }

            //装备/饰品奖励：每个ID新建一件独立实例 饰品入仓库饰品栏 装备入其主人的装备箱页签
            for (int i = 0; i < config.rewardEquipIds.Count; ++i)
            {
                EquipInstance equip = EquipInstance.Create(config.rewardEquipIds[i]);
                if (equip == null)
                    continue;
                bool stored = equip.Kind == E_EquipKind.Trinket
                    ? TeamMgr.Instance.Warehouse.AddTrinket(equip)
                    : TeamMgr.Instance.EquipBox.AddEquip(equip.OwnerUnitId, equip);
                if (!stored)
                    Debug.LogWarning($"[任务] 存放处格子不足 奖励[{equip.Name}]丢失");
            }
        }

        #endregion

        #region 存档读档支持

        /// <summary>
        /// 读档用：按任务ID直接重建一条进行中任务实例（绕过解锁校验 不广播接取事件 不做自动接取）
        /// 进度由调用方拿到实例后走 QuestInstance.LoadProgress 还原
        /// </summary>
        /// <returns>重建出的任务实例；配置不存在（配置改版删除）返回null并跳过该条</returns>
        public QuestInstance LoadActiveQuest(int questId)
        {
            QuestConfig config = TBConfigMgr.Instance.GetQuest(questId);
            if (config == null)
            {
                Debug.LogWarning($"[任务] 读档跳过：任务配置{questId}不存在");
                return null;
            }
            QuestInstance quest = new QuestInstance(config);
            activeQuests.Add(quest);
            return quest;
        }

        /// <summary>
        /// 读档用：登记一条已交付归档的任务ID（不发奖励 不广播事件）
        /// </summary>
        public void LoadDeliveredId(int questId)
        {
            deliveredIds.Add(questId);
        }

        #endregion
    }
}

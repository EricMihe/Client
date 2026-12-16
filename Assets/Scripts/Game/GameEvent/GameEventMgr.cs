using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 一条待播剧本（待播队列的元素 演出本身只是事件的一种变化 见 E_EventChangeType.PlayScript）
    /// </summary>
    public class PendingScript
    {
        /// <summary>要演出的剧本配置ID</summary>
        public int scriptId;

        /// <summary>投放这条演出的事件配置ID（0=非事件投放 如GM直接排入 用于播完后上报"事件演出播完"）</summary>
        public int sourceEventId;

        /// <summary>演出时机（取自剧本配置 决定本条在哪条队列里 出队时也据此定位 见 E_ScriptPlayTiming）</summary>
        public E_ScriptPlayTiming timing;
    }

    /// <summary>
    /// 游戏事件管理器（世界事实的账本与事件触发中枢）
    /// 三段分工：
    ///   ① 上报——各系统把发生的事实上报进来（Notify），事实累加进事实计数表（EventFactCounter）；
    ///   ② 匹配——凡条件树里用到该上报类型的事件都重新求值一遍条件树
    ///            （单条件/任一满足/全部满足 可任意嵌套叠加 见 EventConditionNode），满足即触发；
    ///   ③ 变化——触发后按配置逐条执行变化（见 EventChangeExecutor）：
    ///            声明式变化写进世界状态档案供各系统按需自取，命令式变化立即调下游接口，
    ///            剧本演出只是其中一种变化（按剧本配的时机登记到大厅/即时两条待播队列 见 E_ScriptPlayTiming）；
    /// 本管理器不持有任何业务系统的状态 也不被业务系统指挥 只记账与匹配；
    /// 使用前需在配置注册完成后调用一次 Init 挂接上游广播点（见 TBDebugView.Start）
    /// </summary>
    public class GameEventMgr : BaseManager<GameEventMgr>
    {
        /// <summary>一次上报引发的连锁上报步数上限（防止配置成环时死循环 超出即中断并告警）</summary>
        public const int MaxChainSteps = 256;

        /// <summary>条件树的最大求值深度（防止 childIndices 配置成环 超出即视为不满足并告警）</summary>
        public const int MaxConditionDepth = 32;

        //事实计数表（条件树求值的唯一数据来源）
        private EventFactCounter facts = new EventFactCounter();

        //已触发过的事件ID集合（once事件的去重依据 也供各系统 IsTriggered 查询）
        private HashSet<int> triggeredIds = new HashSet<int>();

        //大厅待播队列（剧本配为大厅演出时进这里 只在非副本运行时消费 回大厅后依次演出）
        private Queue<PendingScript> pendingScripts = new Queue<PendingScript>();

        //即期待播队列（剧本配为即时演出时进这里 优先消费且不受副本门控 触发当帧就演）
        private Queue<PendingScript> immediateScripts = new Queue<PendingScript>();

        //副本内暂存的上报（"通关才算"语义：通关成功时统一转正上报 失败作废 见 NotifyOnDungeonSuccess）
        private List<(E_GameEventTriggerType reportType, int targetId, int subTargetId, int amount)> dungeonStaged
            = new List<(E_GameEventTriggerType, int, int, int)>();

        //待处理的上报（变化里再上报时排到队尾串行处理 避免触发过程中递归重入）
        private Queue<(E_GameEventTriggerType reportType, int targetId, int subTargetId, int amount)> notifyQueue
            = new Queue<(E_GameEventTriggerType, int, int, int)>();

        //是否正在处理上报队列（重入标记）
        private bool processing;

        //"上报类型 → 条件树里用到它的事件"索引（每次上报只重新求值相关事件 不全表扫描）
        private Dictionary<E_GameEventTriggerType, List<GameEventConfig>> typeIndex
            = new Dictionary<E_GameEventTriggerType, List<GameEventConfig>>();

        //建索引时的事件配置条数（配置数变动时自动重建索引）
        private int indexedEventCount = -1;

        //是否已完成上游挂接（避免重复订阅）
        private bool inited;

        /// <summary>事件触发时广播（记完档案、执行完变化后通知 供UI弹提示/埋点等）</summary>
        public event Action<GameEventConfig> OnEventTriggered;

        /// <summary>一条待播剧本演出完毕出队时广播（参数：刚播完的剧本 供存档系统补档 避免已播剧本滞留存档导致读档重播）</summary>
        public event Action<PendingScript> OnScriptFinished;

        private GameEventMgr() { }

        #region 初始化与重置

        /// <summary>
        /// 初始化：挂接各系统的上游广播点 把"世界里发生了什么"汇流成事实上报
        /// 需在配置注册（TBDemoData.Install）完成后调用一次
        /// </summary>
        public void Init()
        {
            if (inited)
                return;
            inited = true;

            //副本：进入/通关/失败/房间进出/偶遇房间的业务成果
            DungeonMgr.Instance.OnDungeonStarted += OnDungeonStarted;
            DungeonMgr.Instance.OnDungeonEnded += OnDungeonEnded;
            DungeonMgr.Instance.OnRoomEntered += OnRoomEntered;
            DungeonMgr.Instance.OnRoomExited += OnRoomExited;
            DungeonMgr.Instance.OnEventRoomEntered += OnEventRoomEntered;

            //战斗：本场被击败的敌方单位
            BattleMgr.Instance.OnBattleEnded += OnBattleEnded;

            //任务：达成与交付
            QuestMgr.Instance.OnQuestCompleted += OnQuestCompleted;
            QuestMgr.Instance.OnQuestDelivered += OnQuestDelivered;

            //团队：成员加入与暂时离队
            TeamMgr.Instance.OnMemberJoined += OnMemberJoined;
            TeamMgr.Instance.OnMemberLeft += OnMemberLeft;

            //仓库：道具与货币的入库出库、饰品入库出库
            Warehouse warehouse = TeamMgr.Instance.Warehouse;
            warehouse.OnItemAdded += OnItemAdded;
            warehouse.OnItemRemoved += OnItemRemoved;
            warehouse.OnGoldGained += OnGoldGained;
            warehouse.OnGoldSpent += OnGoldSpent;
            warehouse.OnTrinketAdded += OnTrinketAdded;
            warehouse.OnTrinketRemoved += OnTrinketRemoved;

            //装备箱：装备入库出库
            TeamMgr.Instance.EquipBox.OnEquipAdded += OnEquipAdded;
            TeamMgr.Instance.EquipBox.OnEquipRemoved += OnEquipRemoved;

            //角色：达到等级、习得技能招式（静态口子 见 PlayerUnit.OnAnyLevelReached）
            PlayerUnit.OnAnyLevelReached += OnUnitLevelReached;
            PlayerUnit.OnAnySkillLearned += OnUnitSkillLearned;
        }

        /// <summary>
        /// 清空事实计数/触发记录/待播剧本（重新加载配置表/重开存档用 上游挂接保留）
        /// 注意：世界状态档案由 WorldStateStore 自己清（两者一起构成事件系统的存档范围）
        /// </summary>
        public void Clear()
        {
            facts.Clear();
            triggeredIds.Clear();
            pendingScripts.Clear();
            immediateScripts.Clear();
            dungeonStaged.Clear();
            notifyQueue.Clear();
            processing = false;
        }

        #endregion

        #region 上报与触发

        /// <summary>指定事件是否已触发过（可用作解锁/剧情推进的判定依据）</summary>
        public bool IsTriggered(int eventId) => triggeredIds.Contains(eventId);

        /// <summary>已触发过的全部事件ID（只读 写档用）</summary>
        public IReadOnlyCollection<int> AllTriggeredIds => triggeredIds;

        /// <summary>
        /// 查：某一事实的累计发生次数（供GM面板与业务侧直接查"打了多少只狼"这类问题）
        /// targetId/subTargetId 填0表示该维度任意（对该维度求和）
        /// </summary>
        public int GetFactCount(E_GameEventTriggerType reportType, int targetId, int subTargetId = 0)
            => facts.GetCount(reportType, targetId, subTargetId);

        /// <summary>
        /// 上报一次事实：累加事实计数表 并重新求值所有用到该上报类型的事件条件树
        /// 副本/战斗/任务/团队/仓库/装备箱/角色等上游广播点由本管理器自动挂接上报（见 Init）；
        /// 其它业务节点（如对话选项/场景交互）可直接调用本方法上报（Custom 或任一具体类型）；
        /// 触发过程中产生的新上报会排到队尾串行处理（不递归 连锁步数上限 MaxChainSteps）
        /// </summary>
        /// <param name="reportType">发生的上报类型</param>
        /// <param name="targetId">主对象配置ID（Custom 时为业务自定义ID）</param>
        /// <param name="subTargetId">副对象配置ID（复合上报的第二维度 单维度上报传0即可）</param>
        /// <param name="amount">本次累加量（默认1；货币类传金额 道具类传件数）</param>
        public void Notify(E_GameEventTriggerType reportType, int targetId, int subTargetId = 0, int amount = 1)
        {
            if (SaveMgr.Instance.IsRestoring) return;
            notifyQueue.Enqueue((reportType, targetId, subTargetId, amount));
            //触发过程中的再上报只入队 由最外层的循环接着处理
            if (processing)
                return;

            processing = true;
            try
            {
                int steps = 0;
                while (notifyQueue.Count > 0)
                {
                    if (++steps > MaxChainSteps)
                    {
                        Debug.LogWarning($"[事件] 连锁上报超过{MaxChainSteps}步 疑似事件配置成环 已中断本轮处理");
                        notifyQueue.Clear();
                        break;
                    }
                    var fact = notifyQueue.Dequeue();
                    facts.Add(fact.reportType, fact.targetId, fact.subTargetId, fact.amount);
                    EvaluateByReportType(fact.reportType);
                }
            }
            finally
            {
                processing = false;
            }
        }

        /// <summary>
        /// 取消上报一次事实：把事实计数表里对应三元组的累计次数扣掉（“清空复合上报”的入口 见 EventReportInteractiveObj）
        /// amount&gt;0 时扣掉这么多且扣到0为止；amount≤0（默认）把这条记录整条清零并从表里删掉；
        /// 两件刻意不做的事：
        ///   ① **不重新求值条件树**——降低计数不可能让任何“累计次数 ≥ 门槛”的条件从不满足变成满足；
        ///   ② **不撤销已触发事件的标记**（triggeredIds）——撤销会让同一个事件被反复重触发，
        ///      且由它开放的功能区/商店服务/投放的剧本也收不回来（要关请配对应的关闭变化 如 CloseFunctionalArea）
        /// 本方法不入通知队列、立即生效：不要在事件变化的执行过程中调用（那时队列里可能还有未落账的上报 扣减会先于累加发生）
        /// </summary>
        /// <param name="reportType">要扣减的上报类型</param>
        /// <param name="targetId">主对象配置ID（Custom 时为业务自定义ID）</param>
        /// <param name="subTargetId">副对象配置ID（不做通配 填0即精确匹配“该维度为0”的那条记录）</param>
        /// <param name="amount">扣减量（≤0 表示整条清零）</param>
        /// <returns>扣减后剩下的累计次数（0=已清零 记录本就不存在时也返回0）</returns>
        public int CancelNotify(E_GameEventTriggerType reportType, int targetId, int subTargetId = 0, int amount = 0)
        {
            int left = facts.Subtract(reportType, targetId, subTargetId, amount);
            Debug.Log($"[事件] 取消上报[{reportType} target={targetId} sub={subTargetId}] 扣减{(amount <= 0 ? "全部" : amount.ToString())} 剩余{left}");
            return left;
        }

        /// <summary>
        /// 副本内暂存一次上报（"通关才算"语义 如解救NPC：救出只是暂存 通关成功时统一转正上报 失败作废）
        /// </summary>
        public void NotifyOnDungeonSuccess(E_GameEventTriggerType reportType, int targetId, int subTargetId = 0, int amount = 1)
        {
            dungeonStaged.Add((reportType, targetId, subTargetId, amount));
            Debug.Log($"[事件] 副本内暂存上报[{reportType} target={targetId}]（通关成功后生效）");
        }

        /// <summary>
        /// 强制触发指定事件（GM测试用 绕过条件树与once去重 已触发过的再按会重跑一遍变化）
        /// </summary>
        /// <returns>是否触发成功（配置不存在返回false）</returns>
        public bool ForceTrigger(int eventId)
        {
            GameEventConfig config = TBConfigMgr.Instance.GetGameEvent(eventId);
            if (config == null)
                return false;
            Trigger(config);
            return true;
        }

        //重新求值所有条件树里用到该上报类型的事件 满足即触发（按ID顺序保证触发顺序稳定）
        private void EvaluateByReportType(E_GameEventTriggerType reportType)
        {
            List<GameEventConfig> candidates = GetCandidates(reportType);
            if (candidates == null)
                return;
            //先收集再触发：触发过程会执行变化 可能改动配置查询与本表的遍历状态
            List<GameEventConfig> matched = null;
            for (int i = 0; i < candidates.Count; ++i)
            {
                GameEventConfig config = candidates[i];
                //一次性事件已触发过则跳过（计数类条件必须配 once 否则会反复触发）
                if (config.once && triggeredIds.Contains(config.id))
                    continue;
                if (!Evaluate(config, config.Root, 0))
                    continue;
                if (matched == null)
                    matched = new List<GameEventConfig>();
                matched.Add(config);
            }
            if (matched == null)
                return;
            matched.Sort((a, b) => a.id.CompareTo(b.id));
            for (int i = 0; i < matched.Count; ++i)
                Trigger(matched[i]);
        }

        //递归求值条件树的一个节点（叶子=查事实计数是否够门槛 分支=对子节点做 OR/AND）
        private bool Evaluate(GameEventConfig config, EventConditionNode node, int depth)
        {
            if (node == null)
                return false;
            if (depth > MaxConditionDepth)
            {
                Debug.LogWarning($"[事件] 事件[{config.name}]条件树深度超过{MaxConditionDepth} 疑似子节点下标成环 本次视为不满足");
                return false;
            }

            if (node.nodeType == E_EventConditionNodeType.Leaf)
            {
                int need = node.count > 1 ? node.count : 1;
                return facts.GetCount(node.reportType, node.targetId, node.subTargetId) >= need;
            }

            //分支节点：任一满足（无子节点视为不满足）/ 全部满足（无子节点视为满足）
            bool anyOf = node.nodeType == E_EventConditionNodeType.AnyOf;
            if (node.childIndices == null || node.childIndices.Count == 0)
                return !anyOf;
            for (int i = 0; i < node.childIndices.Count; ++i)
            {
                EventConditionNode child = GetNode(config, node.childIndices[i]);
                bool ok = Evaluate(config, child, depth + 1);
                if (anyOf && ok)
                    return true;
                if (!anyOf && !ok)
                    return false;
            }
            return !anyOf;
        }

        //按下标取条件树节点（下标越界时告警并返回null 由调用方视为不满足）
        private EventConditionNode GetNode(GameEventConfig config, int index)
        {
            if (config.conditions == null || index < 0 || index >= config.conditions.Count)
            {
                Debug.LogWarning($"[事件] 事件[{config.name}]条件树子节点下标{index}越界");
                return null;
            }
            return config.conditions[index];
        }

        //触发一个事件：记触发档案 → 逐条执行变化 → 广播（演出也是变化之一 没配 PlayScript 就是纯标记事件）
        private void Trigger(GameEventConfig config)
        {
            triggeredIds.Add(config.id);
            Debug.Log($"[事件] 触发游戏事件[{config.name}]");
            EventChangeExecutor.Execute(config);
            OnEventTriggered?.Invoke(config);
        }

        //取用到指定上报类型的事件列表（惰性建索引 配置条数变动时自动重建）
        private List<GameEventConfig> GetCandidates(E_GameEventTriggerType reportType)
        {
            IReadOnlyDictionary<int, GameEventConfig> all = TBConfigMgr.Instance.AllGameEvents;
            if (indexedEventCount != all.Count)
                RebuildIndex();
            return typeIndex.TryGetValue(reportType, out List<GameEventConfig> list) ? list : null;
        }

        /// <summary>
        /// 重建"上报类型 → 相关事件"索引（配置表热重载或运行时改动事件条件树后调用）
        /// </summary>
        public void RebuildIndex()
        {
            typeIndex.Clear();
            IReadOnlyDictionary<int, GameEventConfig> all = TBConfigMgr.Instance.AllGameEvents;
            indexedEventCount = all.Count;
            foreach (var pair in all)
            {
                GameEventConfig config = pair.Value;
                if (config == null || config.conditions == null)
                    continue;
                for (int i = 0; i < config.conditions.Count; ++i)
                {
                    EventConditionNode node = config.conditions[i];
                    if (node == null || node.nodeType != E_EventConditionNodeType.Leaf)
                        continue;
                    if (!typeIndex.TryGetValue(node.reportType, out List<GameEventConfig> list))
                    {
                        list = new List<GameEventConfig>();
                        typeIndex[node.reportType] = list;
                    }
                    //同一事件的多个叶子可能用到同一上报类型 只登记一次
                    if (!list.Contains(config))
                        list.Add(config);
                }
            }
        }

        #endregion

        #region 上游广播点钩子

        //副本开始钩子：上报副本进入（含"多少次进入"类条件所需的计数）
        private void OnDungeonStarted(DungeonConfig config)
        {
            if (config != null)
                Notify(E_GameEventTriggerType.DungeonEntered, config.id);
        }

        //副本结束钩子：通关上报通关（每次都算 仅首次的语义由条件门槛count=1配合once=true表达）失败上报失败 暂存上报成功转正/失败作废
        private void OnDungeonEnded(bool success)
        {
            DungeonConfig config = DungeonMgr.Instance.Config;
            if (!success)
            {
                //副本失败：本次副本内暂存的上报全部作废（下次再进副本可重新达成）
                dungeonStaged.Clear();
                if (config != null)
                    Notify(E_GameEventTriggerType.DungeonFailed, config.id);
                return;
            }
            if (config == null)
                return;

            Notify(E_GameEventTriggerType.DungeonCleared, config.id);

            //暂存转正：副本内的业务成果（如解救NPC）通关成功才正式上报
            for (int i = 0; i < dungeonStaged.Count; ++i)
                Notify(dungeonStaged[i].reportType, dungeonStaged[i].targetId, dungeonStaged[i].subTargetId, dungeonStaged[i].amount);
            dungeonStaged.Clear();
        }

        //房间进入/退出钩子
        private void OnRoomEntered(RoomConfig room)
        {
            if (room != null)
                Notify(E_GameEventTriggerType.RoomEntered, room.id);
        }

        private void OnRoomExited(RoomConfig room)
        {
            if (room != null)
                Notify(E_GameEventTriggerType.RoomExited, room.id);
        }

        //偶遇房间进入钩子：房间配置了业务条件ID则暂存上报（副本内成果统一在通关时结算）
        private void OnEventRoomEntered(RoomConfig room)
        {
            if (room.customEventId != 0)
                NotifyOnDungeonSuccess(E_GameEventTriggerType.Custom, room.customEventId);
        }

        //战斗结束钩子：按本场阵亡（且无剩余生命）的敌方单位逐个上报击败（"击败多少次"由计数表自然累加）
        private void OnBattleEnded(bool victory)
        {
            BattleField field = BattleMgr.Instance.Field;
            if (field == null)
                return;
            for (int i = 0; i < field.EnemyUnits.Count; ++i)
            {
                EnemyUnit enemy = field.EnemyUnits[i];
                //多条生命的单位只有全部生命耗尽（不在待复活中）才算被击败
                if (!enemy.IsInBattle)
                    Notify(E_GameEventTriggerType.EnemyDefeated, enemy.Config.id);
            }
        }

        //任务达成/交付钩子
        private void OnQuestCompleted(QuestInstance quest) => Notify(E_GameEventTriggerType.QuestCompleted, quest.Config.id);

        private void OnQuestDelivered(QuestInstance quest) => Notify(E_GameEventTriggerType.QuestDelivered, quest.Config.id);

        //团队成员加入/暂时离队钩子
        private void OnMemberJoined(int unitId) => Notify(E_GameEventTriggerType.MemberJoined, unitId);

        private void OnMemberLeft(int unitId) => Notify(E_GameEventTriggerType.MemberLeft, unitId);

        //仓库钩子：道具与货币的进出（战利品带出/购买/任务奖励/消耗/卖出全部汇入仓库 这里是收口点）
        private void OnItemAdded(int itemId, int count) => Notify(E_GameEventTriggerType.ObtainItem, itemId, 0, count);

        private void OnItemRemoved(int itemId, int count) => Notify(E_GameEventTriggerType.ItemTakenOut, itemId, 0, count);

        //货币类累加金额（条件门槛即"累计获得/花出多少货币"）
        private void OnGoldGained(int amount) => Notify(E_GameEventTriggerType.GoldGained, 0, 0, amount);

        private void OnGoldSpent(int amount) => Notify(E_GameEventTriggerType.GoldSpent, 0, 0, amount);

        //饰品与装备的入库出库钩子
        private void OnTrinketAdded(int equipId) => Notify(E_GameEventTriggerType.TrinketStoredIn, equipId);

        private void OnTrinketRemoved(int equipId) => Notify(E_GameEventTriggerType.TrinketTakenOut, equipId);

        private void OnEquipAdded(int unitId, int equipId) => Notify(E_GameEventTriggerType.EquipStoredIn, equipId, unitId);

        private void OnEquipRemoved(int unitId, int equipId) => Notify(E_GameEventTriggerType.EquipTakenOut, equipId, unitId);

        //角色达到等级/习得技能招式钩子
        private void OnUnitLevelReached(int unitId, int level) => Notify(E_GameEventTriggerType.UnitLevelReached, unitId, level);

        private void OnUnitSkillLearned(int unitId, int actionId) => Notify(E_GameEventTriggerType.SkillLearned, unitId, actionId);

        #endregion

        #region 待播剧本队列（分大厅/即时两条 供演出侧消费）

        /// <summary>是否有待演出的剧本（两条队列任一非空 不代表当下就能演 能不能演见 HasPlayablePending）</summary>
        public bool HasPending => pendingScripts.Count > 0 || immediateScripts.Count > 0;

        public void ClearPendingScripts()
        {
            pendingScripts.Clear();
            immediateScripts.Clear();
        }

        /// <summary>待演出的剧本条数（两条队列之和 供GM面板/调试展示）</summary>
        public int PendingCount => pendingScripts.Count + immediateScripts.Count;

        /// <summary>即期待播的剧本条数（供GM面板/调试展示）</summary>
        public int ImmediatePendingCount => immediateScripts.Count;

        /// <summary>
        /// 当下是否有可以开演的剧本（演出的准入判定 供 DialogueMgr 每帧调用）
        /// 即时队列非空就能演（副本中也演）；大厅队列还需副本不在运行（副本期间不打扰）
        /// </summary>
        public bool HasPlayablePending()
        {
            if (immediateScripts.Count > 0)
                return true;
            return pendingScripts.Count > 0 && !DungeonMgr.Instance.IsRunning;
        }

        /// <summary>
        /// 登记一条待播剧本（由 PlayScript 变化调用 也可由GM面板直接排入）
        /// 进哪条队列由剧本自己配的 timing 决定（大厅演出/即时演出）
        /// 防抖：同一剧本已排在两条待播队列中的任意一条时本次投放直接跳过
        /// （连点交互物、一个事件配多条同剧本、交互物投放与自身配置撞上同一剧本 都只排一次）
        /// </summary>
        /// <param name="scriptId">剧本配置ID（0或配置不存在时忽略）</param>
        /// <param name="sourceEventId">投放这条演出的事件ID（0=非事件投放）</param>
        public void EnqueueScript(int scriptId, int sourceEventId = 0)
        {
            if (scriptId == 0)
                return;
            DialogueScriptConfig script = TBConfigMgr.Instance.GetDialogueScript(scriptId);
            if (script == null)
                return;
            if (HasPendingScript(scriptId))
            {
                //被跳过的是事件投放时：这条剧本没进队列 播完也就不会为它上报"事件演出播放完毕"
                //若该事件只投了这一条剧本 依赖 EventPlayed 的剧情连锁因此不会触发 故告警便于排查配置
                if (sourceEventId != 0)
                    Debug.LogWarning($"[剧本] 剧本[{scriptId}]已在待播队列中 事件[{sourceEventId}]的本次投放被跳过 它的EventPlayed连锁可能不会触发");
                else
                    Debug.Log($"[剧本] 剧本[{scriptId}]已在待播队列中 本次投放跳过");
                return;
            }
            QueueOf(script.timing).Enqueue(new PendingScript
            {
                scriptId = scriptId,
                sourceEventId = sourceEventId,
                timing = script.timing,
            });
        }

        /// <summary>查看当前要演出的剧本（即时队列优先 不出队 播完调用 FinishPending）</summary>
        public PendingScript PeekPending()
        {
            if (immediateScripts.Count > 0)
                return immediateScripts.Peek();
            return pendingScripts.Count > 0 ? pendingScripts.Peek() : null;
        }

        /// <summary>查看当前待演出的剧本配置（不出队 队列为空返回null）</summary>
        public DialogueScriptConfig PeekPendingScript()
        {
            PendingScript pending = PeekPending();
            return pending == null ? null : TBConfigMgr.Instance.GetDialogueScript(pending.scriptId);
        }

        /// <summary>收集两条待播队列的全部内容（按出队顺序 即时在前 写档用）</summary>
        public List<PendingScript> CollectPending()
        {
            List<PendingScript> list = new List<PendingScript>();
            foreach (PendingScript pending in immediateScripts)
                list.Add(pending);
            foreach (PendingScript pending in pendingScripts)
                list.Add(pending);
            return list;
        }

        /// <summary>
        /// 一条剧本演出完毕 出队（队列中还有下一条时由界面继续演出）
        /// 若该事件投放的剧本已全部播完 则补上报一次"事件演出播放完毕"（剧情连锁靠 once 收敛）
        /// </summary>
        /// <param name="played">刚播完的那一条（由演出侧传入 不可用队首代替：
        /// 演出中可能连锁投出即时剧本插到另一条队列 此时"即时优先的队首"已不是刚播完的那条）</param>
        public void FinishPending(PendingScript played)
        {
            if (played == null)
                return;
            //played 必为它自己所在队列的队首（开演时取出 演出期间只往队尾追加）故直接出队首即它本身
            Queue<PendingScript> queue = QueueOf(played.timing);
            if (queue.Count == 0)
                return;
            queue.Dequeue();
            if (played.sourceEventId != 0 && !HasPendingFrom(played.sourceEventId))
                Notify(E_GameEventTriggerType.EventPlayed, played.sourceEventId);
            //出队后再广播（连锁新剧本已入队 此刻的队列即最新待播状态 供存档系统补档）
            OnScriptFinished?.Invoke(played);
        }

        //队列里是否还有同一事件投放的剧本（两条队列都查 判断该事件的演出是否全部播完）
        private bool HasPendingFrom(int eventId)
        {
            foreach (PendingScript pending in immediateScripts)
                if (pending.sourceEventId == eventId)
                    return true;
            foreach (PendingScript pending in pendingScripts)
                if (pending.sourceEventId == eventId)
                    return true;
            return false;
        }

        //队列里是否已排着这条剧本（两条队列都查 入队防抖的依据 见 EnqueueScript）
        private bool HasPendingScript(int scriptId)
        {
            foreach (PendingScript pending in immediateScripts)
                if (pending.scriptId == scriptId)
                    return true;
            foreach (PendingScript pending in pendingScripts)
                if (pending.scriptId == scriptId)
                    return true;
            return false;
        }

        //按时机取对应的队列（入队与出队共用同一套定位 避免两条队列走岔）
        private Queue<PendingScript> QueueOf(E_ScriptPlayTiming timing)
            => timing == E_ScriptPlayTiming.Immediate ? immediateScripts : pendingScripts;

        #endregion

        #region 存档读档支持

        /// <summary>收集全部事实计数记录（写档用）</summary>
        public List<EventFactRecord> CollectFacts() => facts.Collect();

        /// <summary>读档用：直写一条事实计数（不做匹配 不触发事件）</summary>
        public void LoadFact(E_GameEventTriggerType reportType, int targetId, int subTargetId, int count)
            => facts.Load(reportType, targetId, subTargetId, count);

        /// <summary>读档用：登记一条已触发档案（不执行变化 不广播触发）</summary>
        public void LoadTriggeredId(int eventId) => triggeredIds.Add(eventId);

        /// <summary>读档用：按存档里记的时机重新登记一条待播剧本（不执行变化 回到对应时机照常演出）</summary>
        public void LoadPendingScript(int scriptId, int sourceEventId, E_ScriptPlayTiming timing)
        {
            if (TBConfigMgr.Instance.GetDialogueScript(scriptId) == null)
            {
                Debug.LogWarning($"[事件] 读档跳过：待播剧本配置{scriptId}不存在");
                return;
            }
            QueueOf(timing).Enqueue(new PendingScript
            {
                scriptId = scriptId,
                sourceEventId = sourceEventId,
                timing = timing,
            });
        }

        #endregion
    }
}

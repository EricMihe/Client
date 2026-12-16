using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 一条战利品拿取选项（道具或装备/饰品）
    /// </summary>
    public class LootOption
    {
        /// <summary>是否为装备/饰品（true按装备配置查询 false按道具配置查询）</summary>
        public bool IsEquip { get; private set; }

        /// <summary>道具或装备的配置ID</summary>
        public int Id { get; private set; }

        public int SourceEnemyIndex { get; private set; }
        public bool Presented { get; set; }

        /// <summary>是否已被玩家捡起（捡起后保留原条目与位置 只标记 供表现层跳过 见 PickLoot）</summary>
        public bool Picked { get; set; }

        public LootOption(bool isEquip, int id, int sourceEnemyIndex = 0)
        {
            IsEquip = isEquip;
            Id = id;
            SourceEnemyIndex = sourceEnemyIndex;
        }

        /// <summary>战利品名称（供UI/日志展示）</summary>
        public string Name => IsEquip
            ? TBConfigMgr.Instance.GetEquip(Id)?.name
            : TBConfigMgr.Instance.GetItem(Id)?.name;
    }

    /// <summary>
    /// 副本结算时单个派遣成员的经验结算快照（供结算面板展示升级/经验/新习得技能）
    /// 在 EndDungeon 的经验结算时生成：结算后的等级经验直接读成员当前值 快照只补记结算前的状态与新习得内容
    /// </summary>
    public class DungeonSettleSnapshot
    {
        /// <summary>结算的成员</summary>
        public PlayerUnit Member;

        /// <summary>本次结算获得的经验（作用次数为0时为0）</summary>
        public int ExpGained;

        /// <summary>本次提升的等级数</summary>
        public int LevelsGained;

        /// <summary>结算前的等级</summary>
        public int LevelBefore;

        /// <summary>结算前的等级内经验</summary>
        public int ExpBefore;

        /// <summary>本次结算期间新习得的技能招式（升级自动习得 供结算条目展示“已习得xx技能”）</summary>
        public List<ActionConfig> NewLearned = new List<ActionConfig>();
    }

    /// <summary>
    /// 副本（关卡）管理器
    /// 游戏以每一个副本为游玩循环：
    ///   派遣三个我方角色进入副本 → 从树的根节点起步（每个节点就是一个随机房间池 进入时按权重抽一个房间）
    ///   → 击败敌人后拿取它们各自的掉落 → 在当前节点的子节点（最多三个）中选一条路线 → 走到树尽头即通关
    /// 副本长度不是一个固定数值而是由节点树的形状决定：叶子节点没有子节点、子节点全部抽不出可用房间时同样视为走到尽头（不同分支可长短不一）；
    /// 只要有一个派遣角色存活并走到树尽头即算通关，全灭则副本挑战失败；
    /// 通关后进入战利品带出环节：玩家逐格（或一键）把战利品背包中的内容带出到大厅存放
    /// （材料/消耗品入仓库 饰品入仓库饰品栏 装备入其主人的装备箱页签），
    /// 存放处格子不够时能带多少带多少 剩下的继续留在战利品背包中，
    /// 最后由玩家撤退返回大厅（未带走的内容全部丢弃）；挑战失败则战利品全部清空
    /// 副本类型见 DungeonConfig.type：目前只实现了探索型（节点树推进）追击型会被拒绝进入
    /// </summary>
    public class DungeonMgr : BaseManager<DungeonMgr>
    {
        /// <summary>当前副本状态</summary>
        public E_DungeonState State { get; private set; } = E_DungeonState.None;

        /// <summary>
        /// 是否正处于副本挑战过程中（含通关后的战利品带出环节 未撤退前不算回到大厅）
        /// 副本期间角色不能进行装备（饰品）的更换，消耗品除外
        /// </summary>
        public bool IsRunning =>
            State == E_DungeonState.WaitNodeSelect ||
            State == E_DungeonState.InRoom ||
            State == E_DungeonState.WaitLootPick ||
            State == E_DungeonState.WaitLootTakeOut;

        /// <summary>当前副本配置</summary>
        public DungeonConfig Config { get; private set; }

        /// <summary>本次派遣进入副本的我方队伍</summary>
        public List<PlayerUnit> Team { get; private set; }

        /// <summary>已完成的房间数量（节点树改造后仍按“通过了多少间房间”累计 供经验结算与UI进度展示）</summary>
        public int ClearedRoomCount { get; private set; }

        /// <summary>本次副本的战利品背包</summary>
        public LootBag LootBag { get; private set; }

        /// <summary>当前所在的节点（探索型副本的树节点 每个节点就是一个随机房间池 见 DungeonNodeConfig）</summary>
        public DungeonNodeConfig CurrentNode { get; private set; }

        /// <summary>当前所在节点在 DungeonConfig.nodes 中的下标（-1=不在任何节点上）</summary>
        public int CurrentNodeIndex { get; private set; } = -1;

        /// <summary>当前刷新出的路线选项（当前节点的可选子节点 供UI展示 下标与 NodeOptionIndices 一一对应）</summary>
        public List<DungeonNodeConfig> NodeOptions { get; private set; } = new List<DungeonNodeConfig>();

        /// <summary>路线选项各自在 DungeonConfig.nodes 中的下标（SelectNode 按此定位子节点）</summary>
        public List<int> NodeOptionIndices { get; private set; } = new List<int>();

        /// <summary>当前所在的房间</summary>
        public RoomConfig CurrentRoom { get; private set; }

        /// <summary>当前展示的战利品选项（供玩家挑选拿取的道具/装备选项列表）</summary>
        public List<LootOption> LootOptions { get; private set; } = new List<LootOption>();

        //当前房间刷新路线时已走到树尽头（战斗结束提前刷新时只记标志 等本房掉落处理完毕才通关 见 FinishLootPickAfter）
        private bool reachedEnd;

        /// <summary>本次副本的成员经验结算快照（通关结算时生成 供结算面板展示升级与经验信息）</summary>
        public List<DungeonSettleSnapshot> SettleSnapshots { get; private set; } = new List<DungeonSettleSnapshot>();

        /// <summary>本次副本已带出的物品（展示名 → 件数 带出时记录 供结算面板展示收获材料）</summary>
        public Dictionary<string, int> TakenOutItems { get; private set; } = new Dictionary<string, int>();

        //抽取节点房间时的复用缓冲（由 CollectNodeRooms 填充 两个列表一一对应 避免每次刷新都新建）
        private List<RoomConfig> nodeRoomBuffer = new List<RoomConfig>();
        private List<float> nodeWeightBuffer = new List<float>();

        #region 对外事件（供UI监听）

        /// <summary>路线选项刷新事件（参数：当前节点的可选子节点列表）</summary>
        public event Action<List<DungeonNodeConfig>> OnNodeOptionsRefreshed;

        /// <summary>战利品选项展示事件</summary>
        public event Action<List<LootOption>> OnLootOptionsShown;

        /// <summary>副本结束事件（参数：是否通关成功）</summary>
        public event Action<bool> OnDungeonEnded;

        /// <summary>副本开始事件（参数：本次挑战的副本配置 供事件系统上报"副本进入" 先于根节点房间抽取：事件变化可能调整节点池权重）</summary>
        public event Action<DungeonConfig> OnDungeonStarted;

        /// <summary>房间进入事件（参数：进入的房间配置 每个房间都广播 配了偶遇上报ID的房间另有 OnEventRoomEntered）</summary>
        public event Action<RoomConfig> OnRoomEntered;

        /// <summary>房间退出事件（参数：完成并离开的房间配置 本房间内容结束时广播）</summary>
        public event Action<RoomConfig> OnRoomExited;

        /// <summary>偶遇房间进入事件（仅配了 customEventId 的房间广播 供事件系统上报业务条件/UI展示偶遇反馈 参数：房间配置）</summary>
        public event Action<RoomConfig> OnEventRoomEntered;

        /// <summary>副本通关结算事件（经验结算完毕、进入战利品带出环节时广播 供结算面板弹出展示）</summary>
        public event Action OnDungeonSettled;

        #endregion

        /// <summary>由场景层接管准备工作；调用完成回调后才上报房间事实并开战。</summary>
        public Func<RoomConfig, Action, bool> PrepareRoom { get; set; }

        private DungeonMgr() { }

        #region 副本开放判定（解锁规则收口 大厅列表只读结果）

        /// <summary>
        /// 指定副本当前是否开放派遣（配置了解锁事件的副本 事件触发后才开放 与商家开放判定同构 见 VendorMgr.IsVendorOpen）
        /// 被"关闭某一副本"变化关掉的一律不开放（压过解锁事件已触发与 unlockEventId=0 的常驻开放）
        /// 只管大厅能不能派遣：已在进行中的副本不会因此被打断（见 IsRunning）
        /// </summary>
        public bool IsDungeonOpen(int dungeonId)
        {
            DungeonConfig config = TBConfigMgr.Instance.GetDungeon(dungeonId);
            if (config == null)
                return false;
            //关闭优先：不先查这一条就连 unlockEventId=0 的常驻副本也关不掉
            if (WorldStateStore.Instance.GetSwitch(WorldStateKey.DungeonClosed(dungeonId)))
                return false;
            //事件的“副本开放”变化直接打开过的 以世界状态为准
            if (WorldStateStore.Instance.GetSwitch(WorldStateKey.DungeonOpen(dungeonId)))
                return true;
            return config.unlockEventId == 0 || GameEventMgr.Instance.IsTriggered(config.unlockEventId);
        }

        /// <summary>
        /// 收集当前开放的全部副本ID（按ID升序 供大厅派遣列表展示）
        /// </summary>
        public List<int> GetOpenDungeonIds()
        {
            List<int> ids = new List<int>();
            foreach (var pair in TBConfigMgr.Instance.AllDungeons)
            {
                if (IsDungeonOpen(pair.Key))
                    ids.Add(pair.Key);
            }
            ids.Sort();
            return ids;
        }

        #endregion

        #region 副本流程

        /// <summary>
        /// 开始挑战一个副本
        /// 探索型副本从节点树的根节点（下标0）起步 直接进根节点池抽出的房间 不做路线选择
        /// </summary>
        /// <param name="dungeonId">副本配置ID</param>
        /// <param name="team">派遣的三个我方角色（由 TeamMgr.Dispatch 产出）</param>
        /// <returns>是否成功开启</returns>
        public bool StartDungeon(int dungeonId, List<PlayerUnit> team)
        {
            if (!SceneInputGate.CanOperateUI || !IsDungeonOpen(dungeonId)
                || !SaveMgr.Instance.BeginOperation("开始副本")) return false;
            if (State != E_DungeonState.None && State != E_DungeonState.Success && State != E_DungeonState.Failed)
            {
                Debug.Log("[副本] 已在副本挑战中");
                return false;
            }

            Config = TBConfigMgr.Instance.GetDungeon(dungeonId);
            if (Config == null || team == null || team.Count == 0)
                return false;

            //副本类型门控：目前只实现了探索型的节点树推进
            if (Config.type != E_DungeonType.Explore)
            {
                Debug.Log($"[副本] 副本[{Config.name}]是{Config.type}型副本 追击型副本尚未实现 无法进入");
                Config = null;
                return false;
            }
            if (Config.nodes == null || Config.nodes.Count == 0)
            {
                Debug.Log($"[副本] 副本[{Config.name}]没有配置节点树（nodes 为空）无法进入");
                Config = null;
                return false;
            }

            Team = team;
            ClearedRoomCount = 0;
            LootBag = new LootBag();
            CurrentNode = null;
            CurrentNodeIndex = -1;
            CurrentRoom = null;
            SettleSnapshots.Clear();
            TakenOutItems.Clear();
            NodeOptions.Clear();
            NodeOptionIndices.Clear();
            LootOptions.Clear();
            reachedEnd = false;

            //进入关卡时初始化各角色的生命/法力为最大值（此后整个关卡内维持 不自动回满）
            for (int i = 0; i < Team.Count; ++i)
                Team[i].InitForDungeon();

            //先广播进入再抽根节点房间：事件的“调整节点池随机占比”变化可能改的正是根节点的池
            OnDungeonStarted?.Invoke(Config);

            //监听战斗结束以驱动副本流程
            BattleMgr.Instance.OnBattleEnded += OnBattleEnded;
            Debug.Log($"========== 开始副本[{Config.name}] 探索型 节点树共{Config.nodes.Count}个节点 ==========");

            if (!EnterNode(0))
            {
                //根节点的池抽不出可用房间（池为空 或池里的房间全被剔除事件滤掉/权重全被调成0）时本副本无法开始
                //已回满的生命法力与新建的空战利品背包不作回滚（无人引用 无副作用）
                BattleMgr.Instance.OnBattleEnded -= OnBattleEnded;
                Debug.Log($"[副本] 副本[{Config.name}]的起始节点抽不出可用房间 无法开始");
                Config = null;
                return false;
            }
            return true;
        }

        //按摊平下标取节点（越界返回null 整棵树摊平存在 DungeonConfig.nodes 里 根节点固定为下标0）
        private DungeonNodeConfig GetNode(int nodeIndex)
        {
            if (Config == null || Config.nodes == null || nodeIndex < 0 || nodeIndex >= Config.nodes.Count)
                return null;
            return Config.nodes[nodeIndex];
        }

        //收集某节点的可用房间池与其权重（填进 nodeRoomBuffer / nodeWeightBuffer 两个列表一一对应）
        //两道过滤：房间配置的剔除事件已触发则不收录（如救出商人后不再偶遇）；权重以世界状态的覆盖值优先（事件的“调整节点池随机占比”变化）
        private void CollectNodeRooms(int nodeIndex)
        {
            nodeRoomBuffer.Clear();
            nodeWeightBuffer.Clear();
            DungeonNodeConfig node = GetNode(nodeIndex);
            if (node == null || node.rooms == null)
                return;
            for (int i = 0; i < node.rooms.Count; ++i)
            {
                NodeRoomEntry entry = node.rooms[i];
                if (entry == null)
                    continue;
                RoomConfig room = TBConfigMgr.Instance.GetRoom(entry.roomId);
                if (room == null)
                    continue;
                if (room.excludeIfEventTriggered != 0 && GameEventMgr.Instance.IsTriggered(room.excludeIfEventTriggered))
                    continue;
                //未被任何变化覆盖过时用节点池条目上配置的权重；权重≤0的条目不参与抽取
                float weight = WorldStateStore.Instance.GetNodeRoomWeight(Config.id, nodeIndex, entry.roomId, entry.weight);
                if (weight <= 0f)
                    continue;
                nodeRoomBuffer.Add(room);
                nodeWeightBuffer.Add(weight);
            }
        }

        /// <summary>
        /// 某节点的房间池里还有没有可用房间（纯查询 不做抽取）
        /// 供刷新路线选项时过滤走不通的岔路：池为空、房间全被剔除事件滤掉、权重全被调成0 都算抽不出
        /// （正式版场景中的地标交互物可据此判断某个地标还能不能走过去）
        /// </summary>
        public bool CanDrawRoom(int nodeIndex)
        {
            CollectNodeRooms(nodeIndex);
            return nodeRoomBuffer.Count > 0;
        }

        //从某节点的房间池里按权重抽一个房间（抽不出返回null）
        private RoomConfig DrawRoom(int nodeIndex)
        {
            CollectNodeRooms(nodeIndex);
            if (nodeRoomBuffer.Count == 0)
                return null;
            int hitIndex = RandomEx.WeightedIndex(nodeWeightBuffer);
            return hitIndex < 0 ? null : nodeRoomBuffer[hitIndex];
        }

        //进入指定节点：设为当前节点 从其房间池按权重抽一个房间并进入（抽不出可用房间时返回false）
        private bool EnterNode(int nodeIndex)
        {
            DungeonNodeConfig node = GetNode(nodeIndex);
            if (node == null || (node.gateEventId != 0 && !GameEventMgr.Instance.IsTriggered(node.gateEventId)))
                return false;
            RoomConfig room = DrawRoom(nodeIndex);
            if (room == null)
                return false;
            CurrentNode = node;
            CurrentNodeIndex = nodeIndex;
            EnterRoom(room);
            return true;
        }

        //刷新当前节点的子节点选项（子节点最多三个 且池里抽不出可用房间的不作为选项 玩家看不到走不通的岔路）
        //deferEnd=true（战斗结束提前刷新路线时使用）：走到树尽头先只记 reachedEnd 不立即通关——
        //本房掉落还要留给玩家拿取 等掉落环节结束（FinishLootPickAfter）才正式结算通关
        private void RefreshNodeOptions(bool onlyIfChanged = false, bool deferEnd = false)
        {
            var previous = new List<int>(NodeOptionIndices);
            bool lockedRoute = false;
            NodeOptions.Clear();
            NodeOptionIndices.Clear();

            List<int> children = CurrentNode != null ? CurrentNode.childIndices : null;
            for (int i = 0; children != null && i < children.Count; ++i)
            {
                int nodeIndex = children[i];
                DungeonNodeConfig node = GetNode(nodeIndex);
                if (node == null) throw new InvalidOperationException("副本包含无效子节点：" + nodeIndex);
                if (node.gateEventId != 0 && !GameEventMgr.Instance.IsTriggered(node.gateEventId))
                {
                    lockedRoute = true;
                    continue;
                }
                if (!CanDrawRoom(nodeIndex))
                    continue;
                NodeOptions.Add(node);
                NodeOptionIndices.Add(nodeIndex);
            }

            //没有可选子节点（叶子节点 或 子节点全部走不通）即视为走到树尽头 本副本通关
            if (NodeOptions.Count == 0 && !lockedRoute)
            {
                if (deferEnd)
                {
                    reachedEnd = true;
                    Debug.Log($"[副本] 节点[{NodeName(CurrentNode)}]没有可继续的路线 已走到树尽头（等本房掉落处理完毕再通关）");
                    return;
                }
                Debug.Log($"[副本] 节点[{NodeName(CurrentNode)}]没有可继续的路线 已走到树尽头");
                EndDungeon(true);
                return;
            }

            State = E_DungeonState.WaitNodeSelect;
            if (onlyIfChanged && previous.Count == NodeOptionIndices.Count)
            {
                bool same = true;
                for (int i = 0; i < previous.Count; ++i) same &= previous[i] == NodeOptionIndices[i];
                if (same) return;
            }
            Debug.Log($"[副本] 节点[{NodeName(CurrentNode)}]刷新{NodeOptions.Count}条路线（已通过{ClearedRoomCount}间房间）");
            OnNodeOptionsRefreshed?.Invoke(NodeOptions);
        }

        public void RefreshAvailableRoutes()
        {
            if (State == E_DungeonState.WaitNodeSelect) RefreshNodeOptions(true);
        }

        /// <summary>
        /// 玩家从当前节点的子节点选项中选择一条路线继续推进（探索型副本的推进入口）
        /// </summary>
        /// <param name="optionIndex">路线选项下标（对应 NodeOptions）</param>
        public bool SelectNode(int optionIndex)
        {
            if (!SceneInputGate.CanOperateUI) return false;
            //掉落环节中路线与掉落物共存：点击路线即放弃剩余未捡的掉落直接推进（见 ShowLootOptions）
            bool inLootPick = State == E_DungeonState.WaitLootPick;
            if (!inLootPick && State != E_DungeonState.WaitNodeSelect) return false;
            if (optionIndex < 0 || optionIndex >= NodeOptionIndices.Count)
                return false;
            if (inLootPick)
                LootOptions.Clear();
            //选项在刷新时已过滤掉抽不出房间的子节点 故这里正常都能进（万一抽不出就留在原状态不动）
            return SaveMgr.Instance.BeginOperation("选择路线") && EnterNode(NodeOptionIndices[optionIndex]);
        }

        //进入一个已抽定的房间（房间不用类型标签区分：配了什么内容就走什么流程）
        private void EnterRoom(RoomConfig room)
        {
            CurrentRoom = room;
            State = E_DungeonState.InRoom;
            NodeOptions.Clear();
            NodeOptionIndices.Clear();
            LootOptions.Clear();
            if (PrepareRoom != null)
            {
                if (!PrepareRoom(room, CompleteRoomEntry))
                    throw new InvalidOperationException("房间场景无法准备：" + room.sceneName);
                return;
            }
            CompleteRoomEntry();
        }

        private void CompleteRoomEntry()
        {
            Debug.Log($"[副本] 进入节点[{NodeName(CurrentNode)}]的房间[{CurrentRoom.name}]");
            OnRoomEntered?.Invoke(CurrentRoom);

            //（切场景不在此处 由正式版场景层按 CurrentRoom.sceneName 自行处理）
            //偶遇上报与开战互不排斥：配了上报ID就广播（事件系统上报业务条件 UI展示偶遇反馈）
            if (CurrentRoom.customEventId != 0)
                OnEventRoomEntered?.Invoke(CurrentRoom);

            //配了敌方单位就开战 胜利后拿取被击败单位各自的掉落；否则本房间直接完成
            //（纯场景房间的恢复/宝箱等内容全部由场景里的交互物承载）
            if (CurrentRoom.enemyUnitIds != null && CurrentRoom.enemyUnitIds.Count > 0)
                EnterBattleRoom();
            else
                OnRoomCleared();
        }

        //节点名称（日志展示用 配置缺失时回退为下标）
        private string NodeName(DungeonNodeConfig node) =>
            node != null ? (string.IsNullOrEmpty(node.name) ? $"节点{CurrentNodeIndex}" : node.name) : "无节点";

        //进入战斗：按房间配置的敌方单位列表生成敌人并开战
        private void EnterBattleRoom()
        {
            List<EnemyUnit> enemies = new List<EnemyUnit>();
            for (int i = 0; i < CurrentRoom.enemyUnitIds.Count; ++i)
            {
                UnitConfig config = TBConfigMgr.Instance.GetUnit(CurrentRoom.enemyUnitIds[i]);
                if (config != null)
                {
                    EnemyUnit enemy = new EnemyUnit(config);
                    //敌方单位以满状态进入每场战斗
                    enemy.InitForDungeon();
                    enemies.Add(enemy);
                }
            }

            BattleMgr.Instance.StartBattle(Team, enemies);
        }

        //战斗结束回调：胜利则进入战利品环节 失败则副本挑战失败
        private void OnBattleEnded(bool victory)
        {
            if (State != E_DungeonState.InRoom)
                return;

            if (victory)
                ShowLootOptions();
            else
                EndDungeon(false);
        }

        #endregion

        #region 战利品环节

        //生成本房的战利品：遍历本场被击败的敌方单位 各自按掉落表抽取（掉落规则配在单位身上 房间不持有战利品池）
        //战斗一结束就推进房间并刷新路线：掉落物与路标在场景中共存（有路线时不再出现"结束拾取"路标），
        //玩家可以先捡掉落再走路线 也可以直接点路线跳过剩余掉落（见 SelectNode 与 FinishLootPick）
        private void ShowLootOptions()
        {
            LootOptions.Clear();

            BattleField field = BattleMgr.Instance.Field;
            for (int i = 0; field != null && i < field.EnemyUnits.Count; ++i)
            {
                EnemyUnit enemy = field.EnemyUnits[i];
                //多条生命的单位只有全部生命耗尽才算被击败（与击败上报同一判定）
                if (enemy.IsInBattle)
                    continue;
                AppendUnitLoots(enemy.Config, i);
            }

            //先推进房间计数并提前算出路线（本房间完成的事实照常广播 走到树尽头只记 reachedEnd 延迟通关）
            OnRoomExited?.Invoke(CurrentRoom);
            ++ClearedRoomCount;
            RefreshNodeOptions(false, true);

            //没有可展示的战利品时直接走完本房
            if (LootOptions.Count == 0)
            {
                FinishLootPickAfter();
                return;
            }

            State = E_DungeonState.WaitLootPick;
            Debug.Log($"[副本] 展示{LootOptions.Count}件战利品供拿取（{NodeOptions.Count}条路线与掉落共存）");
            OnLootOptionsShown?.Invoke(LootOptions);
        }

        //把单个单位的掉落追加到战利品中：配置掉落表按权重放回抽取 再追加事件投下的必定掉落
        private void AppendUnitLoots(UnitConfig config, int sourceEnemyIndex)
        {
            if (config == null)
                return;

            //掉落表按权重放回抽取（权重语义与技能抽取/货架上架/节点房间池抽取同一范式 见 RandomEx.WeightedIndex）
            if (config.loots != null && config.loots.Count > 0 && config.lootDropMin > 0)
            {
                //件数在[下限,上限]闭区间内随机（RandomEx.Range 是半开区间 故上限+1）；上限配得比下限小时按下限处理
                int min = config.lootDropMin;
                int max = config.lootDropMax > min ? config.lootDropMax : min;
                int dropCount = RandomEx.Range(min, max + 1);

                List<float> weights = new List<float>();
                for (int i = 0; i < config.loots.Count; ++i)
                {
                    UnitLootEntry loot = config.loots[i];
                    //事件的“某一单位不再掉落某一物品”把命中的条目权重按0处理（抽不到但条目还在 与“权重调成0只是抽不到”同一语义）
                    weights.Add(WorldStateStore.Instance.IsUnitLootBanned(config.id, loot.id) ? 0f : loot.weight);
                }

                //放回抽取：命中后不从表里移除 故同一具尸体可以掉出多件同款 件数也不再受表内条目数限制
                for (int n = 0; n < dropCount; ++n)
                {
                    int hitIndex = RandomEx.WeightedIndex(weights);
                    if (hitIndex < 0)
                        break;
                    UnitLootEntry entry = config.loots[hitIndex];
                    LootOptions.Add(new LootOption(entry.isEquip, entry.id, sourceEnemyIndex));
                }
            }

            //事件的“某一单位开始掉落某一贵重物品”投下的必定掉落（不参与抽取 全数追加）
            //被“不再掉落某一物品”屏蔽掉的这条同样跳过（两条变化互为可逆 以最后一次写下的为准 与商家货物的上架/下架同一范式）
            List<int> extraLoots = WorldStateStore.Instance.GetUnitLoots(config.id);
            for (int n = 0; extraLoots != null && n < extraLoots.Count; ++n)
            {
                if (WorldStateStore.Instance.IsUnitLootBanned(config.id, extraLoots[n]))
                    continue;
                LootOptions.Add(new LootOption(false, extraLoots[n], sourceEnemyIndex));
            }
        }

        /// <summary>
        /// 玩家拿取一件展示中的战利品（存入战利品背包 材料一组占一格 其它一件占一格）
        /// </summary>
        /// <param name="optionIndex">战利品选项下标</param>
        public bool PickLoot(int optionIndex)
        {
            if (State != E_DungeonState.WaitLootPick || optionIndex < 0 || optionIndex >= LootOptions.Count)
                return false;

            LootOption option = LootOptions[optionIndex];
            if (option.Picked)
                return false;
            //拾取装备就是诞生一件新装备（拿两件同款就是两件不同的装备 各自一份耐久）
            bool added = option.IsEquip ? LootBag.AddEquip(option.Id) : LootBag.AddItem(option.Id);
            if (!added)
                return false;

            //只标记不删除：剩余掉落在场景中的位置保持不变（表现层跳过已捡起的条目）
            option.Picked = true;
            OnLootOptionsShown?.Invoke(LootOptions);
            return true;
        }

        /// <summary>
        /// 结束战利品拿取环节 继续副本推进
        /// （房间计数与路线在 ShowLootOptions 中已提前处理 这里只做收尾）
        /// </summary>
        public void FinishLootPick()
        {
            if (State != E_DungeonState.WaitLootPick)
                return;
            FinishLootPickAfter();
        }

        //本房掉落环节收尾：走到树尽头则正式通关 否则切到选路状态（路线已提前刷新 重新广播让表现层重建）
        private void FinishLootPickAfter()
        {
            LootOptions.Clear();
            if (reachedEnd)
            {
                reachedEnd = false;
                EndDungeon(true);
                return;
            }
            State = E_DungeonState.WaitNodeSelect;
            OnNodeOptionsRefreshed?.Invoke(NodeOptions);
        }

        #endregion

        #region 收尾

        //当前房间完成：推进计数 并刷新当前节点的子节点选项（没有可选子节点即走到树尽头 通关判定在 RefreshNodeOptions 里）
        private void OnRoomCleared()
        {
            OnRoomExited?.Invoke(CurrentRoom);
            ++ClearedRoomCount;
            RefreshNodeOptions();
        }

        //结束副本：成功则进入战利品带出环节（由玩家挑选带出 见 TakeOutLootAt/TakeOutAllLoot/Retreat）
        //失败则战利品全部清空并直接结束；无论成败都为派遣的单位结算经验
        private void EndDungeon(bool success)
        {
            BattleMgr.Instance.OnBattleEnded -= OnBattleEnded;

            //经验结算（先于战利品处理进行 未通关时以当时的通过房间数与当时的作用次数计算）
            SettleExp(success);

            if (success)
            {
                //挑战成功：战利品先留在背包里 等玩家逐格挑选带出（本阶段才做仓库/装备箱的容量检测）
                State = E_DungeonState.WaitLootTakeOut;
                Debug.Log($"========== 副本[{Config.name}]通关成功 战利品共{LootBag.Slots.Count}格 请挑选要带出的内容 ==========");
                //通关结算广播：结算面板据此弹出展示成员的升级/经验信息（收获材料在带出环节逐笔记录）
                OnDungeonSettled?.Invoke();
                return;
            }

            State = E_DungeonState.Failed;
            Debug.Log($"========== 副本[{Config.name}]挑战失败 所有拿取的奖励已清空 ==========");
            LootBag.Clear();
            OnDungeonEnded?.Invoke(false);
        }

        #endregion

        #region 通关结算：战利品带出

        /// <summary>
        /// 带出指定格子的战利品（通关结算阶段逐格挑选带出）
        /// 道具格：材料优先补入仓库中同材料未满的那一组（不占新格） 仓库格子不够时能带多少带多少
        ///   （比如仓库已满但有一组同材料的未满组 就只带走刚好凑满那一组的数量） 剩下的仍留在本格；
        /// 装备/饰品格：一件占一格 存放处没有空格子时带不出（原件仍留在本格）
        /// </summary>
        /// <param name="slotIndex">战利品背包的格子下标</param>
        /// <returns>是否带出了内容（一件都带不出时返回false 继续留在带出挑选上）</returns>
        public bool TakeOutLootAt(int slotIndex)
        {
            if (State != E_DungeonState.WaitLootTakeOut || slotIndex < 0 || slotIndex >= LootBag.Slots.Count)
                return false;

            LootSlot slot = LootBag.Slots[slotIndex];
            //装备/饰品：整格带出 存不下则原件留在背包里
            if (slot.IsEquip)
            {
                //搬进大厅的就是副本里拾到的那一件原件（不是按配置重新新建）
                EquipInstance equip = slot.Equip;
                bool stored = equip.Kind == E_EquipKind.Trinket
                    ? TeamMgr.Instance.Warehouse.AddTrinket(equip)
                    : TeamMgr.Instance.EquipBox.AddEquip(equip.OwnerUnitId, equip);
                if (!stored)
                    return false;
                LootBag.RemoveSlotAt(slotIndex);
                RecordTakenOut(equip.Name, 1);
                return true;
            }

            //道具：材料先补满仓库里未满的同材料组 之后才占用新格子（见 Warehouse.AddItem）
            int storedCount = TeamMgr.Instance.Warehouse.AddItem(slot.ItemId, slot.Count);
            if (storedCount <= 0)
                return false;
            int left = slot.Count - storedCount;
            LootBag.ReduceSlotAt(slotIndex, storedCount);
            RecordTakenOut(LootItemName(slot.ItemId), storedCount);
            if (left > 0)
                Debug.Log($"[战利品] 仓库格子不足 [{LootItemName(slot.ItemId)}]只带出{storedCount}件 剩下{left}件仍在战利品背包中");
            return true;
        }

        //记录一笔带出的物品（同名累计件数 供结算面板展示收获材料）
        private void RecordTakenOut(string displayName, int count)
        {
            if (string.IsNullOrEmpty(displayName) || count <= 0)
                return;
            TakenOutItems.TryGetValue(displayName, out int current);
            TakenOutItems[displayName] = current + count;
        }

        /// <summary>
        /// 一键带出全部战利品（逐格带出 能带多少带多少）
        /// 仓库/装备箱格子不够时未带出的内容仍留在战利品背包中 继续停留在带出挑选上
        /// </summary>
        /// <returns>未能带出的格数（0表示已全部带出）</returns>
        public int TakeOutAllLoot()
        {
            if (State != E_DungeonState.WaitLootTakeOut)
                return 0;
            //倒序逐格带出：带出后格子释出不影响未处理的下标
            for (int i = LootBag.Slots.Count - 1; i >= 0; --i)
                TakeOutLootAt(i);

            int left = LootBag.Slots.Count;
            if (left > 0)
                Debug.Log($"[战利品] 仓库/装备箱格子不足 还有{left}格战利品未能带出（可先丢弃或扩充存放处 或撤退放弃）");
            else
                Debug.Log("[战利品] 全部战利品已带出");
            return left;
        }

        /// <summary>
        /// 撤退返回大厅（结束本次副本）
        /// 还留在战利品背包中未带走的内容全部删除 不可找回
        /// </summary>
        public void Retreat()
        {
            if (State != E_DungeonState.WaitLootTakeOut)
                return;

            int abandoned = LootBag.Slots.Count;
            State = E_DungeonState.Success;
            LootBag.Clear();
            if (abandoned > 0)
                Debug.Log($"========== 撤退返回大厅 未带走的{abandoned}格战利品已全部丢弃 ==========");
            else
                Debug.Log("========== 撤退返回大厅 战利品已全部带出 ==========");
            OnDungeonEnded?.Invoke(true);
        }

        //道具名称（日志展示用 配置缺失时回退为ID）
        private string LootItemName(int itemId)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            return item != null ? item.name : itemId.ToString();
        }

        #endregion

        #region 经验结算

        //为本次派遣的每个单位结算副本经验（逐人生成结算快照 供结算面板展示升级/经验/新习得技能）
        //公式：副本基础 * (1 + 通过房间数 * roomExpRate) * 此单位在本副本的作用次数 * actExpRate
        //未通关时副本基础减半（见 DungeonConfig.failExpRate）
        private void SettleExp(bool success)
        {
            SettleSnapshots.Clear();
            for (int i = 0; i < Team.Count; ++i)
            {
                PlayerUnit member = Team[i];
                DungeonSettleSnapshot snapshot = new DungeonSettleSnapshot
                {
                    Member = member,
                    LevelBefore = member.LevelInfo.Level,
                    ExpBefore = member.LevelInfo.Exp,
                };
                SettleSnapshots.Add(snapshot);

                int exp = UnitLevel.CalcDungeonExp(Config, ClearedRoomCount, member.DungeonActCount, success);
                if (exp <= 0)
                {
                    Debug.Log($"[经验] {member.Name} 本次未产生作用次数 本次不获得经验");
                    continue;
                }
                Debug.Log($"[经验] {member.Name} 本次{(success ? "通关" : "未通关")} 通过{ClearedRoomCount}间房间 作用{member.DungeonActCount}次 结算经验{exp}");
                //走角色的经验入口：升级后自动习得新达等级要求的专属技能招式
                snapshot.ExpGained = exp;
                snapshot.LevelsGained = member.AddExp(exp);
                //新习得的技能招式直接按结算前后的等级区间从习得表里收集（与 AddExp 内部的自动习得同一判定）
                CollectNewLearned(member, snapshot);
            }
        }

        //收集结算期间新习得的技能招式：习得表中要求等级落在（结算前等级, 结算后等级】区间内的条目
        private static void CollectNewLearned(PlayerUnit member, DungeonSettleSnapshot snapshot)
        {
            if (snapshot.LevelsGained <= 0)
                return;
            IReadOnlyList<ActionLearnEntry> table = member.SkillBook.LearnTable;
            for (int i = 0; i < table.Count; ++i)
            {
                ActionLearnEntry entry = table[i];
                if (entry.requireLevel <= snapshot.LevelBefore || entry.requireLevel > member.LevelInfo.Level)
                    continue;
                ActionConfig action = TBConfigMgr.Instance.GetAction(entry.actionId);
                if (action != null)
                    snapshot.NewLearned.Add(action);
            }
        }

        #endregion
    }
}

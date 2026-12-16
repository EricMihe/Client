using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 存档管理器
    /// 多槽位独立存档：每个槽位一个json文件（Application.persistentDataPath/saves/save_槽位.json）
    /// 每个槽位可独立开新游戏（NewGame） 开出的新游戏流程互不影响；
    /// 存档范围：团队（成员/仓库/装备箱/金币）+ 任务（进行中/已交付）+ 游戏事件（标记/触发档案/待播队列）；
    /// 战斗/副本中途状态不入档（存读档只在大厅进行 副本期间一律拒绝 自动存档顺延到回大厅后补做）；
    /// 自动存档默认写入0号槽位 触发时机各有独立开关：定时间隔、副本通关、副本失败、交付任务、触发一次性事件、退出游戏，
    /// 触发带冷却去抖（交付任务连锁触发事件时只存一次）；
    /// 手动槽位可勾选为"游玩中"（SetPlaySlot 读档/开新游戏时自动勾选）勾选后自动存档覆盖该槽存档
    /// 相当于使用这个存档游玩 游玩进度自动存回该独立档案（取消勾选则恢复写入0号专用槽）；
    /// 使用前需在配置注册完成后调用一次 Init 挂接自动存档钩子 并由宿主每帧调用 Tick 驱动定时与顺延（见 TBCheatView）
    /// </summary>
    public partial class SaveMgr : BaseManager<SaveMgr>
    {
        /// <summary>存档格式版本（显式支持v4剧本引用迁移，其余旧版本拒绝加载）</summary>
        public const int SaveVersion = 5;

        /// <summary>存档槽位总数（0号为自动存档专用槽 1~5为手动槽）</summary>
        public const int SlotCount = 6;

        /// <summary>自动存档专用槽位下标</summary>
        public const int AutoSlotIndex = 0;

        /// <summary>自动存档触发冷却（秒 一串连锁节点（交付任务→触发事件）只存一次）</summary>
        public const float AutoSaveCooldown = 5f;

        /// <summary>自动存档总开关（关闭时所有自动存档时机一律不触发）</summary>
        public bool AutoSaveEnabled { get; set; } = true;

        /// <summary>定时自动存档开关（当前阶段只保留退出时存档 默认关闭 可由GM面板重新打开）</summary>
        public bool AutoSaveOnTimer { get; set; } = false;

        /// <summary>副本通关自动存档开关（当前阶段默认关闭）</summary>
        public bool AutoSaveOnDungeonSuccess { get; set; } = false;

        /// <summary>副本失败自动存档开关（当前阶段默认关闭）</summary>
        public bool AutoSaveOnDungeonFail { get; set; } = false;

        /// <summary>任务交付自动存档开关（当前阶段默认关闭）</summary>
        public bool AutoSaveOnQuestDelivered { get; set; } = false;

        /// <summary>事件相关自动存档开关（当前阶段默认关闭）</summary>
        public bool AutoSaveOnEventTriggered { get; set; } = false;

        /// <summary>退出游戏/退到后台自动存档开关</summary>
        public bool AutoSaveOnExit { get; set; } = true;

        /// <summary>定时自动存档间隔（秒 GM面板可调整）</summary>
        public float AutoSaveInterval { get; set; } = 300f;

        /// <summary>最近一次存读删操作的结果描述（供GM面板展示反馈）</summary>
        public string LastOpMsg { get; private set; } = "";

        //各槽位存档概要缓存（避免GM面板每帧绘制反复读盘 文件变动后失效重读）
        private SaveGameData[] slotCache;

        //定时自动存档的累计计时（秒）
        private float autoTimer;

        //距上次自动存档的经过时间（秒 冷却去抖用 初始视为已过冷却）
        private float sinceLastAuto = float.MaxValue;

        //副本期间收到的自动存档请求（顺延标记 回大厅后在 Tick 中补做）
        private bool pendingAuto;

        //是否已完成事件挂接（避免重复订阅）
        private bool inited;

        //闪退/强制退出提前存档是否已挂接（避免重复订阅）
        private bool crashGuardEnabled;

        /// <summary>当前活跃的存档槽位（-1=未开档 新游戏或读档后更新）</summary>
        public int CurrentSlot { get; private set; } = -1;

        /// <summary>勾选为"游玩中"的存档槽位（-1=未勾选 自动存档写入0号专用槽；勾选后自动存档覆盖该槽位存档）</summary>
        public int PlaySlot { get; private set; } = -1;

        /// <summary>
        /// 勾选/取消勾选某个槽位为"游玩中"：勾选后自动存档写入该槽位（覆盖该存档）
        /// 相当于使用这个存档游玩 游玩过程中的进度自动存回这个独立档案；
        /// 同一时刻只有一个槽位可勾选（勾选其它槽位自动替换） 传-1取消勾选恢复写入0号专用槽；
        /// 读档/开新游戏时自动勾选对应槽位
        /// </summary>
        public void SetPlaySlot(int index)
        {
            PlaySlot = HasValidGame ? AutoSlotIndex : -1;
            LastOpMsg = "游玩进度固定写入临时档；独立档位只能主动保存";
        }

        /// <summary>存档写入完成时广播（参数：槽位下标 供UI刷新/弹提示）</summary>
        public event Action<int> OnSaved;

        /// <summary>存档读取完成时广播（参数：槽位下标 供各界面整体刷新）</summary>
        public event Action<int> OnLoaded;

        /// <summary>游玩状态被整体替换时广播（读档/开新游戏后 参数：槽位下标）
        /// 供表现层作废旧状态下的进行时演出（如对话面板需立即中断 其待播队列已被存档整体替换）</summary>
        public event Action<int> OnGameReplaced;

        /// <summary>新游戏初始化时回调（由宿主订阅 在此回调中组建初始团队/给道具等 见 TBDemoData.SetupDemoGame）</summary>
        public event Action OnNewGameSetup;

        private SaveMgr() { }

        //存档目录（首次写档时创建）
        private static string SaveDir => Path.Combine(Application.persistentDataPath, "saves");

        //指定槽位的存档文件路径
        private static string SlotPath(int index) => Path.Combine(SaveDir, $"save_{index}.json");

        #region 初始化与自动存档驱动

        /// <summary>
        /// 初始化：挂接副本/任务/事件系统节点驱动自动存档
        /// 需在配置注册（TBDemoData.Install）完成后调用一次
        /// </summary>
        public void Init()
        {
            if (inited)
                return;
            inited = true;
            DungeonMgr.Instance.OnDungeonEnded += OnDungeonEnded;
            QuestMgr.Instance.OnQuestDelivered += OnQuestDelivered;
            GameEventMgr.Instance.OnEventTriggered += OnEventTriggered;
            GameEventMgr.Instance.OnScriptFinished += OnScriptFinished;
        }

        /// <summary>
        /// 每帧驱动（由宿主的 Update 调用）：推进定时自动存档 并补做副本期间顺延的自动存档
        /// </summary>
        public void Tick(float deltaTime)
        {
            TryCompleteOperation();
            if (deltaTime > 0f && sinceLastAuto < float.MaxValue)
                sinceLastAuto += deltaTime;

            if (!HasValidGame || IsRestoring || !AutoSaveEnabled)
                return;

            //副本期间顺延的自动存档：回到大厅后补做
            if (pendingAuto && !DungeonMgr.Instance.IsRunning)
            {
                pendingAuto = false;
                DoAutoSave("副本期间顺延");
                return;
            }

            //定时自动存档（副本期间不计时 避免回大厅瞬间立刻触发）
            if (DungeonMgr.Instance.IsRunning)
                return;
            if (!AutoSaveOnTimer)
                return;
            autoTimer += deltaTime;
            if (autoTimer >= AutoSaveInterval)
            {
                autoTimer = 0f;
                RequestAutoSave("定时");
            }
        }

        //副本结束钩子：通关成功/失败都自动存档（此刻 IsRunning 已为false 立即落盘）
        private void OnDungeonEnded(bool success)
        {
            if (success && AutoSaveOnDungeonSuccess)
                RequestAutoSave("副本通关");
            else if (!success && AutoSaveOnDungeonFail)
                RequestAutoSave("副本失败");
        }

        //任务交付钩子：交付领奖后自动存档（连锁触发的事件走冷却去抖 只存一次）
        private void OnQuestDelivered(QuestInstance quest)
        {
            if (AutoSaveOnQuestDelivered)
                RequestAutoSave($"交付任务[{quest.Config.name}]");
        }

        //事件触发钩子：一次性事件触发后自动存档（可重复事件不值得存 避免频繁落盘）
        private void OnEventTriggered(GameEventConfig config)
        {
            if (config.once && AutoSaveOnEventTriggered)
                RequestAutoSave($"触发事件[{config.name}]");
        }

        //剧本播完钩子：待播队列出队后立即补档（绕过冷却 触发时的存档往往刚写不久仍在冷却内）
        //不补档的话已播完的剧本会滞留在存档的待播队列中 每次读档都会重播该演出
        private void OnScriptFinished(PendingScript played)
        {
            if (AutoSaveOnEventTriggered)
                RequestAutoSave($"剧本播完[{played.scriptId}]", true);
        }

        /// <summary>
        /// 挂接闪退/强制退出的提前存档：出现未处理异常或严重错误日志时立刻把当前进度落盘，
        /// 避免闪退/强制退出导致整个会话进度丢失（由宿主在启动时调用一次）
        /// </summary>
        public void EnableCrashGuard()
        {
            // 异常期间不能保证模型完整；只保留功能开始前已经落盘的快照。
            if (!crashGuardEnabled) return;
            Application.logMessageReceived -= OnLogMessageReceived;
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
            crashGuardEnabled = false;
        }

        //Unity日志钩子：捕获到异常/断言失败即视为闪退前兆 立即提前存档
        private void OnLogMessageReceived(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Assert)
                EmergencySave(condition);
        }

        //托管运行时钩子：未捕获异常冒泡到顶层时提前存档（进程即将崩溃前的最后机会）
        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            EmergencySave("未捕获异常");
        }

        /// <summary>
        /// 紧急存档：忽略冷却/副本顺延等一切去抖策略立即落盘到游玩中槽位（无游玩槽则自动存档槽）
        /// 注意：Save内部仍会拒绝副本挑战中写档（中途状态不入档的底线不变）
        /// </summary>
        public void EmergencySave(string reason)
        {
            // 保留兼容入口，但绝不在异常回调或后台线程采集游戏状态。
        }

        /// <summary>
        /// 退出游戏/退到后台时自动存档（由宿主的 OnApplicationQuit/OnApplicationPause 调用）
        /// 副本挑战期间不存（中途状态不入档） 由总开关与退出开关双重控制
        /// </summary>
        public void SaveOnExit()
        {
            if (!HasValidGame || IsRestoring || !AutoSaveEnabled || !AutoSaveOnExit) return;
            if (operationSnapshot == null && !DungeonMgr.Instance.IsRunning)
                GameRuntime.ForgeQueue.ReclaimAll();
            DoAutoSave("退出游戏");
        }

        //受理一次自动存档请求：未启用忽略 冷却内去抖 副本期间顺延 其余立即落盘
        //bypassCooldown=true 用于"状态修正型"补档（如事件播完出队）：此类落盘必须生效 否则存档滞留旧状态
        private void RequestAutoSave(string reason, bool bypassCooldown = false)
        {
            if (!HasValidGame || IsRestoring || !AutoSaveEnabled)
                return;
            if (DungeonMgr.Instance.IsRunning)
            {
                pendingAuto = true;
                Debug.Log($"[存档] 自动存档（{reason}）顺延：副本挑战中 回大厅后补做");
                return;
            }
            //冷却去抖：刚存过的紧跟着的连锁请求不再重复落盘（状态修正型补档不受此限制）
            if (!bypassCooldown && sinceLastAuto < AutoSaveCooldown)
                return;
            DoAutoSave(reason);
        }

        //执行一次自动存档（默认写入自动存档专用槽 若勾选了游玩中槽位则覆盖该槽位的存档 并重置定时与冷却计时）
        private void DoAutoSave(string reason)
        {
            int targetSlot = AutoSlotIndex;
            if (Save(targetSlot, $"自动存档（{reason}）", true))
            {
                sinceLastAuto = 0f;
                autoTimer = 0f;
                //内存中的状态与写入的槽位内容一致 同步活跃槽位标记
                CurrentSlot = targetSlot;
            }
        }

        #endregion

        #region 槽位查询

        /// <summary>指定槽位是否已有存档</summary>
        public bool HasSave(int index)
        {
            return GetSlotInfo(index) != null;
        }

        /// <summary>
        /// 获取指定槽位的存档概要（名称/时间/是否自动 供槽位列表展示）
        /// </summary>
        /// <returns>该槽位的存档数据；空槽/文件损坏返回null</returns>
        public SaveGameData GetSlotInfo(int index)
        {
            if (index < 0 || index >= SlotCount)
                return null;
            if (slotCache == null)
                RefreshSlotCache();
            return slotCache[index];
        }

        //重读全部槽位文件刷新概要缓存（损坏的档案按空槽处理并告警）
        private void RefreshSlotCache()
        {
            slotCache = new SaveGameData[SlotCount];
            for (int i = 0; i < SlotCount; ++i)
            {
                string path = SlotPath(i);
                if (!File.Exists(path))
                    continue;
                try
                {
                    slotCache[i] = JsonUtility.FromJson<SaveGameData>(File.ReadAllText(path));
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[存档] 槽位{i}档案读取失败（按空槽处理）：{e.Message}");
                }
            }
        }

        #endregion

        #region 新游戏

        /// <summary>
        /// 在指定槽位开新游戏：清空全部运行时状态 → 回调宿主做新游戏内容初始化 → 存入该槽位
        /// 每个槽位各自独立的新游戏流程 互不影响；副本挑战期间不可开新游戏
        /// </summary>
        /// <returns>是否开档成功</returns>
        public bool NewGame(int index)
        {
            if (index < 0 || index >= SlotCount)
                return false;
            if (DungeonMgr.Instance.IsRunning)
            {
                LastOpMsg = "副本挑战中不能开新游戏";
                Debug.Log($"[存档] {LastOpMsg}");
                return false;
            }

            return ReplaceGame(AutoSlotIndex, null);
        }

        //清空全部运行时状态到"空游戏"（仓库/装备箱/成员/任务/事件/世界状态全部归零 容量恢复默认）
        private void ResetRuntime()
        {
            TeamMgr team = TeamMgr.Instance;
            team.LoadReset();
            team.Warehouse.LoadReset(0);
            team.EquipBox.LoadReset();
            QuestMgr.Instance.Clear();
            GameEventMgr.Instance.Clear();
            WorldStateStore.Instance.Clear();
            FunctionalAreaMgr.Instance.Clear();
            GameRuntime.Reset();
            VendorMgr.Instance.Clear();
        }

        #endregion

        #region 存档

        /// <summary>
        /// 把当前游玩状态写入指定槽位（已有档案直接覆盖）
        /// 副本挑战期间拒绝存档（副本中途状态不入档 存出来的档不完整）
        /// </summary>
        /// <param name="index">槽位下标</param>
        /// <param name="saveName">存档名称（空则按"存档N"命名）</param>
        /// <param name="isAuto">是否为自动存档（仅标记来源 供槽位展示）</param>
        /// <returns>是否存档成功</returns>
        public bool Save(int index, string saveName = null, bool isAuto = false)
        {
            if (!HasValidGame || IsRestoring || index < 0 || index >= SlotCount)
            {
                LastOpMsg = "当前没有可保存的有效游戏";
                return false;
            }
            if (isAuto) index = AutoSlotIndex;
            if ((operationSnapshot != null || DungeonMgr.Instance.IsRunning || SceneMgr.Instance.IsLoading || DialogueMgr.Instance.IsPlaying) && !isAuto)
            {
                LastOpMsg = "功能执行或副本挑战期间不能写入手动档";
                return false;
            }
            try
            {
                if (DungeonMgr.Instance.IsRunning && operationSnapshot == null)
                    throw new InvalidOperationException("副本中缺少进入前快照，拒绝保存不完整状态");
                SaveGameData data = operationSnapshot ?? Capture();
                return WriteAtomic(index, data, saveName, isAuto);
            }
            catch (Exception e)
            {
                LastOpMsg = $"槽位{index}写入失败，原档未覆盖：{e.Message}";
                Debug.LogWarning("[存档] " + LastOpMsg);
                return false;
            }
        }

        //把当前全部游玩状态采集为一份存档数据
        private SaveGameData Capture()
        {
            SaveGameData data = new SaveGameData();
            CaptureTeam(data.team);
            CaptureQuest(data.quest);
            CaptureGameEvent(data.gameEvent);
            CaptureWorldState(data.worldState);
            data.sceneName = CurrentSceneName;
            data.areaId = FunctionalAreaMgr.Instance.CurrentAreaId;
            data.dispatchIndices.AddRange(GameRuntime.DispatchIndices);
            data.standbyIndices.AddRange(GameRuntime.StandbyIndices);
            data.forge = GameRuntime.ForgeQueue.Capture();
            data.shelves = VendorMgr.Instance.CaptureShelves();
            return data;
        }

        //采集团队数据（仓库/装备箱/全部成员）
        private void CaptureTeam(TeamSaveData team)
        {
            Warehouse warehouse = TeamMgr.Instance.Warehouse;
            //仓库各道具分页的容量账本（材料/消耗品/贵重品每页独享容量 逐页采集）
            foreach (E_TBItemType type in Enum.GetValues(typeof(E_TBItemType)))
                team.warehouseSections.Add(new StorageSectionSaveData
                {
                    type = (int)type,
                    capacity = warehouse.GetCapacity(type),
                    expandedTimes = warehouse.GetExpandedTimes(type)
                });
            team.warehouseTrinketCapacity = warehouse.TrinketCapacity;
            team.warehouseTrinketExpandedTimes = warehouse.TrinketExpandedTimes;
            team.gold = warehouse.Gold;
            for (int i = 0; i < warehouse.ItemStacks.Count; ++i)
                team.warehouseItems.Add(new ItemStackSaveData
                {
                    itemId = warehouse.ItemStacks[i].ItemId,
                    count = warehouse.ItemStacks[i].Count
                });
            for (int i = 0; i < warehouse.Trinkets.Count; ++i)
                team.warehouseTrinkets.Add(CaptureEquip(warehouse.Trinkets[i]));

            EquipBox box = TeamMgr.Instance.EquipBox;
            for (int i = 0; i < box.TabUnitIds.Count; ++i)
            {
                int unitId = box.TabUnitIds[i];
                //每个角色页签独享容量 随页签一并采集
                EquipBoxTabSaveData tab = new EquipBoxTabSaveData
                {
                    unitId = unitId,
                    capacity = box.GetCapacity(unitId),
                    expandedTimes = box.GetExpandedTimes(unitId)
                };
                IReadOnlyList<EquipInstance> equips = box.GetEquips(unitId);
                for (int e = 0; e < equips.Count; ++e)
                    tab.equips.Add(CaptureEquip(equips[e]));
                team.equipBoxTabs.Add(tab);
            }

            var members = TeamMgr.Instance.Members;
            for (int i = 0; i < members.Count; ++i)
                team.members.Add(CaptureMember(members[i]));
        }

        //采集一名成员的运行时状态
        private MemberSaveData CaptureMember(PlayerUnit member)
        {
            MemberSaveData data = new MemberSaveData
            {
                unitId = member.Config.id,
                level = member.LevelInfo.Level,
                exp = member.LevelInfo.Exp,
                skillDrawCount = member.SkillDrawCount,
                bagCapacity = member.Bag.Capacity
            };
            for (int i = 0; i < member.Bag.ItemIds.Count; ++i)
            {
                //背包为固定槽位（0=空格） 空格不入档
                if (member.Bag.ItemIds[i] != 0)
                    data.bagItemIds.Add(member.Bag.ItemIds[i]);
            }
            foreach (var pair in member.SkillBook.AllLevels)
                data.learnedSkills.Add(new SkillLevelSaveData { actionId = pair.Key, level = pair.Value });
            //技能池按条目存ID（同ID一条 追加的额外次数按重复ID记录 使用次数为战斗内状态不入档）
            //特殊招式无需入档：习得即自动携带 读档时按技能账本重建
            for (int i = 0; i < member.SkillPool.Count; ++i)
            {
                data.skillPoolActionIds.Add(member.SkillPool[i].Config.id);
                for (int c = 0; c < member.SkillPool[i].ExtraTimes; ++c)
                    data.skillPoolActionIds.Add(member.SkillPool[i].Config.id);
            }
            for (int i = 0; i < member.Equips.Count; ++i)
                data.wornEquips.Add(CaptureEquip(member.Equips[i]));
            for (int i = 0; i < member.Trinkets.Count; ++i)
                data.trinkets.Add(CaptureEquip(member.Trinkets[i]));
            return data;
        }

        //采集一件装备/饰品实例（配置ID+剩余耐久）
        private EquipSaveData CaptureEquip(EquipInstance equip)
        {
            return new EquipSaveData { equipId = equip.ConfigId, durability = equip.Durability };
        }

        //采集任务数据（进行中任务的累计进度+已交付归档）
        private void CaptureQuest(QuestSaveData quest)
        {
            var activeQuests = QuestMgr.Instance.ActiveQuests;
            for (int i = 0; i < activeQuests.Count; ++i)
            {
                QuestInstance instance = activeQuests[i];
                QuestItemSaveData item = new QuestItemSaveData
                {
                    questId = instance.Config.id,
                    completedAnnounced = instance.CompletedAnnounced
                };
                //逐条目标存当前进度（实时统计类目标存入的计数读档时不生效 现算）
                for (int g = 0; g < instance.Config.goals.Count; ++g)
                    item.progress.Add(instance.GetProgress(g));
                quest.activeQuests.Add(item);
            }
            foreach (int id in QuestMgr.Instance.DeliveredIds)
                quest.deliveredIds.Add(id);
            quest.deliveredIds.Sort();
        }

        //采集游戏事件数据（事实计数表/触发档案/待播剧本）
        private void CaptureGameEvent(GameEventSaveData gameEvent)
        {
            List<EventFactRecord> facts = GameEventMgr.Instance.CollectFacts();
            for (int i = 0; i < facts.Count; ++i)
            {
                EventFactRecord fact = facts[i];
                gameEvent.facts.Add(new EventFactSaveData
                {
                    reportType = (int)fact.reportType,
                    targetId = fact.targetId,
                    subTargetId = fact.subTargetId,
                    count = fact.count,
                });
            }
            foreach (int id in GameEventMgr.Instance.AllTriggeredIds)
                gameEvent.triggeredIds.Add(id);
            gameEvent.triggeredIds.Sort();
            //两条待播队列摊平采集（CollectPending 已按出队顺序把即时队列排在前）
            List<PendingScript> pendings = GameEventMgr.Instance.CollectPending();
            for (int i = 0; i < pendings.Count; ++i)
                gameEvent.pendingScripts.Add(new PendingScriptSaveData
                {
                    scriptId = pendings[i].scriptId,
                    sourceEventId = pendings[i].sourceEventId,
                    timing = (int)pendings[i].timing,
                });
        }

        //采集世界状态档案（事件的声明式变化落地处 字典一律摊平为列表）
        private void CaptureWorldState(WorldStateSaveData worldState)
        {
            WorldStateStore store = WorldStateStore.Instance;
            foreach (var pair in store.AllSwitches)
                worldState.switches.Add(new WorldSwitchSaveData { key = pair.Key, on = pair.Value });
            for (int i = 0; i < store.AllVendorGoods.Count; ++i)
            {
                WorldVendorGoods goods = store.AllVendorGoods[i];
                worldState.vendorGoods.Add(new WorldVendorGoodsSaveData
                {
                    vendorId = goods.vendorId,
                    goodsType = (int)goods.goodsType,
                    goodsId = goods.goodsId,
                    price = goods.price,
                });
            }
            for (int i = 0; i < store.AllNodeRoomWeights.Count; ++i)
            {
                WorldNodeRoomWeight weight = store.AllNodeRoomWeights[i];
                worldState.nodeRoomWeights.Add(new WorldNodeRoomWeightSaveData
                {
                    dungeonId = weight.dungeonId,
                    nodeIndex = weight.nodeIndex,
                    roomId = weight.roomId,
                    weight = weight.weight,
                });
            }
            CaptureBuckets(store.AllUnitLoots, worldState.unitLoots);
            CaptureBuckets(store.AllInteractiveObjScripts, worldState.interactiveObjScripts);
            for (int i = 0; i < store.AllScriptBranches.Count; ++i)
            {
                WorldScriptBranch branch = store.AllScriptBranches[i];
                DialogueScriptConfig script = GetSaveDialogueScript(branch.scriptId);
                Require(DialogueFlow.FindNode(script, branch.nodeId) >= 0, $"剧本{branch.scriptId}追加节点失效：{branch.nodeId}");
                DialogueChoiceConfig choice = DialogueFlow.StableChoice(script, branch.choice);
                worldState.scriptBranches.Add(new WorldScriptBranchSaveData
                {
                    scriptId = branch.scriptId,
                    nodeId = branch.nodeId,
                    text = choice.text,
                    targetNodeId = choice.targetNodeId,
                    reportCustomId = choice.reportCustomId,
                    branchId = choice.branchId,
                });
            }
            foreach (var pair in store.AllAttrDeltas)
            {
                WorldStateStore.SplitAttrKey(pair.Key, out int unitId, out E_AttributeType type);
                worldState.attrDeltas.Add(new WorldAttrDeltaSaveData { unitId = unitId, attrType = (int)type, delta = pair.Value });
            }
        }

        //把一份"主对象ID → 追加ID列表"型档案摊平为存档条目（现仅单位动态掉落在用）
        private static void CaptureBuckets(IReadOnlyDictionary<int, List<int>> buckets, List<WorldOwnedIdSaveData> target)
        {
            foreach (var pair in buckets)
            {
                List<int> list = pair.Value;
                for (int i = 0; list != null && i < list.Count; ++i)
                    target.Add(new WorldOwnedIdSaveData { ownerId = pair.Key, valueId = list[i] });
            }
        }

        #endregion

        #region 读档

        /// <summary>
        /// 读取指定槽位的存档并整体还原游玩状态（当前进度直接被覆盖）
        /// 副本挑战期间拒绝读档；版本不匹配的旧档拒绝加载
        /// </summary>
        /// <returns>是否读档成功</returns>
        public bool Load(int index)
        {
            if (DungeonMgr.Instance.IsRunning)
            {
                LastOpMsg = "副本挑战中不能读档";
                Debug.Log($"[存档] {LastOpMsg}");
                return false;
            }
            SaveGameData data;
            try
            {
                if (index < 0 || index >= SlotCount) return false;
                data = JsonUtility.FromJson<SaveGameData>(File.ReadAllText(SlotPath(index)));
            }
            catch (Exception e) { LastOpMsg = "读档失败，当前游戏未改变：" + e.Message; return false; }
            if (data == null)
            {
                LastOpMsg = $"槽位{index}没有可用的存档";
                Debug.Log($"[存档] {LastOpMsg}");
                return false;
            }
            if (data.version != SaveVersion && data.version != 4)
            {
                LastOpMsg = $"槽位{index}存档版本不匹配（档案v{data.version} 当前v{SaveVersion}）";
                Debug.LogWarning($"[存档] {LastOpMsg}");
                return false;
            }
            try
            {
                // 只转换独立反序列化的候选档；全部转换和预检成功之前不进入世界替换事务。
                MigrateDialogueSaveData(data);
                Validate(data);
            }
            catch (Exception e)
            {
                LastOpMsg = "读档迁移/验证失败，当前世界及原档未改变：" + e.Message;
                Debug.LogWarning("[存档] " + LastOpMsg);
                return false;
            }

            return ReplaceGame(index, data);
        }

        // v4 -> v5：只改候选档中的剧本引用，布局版本与待播队列原样保留。
        private static void MigrateDialogueSaveData(SaveGameData data)
        {
            if (data.version != 4) return;
            Require(data.worldState != null && data.worldState.scriptBranches != null, "旧档缺少世界状态或剧本分支列表");
            var migrated = new List<WorldScriptBranchSaveData>();
            foreach (WorldScriptBranchSaveData branch in data.worldState.scriptBranches)
            {
                Require(branch != null, "旧档包含空剧本分支");
                DialogueScriptConfig script = GetSaveDialogueScript(branch.scriptId);
                string nodeId = string.IsNullOrEmpty(branch.nodeId)
                    ? DialogueFlow.LegacyNodeId(script, branch.nodeIndex) : branch.nodeId;
                Require(DialogueFlow.FindNode(script, nodeId) >= 0,
                    $"剧本{branch.scriptId}原追加节点已删除或失效：{nodeId}");
                DialogueChoiceConfig choice = DialogueFlow.StableChoice(script, new DialogueChoiceConfig
                {
                    text = branch.text,
                    targetNodeId = branch.targetNodeId,
                    jumpToNode = branch.jumpToNode,
                    reportCustomId = branch.reportCustomId,
                    branchId = branch.branchId
                });
                migrated.Add(new WorldScriptBranchSaveData
                {
                    scriptId = branch.scriptId,
                    nodeId = nodeId,
                    text = choice.text,
                    targetNodeId = choice.targetNodeId,
                    reportCustomId = choice.reportCustomId,
                    branchId = choice.branchId
                });
            }
            data.worldState.scriptBranches = migrated;
            data.version = SaveVersion;
        }

        // 与SaveSafety的整体预检共用，既保护读档也保护原子写档及操作快照。
        private static void ValidateDialogueSaveData(SaveGameData data)
        {
            foreach (PendingScriptSaveData pending in data.gameEvent.pendingScripts)
                GetSaveDialogueScript(pending.scriptId);
            foreach (WorldOwnedIdSaveData pending in data.worldState.interactiveObjScripts)
                GetSaveDialogueScript(pending.valueId);
            foreach (WorldScriptBranchSaveData branch in data.worldState.scriptBranches)
            {
                DialogueScriptConfig script = GetSaveDialogueScript(branch.scriptId);
                Require(DialogueFlow.FindNode(script, branch.nodeId) >= 0,
                    $"剧本{branch.scriptId}追加节点失效：{branch.nodeId}");
                Require(branch.nodeIndex == -1 && branch.jumpToNode == -1, "v5剧本分支仍包含旧下标引用");
                Require(DialogueFlow.FindNode(script, branch.targetNodeId) != -2,
                    $"剧本{branch.scriptId}分支跳转目标失效：{branch.targetNodeId}");
            }
        }

        private static DialogueScriptConfig GetSaveDialogueScript(int scriptId)
        {
            Require(TBConfigMgr.Instance.AllDialogueScripts.TryGetValue(scriptId, out DialogueScriptConfig script)
                && script != null, "剧本配置不存在：" + scriptId);
            List<string> errors = DialogueFlow.Validate(script);
            Require(errors.Count == 0, $"剧本{scriptId}引用无效：" + string.Join("；", errors));
            return script;
        }

        //按存档整体还原游玩状态（还原顺序：事件→世界状态→任务→团队 事件/状态/任务先就位 避免团队重建期间的查询拿到旧状态）
        private void Restore(SaveGameData data)
        {
            RestoreGameEvent(data.gameEvent);
            RestoreWorldState(data.worldState);
            RestoreQuest(data.quest);
            RestoreTeam(data.team);
            GameRuntime.Reset();
            GameRuntime.DispatchIndices.AddRange(data.dispatchIndices);
            GameRuntime.StandbyIndices.AddRange(data.standbyIndices);
            GameRuntime.ForgeQueue.Restore(data.forge);
            FunctionalAreaMgr.Instance.RestoreArea(data.areaId);
            CurrentSceneName = string.IsNullOrEmpty(data.sceneName) ? "Map" : data.sceneName;
            VendorMgr.Instance.RestoreShelves(data.shelves);
        }

        //还原游戏事件数据（不广播触发事件 待播剧本按各自的时机照常演出）
        private void RestoreGameEvent(GameEventSaveData gameEvent)
        {
            GameEventMgr.Instance.Clear();
            for (int i = 0; i < gameEvent.facts.Count; ++i)
            {
                EventFactSaveData fact = gameEvent.facts[i];
                GameEventMgr.Instance.LoadFact((E_GameEventTriggerType)fact.reportType, fact.targetId, fact.subTargetId, fact.count);
            }
            for (int i = 0; i < gameEvent.triggeredIds.Count; ++i)
                GameEventMgr.Instance.LoadTriggeredId(gameEvent.triggeredIds[i]);
            for (int i = 0; i < gameEvent.pendingScripts.Count; ++i)
                GameEventMgr.Instance.LoadPendingScript(gameEvent.pendingScripts[i].scriptId,
                    gameEvent.pendingScripts[i].sourceEventId, (E_ScriptPlayTiming)gameEvent.pendingScripts[i].timing);
        }

        //还原世界状态档案（逐条直写回档案 不重跑任何变化 所在功能区也一并回到大厅）
        private void RestoreWorldState(WorldStateSaveData worldState)
        {
            WorldStateStore store = WorldStateStore.Instance;
            store.Clear();
            FunctionalAreaMgr.Instance.Clear();
            for (int i = 0; i < worldState.switches.Count; ++i)
                store.LoadSwitch(worldState.switches[i].key, worldState.switches[i].on);
            for (int i = 0; i < worldState.vendorGoods.Count; ++i)
            {
                WorldVendorGoodsSaveData goods = worldState.vendorGoods[i];
                store.AddVendorGoods(goods.vendorId, (E_ShopGoodsType)goods.goodsType, goods.goodsId, goods.price);
            }
            for (int i = 0; i < worldState.nodeRoomWeights.Count; ++i)
            {
                WorldNodeRoomWeightSaveData weight = worldState.nodeRoomWeights[i];
                store.LoadNodeRoomWeight(weight.dungeonId, weight.nodeIndex, weight.roomId, weight.weight);
            }
            for (int i = 0; i < worldState.unitLoots.Count; ++i)
                store.LoadUnitLoot(worldState.unitLoots[i].ownerId, worldState.unitLoots[i].valueId);
            for (int i = 0; i < worldState.interactiveObjScripts.Count; ++i)
                store.LoadInteractiveObjScript(worldState.interactiveObjScripts[i].ownerId, worldState.interactiveObjScripts[i].valueId);
            for (int i = 0; i < worldState.scriptBranches.Count; ++i)
            {
                WorldScriptBranchSaveData branch = worldState.scriptBranches[i];
                store.LoadScriptBranch(branch.scriptId, branch.nodeId, new DialogueChoiceConfig
                {
                    text = branch.text,
                    targetNodeId = branch.targetNodeId,
                    jumpToNode = -1,
                    reportCustomId = branch.reportCustomId,
                    branchId = branch.branchId,
                });
            }
            for (int i = 0; i < worldState.attrDeltas.Count; ++i)
            {
                WorldAttrDeltaSaveData attr = worldState.attrDeltas[i];
                store.LoadAttrDelta(attr.unitId, (E_AttributeType)attr.attrType, attr.delta);
            }
        }

        //还原任务数据（不广播接取/达成事件 不做自动接取 以存档为准）
        private void RestoreQuest(QuestSaveData quest)
        {
            QuestMgr.Instance.Clear();
            for (int i = 0; i < quest.deliveredIds.Count; ++i)
                QuestMgr.Instance.LoadDeliveredId(quest.deliveredIds[i]);
            for (int i = 0; i < quest.activeQuests.Count; ++i)
            {
                QuestItemSaveData item = quest.activeQuests[i];
                QuestInstance instance = QuestMgr.Instance.LoadActiveQuest(item.questId);
                instance?.LoadProgress(item.progress, item.completedAnnounced);
            }
        }

        //还原团队数据（仓库/装备箱原地清空重载（实例不可替换 事件系统订阅着仓库） 成员整体重建）
        private void RestoreTeam(TeamSaveData team)
        {
            //仓库：原地清空后直写金币 再逐页写回容量账本 最后按存档补回叠组与饰品（不广播入库事件）
            Warehouse warehouse = TeamMgr.Instance.Warehouse;
            warehouse.LoadReset(team.gold);
            for (int i = 0; i < team.warehouseSections.Count; ++i)
            {
                StorageSectionSaveData section = team.warehouseSections[i];
                warehouse.LoadSection((E_TBItemType)section.type, section.capacity, section.expandedTimes);
            }
            warehouse.LoadTrinketSection(team.warehouseTrinketCapacity, team.warehouseTrinketExpandedTimes);
            for (int i = 0; i < team.warehouseItems.Count; ++i)
                warehouse.LoadItemStack(team.warehouseItems[i].itemId, team.warehouseItems[i].count);
            for (int i = 0; i < team.warehouseTrinkets.Count; ++i)
                warehouse.LoadTrinket(RestoreEquip(team.warehouseTrinkets[i]));

            //装备箱：先按存档顺序铺页签并写回各页签的容量账本（含已锁定角色保留的页签）再逐件放回装备
            EquipBox box = TeamMgr.Instance.EquipBox;
            box.LoadReset();
            for (int i = 0; i < team.equipBoxTabs.Count; ++i)
                box.LoadTab(team.equipBoxTabs[i].unitId, team.equipBoxTabs[i].capacity, team.equipBoxTabs[i].expandedTimes);

            //成员：清空后按存档逐个重建（AddMember 会补做装备箱页签 已有页签自动忽略）
            TeamMgr.Instance.LoadReset();
            for (int i = 0; i < team.members.Count; ++i)
                RestoreMember(team.members[i]);

            //装备箱内容最后放回（等成员页签全部就位 保持存档时的格子顺序）
            for (int i = 0; i < team.equipBoxTabs.Count; ++i)
            {
                EquipBoxTabSaveData tab = team.equipBoxTabs[i];
                for (int e = 0; e < tab.equips.Count; ++e)
                    box.LoadEquip(tab.unitId, RestoreEquip(tab.equips[e]));
            }
        }

        //还原一名成员：新建角色后覆盖式还原等级/账本/技能池/携带/装备/背包
        private void RestoreMember(MemberSaveData data)
        {
            PlayerUnit member = TeamMgr.Instance.AddMember(data.unitId);
            if (member == null)
            {
                throw new InvalidDataException($"角色配置{data.unitId}无法恢复");
            }
            //等级与技能账本先就位（技能池条目的权重回查依赖账本无关 但账本决定角色面板的升级判定）
            member.LevelInfo.LoadLevelExp(data.level, data.exp);
            for (int i = 0; i < data.learnedSkills.Count; ++i)
                member.SkillBook.LoadLevel(data.learnedSkills[i].actionId, data.learnedSkills[i].level);
            //构造时自动分发的技能池/携带作废 按存档精确重建（同ID重复条目合并进同一条目的额外使用次数）
            member.LoadClearPools();
            member.LoadLimits(data.skillDrawCount);
            for (int i = 0; i < data.skillPoolActionIds.Count; ++i)
                member.LoadAddSkillPoolEntry(data.skillPoolActionIds[i]);
            //特殊招式不入档：账本已就位 直接按已习得的招式重建携带
            member.LoadRebuildSpecials();
            //身上装备：构造时穿上的初始装备作废 按存档逐件穿回（各自耐久一并还原 存档允许已脱下的空位）
            member.LoadClearEquips();
            for (int i = 0; i < data.wornEquips.Count; ++i)
                member.LoadAddEquip(RestoreEquip(data.wornEquips[i]));
            for (int i = 0; i < data.trinkets.Count; ++i)
                member.LoadEquipTrinket(RestoreEquip(data.trinkets[i]));
            //随身背包：容量与逐格道具
            member.Bag.SetCapacity(data.bagCapacity);
            for (int i = 0; i < data.bagItemIds.Count; ++i)
            {
                if (data.bagItemIds[i] != 0)
                    member.Bag.AddItem(data.bagItemIds[i]);
            }
        }

        //按存档重建一件装备/饰品实例（配置已删除时返回null 调用侧各Load方法判空跳过）
        private EquipInstance RestoreEquip(EquipSaveData data)
        {
            return EquipInstance.CreateForLoad(data.equipId, data.durability)
                ?? throw new InvalidDataException($"装备配置{data.equipId}无法恢复");
        }

        #endregion

        #region 删档

        /// <summary>
        /// 删除指定槽位的存档文件（不可恢复）
        /// </summary>
        /// <returns>是否删除成功（空槽返回false）</returns>
        public bool Delete(int index)
        {
            if (index < 0 || index >= SlotCount)
                return false;
            string path = SlotPath(index);
            if (!File.Exists(path))
            {
                LastOpMsg = $"槽位{index}没有存档可删除";
                return false;
            }
            try
            {
                File.Delete(path);
            }
            catch (Exception e)
            {
                LastOpMsg = $"槽位{index}删除失败：{e.Message}";
                Debug.LogError($"[存档] {LastOpMsg}");
                return false;
            }
            slotCache = null;
            //被删的正是游玩中勾选的槽位：自动取消勾选（否则下一次自动存档会立刻重建该槽）
            if (PlaySlot == index)
                PlaySlot = -1;
            LastOpMsg = $"已删除槽位{index}的存档";
            Debug.Log($"[存档] {LastOpMsg}");
            return true;
        }

        #endregion
    }
}

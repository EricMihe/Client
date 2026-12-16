using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 回合制玩法框架的可视化调试界面（IMGUI实现 无需任何预制体）
    /// 挂到场景中任意物体上运行后 可用鼠标完整操作整个玩法流程：
    ///   大厅（查看团队/仓库、卸下饰品、选择携带特殊招式、商店购买、派遣开启副本）→ 房间三选一 →
    ///   战斗（三种行动方式切换、手牌出招、目标选择、敌方意图展示）→ 战利品拿取 → 通关结算（挑选带出战利品/撤退）
    /// 注意：与 TBGameExample（自动演示）二选一挂载 不要同时使用；
    /// 接入正式UI时 本脚本中的各段绘制逻辑可直接对应替换为 UIMgr 管理的面板
    /// </summary>
    public class TBDebugView : MonoBehaviour
    {
        //行动大类页签的显示顺序与文案
        private static readonly string[] CategoryNames = { "释放技能", "道具使用", "特殊招式" };
        private static readonly E_ActionCategory[] CategoryOrder =
            { E_ActionCategory.Skill, E_ActionCategory.Item, E_ActionCategory.Special };

        //仓库分类页签文案（每页独享容量 依次为材料/消耗品/贵重品/饰品）
        private static readonly string[] WarehouseFilterNames = { "材料", "消耗品", "贵重品", "饰品" };

        //等待选择目标的行动信息（点击单体行动后进入选目标模式）
        private E_ActionCategory pendingCategory;
        private int pendingIndex = -1;
        private ActionConfig pendingAction;

        //滚动位置
        private Vector2 scrollPos;

        //当前正在查看属性的单位（为null时不显示属性弹窗）
        private BattleUnit inspectedUnit;

        //属性弹窗内是否展开展示该单位的技能招式池
        private bool showSkillPool;

        //技能招式池中当前展开详情的条目标识（用“分组+下标”作为key区分 为null时全部收起）
        private string poolDetailKey;

        //属性弹窗的滚动位置
        private Vector2 inspectScrollPos;

        //战斗日志的滚动位置与上次条数（有新日志时自动滚到底部）
        private Vector2 logScrollPos;
        private int lastLogCount;

        //大厅中勾选的派遣成员下标（至少一人、至多 DispatchCount 人）
        private List<int> dispatchSelection = new List<int>();

        //仓库当前的分类页签（0材料 1消耗品 2贵重品 3饰品）
        private int warehouseFilter;

        //仓库取出操作的目标成员下标
        private int warehouseMemberIndex;

        //装备箱当前选中的页签下标（依次对应 EquipBox.TabUnitIds）
        private int equipBoxTab;

        //仓库/装备箱/战利品背包中当前展开详情的条目标识（用“区域+页签+下标”作为key区分 为null时全部收起）
        private string storeDetailKey;

        //副本内的战利品背包查看是否展开（副本全程可随时查看当前已拿取的战利品）
        private bool showLootBag;

        //通关结算带出环节的提示文案（存不下/只带出一部分时在带出面板上提示 为null时不展示）
        private string lootTakeOutTips;

        //偶遇房间的反馈文本（进入配了 customEventId 的房间时设置 本次副本内展示）
        private string eventRoomTips;

        //商家区当前选中的商家页签下标（对应 VendorMgr.GetOpenVendorIds 的开放列表）
        private int vendorTab;

        //当前展开收购台的商家标识（卖出仓库/装备箱东西的面板 同一时刻只展开一个 为null时全部收起）
        private string tradeCounterKey;

        //上一帧的副本状态（状态切换时清除属性查看目标 避免引用已离场的战斗单位）
        private E_DungeonState lastDungeonState = E_DungeonState.None;

        //当前过场事件已展示到的对话句下标（播完一个事件后归零 供下一个事件从头播）
        private int eventDialogIndex;

        //是否启用新版对话演出（UGUI视觉小说面板 见 DialogueMgr）
        //关闭则回退到本类内的IMGUI逐句播放（DrawGameEventPlayback）两路互斥 同一时刻只有一路在消费待播队列
        private bool useNewDialogue = true;

        private bool standalone;

        private void Start()
        {
            standalone = FindObjectOfType<GameEntry>() == null;
            if (!standalone) { enabled = false; return; }
            //注册演示配置并组建团队（多个案例成员 供派遣/成员管理演示）
            if (!SaveMgr.Instance.HasValidGame)
            {
                TBDemoData.Install();
                TBConfigAssetInstaller.Install();
                SaveMgr.Instance.Init();
                SaveMgr.Instance.OnNewGameSetup -= TBDemoData.SetupDemoGame;
                SaveMgr.Instance.OnNewGameSetup += TBDemoData.SetupDemoGame;
                if (!SaveMgr.Instance.NewGame(0)) Debug.LogError(SaveMgr.Instance.LastOpMsg);
            }
            //叠加安装独立配置资产（与GameEntry一致：配置资产同ID覆盖演示注册 否则窗口里改的配置会被演示值顶掉）

            //初始化任务系统：挂接战斗/副本事件驱动进度追踪 并自动接取已解锁的主线任务
            QuestMgr.Instance.Init();

            //初始化游戏事件系统：挂接副本/任务节点驱动事实档案与过场触发
            GameEventMgr.Instance.Init();

            //偶遇反馈：副本界面展示一条偶遇消息（正式UI可做成房间内交互演出）
            DungeonMgr.Instance.OnEventRoomEntered += room =>
                eventRoomTips = $"偶遇[{room.name}]：救出了他 平安通关后他会来大厅答谢";

            //读档/开新游戏整体替换游戏状态：立即中断旧的进行时演出
            //（待播队列已被新存档整体替换 旧演出继续播完会误出队新存档的队列）
            SaveMgr.Instance.OnGameReplaced += _ => DialogueMgr.Instance.AbortPlayback();
        }

        private void OnApplicationQuit()
        {
            if (standalone) SaveMgr.Instance.SaveOnExit();
        }

        private void OnApplicationPause(bool paused)
        {
            if (standalone && paused) SaveMgr.Instance.SaveOnExit();
        }

        private void Update()
        {
            SaveMgr.Instance.Tick(Time.unscaledDeltaTime);
            //调试场景没有 GameEntry 的每帧驱动 这里补上待播队列消费（幂等入口 可每帧调）：
            //副本中触发的即时演出全靠这一句才能被消费；
            //走IMGUI简易演出时不交给UGUI 避免两路同时抢同一队列
            if (useNewDialogue)
                DialogueMgr.Instance.TryPlayPending();
        }

        private void OnGUI()
        {
            if (TBCheatView.BlocksGameInput) return;
            GUILayout.BeginArea(new Rect(10, 10, 640, Screen.height - 20), GUI.skin.box);
            scrollPos = GUILayout.BeginScrollView(scrollPos);

            //UGUI演出占屏：正在演出（含副本中的即时演出）或已有可演剧本在等面板加载时 IMGUI只留一行提示
            //避免调试界面与演出面板抢画面与输入；走IMGUI简易演出时不占屏（仍由 DrawLobby 自绘对话）
            if (useNewDialogue && (DialogueMgr.Instance.IsPlaying || GameEventMgr.Instance.HasPlayablePending()))
            {
                GUILayout.Label("========== 过场 ==========");
                //带上待播条数（多条剧本排队时能看出消费进度）
                GUILayout.Label($"（对话演出中……请在游戏画面上点击推进 待播 {GameEventMgr.Instance.PendingCount} 条）");
                GUILayout.EndScrollView();
                GUILayout.EndArea();
                //演出期间也要跟上副本状态变化 否则拖到演出结束才清理会显得突兀
                if (DungeonMgr.Instance.State != lastDungeonState)
                {
                    lastDungeonState = DungeonMgr.Instance.State;
                    inspectedUnit = null;
                    lootTakeOutTips = null;
                }
                return;
            }

            DungeonMgr dungeon = DungeonMgr.Instance;
            switch (dungeon.State)
            {
                //未开始/已结束：显示大厅
                case E_DungeonState.None:
                case E_DungeonState.Success:
                case E_DungeonState.Failed:
                    DrawLobby(dungeon);
                    break;
                case E_DungeonState.WaitNodeSelect:
                    DrawNodeSelect(dungeon);
                    break;
                case E_DungeonState.InRoom:
                    DrawBattle(dungeon);
                    break;
                case E_DungeonState.WaitLootPick:
                    DrawLootPick(dungeon);
                    break;
                //通关后的战利品带出环节（挑选带出/全部带出/撤退）
                case E_DungeonState.WaitLootTakeOut:
                    DrawLootTakeOut(dungeon);
                    break;
            }

            //副本期间全程展示任务追踪（进行中任务的目标进度 交付仍回大厅任务板进行）
            if (dungeon.IsRunning)
                DrawQuestTracker();

            //战斗期间与战利品阶段展示战斗日志
            if (dungeon.State == E_DungeonState.InRoom || dungeon.State == E_DungeonState.WaitLootPick)
                DrawBattleLog();

            GUILayout.EndScrollView();
            GUILayout.EndArea();

            //副本状态切换时清除查看目标（避免引用已离场的战斗单位）
            //大厅与战斗中都可点击成员/单位弹出属性面板
            if (dungeon.State != lastDungeonState)
            {
                lastDungeonState = dungeon.State;
                inspectedUnit = null;
                lootTakeOutTips = null;
            }

            //属性弹窗（主面板右侧 点击单位属性按钮后弹出）
            if (inspectedUnit != null)
                DrawUnitInspector();
        }

        #region 大厅

        //大厅：成员管理（点击查看属性/勾选派遣/饰品道具入库）、仓库分类展示与取出、派遣进入副本
        private void DrawLobby(DungeonMgr dungeon)
        {
            //有待播剧本时优先播放（覆盖大厅内容 逐句推进 播完自动回到大厅）
            //UGUI路线的占屏已在 OnGUI 统一拦下 走到这里只剩IMGUI简易演出这一路
            if (GameEventMgr.Instance.HasPending)
            {
                DrawGameEventPlayback();
                return;
            }

            GUILayout.Label("========== 大厅 ==========");
            //演出方式开关（仅在无待播事件时可切 避免切换瞬间两路同时消费队列）
            useNewDialogue = GUILayout.Toggle(useNewDialogue, "新版对话演出（UGUI视觉小说面板）");
            if (dungeon.State == E_DungeonState.Success)
                GUILayout.Label("上次副本：通关成功！");
            else if (dungeon.State == E_DungeonState.Failed)
                GUILayout.Label("上次副本：挑战失败...");

            //金币独立显示（通用货币 不占仓库道具格 由仓库独立计数）
            GUILayout.Label($"金币：{TeamMgr.Instance.Gold}");

            DrawMemberList();
            DrawWarehouse();
            DrawEquipBox();
            DrawVendors();
            DrawQuests();

            GUILayout.Space(10);
            //派遣勾选的成员进入副本（至少一人、至多三人 副本列表按解锁事件收口后的开放结果展示 见 DungeonMgr.IsDungeonOpen）
            int count = dispatchSelection.Count;
            List<int> dungeonIds = DungeonMgr.Instance.GetOpenDungeonIds();
            GUI.enabled = count >= 1 && count <= TeamMgr.DispatchCount;
            for (int i = 0; i < dungeonIds.Count; ++i)
            {
                DungeonConfig dungeonCfg = TBConfigMgr.Instance.GetDungeon(dungeonIds[i]);
                if (GUILayout.Button($"派遣勾选的 {count} 名成员 进入副本[{dungeonCfg.name}]", GUILayout.Height(36)))
                {
                    List<PlayerUnit> team = TeamMgr.Instance.Dispatch(new List<int>(dispatchSelection));
                    if (team != null)
                    {
                        dispatchSelection.Clear();
                        eventRoomTips = null;   //新一次副本 清掉上次的偶遇反馈
                        DungeonMgr.Instance.StartDungeon(dungeonIds[i], team);
                    }
                }
            }
            GUI.enabled = true;
            if (count == 0)
                GUILayout.Label($"（请先在成员列表中勾选1~{TeamMgr.DispatchCount}名成员）");
        }

        //团队成员列表：勾选派遣、点击名字弹出属性面板、身上饰品道具入库、调整携带的特殊招式
        private void DrawMemberList()
        {
            GUILayout.Label($"---- 团队成员（勾选1~{TeamMgr.DispatchCount}人派遣 点击名字查看装备/饰品/全部属性）----");
            IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
            //调试用的发经验（本帧被点中的成员下标 布局结束后统一结算）
            int expMemberIndex = -1;
            for (int i = 0; i < members.Count; ++i)
            {
                PlayerUnit m = members[i];

                GUILayout.BeginHorizontal();
                //派遣勾选（正式UI中对应成员头像上的选中态）
                bool selected = dispatchSelection.Contains(i);
                bool toggled = GUILayout.Toggle(selected, "派遣", GUILayout.Width(56));
                if (toggled != selected)
                {
                    if (toggled)
                        dispatchSelection.Add(i);
                    else
                        dispatchSelection.Remove(i);
                }
                //点击成员名字弹出属性面板（复用战斗中的属性弹窗 展示装备/饰品/全部属性）
                if (GUILayout.Button(m.Name, GUILayout.Width(100)))
                    SetInspectedUnit(m);
                //等级与经验：升到下一级所需经验优先取独立配置 没配的等级按固定算法增长 满级后不再累积
                UnitLevel level = m.LevelInfo;
                string expText = level.IsMaxLevel ? "已满级" : $"经验{level.Exp}/{level.ExpToNextLevel}";
                GUILayout.Label($"{level.Level}级/最高{level.MaxLevel}级 {expText} 生命{m.Attributes.MaxHp} 饰品{m.Trinkets.Count}/{PlayerUnit.MaxTrinketCount} 背包{m.Bag.ItemIds.Count}/{m.Bag.Capacity}");
                //调试按钮：直接发一笔经验（演示升级后自动习得新的技能招式 免得反复跑副本）
                GUI.enabled = !level.IsMaxLevel;
                if (GUILayout.Button("+100经验", GUILayout.Width(70)))
                    expMemberIndex = i;
                GUI.enabled = true;
                GUILayout.EndHorizontal();

                //身上饰品：卸下并存入仓库；背包道具：存入仓库（叠加）
                GUILayout.BeginHorizontal();
                GUILayout.Space(60);
                EquipInstance trinketToStore = null;
                for (int t = 0; t < m.Trinkets.Count; ++t)
                {
                    if (GUILayout.Button($"卸下[{m.Trinkets[t].Name}]入库"))
                        trinketToStore = m.Trinkets[t];
                }
                int bagToStore = -1;
                for (int b = 0; b < m.Bag.ItemIds.Count; ++b)
                {
                    TBItemConfig item = TBConfigMgr.Instance.GetItem(m.Bag.ItemIds[b]);
                    if (GUILayout.Button($"存[{item.name}]入库"))
                        bagToStore = b;
                }
                if (m.Trinkets.Count == 0 && m.Bag.ItemIds.Count == 0)
                    GUILayout.Label("（身上没有可存入仓库的饰品/道具）");
                GUILayout.EndHorizontal();

                //布局结束后再执行流转 避免在遍历中修改集合（卸下的就是点中的那一件）
                if (trinketToStore != null)
                    TeamMgr.Instance.UnequipTrinketToWarehouse(i, trinketToStore);
                if (bagToStore >= 0)
                    TeamMgr.Instance.StoreBagItemToWarehouse(i, bagToStore);

                //特殊招式：习得即自动携带（无携带上限 不再有卸下/换携操作 此处仅展示）
                GUILayout.BeginHorizontal();
                GUILayout.Space(60);
                GUILayout.Label($"招式{m.SpecialPool.Count}：", GUILayout.Width(70));
                for (int s = 0; s < m.SpecialPool.Count; ++s)
                    GUILayout.Label($"[{m.SpecialPool[s].Config.name}]");
                GUILayout.EndHorizontal();
            }

            //发经验也放到遍历结束后：升级可能自动习得新招式并自动携带 会改动技能池与携带列表
            if (expMemberIndex >= 0)
                members[expMemberIndex].AddExp(100);

            if (GUILayout.Button("一键卸下所有成员的饰品并存入仓库"))
                TeamMgr.Instance.UnequipAllMemberTrinkets();
        }

        //任务板：进行中任务的目标进度与交付、可接取任务的接取与放弃（演示正式UI接入时的接口用法）
        private void DrawQuests()
        {
            QuestMgr questMgr = QuestMgr.Instance;
            GUILayout.Label("---- 任务板（主线自动接取 支线在此接取 达成后在此交付领取奖励）----");

            //进行中的任务（含已达成待交付）布局结束后统一交付/放弃 避免在遍历中修改任务列表
            IReadOnlyList<QuestInstance> active = questMgr.ActiveQuests;
            if (active.Count == 0)
                GUILayout.Label("（当前没有进行中的任务）");
            int questToDeliver = 0;
            int questToAbandon = 0;
            for (int i = 0; i < active.Count; ++i)
            {
                QuestInstance quest = active[i];
                QuestConfig config = quest.Config;
                GUILayout.BeginHorizontal();
                string stateText = quest.State == E_QuestState.Completed ? "已达成" : "进行中";
                GUILayout.Label($"[{QuestTypeText(config.type)}]{config.name}（{stateText}）", GUILayout.Width(220));
                //所有目标达成后才可交付领奖
                GUI.enabled = quest.IsAllGoalsDone;
                if (GUILayout.Button("交付领奖", GUILayout.Width(80)))
                    questToDeliver = config.id;
                GUI.enabled = true;
                //主线任务不可放弃 支线/日常可放弃（回到可接取 累计进度作废）
                if (config.type != E_QuestType.Main && GUILayout.Button("放弃", GUILayout.Width(50)))
                    questToAbandon = config.id;
                GUILayout.EndHorizontal();
                GUILayout.Label($"      {config.tips}");
                for (int g = 0; g < config.goals.Count; ++g)
                    GUILayout.Label($"      · {quest.GoalDesc(g)}");
                GUILayout.Label($"      奖励：{QuestRewardText(config)}");
            }
            if (questToDeliver != 0)
                questMgr.Deliver(questToDeliver);
            if (questToAbandon != 0)
                questMgr.Abandon(questToAbandon);

            //可接取的任务（前置已满足且未接取未交付）
            List<QuestConfig> acceptable = questMgr.GetAcceptableQuests();
            int questToAccept = 0;
            for (int i = 0; i < acceptable.Count; ++i)
            {
                QuestConfig config = acceptable[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"[{QuestTypeText(config.type)}]{config.name}（可接取）", GUILayout.Width(220));
                if (GUILayout.Button("接取", GUILayout.Width(80)))
                    questToAccept = config.id;
                GUILayout.EndHorizontal();
                GUILayout.Label($"      {config.tips}");
                GUILayout.Label($"      奖励：{QuestRewardText(config)}");
            }
            if (questToAccept != 0)
                questMgr.Accept(questToAccept);
        }

        //任务追踪：副本期间只读展示进行中任务的目标进度（击杀/通关等进度实时累计 交付仍回大厅任务板）
        private void DrawQuestTracker()
        {
            IReadOnlyList<QuestInstance> active = QuestMgr.Instance.ActiveQuests;
            if (active.Count == 0)
                return;

            GUILayout.Space(6);
            GUILayout.Label("---- 任务追踪 ----");
            for (int i = 0; i < active.Count; ++i)
            {
                QuestInstance quest = active[i];
                QuestConfig config = quest.Config;
                string stateText = quest.State == E_QuestState.Completed ? "已达成 回大厅交付" : "进行中";
                GUILayout.Label($"[{QuestTypeText(config.type)}]{config.name}（{stateText}）");
                for (int g = 0; g < config.goals.Count; ++g)
                    GUILayout.Label($"      · {quest.GoalDesc(g)}");
            }
        }

        //过场剧本播放：逐句展示剧本节点内容（与新版共用同一份剧本配置 播完出队回到大厅）
        //待播队列的元素是"待播剧本"（剧本演出只是事件的一种变化） 剧本缺失时直接结束避免卡死队列
        private void DrawGameEventPlayback()
        {
            PendingScript pending = GameEventMgr.Instance.PeekPending();
            if (pending == null)
                return;

            DialogueScriptConfig script = TBConfigMgr.Instance.GetDialogueScript(pending.scriptId);
            GUILayout.Label("========== 过场 ==========");
            GUILayout.Label($"—— {(script != null ? script.name : pending.scriptId.ToString())} ——");

            List<DialogueNodeConfig> nodes = script != null ? script.nodes : null;
            if (nodes == null || nodes.Count == 0)
            {
                if (GUILayout.Button("结束", GUILayout.Width(120)))
                {
                    //剧本无节点：不算真的演过 不补报演出结束
                    GameEventMgr.Instance.FinishPending(pending);
                    eventDialogIndex = 0;
                }
                return;
            }

            //已推进到的句子全部保留展示（逐句累积 模拟对话推进 说话者拼在正文前展示）
            int shown = Mathf.Min(eventDialogIndex, nodes.Count - 1);
            for (int i = 0; i <= shown; ++i)
            {
                DialogueNodeConfig node = nodes[i];
                GUILayout.Label(string.IsNullOrEmpty(node.speakerName) ? node.text : $"{node.speakerName}：{node.text}");
            }

            GUILayout.Space(6);
            bool isLast = eventDialogIndex >= nodes.Count - 1;
            if (GUILayout.Button(isLast ? "结束" : "继续", GUILayout.Width(120)))
            {
                if (isLast)
                {
                    //本剧本播完：先上报演出结束（与正式演出面板一致）再出队 下标归零供下一本从头播
                    GameEventMgr.Instance.Notify(E_GameEventTriggerType.ScriptFinished, pending.scriptId);
                    GameEventMgr.Instance.FinishPending(pending);
                    eventDialogIndex = 0;
                }
                else
                {
                    ++eventDialogIndex;
                }
            }
        }

        //任务大类的展示文本
        private string QuestTypeText(E_QuestType type)
        {
            switch (type)
            {
                case E_QuestType.Main: return "主线";
                case E_QuestType.Side: return "支线";
                default: return "日常";
            }
        }

        //任务交付奖励的展示文本（金币/全员经验/道具/装备饰品）
        private string QuestRewardText(QuestConfig config)
        {
            List<string> parts = new List<string>();
            if (config.rewardGold > 0)
                parts.Add($"金币x{config.rewardGold}");
            if (config.rewardExp > 0)
                parts.Add($"全员经验x{config.rewardExp}");
            for (int i = 0; i < config.rewardItems.Count; ++i)
                parts.Add($"[{TBConfigMgr.Instance.GetItem(config.rewardItems[i].itemId)?.name}]x{config.rewardItems[i].count}");
            for (int i = 0; i < config.rewardEquipIds.Count; ++i)
                parts.Add($"[{TBConfigMgr.Instance.GetEquip(config.rewardEquipIds[i])?.name}]");
            return parts.Count > 0 ? string.Join("、", parts) : "无";
        }

        //团队仓库：分类页签（材料/消耗品/贵重品/饰品 每页独享容量）与取出流转、各页格子容量与扩充、内容丢弃（演示正式UI接入时的接口用法）
        private void DrawWarehouse()
        {
            Warehouse warehouse = TeamMgr.Instance.Warehouse;
            GUILayout.Label("---- 团队仓库（分类页签 每页独享容量）----");
            GUILayout.Label($"金币：{warehouse.Gold}（通用货币 不占格）");

            warehouseFilter = GUILayout.Toolbar(warehouseFilter, WarehouseFilterNames);

            //当前页的格子占用与扩充（每页独享容量 扩充只扩当前页）
            //扩充演示：正式流程中由类似商店的扩充功能区先扣除代价 再调用本接口
            GUILayout.BeginHorizontal();
            if (warehouseFilter == 3)
            {
                GUILayout.Label($"本页格子：{warehouse.TrinketUsedSlots}/{warehouse.TrinketCapacity}（空余{warehouse.TrinketFreeSlots}格 已扩充{warehouse.TrinketExpandedTimes}次）", GUILayout.Width(300));
                if (GUILayout.Button($"扩充+{Warehouse.ExpandStep}格", GUILayout.Width(100)))
                    warehouse.ExpandTrinketCapacity();
            }
            else
            {
                E_TBItemType pageType = warehouseFilter == 0 ? E_TBItemType.Material
                    : warehouseFilter == 1 ? E_TBItemType.Consumable : E_TBItemType.Valuable;
                GUILayout.Label($"本页格子：{warehouse.GetUsedSlots(pageType)}/{warehouse.GetCapacity(pageType)}（空余{warehouse.GetFreeSlots(pageType)}格 已扩充{warehouse.GetExpandedTimes(pageType)}次）", GUILayout.Width(300));
                if (GUILayout.Button($"扩充+{Warehouse.ExpandStep}格", GUILayout.Width(100)))
                    warehouse.ExpandCapacity(pageType);
            }
            GUILayout.EndHorizontal();

            //取出操作的目标成员（正式UI中对应“先选中一个角色再点取出” 只消耗品/饰品页需要）
            IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
            if (members.Count > 0 && (warehouseFilter == 1 || warehouseFilter == 3))
            {
                if (warehouseMemberIndex >= members.Count)
                    warehouseMemberIndex = 0;
                string[] names = new string[members.Count];
                for (int i = 0; i < members.Count; ++i)
                    names[i] = members[i].Name;
                GUILayout.BeginHorizontal();
                GUILayout.Label("取出给：", GUILayout.Width(56));
                warehouseMemberIndex = GUILayout.Toolbar(warehouseMemberIndex, names);
                GUILayout.EndHorizontal();
            }

            switch (warehouseFilter)
            {
                //材料：按配置的组上限一组一组叠加 一组占一格 不可放入随身背包（可按件或整组丢弃）
                case 0:
                {
                    List<ItemStack> list = warehouse.GetItemsByType(E_TBItemType.Material);
                    if (list.Count == 0)
                        GUILayout.Label("（仓库中没有材料）");
                    int matToDiscard = 0;
                    ItemStack stackToDiscard = null;
                    for (int i = 0; i < list.Count; ++i)
                    {
                        TBItemConfig item = TBConfigMgr.Instance.GetItem(list[i].ItemId);
                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"[{item.name}] x{list[i].Count}（组上限{item.maxStack}）", GUILayout.Width(200));
                        DrawStoreDetailButton($"wh_mat_{i}");
                        if (GUILayout.Button("丢1件", GUILayout.Width(60)))
                            matToDiscard = item.id;
                        if (GUILayout.Button("丢整组", GUILayout.Width(70)))
                            stackToDiscard = list[i];
                        GUILayout.EndHorizontal();
                        DrawStoreItemDetail($"wh_mat_{i}", item);
                    }
                    //布局结束后再执行丢弃 避免在遍历中修改集合（丢整组优先）
                    if (stackToDiscard != null)
                        warehouse.DiscardStack(stackToDiscard);
                    else if (matToDiscard != 0)
                        warehouse.DiscardItem(matToDiscard);
                    break;
                }
                //消耗品：不叠加 一件占一格 可取出放入成员随身背包（也可整格丢弃）
                case 1:
                {
                    List<ItemStack> list = warehouse.GetItemsByType(E_TBItemType.Consumable);
                    if (list.Count == 0)
                        GUILayout.Label("（仓库中没有消耗品）");
                    int itemToTake = 0;
                    ItemStack conToDiscard = null;
                    for (int i = 0; i < list.Count; ++i)
                    {
                        TBItemConfig item = TBConfigMgr.Instance.GetItem(list[i].ItemId);
                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"[{item.name}]", GUILayout.Width(200));
                        DrawStoreDetailButton($"wh_con_{i}");
                        if (GUILayout.Button("放入随身背包", GUILayout.Width(110)))
                            itemToTake = item.id;
                        if (GUILayout.Button("丢弃", GUILayout.Width(60)))
                            conToDiscard = list[i];
                        GUILayout.EndHorizontal();
                        DrawStoreItemDetail($"wh_con_{i}", item);
                    }
                    //布局结束后再执行流转/丢弃 避免在遍历中修改集合
                    if (conToDiscard != null)
                        warehouse.DiscardStack(conToDiscard);
                    else if (itemToTake != 0)
                        TeamMgr.Instance.TakeItemFromWarehouse(warehouseMemberIndex, itemToTake);
                    break;
                }
                //贵重品：任务/事件的凭据道具 叠组规则与材料相同 但不可丢弃/卖出（只可查看详情 由任务目标与事件触发监测持有情况）
                case 2:
                {
                    List<ItemStack> list = warehouse.GetItemsByType(E_TBItemType.Valuable);
                    if (list.Count == 0)
                        GUILayout.Label("（仓库中没有贵重品）");
                    for (int i = 0; i < list.Count; ++i)
                    {
                        TBItemConfig item = TBConfigMgr.Instance.GetItem(list[i].ItemId);
                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"[{item.name}] x{list[i].Count}（组上限{item.maxStack}）", GUILayout.Width(200));
                        DrawStoreDetailButton($"wh_val_{i}");
                        GUILayout.Label("任务/事件凭据 不可丢弃", GUILayout.Width(160));
                        GUILayout.EndHorizontal();
                        DrawStoreItemDetail($"wh_val_{i}", item);
                    }
                    break;
                }
                //饰品：不叠加 可取出给成员穿戴（也可按件丢弃）
                case 3:
                {
                    if (warehouse.Trinkets.Count == 0)
                        GUILayout.Label("（仓库中没有饰品）");
                    EquipInstance equipToWear = null;
                    EquipInstance trinketToDiscard = null;
                    for (int i = 0; i < warehouse.Trinkets.Count; ++i)
                    {
                        //仓库里逐件列出：同配置的两件也各占一行 各自取出/丢弃
                        EquipInstance equip = warehouse.Trinkets[i];
                        GUILayout.BeginHorizontal();
                        GUILayout.Label($"[{equip.Name}]", GUILayout.Width(200));
                        DrawStoreDetailButton($"wh_tri_{i}");
                        if (GUILayout.Button("穿戴", GUILayout.Width(110)))
                            equipToWear = equip;
                        if (GUILayout.Button("丢弃", GUILayout.Width(60)))
                            trinketToDiscard = equip;
                        GUILayout.EndHorizontal();
                        DrawStoreEquipDetail($"wh_tri_{i}", equip);
                    }
                    //布局结束后再执行流转/丢弃 避免在遍历中修改集合（丢的就是点中的那一件）
                    if (trinketToDiscard != null)
                        warehouse.DiscardTrinket(trinketToDiscard);
                    else if (equipToWear != null)
                        TeamMgr.Instance.EquipTrinketFromWarehouse(warehouseMemberIndex, equipToWear);
                    break;
                }
            }
        }

        //装备箱：按角色页签存放装备（每页签独享容量） 身上的装备可完全脱下入箱 也可从箱内穿上：
        //  该部位已有穿戴装备时点击箱内同部位装备互换（演示 TeamMgr.SwapEquipWithBox）；
        //  该部位为空位时点击箱内装备直接穿上（演示 TeamMgr.EquipFromBox）；
        //  穿戴装备点击脱下入箱（演示 TeamMgr.UnequipEquipToBox 穿在身上的装备不能直接保养/改造 需先脱下入箱）
        //另演示各页签独享的格子容量与扩充、箱内装备的丢弃
        private void DrawEquipBox()
        {
            EquipBox box = TeamMgr.Instance.EquipBox;
            GUILayout.Label("---- 装备箱（按角色页签存放装备 每页签独享容量 点击与穿戴装备互换）----");

            IReadOnlyList<int> tabUnitIds = box.TabUnitIds;
            if (tabUnitIds.Count == 0)
            {
                GUILayout.Label("（还没有解锁任何角色）");
                return;
            }

            //页签：每个角色一页（新角色解锁时 TeamMgr.AddMember 会自动添加对应页签）
            string[] tabNames = new string[tabUnitIds.Count];
            for (int i = 0; i < tabUnitIds.Count; ++i)
                tabNames[i] = TBConfigMgr.Instance.GetUnit(tabUnitIds[i]).name;
            if (equipBoxTab >= tabNames.Length)
                equipBoxTab = 0;
            equipBoxTab = GUILayout.Toolbar(equipBoxTab, tabNames);

            //定位页签对应的团队成员（换装接口按成员下标调用）
            int tabUnitId = tabUnitIds[equipBoxTab];

            //当前页签的格子占用与扩充（每页签独享容量 一件装备占一格 换装是原位互换不影响占用）
            GUILayout.BeginHorizontal();
            GUILayout.Label($"本页格子：{box.GetUsedSlots(tabUnitId)}/{box.GetCapacity(tabUnitId)}（空余{box.GetFreeSlots(tabUnitId)}格 已扩充{box.GetExpandedTimes(tabUnitId)}次）", GUILayout.Width(300));
            //扩充演示：正式流程中由类似商店的扩充功能区先扣除代价 再调用本接口
            if (GUILayout.Button($"扩充+{EquipBox.ExpandStep}格", GUILayout.Width(100)))
                box.ExpandCapacity(tabUnitId);
            GUILayout.EndHorizontal();

            IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
            int memberIndex = -1;
            for (int i = 0; i < members.Count; ++i)
            {
                if (members[i].Config.id == tabUnitId)
                {
                    memberIndex = i;
                    break;
                }
            }
            if (memberIndex < 0)
            {
                GUILayout.Label("（该角色不在团队中）");
                return;
            }
            PlayerUnit member = members[memberIndex];

            //当前穿戴的装备（可完全脱下入箱 穿在身上的装备不能直接保养/升级改造）逐件展示并可查看详情
            GUILayout.Label($"当前穿戴（{member.Name} {member.LevelInfo.Level}级）：");
            if (member.Equips.Count == 0)
                GUILayout.Label("（无 装备可完全脱下 此时属性回落为初始四维）");
            //页签还有空格子才允许脱下入箱（接口层同样会拦下）
            bool canStore = box.CanAddEquip(tabUnitId);
            EquipInstance unequipWorn = null;
            for (int i = 0; i < member.Equips.Count; ++i)
            {
                EquipInstance worn = member.Equips[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(EquipLineText(worn), GUILayout.Width(300));
                DrawStoreDetailButton($"box_worn_{tabUnitId}_{i}");
                GUI.enabled = canStore;
                if (GUILayout.Button("脱下（入箱）", GUILayout.Width(100)))
                    unequipWorn = worn;
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                DrawStoreEquipDetail($"box_worn_{tabUnitId}_{i}", worn);
            }
            if (!canStore && member.Equips.Count > 0)
                GUILayout.Label("（装备箱页签没有空格子 无法脱下入箱）");

            //箱内装备列表：标注武器/服装部位 该部位已有穿戴装备时提供互换按钮 空位时提供穿上按钮
            IReadOnlyList<EquipInstance> equips = box.GetEquips(tabUnitId);
            if (equips.Count == 0)
                GUILayout.Label("（该角色的装备箱页签是空的）");
            int swapBoxIndex = -1;
            EquipInstance swapWornEquip = null;
            int equipBoxIndex = -1;
            EquipInstance equipToDiscard = null;
            for (int i = 0; i < equips.Count; ++i)
            {
                //箱内逐件列出：同配置的两件各占一格 各自一份耐久
                EquipInstance equip = equips[i];
                GUILayout.BeginHorizontal();
                //武器/服装区分提示 + 要求等级与当前耐久（换装只能同部位互换：武器换武器 服装换服装）
                GUILayout.Label(EquipLineText(equip), GUILayout.Width(300));
                DrawStoreDetailButton($"box_{tabUnitId}_{i}");
                //等级门槛：角色当前等级未达到装备要求等级时置灰（接口层同样会拦下 见 PlayerUnit.CanWear）
                bool canWear = member.CanWear(equip);
                GUI.enabled = canWear;
                bool partWorn = false;
                for (int w = 0; w < member.Equips.Count; ++w)
                {
                    //只对同部位的穿戴装备提供互换按钮
                    if (member.Equips[w].Part != equip.Part)
                        continue;
                    partWorn = true;
                    if (GUILayout.Button($"换下[{member.Equips[w].Name}]", GUILayout.Width(130)))
                    {
                        swapBoxIndex = i;
                        swapWornEquip = member.Equips[w];
                    }
                }
                //该部位没有穿戴装备时可直接从箱内穿上（部位已有装备时接口层会拦下）
                if (!partWorn && GUILayout.Button("穿上", GUILayout.Width(60)))
                    equipBoxIndex = i;
                GUI.enabled = true;
                if (!canWear)
                    GUILayout.Label($"等级不足（需{equip.RequireLevel}级）", GUILayout.Width(120));
                //丢弃不受等级门槛限制（穿不了的装备也能丢）
                if (GUILayout.Button("丢弃", GUILayout.Width(60)))
                    equipToDiscard = equip;
                GUILayout.EndHorizontal();
                DrawStoreEquipDetail($"box_{tabUnitId}_{i}", equip);
            }
            //布局结束后再执行脱下/换装/穿上/丢弃流转 避免在遍历中修改集合（操作的就是点中的那一件）
            if (equipToDiscard != null)
                box.DiscardEquip(tabUnitId, equipToDiscard);
            else if (unequipWorn != null)
                TeamMgr.Instance.UnequipEquipToBox(memberIndex, unequipWorn);
            else if (swapBoxIndex >= 0)
                TeamMgr.Instance.SwapEquipWithBox(memberIndex, swapBoxIndex, swapWornEquip);
            else if (equipBoxIndex >= 0)
                TeamMgr.Instance.EquipFromBox(memberIndex, equipBoxIndex);
        }

        //装备部位的中文文案（武器/服装）
        private string EquipPartName(E_EquipPart part)
        {
            return part == E_EquipPart.Weapon ? "武器" : "服装";
        }

        //在手的那一件装备的单行文案（部位/要求等级/它自己的当前耐久与档位 装备箱与装备商共用）
        private string EquipLineText(EquipInstance equip)
        {
            string text = $"[{equip.Name}]（{EquipPartName(equip.Part)} 需{equip.RequireLevel}级）";
            int max = equip.MaxDurability;
            if (max > 0)
                text += $" 耐久{equip.Durability}/{max}[{EquipInstance.TierName(equip.Tier)}]";
            return text;
        }

        //仓库/装备箱条目的详情展开按钮（与技能招式池的详情按钮一致 同一时刻只展开一个条目）
        private void DrawStoreDetailButton(string key)
        {
            bool opened = storeDetailKey == key;
            if (GUILayout.Button(opened ? "收起" : "详情", GUILayout.Width(46)))
                storeDetailKey = opened ? null : key;
        }

        //道具条目的详情展开区（展开时以盒子包裹展示 与技能详情的展示方式一致）
        private void DrawStoreItemDetail(string key, TBItemConfig item)
        {
            if (storeDetailKey != key)
                return;
            GUILayout.BeginVertical(GUI.skin.box);
            DrawItemInfo(item);
            GUILayout.EndVertical();
        }

        //装备/饰品条目的详情展开区（展开时以盒子包裹展示 与技能详情的展示方式一致）
        //实例版：展示玩家手上的那一件自己的耐久与实际生效加成
        private void DrawStoreEquipDetail(string key, EquipInstance equip)
        {
            if (storeDetailKey != key)
                return;
            GUILayout.BeginVertical(GUI.skin.box);
            DrawEquipInfo(equip);
            GUILayout.EndVertical();
        }

        //配置版：货架上还未诞生的货物只能按配置展示（买到手才会成为具体的一件）
        private void DrawStoreEquipDetail(string key, EquipConfig equip)
        {
            if (storeDetailKey != key)
                return;
            GUILayout.BeginVertical(GUI.skin.box);
            DrawEquipInfo(equip);
            GUILayout.EndVertical();
        }

        //绘制道具的全部配置信息（正式UI的道具详情面板可直接对应替换）
        private void DrawItemInfo(TBItemConfig item)
        {
            GUILayout.Label($"名称：{item.name}");
            if (!string.IsNullOrEmpty(item.tips))
                GUILayout.Label($"描述：{item.tips}");
            if (item.type == E_TBItemType.Material)
            {
                GUILayout.Label($"种类：材料（按组叠加 每组上限{item.maxStack}个 占仓库/战利品背包一格）");
            }
            else if (item.type == E_TBItemType.Valuable)
            {
                GUILayout.Label($"种类：贵重品（任务/事件凭据 叠组规则与材料相同 每组上限{item.maxStack}个 不可丢弃/卖出）");
            }
            else
            {
                GUILayout.Label("种类：消耗品（不叠加 一件占一格 可放入成员随身背包在战斗中使用）");
                //消耗品使用时释放的行动 复用技能详情的展示（player传null只展示配置本身）
                ActionConfig action = TBConfigMgr.Instance.GetAction(item.actionId);
                if (action != null)
                {
                    GUILayout.Label($"使用效果：[{action.name}]");
                    DrawActionInfo(action, null);
                }
            }
        }

        //绘制货架上装备/饰品的全部配置信息（还未成为具体的一件 按满耐久展示）
        private void DrawEquipInfo(EquipConfig equip)
        {
            DrawEquipInfo(equip, null);
        }

        //绘制玩家手上那一件装备/饰品的全部信息（耐久与实际生效加成取它自己的状态）
        private void DrawEquipInfo(EquipInstance equip)
        {
            DrawEquipInfo(equip.Config, equip);
        }

        //装备详情的公共绘制（instance为null表示货架上尚未诞生的货物 按满耐久与完好档展示）
        //（正式UI的装备详情面板可直接对应替换）
        private void DrawEquipInfo(EquipConfig equip, EquipInstance instance)
        {
            GUILayout.Label($"名称：{equip.name}");
            if (!string.IsNullOrEmpty(equip.tips))
                GUILayout.Label($"描述：{equip.tips}");
            if (equip.kind == E_EquipKind.Trinket)
            {
                GUILayout.Label($"种类：饰品（可穿可拆 每人至多{PlayerUnit.MaxTrinketCount}件 不可重复穿戴同一件）");
            }
            else
            {
                string ownerName = TBConfigMgr.Instance.GetUnit(equip.ownerUnitId)?.name;
                GUILayout.Label($"种类：装备（{EquipPartName(equip.part)} 专属角色[{ownerName}] 可完全脱下入箱 也可与箱内同部位装备互换）");
            }
            //每一件装备都是不可叠加的独立个体：同配置的两件靠实例编号区分 各自一份耐久
            if (instance != null)
                GUILayout.Label($"实例编号：#{instance.Uid}（同类装备不叠加 每一件都是独立的）");
            GUILayout.Label($"等级：{equip.level}（要求角色等级{equip.requireLevel}）");
            //耐久与档位衰减（饰品不参与耐久机制 恒按完好档生效）
            int maxDurability = equip.kind == E_EquipKind.Equip && equip.maxDurability > 0 ? equip.maxDurability : 0;
            E_EquipDurabilityTier tier = instance != null ? instance.Tier : E_EquipDurabilityTier.Good;
            if (maxDurability > 0)
            {
                int current = instance != null ? instance.Durability : maxDurability;
                GUILayout.Label($"耐久：{current}/{maxDurability}（{EquipInstance.TierName(tier)}）");
                GUILayout.Label($"档位衰减：完好100% 磨损（低于{equip.wornThreshold:P0}）{equip.wornBonusPercent}% 破损（低于{equip.brokenThreshold:P0}）{equip.brokenBonusPercent}%");
                GUILayout.Label($"耐久递减：{(equip.part == E_EquipPart.Weapon ? "穿戴者每次进行技能/招式行动（道具不计）" : "每次被其它单位作用")}时 -1");
            }
            //属性加成明细（括号内为当前耐久档位下实际生效的数值）
            if (equip.bonuses.Count == 0)
            {
                GUILayout.Label("加成：无");
            }
            else
            {
                string bonusText = "";
                for (int i = 0; i < equip.bonuses.Count; ++i)
                {
                    EquipBonus bonus = equip.bonuses[i];
                    int value = equip.GetBonusValue(bonus.value, tier);
                    bonusText += (i > 0 ? "，" : "") + $"{AttributeName(bonus.attributeType)}+{bonus.value}" +
                                 (value != bonus.value ? $"（当前生效+{value}）" : "");
                }
                GUILayout.Label($"加成：{bonusText}");
            }
            //卖出基准价（实际成交价还要乘商家的收购折扣与当前耐久比例）
            GUILayout.Label(equip.sellPrice > 0 ? $"卖出基准价：{equip.sellPrice}金币" : "卖出：商家不收");
        }

        //属性类型的中文文案
        private string AttributeName(E_AttributeType type)
        {
            switch (type)
            {
                case E_AttributeType.Stamina: return "体力";
                case E_AttributeType.Life: return "生命";
                case E_AttributeType.Mana: return "法力";
                case E_AttributeType.Speed: return "速度";
                default: return "未知";
            }
        }

        //商家区：页签切换多个商家实例（杂货铺/黑市/武器铺/服装铺/饰品行等） 展示货架、购买入库、升级改造、合成、保养、收购
        //商家是【贩卖 + 升级改造 + 合成 + 保养】四项功能的复合体 逐家开启哪些功能即表现为哪种商家 未开启的功能不展示操作入口
        //（演示 VendorMgr.GetVendor / IsServiceEnabled / GetServiceableEquips / Upgrade / Craft / Maintain 的接口用法 正式UI可直接对应替换）
        private void DrawVendors()
        {
            GUILayout.Label("---- 商家（贩卖/升级改造/合成/保养四项功能逐家配置开启）----");

            //开放商家列表由 VendorMgr 按配置收口（unlockEventId 解锁规则不散落在UI里）
            List<int> vendorIds = VendorMgr.Instance.GetOpenVendorIds();

            //商家页签（多实例 各商家独立维护自己的货架）
            string[] vendorNames = new string[vendorIds.Count];
            for (int i = 0; i < vendorIds.Count; ++i)
                vendorNames[i] = TBConfigMgr.Instance.GetVendor(vendorIds[i])?.name;
            if (vendorTab >= vendorIds.Count)
                vendorTab = 0;
            int newVendorTab = GUILayout.Toolbar(vendorTab, vendorNames);
            if (newVendorTab != vendorTab)
            {
                vendorTab = newVendorTab;
                //配置了进店上报条件的商家（如商人的杂货摊）切到页签时上报（"首次进店"类事件由once保证只触发一次）
                VendorConfig entered = TBConfigMgr.Instance.GetVendor(vendorIds[vendorTab]);
                if (entered != null && entered.enterCustomEventId != 0)
                    GameEventMgr.Instance.Notify(E_GameEventTriggerType.Custom, entered.enterCustomEventId);
            }

            VendorInstance vendor = VendorMgr.Instance.GetVendor(vendorIds[vendorTab]);
            if (vendor == null)
            {
                GUILayout.Label("（商家配置不存在）");
                return;
            }
            VendorConfig config = vendor.Config;
            GUILayout.Label(config.tips);
            GUILayout.Label($"受理部位：{ServicePartsText(config)}   受理角色：{ServiceUnitsText(config)}");

            //一、贩卖（购入的货物按类型入库 道具/饰品入仓库 装备入专属角色的装备箱页签）
            GUILayout.Label("· 贩卖：");
            if (vendor.IsServiceEnabled(E_VendorService.Sell))
                DrawShelf(vendor.Shelf, config.name);
            else
                GUILayout.Label("（本店不提供贩卖服务）");

            //升级改造与保养都从装备箱中本店受理的装备里挑（只做本店受理的部位与配置中列出的角色）
            List<VendorEquipEntry> serviceable = vendor.GetServiceableEquips();

            //二、升级改造（只受理装备箱内的装备 穿在身上的装备不能直接改造 需先脱下入箱）
            GUILayout.Label("· 升级改造（扣仓库材料+金币+原装备 产出属性与要求等级更高的新装备 只受理箱内装备）：");
            if (!vendor.IsServiceEnabled(E_VendorService.Upgrade))
            {
                GUILayout.Label("（本店不提供升级改造服务）");
            }
            else
            {
                int upgradeUnitId = 0;
                int upgradeBoxIndex = -1;
                bool anyUpgrade = false;
                for (int i = 0; i < serviceable.Count; ++i)
                {
                    VendorEquipEntry entry = serviceable[i];
                    //改造规则是配置级的（按配置ID查） 但改造施加的对象是箱内那一件
                    EquipUpgradeEntry rule = vendor.GetUpgradeEntry(entry.Equip.ConfigId);
                    if (rule == null)
                        continue;
                    anyUpgrade = true;
                    EquipConfig target = TBConfigMgr.Instance.GetEquip(rule.toEquipId);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{UnitName(entry.UnitId)}的{EquipLineText(entry.Equip)} → [{target?.name}]{BonusText(target)}", GUILayout.Width(360));
                    //材料或金币不足时置灰并直接显示不能进行改造的原因
                    bool afford = VendorCost.CanAfford(rule.goldCost, rule.materials, out string lackTips);
                    GUI.enabled = afford;
                    if (GUILayout.Button($"改造（{VendorCost.CostText(rule.goldCost, rule.materials)}）"))
                    {
                        upgradeUnitId = entry.UnitId;
                        upgradeBoxIndex = entry.BoxIndex;
                    }
                    GUI.enabled = true;
                    if (!afford)
                        GUILayout.Label($"不能改造：{lackTips}");
                    GUILayout.EndHorizontal();
                }
                if (!anyUpgrade)
                    GUILayout.Label("（装备箱中没有本店能改造的装备）");
                //布局结束后再执行改造流转 避免在遍历中修改装备箱
                if (upgradeBoxIndex >= 0)
                    vendor.Upgrade(upgradeUnitId, upgradeBoxIndex);
            }

            //三、合成（相当于用金币加额外材料购买这件货物 产出的装备入装备箱 饰品入仓库）
            GUILayout.Label("· 合成（扣仓库材料+金币 合成好的装备放入装备箱 饰品放入仓库）：");
            if (!vendor.IsServiceEnabled(E_VendorService.Craft))
            {
                GUILayout.Label("（本店不提供合成服务）");
            }
            else
            {
                int craftIndex = DrawCraftList(config.crafts);
                if (craftIndex >= 0)
                    vendor.Craft(craftIndex);
            }

            //四、保养（为受损装备恢复可配置量的耐久 只受理装备箱内的装备 穿在身上的需先脱下入箱）
            GUILayout.Label("· 保养（扣仓库材料+金币 为受损装备恢复配置量的耐久 只受理箱内装备）：");
            if (!vendor.IsServiceEnabled(E_VendorService.Maintain))
            {
                GUILayout.Label("（本店不提供保养服务）");
            }
            else
            {
                EquipMaintainRule rule = config.maintain;
                //消耗对每件装备都一样 故先判定一次够不够
                bool afford = VendorCost.CanAfford(rule.goldCost, rule.materials, out string lackTips);
                int maintainUnitId = 0;
                int maintainBoxIndex = -1;
                for (int i = 0; i < serviceable.Count; ++i)
                {
                    VendorEquipEntry entry = serviceable[i];
                    bool full = entry.Equip.IsFullDurability;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{UnitName(entry.UnitId)}的{EquipLineText(entry.Equip)}", GUILayout.Width(330));
                    GUI.enabled = !full && afford;
                    if (GUILayout.Button($"保养 恢复{vendor.GetRestoreAmount(entry.Equip)}点（{VendorCost.CostText(rule.goldCost, rule.materials)}）"))
                    {
                        maintainUnitId = entry.UnitId;
                        maintainBoxIndex = entry.BoxIndex;
                    }
                    GUI.enabled = true;
                    if (full)
                        GUILayout.Label("耐久完好 无需保养");
                    else if (!afford)
                        GUILayout.Label($"不能保养：{lackTips}");
                    GUILayout.EndHorizontal();
                }
                if (serviceable.Count == 0)
                    GUILayout.Label("（装备箱中没有本店受理的装备）");
                //布局结束后再执行保养
                if (maintainBoxIndex >= 0)
                    vendor.Maintain(maintainUnitId, maintainBoxIndex);
            }

            //收购台：把仓库与装备箱里的东西卖给这家商家
            DrawTradeCounter($"vendor_{config.id}", TradeCounter.For(config));
        }

        //受理部位的文案（配置留空表示不限部位）
        private string ServicePartsText(VendorConfig config)
        {
            if (config.serviceParts == null || config.serviceParts.Count == 0)
                return "不限部位";
            string text = "";
            for (int i = 0; i < config.serviceParts.Count; ++i)
                text += (i > 0 ? "、" : "") + EquipPartName(config.serviceParts[i]);
            return text;
        }

        //通用货架绘制（各商家的贩卖功能共用同一份 ShopShelf：展示货物与价格、点击购买、手动刷新）
        private void DrawShelf(ShopShelf shelf, string ownerName)
        {
            if (shelf == null)
            {
                GUILayout.Label("（本店不提供贩卖服务）");
                return;
            }

            int buyIndex = -1;
            for (int i = 0; i < shelf.Slots.Count; ++i)
            {
                ShopSlot slot = shelf.Slots[i];
                bool isEquip = slot.Goods.goodsType == E_ShopGoodsType.Equip;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"[{slot.GoodsName}]（{GoodsTypeName(slot.Goods)}） {slot.Goods.price}金币", GUILayout.Width(330));
                if (slot.SoldOut)
                {
                    GUILayout.Label("已售出", GUILayout.Width(130));
                }
                else
                {
                    //金币不足时置灰购买按钮（装备存入专属角色的装备箱页签 道具/饰品存入仓库）
                    GUI.enabled = TeamMgr.Instance.Gold >= slot.Goods.price;
                    if (GUILayout.Button(isEquip ? "购买（入装备箱）" : "购买（入仓库）", GUILayout.Width(130)))
                        buyIndex = i;
                    GUI.enabled = true;
                }
                GUILayout.EndHorizontal();
            }
            //布局结束后再执行购买 避免在遍历中改动货架
            if (buyIndex >= 0)
                shelf.Buy(buyIndex);

            //手动刷新货架（正式玩法中可改为付费刷新/每日刷新等规则）
            if (GUILayout.Button($"刷新[{ownerName}]货架", GUILayout.Width(200)))
                shelf.Refresh();
        }

        //货物类型文案（装备类货物额外标注专属角色、部位与要求等级）
        private string GoodsTypeName(ShopGoodsEntry goods)
        {
            switch (goods.goodsType)
            {
                case E_ShopGoodsType.Trinket:
                    return "饰品";
                case E_ShopGoodsType.Equip:
                {
                    EquipConfig equip = TBConfigMgr.Instance.GetEquip(goods.configId);
                    if (equip == null)
                        return "装备";
                    return $"{UnitName(equip.ownerUnitId)}的{EquipPartName(equip.part)} 需{equip.requireLevel}级";
                }
                default:
                    return "道具";
            }
        }

        //角色名（按单位配置ID取 装备商候选列表与货物标注用）
        private string UnitName(int unitId)
        {
            return TBConfigMgr.Instance.GetUnit(unitId)?.name;
        }

        //装备/饰品加成的简要文案（配置值 不含耐久档位衰减）
        private string BonusText(EquipConfig equip)
        {
            if (equip.bonuses.Count == 0)
                return "";
            string text = "";
            for (int i = 0; i < equip.bonuses.Count; ++i)
                text += (i > 0 ? "，" : "") + $"{AttributeName(equip.bonuses[i].attributeType)}+{equip.bonuses[i].value}";
            return $"（{text}）";
        }

        //技能招式的习得条件文案（从角色专属习得表中取所需等级）
        private string LearnLevelText(PlayerUnit member, int actionId)
        {
            List<ActionLearnEntry> table = member.Config.learnActions;
            if (table != null)
            {
                for (int i = 0; i < table.Count; ++i)
                    if (table[i].actionId == actionId)
                        return $"{table[i].requireLevel}级时自动习得";
            }
            return "本角色学不会";
        }

        //行动大类的简短文案（临场技能叫“技能” 特殊招式叫“招式”）
        private string ActionCategoryText(E_ActionCategory category)
        {
            switch (category)
            {
                case E_ActionCategory.Skill: return "技能";
                case E_ActionCategory.Special: return "招式";
                case E_ActionCategory.Item: return "道具";
                default: return "未知";
            }
        }

        //可合成清单绘制（各商家共用）：展示产出与消耗 材料或金币不足时置灰并说明原因（产出的装备入装备箱 饰品入仓库）
        //返回本帧被点击的合成条目下标（无点击返回-1 由调用方在布局结束后调用对应商家的 Craft 接口）
        private int DrawCraftList(List<CraftEntry> crafts)
        {
            if (crafts == null || crafts.Count == 0)
            {
                GUILayout.Label("（本店没有可合成的东西）");
                return -1;
            }

            int clicked = -1;
            for (int i = 0; i < crafts.Count; ++i)
            {
                CraftEntry entry = crafts[i];
                EquipConfig result = TBConfigMgr.Instance.GetEquip(entry.resultEquipId);
                if (result == null)
                    continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"[{result.name}]{BonusText(result)}", GUILayout.Width(300));
                bool afford = VendorCost.CanAfford(entry.goldCost, entry.materials, out string lackTips);
                GUI.enabled = afford;
                string storeName = result.kind == E_EquipKind.Trinket ? "仓库" : "装备箱";
                if (GUILayout.Button($"合成（{VendorCost.CostText(entry.goldCost, entry.materials)}）→{storeName}"))
                    clicked = i;
                GUI.enabled = true;
                if (!afford)
                    GUILayout.Label($"不能合成：{lackTips}");
                GUILayout.EndHorizontal();
            }
            return clicked;
        }

        //商家受理角色的文案（配置留空表示不限角色）
        private string ServiceUnitsText(VendorConfig config)
        {
            if (config.serviceUnitIds == null || config.serviceUnitIds.Count == 0)
                return "不限角色";
            string text = "";
            for (int i = 0; i < config.serviceUnitIds.Count; ++i)
                text += (i > 0 ? "、" : "") + UnitName(config.serviceUnitIds[i]);
            return text;
        }

        //收购台：在各商家处卖出仓库与装备箱中的东西
        //（演示 TradeCounter.For / TradeMgr.GetItemPrice / GetEquipPrice / SellWarehouseItem / SellWarehouseTrinket / SellBoxEquip 的接口用法）
        private void DrawTradeCounter(string key, TradeCounter counter)
        {
            if (counter == null)
                return;
            if (!counter.Enabled)
            {
                GUILayout.Label("· 收购：（本店不收购玩家的东西）");
                return;
            }

            bool opened = tradeCounterKey == key;
            if (GUILayout.Button(opened ? $"收起[{counter.VendorName}]的收购台"
                                       : $"打开[{counter.VendorName}]的收购台（按售价的{counter.BuyRate}%收购 装备再按当前耐久比例折价）", GUILayout.Width(430)))
                tradeCounterKey = opened ? null : key;
            if (!opened)
                return;

            GUILayout.BeginVertical(GUI.skin.box);
            TradeMgr trade = TradeMgr.Instance;
            Warehouse warehouse = TeamMgr.Instance.Warehouse;

            //一、卖出仓库中的道具（材料与消耗品 一次卖一件）
            GUILayout.Label("仓库道具：");
            if (warehouse.ItemStacks.Count == 0)
                GUILayout.Label("（仓库中没有道具）");
            int itemToSell = 0;
            for (int i = 0; i < warehouse.ItemStacks.Count; ++i)
            {
                ItemStack stack = warehouse.ItemStacks[i];
                TBItemConfig item = TBConfigMgr.Instance.GetItem(stack.ItemId);
                if (item == null)
                    continue;
                int price = trade.GetItemPrice(item.id, counter);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"[{item.name}] x{stack.Count}", GUILayout.Width(230));
                //没有售价配置的东西商家不收 不提供卖出按钮
                if (price <= 0)
                    GUILayout.Label("（本店不收）", GUILayout.Width(160));
                else if (GUILayout.Button($"卖出1件 得{price}金币", GUILayout.Width(160)))
                    itemToSell = item.id;
                GUILayout.EndHorizontal();
            }

            //二、卖出仓库饰品栏中的饰品（逐件列出 卖的就是点中的那一件）
            GUILayout.Label("仓库饰品：");
            if (warehouse.Trinkets.Count == 0)
                GUILayout.Label("（仓库中没有饰品）");
            EquipInstance trinketToSell = null;
            for (int i = 0; i < warehouse.Trinkets.Count; ++i)
            {
                EquipInstance trinket = warehouse.Trinkets[i];
                int price = trade.GetEquipPrice(trinket, counter);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"[{trinket.Name}]{BonusText(trinket.Config)}", GUILayout.Width(230));
                if (price <= 0)
                    GUILayout.Label("（本店不收）", GUILayout.Width(160));
                else if (GUILayout.Button($"卖出 得{price}金币", GUILayout.Width(160)))
                    trinketToSell = trinket;
                GUILayout.EndHorizontal();
            }

            //三、卖出装备箱中的装备（穿在身上的装备不能卖 需先换下放回箱内）
            GUILayout.Label("装备箱装备：");
            EquipBox box = TeamMgr.Instance.EquipBox;
            int sellUnitId = 0;
            int sellBoxIndex = -1;
            bool anyEquip = false;
            for (int i = 0; i < box.TabUnitIds.Count; ++i)
            {
                int unitId = box.TabUnitIds[i];
                IReadOnlyList<EquipInstance> equips = box.GetEquips(unitId);
                for (int n = 0; n < equips.Count; ++n)
                {
                    //逐件报价：同配置的两件因耐久不同 出价也可能不同
                    EquipInstance equip = equips[n];
                    anyEquip = true;
                    int price = trade.GetEquipPrice(equip, counter);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{UnitName(unitId)}的{EquipLineText(equip)}", GUILayout.Width(330));
                    if (price <= 0)
                        GUILayout.Label("（本店不收）", GUILayout.Width(160));
                    else if (GUILayout.Button($"卖出 得{price}金币", GUILayout.Width(160)))
                    {
                        sellUnitId = unitId;
                        sellBoxIndex = n;
                    }
                    GUILayout.EndHorizontal();
                }
            }
            if (!anyEquip)
                GUILayout.Label("（装备箱中没有装备）");
            GUILayout.EndVertical();

            //布局结束后再执行卖出流转 避免在遍历中修改集合
            if (itemToSell != 0)
                trade.SellWarehouseItem(itemToSell, counter);
            if (trinketToSell != null)
                trade.SellWarehouseTrinket(trinketToSell, counter);
            if (sellBoxIndex >= 0)
                trade.SellBoxEquip(sellUnitId, sellBoxIndex, counter);
        }

        #endregion

        #region 副本节点路线选择

        //节点树改造后玩家选的是“下一条路线（子节点）”而不是“下一间房间”：
        //每个节点就是一个随机房间池 选定路线后才从该节点的池里抽一间房进去
        private void DrawNodeSelect(DungeonMgr dungeon)
        {
            GUILayout.Label($"========== 副本[{dungeon.Config.name}] 节点[{dungeon.CurrentNode?.name}] 已通过{dungeon.ClearedRoomCount}间房间 ==========");
            DrawTeamStatus(dungeon);
            DrawLootBag(dungeon);

            //偶遇反馈（进入配了 customEventId 的房间时广播 本次副本内有效 通关成功后相关成果在大厅结算）
            if (!string.IsNullOrEmpty(eventRoomTips))
                GUILayout.Label($"※ {eventRoomTips}");

            GUILayout.Label("---- 选择下一条路线 ----");
            for (int i = 0; i < dungeon.NodeOptions.Count; ++i)
            {
                DungeonNodeConfig node = dungeon.NodeOptions[i];
                //正式版展示节点名与地标图像（node.spritePath 由场景中的地标交互物承载）演示版额外把池内容摊开方便调试
                if (GUILayout.Button($"{node.name}（{NodeSummary(node)}）", GUILayout.Height(30)))
                    dungeon.SelectNode(i);
            }
        }

        #endregion

        #region 战斗

        private void DrawBattle(DungeonMgr dungeon)
        {
            BattleMgr battle = BattleMgr.Instance;
            GUILayout.Label($"========== 战斗中 第 {battle.Round} 回合 ==========");

            //敌方单位状态（含本回合意图）
            GUILayout.Label("---- 敌方 ----");
            for (int i = 0; i < battle.Field.EnemyUnits.Count; ++i)
                GUILayout.Label(BuildUnitLine(battle.Field.EnemyUnits[i]));

            //我方单位状态
            GUILayout.Label("---- 我方 ----");
            for (int i = 0; i < battle.Field.PlayerUnits.Count; ++i)
                GUILayout.Label(BuildUnitLine(battle.Field.PlayerUnits[i]));

            //出场单位属性查看按钮（每个出场单位一个按钮 点击弹出该单位的属性面板）
            GUILayout.Label("---- 出场单位属性查看 ----");
            DrawInspectButtons(battle.Field.EnemyUnits);
            DrawInspectButtons(battle.Field.PlayerUnits);

            //战斗中也可随时查看当前已拿取的战利品
            DrawLootBag(dungeon);

            PlayerUnit player = battle.ActingPlayer;
            if (player == null)
            {
                GUILayout.Label("（等待战斗流程推进...）");
                return;
            }

            GUILayout.Space(6);
            GUILayout.Label($">>> 轮到 [{player.Name}] 行动  能量 {player.CurrentEnergy}/{player.Attributes.MaxEnergy}  法力 {player.CurrentMp}/{player.Attributes.MaxMp}");

            //已点击某个行动时 展示该行动的详情与目标选择/确认使用
            if (pendingAction != null)
            {
                DrawActionDetail(battle, player);
                return;
            }

            //三种行动方式页签（默认选中释放技能）
            int current = System.Array.IndexOf(CategoryOrder, battle.SelectedCategory);
            if (current < 0) current = 0;
            int next = GUILayout.Toolbar(current, CategoryNames);
            battle.SelectedCategory = CategoryOrder[next];

            switch (battle.SelectedCategory)
            {
                case E_ActionCategory.Skill: DrawSkillActions(battle, player); break;
                case E_ActionCategory.Item: DrawItemActions(battle, player); break;
                case E_ActionCategory.Special: DrawSpecialActions(battle, player); break;
            }

            GUILayout.Space(6);
            if (GUILayout.Button("结束当前单位行动", GUILayout.Height(30)))
                battle.EndPlayerTurn();
        }

        //释放技能：本回合抽出的手牌
        private void DrawSkillActions(BattleMgr battle, PlayerUnit player)
        {
            if (player.DrawnSkills.Count == 0)
                GUILayout.Label("（本回合没有抽出技能）");
            //已获得临场强化时给出提示：下一个使出的技能会吃到强化
            if (player.HasSkillEmpower)
                GUILayout.Label($"（临场强化待发：下一个使出的技能伤害{player.EmpowerDamageMultiplier}倍 能量消耗{player.EmpowerEnergyCostMultiplier}倍）");
            for (int i = 0; i < player.DrawnSkills.Count; ++i)
            {
                ActionRuntimeEntry entry = player.DrawnSkills[i];
                DrawActionButton(player, E_ActionCategory.Skill, i, entry.Config,
                    entry.IsReady && player.CanAfford(entry.Config),
                    $"（使用次数{entry.UseCountText}）");
            }
        }

        //道具使用：展示随身背包内容
        private void DrawItemActions(BattleMgr battle, PlayerUnit player)
        {
            if (player.Bag.ItemIds.Count == 0)
                GUILayout.Label("（背包是空的）");
            for (int i = 0; i < player.Bag.ItemIds.Count; ++i)
            {
                TBItemConfig item = TBConfigMgr.Instance.GetItem(player.Bag.ItemIds[i]);
                if (item == null || item.type != E_TBItemType.Consumable)
                    continue;
                ActionConfig action = TBConfigMgr.Instance.GetAction(item.actionId);
                if (action == null)
                    continue;
                DrawActionButton(player, E_ActionCategory.Item, i, action,
                    player.CanAfford(action), $"（道具：{item.name}）");
            }
        }

        //特殊招式：习得即自动携带 全部展示（不参与抽取）
        private void DrawSpecialActions(BattleMgr battle, PlayerUnit player)
        {
            if (player.SpecialPool.Count == 0)
                GUILayout.Label("（没有携带特殊招式）");
            for (int i = 0; i < player.SpecialPool.Count; ++i)
            {
                ActionRuntimeEntry entry = player.SpecialPool[i];
                DrawActionButton(player, E_ActionCategory.Special, i, entry.Config,
                    entry.IsReady && player.CanAfford(entry.Config),
                    $"（使用次数{entry.UseCountText}）");
            }
        }

        //判断行动是否需要玩家手动选择单体目标（自身/全体类行动直接执行）
        private bool NeedsManualTarget(ActionConfig action)
        {
            return action.targetType == E_TargetType.AllySingle
                || action.targetType == E_TargetType.AllyOtherSingle
                || action.targetType == E_TargetType.EnemySingle;
        }

        //绘制一个行动按钮：点击后进入详情页（展示完整信息 再选择目标或确认使用）
        private void DrawActionButton(PlayerUnit player, E_ActionCategory category, int index, ActionConfig action, bool enabled, string suffix)
        {
            GUI.enabled = enabled;
            //能量消耗取实际值（吃到临场强化的技能能量消耗按倍率放大）
            int energyCost = player.GetEnergyCost(action);
            string cost = $"能量{energyCost}" + (energyCost > action.energyCost ? $"({action.energyCost}×{player.EmpowerEnergyCostMultiplier})" : "") +
                          (action.manaCost > 0 ? $" 法力{action.manaCost}" : "");
            if (GUILayout.Button($"{action.name}（{cost}）{suffix}", GUILayout.Height(28)))
            {
                //记录待确认的行动 进入详情页
                pendingCategory = category;
                pendingIndex = index;
                pendingAction = action;
            }
            GUI.enabled = true;
        }

        //行动详情页：展示此技能/招式的伤害、攻击方式等全部信息 再由玩家选择目标（单体行动）或确认使用（自身/全体行动）
        private void DrawActionDetail(BattleMgr battle, PlayerUnit player)
        {
            ActionConfig actual = pendingAction;

            GUILayout.Label($"========== [{pendingAction.name}] 详情 ==========");
            DrawActionInfo(actual, player);

            GUILayout.Space(6);
            if (NeedsManualTarget(actual))
            {
                //单体行动：列出全部合法候选目标 点击即释放
                GUILayout.Label("---- 选择作用目标 ----");
                List<BattleUnit> candidates = TargetSelector.GetCandidates(battle.Field, player, actual);
                if (candidates.Count == 0)
                    GUILayout.Label("（当前没有合法目标）");
                for (int i = 0; i < candidates.Count; ++i)
                {
                    BattleUnit target = candidates[i];
                    if (GUILayout.Button($"{(target.Camp == E_Camp.Player ? "我方" : "敌方")} {target.Name}（HP {target.CurrentHp}/{target.Attributes.MaxHp}）", GUILayout.Height(28)))
                    {
                        ExecuteAction(pendingCategory, pendingIndex, target);
                        ClearPending();
                        return;
                    }
                }
            }
            else
            {
                //自身/全体行动：确认后直接释放
                if (GUILayout.Button("确认使用", GUILayout.Height(30)))
                {
                    ExecuteAction(pendingCategory, pendingIndex, null);
                    ClearPending();
                    return;
                }
            }

            if (GUILayout.Button("取消"))
                ClearPending();
        }

        //绘制行动的全部配置信息（消耗/CD/作用对象/段次与每段效果）
        //player 为null时（如查看敌方技能池）只展示配置本身 不叠加施放者的当前状态
        private void DrawActionInfo(ActionConfig action, PlayerUnit player)
        {
            //描述
            if (!string.IsNullOrEmpty(action.tips))
                GUILayout.Label($"描述：{action.tips}");

            //技能招式的等级展示（以本行动为准）
            int ownedLevel = player != null && action.CanLevelUp ? player.SkillBook.GetLevel(action.id) : 0;
            if (player != null && action.CanLevelUp)
            {
                //升往下一级所需的角色等级（该级未配门槛时为0 不展示）
                int requireUnitLevel = player.SkillBook.GetNextRequireUnitLevel(action.id);
                string requireText = requireUnitLevel > 0
                    ? $"   升下一级需角色达到{requireUnitLevel}级（当前{player.LevelInfo.Level}级）"
                    : "";
                if (ownedLevel <= 0)
                    GUILayout.Label($"等级：尚未习得（最高{action.maxLevel}级 {LearnLevelText(player, action.id)} 习得后可在角色面板升级）{requireText}");
                else if (ownedLevel >= action.maxLevel)
                    GUILayout.Label($"等级：{ownedLevel}/{action.maxLevel}级（已满级 不可再升级）   当前加成：{player.SkillBook.LevelBonusText(action.id)}");
                else
                    GUILayout.Label($"等级：{ownedLevel}/{action.maxLevel}级   当前加成：{player.SkillBook.LevelBonusText(action.id)}   再升一级：{action.NextLevelBonusText()}{requireText}");
            }
            //下面的段效果数值按当前等级展示（未习得或不可升级的一律按1级算 即无加成）
            int skillLevel = ownedLevel > 1 ? ownedLevel : 1;

            //消耗与CD（吃到临场强化的技能能量消耗按倍率放大）
            int energyCost = player != null ? player.GetEnergyCost(action) : action.energyCost;
            GUILayout.Label($"消耗：能量{energyCost}{(energyCost > action.energyCost ? $"（强化 {action.energyCost}×{player.EmpowerEnergyCostMultiplier}）" : "")} 法力{action.manaCost}   CD：{CdText(action)}");

            //本次会吃到临场强化：伤害按倍率放大 使出后强化消失
            if (player != null && player.IsSkillEmpowerAppliedTo(action))
                GUILayout.Label($"临场强化：本次伤害提升至 {player.EmpowerDamageMultiplier} 倍（使出后强化消失）");

            //攻击方式（作用对象类型 阵营明确区分：敌方/我方/自身）
            GUILayout.Label($"作用对象：{TargetTypeText(action.targetType)}");

            //段数与每段效果（伤害等数值明细）
            GUILayout.Label($"段数：{action.hits.Count}段");
            for (int h = 0; h < action.hits.Count; ++h)
            {
                string effectText = "";
                List<EffectConfig> effects = action.hits[h].effects;
                for (int e = 0; e < effects.Count; ++e)
                    effectText += (e > 0 ? "，" : "") + EffectText(effects[e], action, skillLevel);
                GUILayout.Label($"  第{h + 1}段：{effectText}");
            }

            //使用次数（n次使用 自动追击）
            if (action.repeatTimes > 1)
            {
                GUILayout.Label($"使用次数：{action.repeatTimes}次（首次释放后 后续回合自动对锁定目标追击）");
                //各次独立配置的段效果明细
                for (int r = 0; r < action.repeatHits.Count; ++r)
                {
                    List<HitConfig> hits = action.repeatHits[r];
                    if (hits == null || hits.Count == 0)
                        continue;
                    string detail = "";
                    for (int h = 0; h < hits.Count; ++h)
                    {
                        string effectText = "";
                        for (int e = 0; e < hits[h].effects.Count; ++e)
                            effectText += (e > 0 ? "，" : "") + EffectText(hits[h].effects[e], action, skillLevel);
                        detail += $" 第{h + 1}段：{effectText}";
                    }
                    GUILayout.Label($"  第{r + 1}次使用：{detail}");
                }
            }
        }

        //“次数-回合”CD的中文文案（如：1次/1回合、2次/3回合、不限次数、1次/每场战斗、本场战斗不可用）
        private string CdText(ActionConfig action)
        {
            if (action.cdTimes < 0)
                return "不限次数（每回合可反复使用）";
            if (action.cdTimes == 0)
                return "本场战斗不可使用（0次）";
            if (action.cdRounds < 0)
                return $"{action.cdTimes}次/每场战斗";
            return $"{action.cdTimes}次/{action.cdRounds}回合";
        }

        //作用对象类型的中文文案
        private string TargetTypeText(E_TargetType type)
        {
            switch (type)
            {
                case E_TargetType.Self: return "自身";
                case E_TargetType.AllySingle: return "我方单体（含自己）";
                case E_TargetType.AllyOtherSingle: return "我方其它单体";
                case E_TargetType.EnemySingle: return "敌方单体";
                case E_TargetType.AllyAll: return "我方全体";
                case E_TargetType.EnemyAll: return "敌方全体";
                default: return "未知";
            }
        }

        //单个效果的中文文案（伤害/治疗等数值明细 并标明该效果落在作用对象还是施放者自身）
        //levelOwner＋skillLevel 为技能招式的等级归属与当前等级：数值先叠上升级带来的永久加成再展示
        private string EffectText(EffectConfig effect, ActionConfig levelOwner = null, int skillLevel = 1)
        {
            //效果的作用方逐条可配（如临场强化只落在施放者自身）
            string who = effect.applyTo == E_EffectApplyTo.Caster ? "自身" : "目标";
            //技能招式升级带来的永久属性加成（1级或未配置时为0）
            int bonus = levelOwner != null ? levelOwner.GetLevelBonus(effect.type, skillLevel) : 0;
            string add = bonus != 0 ? $"（含{skillLevel}级加成{bonus:+#;-#;0}）" : "";
            switch (effect.type)
            {
                case E_EffectType.Damage: return $"对{who}造成 {effect.value + bonus} 点伤害{add}";
                case E_EffectType.Heal: return $"为{who}恢复 {effect.value + bonus} 点生命{add}";
                case E_EffectType.RestoreMana: return $"为{who}恢复 {effect.value + bonus} 点法力{add}";
                case E_EffectType.RestoreEnergy: return $"为{who}恢复 {effect.value + bonus} 点能量{add}";
                case E_EffectType.AddStatus: return $"为{who}附加状态[{TBConfigMgr.Instance.GetStatus(effect.statusId)?.name}]";
                case E_EffectType.EmpowerNextSkill:
                    return $"使{who}本回合内释放的下一个技能伤害×{effect.damageMultiplier}（该技能能量消耗×{effect.energyCostMultiplier}）";
                default: return "未知效果";
            }
        }

        //战斗日志面板：滚动展示全部行动提示信息 有新日志时自动滚到底部
        private void DrawBattleLog()
        {
            GUILayout.Space(6);
            GUILayout.Label("---- 战斗日志 ----");
            if (BattleLog.Entries.Count != lastLogCount)
            {
                lastLogCount = BattleLog.Entries.Count;
                logScrollPos.y = float.MaxValue;
            }
            logScrollPos = GUILayout.BeginScrollView(logScrollPos, GUI.skin.box, GUILayout.Height(170));
            for (int i = 0; i < BattleLog.Entries.Count; ++i)
                GUILayout.Label(BattleLog.Entries[i]);
            GUILayout.EndScrollView();
        }

        //按行动大类分发到 BattleMgr 对应的玩家操作接口
        private void ExecuteAction(E_ActionCategory category, int index, BattleUnit target)
        {
            BattleMgr battle = BattleMgr.Instance;
            switch (category)
            {
                case E_ActionCategory.Skill: battle.UseDrawnSkill(index, target); break;
                case E_ActionCategory.Item: battle.UseItem(index, target); break;
                case E_ActionCategory.Special: battle.UseSpecialAction(index, target); break;
            }
        }

        private void ClearPending()
        {
            pendingCategory = E_ActionCategory.Skill;
            pendingIndex = -1;
            pendingAction = null;
        }

        #endregion

        #region 单位属性查看

        //绘制一排单位属性查看按钮（每个单位一个 点击后弹出属性面板）
        private void DrawInspectButtons(IReadOnlyList<BattleUnit> units)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < units.Count; ++i)
            {
                BattleUnit unit = units[i];
                if (GUILayout.Button($"{unit.Name}{(unit.IsAlive ? "" : unit.IsWaitingRevive ? "(待复活)" : "(阵亡)")}", GUILayout.Height(26)))
                    SetInspectedUnit(unit);
            }
            GUILayout.EndHorizontal();
        }

        //切换属性弹窗的查看目标（同时收起上一个单位展开的技能招式池与条目详情）
        private void SetInspectedUnit(BattleUnit unit)
        {
            if (inspectedUnit != unit)
            {
                showSkillPool = false;
                poolDetailKey = null;
            }
            inspectedUnit = unit;
        }

        //单位属性弹窗：展示选中单位的当前资源、属性（基础+加成分解）、状态、装备与技能招式池
        private void DrawUnitInspector()
        {
            GUILayout.BeginArea(new Rect(660, 10, 340, Screen.height - 20), GUI.skin.box);
            inspectScrollPos = GUILayout.BeginScrollView(inspectScrollPos);

            BattleUnit unit = inspectedUnit;
            GUILayout.Label($"===== [{unit.Name}] 属性面板 =====");
            //战斗中附带展示存活状态（大厅查看时仅展示阵营）
            if (DungeonMgr.Instance.State == E_DungeonState.InRoom)
            {
                GUILayout.Label($"阵营：{(unit.Camp == E_Camp.Player ? "我方" : "敌方")}" +
                                (unit.IsAlive ? "" : unit.IsWaitingRevive ? "   （待复活 不可被选取）" : "   （已阵亡）"));
            }
            else
            {
                GUILayout.Label($"阵营：{(unit.Camp == E_Camp.Player ? "我方" : "敌方")}");
            }

            //当前资源（敌方无能量/法力 不展示）
            GUILayout.Label("---- 当前资源 ----");
            GUILayout.Label($"生命：{unit.CurrentHp}/{unit.Attributes.MaxHp}");
            //多条生命机制：展示正在使用第几条生命与剩余条数
            if (unit.MaxLifeCount > 1)
            {
                GUILayout.Label($"生命条数：第{unit.CurrentLifeIndex}/{unit.MaxLifeCount}条（剩余{unit.RemainLifeCount}条）" +
                                (unit.IsWaitingRevive ? "  下回合开始满血复活" : ""));
            }
            if (unit is PlayerUnit)
            {
                GUILayout.Label($"法力：{unit.CurrentMp}/{unit.Attributes.MaxMp}");
                GUILayout.Label($"能量：{unit.CurrentEnergy}/{unit.Attributes.MaxEnergy}");
            }

            //初始四维属性（展示最终值 并分解初始值与装备/饰品/状态带来的加成）
            GUILayout.Label("---- 属性 ----");
            DrawAttributeRow(unit, "体力", E_AttributeType.Stamina);
            DrawAttributeRow(unit, "生命", E_AttributeType.Life);
            DrawAttributeRow(unit, "法力", E_AttributeType.Mana);
            DrawAttributeRow(unit, "速度", E_AttributeType.Speed);
            //闪避已并入速度：由当前速度换算展示
            GUILayout.Label($"闪避：{unit.Attributes.DodgeChance:P1}" +
                            $"（由速度{unit.Attributes.Speed}提供 每点速度{UnitAttributes.DodgePerSpeed:P1}）");

            //身上状态
            GUILayout.Label("---- 身上状态 ----");
            if (unit.Statuses.All.Count == 0)
                GUILayout.Label("（无）");
            for (int i = 0; i < unit.Statuses.All.Count; ++i)
            {
                StatusInstance status = unit.Statuses.All[i];
                GUILayout.Label($"[{status.Config.name}] 剩余{status.RemainRounds}回合" +
                                (status.DelayRounds > 0 ? "（下回合开始生效）" : ""));
            }

            //我方单位额外展示等级经验、装备、饰品与随身背包
            if (unit is PlayerUnit player)
            {
                //等级与经验：升到下一级所需经验优先取独立配置 没配的等级按固定算法增长
                UnitLevel level = player.LevelInfo;
                GUILayout.Label("---- 等级/经验 ----");
                GUILayout.Label($"等级：{level.Level}/{level.MaxLevel}{(level.IsMaxLevel ? "（已满级）" : "")}");
                GUILayout.Label(level.IsMaxLevel ? "经验：已满级 不再累积" : $"经验：{level.Exp}/{level.ExpToNextLevel}");
                //副本经验的计数依据：本次副本中此单位对所有单位的作用次数（段数不计 敌我双方都算）
                if (DungeonMgr.Instance.State != E_DungeonState.None)
                    GUILayout.Label($"本次副本作用次数：{player.DungeonActCount}（结算经验的依据）");

                GUILayout.Label("---- 装备/饰品 ----");
                //装备带耐久与档位（耐久档位会衰减该件装备提供的全部加成 可完全脱下）
                if (player.Equips.Count == 0)
                    GUILayout.Label("装备：（无 装备可完全脱下 属性回落为初始四维）");
                for (int i = 0; i < player.Equips.Count; ++i)
                    GUILayout.Label($"装备 {EquipLineText(player.Equips[i])}");
                if (player.Trinkets.Count == 0)
                    GUILayout.Label("饰品：（无）");
                for (int i = 0; i < player.Trinkets.Count; ++i)
                    GUILayout.Label($"饰品 [{player.Trinkets[i].Name}]");

                GUILayout.Label($"---- 随身背包（{player.Bag.ItemIds.Count}/{player.Bag.Capacity}）----");
                if (player.Bag.ItemIds.Count == 0)
                    GUILayout.Label("（空）");
                for (int i = 0; i < player.Bag.ItemIds.Count; ++i)
                    GUILayout.Label($"背包道具 [{TBConfigMgr.Instance.GetItem(player.Bag.ItemIds[i])?.name}]");
            }

            GUILayout.Space(8);
            //展开/收起该单位当前的技能招式池（收起时一并收起池内条目的详情）
            if (GUILayout.Button(showSkillPool ? "收起技能招式池" : "查看技能招式池", GUILayout.Height(28)))
            {
                showSkillPool = !showSkillPool;
                if (!showSkillPool)
                    poolDetailKey = null;
            }
            if (showSkillPool)
                DrawSkillPoolSection(unit);

            GUILayout.Space(8);
            if (GUILayout.Button("关闭", GUILayout.Height(28)))
                inspectedUnit = null;

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        //展示单位当前的技能招式池：
        //我方展示技能池（抽取权重/CD/技能等级）与特殊招式池；敌方展示统一技能池（含抽取权重）与战场决策表
        //池中每一个技能/招式都带一个展示按钮 点击即在其下方展开该技能招式的全部详细信息
        private void DrawSkillPoolSection(BattleUnit unit)
        {
            if (unit is PlayerUnit player)
            {
                //技能池：每回合从中按权重抽取手牌 同ID唯一一条 追加习得的额外次数并入CD窗口可用次数（“次数-回合”CD）
                //（内容由专属习得表逐级填充：角色每习得一个临场技能 就往本池加入一条）
                GUILayout.Label($"---- 技能池（每回合抽{player.Config.skillDrawCount}个 点[详情]查看）----");
                if (player.SkillPool.Count == 0)
                    GUILayout.Label("（无）");
                for (int i = 0; i < player.SkillPool.Count; ++i)
                {
                    ActionRuntimeEntry entry = player.SkillPool[i];
                    DrawPoolEntryLine($"skill_{i}", entry.Config, player,
                        $"[{entry.Config.name}]{SkillLevelText(player, entry.Config)} 权重{entry.DrawWeight:0.#}" +
                        $"（使用次数{entry.UseCountText}）");
                }

                //特殊招式：习得即自动携带 战斗中全部展示 不参与抽取
                GUILayout.Label($"---- 特殊招式（{player.SpecialPool.Count}个）----");
                if (player.SpecialPool.Count == 0)
                    GUILayout.Label("（无）");
                for (int i = 0; i < player.SpecialPool.Count; ++i)
                {
                    ActionRuntimeEntry entry = player.SpecialPool[i];
                    DrawPoolEntryLine($"special_{i}", entry.Config, player,
                        $"[{entry.Config.name}]{SkillLevelText(player, entry.Config)}" + $"（使用次数{entry.UseCountText}）");
                }

                //尚未习得的专属技能招式：列出各自需要的等级（达到等级后自动习得）
                DrawUnlearnedSection(player);
            }
            else
            {
                //敌方：统一技能池（每回合从统一池按权重抽取意图）
                GUILayout.Label("---- 技能池（统一池 点[详情]查看）----");
                List<SkillPoolEntry> pool = unit.Config.enemyPool;
                if (pool == null || pool.Count == 0)
                {
                    GUILayout.Label("（未配置技能池）");
                }
                else
                {
                    for (int i = 0; i < pool.Count; ++i)
                    {
                        ActionConfig action = TBConfigMgr.Instance.GetAction(pool[i].actionId);
                        if (action == null)
                            continue;
                        float weight = pool[i].weightOverride > 0f ? pool[i].weightOverride : action.drawWeight;
                        //敌方技能没有施放者的能量/强化上下文 传null只展示配置本身
                        DrawPoolEntryLine($"enemy_{i}", action, null, $"  [{action.name}] 权重{weight:0.#}");
                    }
                }

                //技能池之后接着展示这只怪物的战场决策表（决策会在抽取/选取时覆盖上面的权重）
                DrawAIDecisionSection(unit);
            }
        }

        //敌方的战场决策表：AI在抽取意图（第一层）与选取作用对象（第二层）时按当前战场形势覆盖权重
        //战斗中一并算出每条决策此刻是否命中 便于对照意图栏验证决策效果
        //（新增决策类型时必须在这里补对应的 case 否则会落到 default 的未知展示）
        private void DrawAIDecisionSection(BattleUnit unit)
        {
            List<AIDecisionEntry> decisions = unit.Config.aiDecisions;
            if (decisions == null || decisions.Count == 0)
                return;
            GUILayout.Label("---- 战场决策（两层加权 战斗中标注是否命中）----");
            //不在战斗中时没有战场可评估 只展示配置本身
            BattleField field = DungeonMgr.Instance.State == E_DungeonState.InRoom ? BattleMgr.Instance.Field : null;
            for (int i = 0; i < decisions.Count; ++i)
            {
                AIDecisionEntry decision = decisions[i];
                string tag = AIDecisionUtil.TagName(decision.targetTag);
                switch (decision.type)
                {
                    case E_AIDecisionType.LowHpCount:
                        GUILayout.Label($"  [残血数量]（第一层 抽技能）{tag}中生命低于{decision.lowHpRatio:P0}的达到{decision.requireCount}个时 " +
                                        $"抽取[{tag}]类技能的权重覆盖为{decision.weightOverride:0.#}{LowHpCountStateText(field, unit, decision)}");
                        break;
                    case E_AIDecisionType.SelfLowHp:
                        GUILayout.Label($"  [自身残血]（第一层 抽技能）自身生命低于{decision.lowHpRatio:P0}时 " +
                                        $"抽取[{tag}]类技能的权重覆盖为{decision.weightOverride:0.#}{SelfLowHpStateText(field, unit, decision)}");
                        break;
                    case E_AIDecisionType.AllyAliveCount:
                        GUILayout.Label($"  [同伴数量]（第一层 抽技能）己方存活数（含自身）不超过{decision.requireCount}个时 " +
                                        $"抽取[{tag}]类技能的权重覆盖为{decision.weightOverride:0.#}{AllyAliveCountStateText(field, unit, decision)}");
                        break;
                    case E_AIDecisionType.LowHpUnit:
                        GUILayout.Label($"  [残血单位]（第二层 选目标）抽中[{tag}]类技能时 " +
                                        $"候选中生命比例最低者被选中的权重覆盖为{decision.weightOverride:0.#}（场上总有最残血者 故恒命中）");
                        break;
                    case E_AIDecisionType.LowSpeedUnit:
                        GUILayout.Label($"  [迟缓单位]（第二层 选目标）抽中[{tag}]类技能时 " +
                                        $"候选中速度最低者被选中的权重覆盖为{decision.weightOverride:0.#}（场上总有最迟缓者 故恒命中）");
                        break;
                    default:
                        GUILayout.Label($"  [未知决策{decision.type}] 标签[{tag}] 权重覆盖{decision.weightOverride:0.#}（展示未适配 请补充对应case）");
                        break;
                }
            }
        }

        //“残血数量”决策此刻的命中状态：数出标签所指候选中已经残血的个数 与配置要求作对照
        private string LowHpCountStateText(BattleField field, BattleUnit unit, AIDecisionEntry decision)
        {
            if (field == null)
                return "";
            List<BattleUnit> candidates = TargetSelector.GetCandidates(field, unit, decision.targetTag);
            int lowHpCount = 0;
            for (int i = 0; i < candidates.Count; ++i)
            {
                if (AIDecisionUtil.HpRatio(candidates[i]) < decision.lowHpRatio)
                    ++lowHpCount;
            }
            return lowHpCount >= decision.requireCount
                ? $"【已命中 当前{lowHpCount}个残血】"
                : $"（未命中 当前{lowHpCount}/{decision.requireCount}个残血）";
        }

        //“自身残血”决策此刻的命中状态：这只怪物自己的生命比例与阈值作对照
        private string SelfLowHpStateText(BattleField field, BattleUnit unit, AIDecisionEntry decision)
        {
            if (field == null)
                return "";
            float ratio = AIDecisionUtil.HpRatio(unit);
            return ratio < decision.lowHpRatio
                ? $"【已命中 当前生命{ratio:P0}】"
                : $"（未命中 当前生命{ratio:P0}）";
        }

        //“同伴数量”决策此刻的命中状态：数出这只怪物一方的存活数 与配置要求作对照
        private string AllyAliveCountStateText(BattleField field, BattleUnit unit, AIDecisionEntry decision)
        {
            if (field == null)
                return "";
            int aliveCount = field.GetAliveUnits(unit.Camp).Count;
            return aliveCount <= decision.requireCount
                ? $"【已命中 当前己方存活{aliveCount}个】"
                : $"（未命中 当前己方存活{aliveCount}个）";
        }

        //尚未习得的专属技能招式一览：按习得表顺序列出 标明各自在几级时自动习得
        //（演示 UnitConfig.learnActions 与 UnitSkillBook.HasLearned 的接口用法）
        private void DrawUnlearnedSection(PlayerUnit player)
        {
            List<ActionLearnEntry> table = player.Config.learnActions;
            if (table == null || table.Count == 0)
                return;
            bool anyTitle = false;
            for (int i = 0; i < table.Count; ++i)
            {
                ActionLearnEntry learn = table[i];
                if (player.SkillBook.HasLearned(learn.actionId))
                    continue;
                ActionConfig action = TBConfigMgr.Instance.GetAction(learn.actionId);
                if (action == null)
                    continue;
                //全部习得时连标题一起不展示
                if (!anyTitle)
                {
                    GUILayout.Label($"---- 尚未习得的专属技能招式（当前{player.LevelInfo.Level}级 达到所需等级时自动习得）----");
                    anyTitle = true;
                }
                DrawPoolEntryLine($"unlearn_{i}", action, player,
                    $"[{action.name}]（{ActionCategoryText(action.category)} {learn.requireLevel}级习得）");
            }
        }

        //技能招式的等级文案（不可升级的行动不展示等级 未习得的直接标出）
        private string SkillLevelText(PlayerUnit player, ActionConfig action)
        {
            if (player == null || action == null || !action.CanLevelUp)
                return "";
            int level = player.SkillBook.GetLevel(action.id);
            return level > 0 ? $" {level}/{action.maxLevel}级" : " 尚未习得";
        }

        //技能招式池中的一行：条目文本 + 展示按钮（点击展开/收起该技能招式的详细信息）
        //key 用于区分池中的每一个条目（技能页与招式页的条目各自独立展开） 同一时刻只展开一个
        private void DrawPoolEntryLine(string key, ActionConfig action, PlayerUnit player, string text)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(text);
            bool opened = poolDetailKey == key;
            if (GUILayout.Button(opened ? "收起" : "详情", GUILayout.Width(46)))
                poolDetailKey = opened ? null : key;
            GUILayout.EndHorizontal();

            //展开时在该条目下方展示这个技能招式的全部配置信息（与战斗中的行动详情页完全一致）
            if (poolDetailKey == key)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                DrawActionInfo(action, player);
                GUILayout.EndVertical();
            }
        }

        //绘制一行属性：最终值 = 基础值 + 修改器加成
        private void DrawAttributeRow(BattleUnit unit, string label, E_AttributeType type)
        {
            int total = unit.Attributes.Get(type);
            int baseValue = unit.Attributes.GetBase(type);
            int bonus = total - baseValue;
            //有加成时额外展示分解明细
            string bonusText = bonus == 0 ? "" : $"（初始{baseValue} {(bonus > 0 ? "+" : "")}{bonus}）";
            GUILayout.Label($"{label}：{total}{bonusText}");
        }

        #endregion

        #region 战利品

        private void DrawLootPick(DungeonMgr dungeon)
        {
            GUILayout.Label("========== 战利品 ==========");
            DrawLootBag(dungeon);

            GUILayout.Label("---- 拿取战利品（放入战利品背包）----");
            int lootToPick = -1;
            for (int i = 0; i < dungeon.LootOptions.Count; ++i)
            {
                LootOption option = dungeon.LootOptions[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"[{option.Name}]{(option.IsEquip ? "（装备/饰品）" : "")}", GUILayout.Width(200));
                DrawStoreDetailButton($"loot_opt_{i}");
                //按选项逐个判断拿不拿得下（材料可叠入未满的组 其它需要空格子）
                GUI.enabled = option.IsEquip ? dungeon.LootBag.CanAddEquip : dungeon.LootBag.CanAddItem(option.Id);
                if (GUILayout.Button("放入背包", GUILayout.Width(110)))
                    lootToPick = i;
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                //展开时展示与仓库/装备箱一致的详情（正式UI的战利品详情面板可直接对应替换）
                if (option.IsEquip)
                    DrawStoreEquipDetail($"loot_opt_{i}", TBConfigMgr.Instance.GetEquip(option.Id));
                else
                    DrawStoreItemDetail($"loot_opt_{i}", TBConfigMgr.Instance.GetItem(option.Id));
            }
            //布局结束后再执行拿取流转 避免在遍历中修改集合
            //（拿取后剩余选项下标前移 收起详情避免展开内容错位到别的选项）
            if (lootToPick >= 0)
            {
                dungeon.PickLoot(lootToPick);
                storeDetailKey = null;
            }

            GUILayout.Space(6);
            if (GUILayout.Button("结束拿取 继续前进", GUILayout.Height(30)))
                dungeon.FinishLootPick();
        }

        //通关结算：展示战利品背包中的全部内容 点击对应格子带出到大厅（本阶段才做仓库/装备箱的容量检测）
        //带不全时给出提示并继续停留在本展示上；另提供一键全部带出与撤退（未带走的全部删除）
        private void DrawLootTakeOut(DungeonMgr dungeon)
        {
            LootBag bag = dungeon.LootBag;
            Warehouse warehouse = TeamMgr.Instance.Warehouse;
            EquipBox box = TeamMgr.Instance.EquipBox;

            GUILayout.Label($"========== 副本[{dungeon.Config.name}]通关成功 挑选要带出的战利品 ==========");
            //带出前先看清各存放分页还剩多少格（材料/贵重品可补入未满的同款叠组 不占新格 装备箱按各角色页签独立记账）
            GUILayout.Label($"仓库：材料{warehouse.GetUsedSlots(E_TBItemType.Material)}/{warehouse.GetCapacity(E_TBItemType.Material)}格　" +
                            $"消耗品{warehouse.GetUsedSlots(E_TBItemType.Consumable)}/{warehouse.GetCapacity(E_TBItemType.Consumable)}格　" +
                            $"贵重品{warehouse.GetUsedSlots(E_TBItemType.Valuable)}/{warehouse.GetCapacity(E_TBItemType.Valuable)}格　" +
                            $"饰品{warehouse.TrinketUsedSlots}/{warehouse.TrinketCapacity}格");
            //装备箱各角色页签的占用（每页签独享容量）
            string boxText = "装备箱：";
            for (int t = 0; t < box.TabUnitIds.Count; ++t)
            {
                int unitId = box.TabUnitIds[t];
                boxText += $"{TBConfigMgr.Instance.GetUnit(unitId)?.name}{box.GetUsedSlots(unitId)}/{box.GetCapacity(unitId)}格　";
            }
            GUILayout.Label(boxText);
            if (!string.IsNullOrEmpty(lootTakeOutTips))
                GUILayout.Label($"提示：{lootTakeOutTips}");

            GUILayout.Label($"---- 战利品背包：{bag.Slots.Count}/{LootBag.Capacity}格（点“带出”存入大厅）----");
            if (bag.Slots.Count == 0)
                GUILayout.Label("（战利品已全部带出 可以返回大厅了）");
            int slotToTake = -1;
            for (int i = 0; i < bag.Slots.Count; ++i)
            {
                LootSlot slot = bag.Slots[i];
                GUILayout.BeginHorizontal();
                if (slot.IsEquip)
                {
                    //带出的就是副本里拾到的那一件原件（饰品入仓库 装备入其主人的装备箱页签）
                    EquipInstance equip = slot.Equip;
                    GUILayout.Label($"格{i + 1}：[{equip.Name}]（{(equip.Kind == E_EquipKind.Trinket ? "饰品→仓库" : "装备→装备箱")}）", GUILayout.Width(280));
                }
                else
                {
                    TBItemConfig item = TBConfigMgr.Instance.GetItem(slot.ItemId);
                    string stackInfo = Warehouse.IsStackableType(item)
                        ? $" x{slot.Count}（组上限{item.maxStack}）" : "";
                    GUILayout.Label($"格{i + 1}：[{item.name}]{stackInfo}→仓库", GUILayout.Width(280));
                }
                DrawStoreDetailButton($"take_{i}");
                if (GUILayout.Button("带出", GUILayout.Width(80)))
                    slotToTake = i;
                GUILayout.EndHorizontal();
                //展开时展示与仓库/装备箱一致的详情
                if (slot.IsEquip)
                    DrawStoreEquipDetail($"take_{i}", slot.Equip);
                else
                    DrawStoreItemDetail($"take_{i}", TBConfigMgr.Instance.GetItem(slot.ItemId));
            }
            //布局结束后再执行带出 避免在遍历中修改集合（带出后剩余格子下标前移 收起详情避免错位）
            if (slotToTake >= 0)
            {
                int before = bag.Slots.Count;
                if (!dungeon.TakeOutLootAt(slotToTake))
                    lootTakeOutTips = "存放处格子已满 这一格带不出（可先带出其它内容 或撤退放弃）";
                else if (bag.Slots.Count == before)
                    lootTakeOutTips = "仓库格子不足 只带走了能叠入未满材料组的部分 剩下的仍在本格";
                else
                    lootTakeOutTips = null;
                storeDetailKey = null;
            }

            GUILayout.Space(6);
            //一键全部带出：带不完时剩下的留在背包里 给出提示并回到本展示
            GUI.enabled = bag.Slots.Count > 0;
            if (GUILayout.Button("全部带出", GUILayout.Height(30)))
            {
                int left = dungeon.TakeOutAllLoot();
                lootTakeOutTips = left > 0
                    ? $"仓库/装备箱格子不足 还有{left}格未能带出（可继续挑选带出 或撤退放弃剩下的）"
                    : null;
                storeDetailKey = null;
            }
            GUI.enabled = true;

            //撤退：结束本次副本返回大厅 还留在背包里未带走的内容全部删除
            if (GUILayout.Button(bag.Slots.Count > 0
                    ? $"撤退返回大厅（放弃剩下的{bag.Slots.Count}格战利品）"
                    : "撤退返回大厅", GUILayout.Height(30)))
                dungeon.Retreat();
        }

        //当前战利品背包查看：副本全程（选房间/战斗/拿取战利品）可随时展开查看已拿取的战利品
        //（材料一组占一格 消耗品/装备/饰品一件占一格 通关后由玩家逐格挑选带出 挑战失败则全部清空）
        private void DrawLootBag(DungeonMgr dungeon)
        {
            LootBag bag = dungeon.LootBag;
            showLootBag = GUILayout.Toggle(showLootBag, $" 战利品背包：{bag.Slots.Count}/{LootBag.Capacity}格（点击展开/收起）");
            if (!showLootBag)
                return;

            if (bag.Slots.Count == 0)
            {
                GUILayout.Label("　（还没有拿取任何战利品）");
                return;
            }
            //按格子逐格展示（材料组显示叠加件数与组上限 装备/饰品显示种类）可展开查看详情
            for (int i = 0; i < bag.Slots.Count; ++i)
            {
                LootSlot slot = bag.Slots[i];
                if (slot.IsEquip)
                {
                    //战利品格里装的就是拾到的那一件（不叠加 同款两件各占一格）
                    EquipInstance equip = slot.Equip;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"　格{i + 1}：[{equip.Name}]（{(equip.Kind == E_EquipKind.Trinket ? "饰品" : "装备")}）", GUILayout.Width(200));
                    DrawStoreDetailButton($"loot_{i}");
                    GUILayout.EndHorizontal();
                    DrawStoreEquipDetail($"loot_{i}", equip);
                }
                else
                {
                    TBItemConfig item = TBConfigMgr.Instance.GetItem(slot.ItemId);
                    string stackInfo = Warehouse.IsStackableType(item)
                        ? $" x{slot.Count}（组上限{item.maxStack}）" : "";
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"　格{i + 1}：[{item.name}]{stackInfo}", GUILayout.Width(200));
                    DrawStoreDetailButton($"loot_{i}");
                    GUILayout.EndHorizontal();
                    DrawStoreItemDetail($"loot_{i}", item);
                }
            }
        }

        #endregion

        #region 通用绘制辅助

        //副本内的队伍状态概览（生命法力全程维持 便于观察跨战斗数值）
        private void DrawTeamStatus(DungeonMgr dungeon)
        {
            GUILayout.Label("---- 队伍状态 ----");
            for (int i = 0; i < dungeon.Team.Count; ++i)
            {
                PlayerUnit m = dungeon.Team[i];
                GUILayout.Label($"[{m.Name}] HP {m.CurrentHp}/{m.Attributes.MaxHp}  MP {m.CurrentMp}/{m.Attributes.MaxMp}" +
                                (m.IsAlive ? "" : "（阵亡）"));
            }
        }

        //构建一行单位状态文本（含资源/生命条数/状态/敌方意图）
        private string BuildUnitLine(BattleUnit unit)
        {
            string line = $"[{unit.Name}] " +
                          $"HP {unit.CurrentHp}/{unit.Attributes.MaxHp}";
            //多条生命的单位额外展示正在使用第几条生命
            if (unit.MaxLifeCount > 1)
                line += $"  生命条数 第{unit.CurrentLifeIndex}/{unit.MaxLifeCount}条";
            if (unit is PlayerUnit)
                line += $"  MP {unit.CurrentMp}/{unit.Attributes.MaxMp}  能量 {unit.CurrentEnergy}/{unit.Attributes.MaxEnergy}";
            //待复活：本回合行动已取消且不可被选取 状态全部保留 下回合开始满血复活
            if (unit.IsWaitingRevive)
                return line + $"（失去一条生命 不可选取 下回合以第{unit.CurrentLifeIndex}条生命满血复活）";
            if (!unit.IsAlive)
                return line + "（阵亡）";

            //身上的状态
            if (unit.Statuses.All.Count > 0)
            {
                line += "  状态：";
                for (int i = 0; i < unit.Statuses.All.Count; ++i)
                    line += $"[{unit.Statuses.All[i].Config.name}]";
            }
            //临场强化待发：本回合内释放的下一个技能会吃到强化
            if (unit.HasSkillEmpower)
                line += $"  [强化待发 下个技能伤害{unit.EmpowerDamageMultiplier}倍/能量{unit.EmpowerEnergyCostMultiplier}倍]";
            //敌方单位额外展示本回合意图与回合开始时锁定的作用对象
            if (unit is EnemyUnit enemy && enemy.Intent != null)
            {
                line += $"  意图：[{enemy.Intent.name}]";
                for (int i = 0; i < enemy.IntentTargets.Count; ++i)
                    line += (i == 0 ? " → " : "、") + enemy.IntentTargets[i].Name;
            }
            return line;
        }

        //节点路线摘要（演示版调试用：把池里的房间摊开看 正式版UI只展示节点名与地标图像 池内容对玩家不可见）
        private string NodeSummary(DungeonNodeConfig node)
        {
            if (node.rooms == null || node.rooms.Count == 0)
                return "空池";
            string summary = "";
            for (int i = 0; i < node.rooms.Count; ++i)
            {
                NodeRoomEntry entry = node.rooms[i];
                if (entry == null)
                    continue;
                RoomConfig room = TBConfigMgr.Instance.GetRoom(entry.roomId);
                //权重≤0的条目不会被抽中（包括被事件变化调成0的）标出来方便对账
                string content = entry.weight <= 0f ? "权重0" : RoomSummary(room);
                summary += (summary.Length > 0 ? " / " : "") + (room != null ? $"{room.name}·{content}" : $"{entry.roomId}·缺配置");
            }
            return summary.Length > 0 ? summary : "空池";
        }

        private string RoomSummary(RoomConfig room)
        {
            if (room == null)
                return "缺配置";
            int enemyCount = room.enemyUnitIds != null ? room.enemyUnitIds.Count : 0;
            string summary = enemyCount > 0 ? $"{enemyCount}名敌人" : "";
            if (room.customEventId != 0)
                summary += summary.Length > 0 ? "＋偶遇" : "偶遇";
            //两者都没配：纯场景房间（内容全部由场景里的交互物承载）
            return summary.Length > 0 ? summary : "纯场景";
        }

        #endregion
    }
}

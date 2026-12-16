using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TBGame
{
    /// <summary>正式入口与测试场景共用的 GM 面板；不负责初始化游戏或驱动存档。</summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public class TBCheatView : MonoBehaviour
    {
        //面板是否展开（F1 或右上角按钮开关）
        private bool visible;

        //面板滚动位置
        private Vector2 scrollPos;

        //各功能区的折叠开关
        private bool showSave = true;
        private bool showGold = true;
        private bool showUnlock = true;
        private bool showGrow;
        private bool showSkill;
        private bool showCaps;
        private bool showAddItem;
        private bool showStorage;
        private bool showBattle;
        private bool showQuest;
        private bool showEvent;

        //金币设置输入框的文本
        private string goldInput = "1000";

        //事件区Custom条件上报输入框的文本（业务自定义ID）
        private string customNotifyInput = "90201";

        //技能区当前选中的团队角色序号
        private int skillMemberIndex;

        //上限区当前选中的团队角色序号
        private int capsMemberIndex;

        //技能区已展示过的行动ID（习得表允许同ID多条 去重后只展示一次 每帧复用）
        private HashSet<int> shownActionIds = new HashSet<int>();

        //配置遍历缓存（配置注册后不再变化 首次展开时构建一次 按ID升序展示）
        private List<UnitConfig> playerUnits;
        private List<TBItemConfig> itemConfigs;
        private List<EquipConfig> trinketConfigs;
        private List<EquipConfig> equipConfigs;
        private List<QuestConfig> questConfigs;
        private List<GameEventConfig> eventConfigs;

        public static bool IsAvailable
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || TB_ENABLE_GM
                return true;
#else
                return false;
#endif
            }
        }

        private static TBCheatView instance;
        private static int inputBlockedFrame = -1;
        public static bool BlocksGameInput => instance != null && instance.isActiveAndEnabled
            && (instance.visible || inputBlockedFrame == Time.frameCount);

        private enum CommandKind { World, Battle, Archive, Playback }
        private Action queuedCommand;
        private Action confirmation;
        private string confirmationText;
        private string feedback;
        private string search = "";
        private string itemCountInput = "1";
        private int bagMemberIndex;
        private bool showTravel;
        private bool refreshPending;
        private Image inputBlocker;
        private float GuiScale => Mathf.Clamp(Screen.height / 900f, 0.65f, 1.5f);
        private Rect LauncherRect => new Rect(Screen.width / GuiScale - 120, 10, 110, 30);

        private void Awake()
        {
            if (!IsAvailable || (instance != null && instance != this))
            {
                enabled = false;
                Destroy(this);
                return;
            }
            instance = this;
            inputBlockedFrame = -1;
            var canvasObject = new GameObject("GMInputCanvas", typeof(Canvas), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var blockerObject = new GameObject("GMInputBlocker", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            blockerObject.layer = LayerMask.NameToLayer("UI");
            blockerObject.transform.SetParent(canvasObject.transform, false);
            inputBlocker = blockerObject.GetComponent<Image>();
            UpdateInputBlocker();
        }

        private void OnDisable()
        {
            SaveMgr.Instance.OnGameReplaced -= OnGameReplaced;
            visible = false;
            queuedCommand = null;
            confirmation = null;
            if (inputBlocker != null) inputBlocker.transform.parent.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (!IsAvailable || (instance != null && instance != this)) { enabled = false; return; }
            instance = this;
            SaveMgr.Instance.OnGameReplaced -= OnGameReplaced;
            SaveMgr.Instance.OnGameReplaced += OnGameReplaced;
            if (inputBlocker != null) inputBlocker.transform.parent.gameObject.SetActive(true);
        }

        private void OnDestroy()
        {
            if (instance != this) return;
            SaveMgr.Instance.OnGameReplaced -= OnGameReplaced;
            if (inputBlocker != null) Destroy(inputBlocker.transform.parent.gameObject);
            instance = null;
        }

        private void OnGameReplaced(int slot)
        {
            queuedCommand = null;
            confirmation = null;
            skillMemberIndex = capsMemberIndex = bagMemberIndex = 0;
        }

        private void SetVisible(bool value)
        {
            visible = value;
            inputBlockedFrame = Time.frameCount;
            confirmation = null;
            if (value)
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                UIMgr.Instance.GetPanel<ActionPanel>(p => p.CancelPreCast());
            }
            UpdateInputBlocker();
        }

        private void UpdateInputBlocker()
        {
            RectTransform rect = inputBlocker.rectTransform;
            bool blockAll = visible || inputBlockedFrame == Time.frameCount;
            rect.anchorMin = blockAll ? Vector2.zero : Vector2.one;
            rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.one;
            rect.offsetMin = blockAll ? Vector2.zero : new Vector2(-120, -40) * GuiScale;
            rect.offsetMax = blockAll ? Vector2.zero : new Vector2(-10, -10) * GuiScale;
            inputBlocker.color = visible ? new Color(0, 0, 0, 0.35f) : Color.clear;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F1)) SetVisible(!visible);
            else if (visible && Input.GetKeyDown(KeyCode.Escape)) SetVisible(false);
            UpdateInputBlocker();
            Action command = queuedCommand;
            queuedCommand = null;
            command?.Invoke();
            if (refreshPending && !SceneMgr.Instance.IsLoading)
            {
                refreshPending = false;
                RefreshGameUI();
            }
        }

        private void OnGUI()
        {
            Matrix4x4 matrix = GUI.matrix;
            int depth = GUI.depth;
            bool enabledBefore = GUI.enabled;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * GuiScale);
            GUI.depth = -1000;
            try
            {
                if (!visible)
                {
                    if (GUI.Button(LauncherRect, "GM 工具 (F1)")) SetVisible(true);
                    return;
                }
                float width = Mathf.Min(740, Screen.width / GuiScale - 20);
                GUILayout.BeginArea(new Rect(Screen.width / GuiScale - width - 10, 10,
                    width, Screen.height / GuiScale - 20), GUI.skin.box);
                GUILayout.BeginHorizontal();
                GUILayout.Label("GM 工具 · 修改会进入存档，请使用测试档");
                if (GUILayout.Button("关闭 F1 / Esc", GUILayout.Width(110))) SetVisible(false);
                GUILayout.EndHorizontal();
                GUILayout.Label($"场景：{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}  " +
                    $"副本：{DungeonMgr.Instance.State}  战斗：{BattleMgr.Instance.State}");
                if (!string.IsNullOrEmpty(feedback)) GUILayout.Label(feedback);
                if (confirmation != null)
                {
                    GUILayout.Label("确认操作：" + confirmationText);
                    GUILayout.Label("此操作可能覆盖进度或移除物品，请先保存独立测试档。");
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("确认执行")) { queuedCommand = confirmation; confirmation = null; }
                    if (GUILayout.Button("取消")) confirmation = null;
                    GUILayout.EndHorizontal();
                }
                GUI.enabled = confirmation == null && queuedCommand == null;
                GUILayout.BeginHorizontal();
                GUILayout.Label("筛选 ID / 名称", GUILayout.Width(100));
                search = GUILayout.TextField(search);
                if (GUILayout.Button("清除", GUILayout.Width(50))) search = "";
                if (GUILayout.Button("刷新配置列表", GUILayout.Width(110))) playerUnits = null;
                GUILayout.EndHorizontal();
                scrollPos = GUILayout.BeginScrollView(scrollPos);
                DrawSaveSection();
                if (!SaveMgr.Instance.HasValidGame)
                    GUILayout.Label("请先新建或读取游戏；未开档时不可修改游戏数据。");
                else
                {
                    CanExecute(CommandKind.World, out string reason);
                    if (reason != null) GUILayout.Label(reason);
                    DrawGoldSection();
                    DrawUnlockSection();
                    DrawGrowSection();
                    DrawSkillSection();
                    DrawCapsSection();
                    DrawAddItemSection();
                    DrawStorageSection();
                    DrawTravelSection();
                    DrawBattleSection();
                    DrawQuestSection();
                    DrawEventSection();
                }
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally { GUI.matrix = matrix; GUI.depth = depth; GUI.enabled = enabledBefore; }
        }

        private bool Matches(int id, string name) => string.IsNullOrWhiteSpace(search)
            || id.ToString().Contains(search.Trim())
            || (name != null && name.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);

        private bool CanExecute(CommandKind kind, out string reason)
        {
            SaveMgr save = SaveMgr.Instance;
            reason = null;
            if (SceneMgr.Instance.IsLoading || save.IsRestoring || ScenePresentationMgr.Instance.IsMoving)
                reason = "场景切换中，请稍候。";
            else if (GameActionPanel.IsOpen)
                reason = "请先关闭当前功能操作面板。";
            else if (kind != CommandKind.Archive && (!save.HasValidGame || save.OperationFaulted))
                reason = "没有有效游戏或操作已异常，请重新读档。";
            else if (kind != CommandKind.Playback && (DialogueMgr.Instance.IsPlaying || GameEventMgr.Instance.HasPlayablePending()))
                reason = "演出正在执行；请关闭 GM 继续演出，或在事件区清空待播。";
            else if (kind != CommandKind.Battle && kind != CommandKind.Playback && DungeonMgr.Instance.IsRunning)
                reason = "副本期间仅开放战斗辅助和清空待播，不修改大厅数据或存档。";
            else if (kind == CommandKind.Battle && (!DungeonMgr.Instance.IsRunning
                || BattleMgr.Instance.State != E_BattleState.WaitPlayerAction || BattleMgr.Instance.ActingPlayer == null))
                reason = "战斗辅助仅在等待我方行动时可用。";
            else if ((kind == CommandKind.World || kind == CommandKind.Archive)
                && save.HasOperationSnapshot && !save.OperationFaulted)
                reason = "上一项操作尚未结束，请稍候。";
            return reason == null;
        }

        private void CommandButton(string label, Action action, float width = 0, bool confirm = false,
            CommandKind kind = CommandKind.World)
        {
            bool before = GUI.enabled;
            GUI.enabled = before && CanExecute(kind, out _);
            bool clicked = width > 0 ? GUILayout.Button(label, GUILayout.Width(width)) : GUILayout.Button(label);
            GUI.enabled = before;
            if (!clicked) return;
            Action execute = () => ExecuteCommand(label, action, kind);
            if (confirm) { confirmationText = label; confirmation = execute; }
            else queuedCommand = execute;
        }

        //命令推迟到 Update，避免集合变化或切场景破坏 IMGUI 的 Layout/Repaint 配对。
        private void ExecuteCommand(string label, Action action, CommandKind kind)
        {
            if (!CanExecute(kind, out string reason)) { feedback = reason; return; }
            if (kind != CommandKind.Archive && !DungeonMgr.Instance.IsRunning
                && !SaveMgr.Instance.BeginOperation("GM：" + label))
            {
                feedback = SaveMgr.Instance.LastOpMsg;
                return;
            }
            try
            {
                feedback = "已执行：" + label;
                action();
                refreshPending = true;
            }
            catch (Exception e)
            {
                feedback = "操作失败：" + e.Message;
                SaveMgr.Instance.MarkOperationFault(e);
            }
        }

        private void RefreshGameUI()
        {
            UIMgr ui = UIMgr.Instance;
            ui.GetPanel<BeginPanel>(p => p.ShowMe());
            ui.GetPanel<RightPanel>(p => p.ShowMe());
            if (TeamMgr.Instance.Members.Count == 0) ui.HidePanel<CharacterPanel>();
            else ui.GetPanel<CharacterPanel>(p => p.ShowMe());
            ui.GetPanel<QuestPanel>(p => p.ShowMe());
            ui.GetPanel<LeftPanel>(p => p.ShowMe());
            ui.GetPanel<TitlePanel>(p => p.RefreshTabVisibility());
            ui.GetPanel<ActionPanel>(p => p.RefreshBattleState());
        }

        //功能区标题（点击折叠/展开）
        private bool DrawSection(string title, ref bool expanded)
        {
            if (GUILayout.Button($"{(expanded ? "▼" : "▶")} {title}"))
                expanded = !expanded;
            return expanded;
        }

        #region 存档

        private void DrawSaveSection()
        {
            SaveMgr saveMgr = SaveMgr.Instance;
            if (!DrawSection($"存档（{SaveMgr.SlotCount}槽位）", ref showSave)) return;
            GUILayout.Label("自动保存只写槽0临时档；独立档仅在手动保存时覆盖。");
            CommandButton("新游戏（覆盖临时档，不改独立档）", () =>
            {
                if (saveMgr.NewGame(SaveMgr.AutoSlotIndex)) EnterReplacedGame();
                feedback = saveMgr.LastOpMsg;
            }, confirm: true, kind: CommandKind.Archive);
            for (int i = 0; i < SaveMgr.SlotCount; ++i)
            {
                int slot = i;
                SaveGameData info = saveMgr.GetSlotInfo(slot);
                bool isAuto = slot == SaveMgr.AutoSlotIndex;
                string slotName = isAuto ? "槽0（临时档）" : $"独立档 {slot}";
                GUILayout.Label(info == null ? $"{slotName} <空或不可读取>"
                    : $"{slotName} {info.saveName} {info.saveTime} v{info.version}");
                GUILayout.BeginHorizontal();
                if (!isAuto && saveMgr.HasValidGame)
                    CommandButton("保存到 " + slotName, () =>
                    {
                        saveMgr.Save(slot);
                        feedback = saveMgr.LastOpMsg;
                    }, confirm: true, kind: CommandKind.Archive);
                if (info != null)
                {
                    CommandButton("读取 " + slotName, () =>
                    {
                        if (saveMgr.Load(slot)) EnterReplacedGame();
                        feedback = saveMgr.LastOpMsg;
                    }, confirm: true, kind: CommandKind.Archive);
                    CommandButton("删除 " + slotName, () =>
                    {
                        saveMgr.Delete(slot);
                        feedback = saveMgr.LastOpMsg;
                    }, confirm: true, kind: CommandKind.Archive);
                }
                GUILayout.EndHorizontal();
            }

            //自动存档总开关与各时机分类开关
            GUILayout.Label("-- 自动存档开关 --");
            saveMgr.AutoSaveEnabled = GUILayout.Toggle(saveMgr.AutoSaveEnabled, "总开关", GUILayout.Width(70));
            if (saveMgr.AutoSaveEnabled)
            {
                GUILayout.BeginHorizontal();
                saveMgr.AutoSaveOnTimer = GUILayout.Toggle(saveMgr.AutoSaveOnTimer, "定时", GUILayout.Width(70));
                saveMgr.AutoSaveOnDungeonSuccess = GUILayout.Toggle(saveMgr.AutoSaveOnDungeonSuccess, "通关", GUILayout.Width(70));
                saveMgr.AutoSaveOnDungeonFail = GUILayout.Toggle(saveMgr.AutoSaveOnDungeonFail, "失败", GUILayout.Width(70));
                saveMgr.AutoSaveOnQuestDelivered = GUILayout.Toggle(saveMgr.AutoSaveOnQuestDelivered, "交付", GUILayout.Width(70));
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                saveMgr.AutoSaveOnEventTriggered = GUILayout.Toggle(saveMgr.AutoSaveOnEventTriggered, "事件", GUILayout.Width(70));
                saveMgr.AutoSaveOnExit = GUILayout.Toggle(saveMgr.AutoSaveOnExit, "退出", GUILayout.Width(70));
                GUILayout.Label($"定时间隔 {saveMgr.AutoSaveInterval:F0}秒", GUILayout.Width(100));
                if (GUILayout.Button("-60", GUILayout.Width(40)))
                    saveMgr.AutoSaveInterval = Mathf.Max(30f, saveMgr.AutoSaveInterval - 60f);
                if (GUILayout.Button("+60", GUILayout.Width(40)))
                    saveMgr.AutoSaveInterval += 60f;
                GUILayout.EndHorizontal();
            }

            //最近一次操作反馈（存/读/删的结果）
            if (!string.IsNullOrEmpty(saveMgr.LastOpMsg))
                GUILayout.Label($"    {saveMgr.LastOpMsg}");
        }

        #endregion

        private void EnterReplacedGame()
        {
            if (GetComponent<TBDebugView>() == null) BeginPanel.EnterGame();
        }

        #region 金币

        private void DrawGoldSection()
        {
            if (!DrawSection($"金币（当前 {TeamMgr.Instance.Gold}）", ref showGold)) return;
            TeamMgr team = TeamMgr.Instance;
            GUILayout.BeginHorizontal();
            CommandButton("+100", () => AddGold(100));
            CommandButton("+1000", () => AddGold(1000));
            CommandButton("+10000", () => AddGold(10000));
            CommandButton("-1000", () => team.SpendGold(Mathf.Min(1000, team.Gold)));
            CommandButton("清零", () => team.SpendGold(team.Gold), confirm: true);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("设为：", GUILayout.Width(40));
            goldInput = GUILayout.TextField(goldInput, GUILayout.Width(120));
            CommandButton("设置", () =>
            {
                if (!int.TryParse(goldInput, out int target) || target < 0)
                {
                    feedback = "金币必须是 0 到 2147483647 的整数。";
                    return;
                }
                int delta = target - team.Gold;
                if (delta > 0) AddGold(delta);
                else if (delta < 0) team.SpendGold(-delta);
            }, 60);
            GUILayout.EndHorizontal();
        }

        private void AddGold(int count)
        {
            TeamMgr team = TeamMgr.Instance;
            int actual = Math.Min(count, int.MaxValue - team.Gold);
            team.AddGold(actual);
            feedback = $"增加金币 {actual}，当前 {team.Gold}";
        }

        #endregion

        #region 角色解锁/锁定

        private void DrawUnlockSection()
        {
            if (!DrawSection("角色解锁/锁定", ref showUnlock))
                return;

            //解锁/锁定与装备规则一致：副本挑战期间不可调整团队
            bool inDungeon = DungeonMgr.Instance.IsRunning;
            if (inDungeon)
                GUILayout.Label("（副本挑战期间不能调整团队角色）");

            BuildConfigCaches();
            TeamMgr team = TeamMgr.Instance;
            for (int i = 0; i < playerUnits.Count; ++i)
            {
                UnitConfig unit = playerUnits[i];
                if (!Matches(unit.id, unit.name)) continue;
                bool unlocked = team.GetMemberByUnitId(unit.id) != null;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{unit.id} {unit.name}  {(unlocked ? "已解锁" : "未解锁")}");
                if (unlocked)
                    CommandButton("锁定 " + unit.name, () =>
                        feedback = team.RemoveMember(unit.id) ? "已移除角色；重新解锁会重建养成数据。" : "移除失败。",
                        140, confirm: true);
                else
                    CommandButton("解锁", () => team.AddMember(unit.id), 80);
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("锁定会移除角色养成、背包及身上装备；饰品尽量入库，装备箱保留。");
            CommandButton("一键解锁全部角色", () =>
            {
                for (int i = 0; i < playerUnits.Count; ++i)
                    if (team.GetMemberByUnitId(playerUnits[i].id) == null) team.AddMember(playerUnits[i].id);
            });
        }

        #endregion

        #region 角色养成

        private void DrawGrowSection()
        {
            if (!DrawSection("角色养成（等级/经验/回满/耐久）", ref showGrow))
                return;

            IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
            if (members.Count == 0)
                GUILayout.Label("（团队中还没有角色 请先解锁）");
            for (int i = 0; i < members.Count; ++i)
            {
                PlayerUnit m = members[i];
                UnitLevel level = m.LevelInfo;
                GUILayout.Label($"{m.Name} Lv{level.Level}/{level.MaxLevel} 经验{level.Exp}/{level.ExpToNextLevel} " +
                    $"HP{m.CurrentHp}/{m.Attributes.MaxHp} MP{m.CurrentMp}/{m.Attributes.MaxMp}");

                GUILayout.BeginHorizontal();
                CommandButton("等级+1", () => { level.SetLevel(level.Level + 1); m.CheckLearnByLevel(); });
                CommandButton("满级", () => { level.SetLevel(level.MaxLevel); m.CheckLearnByLevel(); });
                CommandButton("经验+100", () => m.AddExp(100));
                CommandButton("回满", () => RestoreUnit(m));
                CommandButton("耐久回满", () =>
                {
                    for (int e = 0; e < m.Equips.Count; ++e)
                    {
                        EquipInstance equip = m.Equips[e];
                        if (equip.Restore(equip.MaxDurability) > 0) m.RefreshEquipBonuses(equip);
                    }
                });
                GUILayout.EndHorizontal();
            }
        }

        #endregion

        #region 技能招式

        private void DrawSkillSection()
        {
            if (!DrawSection("技能招式（习得/升级）", ref showSkill))
                return;

            IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
            if (members.Count == 0)
            {
                GUILayout.Label("（团队中还没有角色 请先解锁）");
                return;
            }
            if (skillMemberIndex >= members.Count)
                skillMemberIndex = 0;

            //角色选择行（按钮式页签）
            GUILayout.BeginHorizontal();
            for (int i = 0; i < members.Count; ++i)
            {
                if (GUILayout.Toggle(i == skillMemberIndex, members[i].Name, GUI.skin.button) && i != skillMemberIndex)
                    skillMemberIndex = i;
            }
            GUILayout.EndHorizontal();

            PlayerUnit m = members[skillMemberIndex];
            UnitSkillBook book = m.SkillBook;
            IReadOnlyList<ActionLearnEntry> table = book.LearnTable;
            if (table.Count == 0)
            {
                GUILayout.Label("（该角色没有配置专属技能招式表）");
                return;
            }
            GUILayout.Label($"{m.Name} Lv{m.LevelInfo.Level} 的专属技能招式表：");

            //按习得表顺序展示（同ID多条只展示一次）
            shownActionIds.Clear();
            for (int i = 0; i < table.Count; ++i)
            {
                int actionId = table[i].actionId;
                if (!shownActionIds.Add(actionId))
                    continue;
                ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
                if (action == null || !Matches(action.id, action.name))
                    continue;

                bool learned = book.HasLearned(actionId);
                //状态文案：未习得时提示习得等级；已习得且可升级时展示当前/最大等级
                string state = learned
                    ? (action.CanLevelUp ? $"Lv{book.GetLevel(actionId)}/{book.GetMaxLevel(actionId)}" : "已习得")
                    : $"未习得（{table[i].requireLevel}级自动习得）";

                GUILayout.BeginHorizontal();
                GUILayout.Label($"{action.name}（{CategoryName(action.category)}）{state}");
                if (!learned)
                {
                    CommandButton("习得", () => m.LearnSkill(actionId), 60);
                }
                else if (action.CanLevelUp)
                {
                    CommandButton("+1级", () =>
                    {
                        if (book.CanLevelUp(actionId, out string tips)) m.UpgradeSkill(actionId);
                        else feedback = tips;
                    }, 50);
                    CommandButton("满级", () => MaxSkill(m, actionId), 50);
                }
                //临场技能的额外使用次数（GM 无消耗 直接调底层方法 便于测试CD窗口内可释放多次；不限次数的技能不展示）
                //【遗忘功能停用】-1份/清零/恢复按钮已随旧“份数”模型移除 后端注释保留在 PlayerUnit 供回滚
                if (learned && action.category == E_ActionCategory.Skill && action.cdTimes >= 0)
                {
                    int extraTimes = m.GetSkillExtraTimes(actionId);
                    GUILayout.Label($"+{extraTimes}次", GUILayout.Width(40));
                    CommandButton("+1次", () => m.AddSkillExtraTime(actionId), 50);
                }
                GUILayout.EndHorizontal();

                //已习得项的补充信息：当前加成与升下一级的角色等级门槛（有内容才占行）
                if (learned && book.GetLevel(actionId) > 1)
                    GUILayout.Label($"    当前加成：{book.LevelBonusText(actionId)}");
                if (learned && action.CanLevelUp && !book.IsMaxLevel(actionId))
                {
                    int require = book.GetNextRequireUnitLevel(actionId);
                    if (require > 0 && m.LevelInfo.Level < require)
                        GUILayout.Label($"    升下一级需角色达到{require}级（当前{m.LevelInfo.Level}级）");
                }
            }

            GUILayout.BeginHorizontal();
            CommandButton("全部习得", () =>
            {
                for (int i = 0; i < table.Count; ++i) m.LearnSkill(table[i].actionId);
            });
            CommandButton("全部满级", () =>
            {
                for (int i = 0; i < table.Count; ++i)
                {
                    m.LearnSkill(table[i].actionId);
                    MaxSkill(m, table[i].actionId);
                }
            });
            GUILayout.EndHorizontal();
        }

        private void MaxSkill(PlayerUnit member, int actionId)
        {
            UnitSkillBook book = member.SkillBook;
            while (book.CanLevelUp(actionId, out _))
            {
                int before = book.GetLevel(actionId);
                member.UpgradeSkill(actionId);
                if (book.GetLevel(actionId) <= before) break;
            }
            feedback = "技能已升至当前角色等级允许的上限。";
        }

        //行动大类文案
        private string CategoryName(E_ActionCategory category)
        {
            switch (category)
            {
                case E_ActionCategory.Skill: return "技能";
                case E_ActionCategory.Special: return "招式";
                default: return category.ToString();
            }
        }

        #endregion

        #region 携带上限

        //抽取/道具两上限（GM 无消耗增减 下限由 PlayerUnit 的 Raise 接口把关）
        //特殊招式习得即自动携带 无上限 不再列入；
        //正式的花费/门槛升级入口已预留在 PlayerUnit.RaiseXxx 中 本区仅供测试
        private void DrawCapsSection()
        {
            if (!DrawSection("携带上限（抽取/道具）", ref showCaps))
                return;

            IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
            if (members.Count == 0)
            {
                GUILayout.Label("（团队中还没有角色 请先解锁）");
                return;
            }
            if (capsMemberIndex >= members.Count)
                capsMemberIndex = 0;

            //角色选择行（按钮式页签）
            GUILayout.BeginHorizontal();
            for (int i = 0; i < members.Count; ++i)
            {
                if (GUILayout.Toggle(i == capsMemberIndex, members[i].Name, GUI.skin.button) && i != capsMemberIndex)
                    capsMemberIndex = i;
            }
            GUILayout.EndHorizontal();

            PlayerUnit m = members[capsMemberIndex];
            GUILayout.Label($"{m.Name} Lv{m.LevelInfo.Level} 的携带上限：");

            //技能抽取数
            GUILayout.BeginHorizontal();
            GUILayout.Label($"技能抽取数 {m.SkillDrawCount}", GUILayout.Width(130));
            CommandButton("-1", () => feedback = $"技能抽取数：{m.RaiseSkillDrawCount(-1)}", 40);
            CommandButton("+1", () => feedback = $"技能抽取数：{m.RaiseSkillDrawCount(1)}", 40);
            GUILayout.EndHorizontal();

            //特殊招式习得即自动携带（无上限）不再提供增减按钮

            //道具背包容量
            GUILayout.BeginHorizontal();
            GUILayout.Label($"道具背包格 {m.BagCapacity}", GUILayout.Width(130));
            CommandButton("-1", () => feedback = $"背包格数：{m.RaiseBagCapacity(m.BagCapacity > 1 ? -1 : 0)}（至少一格，尾格有物品时不可缩容）", 40);
            CommandButton("+1", () => feedback = $"背包格数：{m.RaiseBagCapacity(1)}", 40);
            GUILayout.EndHorizontal();
        }

        #endregion

        #region 添加物品

        private void DrawAddItemSection()
        {
            if (!DrawSection("添加物品到仓库/装备箱", ref showAddItem))
                return;

            BuildConfigCaches();
            Warehouse warehouse = TeamMgr.Instance.Warehouse;

            GUILayout.BeginHorizontal();
            GUILayout.Label("添加数量（1–999）", GUILayout.Width(140));
            itemCountInput = GUILayout.TextField(itemCountInput, GUILayout.Width(80));
            GUILayout.EndHorizontal();
            IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
            if (members.Count > 0)
            {
                bagMemberIndex = Mathf.Clamp(bagMemberIndex, 0, members.Count - 1);
                GUILayout.BeginHorizontal();
                GUILayout.Label("背包接收角色：" + members[bagMemberIndex].Name);
                if (GUILayout.Button("上一位", GUILayout.Width(65))) bagMemberIndex = (bagMemberIndex + members.Count - 1) % members.Count;
                if (GUILayout.Button("下一位", GUILayout.Width(65))) bagMemberIndex = (bagMemberIndex + 1) % members.Count;
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("-- 道具 → 仓库对应分页 / 角色背包（仅消耗品）--");
            for (int i = 0; i < itemConfigs.Count; ++i)
            {
                TBItemConfig item = itemConfigs[i];
                if (!Matches(item.id, item.name)) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{item.id} {item.name}（{TypeName(item.type)} 持有{warehouse.GetCount(item.id)}）");
                CommandButton("入仓库", () => AddItems(item, null), 70);
                if (item.type == E_TBItemType.Consumable && members.Count > 0)
                {
                    PlayerUnit member = members[bagMemberIndex];
                    CommandButton("入背包", () => AddItems(item, member), 70);
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("-- 饰品 → 仓库（独立实例）--");
            for (int i = 0; i < trinketConfigs.Count; ++i)
            {
                EquipConfig trinket = trinketConfigs[i];
                if (!Matches(trinket.id, trinket.name)) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{trinket.id} {trinket.name}");
                CommandButton("+1", () => feedback = warehouse.AddTrinket(trinket.id)
                    ? "饰品已入库。" : "饰品入库失败，请检查容量和配置。", 40);
                GUILayout.EndHorizontal();
            }
            EquipBox box = TeamMgr.Instance.EquipBox;
            GUILayout.Label("-- 装备 → 装备箱（入其主人的页签）--");
            for (int i = 0; i < equipConfigs.Count; ++i)
            {
                EquipConfig equip = equipConfigs[i];
                if (!Matches(equip.id, equip.name)) continue;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{equip.id} {equip.name}（{OwnerName(equip.ownerUnitId)}专属 Lv{equip.requireLevel}）");
                CommandButton("+1", () =>
                {
                    box.AddTab(equip.ownerUnitId);
                    feedback = box.AddEquip(equip.ownerUnitId, equip.id) ? "装备已入箱。" : "装备入箱失败，请检查容量和配置。";
                }, 40);
                GUILayout.EndHorizontal();
            }
        }

        private void AddItems(TBItemConfig item, PlayerUnit member)
        {
            if (!int.TryParse(itemCountInput, out int count) || count < 1 || count > 999)
            {
                feedback = "添加数量必须是 1 到 999 的整数。";
                return;
            }
            int stored = 0;
            if (member == null) stored = TeamMgr.Instance.Warehouse.AddItem(item.id, count);
            else
            {
                while (stored < count && member.Bag.AddItem(item.id)) ++stored;
                if (stored > 0) GameEventMgr.Instance.Notify(E_GameEventTriggerType.ObtainItem, item.id, amount: stored);
            }
            feedback = $"{item.name}：实际添加 {stored}/{count} 件" + (stored < count ? "（容量不足）" : "");
        }

        //道具类型文案
        private string TypeName(E_TBItemType type)
        {
            switch (type)
            {
                case E_TBItemType.Material: return "材料";
                case E_TBItemType.Valuable: return "贵重品";
                default: return "消耗品";
            }
        }

        //装备主人的角色名（配置缺失时回退为ID）
        private string OwnerName(int unitId)
        {
            return TBConfigMgr.Instance.AllUnits.TryGetValue(unitId, out UnitConfig unit) ? unit.name : unitId.ToString();
        }

        #endregion

        #region 容量与清理

        private void DrawStorageSection()
        {
            if (!DrawSection("仓库/装备箱容量", ref showStorage))
                return;

            Warehouse warehouse = TeamMgr.Instance.Warehouse;
            EquipBox box = TeamMgr.Instance.EquipBox;
            foreach (E_TBItemType type in Enum.GetValues(typeof(E_TBItemType)))
                CommandButton($"{TypeName(type)}页+{Warehouse.ExpandStep}（{warehouse.GetUsedSlots(type)}/{warehouse.GetCapacity(type)}）",
                    () => warehouse.ExpandCapacity(type));
            CommandButton($"饰品页+{Warehouse.ExpandStep}（{warehouse.TrinketUsedSlots}/{warehouse.TrinketCapacity}）",
                () => warehouse.ExpandTrinketCapacity());
            for (int i = 0; i < box.TabUnitIds.Count; ++i)
            {
                int unitId = box.TabUnitIds[i];
                CommandButton($"{OwnerName(unitId)}页签+{EquipBox.ExpandStep}（{box.GetUsedSlots(unitId)}/{box.GetCapacity(unitId)}）",
                    () => box.ExpandCapacity(unitId));
            }
            CommandButton("清空仓库（含道具/饰品/金币）", () => warehouse.Clear(), confirm: true);
        }

        #endregion

        private void DrawTravelSection()
        {
            if (!DrawSection("地点 / 副本（遵循开放条件与正式派遣名单）", ref showTravel)) return;
            if (GetComponent<TBDebugView>() != null)
            {
                GUILayout.Label("独立测试场景请使用左侧调试流程；正式地点跳转需从 Init 启动。");
                return;
            }
            CommandButton("返回大厅", () => TravelResult(SceneTravel.ReturnToMap()));
            foreach (FunctionalAreaConfig area in TBConfigMgr.Instance.AllFunctionalAreas.Values)
            {
                if (!Matches(area.id, area.name)) continue;
                bool open = FunctionalAreaMgr.Instance.IsOpen(area.id);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{area.id} {area.name} [{(open ? "开放" : "未开放")}]" );
                if (open) CommandButton("进入地点", () => TravelResult(SceneTravel.EnterFunctionalArea(area.id)), 90);
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("派遣成员请在正式角色面板设置；未开放内容可在事件区测试解锁。");
            foreach (DungeonConfig dungeon in TBConfigMgr.Instance.AllDungeons.Values)
            {
                if (!Matches(dungeon.id, dungeon.name)) continue;
                bool open = DungeonMgr.Instance.IsDungeonOpen(dungeon.id);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{dungeon.id} {dungeon.name} [{(open ? "开放" : "未开放")}]" );
                if (open) CommandButton("进入副本", () => TravelResult(SceneTravel.EnterDungeon(dungeon.id)), 90);
                GUILayout.EndHorizontal();
            }
        }

        private void TravelResult(bool success)
        {
            feedback = success ? "已提交场景转移。" : "转移失败，请检查派遣名单、开放条件、场景配置和存储容量。";
            if (success) SetVisible(false);
        }

        private static void RestoreUnit(PlayerUnit unit)
        {
            unit.ReviveWithOneHp();
            unit.Heal(unit.Attributes.MaxHp);
            unit.RestoreMana(unit.Attributes.MaxMp);
            unit.RestoreEnergy(unit.Attributes.MaxEnergy);
        }

        #region 战斗

        private void DrawBattleSection()
        {
            if (!DrawSection("战斗（仅副本战斗中可用）", ref showBattle))
                return;

            BattleMgr battle = BattleMgr.Instance;
            if (!CanExecute(CommandKind.Battle, out string reason)) GUILayout.Label(reason);
            CommandButton("全队回满（生命/法力/能量）", () =>
            {
                foreach (PlayerUnit player in battle.Field.PlayerUnits) RestoreUnit(player);
            }, kind: CommandKind.Battle);
            CommandButton("当前行动单位能量回满", () =>
                battle.ActingPlayer.RestoreEnergy(battle.ActingPlayer.Attributes.MaxEnergy), kind: CommandKind.Battle);
            GUILayout.Label("多生命条敌人只扣当前一条；此操作会结束我方当前行动。");
            CommandButton("打空敌方当前生命条", () =>
            {
                UIMgr.Instance.GetPanel<ActionPanel>(p => p.CancelPreCast());
                foreach (EnemyUnit enemy in battle.Field.EnemyUnits)
                    if (enemy.IsAlive) enemy.TakeDamage(enemy.CurrentHp, true);
                battle.EndPlayerTurn();
            }, confirm: true, kind: CommandKind.Battle);
        }

        #endregion

        #region 任务

        private void DrawQuestSection()
        {
            if (!DrawSection($"任务（进行中 {QuestMgr.Instance.ActiveQuests.Count}）", ref showQuest))
                return;

            BuildConfigCaches();
            QuestMgr questMgr = QuestMgr.Instance;
            for (int i = 0; i < questConfigs.Count; ++i)
            {
                QuestConfig config = questConfigs[i];
                if (!Matches(config.id, config.name)) continue;
                E_QuestState state = questMgr.GetState(config.id);

                GUILayout.BeginHorizontal();
                GUILayout.Label($"{config.id} {config.name}（{QuestTypeName(config.type)}{(config.autoAccept ? " 自动" : "")}）[{QuestStateName(state)}]");
                switch (state)
                {
                    case E_QuestState.Acceptable:
                        CommandButton("接取", () => feedback = questMgr.Accept(config.id) != null ? "已接取任务。" : "任务接取失败。", 60);
                        break;
                    case E_QuestState.InProgress:
                        CommandButton("补满进度", () => ForceCompleteGoals(FindActiveQuest(config.id)), 70);
                        CommandButton("放弃", () => questMgr.Abandon(config.id), 50, confirm: true);
                        break;
                    case E_QuestState.Completed:
                        CommandButton("交付", () => feedback = questMgr.Deliver(config.id) ? "已交付任务。" : "交付失败，请检查仓库目标物品。", 60);
                        CommandButton("放弃", () => questMgr.Abandon(config.id), 50, confirm: true);
                        break;
                }
                GUILayout.EndHorizontal();

                //锁定中的任务展示解锁前置（缺什么一目了然 事件前置可去事件区强制触发）
                if (state == E_QuestState.Locked)
                {
                    if (config.preQuestIds.Count > 0)
                        GUILayout.Label($"    前置任务：{string.Join("、", config.preQuestIds)}");
                    if (config.preEventIds.Count > 0)
                        GUILayout.Label($"    前置事件：{string.Join("、", config.preEventIds)}（可在事件区强制触发）");
                }

                //进行中/已达成的任务逐条展示目标进度
                QuestInstance quest = FindActiveQuest(config.id);
                if (quest != null)
                {
                    for (int g = 0; g < config.goals.Count; ++g)
                        GUILayout.Label($"    {quest.GoalDesc(g)}");
                }
            }
        }

        //在进行中列表里查找任务实例（未接取返回null）
        private QuestInstance FindActiveQuest(int questId)
        {
            IReadOnlyList<QuestInstance> quests = QuestMgr.Instance.ActiveQuests;
            for (int i = 0; i < quests.Count; ++i)
                if (quests[i].Config.id == questId)
                    return quests[i];
            return null;
        }

        //把一个进行中任务的所有目标补到达成：
        //  累计类（击杀/通关/Custom）→ 按缺口走正常上报入口补足
        //  收集类 → 直接把缺的道具补进仓库（实时统计自然达成 交付时照常收走）
        //  练级类 → 无法代打 请去养成区提角色等级
        private void ForceCompleteGoals(QuestInstance quest)
        {
            if (quest == null)
                return;
            feedback = "已按正常规则补充累计目标；收集目标受仓库容量限制，等级目标请到养成区提升。";
            List<QuestGoal> goals = quest.Config.goals;
            for (int i = 0; i < goals.Count; ++i)
            {
                QuestGoal goal = goals[i];
                int missing = goal.count - quest.GetProgress(i);
                if (missing <= 0)
                    continue;
                switch (goal.goalType)
                {
                    case E_QuestGoalType.CollectItem:
                        TeamMgr.Instance.Warehouse.AddItem(goal.targetId, missing);
                        break;
                    case E_QuestGoalType.ReachLevel:
                        Debug.Log($"[修改器] 任务[{quest.Config.name}]的练级目标无法直接补满 请到角色养成区提升等级");
                        break;
                    default:
                        QuestMgr.Instance.Notify(goal.goalType, goal.targetId, missing);
                        break;
                }
            }
        }

        //任务大类文案
        private string QuestTypeName(E_QuestType type)
        {
            switch (type)
            {
                case E_QuestType.Main: return "主线";
                case E_QuestType.Side: return "支线";
                case E_QuestType.Daily: return "日常";
                default: return type.ToString();
            }
        }

        //任务状态文案
        private string QuestStateName(E_QuestState state)
        {
            switch (state)
            {
                case E_QuestState.Locked: return "锁定";
                case E_QuestState.Acceptable: return "可接取";
                case E_QuestState.InProgress: return "进行中";
                case E_QuestState.Completed: return "待交付";
                case E_QuestState.Delivered: return "已交付";
                default: return state.ToString();
            }
        }

        #endregion

        #region 游戏事件

        private void DrawEventSection()
        {
            GameEventMgr eventMgr = GameEventMgr.Instance;
            //待播分两条队列展示：即时队列随时会演（副本中也演） 大厅队列要等回大厅
            if (!DrawSection($"游戏事件（待播 {eventMgr.PendingCount}：即时 {eventMgr.ImmediatePendingCount}）", ref showEvent))
                return;

            BuildConfigCaches();

            //事件列表：触发状态 + 强制触发/重播（演出仍在大厅正常消费待播队列）
            for (int i = 0; i < eventConfigs.Count; ++i)
            {
                GameEventConfig config = eventConfigs[i];
                if (!Matches(config.id, config.name)) continue;
                bool triggered = eventMgr.IsTriggered(config.id);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"{config.id} {config.name}[{(triggered ? "已触发" : "未触发")}]");
                CommandButton(triggered ? "再次触发" : "触发", () => eventMgr.ForceTrigger(config.id), 80, confirm: true);
                GUILayout.EndHorizontal();
                GUILayout.Label($"    条件：{EventConditionDesc(config)}{(config.once ? "" : "（可重复）")}");
                GUILayout.Label($"    变化：{EventChangeDesc(config)}");
            }

            //手动上报Custom业务条件（模拟偶遇房间/商店页签等交互节点 命中谁触发谁）
            GUILayout.BeginHorizontal();
            GUILayout.Label("Custom条件ID：", GUILayout.Width(90));
            customNotifyInput = GUILayout.TextField(customNotifyInput, GUILayout.Width(100));
            CommandButton("上报", () =>
            {
                if (int.TryParse(customNotifyInput, out int customId) && customId > 0)
                    eventMgr.Notify(E_GameEventTriggerType.Custom, customId);
                else feedback = "业务条件 ID 必须是正整数。";
            }, 60);
            GUILayout.EndHorizontal();
            GUILayout.Label("再次触发会重新执行事件变化（可能再次发奖），不只是重播演出。");

            //事实计数表一览（条件树的唯一求值依据：每条上报按 类型×主对象×副对象 累计）
            List<EventFactRecord> factList = eventMgr.CollectFacts();
            GUILayout.Label($"-- 事实计数（{factList.Count}条）--");
            for (int i = 0; i < factList.Count; ++i)
            {
                EventFactRecord fact = factList[i];
                GUILayout.Label($"    {fact.reportType} 主{fact.targetId} 副{fact.subTargetId} ×{fact.count}");
            }

            GUILayout.BeginHorizontal();
            CommandButton("清空待播队列（跳过演出，不上报播完）", () =>
            {
                DialogueMgr.Instance.AbortPlayback();
                eventMgr.ClearPendingScripts();
            }, confirm: true, kind: CommandKind.Playback);
            CommandButton("清空事件记录（不撤销已发奖励和世界变化）", () =>
            {
                DialogueMgr.Instance.AbortPlayback();
                eventMgr.Clear();
            }, confirm: true);
            GUILayout.EndHorizontal();
        }

        //事件条件树文案（递归展开 单条件/任一满足/全部满足 三种模式可嵌套叠加）
        private string EventConditionDesc(GameEventConfig config)
        {
            EventConditionNode root = config.Root;
            return root == null ? "无（只能GM强制触发）" : NodeDesc(config, root, 0);
        }

        //递归展开一个节点（depth 仅用于防御配置成环时的无限递归）
        private string NodeDesc(GameEventConfig config, EventConditionNode node, int depth)
        {
            if (node == null || depth > 8)
                return "?";
            if (node.nodeType == E_EventConditionNodeType.Leaf)
                return LeafDesc(node);

            string join = node.nodeType == E_EventConditionNodeType.AnyOf ? " 或 " : " 且 ";
            string body = "";
            for (int i = 0; node.childIndices != null && i < node.childIndices.Count; ++i)
            {
                int index = node.childIndices[i];
                EventConditionNode child = index >= 0 && index < config.conditions.Count ? config.conditions[index] : null;
                body += (i == 0 ? "" : join) + NodeDesc(config, child, depth + 1);
            }
            return $"（{body}）";
        }

        //叶子节点文案（0表示该维度任意 门槛>1 时补上累计次数）
        private string LeafDesc(EventConditionNode node)
        {
            string target = node.targetId == 0 ? "任意" : node.targetId.ToString();
            string sub = node.subTargetId == 0 ? "任意" : node.subTargetId.ToString();
            string desc;
            switch (node.reportType)
            {
                case E_GameEventTriggerType.QuestCompleted:
                    desc = $"达成任务{target}";
                    break;
                case E_GameEventTriggerType.QuestDelivered:
                    desc = $"交付任务{target}";
                    break;
                case E_GameEventTriggerType.Custom:
                    desc = $"业务条件{target}";
                    break;
                case E_GameEventTriggerType.EventPlayed:
                    desc = $"播完事件{target}的演出";
                    break;
                case E_GameEventTriggerType.ObtainItem:
                    desc = $"获得道具{target}";
                    break;
                case E_GameEventTriggerType.EnemyDefeated:
                    desc = $"击败单位{target}";
                    break;
                case E_GameEventTriggerType.DungeonCleared:
                    desc = $"通关副本{target}";
                    break;
                case E_GameEventTriggerType.GoldGained:
                    desc = "获得金币";
                    break;
                default:
                    //其余上报类型统一回退到枚举名+三元组 新增上报类型无需同步改本面板
                    desc = $"{node.reportType}[主{target} 副{sub}]";
                    break;
            }
            return node.count > 1 ? $"{desc}累计{node.count}" : desc;
        }

        //事件变化列表文案（没配 PlayScript 的就是纯标记事件 不演出）
        private string EventChangeDesc(GameEventConfig config)
        {
            if (config.changes == null || config.changes.Count == 0)
                return "无";
            string body = "";
            for (int i = 0; i < config.changes.Count; ++i)
            {
                EventChangeConfig change = config.changes[i];
                if (change == null)
                    continue;
                body += (body.Length == 0 ? "" : " → ") + $"{change.type}[{change.targetId}]";
            }
            return body;
        }

        #endregion

        #region 配置遍历缓存

        //配置资产覆盖注册完成后再缓存，避免展示被替换的演示配置。
        private void BuildConfigCaches()
        {
            if (playerUnits != null)
                return;

            TBConfigMgr cfg = TBConfigMgr.Instance;
            playerUnits = new List<UnitConfig>();
            foreach (UnitConfig unit in cfg.AllUnits.Values)
            {
                if (unit.camp == E_Camp.Player)
                    playerUnits.Add(unit);
            }
            playerUnits.Sort((a, b) => a.id.CompareTo(b.id));

            //金币是通用货币不占仓库格 不列入可添加道具（数量修改走金币区）
            itemConfigs = new List<TBItemConfig>();
            foreach (TBItemConfig item in cfg.AllItems.Values)
            {
                if (item.id != TeamMgr.GoldItemId)
                    itemConfigs.Add(item);
            }
            itemConfigs.Sort((a, b) => a.id.CompareTo(b.id));

            trinketConfigs = new List<EquipConfig>();
            equipConfigs = new List<EquipConfig>();
            foreach (EquipConfig equip in cfg.AllEquips.Values)
            {
                if (equip.kind == E_EquipKind.Trinket)
                    trinketConfigs.Add(equip);
                else
                    equipConfigs.Add(equip);
            }
            trinketConfigs.Sort((a, b) => a.id.CompareTo(b.id));
            equipConfigs.Sort((a, b) => a.id.CompareTo(b.id));

            questConfigs = new List<QuestConfig>();
            foreach (QuestConfig quest in cfg.AllQuests.Values)
                questConfigs.Add(quest);
            questConfigs.Sort((a, b) => a.id.CompareTo(b.id));

            eventConfigs = new List<GameEventConfig>();
            foreach (GameEventConfig gameEvent in cfg.AllGameEvents.Values)
                eventConfigs.Add(gameEvent);
            eventConfigs.Sort((a, b) => a.id.CompareTo(b.id));
        }

        #endregion
    }
}

using System.Collections.Generic;
using TMPro;
using TBGame;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 行动面板（进入副本场景后打开）
/// 房间描述已迁移到 TitlePanel 的 locationShowPoint（副本名/关数/回合数 见 TitlePanel.RefreshTabVisibility）；
/// teamHudPoint/enemyHudPoint下直接动态创建单位HUD条目（不再按人数放到 oneunit/twounit/threeunit 子分组下）；
/// act（临场技能）/skill（特殊招式）/item（道具）三个页签在actionPoint动态创建行动条目（三种行动共用actionItemPrefab），
/// nextTurn选中即结束当前角色行动；
/// teamShowPoint/enemyShowPoint用于存放双方出招时的特写图（后续补充演出逻辑）；
/// fightContent为行动选择区域：选中行动后进入预释放状态并关闭该区域（由场景单位点击释放）；
/// back为回退按钮（字段指向按钮所在父容器）：预释放期间显示 点击取消预释放回到行动重选 面板展开选择行动时隐藏；
/// enemyAction为敌方待释放行动名展示（默认隐藏 敌方单位进入待释放状态时激活 见 BattleMgr.OnEnemyPreCast）；
/// 敌方意图提示已迁移到 TipPanel（常驻且位于所有面板之上 本面板每帧按意图驱动其 ShowIntentionTip/HideIntentionTip）；
/// settleUpContent为副本通关结算子面板（默认隐藏 通关结算时弹出）：Content下依次动态创建
/// 成员信息文字 → 逐人一条LevelupItemPrefab（等级/经验/新习得技能）→ 收获材料文字 → 逐条TipItemPrefab（带出物品名与数量）；
/// transparencyBackground为非完全透明的挡板：结算弹出后点击界面任意一处带出剩余战利品并退出副本回大厅
/// </summary>
public class ActionPanel : BasePanel
{
    public Image transparencyBackground;
    public Transform teamHudPoint;
    public Transform enemyHudPoint;
    public Transform actionPoint;
    public GameObject actionItemPrefab;
    public GameObject teamHudItemPrefab;
    public GameObject enemyHudItemPrefab;
    public Toggle act;
    public Toggle skill;
    public Toggle item;
    public Toggle nextTurn;
    public  Transform  back;
    public Transform teamShowPoint;
    public Transform enemyShowPoint;
    public GameObject showPicturePrefab;

    public GameObject fightContent;
    public GameObject settleUpContent;
    public GameObject LevelupItemPrefab;
    public GameObject TipItemPrefab;

    public GameObject enemyAction;

    /// <summary>预释放的行动来源（临场技能/特殊招式/随身道具）</summary>
    public enum E_PendingKind { DrawnSkill, SpecialAction, BagItem }

    /// <summary>当前是否处于预释放状态（场景交互侧据此把敌我单位变为可交互）</summary>
    public static bool IsPreCasting { get; private set; }

    /// <summary>预释放行动的作用对象类型（场景交互侧据此决定哪些单位可被点击）</summary>
    public static E_TargetType PreCastTargetType { get; private set; }

    /// <summary>进入/退出预释放时广播（参数：是否进入预释放）</summary>
    public static event System.Action<bool> OnPreCastChanged;

    private E_PendingKind pendingKind;
    private int pendingIndex;
    private ActionConfig pendingConfig;

    //我方/敌方HUD条目（实例 + 组件 + 对应单位 + 状态条目实例缓存）
    private class TeamHudEntry
    {
        public TeamHudItem hud;
        public PlayerUnit unit;
        public List<GameObject> effects = new List<GameObject>();
        public int effectCount = -1;
    }

    private class EnemyHudEntry
    {
        public EnemyHudItem hud;
        public EnemyUnit unit;
        public List<GameObject> effects = new List<GameObject>();
        public int effectCount = -1;
    }

    private readonly List<TeamHudEntry> teamHuds = new List<TeamHudEntry>();
    private readonly List<EnemyHudEntry> enemyHuds = new List<EnemyHudEntry>();

    //三个行动页签互斥切换时的程序赋值守卫（避免SetIsNowWithoutNotify不可用时的递归）
    private bool toggleGuard;
    private bool subscribed;
    private bool settling;

    //行动条目/状态图标悬停提示的延迟协程（条目重建时停止 见 ClearActionList/RefreshEffects）
    private Coroutine actionHoverRoutine;
    private Coroutine effectHoverRoutine;

    //结算面板弹出时刻（unscaledTime 用于点击保护期：同一次点击穿透到挡板时忽略 防快速跳过）
    private float settleShownAt;
    private const float SettleClickGuardSeconds = 0.5f;

    //settleUpContent下的结算条目父位置（首次使用时查找Content子对象）
    private Transform settleContentRoot;

    //预释放状态：选中单体行动后暂存待释放的行动与来源 等待场景单位点击确认目标后释放

    protected override void Awake()
    {
        base.Awake();

        act.onValueChanged.AddListener((on) => { if (on) OnCategoryToggled(); });
        skill.onValueChanged.AddListener((on) => { if (on) OnCategoryToggled(); });
        item.onValueChanged.AddListener((on) => { if (on) OnCategoryToggled(); });
        //nextTurn选中即结束当前我方单位的行动（预释放中的行动一并取消）
        nextTurn.onValueChanged.AddListener((on) =>
        {
            if (!on || toggleGuard || !SceneInputGate.CanOperateUI || BattleMgr.Instance.ActingPlayer == null)
                return;
            CancelPreCast();
            ClearActionList();
            toggleGuard = true;
            act.isOn = true;
            toggleGuard = false;
            BattleMgr.Instance.EndPlayerTurn();
        });

        //back字段指向回退按钮所在的父容器 点击回调绑到容器下的Button上（与RightPanel同一范式）
        Button backBtn = back != null ? back.GetComponentInChildren<Button>(true) : null;
        if (backBtn != null)
            backBtn.onClick.AddListener(CancelPreCast);
        else
            Debug.LogWarning("[行动面板] back 下找不到Button控件");
        //回退按钮默认隐藏（面板展开选择行动时不显示 进入预释放后才激活 见 ExitPreCast）
        SetVisible(back, false);

        //结算挡板：结算弹出后点击界面任意一处退出副本回大厅
        if (transparencyBackground != null)
            UIItemUtil.AddClick(transparencyBackground.gameObject, OnSettleBackgroundClick);
    }

    public override void ShowMe()
    {
        if (subscribed) { RefreshBattleState(); return; }
        subscribed = true;
        BattleMgr.Instance.OnRoundStarted += OnRoundStarted;
        BattleMgr.Instance.OnPlayerTurnStarted += OnPlayerTurnStarted;
        BattleMgr.Instance.OnEnemyPreCast += OnEnemyPreCast;
        BattleMgr.Instance.OnEnemyActed += OnEnemyActed;
        BattleMgr.Instance.OnBattleEnded += OnBattleEnded;
        DungeonMgr.Instance.OnDungeonSettled += OnDungeonSettled;
        DungeonMgr.Instance.OnDungeonEnded += OnDungeonEnded;

        CancelPreCast();
        HideEnemyAction();
        if (settleUpContent != null)
            settleUpContent.SetActive(false);
        if (transparencyBackground != null)
            transparencyBackground.enabled = false;
        //面板复用兜底：确保行动选择区与回退按钮回到初始态（上次预释放可能遗留失活状态）
        RefreshFightContentVisibility();
        SetVisible(back, false);

        RefreshBattleState();
    }

    public void RefreshBattleState()
    {
        BuildHuds();
        ClearActionList();
        if (BattleMgr.Instance.ActingPlayer != null) OnPlayerTurnStarted(BattleMgr.Instance.ActingPlayer);
        if (DungeonMgr.Instance.State == E_DungeonState.WaitLootTakeOut) OnDungeonSettled();
    }

    private void OnDestroy() { HideMe(); }

    public override void HideMe()
    {
        if (!subscribed) return;
        subscribed = false;
        BattleMgr.Instance.OnRoundStarted -= OnRoundStarted;
        BattleMgr.Instance.OnPlayerTurnStarted -= OnPlayerTurnStarted;
        BattleMgr.Instance.OnEnemyPreCast -= OnEnemyPreCast;
        BattleMgr.Instance.OnEnemyActed -= OnEnemyActed;
        BattleMgr.Instance.OnBattleEnded -= OnBattleEnded;
        DungeonMgr.Instance.OnDungeonSettled -= OnDungeonSettled;
        DungeonMgr.Instance.OnDungeonEnded -= OnDungeonEnded;

        CancelPreCast();
        //兜底复位：CancelPreCast 在 IsPreCasting=false 时跳过 ExitPreCast，
        //fightContent 可能遗留 SetActive(false)；此处按战斗状态恢复，确保下次复用时行动区状态正确
        RefreshFightContentVisibility();
        SetVisible(back, false);
        HideEnemyAction();
        if (TipPanel.Instance != null)
            TipPanel.Instance.HideIntentionTip();
        TipPanel.HoverHide(ref actionHoverRoutine, this);
        TipPanel.HoverHide(ref effectHoverRoutine, this);
        ClearActionList();
        ClearHuds();
    }

    //行动选择区（fightContent）显隐：只在我方单位行动且未预释放时显示
    //敌方行动回合（Running）与其余状态（未进战斗/战斗结束/结算）一律隐藏
    private void RefreshFightContentVisibility()
    {
        if (fightContent == null)
            return;
        E_BattleState state = BattleMgr.Instance.State;
        bool visible = state == E_BattleState.WaitPlayerAction
            && BattleMgr.Instance.ActingPlayer != null && !IsPreCasting;
        if (fightContent.activeSelf != visible)
            fightContent.SetActive(visible);
    }

    private void Update()
    {
        for (int i = 0; i < teamHuds.Count; ++i)
            RefreshTeamHud(teamHuds[i]);
        for (int i = 0; i < enemyHuds.Count; ++i)
            RefreshEnemyHud(enemyHuds[i]);
        RefreshIntentionTip();
        //战斗状态每帧只变一次成本 这里每帧按状态同步行动选择区显隐（内部有 activeSelf 守卫 开销可忽略）
        RefreshFightContentVisibility();
    }

    private void OnRoundStarted(int round)
    {
    }

    #region 单位HUD

    //搭建双方HUD：直接在各自的Point下逐人创建条目（不再按人数放到 oneunit/twounit/threeunit 子分组下）
    private void BuildHuds()
    {
        ClearHuds();
        BattleField field = BattleMgr.Instance.Field;
        if (field == null)
            return;

        List<PlayerUnit> team = field.PlayerUnits;
        for (int i = 0; i < team.Count; ++i)
        {
            if (teamHudPoint == null || teamHudItemPrefab == null)
                break;
            GameObject obj = Instantiate(teamHudItemPrefab, teamHudPoint);
            teamHuds.Add(new TeamHudEntry
            {
                hud = obj.GetComponent<TeamHudItem>(),
                unit = team[i],
            });
        }

        List<EnemyUnit> enemies = field.EnemyUnits;
        for (int i = 0; i < enemies.Count; ++i)
        {
            if (enemyHudPoint == null || enemyHudItemPrefab == null)
                break;
            GameObject obj = Instantiate(enemyHudItemPrefab, enemyHudPoint);
            enemyHuds.Add(new EnemyHudEntry
            {
                hud = obj.GetComponent<EnemyHudItem>(),
                unit = enemies[i],
            });
        }
    }

    //每帧刷新我方HUD：生命/法力/能量滑动条与文字、等级名称、状态条目
    private void RefreshTeamHud(TeamHudEntry entry)
    {
        if (entry == null || entry.hud == null || entry.unit == null)
            return;
        BattleUnit unit = entry.unit;
        TeamHudItem hud = entry.hud;

        SetSlider(hud.hpSlider, unit.CurrentHp, unit.Attributes.MaxHp);
        SetText(hud.hpText, $"{unit.CurrentHp}/{unit.Attributes.MaxHp}");
        SetSlider(hud.mpSlider, unit.CurrentMp, unit.Attributes.MaxMp);
        SetText(hud.mpText, $"{unit.CurrentMp}/{unit.Attributes.MaxMp}");
        SetSlider(hud.epSlider, unit.CurrentEnergy, unit.Attributes.MaxEnergy);
        SetText(hud.epText, $"{unit.CurrentEnergy}/{unit.Attributes.MaxEnergy}");
        SetText(hud.nameText, $"LV:{entry.unit.LevelInfo.Level} {unit.Name}");

        RefreshEffects(hud.effectTransform, hud.effectItemPrefab, unit, entry.effects, ref entry.effectCount);
    }

    //每帧刷新敌方HUD：当前生命滑动条、剩余生命条数、名称与状态条目
    private void RefreshEnemyHud(EnemyHudEntry entry)
    {
        if (entry == null || entry.hud == null || entry.unit == null)
            return;
        BattleUnit unit = entry.unit;
        EnemyHudItem hud = entry.hud;

        SetSlider(hud.hpSlider, unit.CurrentHp, unit.Attributes.MaxHp);
        SetText(hud.hpText, $"{unit.CurrentHp}/{unit.Attributes.MaxHp}");
        SetSlider(hud.hpsSlider, unit.RemainLifeCount, unit.MaxLifeCount);
        SetText(hud.hpsText, $"{unit.RemainLifeCount}/{unit.MaxLifeCount}");
        SetText(hud.nameText, unit.Name);

        RefreshEffects(hud.effectTransform, hud.effectItemPrefab, unit, entry.effects, ref entry.effectCount);
    }

    //每帧驱动敌方意图提示（展示已迁移到常驻的 TipPanel 这里只负责按意图状态开关与定位）：
    //找到意图单位在场景中的交互物表现体（按 BoundUnit 匹配）后交给 TipPanel 跟随展示；
    //单位表现体尚未绑定/意图已清空时收起提示
    private void RefreshIntentionTip()
    {
        if (TipPanel.Instance == null)
            return;
        EnemyUnit intended = null;
        for (int i = 0; i < enemyHuds.Count; ++i)
        {
            EnemyUnit unit = enemyHuds[i].unit;
            if (unit != null && unit.IsAlive && unit.Intent != null)
            {
                intended = unit;
                break;
            }
        }
        if (intended == null)
        {
            TipPanel.Instance.HideIntentionTip();
            return;
        }
        Transform world = FindUnitWorldTransform(intended);
        if (world == null)
        {
            TipPanel.Instance.HideIntentionTip();
            return;
        }
        TipPanel.Instance.ShowIntentionTip(world, intended.Intent.name, $"Icon/{intended.Intent.id}");
    }

    //在场景存活交互物中找到绑定了指定战斗单位的那一个（单位表现体生成侧未绑定时返回null）
    private static Transform FindUnitWorldTransform(BattleUnit unit)
    {
        IReadOnlyList<InteractiveObj> live = InteractiveObjMgr.Instance.LiveObjs;
        for (int i = 0; i < live.Count; ++i)
        {
            UnitInteractiveObj unitObj = live[i] as UnitInteractiveObj;
            if (unitObj != null && unitObj.BoundUnit == unit)
                return unitObj.transform;
        }
        return null;
    }

    //状态条目同步：数量变化时重建条目（创建时挂悬停显示状态详情），其余每帧都刷新图标与剩余回合（同数量换状态、回合递减也更新）
    private void RefreshEffects(Transform root, GameObject effectPrefab, BattleUnit unit,
        List<GameObject> items, ref int cachedCount)
    {
        if (root == null || effectPrefab == null)
            return;
        IReadOnlyList<StatusInstance> statuses = unit.Statuses.All;
        if (statuses.Count != cachedCount)
        {
            cachedCount = statuses.Count;
            TipPanel.HoverHide(ref effectHoverRoutine, this);
            for (int i = items.Count - 1; i >= 0; --i)
                if (items[i] != null)
                    Object.Destroy(items[i]);
            items.Clear();
            for (int i = 0; i < statuses.Count; ++i)
            {
                GameObject item = Object.Instantiate(effectPrefab, root);
                items.Add(item);
                //悬停显示该状态图标对应的状态详情（实时取当前单位的状态列表 见 BuildStatusTips）
                int index = i;
                UIItemUtil.AddHover(item,
                    () => TipPanel.HoverShow(this, BuildStatusTips(unit, index), ref effectHoverRoutine),
                    () => TipPanel.HoverHide(ref effectHoverRoutine, this));
            }
        }

        for (int i = 0; i < statuses.Count && i < items.Count; ++i)
        {
            EffectItem effect = items[i] == null ? null : items[i].GetComponent<EffectItem>();
            if (effect == null)
                continue;
            StatusInstance status = statuses[i];
            if (effect.count != null)
                effect.count.text = status.DelayRounds > 0
                    ? $"延{status.DelayRounds}"
                    : status.RemainRounds.ToString();
            if (effect.image != null && !string.IsNullOrEmpty(status.Config.icon))
            {
                Sprite sprite = ResMgr.Instance.Load<Sprite>(status.Config.icon);
                if (sprite != null)
                {
                    effect.image.sprite = sprite;
                    effect.image.enabled = true;
                }
            }
        }
    }

    //组装状态图标悬停详情：状态名 + 描述 + 延迟/剩余回合（实时取当前单位的状态列表）
    private static string BuildStatusTips(BattleUnit unit, int index)
    {
        IReadOnlyList<StatusInstance> statuses = unit.Statuses.All;
        if (index < 0 || index >= statuses.Count || statuses[index].Config == null)
            return "";
        StatusInstance status = statuses[index];
        string text = status.Config.name;
        if (!string.IsNullOrEmpty(status.Config.tips))
            text += "\n" + status.Config.tips;
        if (status.DelayRounds > 0)
            text += $"\n{status.DelayRounds}回合后生效";
        text += $"\n剩余{status.RemainRounds}回合";
        return text;
    }

    private static void SetSlider(Slider slider, float value, float maxValue)
    {
        if (slider == null)
            return;
        slider.maxValue = Mathf.Max(maxValue, 1f);
        slider.value = Mathf.Clamp(value, 0f, slider.maxValue);
    }

    private static void SetText(TextMeshProUGUI text, string value)
    {
        if (text != null)
            text.text = value;
    }

    private void ClearHuds()
    {
        for (int i = teamHuds.Count - 1; i >= 0; --i)
        {
            if (teamHuds[i].hud != null)
                Destroy(teamHuds[i].hud.gameObject);
        }
        teamHuds.Clear();
        for (int i = enemyHuds.Count - 1; i >= 0; --i)
        {
            if (enemyHuds[i].hud != null)
                Destroy(enemyHuds[i].hud.gameObject);
        }
        enemyHuds.Clear();
    }

    #endregion

    #region 行动条目

    //轮到我方单位行动：默认停在临场技能页签并刷新行动条目（上一单位残留的预释放一并取消）
    private void OnPlayerTurnStarted(PlayerUnit player)
    {
        CancelPreCast();
        toggleGuard = true;
        if (!act.isOn)
            act.isOn = true;
        toggleGuard = false;
        RefreshActionList();
    }

    private void OnBattleEnded(bool victory)
    {
        //单场战斗结束：仅收起预释放与行动条目（副本整体的结算展示由 DungeonMgr.OnDungeonSettled 驱动 见下方结算 region）
        CancelPreCast();
        ClearActionList();
    }

    //副本整体结束：收起行动面板
    private void OnDungeonEnded(bool success)
    {
        UIMgr.Instance.HidePanel<ActionPanel>();
    }

    //页签切换：按当前选中页签重建行动条目
    private void OnCategoryToggled()
    {
        if (toggleGuard)
            return;
        RefreshActionList();
    }

    //按当前页签生成行动条目：act=本回合抽出的临场技能 skill=特殊招式 item=随身道具
    private void RefreshActionList()
    {
        ClearActionList();
        PlayerUnit player = BattleMgr.Instance.ActingPlayer;
        if (player == null || actionPoint == null || actionItemPrefab == null)
            return;

        if (act.isOn)
        {
            for (int i = 0; i < player.DrawnSkills.Count; ++i)
            {
                int index = i;
                ActionRuntimeEntry entry = player.DrawnSkills[i];
                CreateActionItem(player, entry.Config, entry.IsReady,
                    () => RequestAction(E_PendingKind.DrawnSkill, index, entry.Config));
            }
        }
        else if (skill.isOn)
        {
            for (int i = 0; i < player.SpecialPool.Count; ++i)
            {
                int index = i;
                ActionRuntimeEntry entry = player.SpecialPool[i];
                CreateActionItem(player, entry.Config, entry.IsReady,
                    () => RequestAction(E_PendingKind.SpecialAction, index, entry.Config));
            }
        }
        else if (item.isOn)
        {
            for (int i = 0; i < player.Bag.ItemIds.Count; ++i)
            {
                int bagIndex = i;
                int itemId = player.Bag.ItemIds[i];
                if (itemId == 0)
                    continue;
                TBItemConfig config = TBConfigMgr.Instance.GetItem(itemId);
                if (config == null)
                    continue;
                //道具使用时触发的行动决定其作用对象类型（材料类无行动 直接执行）
                ActionConfig itemAction = config.actionId > 0 ? TBConfigMgr.Instance.GetAction(config.actionId) : null;
                CreateItemActionItem(player, config,
                    () => RequestAction(E_PendingKind.BagItem, bagIndex, itemAction));
            }
        }
    }

    //技能/招式条目：展示名称与能量/法力消耗 不可用（CD中或支付不起）时按钮失活
    private void CreateActionItem(PlayerUnit player, ActionConfig config, bool isReady, System.Action onUse)
    {
        if (config == null)
            return;
        GameObject obj = Instantiate(actionItemPrefab, actionPoint);
        FightItem fightItem = obj.GetComponent<FightItem>();
        if (fightItem == null)
            return;

        SetText(fightItem.nameText, config.name);
        FillConsumptions(fightItem, config.energyCost, config.manaCost);

        bool usable = isReady && player.CanAfford(config);
        if (fightItem.fightButton != null)
        {
            fightItem.fightButton.interactable = usable;
            if (usable)
                fightItem.fightButton.onClick.AddListener(() => onUse());
        }

        //鼠标指向条目时显示行动详情（资源缺失沿用预制体默认图）
        UIItemUtil.AddHover(obj,
            () =>
            {
                if (fightItem.icon != null)
                    ApplyIcon(fightItem.icon, $"Icon/{config.id}");
                TipPanel.HoverShow(this, BuildActionTips(config), ref actionHoverRoutine);
            },
            () => TipPanel.HoverHide(ref actionHoverRoutine, this));
    }

    //组装技能/招式条目的悬停详情：描述 + 能量/法力消耗 + 冷却（次数-回合CD）
    private static string BuildActionTips(ActionConfig config)
    {
        string text = string.IsNullOrEmpty(config.tips) ? config.name : config.tips;
        if (config.energyCost > 0)
            text += $"\n能量消耗：{config.energyCost}";
        if (config.manaCost > 0)
            text += $"\n法力消耗：{config.manaCost}";
        text += $"\n冷却：{BuildCdText(config)}";
        return text;
    }

    //“次数-回合”CD的中文文案（与调试视图同一语义：不限次数/本场战斗不可使用/n次每场战斗/n次每n回合）
    private static string BuildCdText(ActionConfig config)
    {
        if (config.cdTimes < 0)
            return "不限次数";
        if (config.cdTimes == 0)
            return "本场战斗不可使用";
        if (config.cdRounds < 0)
            return $"{config.cdTimes}次/每场战斗";
        return $"{config.cdTimes}次/{config.cdRounds}回合";
    }

    //道具条目：展示道具名称 消耗承载位隐藏（道具使用无能量/法力消耗）
    private void CreateItemActionItem(PlayerUnit player, TBItemConfig config, System.Action onUse)
    {
        GameObject obj = Instantiate(actionItemPrefab, actionPoint);
        FightItem fightItem = obj.GetComponent<FightItem>();
        if (fightItem == null)
            return;

        SetText(fightItem.nameText, config.name);
        if (fightItem.consumptionPoint != null)
            fightItem.consumptionPoint.gameObject.SetActive(false);
        if (fightItem.fightButton != null)
            fightItem.fightButton.onClick.AddListener(() => onUse());

        //悬停显示道具详情（无图标时不换图 只展示描述）
        UIItemUtil.AddHover(obj,
            () =>
            {
                if (fightItem.icon != null && !string.IsNullOrEmpty(config.icon))
                    ApplyIcon(fightItem.icon, config.icon);
                TipPanel.HoverShow(this, BuildItemTips(config), ref actionHoverRoutine);
            },
            () => TipPanel.HoverHide(ref actionHoverRoutine, this));
    }

    //组装道具条目的悬停详情：名称 + 描述
    private static string BuildItemTips(TBItemConfig config)
    {
        string text = string.IsNullOrEmpty(config.tips) ? config.name : config.tips;
        return text;
    }

    //消耗展示：有能量/法力消耗时逐条创建ConsumptionItem（nameText暂表示消耗类型）
    private static void FillConsumptions(FightItem fightItem, int energyCost, int manaCost)
    {
        if (fightItem.consumptionPoint == null || fightItem.consumptionItemPrefab == null)
            return;
        if (energyCost <= 0 && manaCost <= 0)
        {
            fightItem.consumptionPoint.gameObject.SetActive(false);
            return;
        }
        fightItem.consumptionPoint.gameObject.SetActive(true);
        if (energyCost > 0)
            CreateConsumption(fightItem, "能量", energyCost);
        if (manaCost > 0)
            CreateConsumption(fightItem, "法力", manaCost);
    }

    private static void CreateConsumption(FightItem fightItem, string costType, int amount)
    {
        GameObject obj = Object.Instantiate(fightItem.consumptionItemPrefab, fightItem.consumptionPoint);
        ConsumptionItem consumption = obj.GetComponent<ConsumptionItem>();
        if (consumption == null)
            return;
        SetText(consumption.nameText, costType);
        SetText(consumption.consumptionText, amount.ToString());
    }

    private static void ApplyIcon(Image icon, string path)
    {
        if (icon == null || string.IsNullOrEmpty(path))
            return;
        Sprite sprite = ResMgr.Instance.Load<Sprite>(path);
        if (sprite != null)
            icon.sprite = sprite;
    }

    private void ClearActionList()
    {
        TipPanel.HoverHide(ref actionHoverRoutine, this);
        if (actionPoint == null)
            return;
        for (int i = actionPoint.childCount - 1; i >= 0; --i)
            Destroy(actionPoint.GetChild(i).gameObject);
    }

    #endregion

    #region 预释放（单体行动选中后等待场景单位点击确认目标）

    //行动触发入口：除“结束行动”（nextTurn 已在 Awake 里单独处理）外一律进入预释放并关闭行动选择区域（fightContent）
    //行动真正执行必须点击到场景中的交互物才发生：单体点目标单位、全体点任意一个同阵营单位、自身点当前行动单位
    //（群体/自身结算忽略传入的具体目标 故点任意合法单位即代表全体释放 见 ActionExecutor.ResolveTargets）
    private void RequestAction(E_PendingKind kind, int index, ActionConfig config)
    {
        if (!SceneInputGate.CanOperateUI || BattleMgr.Instance.ActingPlayer == null) return;
        E_TargetType targetType = config != null ? config.targetType : E_TargetType.Self;
        pendingKind = kind;
        pendingIndex = index;
        pendingConfig = config;
        IsPreCasting = true;
        PreCastTargetType = targetType;
        //预释放期间关闭行动选择区域 由场景中敌我单位的交互点击完成目标选择（默认单位交互锁定）
        //同时收起条目悬停详情：fightContent 失活后鼠标不再悬停条目上 提示不能继续挂着
        TipPanel.HoverHide(ref actionHoverRoutine, this);
        if (fightContent != null)
            fightContent.SetActive(false);
        //进入预释放后显示回退按钮（点击可取消预释放回到行动重选）
        SetVisible(back, true);
        if (OnPreCastChanged != null)
            OnPreCastChanged(true);
    }

    /// <summary>
    /// 确认预释放目标（场景交互侧点击敌我单位后调用）：以该单位为目标正式释放暂存的行动，
    /// 释放失败（目标已阵亡等）时同样退出预释放 玩家可重新选择行动或目标外的单位
    /// </summary>
    public void ConfirmPreCast(BattleUnit target)
    {
        if (!IsPreCasting || !SceneInputGate.CanOperateUI)
            return;
        E_PendingKind kind = pendingKind;
        int index = pendingIndex;
        ExitPreCast();
        ExecuteAction(kind, index, target);
    }

    /// <summary>取消预释放（面板隐藏/回合结束/新单位行动时自动调用）：恢复行动选择区域</summary>
    public void CancelPreCast()
    {
        if (!IsPreCasting)
            return;
        ExitPreCast();
    }

    private void ExitPreCast()
    {
        pendingConfig = null;
        IsPreCasting = false;
        RefreshFightContentVisibility();
        //退出预释放（释放完毕/回退/切换单位）后隐藏回退按钮
        SetVisible(back, false);
        if (OnPreCastChanged != null)
            OnPreCastChanged(false);
    }

    //正式执行暂存的行动（释放成功后刷新行动条目）
    private void ExecuteAction(E_PendingKind kind, int index, BattleUnit target)
    {
        bool success;
        switch (kind)
        {
            case E_PendingKind.DrawnSkill:
                success = BattleMgr.Instance.UseDrawnSkill(index, target);
                break;
            case E_PendingKind.SpecialAction:
                success = BattleMgr.Instance.UseSpecialAction(index, target);
                break;
            default:
                success = BattleMgr.Instance.UseItem(index, target);
                break;
        }
        if (success)
        {
            //行动使用成功后回到临场技能页签（无论从特殊招式/道具哪个页签发起）
            toggleGuard = true;
            if (!act.isOn)
                act.isOn = true;
            toggleGuard = false;
            RefreshActionList();
        }
    }

    #endregion

    #region 敌方待释放行动名展示（enemyAction）

    //敌方单位进入待释放状态（BattleMgr.OnEnemyPreCast）：激活 enemyAction 并把其下TMP文字设为本次要使出的行动名
    private void OnEnemyPreCast(EnemyUnit enemy)
    {
        ShowEnemyAction(enemy);
    }

    //敌方单位行动完毕（BattleMgr.OnEnemyActed）：收起 enemyAction
    private void OnEnemyActed(EnemyUnit enemy)
    {
        HideEnemyAction();
    }

    private void ShowEnemyAction(EnemyUnit enemy)
    {
        if (enemyAction == null || enemy == null || enemy.Intent == null)
            return;
        TextMeshProUGUI text = enemyAction.GetComponentInChildren<TextMeshProUGUI>(true);
        SetText(text, enemy.Intent.name);
        enemyAction.SetActive(true);
    }

    private void HideEnemyAction()
    {
        if (enemyAction != null)
            enemyAction.SetActive(false);
    }

    #endregion

    #region 通关结算展示（settleUpContent）

    //副本通关结算（DungeonMgr.OnDungeonSettled）：弹出结算子面板并激活挡板（点击任意处退出副本回大厅）
    private void OnDungeonSettled()
    {
        if (settleUpContent == null)
            return;
        BuildSettleContent();
        settleUpContent.SetActive(true);
        if (transparencyBackground != null)
            transparencyBackground.enabled = true;
        //记录弹出时刻：触发结算的那一次点击穿透到挡板时先被保护期拦住（见 OnSettleBackgroundClick）
        settleShownAt = Time.unscaledTime;
    }

    //构建结算内容：Content下依次动态创建 成员信息文字 → 逐人一条LevelupItemPrefab → 收获材料文字 → 逐条TipItemPrefab
    private void BuildSettleContent()
    {
        Transform root = GetSettleContentRoot();
        if (root == null)
            return;
        //清掉上一次的结算条目再重建
        for (int i = root.childCount - 1; i >= 0; --i)
            Destroy(root.GetChild(i).gameObject);

        DungeonMgr dungeon = DungeonMgr.Instance;
        //成员信息与逐人升级条目
        CreateSettleText(root, "成员结算");
        List<DungeonSettleSnapshot> snapshots = dungeon.SettleSnapshots;
        for (int i = 0; i < snapshots.Count; ++i)
            FillLevelupItem(root, snapshots[i]);
        //收获材料与逐条带出物品
        CreateSettleText(root, "收获材料");
        BuildTakenOutItems(root, dungeon.LootBag);
    }

    //填充一条成员升级结算条目（等级/经验/经验滑条/新习得技能提示）
    private void FillLevelupItem(Transform root, DungeonSettleSnapshot snapshot)
    {
        if (LevelupItemPrefab == null || snapshot == null || snapshot.Member == null)
            return;
        GameObject obj = Instantiate(LevelupItemPrefab, root);
        LevelupItem item = obj.GetComponent<LevelupItem>();
        if (item == null)
            return;

        PlayerUnit member = snapshot.Member;
        UnitLevel level = member.LevelInfo;
        if (item.character != null)
        {
            Sprite portrait = ResMgr.Instance.Load<Sprite>(string.IsNullOrEmpty(member.Config.icon)
                ? $"Icon/U_{member.Config.id}" : member.Config.icon);
            if (portrait != null)
                item.character.sprite = portrait;
        }
        SetText(item.nameText, member.Name);
        SetText(item.level, $"LV:{level.Level}");
        SetText(item.exp, level.IsMaxLevel ? "已满级" : $"{level.Exp}/{level.ExpToNextLevel}");
        if (item.expSlider != null)
        {
            int max = level.ExpToNextLevel;
            item.expSlider.maxValue = Mathf.Max(max, 1);
            item.expSlider.value = level.IsMaxLevel ? item.expSlider.maxValue : Mathf.Clamp(level.Exp, 0, item.expSlider.maxValue);
        }
        //升级并习得新技能时提示“已习得xx技能”（无新习得时置空）
        SetText(item.tip, BuildLearnTip(snapshot.NewLearned));
    }

    //新习得技能提示文本（多个时顶名以、连接）
    private static string BuildLearnTip(List<ActionConfig> learned)
    {
        if (learned == null || learned.Count == 0)
            return "";
        string names = "";
        for (int i = 0; i < learned.Count; ++i)
        {
            if (learned[i] == null)
                continue;
            if (names.Length > 0)
                names += "、";
            names += learned[i].name;
        }
        return names.Length > 0 ? $"已习得{names}技能" : "";
    }

    //按展示名聚合战利品背包内容逐条创建TipItemPrefab（tipText=名称 extraText=数量）
    private void BuildTakenOutItems(Transform root, LootBag bag)
    {
        if (TipItemPrefab == null || bag == null)
            return;
        Dictionary<string, int> grouped = new Dictionary<string, int>();
        List<string> order = new List<string>();
        IReadOnlyList<LootSlot> slots = bag.Slots;
        for (int i = 0; i < slots.Count; ++i)
        {
            LootSlot slot = slots[i];
            if (slot == null)
                continue;
            string itemName = slot.IsEquip
                ? (slot.Equip != null ? slot.Equip.Name : "装备")
                : (TBConfigMgr.Instance.GetItem(slot.ItemId)?.name ?? slot.ItemId.ToString());
            if (!grouped.ContainsKey(itemName))
                order.Add(itemName);
            grouped.TryGetValue(itemName, out int current);
            grouped[itemName] = current + Mathf.Max(1, slot.Count);
        }
        for (int i = 0; i < order.Count; ++i)
        {
            GameObject obj = Instantiate(TipItemPrefab, root);
            TipItem tipItem = obj.GetComponent<TipItem>();
            if (tipItem == null)
                continue;
            SetText(tipItem.tipText, order[i]);
            SetText(tipItem.extraText, $"x{grouped[order[i]]}");
        }
    }

    //动态创建一段结算标题文字（无专用预制体 直接以TMP文本对象呈现）
    private static void CreateSettleText(Transform root, string text)
    {
        GameObject obj = new GameObject("SettleText", typeof(RectTransform));
        obj.transform.SetParent(root, false);
        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = 28;
        tmp.color = Color.white;
        tmp.rectTransform.sizeDelta = new Vector2(600, 40);
    }

    //点击结算挡板（界面任意一处）：带出剩余战利品并撤退返回大厅
    private void OnSettleBackgroundClick()
    {
        //结算面板刚弹出的一小段时间内忽略点击：避免触发结算的那一次点击穿透到挡板导致瞬间跳过（快速返回大厅）
        if (Time.unscaledTime - settleShownAt < SettleClickGuardSeconds)
            return;
        if (settling || !SceneInputGate.CanOperateUI || settleUpContent == null || !settleUpContent.activeSelf)
            return;
        settling = true;
        try
        {
            if (!SaveMgr.Instance.BeginOperation("带出战利品")) return;
            int left = DungeonMgr.Instance.TakeOutAllLoot();
            if (left > 0)
            {
                TipPanel.Instance?.ShowSystemTip($"还有{left}格战利品无法入库，请通过战利品页处理后再退出");
                BuildSettleContent();
                return;
            }
            settleUpContent.SetActive(false);
            if (transparencyBackground != null) transparencyBackground.enabled = false;
            DungeonMgr.Instance.Retreat();
        }
        catch (System.Exception e) { SaveMgr.Instance.MarkOperationFault(e); }
        finally { settling = false; }
    }

    //获取settleUpContent下的Content子对象（结算条目的父位置 首次使用时查找并缓存）
    //预制体中Content挂在 ScrollView/Viewport 下 深层路径查找 找不到时退化直接找子对象（兼容直接以Content为子节点的旧结构）
    private Transform GetSettleContentRoot()
    {
        if (settleContentRoot == null && settleUpContent != null)
        {
            settleContentRoot = settleUpContent.transform.Find("ScrollView_1/Viewport_1/Content");
            if (settleContentRoot == null)
                settleContentRoot = settleUpContent.transform.Find("Content");
        }
        return settleContentRoot;
    }

    //静态显隐工具：按目标子容器切整个GameObject的激活态（只切按钮自身会留底图 与RightPanel同一范式）
    private static void SetVisible(Transform target, bool visible)
    {
        if (target != null && target.gameObject.activeSelf != visible)
            target.gameObject.SetActive(visible);
    }

    #endregion
}

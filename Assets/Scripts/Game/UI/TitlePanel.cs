using TBGame;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;


/// <summary>
/// 标题面板（Map大厅的主页签面板 默认面板）
/// 各页签勾选后打开对应功能面板并与本面板互斥（打开其它面板即关闭本面板 关闭后默认回到本面板）；
/// 页签可见性由当前场景决定：大厅显示角色/任务/装备/饰品/道具/材料等页签；
/// 进入商店功能区后按 GameRuntime.CurrentShopFunctions（由当前商家的配置推导）只显示该商家提供的卖出/锻造/修复页签加返回大厅；
/// 副本中只显示loot页签（充当战利品页签）与返回页签 装备/道具/材料页签隐藏
/// 页签可见性的两个刷新时机（见 RefreshTabVisibility）：本面板 ShowMe 时刷一次；
/// 以及订阅 WorldEventType.E_ShopContextChange——进/出商店功能区与事件改写本店服务开关时由状态侧广播
/// （靠订阅而不是靠调用方主动来刷：进入功能区只关 LeftPanel、不会触发本面板 ShowMe 且可能根本不切场景）
/// </summary>
public class TitlePanel : BasePanel
{
    public Transform loot;
    public Transform sellEquipment;
    public Transform sellAccessory;
    public Transform sellConsumable;
    public Transform sellMaterial;
    public Transform forgeSelectEquipment;
    public Transform forgeSelectMaterial;
    public Transform fixEquipment;
    public Transform returnToMap;
    public Transform character;
    public Transform quest;
    public Transform equipment;
    public Transform accessory;
    public Transform consumable;
    public Transform material;
    public Transform setting;

    public Transform assignmentShowPoint;
    public Transform assignment1;
    public Transform assignment2;
    public Transform assignment3;

    public Transform locationShowPoint;
    public TextMeshProUGUI locationText;

    /// <summary>最近一次由哪个页签打开的RightPanel（RightPanel显示时读取）</summary>
    public static E_RightTab LastRightTab { get; private set; } = E_RightTab.Equipment;

    //程序内部重置页签状态时屏蔽回调 避免递归打开面板
    private bool muteToggle;

    //副本地点文字只在关数/回合数变化时重刷（Update里据此去重 避免每帧改文字）
    private int lastStage = -1;
    private int lastRound = -1;

    protected override void Awake()
    {
        base.Awake();
        BindToggle(character, () => OpenPanel<CharacterPanel>());
        BindToggle(quest, () => OpenPanel<QuestPanel>());
        BindToggle(equipment, () => OpenRightPanel(E_RightTab.Equipment));
        BindToggle(accessory, () => OpenRightPanel(E_RightTab.Accessory));
        BindToggle(loot, () => OpenRightPanel(E_RightTab.Loot));
        BindToggle(consumable, () => OpenRightPanel(E_RightTab.Consumable));
        BindToggle(material, () => OpenRightPanel(E_RightTab.Material));
        //设置与返回在对话演出期间也可用（演出中只保留这两个页签 见 RefreshTabVisibility 的对话分支）
        BindToggle(setting, () => UIMgr.Instance.ShowPanel<SettingPanel>(E_UILayer.Top), true);

        //功能场景页签：贩卖四类 / 锻造两步 / 修复 / 返回大厅（大厅中默认隐藏 见 RefreshTabVisibility）
        BindToggle(sellEquipment, () => OpenRightPanel(E_RightTab.SellEquipment));
        BindToggle(sellAccessory, () => OpenRightPanel(E_RightTab.SellAccessory));
        BindToggle(sellConsumable, () => OpenRightPanel(E_RightTab.SellConsumable));
        BindToggle(sellMaterial, () => OpenRightPanel(E_RightTab.SellMaterial));
        BindToggle(forgeSelectEquipment, () => OpenRightPanel(E_RightTab.ForgeEquipment));
        BindToggle(forgeSelectMaterial, () => OpenRightPanel(E_RightTab.ForgeMaterial));
        BindToggle(fixEquipment, () => OpenRightPanel(E_RightTab.FixEquipment));
        //返回在对话演出期间也可用（作为退出演出的通道 见 OnReturnChecked）
        BindToggle(returnToMap, OnReturnChecked, true);

        //页签集合是“当前所在商家”的镜像：进入/退出商店功能区、或事件改写本店服务开关时由状态侧广播 这里订阅重算
        //（原先只有 ShowMe 会刷 而进入功能区走的是 HidePanel<LeftPanel> 并不会触发本面板 ShowMe，
        //  导致 sceneName 留空、不切场景时进了商店页签纹丝不动 见 SceneTravel.EnterFunctionalArea）
        //本面板 HidePanel 默认不销毁 故在 Awake 订阅一次即长期有效 不随 ShowMe/HideMe 反复加减
        EventCenter.Instance.AddEventListener(WorldEventType.E_ShopContextChange, RefreshTabVisibility);
        GameRuntime.ForgeQueue.OnChanged += RefreshTabVisibility;
    }

    //退订：EventCenter 是常驻单例 而本面板有可能被销毁式隐藏（HidePanel 传 isDestory=true），
    //不退订的话它持有的委托会在下次广播时访问已销毁的页签对象抛 MissingReferenceException
    private void OnDestroy()
    {
        EventCenter.Instance.RemoveEventListener(WorldEventType.E_ShopContextChange, RefreshTabVisibility);
        GameRuntime.ForgeQueue.OnChanged -= RefreshTabVisibility;
    }

    public override void ShowMe()
    {
        //演出期间被重新显示时仍要保持在Top层（否则返回页签被演出面板盖住点不到）其余时候回Middle层
        if (DialogueMgr.Instance.IsPlaying)
            EnsureAboveDialoguePanel();
        else
            RestoreMiddleLayer();

        //回到标题面板时把全部页签恢复为未勾选（下次可重新点击）
        muteToggle = true;
        SetToggleOff(character);
        SetToggleOff(quest);
        SetToggleOff(equipment);
        SetToggleOff(accessory);
        SetToggleOff(consumable);
        SetToggleOff(material);
        SetToggleOff(setting);
        SetToggleOff(loot);
        SetToggleOff(sellEquipment);
        SetToggleOff(sellAccessory);
        SetToggleOff(sellConsumable);
        SetToggleOff(sellMaterial);
        SetToggleOff(forgeSelectEquipment);
        SetToggleOff(forgeSelectMaterial);
        SetToggleOff(fixEquipment);
        SetToggleOff(returnToMap);
        muteToggle = false;

        RefreshTabVisibility();
    }

    public override void HideMe()
    {
    }

    /// <summary>
    /// 按当前场景上下文刷新页签可见性（上下文=当前商家 + 是否在副本中 两者共同决定哪些页签该亮）
    /// 两个调用时机：ShowMe（面板每次重新显示）与 E_ShopContextChange 广播（商家上下文变化 在 Awake 里订阅）；
    /// 本方法是**幂等**的：只按当前状态算一遍再逐位 SetActive 故多刷几次无副作用（对隐藏中的面板刷也安全）
    /// ⚠️ 副本上下文（IsRunning）变化时目前**没人广播**本事件：进副本后的 loot 页签仍靠切场景后的 ShowMe 刷，
    /// 房间 sceneName 留空时同样会漏刷（与商店页签同族的缺口 尚未接）
    /// </summary>
    public void RefreshTabVisibility()
    {
        bool inDungeon = DungeonMgr.Instance.IsRunning;
        E_ShopFunction func = GameRuntime.CurrentShopFunctions;
        bool inFunctionScene = FunctionalAreaMgr.Instance.CurrentAreaId != 0 || GameRuntime.CurrentVendorId != 0;
        bool forgeOpen = GameRuntime.ForgeTabsOpen && !inDungeon;

        //对话演出期间只保留设置与返回（演出中玩家想退出就走返回页签）其余页签与地点展示全部隐藏
        //（演出面板盖在上层 页签不该还能点 地点展示也一起收起；返回在演出期间任何场景都可见）
        bool dialoguePlaying = DialogueMgr.Instance.IsPlaying;
        if (dialoguePlaying)
        {
            SetVisible(character, false);
            SetVisible(quest, false);
            SetVisible(equipment, false);
            SetVisible(accessory, false);
            SetVisible(consumable, false);
            SetVisible(material, false);
            SetVisible(loot, false);
            SetVisible(sellEquipment, false);
            SetVisible(sellAccessory, false);
            SetVisible(sellConsumable, false);
            SetVisible(sellMaterial, false);
            SetVisible(forgeSelectEquipment, false);
            SetVisible(forgeSelectMaterial, false);
            SetVisible(fixEquipment, false);
            SetVisible(setting, true);
            SetVisible(returnToMap, true);
            SetVisible(locationShowPoint, false);
            SetVisible(assignmentShowPoint, false);
            return;
        }

        //常驻页签：Character页签在大厅之外（副本/功能场景）隐藏；Quest页签在功能场景隐藏（副本中保留）
        SetVisible(character, !inDungeon && !inFunctionScene);
        SetVisible(quest, !inFunctionScene);
        SetVisible(setting, true);

        //大厅四类页签：功能场景与副本中隐藏（由对应的功能页签/战利品页签替代）
        bool lobbyTabs = !inDungeon && !inFunctionScene;
        SetVisible(equipment, lobbyTabs);
        SetVisible(accessory, lobbyTabs);
        SetVisible(consumable, lobbyTabs);
        SetVisible(material, lobbyTabs);

        //副本中开启loot页签充当战利品页签
        SetVisible(loot, inDungeon);

        //功能场景页签按当前商家提供的功能集合显示
        SetVisible(sellEquipment, HasFunc(func, E_ShopFunction.SellEquipment));
        SetVisible(sellAccessory, HasFunc(func, E_ShopFunction.SellAccessory));
        SetVisible(sellConsumable, HasFunc(func, E_ShopFunction.SellConsumable));
        SetVisible(sellMaterial, HasFunc(func, E_ShopFunction.SellMaterial));
        //选装备页签在队列已放入装备后隐藏（一次只锻造一件 加材料页签则始终开放 合成只需要材料）
        SetVisible(forgeSelectEquipment, forgeOpen && HasFunc(func, E_ShopFunction.ForgeEquipment) && !GameRuntime.ForgeQueue.HasEquip);
        SetVisible(forgeSelectMaterial, forgeOpen && HasFunc(func, E_ShopFunction.ForgeMaterial));
        SetVisible(fixEquipment, HasFunc(func, E_ShopFunction.FixEquipment));
        //返回大厅：功能场景与副本中都可用（副本中表示退出战斗/撤退）
        SetVisible(returnToMap, inDungeon || inFunctionScene);

        //地点展示 / 大厅派遣展示（原 ActionPanel 的房间描述迁移而来）
        RefreshLocationAssignment();
    }

    //副本中每帧驱动地点文字：关数/回合数变化时重刷（TitlePanel 在副本中常驻显示 loot/return 页签）
    //对话演出的开始/结束同样在这里检测并重刷页签（演出期间只保留设置与返回 见 RefreshTabVisibility）
    private bool lastDialoguePlaying;

    private void Update()
    {
        bool dialoguePlaying = DialogueMgr.Instance.IsPlaying;
        if (dialoguePlaying != lastDialoguePlaying)
        {
            lastDialoguePlaying = dialoguePlaying;
            RefreshTabVisibility();
            if (dialoguePlaying)
                EnsureAboveDialoguePanel();
            else
                RestoreMiddleLayer();
        }
        //演出面板是异步加载的 可能在本面板提升之后才创建出来 故演出期间每帧保持本面板盖在Top层末尾
        //（SetAsLastSibling 在层级未变化时不产生开销）
        if (dialoguePlaying)
            EnsureAboveDialoguePanel();

        if (locationShowPoint == null || !locationShowPoint.gameObject.activeSelf)
            return;
        if (!DungeonMgr.Instance.IsRunning)
            return;
        int stage = DungeonMgr.Instance.ClearedRoomCount + 1;
        int round = BattleMgr.Instance.Round;
        if (stage == lastStage && round == lastRound)
            return;
        lastStage = stage;
        lastRound = round;
        RefreshLocationText(true, FunctionalAreaMgr.Instance.CurrentAreaId);
    }

    /// <summary>
    /// 地点展示与大厅派遣展示的切换：
    /// 进入副本或功能区时激活 locationShowPoint、失活 assignmentShowPoint（locationText 显示副本名/关数/回合数 或功能区名）；
    /// 在大厅时激活 assignmentShowPoint、失活 locationShowPoint（assignment1~3 显示当前派遣的三个我方单位图像）
    /// </summary>
    private void RefreshLocationAssignment()
    {
        bool inDungeon = DungeonMgr.Instance.IsRunning;
        int areaId = FunctionalAreaMgr.Instance.CurrentAreaId;
        //商家功能区可能只写了 CurrentVendorId 而未落 CurrentAreaId 时按商家反查承载它的功能区
        if (areaId == 0 && GameRuntime.CurrentVendorId != 0)
        {
            FunctionalAreaConfig shopArea = FunctionalAreaMgr.Instance.FindShopAreaByVendor(GameRuntime.CurrentVendorId);
            if (shopArea != null)
                areaId = shopArea.id;
        }
        bool inFunctionScene = areaId != 0;
        bool inLocation = inDungeon || inFunctionScene;

        SetVisible(locationShowPoint, inLocation);
        SetVisible(assignmentShowPoint, !inLocation);

        if (inLocation)
            RefreshLocationText(inDungeon, areaId);
        else
            RefreshAssignmentImages();
    }

    //地点文字：副本中显示副本名/关数/回合数 功能区中显示功能区名
    private void RefreshLocationText(bool inDungeon, int areaId)
    {
        if (locationText == null)
            return;
        if (inDungeon)
        {
            DungeonConfig config = DungeonMgr.Instance.Config;
            string dungeonName = config != null ? config.name : "副本";
            int stage = DungeonMgr.Instance.ClearedRoomCount + 1;
            locationText.text = $"{dungeonName}   第{stage}关   第{BattleMgr.Instance.Round}回合";
            return;
        }
        FunctionalAreaConfig area = TBConfigMgr.Instance.GetFunctionalArea(areaId);
        locationText.text = area != null ? area.name : "功能区";
    }

    //大厅派遣展示：assignment1~3 逐位显示当前派遣名单中我方单位的图像（不足三人时隐藏多余栏位）
    private void RefreshAssignmentImages()
    {
        Transform[] slots = { assignment1, assignment2, assignment3 };
        List<int> dispatch = GameRuntime.DispatchIndices;
        for (int i = 0; i < slots.Length; ++i)
        {
            if (slots[i] == null)
                continue;
            bool has = i < dispatch.Count;
            slots[i].gameObject.SetActive(has);
            if (!has)
                continue;
            PlayerUnit member = TeamMgr.Instance.GetMember(dispatch[i]);
            if (member == null)
                continue;
            Image image = slots[i].GetComponent<Image>();
            if (image == null)
                image = slots[i].GetComponentInChildren<Image>(true);
            if (image == null)
                continue;
            string path = string.IsNullOrEmpty(member.Config.icon) ? $"Icon/U_{member.Config.id}" : member.Config.icon;
            Sprite portrait = ResMgr.Instance.Load<Sprite>(path);
            if (portrait != null)
                image.sprite = portrait;
        }
    }

    private static bool HasFunc(E_ShopFunction all, E_ShopFunction one)
    {
        return (all & one) != 0;
    }

    private static void SetVisible(Transform tab, bool visible)
    {
        if (tab != null && tab.gameObject.activeSelf != visible)
            tab.gameObject.SetActive(visible);
    }

    //返回页签：副本中表示退出战斗（战利品带出环节走正式撤退 战斗进行中暂不允许中途退出）
    //功能场景中表示退出当前场景回到大地图
    private void OnReturnChecked()
    {
        //对话演出中：返回页签充当“退出演出”的通道（演出期间只保留设置与返回两个页签）
        //跳过的是本次演出而不是剧情本身：队列里的剧本按已播完出队 不会下一帧又被捡起重播
        if (DialogueMgr.Instance.IsPlaying)
        {
            DialogueMgr.Instance.CancelPlayback();
            SetToggleOff(returnToMap);
            return;
        }
        if (DungeonMgr.Instance.IsRunning)
        {
            if (DungeonMgr.Instance.State == E_DungeonState.WaitLootTakeOut)
                DungeonMgr.Instance.Retreat();
            else if (TipPanel.Instance != null)
                TipPanel.Instance.ShowSystemTip("副本挑战进行中 无法退出");
            return;
        }
        ReturnFunctionSceneToMap();
    }

    //退出当前功能场景回大厅：锻造队列中未结算的内容先返还 再退出功能区并归零当前商家 最后切场景刷新标题页签
    //（功能集合与收购台都由 CurrentVendorId 推导 故归零它一项就等于退出商店 归零时 setter 会广播页签重算）
    private void ReturnFunctionSceneToMap()
    {
        SceneTravel.ReturnToMap();
    }

    /// <summary>投放交互物直接打开锻造投放页签（页签在进店时已随商家功能显示 点击交互物只是代为点开）。</summary>
    public static bool OpenForgeTabs()
    {
        if (!SaveMgr.Instance.HasValidGame || SaveMgr.Instance.OperationFaulted || SceneMgr.Instance.IsLoading
            || DungeonMgr.Instance.IsRunning || GameRuntime.CurrentVendorId == 0) return false;
        E_ShopFunction functions = GameRuntime.CurrentShopFunctions;
        if ((functions & (E_ShopFunction.ForgeEquipment | E_ShopFunction.ForgeMaterial)) == 0)
            return false;
        //队列里已放装备时锻造装备页签已隐藏 此时打开材料（合成）页签
        LastRightTab = !GameRuntime.ForgeQueue.HasEquip ? E_RightTab.ForgeEquipment : E_RightTab.ForgeMaterial;
        UIMgr.Instance.HidePanel<TitlePanel>();
        UIMgr.Instance.ShowPanel<RightPanel>(E_UILayer.Middle);
        return true;
    }

    //获取页签父对象下（包括子对象）的Toggle并绑定勾选回调
    //allowDuringDialogue：对话演出期间也可点击的页签（设置与返回）——演出中 CanOperateUI 会因 IsPlaying 恒为false
    private void BindToggle(Transform parent, UnityAction onCheck, bool allowDuringDialogue = false)
    {
        if (parent == null)
            return;
        Toggle toggle = parent.GetComponentInChildren<Toggle>(true);
        if (toggle == null)
        {
            Debug.LogWarning($"[标题面板] {parent.name} 下找不到Toggle控件");
            return;
        }
        toggle.onValueChanged.AddListener((isOn) =>
        {
            if (isOn && !muteToggle && (allowDuringDialogue || SceneInputGate.CanOperateUI))
                onCheck();
        });
    }

    //对话演出期间把本面板提到Top层并放到本层末尾：演出面板（Top层全屏射线图）会盖住Middle层的页签
    //返回页签是演出中唯一的退出通道 必须还能点（本面板根上无Image 提升后除页签外的位置不挡演出面板的点击）
    private void EnsureAboveDialoguePanel()
    {
        Transform top = UIMgr.Instance.GetLayerFather(E_UILayer.Top);
        if (top == null)
            return;
        if (transform.parent != top)
            transform.SetParent(top, false);
        transform.SetAsLastSibling();
    }

    //演出结束回本面板原本所在的Middle层
    private void RestoreMiddleLayer()
    {
        Transform middle = UIMgr.Instance.GetLayerFather(E_UILayer.Middle);
        if (middle == null)
            return;
        if (transform.parent != middle)
            transform.SetParent(middle, false);
        transform.SetAsLastSibling();
    }

    private static void SetToggleOff(Transform parent)
    {
        if (parent == null)
            return;
        Toggle toggle = parent.GetComponentInChildren<Toggle>(true);
        if (toggle != null)
            toggle.isOn = false;
    }

    //打开功能面板并关闭标题面板（互斥切换）
    private void OpenPanel<T>() where T : BasePanel
    {
        UIMgr.Instance.HidePanel<TitlePanel>();
        UIMgr.Instance.ShowPanel<T>(E_UILayer.Middle);
    }

    //记录打开来源页签后打开RightPanel
    private void OpenRightPanel(E_RightTab tab)
    {
        LastRightTab = tab;
        UIMgr.Instance.HidePanel<TitlePanel>();
        UIMgr.Instance.ShowPanel<RightPanel>(E_UILayer.Middle);
    }
}

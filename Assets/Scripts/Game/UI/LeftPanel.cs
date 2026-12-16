using System.Collections.Generic;
using TMPro;
using TBGame;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 左侧地点面板（展示可前往的地点条目 副本与功能区共用同一个 LocationItem 预制体）
/// 两种展示模式：
///   默认（大厅）——自动汇总当前开放的副本、商家（杂货铺/武器铺/饰品行等）、公会；
///   区域模式——点击场景里的区域交互物后由 ShowArea 交出配置 只展示该区域里逐条配好的地区（见 AreaInteractiveObj）
/// 鼠标指向条目时激活description并由其子对象TMP显示该地点的额外信息；点击条目则真正前往（副本/功能区）；
/// 列表超出一屏时的箭头/滚动条逻辑与任务面板相同（见UIScrollHelper）
/// </summary>
public class LeftPanel : BasePanel
{
    public Transform itemContainer;
    public TextMeshProUGUI title;
    public GameObject description;
    public GameObject itemPrefab;
    public GameObject showScrollbar;
    public GameObject slideArrowDisplayUp;
    public GameObject slideArrowDisplayDown;

    //空白挡板（铺满面板背后的 Image 在 Inspector 里挂上）：点它即关闭本面板
    //它同时拦住穿透点击 避免点空白时误触背后的场景交互物
    public GameObject backdrop;

    //滚动展示助手（箭头/滚动条/等比同步）
    private UIScrollHelper scrollHelper;

    //description下的说明文本（子对象中的TMP）
    private TextMeshProUGUI descriptionText;

    //当前已创建的条目实例（重建前先清理）
    private readonly List<GameObject> entries = new List<GameObject>();

    //当前展示的区域交互物配置（null=大厅默认模式 自动汇总全部开放地点）
    //面板隐藏后不清空：再次打开时沿用上次展示的那个区域 要回大厅列表调 ShowLobby
    private InteractiveObjConfig shownArea;

    //一个地点条目的展示数据
    private class LocationData
    {
        public string name;        //地点名称（如"黑商"）
        public string intro;       //条目上的简短介绍
        public string extra;       //鼠标指向时的额外信息（进入条件等 后续补充）
        public string iconKey;     //图片资源的查找键（Resources/Icon下 加载失败沿用预制体默认图）
        public System.Action onClick;   //点击条目的行为（null=纯展示不可点 如尚未接入功能场景的商家/公会）
    }

    protected override void Awake()
    {
        base.Awake();
        descriptionText = description != null ? description.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        if (description != null)
            description.SetActive(false);

        ScrollRect scrollRect = itemContainer != null ? itemContainer.GetComponentInParent<ScrollRect>() : null;
        scrollHelper = new UIScrollHelper(scrollRect, slideArrowDisplayUp, slideArrowDisplayDown, showScrollbar);

        //点击空白挡板关闭面板（挡板铺在条目列表背后 点条目不会穿透到挡板）
        if (backdrop != null)
        {
            backdrop.SetActive(false);   //初始关闭：只在 ShowMe 期间激活 见 ShowMe/HideMe 的说明
            UIItemUtil.AddClick(backdrop, () => UIMgr.Instance.HidePanel<LeftPanel>());
        }
        else
        {
            //未单独配挡板时：面板根节点自身就是那张全屏 Raycast Image（充当挡板）
            //它随面板显隐（HidePanel 会失活根节点）无需再单独 SetActive；这里补上"点空白关闭"
            //点列表条目会被条目自身的点击处理消费 不会冒泡到根节点 故只有点空白才会关闭
            UIItemUtil.AddClick(gameObject, () => UIMgr.Instance.HidePanel<LeftPanel>());
        }
    }

    public override void ShowMe()
    {
        //挡板只在面板显示期间激活：否则它的 Raycast Target 会持续遮挡整屏 让场景交互物无法被点中（见 SceneInputGate.CanInteractScene 的 IsPointerOverUI 判定）
        if (backdrop != null)
            backdrop.SetActive(true);
        if (title != null && string.IsNullOrEmpty(title.text))
            title.text = "大厅";
        if (description != null)
            description.SetActive(false);
        RefreshList();
    }

    public override void HideMe()
    {
        //隐藏面板时一并关掉挡板 避免它继续遮挡场景点击（若挡板位于不随面板隐藏的父对象上 这一步尤为关键）
        if (backdrop != null)
            backdrop.SetActive(false);
        if (description != null)
            description.SetActive(false);
    }

    /// <summary>切换场景交互打开时的地区名称（如进入某区域后由场景逻辑调用）</summary>
    public void SetTitle(string text)
    {
        if (title != null)
            title.text = text;
    }

    /// <summary>
    /// 展示一个区域交互物的地区条目（点击区域交互物时由 AreaInteractiveObj 调用）
    /// 标题用区域配置的展示名 条目按区域里逐条配好的地区重建（副本与功能区可混排 由条目自己的 kind 决定）
    /// </summary>
    public void ShowArea(InteractiveObjConfig areaConfig)
    {
        if (areaConfig == null)
            return;
        shownArea = areaConfig;
        SetTitle(string.IsNullOrEmpty(areaConfig.title) ? "地区" : areaConfig.title);
        if (description != null)
            description.SetActive(false);
        RefreshList();
    }

    /// <summary>回到大厅默认列表（自动汇总当前开放的全部副本/商家/公会 不再限定在某个区域里）</summary>
    public void ShowLobby()
    {
        shownArea = null;
        SetTitle("大厅");
        if (description != null)
            description.SetActive(false);
        RefreshList();
    }

    //重建地点条目列表：区域模式按配置逐条建 大厅模式自动汇总 两者都用同一个 LocationItem 预制体
    private void RefreshList()
    {
        for (int i = entries.Count - 1; i >= 0; --i)
        {
            if (entries[i] != null)
                Destroy(entries[i]);
        }
        entries.Clear();

        List<LocationData> locations = shownArea != null ? CollectAreaLocations(shownArea) : CollectLocations();
        for (int i = 0; i < locations.Count; ++i)
        {
            LocationData data = locations[i];
            GameObject obj = Instantiate(itemPrefab, itemContainer);
            entries.Add(obj);

            LocationItem item = obj.GetComponent<LocationItem>();
            if (item != null)
            {
                if (item.locationName != null)
                    item.locationName.text = data.name;
                if (item.locationDescription != null)
                    item.locationDescription.text = data.intro;
                ApplyImage(item.locationImage, data.iconKey);
            }

            LocationData captured = data;
            //鼠标进入条目：激活描述框并显示额外信息；离开时收起
            UIItemUtil.AddHover(obj,
                () => ShowDescription(captured.extra),
                () => HideDescription());
            //点击条目：真正前往（没配点击行为的条目不绑点击 保持纯展示）
            //直接绑到条目上的 clickButton（预制体里已赋好）；未赋时回退到根对象查找以免静默失效
            if (captured.onClick != null)
            {
                if (item != null && item.clickButton != null)
                    item.clickButton.onClick.AddListener(() => captured.onClick());
                else
                    UIItemUtil.AddClick(obj, () => captured.onClick());
            }
        }
        scrollHelper.RefreshDelayed();
    }

    //副本节点树的节点数（配置缺失时按0展示）
    private static int DungeonNodeCount(DungeonConfig config) =>
        config != null && config.nodes != null ? config.nodes.Count : 0;

    //汇总当前可展示的地点（未开放的副本不展示 商家未开放同样跳过）
    private List<LocationData> CollectLocations()
    {
        List<LocationData> list = new List<LocationData>();

        foreach (var pair in TBConfigMgr.Instance.AllDungeons)
        {
            if (!DungeonMgr.Instance.IsDungeonOpen(pair.Key))
                continue;
            list.Add(new LocationData
            {
                name = pair.Value.name,
                //副本长度不再是固定的房间数：节点树的形状就是关卡长度（走到树尽头即通关 见 DungeonConfig.nodes）
                intro = $"节点 {DungeonNodeCount(pair.Value)} 个",
                extra = $"副本[{pair.Value.name}] 节点树共{DungeonNodeCount(pair.Value)}个节点",
                iconKey = string.IsNullOrEmpty(pair.Value.icon) ? "Icon/L_" + pair.Key : pair.Value.icon,
                onClick = () => EnterDungeon(pair.Key),
            });
        }

        foreach (var pair in TBConfigMgr.Instance.AllVendors)
        {
            if (!VendorMgr.Instance.IsVendorOpen(pair.Key))
                continue;
            list.Add(new LocationData
            {
                name = pair.Value.name,
                intro = pair.Value.tips,
                extra = string.IsNullOrEmpty(pair.Value.tips) ? pair.Value.name : pair.Value.tips,
                iconKey = pair.Key.ToString(),
            });
        }

        return list;
    }

    //汇总一个区域交互物配置的地区条目（副本与功能区共用 LocationItem 展示 由 kind 决定 refId 怎么解读）
    //只列当前已开放的地区：未解锁的副本/功能区直接不建条目（与大厅默认列表一致）
    private List<LocationData> CollectAreaLocations(InteractiveObjConfig area)
    {
        List<LocationData> list = new List<LocationData>();
        List<AreaLocationEntry> locations = area.locations;
        for (int i = 0; locations != null && i < locations.Count; ++i)
        {
            AreaLocationEntry entry = locations[i];
            if (entry == null || entry.refId == 0)
                continue;

            if (entry.kind == E_AreaLocationKind.Dungeon)
            {
                DungeonConfig dungeon = TBConfigMgr.Instance.GetDungeon(entry.refId);
                if (dungeon == null)
                    continue;
                int refId = entry.refId;
                //未开放的副本直接不建条目
                if (!DungeonMgr.Instance.IsDungeonOpen(refId))
                    continue;
                list.Add(new LocationData
                {
                    name = string.IsNullOrEmpty(entry.name) ? dungeon.name : entry.name,
                    intro = BuildIntro(entry.intro, $"节点 {DungeonNodeCount(dungeon)} 个"),
                    extra = $"副本[{dungeon.name}] 节点树共{DungeonNodeCount(dungeon)}个节点",
                    iconKey = string.IsNullOrEmpty(dungeon.icon) ? "Icon/L_" + refId : dungeon.icon,
                    onClick = () => EnterDungeon(refId),
                });
                continue;
            }

            FunctionalAreaConfig funcArea = TBConfigMgr.Instance.GetFunctionalArea(entry.refId);
            if (funcArea == null)
                continue;
            int areaId = entry.refId;
            //未开放的功能区同样直接不建条目
            if (!FunctionalAreaMgr.Instance.IsOpen(areaId))
                continue;
            list.Add(new LocationData
            {
                name = string.IsNullOrEmpty(entry.name) ? funcArea.name : entry.name,
                intro = BuildIntro(entry.intro, funcArea.tips),
                extra = string.IsNullOrEmpty(entry.intro) ? funcArea.tips : entry.intro,
                iconKey = string.IsNullOrEmpty(funcArea.icon) ? "Icon/L_" + areaId : funcArea.icon,
                onClick = () => EnterFunctionalArea(areaId),
            });
        }
        return list;
    }

    //条目上的简短介绍：配置里写了就用配置的 没写就用兜底文案
    private static string BuildIntro(string configured, string fallback)
    {
        return string.IsNullOrEmpty(configured) ? (fallback ?? string.Empty) : configured;
    }

    //进入副本：开放判定/组建派遣队伍/开副本全部收口在 SceneTravel（场景里的传送门走同一套 见其类注释）
    //本面板只负责“成功之后关掉自己”：失败时 SceneTravel 已给过系统提示 这里不必再提示也不必关面板（玩家还要看列表）
    private void EnterDungeon(int dungeonId)
    {
        if (!SceneTravel.EnterDungeon(dungeonId))
            return;
        //副本内的切场景不在UI这一侧：由场景层按房间自己的 sceneName 处理（与功能区不同 见 DungeonMgr.EnterRoom）
        UIMgr.Instance.HidePanel<LeftPanel>();
    }

    //进入功能区：判定/进入上报/按 sceneName 切场景同样收口在 SceneTravel（sceneName 留空即不切场景 仅切UI页签）
    //HidePanel 从原先的“切场景之前”挪到了“切场景之后”是安全的：LoadSceneAsyn 只是广播 E_SceneLeaving 并启动协程
    //场景真正卸载在后续帧 且 UIMgr 的 Canvas/UICamera/EventSystem 跨场景常驻 关面板不受影响
    private void EnterFunctionalArea(int areaId)
    {
        if (!SceneTravel.EnterFunctionalArea(areaId))
            return;
        UIMgr.Instance.HidePanel<LeftPanel>();
    }

    //鼠标指向条目时的额外信息显示
    private void ShowDescription(string text)
    {
        if (description == null)
            return;
        description.SetActive(true);
        if (descriptionText != null)
            descriptionText.text = text;
    }

    private void HideDescription()
    {
        if (description != null)
            description.SetActive(false);
    }

    //按资源键加载地点图片（加载失败沿用预制体上的默认图 不中断展示）
    private static void ApplyImage(Image image, string iconKey)
    {
        if (image == null || string.IsNullOrEmpty(iconKey))
            return;
        Sprite sprite = ResMgr.Instance.Load<Sprite>(iconKey.Contains("/") ? iconKey : $"Icon/L_{iconKey}");
        if (sprite != null)
            image.sprite = sprite;
    }
}

using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using TBGame;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// 右侧背包/装备面板的打开来源页签（由TitlePanel决定）
/// </summary>
public enum E_RightTab
{
    /// <summary>装备页签：展示选中角色装备箱中未穿戴的装备</summary>
    Equipment,
    /// <summary>饰品页签：展示仓库中未穿戴的饰品</summary>
    Accessory,
    /// <summary>道具页签：展示仓库中未携带的消耗品</summary>
    Consumable,
    /// <summary>材料页签：展示仓库中全部材料与贵重物品</summary>
    Material,
    /// <summary>贩卖装备页签：窗口同装备页签 无穿戴/替换 useItem即卖出</summary>
    SellEquipment,
    /// <summary>贩卖饰品页签：useItem即卖出</summary>
    SellAccessory,
    /// <summary>贩卖道具页签：useItem即卖出</summary>
    SellConsumable,
    /// <summary>贩卖材料页签：useItem即卖出</summary>
    SellMaterial,
    /// <summary>锻造装备页签：useItem把选中装备放入锻造队列</summary>
    ForgeEquipment,
    /// <summary>添加锻造材料页签：升级改造与合成共用 useItem把材料加入队列（不必先放入装备）</summary>
    ForgeMaterial,
    /// <summary>修复装备页签：useItem对选中装备执行保养修复</summary>
    FixEquipment,
    /// <summary>战利品页签：展示副本战利品背包 useItem即丢弃该格战利品</summary>
    Loot,
}

/// <summary>
/// 右侧面板（装备/饰品/道具/材料/贩卖/锻造/修复/战利品多种模式共用 由TitlePanel打开时的页签决定模式）
/// 条目采用切页式展示：每页16个条目位置 超过16个过页处理 左右按钮循环翻页；
/// 条目为单选逻辑（再次点击取消选择），选中后按当前模式激活对应操作按钮：
/// 大厅模式沿用 wear穿上/携带 turn同部位替换；卖出按钮（drop）仅在当前商家收购玩家东西时激活；
/// useItem为多场景功能按钮：贩卖页签=卖出 锻造页签=放入队列 修复页签=保养 战利品页签=丢弃；
/// money显示玩家当前持有的金币数量
/// </summary>
public class RightPanel : BasePanel
{
    public Transform selectionBox;
    public Transform character1;
    public Transform character2;
    public Transform character3;
    public Transform character4;
    public Transform character5;
    public Transform loot;
    public Transform materials;
    public Transform preciousStuff;

    public TextMeshProUGUI numberOfPages;
    public Button toTheLeft;
    public Button toTheRight;

    public Transform container;
    public Transform checkBox;

    public Transform exit;
    public Transform drop;
    public Transform wear;
    public Transform turn;
    public Transform useItem;

    public GameObject itemPrefab;

    public TextMeshProUGUI money;

    //每一页的条目位置数量
    private const int PageSlots = 16;

    //一个展示条目对应的数据
    private class EntryData
    {
        /// <summary>装备/饰品实例（装备/饰品类页签使用）</summary>
        public EquipInstance equip;

        /// <summary>道具组（道具/材料类页签使用）</summary>
        public ItemStack stack;

        /// <summary>该装备在角色装备箱页签内的格子下标（装备箱来源的页签使用）</summary>
        public int boxIndex;

        /// <summary>战利品格子（战利品页签使用）</summary>
        public LootSlot lootSlot;

        /// <summary>战利品格子下标（战利品页签使用）</summary>
        public int lootIndex;
    }

    //当前模式与展示状态
    private E_RightTab tab;
    private int memberIndex;
    private bool showValuable;
    private int pageIndex;
    private int selectedIndex = -1;

    //当前页签的全部条目数据与本页创建的条目实例
    private readonly List<EntryData> entries = new List<EntryData>();
    private readonly List<GameObject> pageItems = new List<GameObject>();

    //角色切页与材料子页签的Toggle缓存
    private readonly List<Toggle> characterToggles = new List<Toggle>();
    private Toggle materialsToggle;
    private Toggle valuableToggle;

    //程序内部刷新切页状态时屏蔽回调 避免递归刷新
    private bool muteToggle;

    //悬停额外提示的进行中协程
    private Coroutine hoverRoutine;

    //BagItem预制体的默认图标（首次使用时缓存 复用池实例前还原 避免旧图标残留）
    private static Sprite defaultItemIcon;
    private static bool defaultIconCached;

    protected override void Awake()
    {
        base.Awake();

        //角色切页：获取各角色页签父对象下（包括子对象）的Toggle 实现选中切换角色
        Transform[] charTransforms = { character1, character2, character3, character4, character5 };
        for (int i = 0; i < charTransforms.Length; ++i)
        {
            Toggle toggle = charTransforms[i] != null ? charTransforms[i].GetComponentInChildren<Toggle>(true) : null;
            characterToggles.Add(toggle);
            if (toggle == null)
                continue;
            int index = i;
            toggle.onValueChanged.AddListener((isOn) => OnCharacterToggle(index, isOn));
        }

        //材料页签的子页签：材料 / 贵重物品
        materialsToggle = materials != null ? materials.GetComponentInChildren<Toggle>(true) : null;
        valuableToggle = preciousStuff != null ? preciousStuff.GetComponentInChildren<Toggle>(true) : null;
        if (materialsToggle != null)
            materialsToggle.onValueChanged.AddListener((isOn) => OnMaterialTabToggle(false, isOn));
        if (valuableToggle != null)
            valuableToggle.onValueChanged.AddListener((isOn) => OnMaterialTabToggle(true, isOn));

        toTheLeft.onClick.AddListener(() => TurnPage(-1));
        toTheRight.onClick.AddListener(() => TurnPage(1));
        //exit/drop/wear/turn/useItem字段指向按钮所在的父容器 点击回调绑到容器下的Button上
        BindChildButton(exit, OnExit);
        BindChildButton(drop, () => RunOperation(OnDrop));
        BindChildButton(wear, () => RunOperation(OnWear));
        BindChildButton(turn, () => RunOperation(OnTurn));
        BindChildButton(useItem, () => RunOperation(OnUseItem));

        checkBox.gameObject.SetActive(false);

        //金币可能在本面板显示期间被购买/卖出/事件改写 故订阅货币变化即时刷新显示（广播源见 Warehouse.AddGold/SpendGold）
        //本面板 HidePanel 默认不销毁 在 Awake 订阅一次即长期有效 不随 ShowMe/HideMe 反复加减
        EventCenter.Instance.AddEventListener(WorldEventType.MoneyChange, RefreshMoney);
    }

    //退订：EventCenter 常驻单例 而本面板有可能被销毁式隐藏（HidePanel 传 isDestory=true）
    //不退订的话它持有的委托会在下次广播时访问已销毁的对象抛 MissingReferenceException
    private void OnDestroy()
    {
        EventCenter.Instance.RemoveEventListener(WorldEventType.MoneyChange, RefreshMoney);
    }

    //仅刷新金币文本（供货币变化广播调用 不重建条目/翻页 对隐藏中的面板也安全）
    private void RefreshMoney()
    {
        if (money == null)
            return;
        money.text = TeamMgr.Instance.Gold.ToString();
        //金币文本带ContentSizeFitter、与图标同处一个横向布局组：立即重建布局
        //避免打开面板的第一帧数字与相邻金币图标重叠（常规布局重建要等下一帧才发生）
        LayoutRebuilder.ForceRebuildLayoutImmediate(money.rectTransform);
    }

    public override void ShowMe()
    {
        tab = TitlePanel.LastRightTab;
        memberIndex = 0;
        showValuable = false;
        pageIndex = 0;
        selectedIndex = -1;
        checkBox.gameObject.SetActive(false);
        RefreshAll();
    }

    public override void HideMe()
    {
        TipPanel.HoverHide(ref hoverRoutine, this);
    }

    #region 模式判定

    //当前页签是否为贩卖类
    private bool IsSellTab()
    {
        return tab == E_RightTab.SellEquipment || tab == E_RightTab.SellAccessory
            || tab == E_RightTab.SellConsumable || tab == E_RightTab.SellMaterial;
    }

    //当前页签的数据是否来自角色装备箱（需要角色切页）
    private bool IsEquipBoxTab()
    {
        return tab == E_RightTab.Equipment || tab == E_RightTab.SellEquipment
            || tab == E_RightTab.ForgeEquipment || tab == E_RightTab.FixEquipment;
    }

    //当前是否具备卖出能力（收购台由当前商家推导得出 buyRate>0 即启用）
    private static bool InSellContext()
    {
        TradeCounter counter = GameRuntime.CurrentTradeCounter;
        return counter != null && counter.Enabled;
    }

    #endregion

    #region 刷新与展示

    //按当前模式整体刷新（页签控件状态 → 金币 → 条目数据 → 当前页渲染 → 按钮状态）
    private void RefreshAll()
    {
        //角色切页控件：装备箱来源与饰品/道具页签显示；材料/锻造材料/战利品页签隐藏
        bool showCharBox = tab != E_RightTab.Material && tab != E_RightTab.ForgeMaterial
            && tab != E_RightTab.Loot;
        //materials/preciousStuff 是 selectionBox 的子对象 只要材料子页签需要显示 selectionBox 就必须保持激活
        //（否则父对象失活会连带隐藏子页签 表现为材料页签下看不到材料/贵重物品两个子页签）
        bool showMaterialTabs = tab == E_RightTab.Material;
        selectionBox.gameObject.SetActive(showCharBox || showMaterialTabs);
        //材料/贵重品子页签仅材料页签显示（战利品页签不显示任何子页签）
        materials.gameObject.SetActive(showMaterialTabs);
        preciousStuff.gameObject.SetActive(showMaterialTabs);

        //货币数量展示
        RefreshMoney();

        muteToggle = true;
        IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
        for (int i = 0; i < characterToggles.Count; ++i)
        {
            if (characterToggles[i] == null)
                continue;
            //角色不足五个时多余的切页失活；材料/锻造材料/战利品页签下整排角色切页隐藏（此时 selectionBox 仅承载材料子页签）
            Transform charParent = GetCharacterParent(i);
            if (charParent != null)
                charParent.gameObject.SetActive(showCharBox && i < members.Count);
            characterToggles[i].isOn = i == memberIndex;
        }
        if (materialsToggle != null)
            materialsToggle.isOn = !showValuable;
        if (valuableToggle != null)
            valuableToggle.isOn = showValuable;
        muteToggle = false;

        RebuildEntries();
        RenderPage();
        UpdateActionButtons();
    }

    private Transform GetCharacterParent(int index)
    {
        switch (index)
        {
            case 0: return character1;
            case 1: return character2;
            case 2: return character3;
            case 3: return character4;
            default: return character5;
        }
    }

    //按当前页签与角色收集要展示的全部条目
    private void RebuildEntries()
    {
        entries.Clear();
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        switch (tab)
        {
            case E_RightTab.Equipment:
            case E_RightTab.SellEquipment:
            case E_RightTab.ForgeEquipment:
            case E_RightTab.FixEquipment:
                //当前选中角色装备箱中未穿戴的装备
                if (member != null)
                {
                    IReadOnlyList<EquipInstance> equips = TeamMgr.Instance.EquipBox.GetEquips(member.Config.id);
                    for (int i = 0; i < equips.Count; ++i)
                        entries.Add(new EntryData { equip = equips[i], boxIndex = i });
                }
                break;
            case E_RightTab.Accessory:
            case E_RightTab.SellAccessory:
                //仓库中未穿戴的饰品
                IReadOnlyList<EquipInstance> trinkets = TeamMgr.Instance.Warehouse.Trinkets;
                for (int i = 0; i < trinkets.Count; ++i)
                    entries.Add(new EntryData { equip = trinkets[i] });
                break;
            case E_RightTab.Consumable:
            case E_RightTab.SellConsumable:
                //仓库中未携带的消耗品
                AddStacksOfType(E_TBItemType.Consumable);
                break;
            case E_RightTab.Material:
                //仓库中全部材料或贵重物品（按子页签切换）
                AddStacksOfType(showValuable ? E_TBItemType.Valuable : E_TBItemType.Material);
                break;
            case E_RightTab.SellMaterial:
            case E_RightTab.ForgeMaterial:
                //仓库中全部材料（贵重品不参与贩卖/锻造）
                AddStacksOfType(E_TBItemType.Material);
                break;
            case E_RightTab.Loot:
                //副本战利品背包当前拿取的全部内容
                LootBag bag = DungeonMgr.Instance.LootBag;
                if (bag != null)
                {
                    for (int i = 0; i < bag.Slots.Count; ++i)
                        entries.Add(new EntryData { lootSlot = bag.Slots[i], lootIndex = i });
                }
                break;
        }
    }

    private void AddStacksOfType(E_TBItemType type)
    {
        IReadOnlyList<ItemStack> stacks = TeamMgr.Instance.Warehouse.ItemStacks;
        for (int i = 0; i < stacks.Count; ++i)
        {
            TBItemConfig config = TBConfigMgr.Instance.GetItem(stacks[i].ItemId);
            if (config != null && config.type == type)
                entries.Add(new EntryData { stack = stacks[i] });
        }
    }

    //渲染当前页：16个条目位置 不足的位置失活占位（保持网格布局）
    private void RenderPage()
    {
        for (int i = pageItems.Count - 1; i >= 0; --i)
        {
            if (pageItems[i] != null)
                GameObjectPool.Release(pageItems[i]);
        }
        pageItems.Clear();

        int pageCount = Mathf.Max(1, Mathf.CeilToInt(entries.Count / (float)PageSlots));
        pageIndex = Mathf.Clamp(pageIndex, 0, pageCount - 1);
        numberOfPages.text = $"{pageIndex + 1}/{pageCount}";

        int start = pageIndex * PageSlots;
        for (int slot = 0; slot < PageSlots; ++slot)
        {
            int index = start + slot;
            if (index >= entries.Count)
                continue;
            GameObject obj = GameObjectPool.Get(itemPrefab, container);
            pageItems.Add(obj);
            BagItem bagItem = obj.GetComponent<BagItem>();
            ResetItemVisuals(bagItem);
            FillItem(bagItem, entries[index]);
            int captured = index;
            GameObject capturedObj = obj;
            UIItemUtil.AddClick(obj, () => SelectEntry(captured, capturedObj));
            UIItemUtil.AddHover(obj, () => OnItemEnter(captured), OnItemExit);
        }
    }

    //复用池实例前还原视觉状态（图标回到预制体默认图）
    private static void ResetItemVisuals(BagItem bagItem)
    {
        if (bagItem == null || bagItem.icon == null)
            return;
        if (!defaultIconCached)
        {
            defaultItemIcon = bagItem.icon.sprite;
            defaultIconCached = true;
        }
        bagItem.icon.sprite = defaultItemIcon;
    }

    //填充一个BagItem条目（图标/名称/组数量）
    private void FillItem(BagItem bagItem, EntryData entry)
    {
        if (bagItem == null)
            return;
        string itemName;
        string iconPath = null;
        int stackCount = 0;
        if (entry.equip != null)
        {
            itemName = entry.equip.Name;
            iconPath = entry.equip.Icon;
        }
        else if (entry.lootSlot != null)
        {
            //战利品格子：装备格显示实例名 道具格显示配置名与组数量
            if (entry.lootSlot.IsEquip)
            {
                itemName = entry.lootSlot.Equip.Name;
                iconPath = entry.lootSlot.Equip.Icon;
            }
            else
            {
                TBItemConfig config = TBConfigMgr.Instance.GetItem(entry.lootSlot.ItemId);
                itemName = config != null ? config.name : entry.lootSlot.ItemId.ToString();
                iconPath = config != null ? config.icon : null;
                stackCount = entry.lootSlot.Count;
            }
        }
        else
        {
            TBItemConfig config = TBConfigMgr.Instance.GetItem(entry.stack.ItemId);
            itemName = config != null ? config.name : entry.stack.ItemId.ToString();
            iconPath = config != null ? config.icon : null;
            stackCount = entry.stack.Count;
        }
        if (bagItem.itemName != null)
            bagItem.itemName.text = itemName;
        //图标：配置了图标路径才加载替换 否则沿用预制体默认图
        if (bagItem.icon != null && !string.IsNullOrEmpty(iconPath))
        {
            Sprite sprite = ResMgr.Instance.Load<Sprite>(iconPath);
            if (sprite != null)
                bagItem.icon.sprite = sprite;
        }
        //数量角标：道具组条目激活显示一组个数
        if (bagItem.countObj != null)
        {
            bool showCount = stackCount > 0;
            bagItem.countObj.SetActive(showCount);
            if (showCount)
            {
                TextMeshProUGUI countText = bagItem.countObj.GetComponentInChildren<TextMeshProUGUI>(true);
                if (countText != null)
                    countText.text = stackCount.ToString();
            }
        }
    }

    #endregion

    #region 选中与按钮状态

    //点击条目：单选逻辑 再次点击同一条目取消选择
    private void SelectEntry(int index, GameObject itemObj)
    {
        if (selectedIndex == index)
        {
            selectedIndex = -1;
            checkBox.gameObject.SetActive(false);
        }
        else
        {
            selectedIndex = index;
            //checkBox移动到与条目相同的位置
            checkBox.position = itemObj.transform.position;
            checkBox.gameObject.SetActive(true);
        }
        UpdateActionButtons();
    }

    private EntryData GetSelected()
    {
        if (selectedIndex < 0 || selectedIndex >= entries.Count)
            return null;
        return entries[selectedIndex];
    }

    //按当前模式与选中条目激活/失活操作按钮
    //大厅四类页签：穿戴/替换按钮 + 卖出按钮（仅当前商家收购时激活）
    //贩卖/锻造/修复/战利品页签：统一由useItem承担功能 其余按钮不激活
    private void UpdateActionButtons()
    {
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        EntryData sel = GetSelected();

        if (IsSellTab() || tab == E_RightTab.ForgeEquipment || tab == E_RightTab.ForgeMaterial
            || tab == E_RightTab.FixEquipment || tab == E_RightTab.Loot)
        {
            SetParentVisible(wear, false);
            SetParentVisible(turn, false);
            SetParentVisible(drop, false);
            SetParentVisible(useItem, sel != null && CanUseItem(sel));
            return;
        }

        SetParentVisible(useItem, false);
        //卖出按钮（原丢弃功能）只在当前商家收购玩家东西时激活
        SetParentVisible(drop, sel != null && InSellContext());
        SetParentVisible(wear, sel != null && CanWear(member, sel));
        SetParentVisible(turn, sel != null && tab == E_RightTab.Equipment && CanTurn(member, sel));
    }

    //按钮显隐统一切换其父容器（字段指向的就是按钮所在的父对象 只切按钮自身会留下父容器的底图）
    private static void SetParentVisible(Transform parent, bool visible)
    {
        if (parent != null && parent.gameObject.activeSelf != visible)
            parent.gameObject.SetActive(visible);
    }

    //把点击回调绑到父容器下的Button上（容器下找不到Button时给警告 便于排查预制体接线遗漏）
    private static void BindChildButton(Transform parent, UnityAction onClick)
    {
        Button btn = parent != null ? parent.GetComponentInChildren<Button>(true) : null;
        if (btn == null)
        {
            Debug.LogWarning($"[右侧面板] {(parent != null ? parent.name : "null")} 下找不到Button控件");
            return;
        }
        btn.onClick.AddListener(onClick);
    }

    //useItem在当前页签下是否可用
    private bool CanUseItem(EntryData sel)
    {
        switch (tab)
        {
            case E_RightTab.ForgeEquipment:
                return GameRuntime.ForgeTabsOpen && !GameRuntime.ForgeQueue.HasEquip;
            case E_RightTab.ForgeMaterial:
                return GameRuntime.ForgeTabsOpen;
            case E_RightTab.FixEquipment:
                //有耐久损耗的装备才值得修复
                return sel.equip != null && sel.equip.MaxDurability > 0 && sel.equip.Durability < sel.equip.MaxDurability;
            default:
                return true;
        }
    }

    private bool CanWear(PlayerUnit member, EntryData sel)
    {
        if (member == null)
            return false;
        switch (tab)
        {
            case E_RightTab.Equipment:
                //对应部位为空位且可穿戴（等级/专属）时才显示
                return !HasPartEquipped(member, sel.equip.Part) && member.CanWear(sel.equip);
            case E_RightTab.Accessory:
                //身上还有饰品空位 且没有穿戴同款饰品
                if (member.Trinkets.Count >= PlayerUnit.MaxTrinketCount)
                    return false;
                for (int i = 0; i < member.Trinkets.Count; ++i)
                {
                    if (member.Trinkets[i].ConfigId == sel.equip.ConfigId)
                        return false;
                }
                return true;
            case E_RightTab.Consumable:
                //身上还有道具空位
                return !member.Bag.IsFull;
            default:
                return false;
        }
    }

    private bool CanTurn(PlayerUnit member, EntryData sel)
    {
        if (member == null || sel.equip == null)
            return false;
        //对应部位已穿戴装备才显示替换
        return HasPartEquipped(member, sel.equip.Part) && member.CanWear(sel.equip);
    }

    private static bool HasPartEquipped(PlayerUnit member, E_EquipPart part)
    {
        for (int i = 0; i < member.Equips.Count; ++i)
        {
            if (member.Equips[i].Part == part)
                return true;
        }
        return false;
    }

    private static EquipInstance FindWornOfPart(PlayerUnit member, E_EquipPart part)
    {
        for (int i = 0; i < member.Equips.Count; ++i)
        {
            if (member.Equips[i].Part == part)
                return member.Equips[i];
        }
        return null;
    }

    #endregion

    #region 按钮行为

    private void RunOperation(UnityAction action)
    {
        if (!SceneInputGate.CanOperateUI || !SaveMgr.Instance.BeginOperation("物品操作")) return;
        try { action(); }
        catch (System.Exception e) { SaveMgr.Instance.MarkOperationFault(e); }
    }

    private void OnExit()
    {
        UIMgr.Instance.HidePanel<RightPanel>();
        UIMgr.Instance.ShowPanel<TitlePanel>(E_UILayer.Middle);
    }

    //卖出按钮（原丢弃）：仅在当前商家收购时激活 行为等同贩卖页签的useItem
    private void OnDrop()
    {
        if (!InSellContext())
            return;
        TrySellSelected();
    }

    //useItem多功能按钮：贩卖页签=卖出 锻造页签=放入队列 修复页签=保养 战利品页签=丢弃
    private void OnUseItem()
    {
        EntryData sel = GetSelected();
        if (sel == null)
            return;
        switch (tab)
        {
            case E_RightTab.SellEquipment:
            case E_RightTab.SellAccessory:
            case E_RightTab.SellConsumable:
            case E_RightTab.SellMaterial:
                TrySellSelected();
                return;
            case E_RightTab.ForgeEquipment:
                AddEquipToForgeQueue(sel);
                break;
            case E_RightTab.ForgeMaterial:
                AddMaterialToForgeQueue(sel);
                break;
            case E_RightTab.FixEquipment:
                MaintainSelected(sel);
                break;
            case E_RightTab.Loot:
                //丢弃该格战利品
                DungeonMgr.Instance.LootBag.RemoveSlotAt(sel.lootIndex);
                AfterChange();
                break;
        }
    }

    //卖出选中的条目（按页签走对应的收购接口）
    private void TrySellSelected()
    {
        EntryData sel = GetSelected();
        TradeCounter counter = GameRuntime.CurrentTradeCounter;
        if (sel == null || counter == null || !counter.Enabled)
            return;
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        bool sold;
        switch (tab)
        {
            case E_RightTab.SellEquipment:
            case E_RightTab.Equipment:
                sold = member != null && TradeMgr.Instance.SellBoxEquip(member.Config.id, sel.boxIndex, counter);
                break;
            case E_RightTab.SellAccessory:
            case E_RightTab.Accessory:
                sold = TradeMgr.Instance.SellWarehouseTrinket(sel.equip, counter);
                break;
            default:
                sold = TradeMgr.Instance.SellWarehouseItem(sel.stack.ItemId, counter);
                break;
        }
        if (!sold)
        {
            if (TipPanel.Instance != null)
                TipPanel.Instance.ShowSystemTip($"[{counter.VendorName}]不收这件东西");
            return;
        }
        AfterChange();
    }

    //锻造装备页签：把选中装备从装备箱取出放入锻造队列（队列已有装备时旧的放回箱内）
    private void AddEquipToForgeQueue(EntryData sel)
    {
        if (!GameRuntime.ForgeTabsOpen || sel.equip == null) return;
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        int owner = sel.equip.Kind == E_EquipKind.Trinket ? 0 : member?.Config.id ?? 0;
        if (!GameRuntime.ForgeQueue.DepositEquip(sel.equip, owner, sel.boxIndex))
            TipPanel.Instance?.ShowSystemTip("投放失败，请先拾回已投放的装备或饰品，并检查商家服务");
        AfterChange();
    }

    //锻造材料页签：从仓库取一份材料放入锻造队列（升级改造与合成共用 不必先放入装备）
    private void AddMaterialToForgeQueue(EntryData sel)
    {
        if (!GameRuntime.ForgeTabsOpen || sel.stack == null) return;
        if (!GameRuntime.ForgeQueue.DepositMaterial(sel.stack.ItemId))
            TipPanel.Instance?.ShowSystemTip("材料投放失败，请检查库存和商家服务");
        AfterChange();
    }

    //修复装备页签：交给当前场景的商家执行保养
    private void MaintainSelected(EntryData sel)
    {
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        if (member == null || sel.equip == null)
            return;
        if (GameRuntime.CurrentVendorId == 0)
        {
            if (TipPanel.Instance != null)
                TipPanel.Instance.ShowSystemTip("当前场景不提供装备修复服务");
            return;
        }
        VendorInstance vendor = VendorMgr.Instance.GetVendor(GameRuntime.CurrentVendorId);
        if (vendor == null || !vendor.Maintain(member.Config.id, sel.boxIndex))
        {
            if (TipPanel.Instance != null)
                TipPanel.Instance.ShowSystemTip("修复失败（材料或金币不足）");
            return;
        }
        AfterChange();
    }

    private void OnWear()
    {
        EntryData sel = GetSelected();
        if (sel == null)
            return;
        switch (tab)
        {
            case E_RightTab.Equipment:
                TeamMgr.Instance.EquipFromBox(memberIndex, sel.boxIndex);
                break;
            case E_RightTab.Accessory:
                TeamMgr.Instance.EquipTrinketFromWarehouse(memberIndex, sel.equip);
                break;
            case E_RightTab.Consumable:
                TeamMgr.Instance.TakeItemFromWarehouse(memberIndex, sel.stack.ItemId);
                break;
        }
        AfterChange();
    }

    private void OnTurn()
    {
        EntryData sel = GetSelected();
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        if (sel == null || member == null || sel.equip == null)
            return;
        //把身上同部位的装备与箱内选中的装备互换（换下的放回箱内原格子）
        EquipInstance worn = FindWornOfPart(member, sel.equip.Part);
        if (worn != null)
            TeamMgr.Instance.SwapEquipWithBox(memberIndex, sel.boxIndex, worn);
        AfterChange();
    }

    //任意一次操作后：取消选中并整体刷新
    private void AfterChange()
    {
        selectedIndex = -1;
        checkBox.gameObject.SetActive(false);
        RefreshAll();
    }

    #endregion

    #region 切页与翻页

    //切换选中角色（装备箱来源页签展示不同角色的装备箱 饰品/道具页签切换操作对象）
    private void OnCharacterToggle(int index, bool isOn)
    {
        if (muteToggle || !isOn || index == memberIndex)
            return;
        memberIndex = index;
        pageIndex = 0;
        selectedIndex = -1;
        checkBox.gameObject.SetActive(false);
        RefreshAll();
    }

    //材料页签的子页签切换（材料 ↔ 贵重物品）
    private void OnMaterialTabToggle(bool valuable, bool isOn)
    {
        if (muteToggle || !isOn || showValuable == valuable)
            return;
        showValuable = valuable;
        pageIndex = 0;
        selectedIndex = -1;
        checkBox.gameObject.SetActive(false);
        RefreshAll();
    }

    //向前/向后循环翻页
    private void TurnPage(int delta)
    {
        int pageCount = Mathf.Max(1, Mathf.CeilToInt(entries.Count / (float)PageSlots));
        pageIndex = (pageIndex + delta) % pageCount;
        if (pageIndex < 0)
            pageIndex += pageCount;
        selectedIndex = -1;
        checkBox.gameObject.SetActive(false);
        RenderPage();
        UpdateActionButtons();
    }

    #endregion

    #region 悬停额外提示（当前先支持BagItem物品信息）

    private void OnItemEnter(int index)
    {
        if (index < 0 || index >= entries.Count)
            return;
        EntryData entry = entries[index];
        StringBuilder tips = new StringBuilder();
        EquipInstance equip = entry.equip != null ? entry.equip : (entry.lootSlot != null ? entry.lootSlot.Equip : null);
        if (equip != null)
        {
            EquipConfig config = equip.Config;
            tips.Append(config.name);
            if (!string.IsNullOrEmpty(config.tips))
                tips.Append('\n').Append(config.tips);
            //属性加成
            for (int i = 0; i < config.bonuses.Count; ++i)
            {
                EquipBonus bonus = config.bonuses[i];
                tips.Append('\n').Append(AttributeName(bonus.attributeType))
                    .Append(bonus.value >= 0 ? " +" : " ").Append(bonus.value);
            }
            //耐久（仅装备类）
            if (equip.MaxDurability > 0)
                tips.Append('\n').Append($"耐久 {equip.Durability}/{equip.MaxDurability}");
            tips.Append('\n').Append($"需求等级 {config.requireLevel}");
        }
        else
        {
            int itemId = entry.stack != null ? entry.stack.ItemId : (entry.lootSlot != null ? entry.lootSlot.ItemId : 0);
            TBItemConfig config = TBConfigMgr.Instance.GetItem(itemId);
            if (config != null)
            {
                tips.Append(config.name);
                if (!string.IsNullOrEmpty(config.tips))
                    tips.Append('\n').Append(config.tips);
            }
        }
        //贩卖场景补充商家出价
        if (InSellContext())
        {
            int price = entry.equip != null
                ? TradeMgr.Instance.GetEquipPrice(entry.equip, GameRuntime.CurrentTradeCounter)
                : TradeMgr.Instance.GetItemPrice(entry.stack != null ? entry.stack.ItemId : (entry.lootSlot != null && !entry.lootSlot.IsEquip ? entry.lootSlot.ItemId : 0), GameRuntime.CurrentTradeCounter);
            tips.Append('\n').Append(price > 0 ? $"收购价 {price}金币" : "本店不收");
        }
        TipPanel.HoverShow(this, tips.ToString(), ref hoverRoutine);
    }

    private void OnItemExit()
    {
        TipPanel.HoverHide(ref hoverRoutine, this);
    }

    private static string AttributeName(E_AttributeType type)
    {
        switch (type)
        {
            case E_AttributeType.Stamina: return "体力";
            case E_AttributeType.Life: return "生命";
            case E_AttributeType.Mana: return "法力";
            default: return "速度";
        }
    }

    #endregion
}

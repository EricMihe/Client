using System.Collections.Generic;
using TMPro;
using TBGame;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 角色面板（展示选中角色的立绘/名称/等级经验，并在三个子切页间切换）
/// 角色切页与RightPanel同样通过selectionBox下各角色子对象的Toggle实现；信息子切页由左右按钮循环切换：
/// Content1 基础属性：attributeInformation 展示属性文字，clothing/weapons/accessorie1/accessorie2/prop1~prop8
///   为预制体上预置的BagItem装备条目（分别显示当前角色穿戴携带的服装/武器/饰品/道具），点击对应条目脱下并放回装备箱/仓库；
/// Content2 角色技能（临时技能）：characterItemPrefab 动态创建到 Content2 下的 Content 子对象，点击条目升级该技能；
/// Content3 角色特殊招式：同样用 characterItemPrefab 创建到 Content3 下的 Content 子对象，点击条目升级；
/// departure/standby（字段指向按钮所在父容器）：未派遣时显示 departure 点击派遣（人数已满时经 systemTip 提示且不生效），
///   已派遣时隐藏 departure 显示 standby，点击 standby 退下派遣进入“暂时离队（待命）”；
/// statusDisplay1/2/3 分别对应 已派遣 / 未派遣 / 暂时离队 三种状态
/// </summary>
public class CharacterPanel : BasePanel
{
    public Image characterImage;
    public TextMeshProUGUI characterName;
    public TextMeshProUGUI levelText;
    public Slider expSlider;
    public TextMeshProUGUI expText;
    public TextMeshProUGUI nameOfPages;

    public Button toTheLeft;
    public Button toTheRight;
    public Transform pageContent;

    public Transform selectionBox;
    public Transform character1;
    public Transform character2;
    public Transform character3;
    public Transform character4;
    public Transform character5;

    public Transform exit;
    public Transform departure;
    public Transform standby;

    public Transform content1;
    public Transform content2;
    public Transform content3;

    public TextMeshProUGUI attributeInformation;
    public Transform clothing,
    weapons,
    accessorie1,
    accessorie2;
    public Transform prop1,
    prop2,
    prop3,
    prop4,
    prop5,
    prop6,
    prop7,
    prop8;
    public GameObject bagItemPrefab;
    public GameObject characterItemPrefab;

    public GameObject statusDisplay1;
    public GameObject statusDisplay2;
    public GameObject statusDisplay3;

    //三个信息页签的名称
    private static readonly string[] PageNames = { "基础属性", "角色技能", "角色特殊招式" };

    //道具栏（prop1~prop8 默认激活前四个 携带更多时依次激活后续栏位）
    private Transform[] propSlots;

    //角色切页的Toggle缓存
    private readonly List<Toggle> characterToggles = new List<Toggle>();

    //动态创建的技能/招式条目实例（切换页签或隐藏面板时统一回池）
    private readonly List<GameObject> skillItems = new List<GameObject>();

    //动态创建的装备/饰品/道具BagItem条目实例（重建属性页或隐藏面板时统一回池）
    private readonly List<GameObject> equipItems = new List<GameObject>();

    //BagItem预制体默认图标（首次使用时缓存 复用池实例前还原 避免旧图标残留）
    private Sprite bagItemDefaultIcon;
    private bool bagItemDefaultCached;

    //Content2/Content3 下的 Content 子对象（技能/招式条目的父位置 首次使用时查找并缓存）
    private Transform skillRoot;
    private Transform specialRoot;

    //当前选中的角色下标与信息页签下标
    private int memberIndex;
    private int pageIndex;

    //程序内部刷新切页状态时屏蔽回调
    private bool muteToggle;

    //技能/招式条目悬停提示的延迟协程（鼠标进入时启动 离开时停止）
    private Coroutine skillHoverRoutine;

    protected override void Awake()
    {
        base.Awake();

        propSlots = new[] { prop1, prop2, prop3, prop4, prop5, prop6, prop7, prop8 };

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

        toTheLeft.onClick.AddListener(() => TurnPage(-1));
        toTheRight.onClick.AddListener(() => TurnPage(1));

        //exit/departure/standby 字段均指向按钮所在父容器 点击回调绑到容器下的Button上（与RightPanel同一范式）
        BindChildButton(exit, OnExit);
        BindChildButton(departure, OnDispatch);
        BindChildButton(standby, OnStandby);

        //装备/饰品/道具的脱下点击不再绑在固定栏位上：属性页按当前角色实时在各栏位容器下动态创建BagItem条目 点击创建出的条目脱下（见 BuildAttributePage）
    }

    public override void ShowMe()
    {
        memberIndex = 0;
        pageIndex = 0;
        RefreshAll();
    }

    public override void HideMe()
    {
        ReleaseSkillItems();
        ReleaseEquipItems();
    }

    //整体刷新：角色切页状态 → 立绘/名称/等级经验/页签名 → 子页显隐与内容 → 派遣按钮与状态展示
    private void RefreshAll()
    {
        muteToggle = true;
        IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
        for (int i = 0; i < characterToggles.Count; ++i)
        {
            if (characterToggles[i] == null)
                continue;
            Transform charParent = GetCharacterParent(i);
            if (charParent != null)
                charParent.gameObject.SetActive(i < members.Count);
            characterToggles[i].isOn = i == memberIndex;
        }
        muteToggle = false;

        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        if (member == null)
            return;

        characterName.text = member.Name;
        nameOfPages.text = PageNames[pageIndex];

        //立绘：按角色配置ID约定路径加载 没有对应图则沿用预制体默认图
        Sprite portrait = ResMgr.Instance.Load<Sprite>($"Icon/{member.Config.id}");
        if (portrait != null && characterImage != null)
            characterImage.sprite = portrait;

        RefreshLevelExp(member);
        RefreshContentVisibility();
        RebuildPageContent(member);
        RefreshMemberState(member);
    }

    //等级与经验：levelText显示等级 expText以“当前经验/升下一级所需经验”显示 expSlider以滑条显示
    private void RefreshLevelExp(PlayerUnit member)
    {
        UnitLevel level = member.LevelInfo;
        if (levelText != null)
            levelText.text = $"LV:{level.Level}";
        if (expText != null)
            expText.text = level.IsMaxLevel ? "已满级" : $"{level.Exp}/{level.ExpToNextLevel}";
        if (expSlider != null)
        {
            int max = level.ExpToNextLevel;
            expSlider.maxValue = Mathf.Max(max, 1);
            expSlider.value = level.IsMaxLevel ? expSlider.maxValue : Mathf.Clamp(level.Exp, 0, expSlider.maxValue);
        }
    }

    //子切页显隐：按当前页签只显示对应的Content 隐藏另外两个
    private void RefreshContentVisibility()
    {
        SetVisible(content1, pageIndex == 0);
        SetVisible(content2, pageIndex == 1);
        SetVisible(content3, pageIndex == 2);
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

    #region 子切页内容

    //按当前页签重建内容
    private void RebuildPageContent(PlayerUnit member)
    {
        switch (pageIndex)
        {
            case 0: BuildAttributePage(member); break;
            case 1: BuildSkillPage(member); break;
            default: BuildSpecialPage(member); break;
        }
    }

    //基础属性页：属性文字 + 服装/武器/饰品/道具的BagItem装备条目（在各栏位容器下动态创建 点击条目脱下）
    private void BuildAttributePage(PlayerUnit member)
    {
        UnitAttributes attr = member.Attributes;
        if (attributeInformation != null)
            attributeInformation.text =
                $"生命：{member.CurrentHp}/{attr.MaxHp}\n" +
                $"法力：{member.CurrentMp}/{attr.MaxMp}\n" +
                $"能量：{attr.MaxEnergy}\n" +
                $"速度：{attr.Speed}\n" +
                $"闪避：{attr.DodgeChance * 100f:0}%";

        //先回收上一次创建的全部条目 再按当前角色重建（栏位容器本身常显 不再随空缺隐藏）
        ReleaseEquipItems();
        FillEquipSlot(clothing, member, E_EquipPart.Clothing);
        FillEquipSlot(weapons, member, E_EquipPart.Weapon);
        FillTrinketSlot(accessorie1, member, 0);
        FillTrinketSlot(accessorie2, member, 1);
        FillPropSlots(member);
    }

    //服装/武器栏位：穿上对应部位的装备时在其容器下创建一个BagItem条目 点击脱下（未穿则容器空置 不隐藏）
    private void FillEquipSlot(Transform slot, PlayerUnit member, E_EquipPart part)
    {
        if (slot == null)
            return;
        EquipInstance worn = null;
        for (int i = 0; i < member.Equips.Count; ++i)
        {
            if (member.Equips[i] != null && member.Equips[i].Part == part)
            {
                worn = member.Equips[i];
                break;
            }
        }
        if (worn == null)
            return;
        CreateSlotItem(slot, worn.Name, worn.Icon, () => UnequipPart(part));
    }

    //饰品栏位（accessorie1/accessorie2）：有对应下标的饰品时在其容器下创建条目 点击脱下
    private void FillTrinketSlot(Transform slot, PlayerUnit member, int index)
    {
        if (slot == null)
            return;
        if (index >= member.Trinkets.Count || member.Trinkets[index] == null)
            return;
        EquipInstance trinket = member.Trinkets[index];
        CreateSlotItem(slot, trinket.Name, trinket.Icon, () => UnequipTrinketAt(index));
    }

    //道具栏位（prop1~prop8）：默认展示前四个容器 携带更多时依次展示后续容器；背包为固定槽位（0=空格）故按格下标逐格填充
    private void FillPropSlots(PlayerUnit member)
    {
        IReadOnlyList<int> bag = member.Bag.ItemIds;
        int occupied = 0;
        for (int i = 0; i < bag.Count; ++i)
        {
            if (bag[i] != 0)
                ++occupied;
        }
        int activeCount = Mathf.Min(propSlots.Length, Mathf.Max(4, occupied));
        for (int i = 0; i < propSlots.Length; ++i)
        {
            Transform slot = propSlots[i];
            if (slot == null)
                continue;
            SetVisible(slot, i < activeCount);
            if (i < bag.Count && bag[i] != 0)
            {
                TBItemConfig config = TBConfigMgr.Instance.GetItem(bag[i]);
                int bagIndex = i;
                CreateSlotItem(slot,
                    config != null ? config.name : bag[i].ToString(),
                    config != null ? config.icon : null,
                    () => UnequipPropAt(bagIndex));
            }
        }
    }

    //角色技能页（临时技能）：已习得的技能逐条创建到 Content2 下的 Content 子对象 点击升级
    private void BuildSkillPage(PlayerUnit member)
    {
        ReleaseSkillItems();
        Transform root = GetSkillRoot();
        if (root == null || characterItemPrefab == null)
            return;
        List<int> learned = member.SkillBook.GetLearnedActionIds(E_ActionCategory.Skill);
        for (int i = 0; i < learned.Count; ++i)
        {
            ActionConfig action = TBConfigMgr.Instance.GetAction(learned[i]);
            if (action == null)
                continue;
            CreateCharacterItem(root, member, action);
        }
    }

    //特殊招式页：当前携带的特殊招式逐条创建到 Content3 下的 Content 子对象 点击升级
    private void BuildSpecialPage(PlayerUnit member)
    {
        ReleaseSkillItems();
        Transform root = GetSpecialRoot();
        if (root == null || characterItemPrefab == null)
            return;
        for (int i = 0; i < member.SpecialPool.Count; ++i)
        {
            ActionConfig action = member.SpecialPool[i] != null ? member.SpecialPool[i].Config : null;
            if (action == null)
                continue;
            CreateCharacterItem(root, member, action);
        }
    }

    //创建一条技能/招式条目（展示与战斗面板行动条目一致：名称/图标/能量法力消耗）点击对该技能升级
    //悬停时经 TipPanel 显示技能详情（描述/当前等级/下一级加成/升级门槛 见 BuildSkillTips）
    private void CreateCharacterItem(Transform root, PlayerUnit member, ActionConfig action)
    {
        GameObject obj = GameObjectPool.Get(characterItemPrefab, root);
        if (obj == null)
            return;
        skillItems.Add(obj);
        CharacterItem item = obj.GetComponent<CharacterItem>();
        if (item == null)
            return;

        if (item.nameText != null)
            item.nameText.text = action.name;
        if (item.icon != null)
        {
            Sprite sprite = ResMgr.Instance.Load<Sprite>($"Icon/{action.id}");
            if (sprite != null)
                item.icon.sprite = sprite;
        }
        FillConsumptions(item, action.energyCost, action.manaCost);

        UIItemUtil.AddHover(obj,
            () => TipPanel.HoverShow(this, BuildSkillTips(member, action), ref skillHoverRoutine),
            () => TipPanel.HoverHide(ref skillHoverRoutine, this));

        int actionId = action.id;
        if (item.button != null)
            item.button.onClick.AddListener(() => OnUpgradeSkill(member, actionId));
    }

    //组装技能条目的悬停详情：描述 + 当前等级 + 升级加成与门槛（不可升级的招式不展示升级段）
    private static string BuildSkillTips(PlayerUnit member, ActionConfig action)
    {
        string text = string.IsNullOrEmpty(action.tips) ? action.name : action.tips;
        int level = member.SkillBook.GetLevel(action.id);
        text += $"\n当前等级：{level}" + (action.CanLevelUp ? $"/{action.maxLevel}" : "");
        if (action.CanLevelUp && level < action.maxLevel)
        {
            text += $"\n升级加成：{action.NextLevelBonusText()}";
            int requireLevel = action.GetUpgradeRequireLevel(level + 1);
            if (requireLevel > 0)
                text += $"\n升至{level + 1}级需要角色达到{requireLevel}级";
        }
        return text;
    }

    //消耗展示：有能量/法力消耗时逐条创建ConsumptionItem（与战斗面板行动条目同一范式）
    private static void FillConsumptions(CharacterItem item, int energyCost, int manaCost)
    {
        if (item.consumptionPoint == null || item.consumptionItemPrefab == null)
            return;
        for (int i = item.consumptionPoint.childCount - 1; i >= 0; --i)
            Destroy(item.consumptionPoint.GetChild(i).gameObject);
        if (energyCost <= 0 && manaCost <= 0)
        {
            item.consumptionPoint.gameObject.SetActive(false);
            return;
        }
        item.consumptionPoint.gameObject.SetActive(true);
        if (energyCost > 0)
            CreateConsumption(item, "能量", energyCost);
        if (manaCost > 0)
            CreateConsumption(item, "法力", manaCost);
    }

    private static void CreateConsumption(CharacterItem item, string costType, int amount)
    {
        GameObject obj = Instantiate(item.consumptionItemPrefab, item.consumptionPoint);
        ConsumptionItem consumption = obj.GetComponent<ConsumptionItem>();
        if (consumption == null)
            return;
        if (consumption.nameText != null)
            consumption.nameText.text = costType;
        if (consumption.consumptionText != null)
            consumption.consumptionText.text = amount.ToString();
    }

    //点击技能/招式条目升级：等级/资源不满足时经 systemTip 提示原因（升级门槛判定见 UnitSkillBook.CanLevelUp）
    private void OnUpgradeSkill(PlayerUnit member, int actionId)
    {
        if (member == null)
            return;
        if (!member.SkillBook.CanLevelUp(actionId, out string failTips))
        {
            Tip(string.IsNullOrEmpty(failTips) ? "该技能无法升级" : failTips);
            return;
        }
        member.UpgradeSkill(actionId);
        RebuildPageContent(member);
    }

    private void ReleaseSkillItems()
    {
        TipPanel.HoverHide(ref skillHoverRoutine, this);
        for (int i = 0; i < skillItems.Count; ++i)
            GameObjectPool.Release(skillItems[i]);
        skillItems.Clear();
    }

    private Transform GetSkillRoot()
    {
        if (skillRoot == null)
            skillRoot = ResolveItemRoot(content2);
        return skillRoot;
    }

    private Transform GetSpecialRoot()
    {
        if (specialRoot == null)
            specialRoot = ResolveItemRoot(content3);
        return specialRoot;
    }

    //技能/招式条目的父位置：优先用名为 Content 的子/后代对象
    //（UGUI 滚动视图里 Content 通常嵌在 Viewport 下 直接 content.Find("Content") 找不到 会导致条目根本不创建）；
    //逐层也找不到就退回 content 自身 避免因预制体层级命名差异而技能/招式页空白
    private static Transform ResolveItemRoot(Transform content)
    {
        if (content == null)
            return null;
        Transform direct = content.Find("Content");
        if (direct != null)
            return direct;
        Transform nested = FindDeep(content, "Content");
        return nested != null ? nested : content;
    }

    //逐层深度查找指定名字的后代（Transform.Find 只找直接子对象 这里补上递归）
    private static Transform FindDeep(Transform root, string name)
    {
        for (int i = 0; i < root.childCount; ++i)
        {
            Transform child = root.GetChild(i);
            if (child.name == name)
                return child;
            Transform found = FindDeep(child, name);
            if (found != null)
                return found;
        }
        return null;
    }

    #endregion

    #region 装备条目填充与脱下

    //在栏位容器下动态创建一个BagItem条目（图标/名称 数量角标默认隐藏）并绑定点击回调
    private void CreateSlotItem(Transform container, string itemName, string iconPath, UnityEngine.Events.UnityAction onClick)
    {
        if (container == null || bagItemPrefab == null)
            return;
        GameObject obj = GameObjectPool.Get(bagItemPrefab, container);
        if (obj == null)
            return;
        equipItems.Add(obj);
        //强制对齐到栏位容器中心：预制体默认锚点在左下角 且池复用可能残留其他面板LayoutGroup改过的位置
        RectTransform rect = obj.transform as RectTransform;
        if (rect != null)
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
        }
        BagItem bagItem = obj.GetComponent<BagItem>();
        if (bagItem != null)
        {
            if (bagItem.itemName != null)
                bagItem.itemName.text = itemName ?? "";
            if (bagItem.icon != null)
            {
                //复用池实例前先还原到预制体默认图 避免上一个条目的图标残留
                if (!bagItemDefaultCached)
                {
                    BagItem prefabItem = bagItemPrefab.GetComponent<BagItem>();
                    bagItemDefaultIcon = prefabItem != null && prefabItem.icon != null ? prefabItem.icon.sprite : null;
                    bagItemDefaultCached = true;
                }
                bagItem.icon.sprite = bagItemDefaultIcon;
                if (!string.IsNullOrEmpty(iconPath))
                {
                    Sprite sprite = ResMgr.Instance.Load<Sprite>(iconPath);
                    if (sprite != null)
                        bagItem.icon.sprite = sprite;
                }
            }
            if (bagItem.countObj != null)
                bagItem.countObj.SetActive(false);
        }
        if (onClick != null)
            UIItemUtil.AddClick(obj, onClick);
    }

    //回收属性页动态创建的全部BagItem条目
    private void ReleaseEquipItems()
    {
        for (int i = 0; i < equipItems.Count; ++i)
            GameObjectPool.Release(equipItems[i]);
        equipItems.Clear();
    }

    //脱下指定部位的装备放回装备箱（装备箱满时提示）
    private void UnequipPart(E_EquipPart part)
    {
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        if (member == null)
            return;
        EquipInstance target = null;
        for (int i = 0; i < member.Equips.Count; ++i)
        {
            if (member.Equips[i] != null && member.Equips[i].Part == part)
            {
                target = member.Equips[i];
                break;
            }
        }
        if (target == null)
            return;
        if (TeamMgr.Instance.UnequipEquipToBox(memberIndex, target))
            RebuildPageContent(member);
        else
            Tip("装备箱已满 无法脱下该装备");
    }

    //脱下指定下标的饰品放回仓库（仓库满时提示）
    private void UnequipTrinketAt(int index)
    {
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        if (member == null || index < 0 || index >= member.Trinkets.Count)
            return;
        if (TeamMgr.Instance.UnequipTrinketToWarehouse(memberIndex, member.Trinkets[index]))
            RebuildPageContent(member);
        else
            Tip("仓库已满 无法脱下该饰品");
    }

    //把指定下标的随身道具存回仓库（仓库满时提示；空格与越界直接忽略）
    private void UnequipPropAt(int bagIndex)
    {
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        if (member == null || bagIndex < 0 || bagIndex >= member.Bag.ItemIds.Count
            || member.Bag.GetItemAt(bagIndex) == 0)
            return;
        if (TeamMgr.Instance.StoreBagItemToWarehouse(memberIndex, bagIndex))
            RebuildPageContent(member);
        else
            Tip("仓库已满 无法放入该道具");
    }

    #endregion

    #region 页签与角色切换

    //向左/向右循环切换信息子切页
    private void TurnPage(int delta)
    {
        pageIndex = (pageIndex + delta + PageNames.Length) % PageNames.Length;
        PlayerUnit member = TeamMgr.Instance.GetMember(memberIndex);
        if (member == null)
            return;
        nameOfPages.text = PageNames[pageIndex];
        RefreshContentVisibility();
        RebuildPageContent(member);
    }

    private void OnCharacterToggle(int index, bool isOn)
    {
        if (muteToggle || !isOn || index == memberIndex)
            return;
        memberIndex = index;
        RefreshAll();
    }

    #endregion

    #region 派遣 / 待命 / 状态

    //派遣按钮与状态展示：未派遣显示 departure 已派遣显示 standby；状态灯按 已派遣/未派遣/暂时离队 三态切换
    private void RefreshMemberState(PlayerUnit member)
    {
        bool dispatched = GameRuntime.DispatchIndices.Contains(memberIndex);
        bool onStandby = GameRuntime.StandbyIndices.Contains(memberIndex);

        SetVisible(departure, !dispatched);
        SetVisible(standby, dispatched);

        SetActive(statusDisplay1, dispatched);
        SetActive(statusDisplay2, !dispatched && !onStandby);
        SetActive(statusDisplay3, !dispatched && onStandby);
    }

    //点击 departure 派遣当前角色：已派遣则忽略 派遣人数已满时经 systemTip 提示且不生效
    private void OnDispatch()
    {
        if (GameRuntime.DispatchIndices.Contains(memberIndex))
            return;
        if (GameRuntime.DispatchIndices.Count >= TeamMgr.DispatchCount)
        {
            Tip($"派遣人数已满（至多{TeamMgr.DispatchCount}人）无法再派遣更多成员");
            return;
        }
        GameRuntime.StandbyIndices.Remove(memberIndex);
        GameRuntime.DispatchIndices.Add(memberIndex);
        RefreshMemberState(TeamMgr.Instance.GetMember(memberIndex));
    }

    //点击 standby 从派遣名单退下 进入“暂时离队（待命）”状态
    private void OnStandby()
    {
        GameRuntime.DispatchIndices.Remove(memberIndex);
        if (!GameRuntime.StandbyIndices.Contains(memberIndex))
            GameRuntime.StandbyIndices.Add(memberIndex);
        RefreshMemberState(TeamMgr.Instance.GetMember(memberIndex));
    }

    //退出角色面板回到标题面板
    private void OnExit()
    {
        UIMgr.Instance.HidePanel<CharacterPanel>();
        UIMgr.Instance.ShowPanel<TitlePanel>(E_UILayer.Middle);
    }

    #endregion

    #region 通用工具

    private static void BindChildButton(Transform parent, UnityEngine.Events.UnityAction onClick)
    {
        Button button = parent != null ? parent.GetComponentInChildren<Button>(true) : null;
        if (button != null)
            button.onClick.AddListener(onClick);
        else
            Debug.LogWarning($"[角色面板] {GetName(parent)} 下找不到Button控件");
    }

    private static void SetVisible(Transform target, bool visible)
    {
        if (target != null && target.gameObject.activeSelf != visible)
            target.gameObject.SetActive(visible);
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }

    private static string GetName(Transform target)
    {
        return target != null ? target.name : "(null)";
    }

    //系统提示（走常驻的 TipPanel 的 systemTip）
    private static void Tip(string message)
    {
        if (TipPanel.Instance != null)
            TipPanel.Instance.ShowSystemTip(message);
    }

    #endregion
}

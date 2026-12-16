using System.Collections;
using System.Collections.Generic;
using TBGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 提示面板（进入游玩场景后常开 默认位于最上层System层）
/// 三类提示：
/// 1. systemTip 系统提示（顶部短暂显示后自动收起）；
/// 2. extraTip 额外说明（鼠标悬停物体/条目/按键一段时间后显示在鼠标旁 背景随文本高度动态扩展 跟随鼠标并按屏幕边界换角）；
/// 3. itemTipTransform 物品入库提示（物品进入仓库/装备箱时动态创建 最多5条 定时自动销毁）
/// </summary>
public class TipPanel : BasePanel
{
    public GameObject systemTip;
    public TextMeshProUGUI systemTipText;
    public GameObject extraTip;
    public Transform extratipTransform;
    public TextMeshProUGUI extraTipText;
    public int bgHeight = 30;
    public Transform itemTipTransform;
    public GameObject tipItemPrefab;

    public Transform interactiveTipPoint;
    public Transform IntentionPoint;

    public GameObject InteractiveTip;
    public GameObject IntentionTip; 

    //当前显示中的场景交互物提示实例（首次显示时实例化 之后复用）
    private GameObject interactiveTipInstance;
    //当前场景交互物提示跟随的世界目标（传入即定位到其下方 不传则沿用 interactiveTipPoint 的固定位置）
    private Transform interactiveTarget;
    //场景交互物提示相对目标的屏幕纵向偏移（负值=显示在交互物下方 可在 Inspector 按图标大小微调）
    public float interactiveTipYOffset = -60f;

    //当前显示中的敌方意图提示实例与跟随的场景目标（首次显示时实例化 之后复用）
    private GameObject intentionTipInstance;
    private Transform intentionTarget;

    /// <summary>当前激活的提示面板（供各面板直接调用提示接口）</summary>
    public static TipPanel Instance { get; private set; }

    //物品入库提示的存活时长（秒）与同屏上限
    private const float ItemTipLife = 3f;
    private const int ItemTipMax = 5;

    //系统提示的默认显示时长（秒）
    private const float SystemTipLife = 3f;

    //额外说明悬停显示的延迟（秒）
    public const float ExtraTipDelay = 0.6f;

    //进行中的提示协程
    private Coroutine systemTipRoutine;
    private readonly Queue<GameObject> itemTips = new Queue<GameObject>();

    protected override void Awake()
    {
        base.Awake();
        Instance = this;
        //额外说明的背景以自身中心定位 便于跟随鼠标换角
        RectTransform extraRect = extratipTransform as RectTransform;
        if (extraRect != null)
        {
            extraRect.anchorMin = new Vector2(0.5f, 0.5f);
            extraRect.anchorMax = new Vector2(0.5f, 0.5f);
            extraRect.pivot = new Vector2(0.5f, 0.5f);
        }
        //物品入库提示（当前先支持仓库 装备箱入库提示待其补充事件后挂接）
        TeamMgr.Instance.Warehouse.OnItemAdded += OnWarehouseItemAdded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        TeamMgr.Instance.Warehouse.OnItemAdded -= OnWarehouseItemAdded;
    }

    public override void ShowMe()
    {
        systemTip.SetActive(false);
        extraTip.SetActive(false);
        HideInteractiveTip();
        HideIntentionTip();
    }

    public override void HideMe()
    {
    }

    private void Update()
    {
        //额外说明显示期间跟随鼠标位置
        if (extraTip.activeSelf)
            FollowMouse();
        //场景交互物提示显示期间跟随交互物的世界坐标（定位在其下方）
        if (interactiveTipInstance != null && interactiveTipInstance.activeSelf && interactiveTarget != null)
            FollowInteractiveTarget();
        //敌方意图提示显示期间跟随场景中敌方单位交互物的位置
        if (intentionTipInstance != null && intentionTipInstance.activeSelf)
            FollowIntentionTarget();
    }

    #region 系统提示

    /// <summary>显示一条系统提示（顶部短暂显示后自动收起）</summary>
    public void ShowSystemTip(string text, float duration = SystemTipLife)
    {
        systemTipText.text = text;
        systemTip.SetActive(true);
        if (systemTipRoutine != null)
            StopCoroutine(systemTipRoutine);
        systemTipRoutine = StartCoroutine(HideSystemTipLater(duration));
    }

    private IEnumerator HideSystemTipLater(float duration)
    {
        yield return new WaitForSecondsRealtime(duration);
        systemTip.SetActive(false);
        systemTipRoutine = null;
    }

    #endregion

    #region 额外说明（鼠标悬停提示）

    /// <summary>
    /// 在鼠标位置显示额外说明（显示期间跟随鼠标 直到调用 HideExtraTip）
    /// 背景高度始终 = 文本高度 + bgHeight
    /// </summary>
    public void ShowExtraTip(string text)
    {
        extraTipText.text = text;
        extraTip.SetActive(true);
        //先强制排版拿到准确的文本高度 再扩展背景
        extraTipText.ForceMeshUpdate();
        RectTransform bgRect = extratipTransform as RectTransform;
        if (bgRect != null)
            bgRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, extraTipText.rectTransform.rect.height + bgHeight);
        FollowMouse();
    }

    /// <summary>收起额外说明</summary>
    public void HideExtraTip()
    {
        extraTip.SetActive(false);
    }

    /// <summary>
    /// 延迟显示额外说明的悬停入口（调用方在鼠标进入时启动协程 离开时停止并隐藏）
    /// </summary>
    public static void HoverShow(MonoBehaviour host, string text, ref Coroutine routine)
    {
        if (Instance == null)
            return;
        if (routine != null)
            host.StopCoroutine(routine);
        routine = host.StartCoroutine(Instance.ShowExtraTipLater(text));
    }

    public static void HoverHide(ref Coroutine routine, MonoBehaviour host)
    {
        if (routine != null && host != null)
            host.StopCoroutine(routine);
        routine = null;
        if (Instance != null)
            Instance.HideExtraTip();
    }

    private IEnumerator ShowExtraTipLater(string text)
    {
        yield return new WaitForSecondsRealtime(ExtraTipDelay);
        ShowExtraTip(text);
    }

    //跟随鼠标并按屏幕边界换角：默认右下角 超右→左下角 超下→右上角 都超→左上角
    private void FollowMouse()
    {
        RectTransform bgRect = extratipTransform as RectTransform;
        RectTransform selfRect = transform as RectTransform;
        if (bgRect == null || selfRect == null)
            return;
        Vector2 mouse = Input.mousePosition;
        Vector2 size = bgRect.rect.size;
        bool overRight = mouse.x + size.x > Screen.width;
        bool overBottom = mouse.y - size.y < 0f;
        //目标屏幕坐标（以提示背景中心计）
        float targetX = overRight ? mouse.x - size.x * 0.5f : mouse.x + size.x * 0.5f;
        float targetY = overBottom ? mouse.y + size.y * 0.5f : mouse.y - size.y * 0.5f;
        Vector2 local;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(selfRect, new Vector3(targetX, targetY, 0f), UIMgr.Instance.UiCamera, out local))
            bgRect.localPosition = local;
    }

    #endregion

    #region 物品入库提示

    //仓库入库钩子：动态创建一条物品提示（最多同屏5条 定时自动销毁）
    private void OnWarehouseItemAdded(int itemId, int count)
    {
        if (tipItemPrefab == null || itemTipTransform == null)
            return;
        TBItemConfig config = TBConfigMgr.Instance.GetItem(itemId);
        string name = config != null ? config.name : itemId.ToString();

        if (itemTips.Count >= ItemTipMax)
        {
            GameObject oldest = itemTips.Dequeue();
            if (oldest != null)
                Destroy(oldest);
        }
        GameObject obj = Instantiate(tipItemPrefab, itemTipTransform);
        TipItem item = obj.GetComponent<TipItem>();
        if (item != null && item.tipText != null)
            item.tipText.text = $"获得 {name} x{count}";
        itemTips.Enqueue(obj);
        StartCoroutine(DestroyItemTipLater(obj));
    }

    private IEnumerator DestroyItemTipLater(GameObject obj)
    {
        yield return new WaitForSecondsRealtime(ItemTipLife);
        if (obj != null)
            Destroy(obj);
    }

    #endregion

    #region 场景交互物提示（名称/价格）

    /// <summary>
    /// 显示场景交互物的名称与价格提示（悬停商店商品/交互物时调用）
    /// 首次显示时实例化 InteractiveTip 预制体 之后复用同一实例 价格文本为空时隐藏价格行
    /// 传入 worldTarget 时提示定位到该交互物下方并逐帧跟随（见 FollowInteractiveTarget）；不传则停在 interactiveTipPoint 的固定位置
    /// </summary>
    public void ShowInteractiveTip(string itemName, string priceText, Transform worldTarget = null)
    {
        if (interactiveTipPoint == null || InteractiveTip == null)
            return;
        if (interactiveTipInstance == null)
            interactiveTipInstance = Instantiate(InteractiveTip, interactiveTipPoint);
        interactiveTarget = worldTarget;
        InteractiveTip tip = interactiveTipInstance.GetComponent<InteractiveTip>();
        if (tip != null)
        {
            if (tip.nameText != null)
                tip.nameText.text = itemName ?? "";
            if (tip.moneyText != null)
            {
                tip.moneyText.gameObject.SetActive(!string.IsNullOrEmpty(priceText));
                tip.moneyText.text = priceText ?? "";
            }
        }
        interactiveTipInstance.SetActive(true);
        //传入了场景目标就立刻定位到其下方（避免复用旧实例时先在上一位置闪一帧）
        if (interactiveTarget != null)
            FollowInteractiveTarget();
    }

    /// <summary>收起场景交互物提示（鼠标离开交互物时调用）</summary>
    public void HideInteractiveTip()
    {
        interactiveTarget = null;
        if (interactiveTipInstance != null)
            interactiveTipInstance.SetActive(false);
    }

    //把场景交互物提示定位到目标下方（世界坐标 → 屏幕坐标 → 提示父物体内局部坐标 与 FollowIntentionTarget 同一套换算 再按 interactiveTipYOffset 下移）
    private void FollowInteractiveTarget()
    {
        if (interactiveTipInstance == null || interactiveTarget == null)
            return;
        RectTransform tipRect = interactiveTipInstance.transform as RectTransform;
        Camera sceneCamera = Camera.main;
        if (tipRect == null || sceneCamera == null)
            return;
        RectTransform refRect = (tipRect.parent as RectTransform) ?? (transform as RectTransform);
        if (refRect == null)
            return;
        Vector3 screenPos = sceneCamera.WorldToScreenPoint(interactiveTarget.position);
        //目标在相机背后时不显示（避免换算出镜像位置的误导提示）
        if (screenPos.z <= 0f)
        {
            interactiveTipInstance.SetActive(false);
            return;
        }
        if (!interactiveTipInstance.activeSelf)
            interactiveTipInstance.SetActive(true);
        //显示在交互物下方：屏幕空间纵向下移
        screenPos.y += interactiveTipYOffset;
        Vector2 local;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(refRect, screenPos, UIMgr.Instance.UiCamera, out local))
            tipRect.localPosition = local;
    }

    #endregion

    #region 敌方意图提示（原行动面板的敌方HUD意图展示迁移到这里 面板常驻且位于所有面板之上）

    /// <summary>
    /// 在 IntentionPoint 下显示敌方单位的行动意图提示（效果与 InteractiveTip 相似 单实例复用）：
    /// 位置跟随场景中该敌方单位交互物的世界坐标换算到UI坐标（找不到对应交互物时不显示）
    /// </summary>
    /// <param name="worldTarget">场景中敌方单位交互物的Transform（意图提示据此定位）</param>
    /// <param name="intentionName">意图行动的名称</param>
    /// <param name="iconPath">意图行动的图标路径（Resources下相对路径 为空或加载失败时沿用预制体默认图）</param>
    public void ShowIntentionTip(Transform worldTarget, string intentionName, string iconPath)
    {
        if (IntentionPoint == null || IntentionTip == null || worldTarget == null)
            return;
        if (intentionTipInstance == null)
            intentionTipInstance = Instantiate(IntentionTip, IntentionPoint);
        intentionTarget = worldTarget;
        //IntentionTip 模板与 InteractiveTip 同样用 EffectItem 承载（count=文字 image=图标）
        EffectItem effect = intentionTipInstance.GetComponent<EffectItem>();
        if (effect != null)
        {
            if (effect.count != null)
                effect.count.text = intentionName ?? "";
            if (effect.image != null && !string.IsNullOrEmpty(iconPath))
            {
                Sprite sprite = ResMgr.Instance.Load<Sprite>(iconPath);
                if (sprite != null)
                    effect.image.sprite = sprite;
            }
        }
        intentionTipInstance.SetActive(true);
        FollowIntentionTarget();
    }

    /// <summary>收起敌方意图提示（意图清空/战斗结束/面板隐藏时调用）</summary>
    public void HideIntentionTip()
    {
        intentionTarget = null;
        if (intentionTipInstance != null)
            intentionTipInstance.SetActive(false);
    }

    //把意图提示定位到场景目标当前的屏幕位置（世界坐标 → 屏幕坐标 → 面板内局部坐标 与 FollowMouse 同一套换算）
    private void FollowIntentionTarget()
    {
        if (intentionTipInstance == null || intentionTarget == null)
            return;
        RectTransform selfRect = transform as RectTransform;
        RectTransform tipRect = intentionTipInstance.transform as RectTransform;
        Camera sceneCamera = Camera.main;
        if (selfRect == null || tipRect == null || sceneCamera == null)
            return;
        Vector3 screenPos = sceneCamera.WorldToScreenPoint(intentionTarget.position);
        //目标在相机背后时不显示（避免换算出镜像位置的误导提示）
        if (screenPos.z <= 0f)
        {
            intentionTipInstance.SetActive(false);
            return;
        }
        if (!intentionTipInstance.activeSelf)
            intentionTipInstance.SetActive(true);
        Vector2 local;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(selfRect, screenPos, UIMgr.Instance.UiCamera, out local))
            tipRect.localPosition = local;
    }

    #endregion
}

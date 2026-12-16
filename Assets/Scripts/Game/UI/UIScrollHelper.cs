using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 列表滚动展示助手（QuestPanel/LeftPanel共用）：
/// 1. 内容超出一屏时按可滑动方向激活上/下滑动提示箭头；
/// 2. 滑动时激活滚动条 并把滚动条数值与窗口位置等比对应（双向同步）；
/// 3. 停止滑动一小段时间后自动隐藏滚动条
/// </summary>
public class UIScrollHelper
{
    //停止滑动后自动隐藏滚动条的延时（秒）
    private const float HideDelay = 1.2f;

    //可滚动的判定阈值（内容超出视窗的高度像素）
    private const float ScrollableThreshold = 2f;

    private readonly ScrollRect scrollRect;
    private readonly GameObject upArrow;
    private readonly GameObject downArrow;
    private readonly GameObject scrollbarRoot;
    private readonly Slider scrollbar;

    //隐藏滚动条的延时协程（挂在MonoMgr上 面板失活不影响计时）
    private Coroutine hideRoutine;

    //双向同步守卫（程序内部赋值时不触发反向回写）
    private bool syncGuard;

    public UIScrollHelper(ScrollRect scrollRect, GameObject upArrow, GameObject downArrow, GameObject scrollbarRoot)
    {
        this.scrollRect = scrollRect;
        this.upArrow = upArrow;
        this.downArrow = downArrow;
        this.scrollbarRoot = scrollbarRoot;
        scrollbar = scrollbarRoot != null ? scrollbarRoot.GetComponentInChildren<Slider>(true) : null;

        if (scrollRect != null)
            scrollRect.onValueChanged.AddListener(OnScrollChanged);
        if (scrollbar != null)
        {
            scrollbar.minValue = 0f;
            scrollbar.maxValue = 1f;
            scrollbar.onValueChanged.AddListener(OnScrollbarChanged);
        }
        if (scrollbarRoot != null)
            scrollbarRoot.SetActive(false);
        Refresh();
    }

    /// <summary>
    /// 刷新箭头与滚动条状态（条目增删/面板显示后调用 布局晚一帧时用 RefreshDelayed）
    /// </summary>
    public void Refresh()
    {
        if (scrollRect == null || scrollRect.content == null)
            return;
        //强制刷一次布局 确保拿到准确的内容高度
        LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.content);

        bool scrollable = IsScrollable();
        if (!scrollable)
        {
            SetActive(upArrow, false);
            SetActive(downArrow, false);
            if (scrollbarRoot != null)
                scrollbarRoot.SetActive(false);
            return;
        }
        //还能向下滑动（未到最底）时显示下方箭头 还能向上滑动（未到最顶）时显示上方箭头
        float pos = scrollRect.verticalNormalizedPosition;
        SetActive(downArrow, pos > 0.001f);
        SetActive(upArrow, pos < 0.999f);
    }

    /// <summary>条目数量变化后晚一帧再刷新（等布局组件完成排版）</summary>
    public void RefreshDelayed()
    {
        MonoMgr.Instance.StartCoroutine(RefreshNextFrame());
    }

    private IEnumerator RefreshNextFrame()
    {
        yield return null;
        Refresh();
    }

    //内容高度是否超出视窗（不足一屏时不需要任何滚动提示）
    private bool IsScrollable()
    {
        RectTransform viewport = scrollRect.viewport != null ? scrollRect.viewport : scrollRect.GetComponent<RectTransform>();
        if (viewport == null)
            return false;
        return scrollRect.content.rect.height > viewport.rect.height + ScrollableThreshold;
    }

    //列表滚动变化：刷新箭头 + 显示滚动条并同步数值（滚动条0=列表最底 1=列表最顶）
    private void OnScrollChanged(Vector2 normalizedPosition)
    {
        Refresh();
        if (scrollbar == null || scrollbarRoot == null)
            return;
        scrollbarRoot.SetActive(true);
        syncGuard = true;
        scrollbar.value = scrollRect.verticalNormalizedPosition;
        syncGuard = false;
        ScheduleHideScrollbar();
    }

    //拖动滚动条：把数值等比映射回窗口位置
    private void OnScrollbarChanged(float value)
    {
        if (syncGuard || scrollRect == null)
            return;
        scrollRect.verticalNormalizedPosition = value;
    }

    //一段无操作时间后隐藏滚动条
    private void ScheduleHideScrollbar()
    {
        if (hideRoutine != null)
            MonoMgr.Instance.StopCoroutine(hideRoutine);
        hideRoutine = MonoMgr.Instance.StartCoroutine(HideScrollbarLater());
    }

    private IEnumerator HideScrollbarLater()
    {
        yield return new WaitForSecondsRealtime(HideDelay);
        if (scrollbarRoot != null)
            scrollbarRoot.SetActive(false);
        hideRoutine = null;
    }

    private static void SetActive(GameObject obj, bool active)
    {
        if (obj != null && obj.activeSelf != active)
            obj.SetActive(active);
    }
}

using System.Collections.Generic;
using System.Text;
using TMPro;
using TBGame;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 任务面板（展示当前已接取的任务条目）
/// 条目单选：点击条目时checkBox移动到该条目正中间对齐，并展开任务详情（详情背景高度动态扩展）；
/// 列表超出一屏时显示可滑动方向的提示箭头 滑动时显示滚动条并与窗口位置等比对应（见UIScrollHelper）
/// </summary>
public class QuestPanel : BasePanel
{
    public Transform questItemContent;
    public GameObject questItemPrefab;
    public TextMeshProUGUI questDescription;

    public Button exit;
    public Transform bg;

    public GameObject slideArrowDisplayUp;
    public GameObject slideArrowDisplayDown;
    public GameObject checkBox;
    public Slider showScrollbar;
    public int bgHeight = 60;

    //滚动展示助手（箭头/滚动条/等比同步）
    private UIScrollHelper scrollHelper;

    //详情文本所在的对象（挂有ContentSizeFitter 高度自适应）
    private RectTransform descRect;
    private RectTransform bgRect;

    protected override void Awake()
    {
        base.Awake();
        //backTurn/exit按钮关闭本面板并回到标题面板
        exit.onClick.AddListener(() =>
        {
            UIMgr.Instance.HidePanel<QuestPanel>();
            UIMgr.Instance.ShowPanel<TitlePanel>(E_UILayer.Middle);
        });

        ScrollRect scrollRect = questItemContent != null ? questItemContent.GetComponentInParent<ScrollRect>() : null;
        scrollHelper = new UIScrollHelper(scrollRect, slideArrowDisplayUp, slideArrowDisplayDown,
            showScrollbar != null ? showScrollbar.gameObject : null);

        descRect = questDescription != null ? questDescription.rectTransform : null;
        bgRect = bg as RectTransform;
    }

    public override void ShowMe()
    {
        SetDescriptionVisible(false);
        checkBox.SetActive(false);
        RefreshList();
    }

    public override void HideMe()
    {
    }

    //重建任务条目列表：当前已接取的任务逐条创建QuestItem
    private void RefreshList()
    {
        for (int i = questItemContent.childCount - 1; i >= 0; --i)
            Destroy(questItemContent.GetChild(i).gameObject);

        IReadOnlyList<QuestInstance> activeQuests = QuestMgr.Instance.ActiveQuests;
        for (int i = 0; i < activeQuests.Count; ++i)
        {
            QuestInstance instance = activeQuests[i];
            GameObject obj = Instantiate(questItemPrefab, questItemContent);
            QuestItem item = obj.GetComponent<QuestItem>();
            if (item != null && item.questName != null)
                item.questName.text = instance.Config.name;
            QuestInstance captured = instance;
            GameObject capturedObj = obj;
            UIItemUtil.AddClick(obj, () => OnQuestClicked(captured, capturedObj));
        }
        scrollHelper.RefreshDelayed();
    }

    //点击任务条目：checkBox移到条目正中间 并展开该任务的具体信息
    private void OnQuestClicked(QuestInstance instance, GameObject itemObj)
    {
        //checkBox激活并移动到条目位置的正中间
        checkBox.transform.position = itemObj.transform.position;
        checkBox.SetActive(true);
        ShowDescription(instance);
    }

    //展开任务详情：文本（任务描述+各目标进度）显示 背景高度随之扩展
    private void ShowDescription(QuestInstance instance)
    {
        QuestConfig config = instance.Config;
        StringBuilder text = new StringBuilder();
        text.Append("<b>").Append(config.name).Append("</b>");
        if (!string.IsNullOrEmpty(config.tips))
            text.Append('\n').Append(config.tips);
        for (int g = 0; g < config.goals.Count; ++g)
        {
            QuestGoal goal = config.goals[g];
            int progress = instance.GetProgress(g);
            text.Append('\n').Append("· ").Append(instance.GoalDesc(g))
                .Append($"（{Mathf.Min(progress, goal.count)}/{goal.count}）");
        }
        questDescription.text = text.ToString();
        SetDescriptionVisible(true);
        ResizeBgToDescription();
    }

    private void SetDescriptionVisible(bool visible)
    {
        if (questDescription != null)
            questDescription.gameObject.SetActive(visible);
        if (bg != null)
            bg.gameObject.SetActive(visible);
    }

    //bg的高度始终 = 详情对象的高度 + bgHeight（详情挂有ContentSizeFitter 先强制排版再取高度）
    private void ResizeBgToDescription()
    {
        if (descRect == null || bgRect == null)
            return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(descRect);
        float need = descRect.rect.height + bgHeight;
        if (bgRect.rect.height < need)
            bgRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, need);
    }
}

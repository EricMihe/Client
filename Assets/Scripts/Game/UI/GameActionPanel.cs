using System;
using System.Collections.Generic;
using System.Text;
using TBGame;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>手动档位与多配方确认窗口。复用 SaveItem 美术，使用 UGUI 滚动列表并阻断场景透点。</summary>
public class GameActionPanel : BasePanel
{
    public static bool IsOpen { get; private set; }
    public static bool HoldsOperation { get; private set; }
    private RectTransform content;
    private TextMeshProUGUI heading;
    private GameObject rowPrefab;
    private readonly List<GameObject> rows = new List<GameObject>();
    private int confirmingSlot = -1;
    private bool busy;
    private int requestVersion;
    private static int openVersion;

    protected override void Awake()
    {
        base.Awake();
        rowPrefab = ResMgr.Instance.Load<GameObject>("UI/SaveItem");
        if (rowPrefab == null || rowPrefab.GetComponent<SaveItem>()?.description == null)
            throw new InvalidOperationException("确认窗口缺少 UI/SaveItem 或文字组件");
        RectTransform root = (RectTransform)transform;
        Stretch(root, Vector2.zero, Vector2.one);
        gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.78f);
        RectTransform frame = Rect("Window", transform);
        Stretch(frame, new Vector2(0.18f, 0.08f), new Vector2(0.82f, 0.92f));
        frame.gameObject.AddComponent<Image>().color = new Color(0.13f, 0.11f, 0.09f, 1);
        RectTransform title = Rect("Heading", frame);
        Stretch(title, new Vector2(0.04f, 0.81f), new Vector2(0.96f, 0.98f));
        heading = title.gameObject.AddComponent<TextMeshProUGUI>();
        heading.font = rowPrefab.GetComponent<SaveItem>().description.font;
        heading.fontSize = 25;
        heading.alignment = TextAlignmentOptions.Center;
        heading.raycastTarget = false;
        RectTransform viewport = Rect("Viewport", frame);
        Stretch(viewport, new Vector2(0.04f, 0.14f), new Vector2(0.96f, 0.8f));
        viewport.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.15f);
        viewport.gameObject.AddComponent<RectMask2D>();
        content = Rect("Content", viewport);
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        VerticalLayoutGroup layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 10;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40;
        SaveItem close = CreateRow(frame, "关闭", Close);
        Stretch((RectTransform)close.transform, new Vector2(0.32f, 0.025f), new Vector2(0.68f, 0.115f));
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private SaveItem CreateRow(Transform parent, string text, Action action)
    {
        SaveItem item = Instantiate(rowPrefab, parent, false).GetComponent<SaveItem>();
        item.description.text = text;
        item.description.fontSize = 24;
        item.description.enableAutoSizing = false;
        item.description.margin = new Vector4(14, 6, 14, 6);
        item.description.raycastTarget = false;
        item.loadGame.onClick.RemoveAllListeners();
        item.loadGame.onClick.AddListener(() =>
        {
            if (busy) return;
            busy = true;
            try { action(); }
            catch (Exception e)
            {
                SaveMgr.Instance.MarkOperationFault(e);
                heading.text = SaveMgr.Instance.LastOpMsg;
            }
            finally { busy = false; }
        });
        return item;
    }

    private void AddRow(string text, Action action)
    {
        SaveItem item = CreateRow(content, text, action);
        item.gameObject.AddComponent<LayoutElement>().preferredHeight = 94;
        rows.Add(item.gameObject);
    }

    private void ClearRows()
    {
        foreach (GameObject row in rows)
        {
            row.SetActive(false);
            Destroy(row);
        }
        rows.Clear();
        content.anchoredPosition = Vector2.zero;
    }

    public override void ShowMe() { IsOpen = true; }
    public override void HideMe()
    {
        IsOpen = false;
        HoldsOperation = false;
        ++openVersion;
    }
    private void OnDestroy() { HideMe(); }
    private void Update() { if (!TBCheatView.BlocksGameInput && Input.GetKeyDown(KeyCode.Escape) && !busy) Close(); }
    public static void Close() { UIMgr.Instance.HidePanel<GameActionPanel>(); }

    private static bool Open(bool holdsOperation, Action<GameActionPanel> configure)
    {
        if (IsOpen || !SceneInputGate.CanOperateUI || DungeonMgr.Instance.IsRunning) return false;
        IsOpen = true;
        HoldsOperation = holdsOperation;
        int version = ++openVersion;
        UIMgr.Instance.ShowPanel<GameActionPanel>(E_UILayer.Top, panel =>
        {
            if (version != openVersion) return;
            panel.requestVersion = version;
            configure(panel);
        }, onFailed: () =>
        {
            if (version != openVersion) return;
            IsOpen = HoldsOperation = false;
            TipPanel.Instance?.ShowSystemTip("操作窗口加载失败，请重试");
        });
        return true;
    }

    public static bool OpenManualSave() => Open(false, p =>
    {
        p.confirmingSlot = -1;
        p.ShowSlots();
    });

    private void ShowSlots(string status = null)
    {
        ClearRows();
        heading.text = status ?? "手动保存\n独立档位互不影响；继续游戏始终读取临时档";
        for (int i = 1; i < SaveMgr.SlotCount; ++i)
        {
            int slot = i;
            SaveGameData info = SaveMgr.Instance.GetSlotInfo(slot);
            string description = info == null ? "空档位或无法读取的旧档" : info.saveName + "\n" + info.saveTime;
            AddRow($"档位 {slot}：{description}\n点击选择保存", () => ConfirmSave(slot));
        }
    }

    private void ConfirmSave(int slot)
    {
        confirmingSlot = slot;
        ClearRows();
        heading.text = $"保存到独立档位 {slot}？\n已有内容将被覆盖，其他档位与临时档不受影响";
        AddRow("确认保存", () =>
        {
            if (requestVersion != openVersion || confirmingSlot != slot) return;
            SaveMgr.Instance.Save(slot, "独立档位 " + slot);
            confirmingSlot = -1;
            ShowSlots(SaveMgr.Instance.LastOpMsg);
        });
        AddRow("取消，返回档位列表", () => { confirmingSlot = -1; ShowSlots(); });
    }

    public static bool OpenRecipes(List<ForgeQueue.Recipe> recipes, Action onProduced) => Open(true, panel =>
    {
        panel.ClearRows();
        panel.heading.text = "请选择升级 / 合成配方\n仅消耗所列数量，其余物品仍可回收";
        int vendorId = GameRuntime.CurrentVendorId;
        int revision = GameRuntime.ForgeQueue.Revision;
        foreach (ForgeQueue.Recipe recipe in recipes)
        {
            var text = new StringBuilder(TBConfigMgr.Instance.GetEquip(recipe.ResultId).name);
            text.Append(recipe.Upgrade ? "（升级）" : "（合成）").Append("  金币 ").Append(recipe.Gold);
            foreach (var cost in recipe.Costs)
                text.Append("\n").Append(TBConfigMgr.Instance.GetItem(cost.Key).name).Append(" × ").Append(cost.Value);
            panel.AddRow(text.ToString(), () =>
            {
                if (vendorId != GameRuntime.CurrentVendorId || revision != GameRuntime.ForgeQueue.Revision)
                {
                    panel.heading.text = "投放内容已变化，请关闭窗口后重新检查配方";
                    return;
                }
                bool success = GameRuntime.ForgeQueue.Execute(recipe, out string message);
                if (success)
                {
                    Close();
                    onProduced?.Invoke();
                }
                else panel.heading.text = message;
                TipPanel.Instance?.ShowSystemTip(message);
            });
        }
    });
}

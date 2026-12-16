using System.Collections.Generic;
using TBGame;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 开始面板（Begin场景 游戏正式开始前的入口面板）
/// 继续游戏（上次存档）/开启新游戏/加载存档/设置/退出；
/// 每个已有存档在saveContent下动态创建一个SaveItem条目，点击条目的加载即使用该存档游玩
/// （自动勾选为游玩中槽位 后续自动存档覆盖该档）；
/// 开始游戏后跳转到Map大厅场景 关闭本面板并打开TitlePanel
/// </summary>
public class BeginPanel : BasePanel
{
    public Button continueGame;
    public Button newGame;
    public Button loadGame;
    public Button setting;
    public Button exit;
    public Transform saveContent;
    public GameObject saveItemPrefab;

    protected override void Awake()
    {
        base.Awake();
        continueGame.onClick.AddListener(OnContinueGame);
        newGame.onClick.AddListener(OnNewGame);
        //加载存档按钮负责展开/收起存档条目列表
        loadGame.onClick.AddListener(() => saveContent.gameObject.SetActive(!saveContent.gameObject.activeSelf));
        setting.onClick.AddListener(() => UIMgr.Instance.ShowPanel<SettingPanel>(E_UILayer.Top));
        exit.onClick.AddListener(OnExitGame);
    }

    public override void ShowMe()
    {
        RefreshSaveList();
    }

    public override void HideMe()
    {
    }

    //刷新存档条目列表：每个已有存档创建一个SaveItem并填好描述
    private void RefreshSaveList()
    {
        for (int i = saveContent.childCount - 1; i >= 0; --i)
            Destroy(saveContent.GetChild(i).gameObject);

        for (int i = 0; i < SaveMgr.SlotCount; ++i)
        {
            SaveGameData data = SaveMgr.Instance.GetSlotInfo(i);
            if (data == null)
                continue;
            GameObject obj = Instantiate(saveItemPrefab, saveContent);
            SaveItem item = obj.GetComponent<SaveItem>();
            if (item == null)
                continue;
            //条目描述：存档名 + 保存时间（自动存档额外标记）
            if (item.description != null)
                item.description.text = $"[{(data.isAuto ? "自动" : "手动")}] {data.saveName}\n{data.saveTime}";
            int slot = i;
            //点击条目加载此存档：相当于使用此存档游玩（自动存档覆盖该档）
            if (item.loadGame != null)
                item.loadGame.onClick.AddListener(() => OnLoadSlot(slot));
        }
    }

    //继续游戏固定读取临时档；缺失或损坏时不擅自覆盖为新游戏。
    private void OnContinueGame()
    {
        OnLoadSlot(SaveMgr.AutoSlotIndex);
    }

    //开启新游戏（当前阶段暂不绑定手动存档槽 写入自动存档槽）
    private void OnNewGame()
    {
        if (!SaveMgr.Instance.NewGame(SaveMgr.AutoSlotIndex))
        {
            ShowFailure();
            return;
        }
        EnterGame();
    }

    //加载指定槽位存档并开始游戏
    private void OnLoadSlot(int slot)
    {
        if (!SaveMgr.Instance.Load(slot))
        {
            ShowFailure();
            return;
        }
        EnterGame();
    }

    //退出游戏（退出前补一次自动存档 副本中由存档系统自行跳过）
    private void OnExitGame()
    {
        SaveMgr.Instance.SaveOnExit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private static void ShowFailure()
    {
        string message = SaveMgr.Instance.LastOpMsg;
        UIMgr.Instance.ShowPanel<TipPanel>(E_UILayer.System, p => p.ShowSystemTip(message, 6f));
    }

    //按读档恢复的地点进入游戏，读手动档不会改变后续自动保存的目标。
    public static void EnterGame()
    {
        if (!SceneMgr.Instance.LoadSceneAsyn(SaveMgr.Instance.CurrentSceneName, () =>
        {
            UIMgr.Instance.HidePanel<BeginPanel>();
            UIMgr.Instance.ShowPanel<TitlePanel>(E_UILayer.Middle);
            UIMgr.Instance.ShowPanel<TipPanel>(E_UILayer.System);
        })) ShowFailure();
    }
}

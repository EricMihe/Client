using TBGame;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 游戏启动入口（Init场景中已放置挂载本脚本的对象）
/// 职责：注册全部游戏配置、初始化存档/任务系统、
/// 把Init场景的MainCamera做成跨场景不移除的主摄像机（切场景后清理其它场景的摄像机 仅保留UI摄像机）、
/// 每帧驱动存档系统的定时自动存档，并在Init初始化完成后跳转到Begin场景显示BeginPanel
/// </summary>
public class GameEntry : MonoBehaviour
{
    //防止重复进入Init场景时重复初始化（整个生命周期只初始化一次）
    private static bool initialized;

    //跨场景不移除的主摄像机（使用Init场景中的MainCamera）
    private Camera mainCamera;

    private void Awake()
    {
        if (initialized)
        {
            Destroy(gameObject);
            return;
        }
        initialized = true;
        DontDestroyOnLoad(gameObject);

        InitGameSystems();
        PersistMainCamera();
        if (TBCheatView.IsAvailable)
            gameObject.AddComponent<TBCheatView>();

        //之后每次切场景都清理新场景自带的其它摄像机
        SceneManager.sceneLoaded += OnSceneLoaded;

        //Begin场景为游戏开始的正式场景：Init初始化后跳转并显示BeginPanel
        SceneMgr.Instance.LoadSceneAsyn("Begin", () =>
        {
            UIMgr.Instance.ShowPanel<BeginPanel>(E_UILayer.Middle);
        });
    }

    //初始化全部游戏系统（顺序：配置注册 → 存档系统 → 任务系统）
    private void InitGameSystems()
    {
        //注册全部游戏配置（当前为代码注册 后期可无缝替换为Excel/Json表）
        TBDemoData.Install();

        //叠加安装独立配置资产（Resources/Configs/<类别>/ 每条配置一个asset 新配置流程的正式入口）
        TBConfigAssetInstaller.Install();

        //存档系统：先挂接开新游戏的初始内容回调 再初始化自动存档钩子与闪退提前存档
        SaveMgr.Instance.OnNewGameSetup += TBDemoData.SetupDemoGame;
        SaveMgr.Instance.Init();
        SaveMgr.Instance.EnableCrashGuard();

        //派遣与锻造托管已经由存档恢复；这里只关闭持有旧实例引用的界面。
        SaveMgr.Instance.OnGameReplaced += OnGameReplaced;

        //任务系统初始化（挂接目标进度统计节点）
        QuestMgr.Instance.Init();
        ScenePresentationMgr.Instance.Init();

        //交互物的切场景收尾：SceneMgr 在真正加载新场景前广播 这里把配了“自动回收”的免费拾取物收进存储
        //（本对象常驻不移除 订阅一次即终身有效 故不需要在 OnDestroy 里退订）
        EventCenter.Instance.AddEventListener(WorldEventType.E_SceneLeaving, InteractiveObjMgr.Instance.OnSceneLeaving);
    }

    private void OnGameReplaced(int slot)
    {
        UIMgr.Instance.HidePanel<RightPanel>(true);
        UIMgr.Instance.HidePanel<CharacterPanel>(true);
        UIMgr.Instance.HidePanel<QuestPanel>(true);
        UIMgr.Instance.HidePanel<LeftPanel>(true);
        UIMgr.Instance.HidePanel<ActionPanel>(true);
        UIMgr.Instance.HidePanel<GameActionPanel>(true);
        BattleMgr.Instance.ResetBattle();
    }

    //把Init场景的主摄像机做成常驻（整个游戏共用这一个场景摄像机渲染场景内容）
    private void PersistMainCamera()
    {
        mainCamera = Camera.main;
        if (mainCamera != null)
            DontDestroyOnLoad(mainCamera.gameObject);
        else
            Debug.LogWarning("[入口] Init场景找不到MainCamera 跨场景摄像机缺失");
        CleanupOtherCameras();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        CleanupOtherCameras();
        CleanupExtraAudioListeners();
    }

    //清理新场景自带的多余AudioListener（每个场景的摄像机常自带一个 不销毁会报重复监听警告）
    private void CleanupExtraAudioListeners()
    {
        AudioListener[] listeners = FindObjectsOfType<AudioListener>();
        for (int i = 1; i < listeners.Length; ++i)
            Destroy(listeners[i]);
    }

    //清理场景中的其它摄像机：保留常驻主摄像机与渲染UGUI的UI摄像机 其余一律销毁
    private void CleanupOtherCameras()
    {
        Camera[] cameras = FindObjectsOfType<Camera>();
        Camera uiCamera = UIMgr.Instance.UiCamera;
        for (int i = 0; i < cameras.Length; ++i)
        {
            Camera cam = cameras[i];
            if (cam == null || cam == mainCamera)
                continue;
            if (uiCamera != null && cam.gameObject == uiCamera.gameObject)
                continue;
            Destroy(cam.gameObject);
        }
    }

    private void Update()
    {
        //驱动定时自动存档与副本期间顺延的补存
        ScenePresentationMgr.Instance.Tick();
        SaveMgr.Instance.Tick(Time.unscaledDeltaTime);

        //消费待播剧本队列（幂等入口）副本门控不在这里：
        //即时演出在副本中也要演 大厅演出才等副本结束（准入判定见 GameEventMgr.HasPlayablePending）
        DialogueMgr.Instance.TryPlayPending();
    }

    //退出游戏时自动存档（副本挑战期间由存档系统自行跳过）
    private void OnApplicationQuit()
    {
        SaveMgr.Instance.SaveOnExit();
    }

    //切后台/失焦时提前存档（应对移动端杀进程、强制退出等来不及走正常退出流程的情况）
    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
            SaveMgr.Instance.SaveOnExit();
    }
}

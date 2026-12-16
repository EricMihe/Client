using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using TBGame;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 对话演出面板（预制体动态创建版本 由 UIMgr 从 Resources/UI/DialoguePanel 加载）
/// 两种互斥演出方式：对话式演出（节点流中出现过说话者）与全景式演出（纯旁白）；
/// 两种方式共用同一套图片条目（ShowPictureItemPrefab）与对话选项条目（DialogueItemPrefab）预制体；
/// 剧本单路管线：演出对象是一条待播剧本（PendingScript 由事件的"某一剧本待播"变化登记）
/// 节点流取自 DialogueScriptConfig；选项 = 剧本配置的固定选项 + 事件变化追加的动态分支（世界状态档案）；
/// 演出内容一律来自配置 面板自身不做任何业务判定（开演/结束/选中分支的事实走 GameEventMgr.Notify 上报）
/// </summary>
public class DialoguePanel : BasePanel
{
    public GameObject DialogueItemPrefab;
    public GameObject ShowPictureItemPrefab;

    public GameObject dialogue;
    public TextMeshProUGUI dialogueText;
    public Transform dialoguePicturePoint;
    public Transform dialogueItemPoint;

    public GameObject fullMap;
    public TextMeshProUGUI fullMapText;
    public Transform fullMapPicturePoint;
    public Transform fullMapItemPoint;

    #region 演出参数

    //打字机每个字的间隔（秒）
    private const float CharInterval = 0.035f;

    //立绘进出场动画时长（秒）
    private const float PortraitAnimTime = 0.3f;

    //立绘滑入的起始横向偏移（像素 按参考分辨率1920×1080）
    private const float SlideOffset = 500f;

    //非说话者立绘的压暗颜色（说话者为纯白）
    private static readonly Color DimColor = new Color(0.55f, 0.55f, 0.55f, 1f);

    #endregion

    #region 演出状态

    //本次演出结束后的回调（由 DialogueMgr 传入 用于出队并继续消费队列）
    private Action onPlayFinished;

    //正在演出的剧本配置ID（0=当前没有在演出的剧本 结束上报与动态分支查询都靠它）
    private int playingScriptId;

    //本次演出的节点流（剧本节点）
    private List<DialogueNodeConfig> nodes = new List<DialogueNodeConfig>();

    //本次演出是否使用全景式（无说话者的纯旁白演出）
    private bool useFullMap;

    //正在跑的演出协程（挂在 MonoMgr 上 null 表示当前空闲）
    private Coroutine playRoutine;

    //打字机是否正在逐字显示（此时点击表示"立即全显"而非"推进"）
    private bool isTyping;

    //本句要求立即全显
    private bool skipTyping;

    //本句要求推进到下一节点
    private bool advanceRequested;

    //是否正在等待玩家选择选项（此时禁止推进）
    private bool waitingChoice;

    //玩家选中的选项下标
    private int pickedIndex;

    //三个立绘槽位的动态条目（下标 = 槽位枚举值-1 依次为左/中/右 按需创建）
    private ShowPictureItem[] portraits = new ShowPictureItem[3];

    //当前创建的对话选项条目实例
    private List<GameObject> choiceItems = new List<GameObject>();

    //外部注入的选项（由场景交互物给出 如任务栏的接取/上一页/下一页 并列显示在剧本自带选项之后）
    //剧本自带的选项只能同剧本内跳转（见 DialogueChoiceConfig.jumpToNode）无法跨剧本翻页 故需要这条通道
    //不在 ResetStage 里清：每次开演前由 DialogueMgr 显式设置（队列演出设为空 直接演出设为本次要用的）
    private List<DialogueExternalChoice> externalChoices = new List<DialogueExternalChoice>();

    //外部选项的提供者（每次弹出选项时调用 重建外部选项 供选项要随状态变化的场景使用：
    //如任务栏接取后“接取任务”选项应消失而翻页保留）提供者与静态列表二选一 设谁用谁
    private Func<List<DialogueExternalChoice>> externalChoiceProvider;

    //被选中的外部选项要求“先结束本次演出再执行回调”时暂存在这里（演出结束后由 FinishPlay 执行）
    //必须延后：回调里往往要另起一场演出（如任务栏翻页）而执行回调时 IsPlaying 仍为true 会被直接演出的入口拒掉
    private Action afterPlayAction;

    //本面板产生的全部Tween（隐藏时统一Kill 防泄漏）
    private List<Tween> tweens = new List<Tween>();

    //面板根部的背景图（预制体上若挂了Image则用于切换演出背景 没有则跳过）
    private Image bgImage;
    private DialogueTimelineRenderer timelineRenderer;
    private RectTransform timelineChoiceViewport;
    private RectTransform timelineChoiceContent;
    private bool usingTimeline;
    private Color legacyBackgroundColor;
    private bool legacyDialoguePicturesActive;
    private bool legacyFullMapPicturesActive;
    private Tween screenShake;
    private Vector2 screenShakeOrigin;
    private DialogueScriptConfig playingScript;
    private DialoguePlaybackClock playbackClock;
    private DialogueSequenceAudio sequenceAudio;
    private bool playbackActive;
    private bool paused;
    private bool autoAdvance;
    private float playbackSpeed = 1f;
    private bool waitingAdvance;
    private int sessionVersion;
    private int choiceVersion;
    private int consumedInputFrame = -1;
    private int timelineTickFrame = -1;
    private RectTransform playbackControls;
    private TextMeshProUGUI pauseLabel;
    private TextMeshProUGUI autoLabel;
    private TextMeshProUGUI speedLabel;
    private TextMeshProUGUI playbackHint;
    private readonly List<DialogueExternalChoice> displayedExternalChoices = new List<DialogueExternalChoice>();

    #endregion

    /// <summary>当前是否正在演出（包含同步开始到协程句柄就绪的窗口）</summary>
    public bool IsPlaying => playbackActive;

    /// <summary>
    /// 是否还欠着一个“演出结束后才执行”的外部选项回调（供 DialogueMgr 判断要不要接管面板）
    /// 欠着的时候管理器不能接着播队列、也不能隐藏面板：前者会让回调被 IsPlaying 拒掉 后者的 HideMe 会把回调直接清掉
    /// （典型场景：任务栏的翻页回调要立刻另起一场演出 见 QuestBoardInteractiveObj）
    /// </summary>
    public bool HasDeferredAction => afterPlayAction != null;

    protected override void Awake()
    {
        base.Awake();
        bgImage = GetComponent<Image>();
        //点击面板任意位置：打字中→立即全显 否则→推进下一句（等待选项时点击无效）
        UIItemUtil.AddClick(gameObject, OnStageClicked);
        ResetStage();
    }

    private void OnDestroy()
    {
        StopPlayRoutine();
        KillTweens();
        timelineRenderer?.Dispose();
        timelineRenderer = null;
    }

    public override void ShowMe()
    {
        ResetStage();
    }

    public override void HideMe()
    {
        StopPlayRoutine();
        ClearTimeline();
        KillTweens();
        ClearChoices();
        ClearPortraits();
        //外部选项、提供者与延后回调一并清掉：面板收起即本次演出彻底结束 不该把它们带到下一场
        externalChoices.Clear();
        externalChoiceProvider = null;
        afterPlayAction = null;
    }

    #region 对外接口

    /// <summary>显示面板（演出开始前由 DialogueMgr 调用）</summary>
    public void Show()
    {
        gameObject.SetActive(true);
        //对话演出期间场景交互被阻断 悬停在交互物上的提示不应残留（物理射线不感知UI 不会自动触发OnMouseExit）
        if (TipPanel.Instance != null)
        {
            TipPanel.Instance.HideInteractiveTip();
            TipPanel.Instance.HideExtraTip();
        }
    }

    /// <summary>
    /// 隐藏面板（待播队列播完后由 DialogueMgr 调用）
    /// 顺带做全部清理：停协程、Kill全部Tween、清空立绘与选项条目
    /// </summary>
    public void Hide()
    {
        HideMe();
        gameObject.SetActive(false);
    }

    /// <summary>
    /// 中断当前演出（读档/开新游戏导致待播队列被整体替换时由 DialogueMgr 调用）
    /// 与正常播完不同：绝不能再回调 onPlayFinished（走 FinishPending 会误出队新存档的队列）
    /// 也不上报"剧本演出结束"（这场演出作废 不是事实）因此先清掉回调与剧本ID再走 Hide 的全部清理
    /// </summary>
    public void Abort()
    {
        onPlayFinished = null;
        playingScriptId = 0;
        Hide();
    }

    /// <summary>
    /// 播放一条待播剧本的演出
    /// </summary>
    /// <param name="pending">要演出的待播剧本（节点流取其 scriptId 引用的剧本配置）</param>
    /// <param name="onFinished">演出播完的回调（由 DialogueMgr 负责出队与继续消费队列）</param>
    /// <param name="forceFullMap">强制全景式演出（任务栏任务描述等 忽略节点流里是否有说话者）</param>
    public void Play(PendingScript pending, Action onFinished, bool forceFullMap = false)
    {
        StopPlayRoutine();
        ResetStage();
        onPlayFinished = onFinished;
        playingScriptId = pending == null ? 0 : pending.scriptId;
        nodes = BuildNodes(playingScriptId);
        playbackActive = true;
        int session = sessionVersion;
        consumedInputFrame = Time.frameCount;

        //演出方式判定：强制全景时直接全景；否则节点流中出现过说话者即为对话式演出 反之为全景式演出（两者互斥）
        useFullMap = forceFullMap || !HasSpeaker(nodes);
        if (dialogue != null)
            dialogue.SetActive(!useFullMap);
        if (fullMap != null)
            fullMap.SetActive(useFullMap);

        if (nodes.Count == 0)
        {
            //入队时已校验过剧本存在 走到这里只剩剧本无节点的容错：不算演出过 不上报开始与结束
            playingScriptId = 0;
            FinishPlay();
            return;
        }
        //开演即上报（连锁触发出的新剧本会排在本剧本之后播）
        GameEventMgr.Instance.Notify(E_GameEventTriggerType.ScriptStarted, playingScriptId);
        if (session == sessionVersion && playbackActive)
            playRoutine = MonoMgr.Instance.StartCoroutine(RunNodes(session));
    }

    /// <summary>只暂停本面板时钟、音频和Tween，不修改全局Time.timeScale。</summary>
    public void SetPaused(bool value)
    {
        paused = value;
        if (playbackClock != null) playbackClock.Paused = value;
        sequenceAudio?.SetPaused(value);
        foreach (Tween tween in tweens)
        {
            if (tween == null || !tween.active) continue;
            if (value) tween.Pause();
            else tween.Play();
        }
        RefreshPlaybackControls();
    }

    public void SetAutoAdvance(bool value)
    {
        autoAdvance = value;
        RefreshPlaybackControls();
    }

    /// <summary>编排和本面板Tween速度；配音保持原速，自动等待仍会检查配音。</summary>
    public void SetPlaybackSpeed(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value)) return;
        playbackSpeed = Mathf.Clamp(value, 0.25f, 4f);
        foreach (Tween tween in tweens)
            if (tween != null && tween.active) tween.timeScale = playbackSpeed;
        RefreshPlaybackControls();
    }

    /// <summary>
    /// 设置本次演出要并列显示的外部选项（由场景交互物经 DialogueMgr 注入 如任务栏的接取/上一页/下一页）
    /// 传null或空列表即清空；外部选项接在剧本自带选项之后显示 下标连续（演出主循环按合并后的下标取）
    /// 出现时机：节点自带选项时并列其后；节点是最后一个时替代“点击继续”（故纯描述类剧本不必配任何选项）
    /// </summary>
    public void SetExternalChoices(List<DialogueExternalChoice> choices)
    {
        externalChoiceProvider = null;
        externalChoices.Clear();
        if (choices != null)
            externalChoices.AddRange(choices);
    }

    /// <summary>
    /// 设置外部选项提供者（每次弹出选项时调用 重建外部选项列表 供选项要随状态变化的场景使用
    /// 如任务栏接取后“接取任务”选项消失而翻页保留）与 SetExternalChoices 二选一 设谁用谁
    /// </summary>
    public void SetExternalChoiceProvider(Func<List<DialogueExternalChoice>> provider)
    {
        externalChoices.Clear();
        externalChoiceProvider = provider;
        RefreshExternalChoices();
    }

    //按提供者重建当前外部选项列表（没设提供者时保持静态列表不动）
    private void RefreshExternalChoices()
    {
        if (externalChoiceProvider == null)
            return;
        int session = sessionVersion;
        Func<List<DialogueExternalChoice>> provider = externalChoiceProvider;
        externalChoices.Clear();
        List<DialogueExternalChoice> provided = provider();
        if (session == sessionVersion && provider == externalChoiceProvider && provided != null)
            externalChoices.AddRange(provided);
    }

    #endregion

    #region 节点流播放

    //取剧本的节点流（演出对象只有剧本一路 事件本身不承载对话内容）
    private List<DialogueNodeConfig> BuildNodes(int scriptId)
    {
        List<DialogueNodeConfig> result = new List<DialogueNodeConfig>();
        playingScript = TBConfigMgr.Instance.GetDialogueScript(scriptId);
        if (playingScript != null && playingScript.nodes != null && playingScript.nodes.Count > 0)
            result.AddRange(playingScript.nodes);
        else
            Debug.LogWarning($"[对话] 剧本[{scriptId}]缺失或无节点 演出直接结束");
        return result;
    }

    //节点流中是否出现过说话者（决定本次走对话式还是全景式演出）
    private static bool HasSpeaker(List<DialogueNodeConfig> nodeList)
    {
        for (int i = 0; i < nodeList.Count; ++i)
        {
            if (nodeList[i] != null && !string.IsNullOrEmpty(nodeList[i].speakerName))
                return true;
        }
        return false;
    }

    //演出主流程：逐节点执行舞台表现 → 打字机 → 选项分支或等待推进
    private IEnumerator RunNodes(int session)
    {
        // 先让StartCoroutine返回句柄；零时长/空文本也不会覆盖完成回调中新开的协程。
        yield return null;
        int index = 0;
        while (session == sessionVersion && playbackActive && index >= 0 && index < nodes.Count)
        {
            while (paused && session == sessionVersion) yield return null;
            if (session != sessionVersion) yield break;
            DialogueNodeConfig node = nodes[index];
            string nodeId = DialogueFlow.NodeId(playingScript, index);
            if (node == null || string.IsNullOrEmpty(nodeId) || DialogueFlow.FindNode(playingScript, nodeId) != index
                || !ReferenceEquals(playingScript.nodes[index], node))
            {
                Debug.LogError($"[对话] 剧本[{playingScriptId}]节点[{index}]为空、ID无效或播放中被重排，停止而不猜测跳转");
                break;
            }
            bool hasTimeline = HasTimeline(node.timeline);
            consumedInputFrame = Time.frameCount;
            if (hasTimeline)
                yield return RunTimeline(node);
            else
            {
                ClearTimeline();
                ApplyStage(node);
                yield return RunTypewriter(node);
            }
            if (session != sessionVersion) yield break;

            List<DialogueChoiceConfig> choices = BuildChoices(nodeId, node);
            bool isLastNode = index == nodes.Count - 1;
            RefreshExternalChoices();
            if (session != sessionVersion) yield break;
            bool showExternal = externalChoices.Count > 0 && (choices.Count > 0 || isLastNode);
            if (choices.Count > 0 || showExternal)
            {
                bool stayOnNode = true;
                while (stayOnNode && session == sessionVersion)
                {
                    RefreshExternalChoices();
                    if (session != sessionVersion) yield break;
                    if (choices.Count == 0 && externalChoices.Count == 0)
                    {
                        index = -1;
                        break;
                    }
                    ShowChoices(choices);
                    while (waitingChoice && session == sessionVersion)
                    {
                        TickTimeline();
                        yield return null;
                    }
                    if (session != sessionVersion) yield break;
                    int picked = pickedIndex;
                    int externalIndex = picked - choices.Count;
                    DialogueExternalChoice external = externalIndex >= 0 && externalIndex < displayedExternalChoices.Count
                        ? displayedExternalChoices[externalIndex] : null;
                    ClearChoices();
                    if (picked < 0)
                    {
                        Debug.LogError("[对话] 选项UI不可用，结束演出但不代选或上报分支");
                        index = -1;
                        break;
                    }
                    if (picked < choices.Count)
                    {
                        DialogueChoiceConfig choice = choices[picked];
                        int target = DialogueFlow.ResolveChoice(playingScript, choice);
                        if (target == -2 || target >= nodes.Count)
                        {
                            Debug.LogError($"[对话] 剧本[{playingScriptId}]选项[{picked}]目标丢失或歧义，保留选择，不按旧下标猜测");
                            yield return null;
                            continue;
                        }
                        if (choice.reportCustomId != 0)
                            GameEventMgr.Instance.Notify(E_GameEventTriggerType.Custom, choice.reportCustomId);
                        if (session != sessionVersion) yield break;
                        if (choice.branchId != 0)
                            GameEventMgr.Instance.Notify(E_GameEventTriggerType.ScriptBranchPicked, playingScriptId, choice.branchId);
                        if (session != sessionVersion) yield break;
                        index = target;
                        stayOnNode = false;
                        continue;
                    }
                    if (external == null)
                    {
                        Debug.LogWarning("[对话] 外部选项已失效，重新显示本节点选项");
                        yield return null;
                        continue;
                    }
                    if (external.closeAfterClick)
                    {
                        // 必须交给FinishPlay：保持HasDeferredAction直至管理器完成本场回调。
                        afterPlayAction = external.onClick;
                        index = -1;
                        stayOnNode = false;
                        continue;
                    }
                    external.onClick?.Invoke();
                    if (session != sessionVersion) yield break;
                }
                continue;
            }

            if (hasTimeline)
            {
                if (node.timeline.waitForInput)
                    yield return WaitAdvance();
            }
            else if (!isLastNode)
                yield return WaitAdvance();
            if (session != sessionVersion) yield break;
            if (isLastNode) break;
            ++index;
        }
        if (session == sessionVersion && playbackActive) FinishPlay();
    }

    private static bool HasTimeline(DialogueTimelineConfig timeline)
    {
        // 旧资产的三个列表全空时仍走旧立绘/正文；显式继承或空舞台也可作为新版节点。
        return timeline != null && (timeline.inheritStage || timeline.explicitDuration
            || (timeline.tracks != null && timeline.tracks.Count > 0)
            || (timeline.waits != null && timeline.waits.Count > 0)
            || (timeline.audio != null && timeline.audio.Count > 0));
    }

    //本节点的有效选项 = 剧本配置的固定选项 + 事件的"为某一剧本添加某一分支"变化追加的动态分支
    private List<DialogueChoiceConfig> BuildChoices(string nodeId, DialogueNodeConfig node)
    {
        List<DialogueChoiceConfig> result = new List<DialogueChoiceConfig>();
        if (node.choices != null)
            result.AddRange(node.choices);
        List<DialogueChoiceConfig> added = playingScriptId == 0 || string.IsNullOrEmpty(nodeId)
            ? null
            : WorldStateStore.Instance.GetScriptBranches(playingScriptId, nodeId);
        for (int i = 0; added != null && i < added.Count; ++i)
            result.Add(added[i]);
        return result;
    }

    //一条剧本演出完毕：先上报结束再清空协程句柄回调（回调中可能同步开始播下一条剧本 故上报与状态清理都要先做完）
    private void FinishPlay()
    {
        playRoutine = null;
        playbackActive = false;
        ++sessionVersion;
        ++choiceVersion;
        isTyping = false;
        waitingChoice = false;
        waitingAdvance = false;
        sequenceAudio?.Dispose();
        sequenceAudio = null;
        playbackClock = null;
        playingScript = null;
        if (playbackControls != null) playbackControls.gameObject.SetActive(false);
        int finishedScriptId = playingScriptId;
        playingScriptId = 0;
        Action callBack = onPlayFinished;
        onPlayFinished = null;
        if (finishedScriptId != 0)
            GameEventMgr.Instance.Notify(E_GameEventTriggerType.ScriptFinished, finishedScriptId);
        //延后回调先取到局部但暂不清字段：结束回调那头（DialogueMgr.OnDirectPlayed）要靠 HasDeferredAction 识别“还欠一次翻页”
        //从而不接管面板（接着播队列会让回调被 IsPlaying 拒掉 隐藏面板则会把回调直接清掉）
        //取到局部后再清：即使那头还是把面板收了 玩家点下的那一次翻页/接取也一定执行
        Action deferred = afterPlayAction;
        int finishedSession = sessionVersion;
        callBack?.Invoke();
        // 回调可能同步开了新场次，不能抹掉新场次自己的延后动作。
        if (finishedSession == sessionVersion || ReferenceEquals(afterPlayAction, deferred))
            afterPlayAction = null;
        //延后回调放在最后执行（此时 IsPlaying 已为false 回调里另起一场演出才不会被拒）
        deferred?.Invoke();
    }

    //打字机：TMP 的 maxVisibleCharacters 逐字放开（不重建文本网格 零GC）
    private IEnumerator RunTypewriter(DialogueNodeConfig node)
    {
        TextMeshProUGUI bodyText = CurrentBodyText();
        if (bodyText == null)
            yield break;

        //有说话者时把说话者名字并入正文展示（全景式纯旁白直接显示正文）
        bool narration = string.IsNullOrEmpty(node.speakerName);
        bodyText.text = narration || string.IsNullOrEmpty(node.text)
            ? (node.text ?? string.Empty)
            : $"{node.speakerName}：{node.text}";
        bodyText.maxVisibleCharacters = 0;
        //先强制刷新一次网格才能拿到准确的字符数
        bodyText.ForceMeshUpdate();
        //面板刚加载同帧开演时 TMP 可能尚未完成初始化（textInfo 为 null），等一帧再重试
        if (bodyText.textInfo == null)
        {
            yield return null;
            bodyText.ForceMeshUpdate();
        }
        if (bodyText.textInfo == null)
            yield break;
        int total = bodyText.textInfo.characterCount;
        skipTyping = false;

        if (total == 0)
        {
            isTyping = false;
            yield break;
        }

        isTyping = true;
        int shown = 0;
        float timer = 0f;
        while (shown < total)
        {
            if (paused)
            {
                yield return null;
                continue;
            }
            //打字中点击 → 立即全显
            if (skipTyping)
                break;
            timer += Time.unscaledDeltaTime * playbackSpeed;
            while (timer >= CharInterval && shown < total)
            {
                timer -= CharInterval;
                ++shown;
            }
            bodyText.maxVisibleCharacters = shown;
            yield return null;
        }
        bodyText.maxVisibleCharacters = total;
        isTyping = false;
        skipTyping = false;
    }

    private IEnumerator RunTimeline(DialogueNodeConfig node)
    {
        if (!usingTimeline)
        {
            KillTweens();
            legacyBackgroundColor = bgImage != null ? bgImage.color : Color.clear;
            legacyDialoguePicturesActive = dialoguePicturePoint != null && dialoguePicturePoint.gameObject.activeSelf;
            legacyFullMapPicturesActive = fullMapPicturePoint != null && fullMapPicturePoint.gameObject.activeSelf;
            usingTimeline = true;
        }
        if (dialogue != null) dialogue.SetActive(false);
        if (fullMap != null) fullMap.SetActive(false);
        if (dialoguePicturePoint != null) dialoguePicturePoint.gameObject.SetActive(false);
        if (fullMapPicturePoint != null) fullMapPicturePoint.gameObject.SetActive(false);
        if (bgImage != null) bgImage.color = Color.clear;
        if (timelineRenderer == null)
        {
            TextMeshProUGUI body = CurrentBodyText();
            timelineRenderer = new DialogueTimelineRenderer((RectTransform)transform,
                body != null ? body.font : TMP_Settings.defaultFontAsset);
        }
        timelineRenderer.Build(node);
        ApplyAudio(node);
        playbackClock = new DialoguePlaybackClock();
        playbackClock.Reset(node.timeline);
        playbackClock.Paused = paused;
        if (sequenceAudio == null) sequenceAudio = new DialogueSequenceAudio();
        sequenceAudio.Build(node.timeline);
        sequenceAudio.SetPaused(paused);
        skipTyping = false;
        advanceRequested = false;
        waitingAdvance = false;
        timelineTickFrame = Time.frameCount;
        // 初始零采样也能进入time=0的等待点；声音不由Sample触发。
        playbackClock.Tick(0f);
        sequenceAudio.Advance(0f, 0f);
        timelineRenderer.Sample(playbackClock.Time, playbackClock.AmbientTime);
        isTyping = timelineRenderer.IsTextRevealing(playbackClock.Time);
        EnsurePlaybackControls();
        RefreshPlaybackControls();
        while (!playbackClock.Complete)
        {
            yield return null;
            TickTimeline();
        }
        isTyping = timelineRenderer.IsTextRevealing(playbackClock.Time);
        skipTyping = false;
    }

    // 编排结束后的waitEnd/选项环节仍使用同一时钟更新氛围和会话音频。
    private void TickTimeline()
    {
        if (!usingTimeline || playbackClock == null || timelineRenderer == null || timelineTickFrame == Time.frameCount)
            return;
        timelineTickFrame = Time.frameCount;
        float previous = playbackClock.Time;
        sequenceAudio?.Advance(previous, previous);
        isTyping = timelineRenderer.IsTextRevealing(previous);
        // 等待点的自动继续只由autoDelay/配音约束；等待中的显字由点击补全，不跳动画。
        playbackClock.Tick(Time.unscaledDeltaTime * playbackSpeed,
            autoAdvance && !waitingChoice && consumedInputFrame != Time.frameCount,
            sequenceAudio != null && sequenceAudio.IsVoicePlaying);
        sequenceAudio?.Advance(previous, playbackClock.Time);
        timelineRenderer.Sample(playbackClock.Time, playbackClock.AmbientTime);
        isTyping = timelineRenderer.IsTextRevealing(playbackClock.Time);
        RefreshPlaybackControls();
    }

    private void ClearTimeline()
    {
        sequenceAudio?.Dispose();
        sequenceAudio = null;
        playbackClock = null;
        if (playbackControls != null) playbackControls.gameObject.SetActive(false);
        timelineRenderer?.Clear();
        if (timelineChoiceViewport != null)
            timelineChoiceViewport.gameObject.SetActive(false);
        if (!usingTimeline)
            return;
        usingTimeline = false;
        if (bgImage != null) bgImage.color = legacyBackgroundColor;
        if (dialogue != null) dialogue.SetActive(!useFullMap);
        if (fullMap != null) fullMap.SetActive(useFullMap);
        if (dialoguePicturePoint != null) dialoguePicturePoint.gameObject.SetActive(legacyDialoguePicturesActive);
        if (fullMapPicturePoint != null) fullMapPicturePoint.gameObject.SetActive(legacyFullMapPicturesActive);
    }

    //等待推进：点击面板任意位置推进到下一句
    private IEnumerator WaitAdvance()
    {
        advanceRequested = false;
        waitingAdvance = true;
        consumedInputFrame = Time.frameCount;
        float readTime = 0f;
        while (!advanceRequested)
        {
            TickTimeline();
            if (!paused && autoAdvance && consumedInputFrame != Time.frameCount)
            {
                readTime += Time.unscaledDeltaTime * playbackSpeed;
                if (readTime >= 1f && (sequenceAudio == null || !sequenceAudio.IsVoicePlaying))
                {
                    if (isTyping && usingTimeline)
                    {
                        timelineRenderer.CompleteText(playbackClock.Time);
                        timelineRenderer.Sample(playbackClock.Time, playbackClock.AmbientTime);
                        isTyping = timelineRenderer.IsTextRevealing(playbackClock.Time);
                        readTime = 0f;
                    }
                    else advanceRequested = true;
                }
            }
            else if (!autoAdvance) readTime = 0f;
            yield return null;
        }
        waitingAdvance = false;
        advanceRequested = false;
    }

    //同一帧跨显字/等待/节点/选项状态最多消费一次输入，不预存自由动画期间的点击。
    private void OnStageClicked()
    {
        if (!playbackActive || paused || waitingChoice || !TryConsumeInput()) return;
        if (usingTimeline && playbackClock != null)
        {
            isTyping = timelineRenderer.IsTextRevealing(playbackClock.Time);
            if (isTyping)
            {
                timelineRenderer.CompleteText(playbackClock.Time);
                timelineRenderer.Sample(playbackClock.Time, playbackClock.AmbientTime);
                isTyping = timelineRenderer.IsTextRevealing(playbackClock.Time);
                RefreshPlaybackControls();
            }
            else if (playbackClock.Waiting) playbackClock.Continue();
            else if (waitingAdvance) advanceRequested = true;
            return;
        }
        if (isTyping) skipTyping = true;
        else if (waitingAdvance) advanceRequested = true;
    }

    private bool TryConsumeInput()
    {
        if (!playbackActive || consumedInputFrame == Time.frameCount) return false;
        consumedInputFrame = Time.frameCount;
        return true;
    }

    //停止演出协程（协程挂在 MonoMgr 上 面板失活也会继续跑 必须显式停）
    private void StopPlayRoutine()
    {
        ++sessionVersion;
        ++choiceVersion;
        playbackActive = false;
        if (playRoutine != null) MonoMgr.Instance.StopCoroutine(playRoutine);
        playRoutine = null;
        isTyping = false;
        waitingChoice = false;
        waitingAdvance = false;
        advanceRequested = false;
        sequenceAudio?.Dispose();
        sequenceAudio = null;
        playbackClock = null;
    }

    #endregion

    #region 舞台表现（背景/立绘/音频/特效）

    //当前演出方式对应的正文文本组件
    private TextMeshProUGUI CurrentBodyText()
    {
        return useFullMap ? fullMapText : dialogueText;
    }

    //当前演出方式对应的图片/选项创建位置
    private Transform CurrentPicturePoint()
    {
        return useFullMap ? fullMapPicturePoint : dialoguePicturePoint;
    }

    private Transform CurrentItemPoint()
    {
        if (usingTimeline)
            return GetTimelineChoicePoint();
        return useFullMap ? fullMapItemPoint : dialogueItemPoint;
    }

    private void EnsurePlaybackControls()
    {
        if (playbackControls == null)
        {
            var bar = new GameObject("DialoguePlaybackControls", typeof(RectTransform), typeof(Image));
            playbackControls = (RectTransform)bar.transform;
            playbackControls.SetParent(transform, false);
            playbackControls.anchorMin = playbackControls.anchorMax = new Vector2(1f, 1f);
            playbackControls.pivot = new Vector2(1f, 1f);
            playbackControls.anchoredPosition = new Vector2(-18f, -18f);
            playbackControls.sizeDelta = new Vector2(540f, 88f);
            bar.GetComponent<Image>().color = new Color(0.06f, 0.08f, 0.12f, 0.92f);
            UIItemUtil.AddClick(bar, () => TryConsumeInput());
            pauseLabel = CreatePlaybackButton("Pause", 10f, () => SetPaused(!paused));
            autoLabel = CreatePlaybackButton("Auto", 184f, () => SetAutoAdvance(!autoAdvance));
            speedLabel = CreatePlaybackButton("Speed", 358f, () =>
                SetPlaybackSpeed(playbackSpeed < 1f ? 1f : playbackSpeed < 2f ? 2f : playbackSpeed < 4f ? 4f : 0.5f));
            var hint = new GameObject("Hint", typeof(RectTransform), typeof(TextMeshProUGUI));
            RectTransform rect = (RectTransform)hint.transform;
            rect.SetParent(playbackControls, false);
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.offsetMin = new Vector2(8f, 4f);
            rect.offsetMax = new Vector2(-8f, 34f);
            playbackHint = hint.GetComponent<TextMeshProUGUI>();
            ConfigureControlText(playbackHint, 17f);
        }
        playbackControls.SetAsLastSibling();
        playbackControls.gameObject.SetActive(true);
    }

    private TextMeshProUGUI CreatePlaybackButton(string name, float x, Action action)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform rect = (RectTransform)obj.transform;
        rect.SetParent(playbackControls, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -8f);
        rect.sizeDelta = new Vector2(164f, 42f);
        Image image = obj.GetComponent<Image>();
        image.color = new Color(0.2f, 0.27f, 0.36f, 1f);
        Button button = obj.GetComponent<Button>();
        button.targetGraphic = image;
        Navigation navigation = button.navigation;
        navigation.mode = Navigation.Mode.None;
        button.navigation = navigation;
        button.onClick.AddListener(() => { if (TryConsumeInput()) action(); });
        var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        RectTransform textRect = (RectTransform)label.transform;
        textRect.SetParent(rect, false);
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        TextMeshProUGUI text = label.GetComponent<TextMeshProUGUI>();
        ConfigureControlText(text, 22f);
        return text;
    }

    private void ConfigureControlText(TextMeshProUGUI text, float size)
    {
        TextMeshProUGUI body = CurrentBodyText();
        text.font = body != null ? body.font : TMP_Settings.defaultFontAsset;
        text.fontSize = size;
        text.color = Color.white;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
    }

    private void RefreshPlaybackControls()
    {
        if (playbackControls == null || !usingTimeline) return;
        pauseLabel.text = paused ? "恢复播放" : "暂停";
        autoLabel.text = autoAdvance ? "自动：开" : "自动：关";
        speedLabel.text = $"速度：{playbackSpeed:0.##}×";
        playbackHint.text = paused ? "已暂停（仅本次演出）" : waitingChoice ? "请选择分支 · 自动播放不会代选"
            : isTyping ? "点击补全文字，不跳过动画" : waitingAdvance || (playbackClock != null && playbackClock.Waiting)
                ? "点击继续" : "演出中 · 点击不会跳过动画";
    }

    private Transform GetTimelineChoicePoint()
    {
        if (timelineChoiceViewport == null)
        {
            var viewport = new GameObject("TimelineChoices", typeof(RectTransform), typeof(Image),
                typeof(RectMask2D), typeof(ScrollRect));
            timelineChoiceViewport = (RectTransform)viewport.transform;
            timelineChoiceViewport.SetParent(transform, false);
            timelineChoiceViewport.anchorMin = new Vector2(0.2f, 0.04f);
            timelineChoiceViewport.anchorMax = new Vector2(0.8f, 0.4f);
            timelineChoiceViewport.offsetMin = Vector2.zero;
            timelineChoiceViewport.offsetMax = Vector2.zero;
            viewport.GetComponent<Image>().color = Color.clear;
            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup),
                typeof(ContentSizeFitter));
            timelineChoiceContent = (RectTransform)content.transform;
            timelineChoiceContent.SetParent(timelineChoiceViewport, false);
            timelineChoiceContent.anchorMin = new Vector2(0, 1);
            timelineChoiceContent.anchorMax = Vector2.one;
            timelineChoiceContent.pivot = new Vector2(0.5f, 1);
            timelineChoiceContent.sizeDelta = Vector2.zero;
            VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ScrollRect scroll = viewport.GetComponent<ScrollRect>();
            scroll.viewport = timelineChoiceViewport;
            scroll.content = timelineChoiceContent;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
        }
        timelineChoiceViewport.SetAsLastSibling();
        if (playbackControls != null) playbackControls.SetAsLastSibling();
        timelineChoiceViewport.gameObject.SetActive(true);
        timelineChoiceContent.anchoredPosition = Vector2.zero;
        return timelineChoiceContent;
    }

    //执行一个节点的全部舞台表现（背景 → 立绘操作 → 说话者高亮 → 音频 → 屏幕特效）
    private void ApplyStage(DialogueNodeConfig node)
    {
        ApplyBackground(node.background);
        ApplyPortraitOps(node.portraitOps);
        ApplyHighlight(node.speakerSlot);
        ApplyAudio(node);
        ApplyScreenEffect(node.screenEffect, node.effectDuration);
    }

    //背景切换（空表示沿用当前背景 加载失败只警告不中断演出）
    private void ApplyBackground(string path)
    {
        if (bgImage == null || string.IsNullOrEmpty(path))
            return;
        Sprite sprite = ResMgr.Instance.Load<Sprite>(path);
        if (sprite == null)
        {
            Debug.LogWarning($"[对话] 背景图[{path}]加载失败 保持当前背景");
            return;
        }
        bgImage.sprite = sprite;
        bgImage.color = Color.white;
    }

    //立绘操作（换图/清除 + 进出场动画 加载失败则隐藏该槽位不中断演出）
    //立绘条目为动态创建的ShowPictureItem 按槽位复用 跨节点保持
    private void ApplyPortraitOps(List<DialoguePortraitOp> ops)
    {
        if (ops == null)
            return;
        for (int i = 0; i < ops.Count; ++i)
        {
            DialoguePortraitOp op = ops[i];
            int slot = SlotIndex(op.slot);
            if (slot < 0)
                continue;

            //空图路径 = 清除该槽位的立绘
            if (string.IsNullOrEmpty(op.sprite))
            {
                if (portraits[slot] != null)
                    portraits[slot].gameObject.SetActive(false);
                continue;
            }
            Sprite sprite = ResMgr.Instance.Load<Sprite>(op.sprite);
            if (sprite == null)
            {
                Debug.LogWarning($"[对话] 立绘图[{op.sprite}]加载失败 隐藏{SlotName(op.slot)}位立绘");
                if (portraits[slot] != null)
                    portraits[slot].gameObject.SetActive(false);
                continue;
            }

            ShowPictureItem item = GetOrCreatePortrait(slot);
            if (item == null || item.picture == null)
                continue;
            item.picture.sprite = sprite;
            item.gameObject.SetActive(true);
            item.picture.color = Color.white;
            PlayPortraitAnim(item, op);
        }
    }

    //按槽位取立绘条目（不存在则动态创建一个）
    private ShowPictureItem GetOrCreatePortrait(int slot)
    {
        if (portraits[slot] != null)
            return portraits[slot];
        Transform point = CurrentPicturePoint();
        if (point == null || ShowPictureItemPrefab == null)
            return null;
        GameObject obj = Instantiate(ShowPictureItemPrefab, point);
        portraits[slot] = obj.GetComponent<ShowPictureItem>();
        return portraits[slot];
    }

    //立绘动画（DOTween驱动 不阻断对话推进）
    private void PlayPortraitAnim(ShowPictureItem item, DialoguePortraitOp op)
    {
        RectTransform rect = item.transform as RectTransform;
        Image image = item.picture;
        switch (op.anim)
        {
            case E_DialoguePortraitAnim.FadeIn:
                image.color = new Color(1f, 1f, 1f, 0f);
                Track(image.DOFade(1f, PortraitAnimTime));
                break;
            case E_DialoguePortraitAnim.SlideIn:
                if (rect != null)
                {
                    //右位从右侧滑入 其余从左侧滑入
                    Vector2 home = rect.anchoredPosition;
                    float from = op.slot == E_DialogueSlot.Right ? home.x + SlideOffset : home.x - SlideOffset;
                    rect.anchoredPosition = new Vector2(from, home.y);
                    Track(rect.DOAnchorPos(home, PortraitAnimTime + 0.05f));
                }
                break;
            case E_DialoguePortraitAnim.Shake:
                if (rect != null)
                    Track(rect.DOShakeAnchorPos(PortraitAnimTime + 0.1f, 24f));
                break;
            case E_DialoguePortraitAnim.FadeOut:
                GameObject obj = item.gameObject;
                Track(image.DOFade(0f, PortraitAnimTime).OnComplete(() => obj.SetActive(false)));
                break;
        }
    }

    //说话者高亮：说话位纯白 其余位压暗（只改RGB 保留正在淡入淡出的透明度）
    //无说话者槽位（旁白）时全部恢复纯白
    private void ApplyHighlight(E_DialogueSlot speakerSlot)
    {
        int speaker = SlotIndex(speakerSlot);
        for (int i = 0; i < portraits.Length; ++i)
        {
            if (portraits[i] == null || portraits[i].picture == null || !portraits[i].gameObject.activeSelf)
                continue;
            Color target = (speaker < 0 || i == speaker) ? Color.white : DimColor;
            Color current = portraits[i].picture.color;
            portraits[i].picture.color = new Color(target.r, target.g, target.b, current.a);
        }
    }

    //音频（两个字段都可选 空则跳过 不动当前播放状态）
    private void ApplyAudio(DialogueNodeConfig node)
    {
        if (!string.IsNullOrEmpty(node.bgm))
            MusicMgr.Instance.PlayBKMusic(node.bgm);
        if (!string.IsNullOrEmpty(node.sfx))
            MusicMgr.Instance.PlaySound(node.sfx);
    }

    //屏幕特效（震屏=整个面板抖动 闪白在预制体版中若无白幕对象则跳过 都不阻断推进）
    private void ApplyScreenEffect(E_DialogueScreenEffect effect, float duration)
    {
        float time = duration > 0f ? duration : 0.4f;
        if (effect == E_DialogueScreenEffect.Shake)
        {
            RectTransform rect = transform as RectTransform;
            if (rect != null)
            {
                if (screenShake != null)
                {
                    screenShake.Kill();
                    rect.anchoredPosition = screenShakeOrigin;
                }
                screenShakeOrigin = rect.anchoredPosition;
                screenShake = rect.DOShakeAnchorPos(time, 30f).OnComplete(() =>
                {
                    rect.anchoredPosition = screenShakeOrigin;
                    screenShake = null;
                });
                Track(screenShake);
            }
        }
    }

    //重置舞台（每场演出开始前调用 立绘/选项/背景全部清理）
    //背景必须清：根节点的Image同时兼作全屏点击遮罩 上一场的背景留到下一场会串戏
    //（清空后 alpha=0 仍能有效拦截射线；同一场内“空=沿用上一节点背景”的语义不变 见 ApplyBackground）
    private void ResetStage()
    {
        ClearTimeline();
        KillTweens();
        ClearChoices();
        ClearPortraits();
        if (bgImage != null)
        {
            bgImage.sprite = null;
            bgImage.color = Color.clear;
        }
        TextMeshProUGUI bodyText = CurrentBodyText();
        if (bodyText != null)
            bodyText.text = string.Empty;
        isTyping = false;
        skipTyping = false;
        waitingChoice = false;
        waitingAdvance = false;
        advanceRequested = false;
        paused = false;
        timelineTickFrame = -1;
        //上一场遗留的延后回调作废（外部选项不在这里清：它是在 Play 之前刚被设好的 见 DialogueMgr）
        afterPlayAction = null;
    }

    #endregion

    #region 对话选项

    //弹出选项：逐条动态创建DialogueItem条目（共用预制体）并绑定选择回调
    //传入的是合并后的有效选项列表（固定选项在前 动态分支在后 pickedIndex 按该列表取）
    private void ShowChoices(List<DialogueChoiceConfig> choices)
    {
        waitingChoice = true;
        pickedIndex = -1;
        int session = sessionVersion;
        int generation = ++choiceVersion;
        consumedInputFrame = Time.frameCount;
        displayedExternalChoices.Clear();
        displayedExternalChoices.AddRange(externalChoices);
        Transform point = CurrentItemPoint();
        if (point == null || DialogueItemPrefab == null)
        {
            // UI损坏也不能替玩家选择第一项或产生分支事实。
            waitingChoice = false;
            return;
        }
        int buttons = 0;
        for (int i = 0; i < choices.Count; ++i)
        {
            int index = i;
            GameObject obj = Instantiate(DialogueItemPrefab, point);
            choiceItems.Add(obj);
            DialogueItem item = obj.GetComponent<DialogueItem>();
            if (item == null) continue;
            if (item.text != null)
                item.text.text = choices[i] != null ? choices[i].text : "无效选项";
            if (item.consumptionPoint != null)
                item.consumptionPoint.gameObject.SetActive(false);
            if (item.dialogueButton != null)
            {
                ++buttons;
                item.dialogueButton.onClick.AddListener(() => OnChoicePicked(index, session, generation));
            }
        }

        // 固定显示快照，提供者或异步刷新替换列表不能把旧按钮解释为另一选项。
        for (int i = 0; i < displayedExternalChoices.Count; ++i)
        {
            int index = choices.Count + i;
            GameObject obj = Instantiate(DialogueItemPrefab, point);
            choiceItems.Add(obj);
            DialogueItem item = obj.GetComponent<DialogueItem>();
            if (item == null) continue;
            if (item.text != null)
                item.text.text = displayedExternalChoices[i] != null ? displayedExternalChoices[i].text : "无效选项";
            if (item.consumptionPoint != null)
                item.consumptionPoint.gameObject.SetActive(false);
            if (item.dialogueButton != null)
            {
                ++buttons;
                item.dialogueButton.onClick.AddListener(() => OnChoicePicked(index, session, generation));
            }
        }
        if (buttons == 0) waitingChoice = false;
        RefreshPlaybackControls();
    }

    // 旧场次/旧选项代次的异步回调不能解除当前选择，也不能同帧穿透到新节点。
    private void OnChoicePicked(int index, int session, int generation)
    {
        if (!waitingChoice || paused || session != sessionVersion || generation != choiceVersion || !TryConsumeInput())
            return;
        pickedIndex = index;
        waitingChoice = false;
    }

    //清空全部选项条目
    private void ClearChoices()
    {
        ++choiceVersion;
        displayedExternalChoices.Clear();
        for (int i = choiceItems.Count - 1; i >= 0; --i)
        {
            if (choiceItems[i] != null)
            {
                choiceItems[i].SetActive(false);
                Destroy(choiceItems[i]);
            }
        }
        choiceItems.Clear();
        if (timelineChoiceViewport != null)
            timelineChoiceViewport.gameObject.SetActive(false);
        waitingChoice = false;
    }

    //清空全部立绘条目（切换演出方式/事件结束时调用 下次按需重建）
    private void ClearPortraits()
    {
        for (int i = 0; i < portraits.Length; ++i)
        {
            if (portraits[i] != null)
                Destroy(portraits[i].gameObject);
            portraits[i] = null;
        }
    }

    #endregion

    #region 工具

    //槽位枚举 → 立绘数组下标（None为无效）
    private static int SlotIndex(E_DialogueSlot slot)
    {
        switch (slot)
        {
            case E_DialogueSlot.Left: return 0;
            case E_DialogueSlot.Center: return 1;
            case E_DialogueSlot.Right: return 2;
            default: return -1;
        }
    }

    private static string SlotName(E_DialogueSlot slot)
    {
        switch (slot)
        {
            case E_DialogueSlot.Left: return "左";
            case E_DialogueSlot.Center: return "中";
            case E_DialogueSlot.Right: return "右";
            default: return "无";
        }
    }

    //登记面板产生的Tween（隐藏时统一Kill）
    private void Track(Tween tween)
    {
        if (tween == null) return;
        tween.timeScale = playbackSpeed;
        tween.SetUpdate(true);
        if (paused) tween.Pause();
        tweens.Add(tween);
    }

    private void KillTweens()
    {
        for (int i = 0; i < tweens.Count; ++i)
        {
            if (tweens[i] != null && tweens[i].active)
                tweens[i].Kill();
        }
        tweens.Clear();
        if (screenShake != null)
        {
            if (transform is RectTransform rect)
                rect.anchoredPosition = screenShakeOrigin;
            screenShake = null;
        }
    }

    #endregion
}

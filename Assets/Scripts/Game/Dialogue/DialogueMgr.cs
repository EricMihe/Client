using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace TBGame
{
    /// <summary>
    /// 对话演出管理器（视觉小说式过场的唯一入口）
    /// 职责：从 GameEventMgr 的待播队列取剧本 → 交给 DialoguePanel 演出 → 播完出队并继续消费队列；
    /// 与事件系统的职责边界：事件系统只管"发生了什么"（上报、变化与待播登记）本管理器只管"怎么演"（表现层），
    /// 不查询也不修改任何事件档案（开演/结束/选中分支产生的事实由面板走 GameEventMgr.Notify 上报）；
    /// 两种演出时机（由剧本配置 见 E_ScriptPlayTiming）：即时演出随时可演（副本中也演 演出期间临时关闭战斗界面），
    /// 大厅演出只在副本不运行时消费（副本期间不打扰）；能不能演的准入判定收口在 GameEventMgr.HasPlayablePending；
    /// 面板为预制体动态创建（Resources/UI/DialoguePanel）挂在 UI 的 Top 层 首次播放时经 UIMgr 加载 之后隐藏复用；
    /// 除队列演出外还提供不入队的直接演出（见 PlayNow 供场景交互物点名演出并可注入外部选项）：
    /// 两条路共用同一个面板与同一套 IsPlaying 判定 故演出期间场景交互同样被阻断
    /// </summary>
    public class DialogueMgr : BaseManager<DialogueMgr>
    {
        //演出面板（首次播放时经 UIMgr 加载 之后隐藏复用）
        private DialoguePanel panel;

        //面板预制体是否正在异步加载中（加载完成前不要重复请求）
        private bool loadingPanel;

        //当前正在演出的那条待播剧本（出队时要指名道姓 原因见 GameEventMgr.FinishPending 的参数说明）
        private PendingScript playingPending;

        //演出期间被临时关闭的战斗界面（即时演出落在副本中时才关 演完原样恢复 null=没关过）
        private ActionPanel hiddenBattlePanel;

        //直接演出（不入队）的三件东西：要演的剧本、要注入的外部选项、演完的回调（null=当前没有直接演出）
        private PendingScript directPending;
        private List<DialogueExternalChoice> directChoices;
        private Func<List<DialogueExternalChoice>> directChoiceProvider;
        private Action directFinished;

        //本次直接演出是否强制全景式（任务栏任务描述用：无论节点流里有没有说话者都走全景演出）
        private bool directForceFullMap;

        private DialogueMgr() { }

        /// <summary>当前是否正在演出（演出期间外部不要再次调用 TryPlayPending）</summary>
        public bool IsPlaying => loadingPanel || (panel != null && panel.IsPlaying);
        private int requestVersion;

        //待播队列消费挂起开关（通关结算后回大厅期间使用：见 ScenePresentationMgr.ReturnAfterDungeon）
        //只挡 TryPlayPending 的队列消费 不影响 PlayNow 的点名演出
        private bool playbackSuspended;

        /// <summary>挂起待播队列的消费（不中断进行中的演出 仅暂停“下一场”的开演）。</summary>
        public void SuspendPlayback() { playbackSuspended = true; }

        /// <summary>恢复待播队列的消费。</summary>
        public void ResumePlayback() { playbackSuspended = false; }

        /// <summary>
        /// 尝试播放待播队列中的剧本演出（幂等入口 可每帧调用）
        /// 正在演出中、面板加载中或当下没有可演的剧本时直接返回 不做任何事；
        /// 副本门控不在调用方：即时演出副本中也要演 大厅演出才需要等副本结束（见 HasPlayablePending）
        /// </summary>
        public void TryPlayPending()
        {
            if (IsPlaying || loadingPanel || playbackSuspended || SceneMgr.Instance.IsLoading || GameActionPanel.IsOpen
                || !SaveMgr.Instance.HasValidGame || SaveMgr.Instance.OperationFaulted)
                return;
            if (!GameEventMgr.Instance.HasPlayablePending())
                return;
            if (!SaveMgr.Instance.BeginOperation("剧本演出")) return;
            EnsurePanel();
        }

        /// <summary>
        /// 即时演出一条剧本（不进待播队列 由场景交互物直接点名 如任务栏的任务描述与翻页）
        /// 必须走这里而不能自己去加载面板：演出期间能不能点场景交互物靠的是 IsPlaying，
        /// 而 IsPlaying 读的是本管理器自己持有的面板 引用旁路加载的面板会使交互门失效
        /// </summary>
        /// <param name="scriptId">剧本配置ID（0或配置不存在时直接返回false）</param>
        /// <param name="externalChoices">本次演出要并列显示的外部选项（null=不注入 如接取/上一页/下一页）</param>
        /// <param name="onFinished">演出结束的回调（面板收起后才调 null=不需要）</param>
        /// <param name="forceFullMap">强制全景式演出（任务栏任务描述等 不看节点流里有没有说话者）</param>
        /// <returns>是否已接管这次演出（正在演出或面板加载中时返回false 不抢占）</returns>
        public bool PlayNow(int scriptId, List<DialogueExternalChoice> externalChoices = null, Action onFinished = null, bool forceFullMap = false)
        {
            if (scriptId == 0 || TBConfigMgr.Instance.GetDialogueScript(scriptId) == null)
                return false;
            //不抢占正在进行的演出（队列演出或直接演出都算）也不在面板加载中时插队
            if (IsPlaying || loadingPanel || SceneMgr.Instance.IsLoading || GameActionPanel.IsOpen)
                return false;
            if (!SaveMgr.Instance.BeginOperation("交互演出")) return false;
            //直接演出不在任何队列里 故 sourceEventId 为0（播完不会上报"事件演出播完"）时机按即时演出记
            directPending = new PendingScript { scriptId = scriptId, timing = E_ScriptPlayTiming.Immediate };
            directChoices = externalChoices;
            directChoiceProvider = null;
            directFinished = onFinished;
            directForceFullMap = forceFullMap;
            EnsurePanel();
            return true;
        }

        /// <summary>
        /// 即时演出一条剧本（提供者版：每次弹出选项时回调提供者重建外部选项
        /// 供选项要随状态变化的场景使用 如任务栏接取后“接取任务”选项消失而翻页保留）
        /// </summary>
        public bool PlayNow(int scriptId, Func<List<DialogueExternalChoice>> choiceProvider, Action onFinished = null, bool forceFullMap = false)
        {
            if (scriptId == 0 || TBConfigMgr.Instance.GetDialogueScript(scriptId) == null)
                return false;
            if (IsPlaying || loadingPanel || SceneMgr.Instance.IsLoading || GameActionPanel.IsOpen)
                return false;
            if (!SaveMgr.Instance.BeginOperation("交互演出")) return false;
            directPending = new PendingScript { scriptId = scriptId, timing = E_ScriptPlayTiming.Immediate };
            directChoices = null;
            directChoiceProvider = choiceProvider;
            directFinished = onFinished;
            directForceFullMap = forceFullMap;
            EnsurePanel();
            return true;
        }

        /// <summary>
        /// 中断正在进行的演出并收起面板（读档/开新游戏整体替换游戏状态时调用）
        /// 旧演出作废：不出队不回调（待播队列已换成新存档的 误出队会污染新状态）
        /// </summary>
        public void AbortPlayback()
        {
            ++requestVersion;
            loadingPanel = false;
            playingPending = null;
            playbackSuspended = false;
            ClearDirect();
            RestoreBattlePanel();
            if (panel != null) panel.Abort();
            UIMgr.Instance.HidePanel<DialoguePanel>();
        }

        /// <summary>
        /// 玩家主动退出当前演出（演出中有选项时点 TitlePanel 的返回页签 见 TitlePanel.OnReturnChecked）
        /// 与 AbortPlayback（读档替换 作废不出队）不同：这是玩家跳过一次演出，
        /// 队列里的那条剧本按“已播完”出队（否则下一帧又会被 TryPlayPending 捡起重播 无法退出）
        /// 直接演出没有队列记录 清掉直接演出状态即可
        /// </summary>
        public void CancelPlayback()
        {
            PendingScript pending = playingPending;
            playingPending = null;
            if (pending != null)
                GameEventMgr.Instance.FinishPending(pending);
            ClearDirect();
            RestoreBattlePanel();
            if (panel != null) panel.Abort();
            UIMgr.Instance.HidePanel<DialoguePanel>();
        }

        //播放下一条剧本（当下没有可演的则收起面板并恢复战斗界面）
        private void PlayNext()
        {
            PendingScript pending = GameEventMgr.Instance.PeekPending();
            //防御：队首是大厅剧本但此刻已在副本中（时机未到）也当作没有可演的 等回大厅再演
            if (pending == null || !GameEventMgr.Instance.HasPlayablePending())
            {
                playingPending = null;
                RestoreBattlePanel();
                panel.Hide();
                return;
            }
            playingPending = pending;
            //即时演出落在副本里：演出期间临时关闭战斗界面（否则演出面板与行动面板同时可点 输入互相干扰）
            if (pending.timing == E_ScriptPlayTiming.Immediate && DungeonMgr.Instance.IsRunning)
                HideBattlePanel();
            //队列演出只用剧本自己的选项：上一场直接演出（如任务栏翻页）注入的外部选项必须清掉 否则会串到这场里
            panel.SetExternalChoices(null);
            panel.Play(pending, OnScriptPlayed);
        }

        //一条剧本演出完毕：出队（本事件的剧本全部播完时会上报 EventPlayed 可能连锁出新的待播剧本）后继续消费队列
        private void OnScriptPlayed()
        {
            PendingScript played = playingPending;
            playingPending = null;
            GameEventMgr.Instance.FinishPending(played);
            //连锁产生的新剧本紧跟着播 没有可演的了才收起面板并恢复战斗界面
            if (GameEventMgr.Instance.HasPlayablePending())
                PlayNext();
            else
            {
                RestoreBattlePanel();
                panel.Hide();
            }
        }

        //确保面板可用（首次经 UIMgr 从 Resources/UI/DialoguePanel 加载 之后隐藏复用）
        private void EnsurePanel()
        {
            if (panel != null)
            {
                panel.Show();
                StartPlayback();
                return;
            }
            loadingPanel = true;
            int request = ++requestVersion;
            UIMgr.Instance.ShowPanel<DialoguePanel>(E_UILayer.Top, (UnityAction<DialoguePanel>)((p) =>
            {
                if (request != requestVersion) return;
                panel = p;
                loadingPanel = false;
                if (p == null)
                {
                    ClearDirect();
                    return;
                }
                //直接演出优先（加载期间它可能已被中断 故仍以字段是否还在为准）
                if (directPending != null)
                {
                    PlayDirect();
                    return;
                }
                //加载期间队列可能已被清空（读档替换）或时机未到（进了副本） 重新判定一次
                if (GameEventMgr.Instance.HasPlayablePending())
                    PlayNext();
                else
                    p.Hide();
            }), onFailed: () =>
            {
                if (request != requestVersion) return;
                loadingPanel = false;
                ClearDirect();
                SaveMgr.Instance.MarkOperationFault(new InvalidOperationException("演出面板加载失败"));
            });
        }

        //开演（面板已就绪）：队列演出与直接演出共用面板加载 到这里才分成两条路
        private void StartPlayback()
        {
            if (directPending != null)
                PlayDirect();
            else
                PlayNext();
        }

        //直接演出（不入队）：外部选项在开演前注入 演出中每次弹出选项都会并列显示 直到面板收起
        //（直接演出不关战斗界面：点名演出的交互物如任务栏不会出现在副本里）
        private void PlayDirect()
        {
            if (panel == null || directPending == null)
            {
                ClearDirect();
                return;
            }
            if (directChoiceProvider != null)
                panel.SetExternalChoiceProvider(directChoiceProvider);
            else
                panel.SetExternalChoices(directChoices);
            panel.Play(directPending, OnDirectPlayed, directForceFullMap);
        }

        //直接演出的一条剧本播完：清掉直接演出的状态 再把队列里等着的剧本接着演（不吞掉事件系统的演出）
        private void OnDirectPlayed()
        {
            Action callBack = directFinished;
            ClearDirect();
            //面板上还欠着一个“演出结束后才执行”的外部选项回调（典型：任务栏的翻页要立刻另起一场演出）时不接管面板：
            //接着播队列会把面板重新置为演出中 那个回调就会被 PlayNow 的 IsPlaying 判定拒掉；隐藏面板则会把回调直接清掉
            //两者都会让玩家点下的翻页默默失效 故此处直接交回面板（队列里的剧本不丢 由那个回调开的新演出结束后再接着演）
            if (panel != null && panel.HasDeferredAction)
            {
                callBack?.Invoke();
                return;
            }
            if (GameEventMgr.Instance.HasPlayablePending())
                PlayNext();
            else if (panel != null)
                panel.Hide();
            callBack?.Invoke();
        }

        //清掉直接演出的状态（播完/中断/面板加载失败时调用）
        private void ClearDirect()
        {
            directPending = null;
            directChoices = null;
            directChoiceProvider = null;
            directFinished = null;
            directForceFullMap = false;
        }

        //临时关闭战斗界面（即时演出在副本中开演时调用）
        //只失活不走 HidePanel：ShowMe/HideMe 会收掉结算区并重建HUD 演出结束后战斗现场必须原样还在
        private void HideBattlePanel()
        {
            if (hiddenBattlePanel != null)
                return;
            UIMgr.Instance.GetPanel<ActionPanel>((UnityAction<ActionPanel>)((p) =>
            {
                //GetPanel 在面板正在异步加载时会把回调挂到加载完成后才执行：
                //那一刻本场演出可能早已结束 再关就会把战斗界面永久藏掉 故这里重新确认仍在副本中的即时演出里
                //（不用 IsPlaying 判定：本方法在 panel.Play 之前调用 同步回调时演出尚未开始）
                if (playingPending == null || playingPending.timing != E_ScriptPlayTiming.Immediate)
                    return;
                if (!DungeonMgr.Instance.IsRunning)
                    return;
                //面板没加载或本就失活（不在战斗中）就不用关
                if (p == null || !p.gameObject.activeSelf)
                    return;
                hiddenBattlePanel = p;
                p.gameObject.SetActive(false);
            }));
        }

        //恢复被临时关闭的战斗界面（演出全部播完或被中断时调用 没关过则什么都不做）
        private void RestoreBattlePanel()
        {
            if (hiddenBattlePanel == null)
                return;
            hiddenBattlePanel.gameObject.SetActive(true);
            hiddenBattlePanel = null;
        }
    }
}

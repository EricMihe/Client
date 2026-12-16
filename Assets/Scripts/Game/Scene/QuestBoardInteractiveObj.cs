using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 任务栏交互物（type=QuestBoard）：点击打开 DialoguePanel 展示任务的具体描述（全景式剧本）
    /// 并在描述末尾给出接取/上一页/下一页三个选项（在配置的 quests 条目间单向过页 不循环回绕）；
    ///
    /// 三个选项是功能性UI操作而不是剧情分支 故不配在剧本里 由本类注入面板的外部选项通道：
    /// 剧本自带的选项只能同剧本内跳转（见 DialogueChoiceConfig.jumpToNode）无法跨剧本翻页；
    /// 选项以“提供者”形式注入（见 DialogueMgr.PlayNow 的提供者重载）每次弹出时按当前状态重建：
    /// 接取后“接取任务”选项消失、翻页选项保留（翻页是否给某方向由当前页位置决定）；
    /// 接取直接调 QuestMgr.Accept：接取本身是任务系统的功能入口 事实上报由它自己完成 不需要经事件系统绕一圈
    /// </summary>
    public class QuestBoardInteractiveObj : InteractiveObj
    {
        //当前展示到第几条任务（在配置的 quests 里取 翻页由选项的单向给出保证不越界）
        private int pageIndex;

        protected override void OnInteract()
        {
            OpenPage(0);
        }

        //展示指定页：下标越界视为无效点击直接忽略（选项侧只给有效方向 见 BuildChoices）
        private void OpenPage(int index)
        {
            InteractiveObjConfig config = Config;
            if (config == null)
                return;
            List<QuestBoardEntry> quests = config.quests;
            if (quests == null || quests.Count == 0)
            {
                Debug.LogWarning($"[交互物] 任务栏[{config.id}]没有配置任何任务条目 点击无效");
                return;
            }
            if (index < 0 || index >= quests.Count)
                return;
            pageIndex = index;
            QuestBoardEntry entry = quests[pageIndex];
            if (entry.scriptId == 0)
            {
                Debug.LogWarning($"[交互物] 任务栏[{config.id}]第{pageIndex + 1}条任务[{entry.questId}]没有配置描述剧本ID");
                return;
            }
            //直接演出（不入待播队列）：与队列演出共用同一个面板与同一套“演出期间阻断场景交互”的判定
            //任务描述强制走全景式演出（不走对话式）见 DialoguePanel.Play 的 forceFullMap
            DialogueMgr.Instance.PlayNow(entry.scriptId, BuildChoices, null, true);
            //描述页已交出去 面板里的翻页与接取都不再依赖场景对象（配了 consumeOnInteract 的一次性任务栏会就此消失）
            FinishInteract();
        }

        //重建当前页的外部选项（面板每次弹出选项时回调 故接取/翻页后展示的都是最新状态）
        private List<DialogueExternalChoice> BuildChoices()
        {
            List<DialogueExternalChoice> choices = new List<DialogueExternalChoice>();
            InteractiveObjConfig config = Config;
            List<QuestBoardEntry> quests = config != null ? config.quests : null;
            if (quests == null || quests.Count == 0)
                return choices;
            QuestBoardEntry entry = quests[pageIndex];
            //只有可接取状态的任务才给“接取”（已接取/已交付的任务不再显示）
            if (QuestMgr.Instance.GetState(entry.questId) == E_QuestState.Acceptable)
            {
                choices.Add(new DialogueExternalChoice
                {
                    text = "接取任务",
                    closeAfterClick = false,   //接取后留在当前页重新弹出选项：接取选项消失 翻页选项保留
                    onClick = () => AcceptQuest(entry.questId),
                });
            }
            //单向翻页：不在第一条时给“上一页” 不在最后一条时给“下一页”（不再循环回绕）
            if (pageIndex > 0)
            {
                choices.Add(new DialogueExternalChoice
                {
                    text = "上一页",
                    closeAfterClick = true,
                    onClick = () => OpenPage(pageIndex - 1),
                });
            }
            if (pageIndex < quests.Count - 1)
            {
                choices.Add(new DialogueExternalChoice
                {
                    text = "下一页",
                    closeAfterClick = true,
                    onClick = () => OpenPage(pageIndex + 1),
                });
            }
            return choices;
        }

        //接取任务并给一条系统提示（不可接取时 Accept 返回null 提示玩家当前接不了）
        private void AcceptQuest(int questId)
        {
            QuestInstance quest = QuestMgr.Instance.Accept(questId);
            if (TipPanel.Instance == null)
                return;
            TipPanel.Instance.ShowSystemTip(quest != null ? $"已接取任务[{quest.Config.name}]" : "该任务当前不可接取");
        }
    }
}

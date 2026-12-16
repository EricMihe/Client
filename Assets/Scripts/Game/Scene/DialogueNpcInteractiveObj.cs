using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 对话NPC交互物（type=DialogueNpc）：点击时先看本NPC承接的任务里有没有“已达成待交付”的
    ///   有——按配置顺序逐条直接交付（无需玩家再选）各自的交付演出按同一顺序入队（即“演出进入按交付顺序排序”）；
    ///   没有——演出常规对话剧本：配了 scriptIds 候选列表就在其中随机抽一条（抽中哪条即演哪条）列表留空则退回单个 scriptId。
    /// 交付只认本NPC的 deliverQuests 列表：没列在这里的任务即便已完成也不由本NPC交付（见 InteractiveObjConfig.deliverQuests）；
    /// 剧本统一走 GameEventMgr.EnqueueScript 投放（与事件变化里的“播放剧本”是同一条通道）演出时机由剧本自己的 timing 决定；
    /// 事件投放给本NPC的一次性剧本由基类在 OnInteract 之前入队 因此总是排在这里入队的剧本前面先播（见 InteractiveObj.ConsumePendingScript）；
    /// 演出期间阻断场景交互由 DialogueMgr.IsPlaying → SceneInputGate 自动生效 本类不需要额外处理
    /// </summary>
    public class DialogueNpcInteractiveObj : InteractiveObj
    {
        protected override void OnInteract()
        {
            InteractiveObjConfig config = Config;
            if (config == null)
                return;

            //本NPC承接的任务里有已达成待交付的：点击即按配置顺序逐条交付（交付演出同顺序入队）
            if (DeliverCompleted(config) > 0)
            {
                FinishInteract();
                return;
            }

            //没有可交付的任务：演出常规对话剧本（候选列表非空时随机抽一条）
            int scriptId = PickDialogueScript(config);
            if (scriptId == 0)
            {
                Debug.LogWarning($"[交互物] 对话NPC[{config.id}]没有配置剧本ID（scriptId与scriptIds都为空）点击无效");
                return;
            }
            GameEventMgr.Instance.EnqueueScript(scriptId);
            FinishInteract();
        }

        //挑一条本次要演的常规对话剧本（候选列表非空时在其中随机抽一条 否则退回单个 scriptId）
        //值为0的条目是没填的空槽 抽中了也没剧本可演 故先剔掉再抽；剔完为空同样退回 scriptId
        //抽中的那条若已在待播队列里 GameEventMgr.EnqueueScript 会去重跳过（本次就不演 见其防抖说明）
        private int PickDialogueScript(InteractiveObjConfig config)
        {
            List<int> candidates = config.scriptIds;
            if (candidates == null || candidates.Count == 0)
                return config.scriptId;
            List<int> valid = new List<int>(candidates.Count);
            for (int i = 0; i < candidates.Count; ++i)
                if (candidates[i] != 0)
                    valid.Add(candidates[i]);
            if (valid.Count == 0)
                return config.scriptId;
            return valid[RandomEx.Range(0, valid.Count)];
        }

        //交付本NPC承接的、当前处于“已达成待交付”状态的任务（按配置顺序 即交付顺序）
        //每交付一个就把它配的交付演出入队：多个交付的演出因此在队列里按交付顺序排队播放
        //返回交付成功的个数（0=本次没有可交付的任务 调用处据此转去演出常规对话）
        private int DeliverCompleted(InteractiveObjConfig config)
        {
            List<NpcQuestEntry> quests = config.deliverQuests;
            if (quests == null || quests.Count == 0)
                return 0;
            int delivered = 0;
            for (int i = 0; i < quests.Count; ++i)
            {
                NpcQuestEntry entry = quests[i];
                if (entry == null || entry.questId == 0)
                    continue;
                //只有“已达成待交付”才交付（进行中/未接取/已交付都跳过）
                if (QuestMgr.Instance.GetState(entry.questId) != E_QuestState.Completed)
                    continue;
                if (!QuestMgr.Instance.Deliver(entry.questId))
                    continue;
                ++delivered;
                //交付演出按交付顺序入队（配了剧本才演 没配则只计入交付个数）
                if (entry.scriptId != 0)
                    GameEventMgr.Instance.EnqueueScript(entry.scriptId);
            }
            if (delivered > 0 && TipPanel.Instance != null)
                TipPanel.Instance.ShowSystemTip($"交付了 {delivered} 个任务");
            return delivered;
        }
    }
}

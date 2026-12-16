using System;

namespace TBGame
{
    /// <summary>
    /// 一条外部注入的对话选项（由场景交互物给出 经 DialogueMgr.PlayNow 注入到 DialoguePanel）
    ///
    /// 为什么需要它：剧本自带的选项（DialogueChoiceConfig）只能做同剧本内的节点跳转（jumpToNode）
    /// 与事件系统的事实上报，无法跨剧本切换；而任务栏这类交互物需要"上一页/下一页"在多个剧本之间翻页、
    /// 需要"接取"直接调业务系统，这些都是功能性UI操作而不是剧情分支，故不该配在剧本里。
    ///
    /// 显示位置：接在剧本自带选项之后，下标与剧本选项连续（面板的演出主循环按合并后的下标统一取）；
    /// 出现时机：节点自带选项时并列其后，节点是最后一个时替代"点击继续"
    /// </summary>
    public class DialogueExternalChoice
    {
        /// <summary>选项上显示的文案</summary>
        public string text;

        /// <summary>点击后执行的回调（功能性操作 不经事件系统 由给出选项的一方自己决定做什么）</summary>
        public Action onClick;

        /// <summary>
        /// 点击后是否先结束本次演出再执行回调（默认false）
        /// true —— 回调排到演出结束之后执行：翻页这类回调要另起一场演出，若在演出中执行会被 IsPlaying 判定拒掉；
        /// false —— 执行完回调后停在当前节点重新弹出选项（适合"接取后原地继续看"这类不打断演出的操作）
        /// </summary>
        public bool closeAfterClick;

        public DialogueExternalChoice() { }

        public DialogueExternalChoice(string text, Action onClick, bool closeAfterClick = false)
        {
            this.text = text;
            this.onClick = onClick;
            this.closeAfterClick = closeAfterClick;
        }
    }
}

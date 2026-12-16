using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 对话剧本配置
    /// 描述一段视觉小说式演出的完整脚本（立绘/背景/特效/选项分支按节点顺序推进）；
    /// 由事件的"某一剧本待播"变化投放（见 E_EventChangeType.PlayScript 没配这条变化的事件就不演出）；
    /// 剧本本身无任何运行时状态（不入档 读档后待播剧本从头播放 见 DialogueMgr）；
    /// 演出时机由 timing 决定（大厅演出/即时演出 见 E_ScriptPlayTiming）；
    /// 演出过程会向事件系统上报开始/结束/选中分支三类事实（见 E_GameEventTriggerType.ScriptStarted 等）
    /// </summary>
    [System.Serializable]
    public class DialogueScriptConfig
    {
        /// <summary>剧本唯一ID（40001+ 区间 见 Docs/配置与内容开发规范.md §2.1）</summary>
        public int id;

        /// <summary>剧本名称（供UI标题与日志排查）</summary>
        public string name;

        /// <summary>
        /// 演出时机（默认大厅演出：回大厅再演 副本期间不打扰；
        /// 即时演出：触发当帧就演 副本中也演 演出期间战斗界面被临时关闭演完原样恢复）
        /// </summary>
        public E_ScriptPlayTiming timing = E_ScriptPlayTiming.Lobby;

        /// <summary>结构版本（旧资产默认0，仅显式升级时写入 DialogueFlow.CurrentVersion）</summary>
        public int schemaVersion;

        /// <summary>首次迁移冻结的旧下标到节点ID映射，节点重排或删除后禁止重建</summary>
        public List<string> legacyNodeIds = new List<string>();

        /// <summary>演出节点列表（顺序推进按排列，分支跳转按稳定节点ID）</summary>
        public List<DialogueNodeConfig> nodes = new List<DialogueNodeConfig>();
    }

    /// <summary>
    /// 一条演出节点（一次"点击推进"对应的全部表现）
    /// 全部字段可选、均有默认值：只填 text 就是一句纯文本对话，其余字段按需叠加
    /// </summary>
    [System.Serializable]
    public class DialogueNodeConfig
    {
        /// <summary>剧本内唯一稳定节点ID，创建后不得随重排或删除其他节点而变化</summary>
        public string nodeId;

        /// <summary>说话者姓名（空=旁白 此时隐藏姓名框）</summary>
        public string speakerName;

        /// <summary>对话正文（打字机逐字显示）</summary>
        public string text;

        /// <summary>本节点开始时执行的立绘操作（进场/退场/抖动 按顺序执行）</summary>
        public List<DialoguePortraitOp> portraitOps = new List<DialoguePortraitOp>();

        /// <summary>说话者所在的立绘槽位（该位高亮 其余位变暗 None=不做高亮处理）</summary>
        public E_DialogueSlot speakerSlot = E_DialogueSlot.None;

        /// <summary>背景图路径（Resources下的Sprite路径 不带扩展名 空=沿用上一节点的背景）</summary>
        public string background;

        /// <summary>背景音乐名（空=不动当前BGM 非空时调 MusicMgr.PlayBKMusic）</summary>
        public string bgm;

        /// <summary>音效名（空=不播 非空时调 MusicMgr.PlaySound 播一次）</summary>
        public string sfx;

        /// <summary>屏幕特效（闪白/震屏 与对话同时开始 不阻断推进）</summary>
        public E_DialogueScreenEffect screenEffect = E_DialogueScreenEffect.None;

        /// <summary>屏幕特效持续时长（秒）</summary>
        public float effectDuration = 0.4f;

        /// <summary>选项分支（非空时本节点正文显示完毕后弹出选项 阻断推进直到玩家选择）</summary>
        public List<DialogueChoiceConfig> choices = new List<DialogueChoiceConfig>();

        /// <summary>多轨演出（有轨道时替代本节点的旧式立绘与打字机；音频与选项仍由节点控制）</summary>
        public DialogueTimelineConfig timeline = new DialogueTimelineConfig();
    }

    /// <summary>
    /// 一次立绘操作（对某个槽位的换图与进出场动画）
    /// </summary>
    [System.Serializable]
    public class DialoguePortraitOp
    {
        /// <summary>操作的立绘槽位（左/中/右 None视为无效操作直接跳过）</summary>
        public E_DialogueSlot slot = E_DialogueSlot.None;

        /// <summary>立绘图路径（Resources下的Sprite路径 不带扩展名 空=清除该槽位的立绘）</summary>
        public string sprite;

        /// <summary>播放的立绘动画（进场/退场/抖动 None=直接切图不做动画）</summary>
        public E_DialoguePortraitAnim anim = E_DialoguePortraitAnim.None;
    }

    /// <summary>
    /// 一个对话选项
    /// 选项只做两件事：向事件系统上报玩家的选择这一"事实"、决定剧本往哪个节点走；
    /// 不直接改任何业务状态（解锁/发奖一律由事件系统按条件树匹配配置决定 见 GameEventMgr）；
    /// 除配置在剧本里的固定选项外，事件的"为某一剧本添加某一分支"变化可往指定节点动态追加选项
    /// （见 E_EventChangeType.AddScriptBranch 追加项存于世界状态档案 播放时与固定选项合并）
    /// </summary>
    [System.Serializable]
    public class DialogueChoiceConfig
    {
        /// <summary>选项文案（按钮上显示的内容）</summary>
        public string text;

        /// <summary>选中后跳转的稳定节点ID，空且旧下标为-1表示结束剧本</summary>
        public string targetNodeId;

        /// <summary>仅供旧配置、旧事件及迁移读取的原始节点下标（-1=结束，升级后固定为-1）</summary>
        public int jumpToNode = -1;

        /// <summary>选中后上报的业务自定义ID（90xxx 非0时调 GameEventMgr.Notify(Custom, id) 上报事实 0=不上报）</summary>
        public int reportCustomId;

        /// <summary>
        /// 分支标识（同一剧本内唯一 非0时选中该项会上报 ScriptBranchPicked(剧本ID, branchId)
        /// 供事件条件树按"某一剧本演出选中某一分支"匹配 0=该分支不做上报）
        /// </summary>
        public int branchId;
    }
}

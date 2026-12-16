using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 事件条件树的一个节点
    /// Unity 序列化不支持递归嵌套 故整棵树摊平为 GameEventConfig.conditions 列表，
    /// 分支节点用 childIndices 指向列表内的子节点下标（根节点固定为下标0）；
    /// 三种模式（单条件/任一满足/全部满足）可任意嵌套叠加，
    /// 例：根=AllOf{ 叶子[通关副本8001], AnyOf{ 叶子[击败单位11×5], 叶子[任务7002交付] } }
    /// </summary>
    [System.Serializable]
    public class EventConditionNode
    {
        /// <summary>节点类型（叶子=一条上报事实的次数门槛 分支=对子节点做 OR/AND）</summary>
        public E_EventConditionNodeType nodeType = E_EventConditionNodeType.Leaf;

        #region 叶子节点字段（nodeType=Leaf 时生效）

        /// <summary>要求发生的上报类型</summary>
        public E_GameEventTriggerType reportType;

        /// <summary>要求的主对象配置ID（0=任意对象 此时对该维度的全部累计次数求和）</summary>
        public int targetId;

        /// <summary>要求的副对象配置ID（复合上报的第二维度 0=任意 单维度上报填0即可）</summary>
        public int subTargetId;

        /// <summary>
        /// 要求的累计次数门槛（≤1 视为1 即"发生过即可"；&gt;1 即"多少次"类条件）
        /// 货币类上报累加的是金额 故此处填金额（如"累计获得1000金币"填1000）
        /// </summary>
        public int count = 1;

        #endregion

        #region 分支节点字段（nodeType=AnyOf/AllOf 时生效）

        /// <summary>子节点在 GameEventConfig.conditions 列表中的下标（不可指向自己或形成环）</summary>
        public List<int> childIndices = new List<int>();

        #endregion

        public EventConditionNode() { }

        /// <summary>快建一个叶子节点</summary>
        public EventConditionNode(E_GameEventTriggerType reportType, int targetId, int subTargetId = 0, int count = 1)
        {
            nodeType = E_EventConditionNodeType.Leaf;
            this.reportType = reportType;
            this.targetId = targetId;
            this.subTargetId = subTargetId;
            this.count = count;
        }

        /// <summary>快建一个分支节点（子节点下标由调用方按摊平顺序给出）</summary>
        public EventConditionNode(E_EventConditionNodeType nodeType, params int[] children)
        {
            this.nodeType = nodeType;
            if (children != null)
                childIndices.AddRange(children);
        }
    }

    /// <summary>
    /// 事件触发后产生的一条变化
    /// 四个ID字段按 type 各自解读（见 E_EventChangeType 的逐项注释），未用到的填0即可；
    /// 剧本演出也是其中一种变化（PlayScript）——没有配这条变化的事件就是纯标记事件 不演出
    /// </summary>
    [System.Serializable]
    public class EventChangeConfig
    {
        /// <summary>变化类型</summary>
        public E_EventChangeType type;

        /// <summary>投放目标场景名（仅开启/关闭场景交互物使用，不带扩展名）</summary>
        public string sceneName;

        /// <summary>投放挂点名（位于 Point 下，如 P_3；可填写相对 Point 的路径）</summary>
        public string pointName;

        /// <summary>主对象配置ID</summary>
        public int targetId;

        /// <summary>副对象配置ID / 枚举值（如 E_VendorService、E_ShopGoodsType、E_AttributeType 的整数值）</summary>
        public int subTargetId;

        /// <summary>第三维对象配置ID（公会的行动ID、商店货物ID等三元组变化用）</summary>
        public int extraId;

        /// <summary>数量/等级/增减量（件数、金额、级数、目标等级、属性增减量 可为负）</summary>
        public int value;

        /// <summary>追加分支的稳定节点ID（仅AddScriptBranch使用，空时按旧subTargetId的永久映射解析）</summary>
        public string scriptNodeId;

        /// <summary>
        /// 追加的剧本分支内容（仅 AddScriptBranch 用 其余类型留 null）
        /// 追加位置为 targetId 剧本的 scriptNodeId 节点；旧配置保留 subTargetId 原始下标
        /// </summary>
        public DialogueChoiceConfig branch;

        public EventChangeConfig() { }

        public EventChangeConfig(E_EventChangeType type, int targetId, int subTargetId = 0, int extraId = 0, int value = 0)
        {
            this.type = type;
            this.targetId = targetId;
            this.subTargetId = subTargetId;
            this.extraId = extraId;
            this.value = value;
        }
    }

    /// <summary>
    /// 游戏事件配置（完全可配置化：上游条件树 + 下游变化列表）
    /// 上游：conditions 条件树决定"什么时候触发"（单条件/任一满足/全部满足 可嵌套叠加 见 EventConditionNode）；
    /// 下游：changes 变化列表决定"触发后世界变成什么样"（剧本演出只是其中一种变化 见 E_EventChangeType）；
    /// 事件自身只负责匹配与记账，声明式变化写入世界状态档案供各系统按需自取，命令式变化立即调下游接口
    /// </summary>
    [System.Serializable]
    public class GameEventConfig
    {
        /// <summary>事件唯一ID（20001+ 区间 见 Docs/配置与内容开发规范.md §2.1）</summary>
        public int id;

        /// <summary>事件名称（供日志排查与GM面板展示）</summary>
        public string name;

        /// <summary>
        /// 触发条件树（摊平存储 根节点固定为下标0）
        /// 留空=没有任何上报能触发本事件（只能由GM强制触发或被其它事件的变化间接影响）
        /// </summary>
        public List<EventConditionNode> conditions = new List<EventConditionNode>();

        /// <summary>
        /// 是否为一次性事件（true=触发过就不再触发 条件树再次满足也跳过）
        /// 计数类条件必须配 true：否则每次新的上报都会重新满足门槛而反复触发
        /// </summary>
        public bool once = true;

        /// <summary>
        /// 触发后依次执行的变化列表（按配置顺序执行）
        /// 没有 PlayScript 变化的事件就是纯标记事件（只记档案与写世界状态 不演出）
        /// </summary>
        public List<EventChangeConfig> changes = new List<EventChangeConfig>();

        /// <summary>
        /// 查：条件树的根节点（配置为空时返回null 表示无上报可触发）
        /// </summary>
        public EventConditionNode Root => conditions != null && conditions.Count > 0 ? conditions[0] : null;

        /// <summary>
        /// 查：条件树中是否存在使用指定上报类型的叶子（供 GameEventMgr 建上报类型索引 只评估相关事件）
        /// </summary>
        public bool UsesReportType(E_GameEventTriggerType reportType)
        {
            if (conditions == null)
                return false;
            for (int i = 0; i < conditions.Count; ++i)
            {
                EventConditionNode node = conditions[i];
                if (node != null && node.nodeType == E_EventConditionNodeType.Leaf && node.reportType == reportType)
                    return true;
            }
            return false;
        }
    }
}

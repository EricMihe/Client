using System;
using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 一个存档槽位的完整存档数据（JsonUtility 序列化的根对象）
    /// 只存档运行时状态 配置数据一律不入档（读档时按ID回查 TBConfigMgr 重建 见 SaveMgr.Restore）；
    /// JsonUtility 不支持字典 故所有映射关系一律摊平为列表存储
    /// </summary>
    [Serializable]
    public class SaveGameData
    {
        /// <summary>存档格式版本（v4可显式迁移为v5稳定剧本引用，未知版本拒绝加载）</summary>
        public int version = SaveMgr.SaveVersion;

        /// <summary>存档名称（手动存档/自动存档等 供槽位列表展示）</summary>
        public string saveName;

        /// <summary>保存时间（yyyy-MM-dd HH:mm:ss 供槽位列表展示）</summary>
        public string saveTime;

        /// <summary>是否为自动存档</summary>
        public bool isAuto;

        /// <summary>团队数据（成员/仓库/装备箱/金币）</summary>
        public TeamSaveData team = new TeamSaveData();

        /// <summary>任务数据（进行中任务与交付归档）</summary>
        public QuestSaveData quest = new QuestSaveData();

        /// <summary>游戏事件数据（事实计数表/触发档案/待播剧本）</summary>
        public GameEventSaveData gameEvent = new GameEventSaveData();

        /// <summary>世界状态档案（事件的声明式变化落地处 见 WorldStateStore）</summary>
        public WorldStateSaveData worldState = new WorldStateSaveData();

        /// <summary>布局扩展版本；旧v4档为0，继续兼容但不改动旧档容量。</summary>
        public int runtimeRevision = 1;
        public string sceneName = "Map";
        public int areaId;
        public List<int> dispatchIndices = new List<int>();
        public List<int> standbyIndices = new List<int>();
        public ForgeSaveData forge = new ForgeSaveData();
        public List<VendorShelfSaveData> shelves = new List<VendorShelfSaveData>();
    }

    [Serializable]
    public class ForgeSaveData
    {
        public EquipSaveData input;
        public EquipSaveData output;
        public int ownerId;
        public int boxIndex = -1;
        public List<ItemStackSaveData> materials = new List<ItemStackSaveData>();
    }

    [Serializable]
    public class VendorShelfSaveData
    {
        public int vendorId;
        public List<ShopSlotSaveData> slots = new List<ShopSlotSaveData>();
    }

    [Serializable]
    public class ShopSlotSaveData
    {
        public int goodsType;
        public int configId;
        public int price;
        public bool soldOut;
    }

    /// <summary>
    /// 团队数据（TeamMgr 及其名下仓库/装备箱/全部成员的运行时状态）
    /// </summary>
    [Serializable]
    public class TeamSaveData
    {
        /// <summary>仓库道具分页的容量账本（材料/消耗品/贵重品各一条 记录各页容量与扩充次数）</summary>
        public List<StorageSectionSaveData> warehouseSections = new List<StorageSectionSaveData>();

        /// <summary>仓库饰品页格子数（含扩充）</summary>
        public int warehouseTrinketCapacity;

        /// <summary>仓库饰品页已扩充次数（扩充计价依据）</summary>
        public int warehouseTrinketExpandedTimes;

        /// <summary>团队金币（仓库独立计数 不占格）</summary>
        public int gold;

        /// <summary>仓库道具组（按组存档还原叠组布局）</summary>
        public List<ItemStackSaveData> warehouseItems = new List<ItemStackSaveData>();

        /// <summary>仓库饰品栏（每件独立实例）</summary>
        public List<EquipSaveData> warehouseTrinkets = new List<EquipSaveData>();

        /// <summary>装备箱各角色页签（含已锁定角色保留的页签 每页签各自的容量账本）</summary>
        public List<EquipBoxTabSaveData> equipBoxTabs = new List<EquipBoxTabSaveData>();

        /// <summary>团队全部成员（按加入顺序）</summary>
        public List<MemberSaveData> members = new List<MemberSaveData>();
    }

    /// <summary>
    /// 一名团队成员的运行时状态
    /// </summary>
    [Serializable]
    public class MemberSaveData
    {
        /// <summary>角色单位配置ID</summary>
        public int unitId;

        /// <summary>当前等级</summary>
        public int level;

        /// <summary>当前等级内已累积的经验</summary>
        public int exp;

        /// <summary>每回合技能抽取数上限（运行时可升级）</summary>
        public int skillDrawCount;

        /// <summary>随身背包容量（运行时可升级）</summary>
        public int bagCapacity;

        /// <summary>随身背包各格道具ID（不叠加 一格一件）</summary>
        public List<int> bagItemIds = new List<int>();

        /// <summary>技能账本：已习得的技能招式及其等级</summary>
        public List<SkillLevelSaveData> learnedSkills = new List<SkillLevelSaveData>();

        /// <summary>技能池全部条目的行动ID（同ID重复=追加的额外使用次数 读档时合并进同一条目 使用次数为战斗内状态不入档）</summary>
        public List<int> skillPoolActionIds = new List<int>();

        /// <summary>身上穿戴的装备（含各自的剩余耐久 可完全脱下 数量可为0~2）</summary>
        public List<EquipSaveData> wornEquips = new List<EquipSaveData>();

        /// <summary>身上穿戴的饰品</summary>
        public List<EquipSaveData> trinkets = new List<EquipSaveData>();
    }

    /// <summary>
    /// 一件装备/饰品实例（读档时按配置重建实例并还原耐久 Uid 为运行时编号不入档）
    /// </summary>
    [Serializable]
    public class EquipSaveData
    {
        /// <summary>装备配置ID</summary>
        public int equipId;

        /// <summary>当前剩余耐久（不参与耐久机制的装备为0）</summary>
        public int durability;
    }

    /// <summary>
    /// 仓库中的一组道具（一组占一格）
    /// </summary>
    [Serializable]
    public class ItemStackSaveData
    {
        /// <summary>道具配置ID</summary>
        public int itemId;

        /// <summary>本组叠加的件数</summary>
        public int count;
    }

    /// <summary>
    /// 仓库一个道具分页的容量账本（每个道具类型页独享容量）
    /// </summary>
    [Serializable]
    public class StorageSectionSaveData
    {
        /// <summary>分页对应的道具类型（E_TBItemType 的整数值）</summary>
        public int type;

        /// <summary>本页格子数（含扩充）</summary>
        public int capacity;

        /// <summary>本页已扩充次数（扩充计价依据）</summary>
        public int expandedTimes;
    }

    /// <summary>
    /// 一条已习得技能招式的账本记录
    /// </summary>
    [Serializable]
    public class SkillLevelSaveData
    {
        /// <summary>行动配置ID</summary>
        public int actionId;

        /// <summary>当前等级（至少1级）</summary>
        public int level;
    }

    /// <summary>
    /// 装备箱的一个角色页签（每页签独享容量）
    /// </summary>
    [Serializable]
    public class EquipBoxTabSaveData
    {
        /// <summary>页签所属角色的单位配置ID</summary>
        public int unitId;

        /// <summary>本页签格子数（含扩充）</summary>
        public int capacity;

        /// <summary>本页签已扩充次数（扩充计价依据）</summary>
        public int expandedTimes;

        /// <summary>页签内存放的装备（按格子顺序）</summary>
        public List<EquipSaveData> equips = new List<EquipSaveData>();
    }

    /// <summary>
    /// 任务系统数据（QuestMgr 的运行时状态）
    /// </summary>
    [Serializable]
    public class QuestSaveData
    {
        /// <summary>已接取的任务（含已达成待交付的）</summary>
        public List<QuestItemSaveData> activeQuests = new List<QuestItemSaveData>();

        /// <summary>已交付归档的任务ID（后续任务的前置判断依据）</summary>
        public List<int> deliveredIds = new List<int>();
    }

    /// <summary>
    /// 一条进行中任务的运行时状态
    /// </summary>
    [Serializable]
    public class QuestItemSaveData
    {
        /// <summary>任务配置ID</summary>
        public int questId;

        /// <summary>是否已广播过“任务达成”（避免读档后重复弹达成提示）</summary>
        public bool completedAnnounced;

        /// <summary>各条目标的累计进度（与配置 goals 一一对应 实时统计类目标读档后重新现算）</summary>
        public List<int> progress = new List<int>();
    }

    /// <summary>
    /// 游戏事件系统数据（GameEventMgr 的运行时状态）
    /// 副本内暂存条件（dungeonStaged）为副本过程状态 存档只在大厅进行 故不入档；
    /// 存的是"发生过的事实"而非"条件节点的满足状态" 因此配置侧增删条件树不会让旧档错位
    /// </summary>
    [Serializable]
    public class GameEventSaveData
    {
        /// <summary>事实计数表（条件树求值的唯一数据源 见 EventFactCounter）</summary>
        public List<EventFactSaveData> facts = new List<EventFactSaveData>();

        /// <summary>已触发过的事件ID集合（once事件去重档案）</summary>
        public List<int> triggeredIds = new List<int>();

        /// <summary>待播剧本队列（两条队列摊平存 即时在前大厅在后 每条自带时机 读档后各回各的队列）</summary>
        public List<PendingScriptSaveData> pendingScripts = new List<PendingScriptSaveData>();
    }

    /// <summary>
    /// 一条事实计数记录（上报类型+主对象+副对象 → 累计次数）
    /// </summary>
    [Serializable]
    public class EventFactSaveData
    {
        /// <summary>上报类型（E_GameEventTriggerType 的枚举值）</summary>
        public int reportType;

        /// <summary>主对象配置ID</summary>
        public int targetId;

        /// <summary>副对象配置ID</summary>
        public int subTargetId;

        /// <summary>累计次数（货币类为累计金额 道具类为累计件数）</summary>
        public int count;
    }

    /// <summary>
    /// 一条待播剧本（演出只是事件的一种变化 见 E_EventChangeType.PlayScript）
    /// </summary>
    [Serializable]
    public class PendingScriptSaveData
    {
        /// <summary>要演出的剧本配置ID</summary>
        public int scriptId;

        /// <summary>投放本剧本的事件配置ID（0=非事件投放 播完不上报 EventPlayed）</summary>
        public int sourceEventId;

        /// <summary>
        /// 演出时机（E_ScriptPlayTiming 的枚举值 决定读档后进哪条待播队列）
        /// 旧存档没这个字段时 JsonUtility 取默认值0（大厅演出）恰好等于改造前的行为 故不升存档版本
        /// </summary>
        public int timing;
    }

    /// <summary>
    /// 世界状态档案数据（WorldStateStore 的全部内容）
    /// 事件的声明式变化写在这里 各下游系统按需自取；读档时逐条直写回档案（不重跑变化）
    /// </summary>
    [Serializable]
    public class WorldStateSaveData
    {
        /// <summary>开关类状态覆盖表（key 由 WorldStateKey 生成）</summary>
        public List<WorldSwitchSaveData> switches = new List<WorldSwitchSaveData>();

        /// <summary>商店动态货池追加项</summary>
        public List<WorldVendorGoodsSaveData> vendorGoods = new List<WorldVendorGoodsSaveData>();

        /// <summary>
        /// 副本节点房间池的权重覆盖项（每条为副本ID+节点下标+房间ID+覆盖后权重）
        /// 旧的 dungeonRooms（往副本房间池追加房间）已随副本节点树改造一并移除：
        /// 旧存档里那一段 JsonUtility 会因找不到同名字段而静默忽略（追加房间的语义在新结构下无处落地）故不升存档版本
        /// </summary>
        public List<WorldNodeRoomWeightSaveData> nodeRoomWeights = new List<WorldNodeRoomWeightSaveData>();

        /// <summary>单位动态掉落追加项（每条为单位ID+道具ID）</summary>
        public List<WorldOwnedIdSaveData> unitLoots = new List<WorldOwnedIdSaveData>();

        /// <summary>
        /// 交互物待投剧本项（每条为交互物配置ID+剧本配置ID 玩家点击该交互物时取走一条入队 一次性）
        /// 旧存档没这个字段时 JsonUtility 会因找不到同名字段而静默忽略（读作“没有待投剧本”）故不升存档版本
        /// </summary>
        public List<WorldOwnedIdSaveData> interactiveObjScripts = new List<WorldOwnedIdSaveData>();

        /// <summary>剧本动态分支追加项</summary>
        public List<WorldScriptBranchSaveData> scriptBranches = new List<WorldScriptBranchSaveData>();

        /// <summary>角色基础属性的永久累计增减量</summary>
        public List<WorldAttrDeltaSaveData> attrDeltas = new List<WorldAttrDeltaSaveData>();
    }

    /// <summary>一条开关类世界状态</summary>
    [Serializable]
    public class WorldSwitchSaveData
    {
        /// <summary>开关key（见 WorldStateKey）</summary>
        public string key;

        /// <summary>true=开启 false=关闭（关闭也需入档 它会覆盖配置默认值）</summary>
        public bool on;
    }

    /// <summary>一条动态货池追加项</summary>
    [Serializable]
    public class WorldVendorGoodsSaveData
    {
        /// <summary>商家配置ID</summary>
        public int vendorId;

        /// <summary>货物类型（E_ShopGoodsType 的枚举值）</summary>
        public int goodsType;

        /// <summary>货物配置ID</summary>
        public int goodsId;

        /// <summary>售价</summary>
        public int price;
    }

    /// <summary>一条副本节点房间池的权重覆盖项（四个维度共同定位一处权重）</summary>
    [Serializable]
    public class WorldNodeRoomWeightSaveData
    {
        /// <summary>副本配置ID</summary>
        public int dungeonId;

        /// <summary>节点在 DungeonConfig.nodes 列表中的下标</summary>
        public int nodeIndex;

        /// <summary>房间配置ID</summary>
        public int roomId;

        /// <summary>覆盖后的抽取权重（≤0即该房间在此节点不再被抽中）</summary>
        public float weight;
    }

    /// <summary>一条"主对象ID + 追加ID"型档案（现仅单位动态掉落在用）</summary>
    [Serializable]
    public class WorldOwnedIdSaveData
    {
        /// <summary>主对象配置ID（单位ID）</summary>
        public int ownerId;

        /// <summary>被追加的配置ID（道具ID）</summary>
        public int valueId;
    }

    /// <summary>一条动态剧本分支追加项（选项内容摘自变化配置 故逐字段入档）</summary>
    [Serializable]
    public class WorldScriptBranchSaveData
    {
        /// <summary>剧本配置ID</summary>
        public int scriptId;

        /// <summary>追加到的稳定节点ID（v5写入）</summary>
        public string nodeId;

        /// <summary>仅供读取v4档的原始追加节点下标，v5不再写有效下标</summary>
        public int nodeIndex = -1;

        /// <summary>选项文案</summary>
        public string text;

        /// <summary>选中后跳转的稳定节点ID，空表示结束（v5写入）</summary>
        public string targetNodeId;

        /// <summary>仅供读取v4档的原始跳转下标，v5固定为-1</summary>
        public int jumpToNode = -1;

        /// <summary>选中后上报的业务自定义ID</summary>
        public int reportCustomId;

        /// <summary>分支标识（选中后上报 ScriptBranchPicked 的副对象）</summary>
        public int branchId;
    }

    /// <summary>一条角色基础属性的永久修改</summary>
    [Serializable]
    public class WorldAttrDeltaSaveData
    {
        /// <summary>角色单位配置ID</summary>
        public int unitId;

        /// <summary>属性类型（E_AttributeType 的枚举值）</summary>
        public int attrType;

        /// <summary>累计增减量（可为负）</summary>
        public int delta;
    }
}

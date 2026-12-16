using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 技能池条目：一个行动ID + 一个抽取权重加成
    /// 配置表中允许重复配置同一行动ID（等效于提高该行动的抽取权重）
    /// </summary>
    [System.Serializable]
    public class SkillPoolEntry
    {
        /// <summary>指向的行动配置ID</summary>
        public int actionId;

        /// <summary>
        /// 权重覆盖：大于0时覆盖行动配置中的基础抽取权重；小于等于0时使用行动配置的 drawWeight
        /// </summary>
        public float weightOverride;

        public SkillPoolEntry() { }

        public SkillPoolEntry(int actionId, float weightOverride = 0f)
        {
            this.actionId = actionId;
            this.weightOverride = weightOverride;
        }
    }

    /// <summary>
    /// 敌方AI的一条战场决策配置
    /// AI分两层加权随机：第一层作用于抽取技能阶段（如 LowHpCount/SelfLowHp/AllyAliveCount），
    /// 第二层作用于选取目标阶段（如 LowHpUnit/LowSpeedUnit），
    /// 每条决策只作用于命中 targetTag 标签的行动，命中后把对应权重覆盖为 weightOverride；
    /// 各决策类型只读取自己用得到的条件字段（见各字段注释） 其余字段配置与否不影响
    /// </summary>
    [System.Serializable]
    public class AIDecisionEntry
    {
        /// <summary>决策类型（同时决定本条作用在抽取技能还是选取目标那一层）</summary>
        public E_AIDecisionType type;

        /// <summary>
        /// 本决策作用的行动标签（即行动的作用对象类型 与我方一致以施放者为基准）
        /// 对敌方AI：EnemyAll 即“我方全体”、EnemySingle 即“我方单体”、AllySingle 即“怪物一方单体”、Self 即“怪物自身”
        /// </summary>
        public E_TargetType targetTag = E_TargetType.EnemyAll;

        /// <summary>
        /// 残血判定阈值：目标生命比例低于此值算残血（默认 0.3 即三成血 每条决策可独立配置）
        /// LowHpCount 用它判定标签所指候选、SelfLowHp 用它判定施放者自身
        /// </summary>
        public float lowHpRatio = 0.3f;

        /// <summary>
        /// 数量要求（默认2）：
        /// LowHpCount —— 场上残血数达到此值时决策命中；
        /// AllyAliveCount —— 施放者一方存活数（含自身）不超过此值时决策命中
        /// </summary>
        public int requireCount = 2;

        /// <summary>
        /// 命中后的权重覆盖值（与技能池 weightOverride 同语义：大于0时生效 小于等于0视为不改动）
        /// 配比基础权重大的值让该标签行动更容易被选中；配更小的值则更不容易被选中（如决策“更不要放这个技能”）
        /// </summary>
        public float weightOverride;

        public AIDecisionEntry() { }

        public AIDecisionEntry(E_AIDecisionType type, E_TargetType targetTag, float weightOverride,
                               float lowHpRatio = 0.3f, int requireCount = 2)
        {
            this.type = type;
            this.targetTag = targetTag;
            this.weightOverride = weightOverride;
            this.lowHpRatio = lowHpRatio;
            this.requireCount = requireCount;
        }
    }

    /// <summary>
    /// 角色的技能招式习得表条目（每个角色都有自己完整的专属所有技能招式）
    /// 角色等级达到 requireLevel 时自动习得此行动：
    /// 临场技能（Skill）习得后加入技能池参与随机抽取；
    /// 特殊招式（Special）习得后加入可携带候选供大厅中选择携带
    /// （可用次数由行动配置自身的“次数-回合”CD决定 习得表不再配置份数）
    /// </summary>
    [System.Serializable]
    public class ActionLearnEntry
    {
        /// <summary>指向的行动配置ID（临场技能或特殊招式）</summary>
        public int actionId;

        /// <summary>习得所需达到的角色等级（1 表示初始就会）</summary>
        public int requireLevel = 1;

        /// <summary>
        /// 权重覆盖：大于0时覆盖行动配置中的基础抽取权重；小于等于0时使用行动配置的 drawWeight
        /// </summary>
        public float weightOverride;

        public ActionLearnEntry() { }

        public ActionLearnEntry(int actionId, int requireLevel = 1, float weightOverride = 0f)
        {
            this.actionId = actionId;
            this.requireLevel = requireLevel;
            this.weightOverride = weightOverride;
        }
    }

    /// <summary>
    /// 敌方单位的一条掉落（掉落物ID + 抽取权重）
    /// 单位被击败时从自己的掉落表里按权重放回抽取若干件（件数在 lootDropMin~lootDropMax 闭区间内随机）
    /// 放回抽取意味着同一具尸体可以掉出多件同款（材料按 maxStack 叠组存放 装备/饰品每件都是各自独立的实例）
    /// </summary>
    [System.Serializable]
    public class UnitLootEntry
    {
        /// <summary>掉落的道具或装备/饰品配置ID（按 isEquip 决定查哪张配置表）</summary>
        public int id;

        /// <summary>是否为装备/饰品（true按装备配置查询 false按道具配置查询）</summary>
        public bool isEquip;

        /// <summary>抽取权重（与技能池条目的权重同语义：越大越容易被抽中 ≤0视为不参与抽取）</summary>
        public float weight = 1f;

        public UnitLootEntry() { }

        public UnitLootEntry(int id, bool isEquip = false, float weight = 1f)
        {
            this.id = id;
            this.isEquip = isEquip;
            this.weight = weight;
        }
    }

    /// <summary>
    /// 单位配置（敌我通用的静态数据）
    /// </summary>
    [System.Serializable]
    public class UnitConfig
    {
        /// <summary>单位唯一ID</summary>
        public int id;

        /// <summary>单位名称</summary>
        public string name;

        /// <summary>单位UI图像路径</summary>
        [TBResourcePath(typeof(Sprite), "Icon")]
        public string icon;

        /// <summary>单位场景表现预制体路径</summary>
        [TBResourcePath(typeof(GameObject), "InteractiveObj")]
        public string prefabPath;

        /// <summary>阵营</summary>
        public E_Camp camp;

        #region 初始四维属性（逐角色独立配置）

        //初始四维属性：角色未穿戴任何装备时凭自身就拥有的四项基础属性，
        //装备/饰品/状态的加成全部叠加在这一基础上（最终属性 = 初始四维 + 所有修改器之和，见 UnitAttributes）；
        //装备可以完全脱下，脱下后角色回落到这里的初始值

        /// <summary>体力（决定每回合的最大能量值）</summary>
        public int stamina;

        /// <summary>生命（决定进入关卡时的最大生命值）</summary>
        public int life;

        /// <summary>法力（决定进入关卡时的最大法力值）</summary>
        public int mana;

        /// <summary>速度（决定每回合行动顺序 越大越先动；同时决定闪避概率 速度越快越难被命中）</summary>
        public int speed;

        /// <summary>
        /// 生命条数（多条生命机制 主要用于敌方单位）
        /// 大于1时：被打空一条生命不算阵亡，本回合行动被取消且不可被选取，
        /// 下一回合开始时以满血形式启用下一条生命（身上所有状态保留）
        /// </summary>
        public int lifeCount = 1;

        #endregion

        #region 我方单位专用配置

        /// <summary>
        /// 本角色专属的全部技能招式习得表（含临场技能与特殊招式）
        /// 角色等级达到条目的 requireLevel 时自动习得；
        /// 习得情况与技能等级由运行时的 UnitSkillBook 维护
        /// </summary>
        public List<ActionLearnEntry> learnActions = new List<ActionLearnEntry>();

        /// <summary>每回合轮到该单位行动时，从技能池抽取的技能数量（类似抽牌数量，基准值 运行时可在 PlayerUnit 上升级）</summary>
        public int skillDrawCount = 5;

        /// <summary>初始装备（开局穿上的装备配置ID 之后可完全脱下存入装备箱）</summary>
        public List<int> initEquipIds = new List<int>();

        /// <summary>单位背包格子数量（背包内道具不可叠加）</summary>
        public int bagCapacity = 20000;

        #endregion

        #region 等级与经验（我方角色）

        /// <summary>最大等级（可配置 达到上限后不再累积经验）</summary>
        public int maxLevel = 10;

        /// <summary>
        /// 每级升级所需最大经验的独立配置表
        /// 下标 i 表示从 (i+1) 级升到 (i+2) 级所需的经验；
        /// 未配置（表长不够或该项≤ 0）的等级自动改用固定算法增长
        /// </summary>
        public List<int> levelUpExpTable = new List<int>();

        /// <summary>升级基准经验（固定算法：1级升级所需）</summary>
        public int levelUpBaseExp = 100;

        /// <summary>升级经验递增比例（固定算法：每高一级在基准经验上递增的比例 如0.5表示每级+50%基准）</summary>
        public float levelUpExpGrowth = 0.5f;

        /// <summary>
        /// 查：从指定等级升到下一级所需的最大经验
        /// 优先取 levelUpExpTable 的独立配置 没有独立配置时按固定算法增长
        /// </summary>
        public int GetLevelUpExp(int level)
        {
            if (levelUpExpTable != null && level >= 1 && level <= levelUpExpTable.Count && levelUpExpTable[level - 1] > 0)
                return levelUpExpTable[level - 1];
            //固定算法：基准经验 * (1 + (等级-1) * 递增比例)
            int need = (int)(levelUpBaseExp * (1f + (level - 1) * levelUpExpGrowth));
            return need > 1 ? need : 1;
        }

        #endregion

        #region 敌方单位专用配置

        /// <summary>敌方统一技能池（AI每回合从池中按权重抽取行动）</summary>
        public List<SkillPoolEntry> enemyPool = new List<SkillPoolEntry>();

        /// <summary>
        /// 本敌方单位的战场决策表（两层加权决策 可配多条）
        /// 未配置时AI维持原有的纯权重随机；同类型同标签配多条时后一条的覆盖值生效
        /// </summary>
        public List<AIDecisionEntry> aiDecisions = new List<AIDecisionEntry>();

        /// <summary>
        /// 本敌方单位的掉落表（副本内战利品的唯一来源：被击败时按权重从中抽取 每具尸体各抽一次）
        /// 与事件的“某一单位开始掉落某一贵重物品”追加项并存：这里是随机基础掉落 追加项是不参与抽取的必定掉落
        /// </summary>
        public List<UnitLootEntry> loots = new List<UnitLootEntry>();

        /// <summary>
        /// 被击败时从掉落表抽取的件数下限（含 与 lootDropMax 构成随机区间 如1~3表示每次掉落1到3件）
        /// ≤0表示本单位不掉落
        /// </summary>
        public int lootDropMin = 1;

        /// <summary>
        /// 被击败时从掉落表抽取的件数上限（含 配得比下限小时按下限处理 即退化为固定件数）
        /// 抽取是放回的 故件数不受表内条目数限制（表里只有1条也能连掉多件同款）
        /// </summary>
        public int lootDropMax = 1;

        /// <summary>
        /// 获取敌方统一技能池（空列表返回null 便于调用方统一判空）
        /// </summary>
        public List<SkillPoolEntry> GetEnemyPool()
        {
            if (enemyPool == null || enemyPool.Count == 0)
                return null;
            return enemyPool;
        }

        #endregion
    }

    /// <summary>
    /// 回合制玩法的道具配置
    /// 消耗品：战斗中通过“道具使用”行动使出，效果复用行动配置
    /// 材料：战利品，不可使用，只能进入战利品背包/仓库
    /// </summary>
    [System.Serializable]
    public class TBItemConfig
    {
        /// <summary>道具唯一ID</summary>
        public int id;

        /// <summary>道具名称</summary>
        public string name;

        /// <summary>道具描述</summary>
        public string tips;

        /// <summary>道具图标资源名（预留给UI 编辑器中可直接拖拽Resources/Item下的图片赋值）</summary>
        [TBResourcePath(typeof(Sprite), "Icon")]
        public string icon;

        /// <summary>道具种类</summary>
        public E_TBItemType type;

        /// <summary>消耗品使用时触发的行动配置ID（材料类无需配置）</summary>
        public int actionId;

        /// <summary>
        /// 仓库中一组的叠加数量上限（仅材料类使用 材料在仓库中按此上限一组一组叠加存放；
        /// 配置≤1视为不可叠加 一件占一格 消耗品/饰品固定不叠加）
        /// </summary>
        public int maxStack;

        /// <summary>
        /// 卖出单价（金币 在商家处卖出仓库道具时的基准价）
        /// 实际成交价 = 此基准价 × 商家的收购折扣（见各商家配置的 buyRate）；配置≤0 表示不收
        /// </summary>
        public int sellPrice;
    }

    /// <summary>
    /// 场景交互物配置（场景里一切可点击的对象：区域集合体/可拾取物/对话NPC/任务栏/单位/传送门/事件上报物）
    /// 交互物的行为完全由 type 决定：下面按类型分区 编辑器会按 type 隐藏无关字段
    /// （与 EventChangeConfig 的“四个ID字段按 type 各自解读”同一范式 未用到的字段留默认值即可）
    /// 由 ScriptableObject 配置数据库统一管理（见 TB配置管理 编辑器窗口）
    /// </summary>
    [System.Serializable]
    public class InteractiveObjConfig
    {
        /// <summary>交互物配置唯一ID（50001+ 区间 按类型分段 见 Docs/配置与内容开发规范.md §2.1）</summary>
        public int id;

        /// <summary>展示名称（悬停提示与场景标签用）</summary>
        public string title;

        /// <summary>价格文本（空表示不显示价格行）</summary>
        public string priceText;

        /// <summary>额外悬停说明（可选）</summary>
        public string hoverTips;

        /// <summary>交互物图像资源名（Resources/Interactive 下的图像 编辑器中可直接拖拽赋值）</summary>
        [TBResourcePath(typeof(Sprite), "InteractiveIcon")]
        public string imagePath;

        /// <summary>
        /// 交互物预制体资源名（编辑器中可直接拖拽预制体赋值）
        /// 预制体只管外观与动画表现 挂哪个交互物组件由 type 决定（见 InteractiveObjFactory）
        /// 故同一套预制体可复用于任意类型；留空表示不支持动态创建（只能由场景预先摆放并自己填 configId）
        /// </summary>
        [TBResourcePath(typeof(GameObject))]
        public string prefabPath;

        /// <summary>交互物类型（决定下面哪些字段生效）</summary>
        public E_InteractiveObjType type;

        /// <summary>合成目标装备/饰品ID（0=按商家配方检测；多个配方匹配时让玩家选择）</summary>
        public int synthesisResultId;

        /// <summary>
        /// 交互完成后本交互物是否从场景中消失（公共字段 各类型都生效）
        /// 默认false=交互后留在场景里可反复交互；拾取物与宝箱这类一次性对象必须显式配true才会被收走；
        /// 只在“交互成功”之后才判定：花费不足/存不下/抽不出东西等失败情形一律不消失（见 InteractiveObj.FinishInteract）
        /// 传送门配true即“单向门”：成功穿过去之后门就没了（进不去时不算成功 门还在原地可以再试）
        ///
        /// 两个例外（不看本字段）：宝箱掉落生成的运行时拾取物没有配置可查 一律收走；
        /// 我方/敌方单位是战斗单位的表现体 存活由战斗系统按阵亡规则处置 一律不因此消失（见 UnitInteractiveObj）
        /// </summary>
        public bool consumeOnInteract;

        #region 区域交互物（type=Area）

        /// <summary>本区域包含的地区条目（逐条配置 可选副本或功能区 点击交互物后在 LeftPanel 上列出）</summary>
        public List<AreaLocationEntry> locations = new List<AreaLocationEntry>();

        #endregion

        #region 可拾取交互物（type=Pickup）

        /// <summary>拾取得到的道具或装备/饰品配置ID（按 pickupIsEquip 决定查哪张配置表）</summary>
        public int pickupId;

        /// <summary>拾取物是否为装备/饰品（true按装备配置查询 false按道具配置查询 与 UnitLootEntry.isEquip 同语义）</summary>
        public bool pickupIsEquip;

        /// <summary>拾取数量（道具按组叠加入库；装备/饰品按件数逐件生成独立实例 每件各自一份耐久）</summary>
        public int pickupCount = 1;

        /// <summary>
        /// 拾取后存入哪里（仓库/装备箱/战利品背包）
        /// 存不下时不扣任何花费只给提示；目标与存储的硬约束冲突时按约束改道（见 InteractiveObjMgr.DepositEquip）：
        /// 战利品背包只在副本运行期有效 不在副本中时改走仓库/装备箱；装备只能入其专属角色的装备箱页签；饰品只入仓库饰品栏
        /// </summary>
        public E_PickupTarget pickupTarget;

        /// <summary>
        /// 存入装备箱时的归属角色配置ID（只作兜底：装备本身都是角色专属的 归属一律以装备配置的 ownerUnitId 为准
        /// 只有装备没配归属时才用这里 两处都没有归属则无处可存）
        /// </summary>
        public int pickupEquipOwnerUnitId;

        /// <summary>拾取花费的金币（0=免费 金币不足时不可拾取）</summary>
        public int costGold;

        /// <summary>拾取花费的材料条目（逐条配置 全部够才允许拾取 空=不花材料）</summary>
        public List<PickupCostEntry> costItems = new List<PickupCostEntry>();

        /// <summary>
        /// 切场景时是否自动回收（只对完全免费的拾取物生效：
        /// 玩家过场忘了拿 切场景前自动收入 pickupTarget 指定的存储 见 InteractiveObjMgr.OnSceneLeaving）
        /// </summary>
        public bool autoCollectOnLeave;

        #endregion

        #region 对话NPC交互物（type=DialogueNpc）

        /// <summary>点击后演出的剧本ID（无可交付任务时的常规对话 走 GameEventMgr.EnqueueScript 统一入口 演出时机由剧本自己的 timing 决定）</summary>
        public int scriptId;

        /// <summary>
        /// 常规对话的剧本候选（配了多条时每次点击从中随机抽一条入队 抽中哪条即演哪条）
        /// 留空则退回上面的单个 scriptId；两处都为空时点击只给一条告警（见 DialogueNpcInteractiveObj）
        /// 候选里的条目值为0会被忽略；同一剧本已在待播队列中时本次投放被去重跳过（见 GameEventMgr.EnqueueScript）
        /// </summary>
        public List<int> scriptIds = new List<int>();

        /// <summary>
        /// 本NPC承接的可交付任务（逐条配置 玩家完成后必须到此NPC交互才能交付）
        /// 点击时对其中处于“已达成待交付”状态的任务按配置顺序逐条交付 各自的交付演出按同一顺序入队
        /// 只交付这里列出的任务：没列在此处的任务即便已完成也不由本NPC交付（无可交付任务时才演出 scriptId 的常规对话）
        /// </summary>
        public List<NpcQuestEntry> deliverQuests = new List<NpcQuestEntry>();

        #endregion

        #region 任务栏交互物（type=QuestBoard）

        /// <summary>本任务栏展示的任务条目（任务ID + 展示该任务描述所用的剧本ID 逐条配置 翻页即在这些条目间循环）</summary>
        public List<QuestBoardEntry> quests = new List<QuestBoardEntry>();

        #endregion

        #region 单位交互物（type=Unit）

        /// <summary>单位子类型（我方/敌方单位必须在战斗状态且预释放期间才可交互 中立单位反之）</summary>
        public E_InteractiveUnitKind unitKind;

        /// <summary>关联的单位配置ID（我方/敌方单位用 中立单位忽略）</summary>
        public int unitId;

        /// <summary>中立单位的具体种类（unitKind=Neutral 时生效）</summary>
        public E_NeutralUnitKind neutralKind;

        /// <summary>宝箱掉落表（neutralKind=Chest 时用 与 UnitConfig.loots 同一结构：按权重放回抽取 权重≤0不参与）</summary>
        public List<UnitLootEntry> chestLoots = new List<UnitLootEntry>();

        /// <summary>宝箱掉落件数下限（与 chestDropMax 构成闭区间 在其中随机）</summary>
        public int chestDropMin = 1;

        /// <summary>宝箱掉落件数上限（小于下限时按下限取）</summary>
        public int chestDropMax = 1;

        /// <summary>宝箱掉落的入库目标（副本内的宝箱配战利品背包 大厅/功能场景的宝箱配仓库）</summary>
        public E_PickupTarget chestTarget;

        /// <summary>
        /// 开箱掉出的拾取物预制体（编辑器中可直接拖拽预制体赋值）
        /// 开箱时在宝箱位置按掉落抽取逐件生成“掉落出来”的可拾取交互物（复用 PickupInteractiveObj 免费拾取 入库目标沿用 chestTarget）
        /// 留空表示未准备掉落物预制体：此时退回旧的“直接入库”行为以免掉落物凭空消失（见 InteractiveObjMgr.OpenChest）
        /// </summary>
        [TBResourcePath(typeof(GameObject))]
        public string chestLootPrefabPath;

        /// <summary>全体效果的类型（neutralKind=GroupEffect 时生效 作用范围恒为我方全体）</summary>
        public E_GroupEffectType groupEffectType;

        /// <summary>全体效果的数值（恢复量 按各自上限截断）</summary>
        public int groupEffectValue;

        #endregion

        #region 传送门交互物（type=Portal）

        /// <summary>传送门的目的地种类（副本 或 功能区 与区域交互物的地区条目共用同一个枚举）</summary>
        public E_AreaLocationKind portalKind;

        /// <summary>
        /// 目的地的业务配置ID（portalKind=副本→副本配置ID 功能区→功能区配置ID）
        /// 点击后走与大厅地点列表**完全相同**的进入流程（开放判定 → 进入上报或派遣队伍 → 切场景 见 SceneTravel）
        /// 目的地未开放/已在副本中/无人可派遣时只给一条系统提示 交互物留在场景里可以再试
        /// </summary>
        public int portalRefId;

        #endregion

        #region 事件上报交互物（type=EventReport）

        /// <summary>
        /// 点击时逐条上报的事实（按配置顺序依次上报 每条都可能连锁触发事件）
        /// 走 GameEventMgr.Notify 立即生效：不经副本暂存 故在副本里点也一样当场算数（要“通关才算”请改用房间的 customEventId）
        /// </summary>
        public List<EventReportEntry> reports = new List<EventReportEntry>();

        /// <summary>
        /// 点击时逐条取消上报的事实（在上面的 reports 全部上报完毕之后才执行）
        /// 用于清空已被消费的复合上报：如合成台把几种材料的事实凑齐触发了合成 随后把这些事实清掉 下一次合成才能重新凑
        /// 每条按 count 扣减（count≤0 表示整条清零）⚠️ 不会撤销已触发事件的标记 见 GameEventMgr.CancelNotify
        /// </summary>
        public List<EventReportEntry> cancelReports = new List<EventReportEntry>();

        #endregion
    }

    /// <summary>
    /// 事件上报交互物的一条上报/取消上报（上报三元组 + 数量 与事件条件树叶子的三元组同一套语义）
    /// 同一个结构在两份列表里对 count 的解读不同：
    ///   在 reports 里是**累加量**（≤0 按1计 货币类填金额 道具类填件数 见 EventFactCounter.Add）；
    ///   在 cancelReports 里是**扣减量**（&gt;0 扣这么多且扣到0为止 ≤0 表示把这条记录整条清零删除 见 EventFactCounter.Subtract）
    /// </summary>
    [System.Serializable]
    public class EventReportEntry
    {
        /// <summary>上报类型（Custom 时 targetId 填业务自定义ID 见 E_GameEventTriggerType）</summary>
        public E_GameEventTriggerType reportType;

        /// <summary>主对象配置ID（0=该维度不限）</summary>
        public int targetId;

        /// <summary>副对象配置ID（复合上报的第二维度 单维度上报填0即可）</summary>
        public int subTargetId;

        /// <summary>数量（在 reports 里为累加量 在 cancelReports 里为扣减量 ≤0表示清零）</summary>
        public int count = 1;

        public EventReportEntry() { }

        public EventReportEntry(E_GameEventTriggerType reportType, int targetId, int subTargetId = 0, int count = 1)
        {
            this.reportType = reportType;
            this.targetId = targetId;
            this.subTargetId = subTargetId;
            this.count = count;
        }
    }

    /// <summary>
    /// 区域交互物里的一个地区条目（副本或功能区 二选一 由 kind 决定 refId 怎么解读）
    /// 副本与功能区在 LeftPanel 上用同一个 LocationItem 预制体展示 故两者的条目字段完全一致
    /// </summary>
    [System.Serializable]
    public class AreaLocationEntry
    {
        /// <summary>条目种类（决定 refId 指向副本配置还是功能区配置）</summary>
        public E_AreaLocationKind kind;

        /// <summary>关联的业务配置ID（副本=副本配置ID 功能区=功能区配置ID）</summary>
        public int refId;

        /// <summary>条目上显示的名称（空则用所指向配置自己的名称）</summary>
        public string name;

        /// <summary>条目上的简短介绍（空则用所指向配置的 tips）</summary>
        public string intro;

        public AreaLocationEntry() { }

        public AreaLocationEntry(E_AreaLocationKind kind, int refId, string name = null, string intro = null)
        {
            this.kind = kind;
            this.refId = refId;
            this.name = name;
            this.intro = intro;
        }
    }

    /// <summary>
    /// 拾取花费的一条材料（金币花费单独配在 costGold 上 这里只配材料/消耗品）
    /// </summary>
    [System.Serializable]
    public class PickupCostEntry
    {
        /// <summary>花费的道具配置ID</summary>
        public int itemId;

        /// <summary>花费的数量</summary>
        public int count = 1;

        public PickupCostEntry() { }

        public PickupCostEntry(int itemId, int count = 1)
        {
            this.itemId = itemId;
            this.count = count;
        }
    }

    /// <summary>
    /// 任务栏上的一条任务（任务ID + 展示该任务描述所用的剧本ID）
    /// 剧本应为全景式（节点里不配说话者 见 DialoguePanel 的演出方式判定）内容即任务的具体描述
    /// 接取/上一页/下一页三个选项由 QuestBoardInteractiveObj 注入 不需在剧本里配
    /// </summary>
    [System.Serializable]
    public class QuestBoardEntry
    {
        /// <summary>任务配置ID</summary>
        public int questId;

        /// <summary>展示这个任务描述的剧本ID（剧本上的描述即任务描述）</summary>
        public int scriptId;

        public QuestBoardEntry() { }

        public QuestBoardEntry(int questId, int scriptId)
        {
            this.questId = questId;
            this.scriptId = scriptId;
        }
    }

    /// <summary>
    /// 对话NPC承接的一条可交付任务（任务ID + 交付这个任务时演出的剧本ID）
    /// 玩家完成任务后到此NPC交互即按配置顺序交付；交付演出走 GameEventMgr.EnqueueScript 入队（多个交付的演出按交付顺序排队播放）
    /// </summary>
    [System.Serializable]
    public class NpcQuestEntry
    {
        /// <summary>任务配置ID</summary>
        public int questId;

        /// <summary>交付这个任务时演出的剧本ID（0=不演出 交付后只给一条系统提示）</summary>
        public int scriptId;

        public NpcQuestEntry() { }

        public NpcQuestEntry(int questId, int scriptId)
        {
            this.questId = questId;
            this.scriptId = scriptId;
        }
    }

    /// <summary>
    /// 装备/饰品的单条属性加成
    /// </summary>
    [System.Serializable]
    public class EquipBonus
    {
        /// <summary>加成的属性类型</summary>
        public E_AttributeType attributeType;

        /// <summary>加成数值（闪避按百分比小数放大100倍存整数，如5表示+5%）</summary>
        public int value;

        public EquipBonus() { }

        public EquipBonus(E_AttributeType type, int value)
        {
            this.attributeType = type;
            this.value = value;
        }
    }

    /// <summary>
    /// 装备/饰品配置
    /// 效果作用在每一场战斗上（即战斗中固定生效的加成）
    /// </summary>
    [System.Serializable]
    public class EquipConfig
    {
        /// <summary>装备唯一ID</summary>
        public int id;

        /// <summary>装备名称</summary>
        public string name;

        /// <summary>装备描述</summary>
        public string tips;

        /// <summary>装备图标资源名（编辑器中可直接拖拽Resources/Item下的图片赋值 与 TBItemConfig.icon 同范式）
        /// 留空即沿用格子预制体的默认图；道具与装备的图标最终落在同一个 BagItem.icon 槽位上 故共用 Item 目录</summary>
        [TBResourcePath(typeof(Sprite), "Icon")]
        public string icon;

        /// <summary>装备种类（装备 / 饰品）</summary>
        public E_EquipKind kind;

        /// <summary>
        /// 专属角色的单位配置ID（仅装备类使用 装备没有通用机制）
        /// 每件装备都是某个角色专属：只能由该角色穿戴、只能存入其装备箱页签
        /// </summary>
        public int ownerUnitId;

        /// <summary>
        /// 装备部位（仅装备类使用 装备细分为武器与服装）
        /// 装备箱换装时只能同部位互换：武器只能和穿戴中的武器互换 服装只能和穿戴中的服装互换
        /// </summary>
        public E_EquipPart part;

        /// <summary>属性加成列表</summary>
        public List<EquipBonus> bonuses = new List<EquipBonus>();

        /// <summary>当前等级（升级改造后产出的新装备等级更高 仅作展示与区分用）</summary>
        public int level = 1;

        /// <summary>
        /// 穿戴要求的角色等级（只有角色当前等级 ≥ 此值才能穿戴）
        /// 每件装备都有自己独属的要求等级：允许存在同名但要求等级更高、属性也更高的高级版本
        /// </summary>
        public int requireLevel = 1;

        #region 耐久（仅装备类使用 饰品不磨损）

        /// <summary>
        /// 总耐久度（可配置）
        /// 武器：穿戴者每次进行招式/技能/特殊招式行动时递减（道具行动不递减）；
        /// 服装：每次任意其它单位对穿戴者作用时递减
        /// </summary>
        public int maxDurability = 100;

        /// <summary>磨损档阈值：剩余耐久比例低于此值时进入磨损档（默认五分之四）</summary>
        public float wornThreshold = 0.8f;

        /// <summary>破损档阈值：剩余耐久比例低于此值时进入破损档（默认五分之一）</summary>
        public float brokenThreshold = 0.2f;

        /// <summary>磨损档的加成保留百分比（100 表示不衰减 可配置）</summary>
        public int wornBonusPercent = 70;

        /// <summary>破损档的加成保留百分比（100 表示不衰减 可配置）</summary>
        public int brokenBonusPercent = 30;

        /// <summary>
        /// 查：根据当前剩余耐久判定所处的耐久档位
        /// </summary>
        public E_EquipDurabilityTier GetTier(int current)
        {
            if (maxDurability <= 0)
                return E_EquipDurabilityTier.Good;
            float ratio = (float)current / maxDurability;
            if (ratio < brokenThreshold)
                return E_EquipDurabilityTier.Broken;
            if (ratio < wornThreshold)
                return E_EquipDurabilityTier.Worn;
            return E_EquipDurabilityTier.Good;
        }

        /// <summary>
        /// 查：指定耐久档位下加成的保留百分比
        /// </summary>
        public int GetBonusPercent(E_EquipDurabilityTier tier)
        {
            if (tier == E_EquipDurabilityTier.Broken)
                return brokenBonusPercent;
            if (tier == E_EquipDurabilityTier.Worn)
                return wornBonusPercent;
            return 100;
        }

        /// <summary>
        /// 算：一条加成在指定耐久档位下的实际生效数值
        /// 保留百分比大于0时至少保留 1 点 避免小加成被衰减归零
        /// </summary>
        public int GetBonusValue(int baseValue, E_EquipDurabilityTier tier)
        {
            int percent = GetBonusPercent(tier);
            if (percent >= 100 || baseValue == 0)
                return baseValue;
            if (percent <= 0)
                return 0;
            int value = baseValue * percent / 100;
            if (value == 0)
                value = baseValue > 0 ? 1 : -1;
            return value;
        }

        #endregion

        /// <summary>
        /// 卖出单价（金币 在商家处卖出仓库饰品或装备箱装备时的基准价）
        /// 实际成交价 = 此基准价 × 商家的收购折扣 × 装备当前耐久比例（受损装备卖不上价）；配置≤0 表示不收
        /// </summary>
        public int sellPrice;
    }

    /// <summary>
    /// 房间配置（副本节点的房间池抽中后进入的一个房间 只管房间内有什么）
    /// 房间不用类型标签区分：配了什么内容就走什么流程（配了敌方单位就开战 配了偶遇上报ID就广播偶遇 都没配就是纯场景房间直接完成）
    /// 房间本身不持有战利品：掉落全部由被击败的敌方单位各自的掉落表产出（见 UnitConfig.loots）
    /// 房间也不管自己出现的概率：抽取权重配在挂它的那个副本节点池条目上（见 NodeRoomEntry.weight）同一个房间挂在不同节点可以有不同的概率
    /// 恢复/宝箱等房内交互内容一律由关联场景里的交互物承载 不在本配置里表达
    /// </summary>
    [System.Serializable]
    public class RoomConfig
    {
        /// <summary>房间配置唯一ID</summary>
        public int id;

        /// <summary>房间名称</summary>
        public string name;

        /// <summary>本房间的敌人单位配置ID列表（最多三个 非空即进入战斗 战利品由这些单位各自的掉落表产出）</summary>
        public List<int> enemyUnitIds = new List<int>();

        /// <summary>
        /// 本房间关联的场景名（进入房间时切换到此场景 空=不切场景）
        /// 与 FunctionalAreaConfig.sceneName 同范式：配置只负责记录 不负责切换 由正式版场景层按此值自行处理
        /// </summary>
        public string sceneName;

        /// <summary>进入本房间时上报的自定义条件ID（非0即广播偶遇通知 Custom触发 经副本暂存 通关成功才生效 0表示无上报 见 GameEventMgr.NotifyOnDungeonSuccess）</summary>
        public int customEventId;

        /// <summary>指定游戏事件触发后 本房间不再进入所在节点的抽取池（如救出商人后不再偶遇 0表示不剔除 见 DungeonMgr.CollectNodeRooms）</summary>
        public int excludeIfEventTriggered;
    }

    /// <summary>
    /// 副本节点房间池的一个条目（房间ID + 在本节点被抽中的权重）
    /// 权重配在“节点池条目”上而不是房间配置上：同一个房间挂在不同节点可以有不同的出现概率
    /// </summary>
    [System.Serializable]
    public class NodeRoomEntry
    {
        /// <summary>房间配置ID（指向 RoomConfig）</summary>
        public int roomId;

        /// <summary>在本节点被抽中的权重（与掉落表/技能池条目的权重同语义：越大越容易被抽中 ≤0视为不参与抽取）</summary>
        public float weight = 1f;

        public NodeRoomEntry() { }

        public NodeRoomEntry(int roomId, float weight = 1f)
        {
            this.roomId = roomId;
            this.weight = weight;
        }
    }

    /// <summary>
    /// 探索型副本节点树上的一个节点（每个节点就相当于一个随机房间池 进入时从池中按权重抽一个房间）
    /// Unity 序列化不支持递归嵌套 故整棵树摊平为 DungeonConfig.nodes 列表，
    /// 节点用 childIndices 指向列表内的子节点下标（根节点固定为下标0）与事件条件树同一范式（见 EventConditionNode）；
    /// 一个节点最多三个子节点（即路线最多三选一）；
    /// 没有子节点（叶子）或 子节点全部抽不出可用房间时 走到这里即通关（副本长度不再是一个固定数值 而是由树的形状决定 不同分支可长短不一）
    /// </summary>
    [System.Serializable]
    public class DungeonNodeConfig
    {
        /// <summary>节点名称（供UI展示路线选择 也是正式版场景地标交互物的名字来源）</summary>
        public string name;

        /// <summary>子节点在 DungeonConfig.nodes 列表中的下标（最多三个 不可指向自己或形成环 留空即叶子节点）</summary>
        public List<int> childIndices = new List<int>();

        /// <summary>本节点的随机房间池（进入本节点时按各条目权重抽一个房间 池为空或全部被剔除时本节点不可进入）</summary>
        public List<NodeRoomEntry> rooms = new List<NodeRoomEntry>();

        /// <summary>进入节点所需触发的事件ID（0=无门禁；门禁未满足不会被当作副本终点）</summary>
        public int gateEventId;

        /// <summary>
        /// 节点地标图像资源名（Resources/Interactive 下的图像 编辑器中可直接拖拽赋值）
        /// 供正式版场景中“地标类型的交互物”展示本节点用（与 InteractiveObjConfig.imagePath 同范式 配置只负责记录 不负责加载）
        /// </summary>
        [TBResourcePath(typeof(Sprite), "InteractiveIcon")]
        public string spritePath;

        public DungeonNodeConfig() { }

        /// <summary>快建一个节点（房间池条目与子节点下标由调用方按摊平顺序给出）</summary>
        public DungeonNodeConfig(string name, List<NodeRoomEntry> rooms, params int[] children)
        {
            this.name = name;
            if (rooms != null)
                this.rooms.AddRange(rooms);
            if (children != null)
                childIndices.AddRange(children);
        }
    }

    /// <summary>
    /// 副本配置
    /// 探索型副本的房间数量不再固定：整个副本是一棵可配置的节点树（见 nodes）树的形状就是关卡长度
    /// 走到树尽头（叶子节点 或 子节点全部抽不出可用房间）即通关
    /// </summary>
    [System.Serializable]
    public class DungeonConfig
    {
        [TBResourcePath(typeof(Sprite), "Icon")]
        public string icon;

        /// <summary>副本唯一ID</summary>
        public int id;

        /// <summary>副本名称</summary>
        public string name;

        /// <summary>副本类型（决定推进方式 追击型尚未实现 进入时会被拒绝并打日志）</summary>
        public E_DungeonType type;

        /// <summary>
        /// 探索型副本的节点树（摊平存储 根节点固定为下标0 见 DungeonNodeConfig）
        /// 列表为空时本副本无法开始
        /// </summary>
        public List<DungeonNodeConfig> nodes = new List<DungeonNodeConfig>();

        /// <summary>
        /// 本副本的经验基础值（派遣单位的经验结算基准）
        /// 结算公式：副本基础 * (1 + 通过房间数 * roomExpRate) * 此单位在本副本的作用次数 * actExpRate；
        /// 未能通关时副本基础减半 并以当时的通过房间数与当时的作用次数计算
        /// </summary>
        public int baseExp = 10;

        /// <summary>每通过一个房间为副本基础带来的加成比例（默认每间 +0.1）</summary>
        public float roomExpRate = 0.1f;

        /// <summary>单位每一次作用所换算的经验倍率（默认每次 0.1）</summary>
        public float actExpRate = 0.1f;

        /// <summary>未通关时副本基础的折扣（默认减半）</summary>
        public float failExpRate = 0.5f;

        /// <summary>指定游戏事件触发后 本副本才在大厅开放派遣（如完成委托后开放新试炼 0表示默认开放 被事件的"关闭某一副本"变化关掉时两条都不算 见 DungeonMgr.IsDungeonOpen）</summary>
        public int unlockEventId;
    }

    /// <summary>
    /// 商店货池条目：一件可能上架的货物（类型+指向的配置ID+价格+被抽中的权重）
    /// 同一条目允许在货池中配置多份以提高出现概率
    /// </summary>
    [System.Serializable]
    public class ShopGoodsEntry
    {
        /// <summary>货物类型（道具/饰品/装备）</summary>
        public E_ShopGoodsType goodsType;

        /// <summary>指向的配置ID（道具→TBItemConfig 饰品/装备→EquipConfig）</summary>
        public int configId;

        /// <summary>售价（金币）</summary>
        public int price;

        /// <summary>刷新货架时被抽中的权重（越大越容易上架）</summary>
        public float weight = 1f;

        public ShopGoodsEntry() { }

        public ShopGoodsEntry(E_ShopGoodsType goodsType, int configId, int price, float weight = 1f)
        {
            this.goodsType = goodsType;
            this.configId = configId;
            this.price = price;
            this.weight = weight;
        }
    }

}

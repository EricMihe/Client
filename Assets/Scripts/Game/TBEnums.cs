namespace TBGame
{
    /// <summary>
    /// 阵营类型
    /// </summary>
    public enum E_Camp
    {
        /// <summary>我方（玩家）单位</summary>
        Player,
        /// <summary>敌方单位</summary>
        Enemy,
    }

    /// <summary>
    /// 行动大类
    /// 其中 Skill / Special 同属“招式类”行动（配置结构完全一致，便于统一配置）
    /// Item 为道具使用（效果同样复用招式配置结构）
    /// EnemySkill 为敌方技能
    /// 数值显式指定：保持已序列化配置数据的兼容（已移除的大类不占用原数值）
    /// </summary>
    public enum E_ActionCategory
    {
        /// <summary>释放技能（从技能池按权重抽取）</summary>
        Skill = 0,
        /// <summary>道具使用（来源为单位自己的背包）</summary>
        Item = 2,
        /// <summary>特殊招式（招式池全部展示，不抽取）</summary>
        Special = 3,
        /// <summary>敌方技能</summary>
        EnemySkill = 4,
    }

    /// <summary>
    /// 行动的作用对象类型
    /// 阵营始终是明确区分的（敌方/我方/自身），不存在敌我皆可作用的类型
    /// </summary>
    public enum E_TargetType
    {
        /// <summary>只作用于自己</summary>
        Self,
        /// <summary>我方任意一个单位（包括自己）</summary>
        AllySingle,
        /// <summary>我方除自己以外的任意一个单位</summary>
        AllyOtherSingle,
        /// <summary>敌方任意一个单位</summary>
        EnemySingle,
        /// <summary>我方所有单位</summary>
        AllyAll,
        /// <summary>敌方所有单位</summary>
        EnemyAll,
    }

    /// <summary>
    /// 敌方AI的战场决策类型
    /// AI的两层加权决策：第一层在回合开始抽取意图技能时评估战场形势、调整各候选行动的抽取权重；
    /// 第二层在抽出单体行动后选取作用对象时、调整各候选目标的选取权重
    /// 每条决策都指定一个作用的行动标签（即行动的作用对象类型 E_TargetType，与我方一致以施放者为基准：
    /// 对敌方AI而言 EnemyAll 即“我方全体”、AllySingle 即“怪物一方的任意单位”、Self 即“怪物自身”）
    /// </summary>
    public enum E_AIDecisionType
    {
        /// <summary>
        /// 残血数量（第一层 抽取技能）：
        /// 标签所指向的场上候选中，生命比例低于阈值的数量达到要求时决策命中，
        /// 把该标签行动的抽取权重覆盖为配置值（如两人以上残血时更倾向抽出范围技能）
        /// </summary>
        LowHpCount,
        /// <summary>
        /// 残血单位（第二层 选取目标）：
        /// 抽出的行动命中标签时，把候选中生命比例最低者的选取权重覆盖为配置值；
        /// 场上总存在一个最残血的候选 故本决策恒命中（并列最低时一并加权 从中随机取一个）
        /// </summary>
        LowHpUnit,
        /// <summary>
        /// 自身残血（第一层 抽取技能）：
        /// 施放者自己的生命比例低于阈值时决策命中，
        /// 把该标签行动的抽取权重覆盖为配置值（如残血时更倾向于拼命对单体下狠手）；
        /// 只看施放者自身状态 无法区分候选 故只能作第一层
        /// </summary>
        SelfLowHp,
        /// <summary>
        /// 同伴数量（第一层 抽取技能）：
        /// 施放者一方的存活数量（含自身）不超过要求值时决策命中，
        /// 把该标签行动的抽取权重覆盖为配置值（如孤身一人时背水一战更倾向于范围技能）
        /// </summary>
        AllyAliveCount,
        /// <summary>
        /// 迟缓单位（第二层 选取目标）：
        /// 抽出的行动命中标签时，把候选中速度最低者（闪避最差 最容易被命中）的选取权重覆盖为配置值；
        /// 场上总存在一个速度最低的候选 故本决策恒命中（并列最低时一并加权 从中随机取一个）
        /// </summary>
        LowSpeedUnit = 5,
    }

    /// <summary>
    /// 单次效果类型（一段效果中的一个具体作用）
    /// 数值显式指定：保持已序列化配置数据的兼容（已移除的位移类效果不占用原数值）
    /// </summary>
    public enum E_EffectType
    {
        /// <summary>造成伤害</summary>
        Damage = 0,
        /// <summary>治疗生命</summary>
        Heal = 1,
        /// <summary>恢复法力值</summary>
        RestoreMana = 2,
        /// <summary>恢复能量值</summary>
        RestoreEnergy = 3,
        /// <summary>附加状态（statusId 指向状态配置）</summary>
        AddStatus = 4,
        /// <summary>
        /// 强化本回合内释放的下一个临场技能（伤害与能量消耗按配置倍率放大）
        /// 倍率由 EffectConfig.damageMultiplier / energyCostMultiplier 配置
        /// </summary>
        EmpowerNextSkill = 9,
    }

    /// <summary>
    /// 单个效果的作用方（同一行动内每个效果可分别配置落在谁身上）
    /// </summary>
    public enum E_EffectApplyTo
    {
        /// <summary>落在本次行动的作用对象上（默认）</summary>
        Target,
        /// <summary>落在施放者自己身上（一次使用只结算一次，不随作用对象数量重复）</summary>
        Caster,
    }

    /// <summary>
    /// 状态（Buff/Debuff）每回合结算的效果类型
    /// </summary>
    public enum E_StatusEffectType
    {
        /// <summary>每回合扣血（如中毒）</summary>
        Damage,
        /// <summary>每回合回血（如再生）</summary>
        Heal,
        /// <summary>属性修改（生效期间修改单位属性，到期自动移除）</summary>
        AttributeModify,
    }

    /// <summary>
    /// 单位属性类型
    /// </summary>
    public enum E_AttributeType
    {
        /// <summary>体力：影响每回合的最大能量值</summary>
        Stamina,
        /// <summary>生命：影响进入关卡时的最大生命值</summary>
        Life,
        /// <summary>法力：影响进入关卡时的最大法力值</summary>
        Mana,
        /// <summary>速度：影响每回合的行动顺序（越快越先动），同时决定闪避概率（速度越快越难被命中）</summary>
        Speed,
    }

    /// <summary>
    /// 属性修改器的来源（用于分类清理，如战斗结束只清状态类修改）
    /// </summary>
    public enum E_ModifierSource
    {
        /// <summary>装备加成（跨战斗持续）</summary>
        Equip,
        /// <summary>饰品加成（跨战斗持续）</summary>
        Trinket,
        /// <summary>状态加成（临时，战斗结束清空）</summary>
        Status,
    }

    /// <summary>
    /// 装备种类
    /// </summary>
    public enum E_EquipKind
    {
        /// <summary>装备（开局穿上的初始装备 可完全脱下存入装备箱，也可与箱内同部位装备互换；穿在身上时不可直接保养/升级改造）</summary>
        Equip,
        /// <summary>饰品（可拆卸，最多两件，不可重复穿戴同一饰品）</summary>
        Trinket,
    }

    /// <summary>
    /// 装备部位（仅装备类使用 装备细分为武器与服装）
    /// 装备箱换装时只能同部位互换：武器只能和穿戴中的武器互换 服装只能和穿戴中的服装互换
    /// </summary>
    public enum E_EquipPart
    {
        /// <summary>武器</summary>
        Weapon,
        /// <summary>服装</summary>
        Clothing,
    }

    /// <summary>
    /// 装备耐久档位（耐久影响装备的整体加成属性 按剩余耐久比例划分为三档）
    /// 档位阈值与各档的属性衰减幅度均可在 EquipConfig 上独立配置
    /// </summary>
    public enum E_EquipDurabilityTier
    {
        /// <summary>完好（剩余耐久比例不低于高档阈值 默认五分之四 加成不衰减）</summary>
        Good,
        /// <summary>磨损（剩余耐久比例低于高档阈值 默认五分之四 加成按配置衰减）</summary>
        Worn,
        /// <summary>破损（剩余耐久比例低于低档阈值 默认五分之一 加成按配置大幅衰减）</summary>
        Broken,
    }

    /// <summary>
    /// 商家提供的四项功能（每家商家均可独立开启/关闭 开启哪些功能即表现为哪种商家）
    /// </summary>
    public enum E_VendorService
    {
        /// <summary>贩卖（按货池随机上架 购入后按货物类型入库）</summary>
        Sell,
        /// <summary>升级改造（消耗材料+金币+原装备 换取属性与要求等级更高的新装备）</summary>
        Upgrade,
        /// <summary>合成（消耗材料+金币 直接产出一件新装备 相当于用金币加材料购买）</summary>
        Craft,
        /// <summary>保养（消耗材料+金币 为受损装备恢复配置量的耐久）</summary>
        Maintain,
    }

    /// <summary>
    /// 道具种类
    /// </summary>
    public enum E_TBItemType
    {
        /// <summary>消耗品（可在战斗中通过“道具使用”行动使出）</summary>
        Consumable,
        /// <summary>材料（战利品，不可使用，只能存放于战利品背包/仓库）</summary>
        Material,
        /// <summary>贵重物品（任务/事件的凭据道具 存放叠加规则与材料相同 但不可丢弃/卖出 供任务目标与事件触发监测持有情况）</summary>
        Valuable,
    }

    /// <summary>
    /// 商店货物类型（商店货池条目指向的配置种类）
    /// </summary>
    public enum E_ShopGoodsType
    {
        /// <summary>道具（材料与消耗品 指向 TBItemConfig 购入后存入仓库 材料按配置成组叠加 消耗品不叠加）</summary>
        Item,
        /// <summary>饰品（指向 EquipConfig 购入后存入仓库饰品栏 不叠加）</summary>
        Trinket,
        /// <summary>装备（指向 EquipConfig 购入后存入其专属角色的装备箱页签）</summary>
        Equip,
    }

    /// <summary>
    /// 战斗状态机
    /// </summary>
    public enum E_BattleState
    {
        /// <summary>未在战斗中</summary>
        None,
        /// <summary>战斗进行中（回合结算/敌方行动等自动流程）</summary>
        Running,
        /// <summary>等待玩家为当前我方单位选择行动</summary>
        WaitPlayerAction,
        /// <summary>战斗胜利</summary>
        Victory,
        /// <summary>战斗失败</summary>
        Defeat,
    }

    /// <summary>
    /// 任务大类
    /// </summary>
    public enum E_QuestType
    {
        /// <summary>主线任务（推动流程 通常自动接取）</summary>
        Main,
        /// <summary>支线任务（可选内容 由玩家在任务板上主动接取）</summary>
        Side,
        /// <summary>日常任务（预留：周期性刷新的重复任务）</summary>
        Daily,
    }

    /// <summary>
    /// 任务状态（单个任务在玩家视角下的完整生命周期）
    /// </summary>
    public enum E_QuestState
    {
        /// <summary>不可接取（前置任务未完成）</summary>
        Locked,
        /// <summary>可接取（前置已满足 尚未接取）</summary>
        Acceptable,
        /// <summary>进行中（已接取 目标未全部达成）</summary>
        InProgress,
        /// <summary>已达成（所有目标完成 等待交付领取奖励）</summary>
        Completed,
        /// <summary>已交付（奖励已发放 任务归档）</summary>
        Delivered,
    }

    /// <summary>
    /// 任务目标类型（决定该条目标的进度如何统计）
    /// </summary>
    public enum E_QuestGoalType
    {
        /// <summary>击杀敌方单位（targetId=敌方单位配置ID 0表示任意敌人；战斗结束时按阵亡敌人计数）</summary>
        KillEnemy,
        /// <summary>通关副本（targetId=副本配置ID 0表示任意副本；撤退返回大厅才算一次通关）</summary>
        ClearDungeon,
        /// <summary>收集道具（targetId=道具配置ID；按仓库当前持有量实时统计 交付时从仓库收走）</summary>
        CollectItem,
        /// <summary>角色练级（targetId=角色单位配置ID 0表示任意团队成员；count=目标等级 实时统计）</summary>
        ReachLevel,
        /// <summary>自定义事件（预留：由业务代码调用 QuestMgr.Notify 上报进度 如对话/探索等）</summary>
        Custom,
        /// <summary>
        /// 接取即达成（进度在任务接取的瞬间就视为满足 count 不需要任何行为 也不走累计上报）
        /// 用于“去和某个NPC对话”这类叙事：任务一接取就进入“已达成待交付” 玩家到该NPC交互即走交付流程
        /// 那段对话由交付演出（NpcQuestEntry.scriptId）承载 故无需额外的对话判定（见 QuestInstance.GetProgress）
        /// </summary>
        AutoCompleteOnAccept,
    }

    /// <summary>
    /// 游戏事件的上报类型（世界中"发生了什么"的事实分类 见 GameEventMgr.Notify）
    /// 每次上报都会在事实计数表里给"类型+主对象+副对象"这一三元组累加一次（货币类累加金额），
    /// 事件的条件树叶子统一表述为"该三元组的累计次数 ≥ 门槛"（门槛1=发生过即可 门槛N="多少次"类条件）；
    /// 叶子的 targetId/subTargetId 填0表示该维度任意（查询时对该维度求和）
    /// 用到副对象（subTargetId）的只有下面四种 其余类型的副对象恒为0：
    ///   EquipStoredIn / EquipTakenOut → 角色单位配置ID（进出的是哪名角色的装备箱）
    ///   UnitLevelReached → 达到的等级
    ///   SkillLearned → 行动配置ID
    ///   ScriptBranchPicked → 选项的 branchId
    /// </summary>
    public enum E_GameEventTriggerType
    {
        /// <summary>任务达成（targetId=任务配置ID 所有目标完成时上报）</summary>
        QuestCompleted,
        /// <summary>任务交付（targetId=任务配置ID 交付领奖后上报）</summary>
        QuestDelivered,
        /// <summary>自定义上报（targetId=业务自定义ID 由业务代码调用 GameEventMgr.Notify 上报）</summary>
        Custom,
        /// <summary>事件演出播放完毕（targetId=事件配置ID 该事件的全部待播剧本都播完时上报 用于剧情连锁 见 GameEventMgr.FinishPending）</summary>
        EventPlayed,
        /// <summary>道具入库（targetId=道具配置ID 材料/消耗品/贵重物品统一走这里 累加件数 见 Warehouse.OnItemAdded）</summary>
        ObtainItem,

        /// <summary>功能区开放（targetId=功能区配置ID 见 FunctionalAreaMgr）</summary>
        AreaOpened,
        /// <summary>功能区进入（targetId=功能区配置ID 玩家从大厅进入该功能区时上报）</summary>
        AreaEntered,
        /// <summary>功能区退出（targetId=功能区配置ID 玩家离开该功能区回大厅时上报）</summary>
        AreaExited,

        /// <summary>道具出库（targetId=道具配置ID 累加件数 消耗/卖出/交付扣除都算 见 Warehouse.OnItemRemoved）</summary>
        ItemTakenOut,
        /// <summary>装备入库（targetId=装备配置ID subTargetId=角色单位配置ID 存入装备箱时上报 见 EquipBox.OnEquipAdded）</summary>
        EquipStoredIn,
        /// <summary>装备出库（targetId=装备配置ID subTargetId=角色单位配置ID 从装备箱移出时上报）</summary>
        EquipTakenOut,
        /// <summary>饰品入库（targetId=饰品配置ID 存入仓库饰品栏时上报）</summary>
        TrinketStoredIn,
        /// <summary>饰品出库（targetId=饰品配置ID 从仓库饰品栏移出时上报）</summary>
        TrinketTakenOut,
        /// <summary>货币入库（targetId恒为0 累加获得的金额 条件门槛即"累计获得多少货币"）</summary>
        GoldGained,
        /// <summary>货币出库（targetId恒为0 累加花出的金额 条件门槛即"累计花出多少货币"）</summary>
        GoldSpent,

        /// <summary>角色加入（targetId=角色单位配置ID 见 TeamMgr.AddMember）</summary>
        MemberJoined,
        /// <summary>角色暂时离队（targetId=角色单位配置ID 装备箱页签保留 见 TeamMgr.RemoveMember）</summary>
        MemberLeft,

        /// <summary>任务出现（targetId=任务配置ID 由变化"某一任务出现"投放到任务板时上报）</summary>
        QuestAppeared,

        /// <summary>副本进入（targetId=副本配置ID 派遣开始挑战时上报）</summary>
        DungeonEntered,
        /// <summary>副本通关（targetId=副本配置ID 撤退返回大厅时上报 每次都算；"仅首次通关"由门槛count=1配合事件once=true表达 无需单独的上报类型）</summary>
        DungeonCleared,
        /// <summary>副本失败（targetId=副本配置ID 战斗失败结束本次挑战时上报）</summary>
        DungeonFailed,

        /// <summary>房间进入（targetId=房间配置ID 副本内选中该房间进入时上报）</summary>
        RoomEntered,
        /// <summary>房间退出（targetId=房间配置ID 该房间流程走完时上报）</summary>
        RoomExited,

        /// <summary>剧本演出开始（targetId=剧本配置ID 第一个节点开演时上报）</summary>
        ScriptStarted,
        /// <summary>剧本演出结束（targetId=剧本配置ID 演出走完或提前结束时上报）</summary>
        ScriptFinished,
        /// <summary>剧本选中分支（targetId=剧本配置ID subTargetId=选项的 branchId 见 DialogueChoiceConfig）</summary>
        ScriptBranchPicked,

        /// <summary>角色习得技能或招式（targetId=角色单位配置ID subTargetId=行动配置ID）</summary>
        SkillLearned,
        /// <summary>角色达到等级（targetId=角色单位配置ID subTargetId=达到的等级 升多级会逐级上报）</summary>
        UnitLevelReached,

        /// <summary>击败单位（targetId=敌方单位配置ID 战斗结束时按本场被击杀的敌人逐个上报）</summary>
        EnemyDefeated,
    }

    /// <summary>
    /// 事件条件树的节点类型（三种模式可任意嵌套叠加 见 EventConditionNode）
    /// </summary>
    public enum E_EventConditionNodeType
    {
        /// <summary>单条件叶子：本节点自身描述一条上报事实的次数门槛</summary>
        Leaf,
        /// <summary>任一满足（OR）：子节点中有一个满足即满足（无子节点视为不满足）</summary>
        AnyOf,
        /// <summary>全部满足（AND）：所有子节点都满足才满足（无子节点视为满足）</summary>
        AllOf,
    }

    /// <summary>
    /// 事件触发后产生的变化类型（见 EventChangeConfig 与 EventChangeExecutor）
    /// 分两类：
    ///   声明式——把"世界从此变成什么样"写进世界状态档案（WorldStateStore） 由各下游系统按需自取查询；
    ///   命令式——立即调用下游系统的写入接口做一次动作（入库/入队/接取任务等）
    /// </summary>
    public enum E_EventChangeType
    {
        /// <summary>[声明式] 开放某一功能区（targetId=功能区配置ID）</summary>
        OpenFunctionalArea,

        /// <summary>[声明式] 某一商店开放某一功能（targetId=商家配置ID subTargetId=E_VendorService）</summary>
        VendorEnableService,
        /// <summary>[声明式] 某一商店关闭某一功能（targetId=商家配置ID subTargetId=E_VendorService）</summary>
        VendorDisableService,
        /// <summary>[声明式] 某一商店开始贩卖某物（targetId=商家配置ID subTargetId=E_ShopGoodsType extraId=货物配置ID value=售价 货池权重固定1）</summary>
        VendorAddGoods,
        /// <summary>[声明式] 某一商店不再贩卖某物（targetId=商家配置ID subTargetId=E_ShopGoodsType extraId=货物配置ID 配置内的货池条目也会被屏蔽）</summary>
        VendorRemoveGoods,

        /// <summary>[声明式] 某一副本开放（targetId=副本配置ID）</summary>
        OpenDungeon,
        /// <summary>
        /// [声明式] 调整某一副本某一节点池中某一房间的抽取占比（targetId=副本配置ID subTargetId=节点在 DungeonConfig.nodes 中的下标 extraId=房间配置ID value=调整后的权重）
        /// 覆盖的是节点池条目上的权重 不改房间配置本身 故同一处再次调整以最后一次为准；value 是整数 故事件只能把权重调成整数
        /// value≤0 即该房间在此节点不再被抽中（池里全部房间都被调成0或剔除时 该节点不再作为可选路线 见 DungeonMgr.CanDrawRoom）
        /// </summary>
        ModifyDungeonNodeRoomWeight,
        /// <summary>[声明式] 某一单位开始掉落某一贵重物品（targetId=单位配置ID subTargetId=道具配置ID 追加进该单位所在房间的战利品池）</summary>
        AddUnitLoot,
        /// <summary>[声明式] 为某一剧本添加某一分支（targetId=剧本配置ID subTargetId=节点下标 分支内容见 branch 字段）</summary>
        AddScriptBranch,
        /// <summary>[声明式] 某一任务出现（targetId=任务配置ID 投放到任务板 配置了 requireAppear 的任务出现后才可接取）</summary>
        QuestAppear,
        /// <summary>[声明式] 修改某一角色的某个基础属性（永久 targetId=角色单位配置ID subTargetId=E_AttributeType value=增减量 可为负）</summary>
        ModifyUnitBaseAttribute,

        /// <summary>[命令式] 某一剧本待播（targetId=剧本配置ID 登记到待播队列 回大厅后依次演出）</summary>
        PlayScript,

        /// <summary>[命令式] 某一角色入队（targetId=角色单位配置ID 已在队中则跳过）</summary>
        MemberJoin,
        /// <summary>[命令式] 某一角色暂时离队（targetId=角色单位配置ID 装备箱页签保留）</summary>
        MemberLeave,

        /// <summary>[命令式] 道具入库（targetId=道具配置ID value=件数 ≤0按1计 材料/消耗品/贵重物品统一走这里）</summary>
        StoreInItem,
        /// <summary>[命令式] 道具出库（targetId=道具配置ID value=件数 持有不足则不扣除"没有就作罢"）</summary>
        TakeOutItem,
        /// <summary>[命令式] 装备入库（targetId=装备配置ID 存入其专属角色的装备箱页签）</summary>
        StoreInEquip,
        /// <summary>[命令式] 装备出库（targetId=装备配置ID 从其专属角色页签移除一件 没有就作罢）</summary>
        TakeOutEquip,
        /// <summary>[命令式] 饰品入库（targetId=饰品配置ID 存入仓库饰品栏）</summary>
        StoreInTrinket,
        /// <summary>[命令式] 饰品出库（targetId=饰品配置ID 从仓库饰品栏移除一件 没有就作罢）</summary>
        TakeOutTrinket,
        /// <summary>[命令式] 货币入库（value=金额）</summary>
        StoreInGold,
        /// <summary>[命令式] 货币出库（value=金额 不足则不扣除 没有就作罢）</summary>
        TakeOutGold,

        /// <summary>[命令式] 自动接取某一任务（targetId=任务配置ID 不可接取时跳过）</summary>
        QuestAutoAccept,
        /// <summary>[命令式] 自动放弃某一任务（targetId=任务配置ID 未接取时跳过）</summary>
        QuestAutoAbandon,

        /// <summary>[命令式] 某一角色升多少级（targetId=角色单位配置ID value=提升的级数 满级则止）</summary>
        MemberLevelUp,
        /// <summary>[命令式] 某一角色习得某一技能的某一等级（targetId=角色单位配置ID subTargetId=行动配置ID value=目标等级 ≤0按1计）</summary>
        MemberLearnSkillLevel,

        //以下是后补的“关闭”类变化 仍属声明式：
        //变化类型是按枚举下标写进配置资产的 在中途插入会让已有资产的下标整体错位（静默变成另一种变化）
        //故新增类型一律追加在末尾 不受上面“声明式在前 命令式在后”的分组顺序约束

        /// <summary>[声明式] 关闭某一功能区（targetId=功能区配置ID 压过配置默认开放与解锁事件已触发 直到再次被“开放某一功能区”打开 见 FunctionalAreaMgr.IsOpen）</summary>
        CloseFunctionalArea,

        /// <summary>[声明式] 关闭某一副本（targetId=副本配置ID 压过配置默认开放与解锁事件已触发 直到再次被“某一副本开放”打开 见 DungeonMgr.IsDungeonOpen）</summary>
        CloseDungeon,

        /// <summary>
        /// [声明式] 为某一交互物投放一条剧本（一次性：targetId=交互物配置ID subTargetId=剧本配置ID）
        /// 投放后先挂在世界状态档案里等着（随存档持久化）玩家点击该交互物时这条剧本才入队 并随即被消费掉 之后不再投；
        /// 排在交互物自身配置的剧本之前播：点击时先入队投放的这条 再由交互物自己的逻辑入队固定剧本 队列先入先播；
        /// 各类型交互物一律生效（挂在 InteractiveObj 基类上 见 InteractiveObj.ConsumePendingScript）
        /// </summary>
        InteractiveObjPlayScript,

        /// <summary>
        /// [声明式] 某一单位不再掉落某一物品（targetId=单位配置ID subTargetId=道具或装备配置ID）
        /// 配置掉落表里命中的条目权重按0处理（抽不到但条目还在 与“权重调成0只是抽不到”同一语义）；
        /// 事件的“某一单位开始掉落某一贵重物品”投下的必定掉落也一并屏蔽（见 DungeonMgr.AppendUnitLoots）
        /// </summary>
        RemoveUnitLoot,
        /// <summary>在指定场景挂点开启交互物投放（targetId=交互物ID，sceneName/pointName=场景/挂点）</summary>
        AddSceneInteractiveObj,
        /// <summary>关闭指定场景挂点的交互物投放（不会影响其他位置的同配置交互物）</summary>
        CloseSceneInteractiveObj,
    }

    /// <summary>
    /// 功能区种类（大厅之外可进入的功能场所 见 FunctionalAreaConfig）
    /// </summary>
    public enum E_FunctionalAreaKind
    {
        /// <summary>功能商店（refId=商家配置ID 直连商家 进入后按该商家开了哪些功能刷新页签 见 VendorInstance.ShopFunctions）</summary>
        Shop,
        /// <summary>特殊地点（refId=业务自定义标识 任务板/大街等后续功能落在这里）</summary>
        Special,
    }

    /// <summary>
    /// 剧本演出时机（由剧本自己配置 见 DialogueScriptConfig.timing）
    /// 决定这条待播剧本进哪条队列：即时队列优先消费且不受副本门控，大厅队列只在非副本运行时消费
    /// </summary>
    public enum E_ScriptPlayTiming
    {
        /// <summary>大厅演出（默认）：登记到大厅待播队列 回大厅后依次演出 副本期间不打扰</summary>
        Lobby,
        /// <summary>即时演出：登记到即时待播队列 触发当帧就演 副本中也演（演出期间临时关闭战斗界面）</summary>
        Immediate,
    }

    /// <summary>
    /// 副本类型（决定副本的推进方式 见 DungeonConfig.type）
    /// </summary>
    public enum E_DungeonType
    {
        /// <summary>探索型（默认）：按可配置的节点树推进 每个节点就是一个随机房间池 走到树尽头即通关</summary>
        Explore,
        /// <summary>追击型：尚未实现（StartDungeon 会拒绝进入并打日志）</summary>
        Pursuit,
    }

    /// <summary>
    /// 副本状态机
    /// </summary>
    public enum E_DungeonState
    {
        /// <summary>未在副本中</summary>
        None,
        /// <summary>等待玩家从当前节点的子节点中选择下一条路线（节点树改造前是"三选一选房间"）</summary>
        WaitNodeSelect,
        /// <summary>房间进行中（如战斗中）</summary>
        InRoom,
        /// <summary>等待玩家拿取战利品</summary>
        WaitLootPick,
        /// <summary>通关后等待玩家把战利品背包中的内容带出到大厅（撤退时未带走的全部丢弃）</summary>
        WaitLootTakeOut,
        /// <summary>副本挑战成功（已撤退返回大厅）</summary>
        Success,
        /// <summary>副本挑战失败</summary>
        Failed,
    }

    /// <summary>
    /// 对话演出的立绘槽位（视觉小说式演出中同屏最多三个立绘位 见 DialoguePanel）
    /// </summary>
    public enum E_DialogueSlot
    {
        /// <summary>无槽位（说话者槽位取此值表示不做高亮处理 立绘操作取此值视为无效操作）</summary>
        None,
        /// <summary>左位</summary>
        Left,
        /// <summary>中位</summary>
        Center,
        /// <summary>右位</summary>
        Right,
    }

    /// <summary>
    /// 立绘动画类型（一次立绘操作附带的进出场表现 由DOTween驱动 不阻断对话推进）
    /// </summary>
    public enum E_DialoguePortraitAnim
    {
        /// <summary>无动画（直接切图）</summary>
        None,
        /// <summary>淡入（透明度0→1）</summary>
        FadeIn,
        /// <summary>侧向滑入（从屏幕外滑到本位）</summary>
        SlideIn,
        /// <summary>抖动（原地震动 用于受击/惊讶）</summary>
        Shake,
        /// <summary>淡出（透明度1→0 结束后隐藏该槽位）</summary>
        FadeOut,
    }

    /// <summary>
    /// 屏幕特效类型（节点级的全屏表现 与对话同时开始 不阻断推进）
    /// </summary>
    public enum E_DialogueScreenEffect
    {
        /// <summary>无特效</summary>
        None,
        /// <summary>闪白（全屏白幕由不透明淡出）</summary>
        FlashWhite,
        /// <summary>震屏（整个面板抖动）</summary>
        Shake,
    }

    /// <summary>
    /// 场景交互物类型（决定 InteractiveObjConfig 里哪些字段生效 编辑器按类型隐藏无关字段）
    /// ⚠️ 新增类型一律追加在末尾：本枚举按**下标**写进配置资产 中途插入会让已有资产静默错位（与 E_EventChangeType 同一契约）
    /// </summary>
    public enum E_InteractiveObjType
    {
        /// <summary>区域交互物：充当多个副本或功能区的集合体 点击打开 LeftPanel 展示本区域配置的地区条目</summary>
        Area,
        /// <summary>可拾取交互物：点击拾取并按配置存入仓库/装备箱/战利品背包 可配花费与切场景自动回收</summary>
        Pickup,
        /// <summary>对话NPC交互物：点击打开 DialoguePanel 演出配置的剧本</summary>
        DialogueNpc,
        /// <summary>任务栏交互物：点击打开 DialoguePanel 展示任务描述 并带接取/上一页/下一页三个选项（循环过页）</summary>
        QuestBoard,
        /// <summary>单位交互物：我方/敌方单位（战斗状态下的行动目标）与中立单位（宝箱/路标/全体效果）</summary>
        Unit,
        /// <summary>传送门交互物：点击直达配置的那一个副本或功能区（与区域交互物的区别是只配一个目的地 不开面板不列表 直接走进入流程并切场景）</summary>
        Portal,
        /// <summary>事件上报交互物：点击时按配置逐条上报事实、再逐条取消上报（用于清空已被消费的复合上报 见 EventReportInteractiveObj）</summary>
        EventReport,
        /// <summary>手动存档：打开独立档位列表</summary>
        ManualSave,
        /// <summary>打开升级合成的装备、饰品及材料投放页签</summary>
        AddMaterials,
        /// <summary>检查当前投放的配方并执行升级或合成</summary>
        Synthesis,
    }

    /// <summary>
    /// “副本或功能区 二选一”的目的地种类（决定 refId 指向哪种配置）
    /// 区域交互物的地区条目（AreaLocationEntry.kind）与传送门的目的地（InteractiveObjConfig.portalKind）共用本枚举
    /// </summary>
    public enum E_AreaLocationKind
    {
        /// <summary>副本（refId=副本配置ID 点击后派遣队伍进入 开放判定见 DungeonMgr.IsDungeonOpen）</summary>
        Dungeon,
        /// <summary>功能区（refId=功能区配置ID 点击后进入 开放判定见 FunctionalAreaMgr.IsOpen）</summary>
        FunctionalArea,
    }

    /// <summary>
    /// 拾取物与宝箱掉落的入库目标
    /// </summary>
    public enum E_PickupTarget
    {
        /// <summary>团队共用仓库（材料/消耗品/贵重品入对应标签页 饰品入饰品栏 见 Warehouse）</summary>
        Warehouse,
        /// <summary>指定角色的装备箱页签（须同时配归属角色ID 且存入物是装备 见 EquipBox）</summary>
        EquipBox,
        /// <summary>本次副本的战利品背包（只在副本运行期间有效 不在副本中时降级入仓库 见 LootBag）</summary>
        LootBag,
    }

    /// <summary>
    /// 单位交互物的子类型（type=Unit 时生效）
    /// </summary>
    public enum E_InteractiveUnitKind
    {
        /// <summary>我方单位：必须在战斗状态且处于行动预释放期间才可交互 点击即确认行动目标</summary>
        Ally,
        /// <summary>敌方单位：同我方单位 且只有作用对象包含敌方的行动才能点它</summary>
        Enemy,
        /// <summary>中立单位：必须在非战斗状态下才可交互（宝箱/路标/全体效果 见 E_NeutralUnitKind）</summary>
        Neutral,
    }

    /// <summary>
    /// 中立单位的具体种类（unitKind=Neutral 时生效 后续会继续补充）
    /// </summary>
    public enum E_NeutralUnitKind
    {
        /// <summary>宝箱：点击按掉落表抽取若干件并入库（与单位掉落同一套结构与规则）</summary>
        Chest,
        /// <summary>路标：点击展示说明文案 不产生任何状态变化</summary>
        Signpost,
        /// <summary>全体效果：点击对我方全体施放一次可配置的效果（见 E_GroupEffectType）</summary>
        GroupEffect,
    }

    /// <summary>
    /// 全体效果类型（neutralKind=GroupEffect 时生效 数值取 groupEffectValue 后续会继续补充）
    /// </summary>
    public enum E_GroupEffectType
    {
        /// <summary>恢复我方全体的生命（按各自生命上限截断）</summary>
        HealHp,
        /// <summary>恢复我方全体的法力（按各自法力上限截断）</summary>
        RestoreMp,
    }

}

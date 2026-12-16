using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 演示用配置数据
    /// 通过代码向 TBConfigMgr 注册一批最小可玩的配置（技能/状态/单位/道具/装备/房间/副本），
    /// 用于验证框架流程；后期接入 Excel/Json 配置表后可直接替换本类
    /// </summary>
    public static class TBDemoData
    {
        /// <summary>
        /// 注册全部演示配置（重复调用前会先清空）
        /// </summary>
        public static void Install()
        {
            TBConfigMgr cfg = TBConfigMgr.Instance;
            cfg.Clear();

            //状态演示数据不再经Excel注册：运行时由 TBConfigAssetInstaller 装载SO状态资产直供
            //（Excel表仅作状态的初始数据源 在配置管理窗口点"迁移全部演示配置"时装入生成SO资产）
            RegisterPlayerActions(cfg);
            RegisterEnemyActions(cfg);
            RegisterItems(cfg);
            RegisterEquips(cfg);
            RegisterUnits(cfg);
            RegisterRoomsAndDungeon(cfg);
            RegisterVendors(cfg);
            RegisterQuests(cfg);
            RegisterFunctionalAreas(cfg);
            RegisterGameEvents(cfg);
            RegisterDialogueScripts(cfg);
            RegisterInteractiveObjs(cfg);
        }

        /// <summary>
        /// 组建演示用初始游戏状态（角色/装备/仓库/金币）
        /// 从 TBDebugView.Start 中提取 供新游戏流程（SaveMgr.NewGame）回调复用；
        /// 调用前需已执行 Install() 注册配置 且运行时状态已清空（由 SaveMgr.ResetRuntime 负责）
        /// </summary>
        public static void SetupDemoGame()
        {
            if (InitialGameSO.Current != null) { InitialGameSO.Current.Apply(); return; }
            TeamMgr team = TeamMgr.Instance;
            team.AddMember(1);  //剑士
            team.AddMember(2);  //游侠
            team.AddMember(3);  //术士
            team.AddMember(4);  //骑士
            team.AddMember(5);  //刺客

            //演示装备与背包：给剑士穿戴饰品 给前两人各放一瓶治疗药水
            //（每件饰品都是新建的一件独立实例 与仓库里的同款互不相干）
            team.GetMember(0).EquipTrinket(EquipInstance.Create(3101));
            team.GetMember(0).EquipTrinket(EquipInstance.Create(3102));
            team.GetMember(0).Bag.AddItem(4031);
            team.GetMember(1).Bag.AddItem(4031);

            //演示仓库：预存材料/消耗品/贵重品/饰品 供分类页签与取出流转演示
            //（材料/贵重品按配置的组上限一组一组叠加 消耗品/饰品不叠加 一件占一格）
            Warehouse warehouse = team.Warehouse;
            warehouse.AddItem(4033, 7);     //材料：狼皮 x7（组上限5 → 一组5件+一组2件）
            warehouse.AddItem(4034, 8);     //材料：铁矿石 x8（组上限10 → 一组8件 供装备商的改造/合成/保养消耗）
            warehouse.AddItem(4035, 2);     //材料：暗影结晶 x2（组上限3 供刺客专属武器商的改造消耗）
            warehouse.AddItem(4031, 3);     //消耗品：治疗药水 x3（不叠加 占三格）
            warehouse.AddItem(4036, 2);     //贵重品：神秘的徽记 x2（组上限5 不可丢弃/卖出 供任务/事件监测演示）
            warehouse.AddTrinket(3103);     //饰品：鹰眼护符
            warehouse.AddTrinket(3104);     //饰品：壮胆腰带

            //演示装备箱：预存各角色的备用专属装备 供页签切换与同部位换装流转演示
            team.EquipBox.AddEquip(1, 3021);    //剑士页签：烈焰长剑（武器）
            team.EquipBox.AddEquip(1, 3022);    //剑士页签：秘银铠甲（服装）
            team.EquipBox.AddEquip(2, 3023);    //游侠页签：追风短弓（武器）
            team.EquipBox.AddEquip(3, 3024);    //术士页签：秘纹法杖（武器）
            team.EquipBox.AddEquip(5, 3029);    //刺客页签：影刃双匕（武器 供刺客专属武器商的改造/保养演示）

            //演示金币：预存一笔启动资金 供商店购买与装备商/饰品商的改造、合成、保养演示
            team.AddGold(600);
        }

        //状态配置：已全部迁移为独立SO资产（Resources/Configs/状态/ 运行时由TBConfigAssetInstaller装载；
        //Excel/Status.xlsx仅作迁移时的初始数据源 见配置管理窗口的"迁移全部演示配置"）

        //我方行动配置（技能/特殊招式/道具效果）
        //技能与招式额外配置三项升级参数（均在角色面板的技能/招式页中升级时生效）：
        //  maxLevel      最大等级（满级后不可再升级）
        //  levelBonuses  每升一级的永久属性加成（多段技能的加成逐段生效）
        //  levelRequires 各级的角色等级门槛 = new ActionLevelRequire(升到几级, 角色需达到几级)
        //                未配到的目标等级不设门槛（如107只配了2级的门槛 升到3级就只看代价）
        private static void RegisterPlayerActions(TBConfigMgr cfg)
        {
            //1001 挥砍：单体打敌方任意单位
            cfg.Register(new ActionConfig
            {
                id = 1001, name = "挥砍", tips = "对敌方单体造成5点伤害",
                category = E_ActionCategory.Skill,
                energyCost = 2, manaCost = 0, cdRounds = 1, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                maxLevel = 5,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 2) },
                //入门技：门槛宽松 每两级角色等级开一级
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 2), new ActionLevelRequire(3, 4),
                    new ActionLevelRequire(4, 6), new ActionLevelRequire(5, 8),
                },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 5)) },
            });

            //1002 猛击：重击技能
            cfg.Register(new ActionConfig
            {
                id = 1002, name = "猛击", tips = "对敌方单体造成10点伤害",
                category = E_ActionCategory.Skill,
                energyCost = 3, manaCost = 2, cdRounds = 2, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                maxLevel = 4,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 3) },
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 3), new ActionLevelRequire(3, 5), new ActionLevelRequire(4, 7),
                },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 10)) },
            });

            //1003 治疗术：治疗我方任意单体（包括自己）
            cfg.Register(new ActionConfig
            {
                id = 1003, name = "治疗术", tips = "治疗我方单体8点生命",
                category = E_ActionCategory.Skill,
                energyCost = 2, manaCost = 3, cdRounds = 1, drawWeight = 1f,
                targetType = E_TargetType.AllySingle,
                maxLevel = 5,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Heal, 3) },
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 2), new ActionLevelRequire(3, 4),
                    new ActionLevelRequire(4, 6), new ActionLevelRequire(5, 8),
                },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Heal, 8)) },
            });

            //1004 毒刃：伤害并附加中毒状态
            cfg.Register(new ActionConfig
            {
                id = 1004, name = "毒刃", tips = "造成3点伤害并使目标中毒",
                category = E_ActionCategory.Skill,
                energyCost = 2, manaCost = 1, cdRounds = 1, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                maxLevel = 4,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 2) },
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 2), new ActionLevelRequire(3, 4), new ActionLevelRequire(4, 6),
                },
                hits = new List<HitConfig>
                {
                    new HitConfig(
                        new EffectConfig(E_EffectType.Damage, 3),
                        new EffectConfig(E_EffectType.AddStatus, 0, 2001))
                },
            });

            //1005 凌迟：2段2次使用示例——释放时攻击两段（4+2），下一回合轮到自己时自动追击（3+1）
            cfg.Register(new ActionConfig
            {
                id = 1005, name = "凌迟", tips = "攻击两段，下回合自动对同一目标再攻击两段",
                category = E_ActionCategory.Skill,
                energyCost = 3, manaCost = 1, cdRounds = 2, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                repeatTimes = 2,
                //多段技能的等级加成逐段生效（1级两段4+2，2级变为6+4）自动追击的段同样享受加成
                maxLevel = 3,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 2) },
                //强力技：门槛靠后 高等级才能磨练
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 5), new ActionLevelRequire(3, 7),
                },
                hits = new List<HitConfig>
                {
                    new HitConfig(new EffectConfig(E_EffectType.Damage, 4)),
                    new HitConfig(new EffectConfig(E_EffectType.Damage, 2)),
                },
                //每次效果独立配置：第二次自动追击的两段伤害为3和1
                repeatHits = new List<List<HitConfig>>
                {
                    null,   //第一次使用 hits
                    new List<HitConfig>
                    {
                        new HitConfig(new EffectConfig(E_EffectType.Damage, 3)),
                        new HitConfig(new EffectConfig(E_EffectType.Damage, 1)),
                    },
                },
            });

            //1006 突刺：对敌方单体造成伤害
            cfg.Register(new ActionConfig
            {
                id = 1006, name = "突刺", tips = "对敌方单体造成8点伤害",
                category = E_ActionCategory.Skill,
                energyCost = 2, manaCost = 1, cdRounds = 1, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                maxLevel = 4,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 3) },
                //升级门槛示例：突刺要升到2级 角色必须先达到3级（刺客1级就会突刺 但得练到3级才能磨到二档）
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 3), new ActionLevelRequire(3, 5), new ActionLevelRequire(4, 7),
                },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 8)) },
            });

            //1007 锁链钩索：对敌方单体造成伤害
            cfg.Register(new ActionConfig
            {
                id = 1007, name = "锁链钩索", tips = "对敌方单体造成5点伤害",
                category = E_ActionCategory.Skill,
                energyCost = 2, manaCost = 2, cdRounds = 2, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                maxLevel = 3,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 2) },
                //只配2级的门槛：升到3级未配门槛 即不限角色等级（只看代价）
                levelRequires = new List<ActionLevelRequire> { new ActionLevelRequire(2, 4) },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 5)) },
            });

            //1008 破阵枪：对敌方单体造成伤害
            cfg.Register(new ActionConfig
            {
                id = 1008, name = "破阵枪", tips = "对敌方单体造成6点伤害",
                category = E_ActionCategory.Skill,
                energyCost = 3, manaCost = 2, cdRounds = 2, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                maxLevel = 4,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 2) },
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 5), new ActionLevelRequire(3, 7), new ActionLevelRequire(4, 9),
                },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 6)) },
            });

            //1301 特殊招式：横扫敌方全体
            cfg.Register(new ActionConfig
            {
                id = 1301, name = "奥义·十字斩", tips = "对敌方所有单位造成6点伤害",
                category = E_ActionCategory.Special,
                energyCost = 4, manaCost = 4, cdRounds = 3,
                targetType = E_TargetType.EnemyAll,
                maxLevel = 3,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 3) },
                //特殊招式的门槛普遍比临场技能靠后
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 6), new ActionLevelRequire(3, 8),
                },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 6)) },
            });

            //1302 特殊招式：单体高伤（与1301/1303一起作为可携带的候选 演示大厅选择携带）
            cfg.Register(new ActionConfig
            {
                id = 1302, name = "奥义·蓄力重劈", tips = "对敌方单体造成12点伤害",
                category = E_ActionCategory.Special,
                energyCost = 4, manaCost = 3, cdRounds = 3,
                targetType = E_TargetType.EnemySingle,
                maxLevel = 3,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Damage, 4) },
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 4), new ActionLevelRequire(3, 7),
                },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 12)) },
            });

            //1303 特殊招式：全体治疗（友方类行动不走命中判定）
            cfg.Register(new ActionConfig
            {
                id = 1303, name = "奥义·回春之风", tips = "治疗我方所有单位6点生命",
                category = E_ActionCategory.Special,
                energyCost = 3, manaCost = 5, cdRounds = 3,
                targetType = E_TargetType.AllyAll,
                maxLevel = 3,
                levelBonuses = new List<ActionLevelBonus> { new ActionLevelBonus(E_EffectType.Heal, 3) },
                levelRequires = new List<ActionLevelRequire>
                {
                    new ActionLevelRequire(2, 4), new ActionLevelRequire(3, 7),
                },
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Heal, 6)) },
            });

            //1304 特殊招式：临场强化示例——不造成任何伤害 只强化本回合内释放的下一个临场技能
            //（三倍伤害 + 该技能能量消耗翻倍 用掉一个技能即失效 本回合没用则下回合开始失效）
            cfg.Register(new ActionConfig
            {
                id = 1304, name = "奥义·聚气", tips = "消耗2点法力 本回合内释放的下一个技能伤害提升至3倍 但该技能的能量消耗翻倍",
                category = E_ActionCategory.Special,
                energyCost = 0, manaCost = 2, cdRounds = 1,
                targetType = E_TargetType.Self,
                //本招式无数值类效果（只给倍率强化）因此不配 maxLevel 即不可升级（角色面板中不会列出）
                hits = new List<HitConfig>
                {
                    //强化落在施放者自己身上
                    new HitConfig(new EffectConfig(E_EffectType.EmpowerNextSkill, E_EffectApplyTo.Caster)
                    {
                        damageMultiplier = 3,
                        energyCostMultiplier = 2,
                    }),
                },
            });

            //1401 道具效果：治疗药水（不限使用次数）
            cfg.Register(new ActionConfig
            {
                id = 1401, name = "饮用治疗药水", category = E_ActionCategory.Item,
                energyCost = 1, cdTimes = -1, targetType = E_TargetType.Self,
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Heal, 10)) },
            });

            //1402 道具效果：浓缩治疗药水（黑市特供消耗品的使用效果）
            cfg.Register(new ActionConfig
            {
                id = 1402, name = "饮用浓缩治疗药水", category = E_ActionCategory.Item,
                energyCost = 1, cdTimes = -1, targetType = E_TargetType.Self,
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Heal, 25)) },
            });
        }

        //敌方行动配置（敌方行动同样从统一技能池中按权重抽取）
        private static void RegisterEnemyActions(TBConfigMgr cfg)
        {
            //1501 撕咬：单体打我方任意单位（无权重加成时各单位被选中概率均等）
            cfg.Register(new ActionConfig
            {
                id = 1501, name = "撕咬", tips = "对我方单体造成4点伤害",
                category = E_ActionCategory.EnemySkill,
                cdTimes = -1, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 4)) },
            });

            //1503 龋咬毒牙：伤害并使目标中毒
            cfg.Register(new ActionConfig
            {
                id = 1503, name = "毒牙", tips = "对我方单体造成2点伤害并使其中毒",
                category = E_ActionCategory.EnemySkill,
                cdTimes = -1, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                hits = new List<HitConfig>
                {
                    new HitConfig(
                        new EffectConfig(E_EffectType.Damage, 2),
                        new EffectConfig(E_EffectType.AddStatus, 0, 2001))
                },
            });

            //1504 猛撞：对我方单体造成伤害
            cfg.Register(new ActionConfig
            {
                id = 1504, name = "猛撞", tips = "对我方单体造成5点伤害",
                category = E_ActionCategory.EnemySkill,
                cdRounds = 1, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 5)) },
            });

            //1505 乱抓：对我方单体造成伤害
            cfg.Register(new ActionConfig
            {
                id = 1505, name = "乱抓", tips = "对我方单体造成4点伤害",
                category = E_ActionCategory.EnemySkill,
                cdRounds = 1, drawWeight = 1f,
                targetType = E_TargetType.EnemySingle,
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 4)) },
            });

            //1506 咆哮踏地：敌方的纯范围技能
            //AI第一层决策的作用对象：基础权重与池内其余技能一致（平时等概率抽到），
            //一旦“残血数量”决策命中就被覆盖为高权重，变成多人残血时的一波收割
            cfg.Register(new ActionConfig
            {
                id = 1506, name = "咆哮踏地", tips = "对我方所有单位造成4点伤害（多人残血时敌方更倾向使用）",
                category = E_ActionCategory.EnemySkill,
                cdRounds = 2, drawWeight = 1f,
                targetType = E_TargetType.EnemyAll,
                hits = new List<HitConfig> { new HitConfig(new EffectConfig(E_EffectType.Damage, 4)) },
            });
        }

        //道具配置（sellPrice 为卖出基准价 实际成交价 = 基准价 × 商家收购折扣）
        private static void RegisterItems(TBConfigMgr cfg)
        {
            cfg.Register(new TBItemConfig
            {
                id = 4031, name = "治疗药水", tips = "回复10点生命",
                type = E_TBItemType.Consumable, actionId = 1401, sellPrice = 10,
            });
            //黑市特供消耗品
            cfg.Register(new TBItemConfig
            {
                id = 4032, name = "浓缩治疗药水", tips = "回复25点生命（黑市特供）",
                type = E_TBItemType.Consumable, actionId = 1402, sellPrice = 25,
            });
            //金币：通用货币 不占仓库道具格 由仓库独立计数（此配置仅供UI取名称/描述）由 TeamMgr.AddGold/SpendGold 统一收支
            cfg.Register(new TBItemConfig
            {
                id = TeamMgr.GoldItemId, name = "金币", tips = "通用货币 可在商店购买货物",
                type = E_TBItemType.Material,
            });
            //材料：在仓库中按 maxStack 配置一组一组叠加存放（满组后另起新组）
            cfg.Register(new TBItemConfig
            {
                id = 4033, name = "狼皮", tips = "常见的锻造材料",
                type = E_TBItemType.Material, maxStack = 5, sellPrice = 4,
            });
            cfg.Register(new TBItemConfig
            {
                id = 4034, name = "铁矿石", tips = "常见的锻造材料",
                type = E_TBItemType.Material, maxStack = 10, sellPrice = 5,
            });
            //黑市特供材料（稀有材料叠加上限更小 演示不同材料各自的组上限）
            cfg.Register(new TBItemConfig
            {
                id = 4035, name = "暗影结晶", tips = "稀有的锻造材料（黑市特供）",
                type = E_TBItemType.Material, maxStack = 3, sellPrice = 20,
            });
            //贵重品：任务/事件的凭据道具 叠组规则与材料相同 但不可丢弃/卖出（不配 sellPrice 商家也一律不收）
            cfg.Register(new TBItemConfig
            {
                id = 4036, name = "神秘的徽记", tips = "刻着陌生纹章的徽记 似乎与某个任务有关（贵重品 不可丢弃）",
                type = E_TBItemType.Valuable, maxStack = 5,
            });
        }

        //装备与饰品配置
        //icon（图标资源名）一律留空：Resources/Item 下暂无美术图（道具配置同做法）留空即沿用格子预制体的默认图
        //  补上图后把资源名填进配置即可生效 不需要改代码（道具与装备的图标最终落在同一个 BagItem.icon 槽位上 见 RightPanel.FillItem）
        private static void RegisterEquips(TBConfigMgr cfg)
        {
            //初始装备（开局穿上 可完全脱下存入装备箱 也可与箱内同部位互换：武器换武器 服装换服装）
            //装备没有通用机制：每个角色身上的两件装备（武器和服装）都是该角色专属（ownerUnitId 必配）
            //穿在身上的装备不能直接保养/升级改造（装备商只受理装备箱内的装备 需先脱下入箱）
            //每件装备都有自己的要求等级（角色当前等级达标才能穿戴）与总耐久
            //（演示用总耐久配得较低 便于在战斗中观察磨损导致的加成衰减）
            //剑士(1)
            cfg.Register(new EquipConfig
            {
                id = 3011, name = "铁剑", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 20, sellPrice = 20,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Stamina, 1) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3012, name = "皮甲", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Clothing,
                requireLevel = 1, maxDurability = 30, sellPrice = 20,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 10) },
            });
            //游侠(2)
            cfg.Register(new EquipConfig
            {
                id = 3013, name = "猎弓", kind = E_EquipKind.Equip, ownerUnitId = 2, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 20, sellPrice = 20,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Speed, 1) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3014, name = "轻革衣", kind = E_EquipKind.Equip, ownerUnitId = 2, part = E_EquipPart.Clothing,
                requireLevel = 1, maxDurability = 30, sellPrice = 18,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 8) },
            });
            //术士(3)
            cfg.Register(new EquipConfig
            {
                id = 3015, name = "橡木法杖", kind = E_EquipKind.Equip, ownerUnitId = 3, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 20, sellPrice = 20,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Mana, 5) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3016, name = "布法袍", kind = E_EquipKind.Equip, ownerUnitId = 3, part = E_EquipPart.Clothing,
                requireLevel = 1, maxDurability = 30, sellPrice = 16,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 6) },
            });
            //骑士(4)
            cfg.Register(new EquipConfig
            {
                id = 3017, name = "骑士长枪", kind = E_EquipKind.Equip, ownerUnitId = 4, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 25, sellPrice = 24,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Stamina, 1) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3018, name = "板甲", kind = E_EquipKind.Equip, ownerUnitId = 4, part = E_EquipPart.Clothing,
                requireLevel = 1, maxDurability = 40, sellPrice = 30,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 15) },
            });
            //刺客(5)
            cfg.Register(new EquipConfig
            {
                id = 3019, name = "淬毒双匕", kind = E_EquipKind.Equip, ownerUnitId = 5, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 18, sellPrice = 22,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Speed, 2) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3020, name = "夜行衣", kind = E_EquipKind.Equip, ownerUnitId = 5, part = E_EquipPart.Clothing,
                requireLevel = 1, maxDurability = 24, sellPrice = 16,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 6) },
            });
            //备用装备（初始存放在装备箱中 供换装演示 同样是各角色专属）
            cfg.Register(new EquipConfig
            {
                id = 3021, name = "烈焰长剑", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 25, sellPrice = 45,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Stamina, 2) },
            });
            //秘银铠甲：演示各档衰减幅度可独立配置（磨损保留80% 破损只保留20%）
            cfg.Register(new EquipConfig
            {
                id = 3022, name = "秘银铠甲", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Clothing,
                requireLevel = 1, maxDurability = 40, sellPrice = 60,
                wornBonusPercent = 80, brokenBonusPercent = 20,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 25) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3023, name = "追风短弓", kind = E_EquipKind.Equip, ownerUnitId = 2, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 25, sellPrice = 45,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Speed, 3) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3024, name = "秘纹法杖", kind = E_EquipKind.Equip, ownerUnitId = 3, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 25, sellPrice = 50,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Mana, 10) },
            });
            //影刃双匕：刺客的备用武器（供刺客专属武器商的改造/保养演示）
            cfg.Register(new EquipConfig
            {
                id = 3029, name = "影刃双匕", kind = E_EquipKind.Equip, ownerUnitId = 5, part = E_EquipPart.Weapon,
                requireLevel = 1, maxDurability = 20, sellPrice = 40,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Speed, 3) },
            });
            //装备的高等级版本（升级改造的产出 演示“同名但要求等级更高、属性也更高”的高级装备）
            cfg.Register(new EquipConfig
            {
                id = 3026, name = "烈焰长剑", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Weapon,
                level = 2, requireLevel = 3, maxDurability = 40, sellPrice = 90,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Stamina, 4) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3028, name = "秘银铠甲", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Clothing,
                level = 2, requireLevel = 3, maxDurability = 60, sellPrice = 95,
                wornBonusPercent = 80, brokenBonusPercent = 20,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 40) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3030, name = "影刃双匕", kind = E_EquipKind.Equip, ownerUnitId = 5, part = E_EquipPart.Weapon,
                level = 2, requireLevel = 4, maxDurability = 35, sellPrice = 85,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Speed, 5) },
            });
            //装备商可合成的装备（用金币加额外材料定制购买 直接放入装备箱）
            cfg.Register(new EquipConfig
            {
                id = 3027, name = "破阵重剑", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Weapon,
                requireLevel = 2, maxDurability = 30, sellPrice = 70,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Stamina, 3) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3031, name = "龙鳞战袍", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Clothing,
                requireLevel = 2, maxDurability = 45, sellPrice = 80,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 30) },
            });
            //饰品（可拆卸 不可重复穿戴 不参与耐久机制）
            cfg.Register(new EquipConfig
            {
                id = 3101, name = "疾风戒指", kind = E_EquipKind.Trinket, sellPrice = 30,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Speed, 2) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3102, name = "生命项链", kind = E_EquipKind.Trinket, sellPrice = 25,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 5) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3103, name = "鹰眼护符", kind = E_EquipKind.Trinket, sellPrice = 40,
                //洞察战场先机 速度+1（闪避已并入速度 加速度同时提升行动顺序与闪避）
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Speed, 1) },
            });
            cfg.Register(new EquipConfig
            {
                id = 3104, name = "壮胆腰带", kind = E_EquipKind.Trinket, sellPrice = 35,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Stamina, 1) },
            });
            //战利品掉落演示：副本中可拿取的饰品与角色专属装备（一件占战利品背包一格）
            cfg.Register(new EquipConfig
            {
                id = 3105, name = "守护指环", kind = E_EquipKind.Trinket, sellPrice = 45,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Life, 8) },
            });
            //狼牙细剑：要求等级3的高级战利品（等级不够时穿戴会被拦下 演示装备的等级门槛）
            cfg.Register(new EquipConfig
            {
                id = 3025, name = "狼牙细剑", kind = E_EquipKind.Equip, ownerUnitId = 1, part = E_EquipPart.Weapon,
                requireLevel = 3, maxDurability = 30, sellPrice = 70,
                bonuses = new List<EquipBonus> { new EquipBonus(E_AttributeType.Stamina, 3) },
            });
        }

        //单位配置
        private static void RegisterUnits(TBConfigMgr cfg)
        {
            //每个角色都独立配置自己的初始四维属性（stamina体力/life生命/mana法力/speed速度）：
            //  装备/饰品的加成全部叠加在初始四维之上；装备可完全脱下，脱下后角色回落到初始四维
            //我方角色：每个角色都有自己完整的专属技能招式习得表（learnActions）
            //  条目 = new ActionLearnEntry(行动ID, 习得所需等级)
            //  角色等级达到 requireLevel 时自动习得：
            //    临场技能（Skill）加入技能池参与随机抽取（可用次数由行动配置的“次数-回合”CD决定：cdTimes次/cdRounds回合）；
            //    特殊招式（Special）习得即自动携带（无携带上限 不再需要大厅换携）
            //  同一技能的额外使用次数由 PlayerUnit.AddSkillExtraTime 追加（GM工具可演示 原“多份”已并入CD次数）
            //  已习得的技能招式可在角色面板的技能/招式页中升级（见 CharacterPanel）
            //  skillDrawCount 基准抽取数=5；bagCapacity 为道具携带上限；两上限均为运行时可升级的基准值（升级能力已预留）
            //304奥义·聚气（临场强化示例）各角色1级即会 习得即自动携带；

            //每个角色都有自己的等级与经验配置：
            //  maxLevel 最大等级可独立配置；levelUpExpTable 逐级手工配置升级所需最大经验（没配的等级自动改用固定算法）；
            //  固定算法 = levelUpBaseExp * (1 + (等级-1) * levelUpExpGrowth)
            cfg.Register(new UnitConfig
            {
                id = 1, name = "剑士", camp = E_Camp.Player,
                stamina = 6, life = 40, mana = 10, speed = 7,
                //前三级手工配置升级经验（演示独立配置） 四级及之后改走固定算法
                maxLevel = 10, levelUpExpTable = new List<int> { 50, 80, 120 },
                levelUpBaseExp = 100, levelUpExpGrowth = 0.5f,
                //剑士：以正面强攻为主 挥砍可用GM工具追加使用次数 高等级解锁破阵枪与群攻奥义
                learnActions = new List<ActionLearnEntry>
                {
                    new ActionLearnEntry(1001, 1),       //挥砍
                    new ActionLearnEntry(1002, 1),       //猛击
                    new ActionLearnEntry(1005, 3),       //凌迟
                    new ActionLearnEntry(1008, 4),       //破阵枪
                    new ActionLearnEntry(1304, 1),       //奥义·聚气
                    new ActionLearnEntry(1302, 2),       //奥义·蓄力重劈
                    new ActionLearnEntry(1301, 5),       //奥义·十字斩
                },
                skillDrawCount = 5,
                initEquipIds = new List<int> { 3011, 3012 },
                bagCapacity = 4,
            });
            cfg.Register(new UnitConfig
            {
                id = 2, name = "游侠", camp = E_Camp.Player,
                stamina = 5, life = 32, mana = 12, speed = 9,
                //完全依靠固定算法增长（未手工配置升级经验表）
                maxLevel = 10, levelUpBaseExp = 90, levelUpExpGrowth = 0.5f,
                //游侠：擅长牵制与走位 1级就会钩索 后续解锁突刺与凌迟
                learnActions = new List<ActionLearnEntry>
                {
                    new ActionLearnEntry(1001, 1),       //挥砍
                    new ActionLearnEntry(1007, 1),       //锁链钩索
                    new ActionLearnEntry(1006, 2),       //突刺
                    new ActionLearnEntry(1005, 4),       //凌迟
                    new ActionLearnEntry(1304, 1),       //奥义·聚气
                    new ActionLearnEntry(1302, 3),       //奥义·蓄力重劈
                },
                skillDrawCount = 5,
                initEquipIds = new List<int> { 3013, 3014 },
                bagCapacity = 4,
            });
            cfg.Register(new UnitConfig
            {
                id = 3, name = "术士", camp = E_Camp.Player,
                stamina = 5, life = 28, mana = 20, speed = 5,
                //最大等级比其他角色低（演示最大等级逐角色可配）
                maxLevel = 8, levelUpBaseExp = 110, levelUpExpGrowth = 0.6f,
                //术士：治疗与消耗为主 治疗术可用GM工具追加使用次数 2级才会近身的挥砍
                learnActions = new List<ActionLearnEntry>
                {
                    new ActionLearnEntry(1003, 1),       //治疗术
                    new ActionLearnEntry(1004, 1),       //毒刃
                    new ActionLearnEntry(1001, 2),       //挥砍
                    new ActionLearnEntry(1005, 3),       //凌迟
                    new ActionLearnEntry(1304, 1),       //奥义·聚气
                    new ActionLearnEntry(1303, 2),       //奥义·回春之风
                    new ActionLearnEntry(1301, 4),       //奥义·十字斩
                },
                skillDrawCount = 5,
                initEquipIds = new List<int> { 3015, 3016 },
                bagCapacity = 4,
            });
            cfg.Register(new UnitConfig
            {
                id = 4, name = "骑士", camp = E_Camp.Player,
                stamina = 7, life = 48, mana = 8, speed = 4,
                maxLevel = 10, levelUpBaseExp = 120, levelUpExpGrowth = 0.5f,
                //骑士：重装正面手 2级即解锁破阵枪 群攻奥义来得比剑士早
                learnActions = new List<ActionLearnEntry>
                {
                    new ActionLearnEntry(1001, 1),       //挥砍
                    new ActionLearnEntry(1002, 1),       //猛击
                    new ActionLearnEntry(1008, 2),       //破阵枪
                    new ActionLearnEntry(1007, 3),       //锁链钩索
                    new ActionLearnEntry(1304, 1),       //奥义·聚气
                    new ActionLearnEntry(1301, 3),       //奥义·十字斩
                    new ActionLearnEntry(1302, 5),       //奥义·蓄力重劈
                },
                skillDrawCount = 5,
                initEquipIds = new List<int> { 3017, 3018 },
                bagCapacity = 4,
            });
            cfg.Register(new UnitConfig
            {
                id = 5, name = "刺客", camp = E_Camp.Player,
                stamina = 6, life = 26, mana = 8, speed = 10,
                maxLevel = 12, levelUpBaseExp = 80, levelUpExpGrowth = 0.45f,
                //刺客：毒刃可追加使用次数贴脸消耗 习得项最多（最大等级也最高）演示逐级习得
                learnActions = new List<ActionLearnEntry>
                {
                    new ActionLearnEntry(1004, 1),       //毒刃
                    new ActionLearnEntry(1006, 1),       //突刺
                    new ActionLearnEntry(1005, 2),       //凌迟
                    new ActionLearnEntry(1001, 3),       //挥砍
                    new ActionLearnEntry(1007, 4),       //锁链钩索
                    new ActionLearnEntry(1304, 1),       //奥义·聚气
                    new ActionLearnEntry(1302, 2),       //奥义·蓄力重劈
                    new ActionLearnEntry(1301, 4),       //奥义·十字斩
                },
                skillDrawCount = 5,
                initEquipIds = new List<int> { 3019, 3020 },
                bagCapacity = 4,
            });

            //敌方单位：统一技能池 池内技能均为基础权重 等概率抽取；
            //三只怪各配了不同的AI两层加权决策作示例：野狼收割残血、哥布林狡猾拼命、三首魔犬咬迟缓猎物
            cfg.Register(new UnitConfig
            {
                id = 11, name = "野狼", camp = E_Camp.Enemy,
                stamina = 0, life = 20, mana = 0, speed = 8,
                //两层加权决策（池内技能均为基础权重1 所以决策是唯一的倾向来源）：
                //  第一层“残血数量”：场上有 2 个以上我方单位血量低于 30% 时，
                //    把标签为“我方全体”（EnemyAll）的范围技能权重覆盖为 8（其余技能仍为1）使其极易被抽中
                //  第一层“同伴数量”：狼群只剩自己 1 个存活时背水一战，
                //    同样把范围技能权重覆盖为 6（与残血数量同时命中时后注册的“同伴数量”覆盖生效）
                //  第二层“残血单位”：若仍然抽中标签为“我方单体”（EnemySingle）的技能，
                //    则把生命比例最低者的选取权重覆盖为 5（其余候选等权 1）倾向于集火收人
                aiDecisions = new List<AIDecisionEntry>
                {
                    new AIDecisionEntry(E_AIDecisionType.LowHpCount, E_TargetType.EnemyAll, 8f, 0.3f, 2),
                    new AIDecisionEntry(E_AIDecisionType.AllyAliveCount, E_TargetType.EnemyAll, 6f, 0.3f, 1),
                    new AIDecisionEntry(E_AIDecisionType.LowHpUnit, E_TargetType.EnemySingle, 5f),
                },
                //敌方统一技能池（AI每回合从池中按权重抽取行动）
                enemyPool = new List<SkillPoolEntry> { new SkillPoolEntry(1501), new SkillPoolEntry(1503), new SkillPoolEntry(1504), new SkillPoolEntry(1505), new SkillPoolEntry(1506) },
                //掉落表：狼掉狼皮为主 顺带铁矿石 极低概率掉狼牙细剑（剑士专属武器）
                //每具狼尸掉1~2件（放回抽取 可能连着掉出两件同款狼皮）：狼群袭击房两只狼共产2~4件 哥布林巢穴房那只狼产1~2件
                loots = new List<UnitLootEntry>
                {
                    new UnitLootEntry(4033, weight: 6f),                 //狼皮
                    new UnitLootEntry(4034, weight: 3f),                 //铁矿石
                    new UnitLootEntry(3025, isEquip: true, weight: 1f),  //狼牙细剑
                },
                lootDropMin = 1, lootDropMax = 2,
            });
            cfg.Register(new UnitConfig
            {
                id = 12, name = "哥布林", camp = E_Camp.Enemy,
                stamina = 0, life = 15, mana = 0, speed = 6,
                //哥布林的决策示例：狡猾又怕死；
                //  第一层“自身残血”：自己血量低于 40% 时更想拼命，把“我方单体”类技能权重覆盖为 6；
                aiDecisions = new List<AIDecisionEntry>
                {
                    new AIDecisionEntry(E_AIDecisionType.SelfLowHp, E_TargetType.EnemySingle, 6f, 0.4f),
                },
                //敌方统一技能池（AI每回合从池中按权重抽取行动）
                enemyPool = new List<SkillPoolEntry> { new SkillPoolEntry(1501), new SkillPoolEntry(1503), new SkillPoolEntry(1505) },
                //掉落表：哥布林爱搜刮 掉落面比野狼杂（含治疗药水）同样每具掉1~2件
                loots = new List<UnitLootEntry>
                {
                    new UnitLootEntry(4033, weight: 3f),  //狼皮
                    new UnitLootEntry(4034, weight: 4f),  //铁矿石
                    new UnitLootEntry(4031, weight: 3f),  //治疗药水
                },
                lootDropMin = 1, lootDropMax = 2,
            });

            //多条生命机制演示：三条生命 每条生命血量不高 便于观察“打空一条 → 本回合行动取消 → 下回合满血复活”
            cfg.Register(new UnitConfig
            {
                id = 13, name = "三首魔犬", camp = E_Camp.Enemy,
                stamina = 0, life = 12, mana = 0, speed = 7,
                lifeCount = 3,
                //三首魔犬的决策示例：猎手本能
                //  第二层“迟缓单位”：抽中单体技能时专咬速度最低（闪避最差 最容易被咬中）的猎物（权重覆盖为 4）
                aiDecisions = new List<AIDecisionEntry>
                {
                    new AIDecisionEntry(E_AIDecisionType.LowSpeedUnit, E_TargetType.EnemySingle, 4f),
                },
                //敌方统一技能池（AI每回合从池中按权重抽取行动）
                enemyPool = new List<SkillPoolEntry> { new SkillPoolEntry(1501), new SkillPoolEntry(1503) },
                //掉落表：Boss掉落丰厚 一次抽2~3件（放回抽取 同一具尸体也可能掉出两件同款）
                //稀有材料暗影结晶与守护指环只在此处产出（暗影结晶是事件20012的条件 另可由事件20016让野狼也必定掉落）
                loots = new List<UnitLootEntry>
                {
                    new UnitLootEntry(4033, weight: 4f),                 //狼皮
                    new UnitLootEntry(4034, weight: 4f),                 //铁矿石
                    new UnitLootEntry(4035, weight: 2f),                 //暗影结晶
                    new UnitLootEntry(3105, isEquip: true, weight: 2f),  //守护指环
                    new UnitLootEntry(3025, isEquip: true, weight: 1f),  //狼牙细剑
                },
                lootDropMin = 2, lootDropMax = 3,
            });
        }

        //房间与副本配置
        //房间不用类型标签区分：配了什么内容就走什么流程——
        //  enemyUnitIds 非空 → 进入战斗（战利品全部配在被击败单位各自的掉落表上 见 RegisterUnits）
        //  customEventId 非0 → 广播偶遇（事件系统上报业务条件 UI展示偶遇反馈）
        //  两者都没配 → 纯场景房间 进入即完成
        //房间不再配自己的出现概率：抽取权重配在挂它的那个副本节点池条目上（见 NodeRoomEntry.weight）同一个房间挂在不同节点可以给不同的权重
        //sceneName 一律留空：演示版全程用 TBDebugView 的 OnGUI 覆盖层跑在同一个场景里 不切场景（功能区演示数据同做法）
        //  正式版按房间实际关联的场景填 且该场景需先加入 Build Settings
        //宝箱/恢复等房内交互内容不配在房间上：由关联场景里的交互物承载（点击开箱掉落、点击篝火让全员恢复状态）
        private static void RegisterRoomsAndDungeon(TBConfigMgr cfg)
        {
            //两只野狼 各掉1~2件 本房共产2~4件战利品
            cfg.Register(new RoomConfig
            {
                id = 5001, name = "狼群袭击",
                enemyUnitIds = new List<int> { 11, 11 },
            });
            //两只哥布林 + 一只野狼 各掉1~2件 本房共产3~6件战利品
            cfg.Register(new RoomConfig
            {
                id = 5002, name = "哥布林巢穴",
                enemyUnitIds = new List<int> { 12, 12, 11 },
            });
            //5003 原为"尘封的宝箱"已随宝箱房间一并移除（E_RoomType 枚举整体删除）ID不再复用
            //纯场景房间：没有敌人也不上报偶遇 进入即完成（正式版的“全员恢复”由场景里的交互物承载）
            cfg.Register(new RoomConfig
            {
                id = 5004, name = "篝火营地",
            });
            //多条生命机制演示房间：三首魔犬拥有三条生命 需要连打三次才能真正击杀（击杀后一次掉2~3件）
            //Boss 不再是独立的房间类型：它只是一个配了多条命敌人的普通战斗房
            cfg.Register(new RoomConfig
            {
                id = 5005, name = "魔犬巢窟",
                enemyUnitIds = new List<int> { 13 },
            });

            //偶遇演示：进入即上报 救出被困的商人（上报经副本暂存 通关成功才算数 见事件20008链路）
            //偶遇上报与开战可以共存：本房间没配敌人 所以上报后直接完成
            cfg.Register(new RoomConfig
            {
                id = 5006, name = "被困的商人",
                customEventId = 90201,
                //救出商人（事件20008触发）后 这个房间不再出现在抽取池里
                excludeIfEventTriggered = 20008,
            });

            //6001 幽暗森林：探索型副本的节点树演示（6个节点 每条路线都是"根 → 中层 → 叶子"共3间房间）
            //整棵树摊平存在 nodes 列表里 根节点固定为下标0 子节点用下标指向（与事件条件树同一范式）
            //树的形状就是关卡长度：房间数量不再是一个固定数值 不同分支可以长短不一
            //一个节点最多三个子节点（即路线最多三选一）池里抽不出可用房间的子节点不会出现在选项里
            //spritePath 一律留空：Resources/Interactive 下暂无地标图像 正式版给每个节点配一张地标图供场景中的地标交互物展示
            cfg.Register(new DungeonConfig
            {
                id = 6001, name = "幽暗森林",
                type = E_DungeonType.Explore,
                nodes = new List<DungeonNodeConfig>
                {
                    //下标0 根节点：进副本就直接进这里抽出的房间 不做路线选择
                    new DungeonNodeConfig("森林入口", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5001, 5f), new NodeRoomEntry(5002, 4f), new NodeRoomEntry(5004, 2f),
                    }, 1, 2, 3),
                    new DungeonNodeConfig("狼群小径", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5001, 6f), new NodeRoomEntry(5004, 2f),
                    }, 4),
                    //救出商人（事件20008触发）后 5006 被 excludeIfEventTriggered 剔除 本节点仍有5002/5004可抽 不会变成走不通的岔路
                    new DungeonNodeConfig("废弃营地", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5002, 5f), new NodeRoomEntry(5004, 3f), new NodeRoomEntry(5006, 2f),
                    }, 4, 5),
                    new DungeonNodeConfig("车辙残迹", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5006, 5f), new NodeRoomEntry(5001, 2f),
                    }, 5),
                    //叶子节点（没有子节点）：清完这里的房间即通关
                    new DungeonNodeConfig("幽暗深径", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5005, 4f), new NodeRoomEntry(5001, 3f), new NodeRoomEntry(5002, 2f),
                    }),
                    new DungeonNodeConfig("古树之心", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5005, 6f), new NodeRoomEntry(5004, 1f),
                    }),
                },
                //战利品背包的格子数是固定值 不在副本上配（材料一组占一格 消耗品/装备/饰品一件占一格 见 LootBag.Capacity）
                //经验结算：副本基础 * (1 + 通过房间数 * 0.1) * 此单位在本副本的作用次数 * 0.1
                //未通关时副本基础减半（failExpRate）并以当时的房间数与当时的作用次数计算
                baseExp = 10, roomExpRate = 0.1f, actExpRate = 0.1f, failExpRate = 0.5f,
            });

            //6002 腐沼深处：委托计数解锁的进阶副本（unlockEventId=20013 演示"通关n次开启新副本"完整链路
            //委托 30007 累计通关幽暗森林3次 → 达成触发事件20013 → 本副本出现在大厅派遣列表）
            //树比幽暗森林深一层（根 → 中层 → 中层 → 叶子 共4间房间）两个副本长短不一 正是“房间数不再固定”的体现
            cfg.Register(new DungeonConfig
            {
                id = 6002, name = "腐沼深处", unlockEventId = 20013,
                type = E_DungeonType.Explore,
                nodes = new List<DungeonNodeConfig>
                {
                    new DungeonNodeConfig("腐沼外围", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5001, 4f), new NodeRoomEntry(5002, 5f),
                    }, 3),
                    new DungeonNodeConfig("泥潭小径", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5002, 5f), new NodeRoomEntry(5004, 2f),
                    }, 3),
                    new DungeonNodeConfig("毒气洼地", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5001, 4f), new NodeRoomEntry(5005, 3f),
                    }, 3, 4),
                    new DungeonNodeConfig("沉没遗迹", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5005, 4f), new NodeRoomEntry(5002, 3f),
                    }, 5),
                    new DungeonNodeConfig("腐沼腹地", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5001, 3f), new NodeRoomEntry(5004, 2f),
                    }, 5),
                    //叶子节点：5006"被困的商人"挂进了池但权重为0 即"配在那里但抽不到"
                    //事件20013 触发后它的权重被调成2（见 ModifyDungeonNodeRoomWeight 变化）从此有 2/(6+2)=25% 概率遇到
                    //这就是“调整节点池随机占比”的演示：不往池里加新房间 而是把一个已有条目的占比从0调起来
                    new DungeonNodeConfig("沼底巢窟", new List<NodeRoomEntry>
                    {
                        new NodeRoomEntry(5005, 6f), new NodeRoomEntry(5006, 0f),
                    }),
                },
                //进阶副本：经验基础略高于幽暗森林
                baseExp = 15, roomExpRate = 0.1f, actExpRate = 0.1f, failExpRate = 0.5f,
            });
        }

        //商家配置（商店/武器商/服装商/饰品商统一形态 多实例演示）
        //商家 = 贩卖 + 升级改造 + 合成 + 保养 四项功能的复合体 逐家开启哪些功能即表现为哪种商家
        private static void RegisterVendors(TBConfigMgr cfg)
        {
            //7001 杂货铺：只开贩卖 常规消耗品/材料为主 低概率上架普通饰品
            cfg.Register(new VendorConfig
            {
                id = 7001, name = "杂货铺", tips = "出售常规的消耗品与材料 偶尔有饰品上架",
                sellEnabled = true, slotCount = 4,
                //按售价的50%收购玩家仓库/装备箱里的东西
                buyRate = 50,
                goodsPool = new List<ShopGoodsEntry>
                {
                    new ShopGoodsEntry(E_ShopGoodsType.Item, 4031, 20, 3f),      //治疗药水
                    new ShopGoodsEntry(E_ShopGoodsType.Item, 4033, 8, 3f),       //狼皮
                    new ShopGoodsEntry(E_ShopGoodsType.Item, 4034, 10, 3f),      //铁矿石
                    new ShopGoodsEntry(E_ShopGoodsType.Trinket, 3101, 60, 1f),   //疾风戒指
                    new ShopGoodsEntry(E_ShopGoodsType.Trinket, 3102, 50, 1f),   //生命项链
                },
            });
            //7002 黑市：只开贩卖 售卖特殊道具与稀有饰品 价格更高（收购也压价）
            cfg.Register(new VendorConfig
            {
                id = 7002, name = "黑市", tips = "出售别处买不到的特供货物 价格不菲",
                sellEnabled = true, slotCount = 3,
                buyRate = 30,
                goodsPool = new List<ShopGoodsEntry>
                {
                    new ShopGoodsEntry(E_ShopGoodsType.Item, 4032, 55, 3f),      //浓缩治疗药水
                    new ShopGoodsEntry(E_ShopGoodsType.Item, 4035, 40, 2f),      //暗影结晶
                    new ShopGoodsEntry(E_ShopGoodsType.Trinket, 3103, 80, 2f),   //鹰眼护符
                    new ShopGoodsEntry(E_ShopGoodsType.Trinket, 3104, 70, 1f),   //壮胆腰带
                },
            });
            //7003 获救商人的杂货摊：只开贩卖 偶遇解救链路解锁（事件20008触发后才在大厅出现 首次进店上报90202触发「商人的低语」）
            cfg.Register(new VendorConfig
            {
                id = 7003, name = "商人的杂货摊", tips = "获救商人的谢礼摊位 货不多但都实惠",
                sellEnabled = true, slotCount = 3,
                //报恩价：按售价的70%高价收购
                buyRate = 70,
                unlockEventId = 20008,
                enterCustomEventId = 90202,
                goodsPool = new List<ShopGoodsEntry>
                {
                    new ShopGoodsEntry(E_ShopGoodsType.Item, 4031, 15, 3f),      //治疗药水（比杂货铺便宜）
                    new ShopGoodsEntry(E_ShopGoodsType.Item, 4032, 45, 2f),      //浓缩治疗药水（比黑市便宜）
                    new ShopGoodsEntry(E_ShopGoodsType.Item, 4035, 30, 2f),      //暗影结晶
                    new ShopGoodsEntry(E_ShopGoodsType.Trinket, 3102, 40, 1f),   //生命项链
                },
            });
            //7011 老李的武器铺：四项功能全开 只受理武器 不限角色（卖各种各样角色的武器）
            cfg.Register(new VendorConfig
            {
                id = 7011, name = "老李的武器铺", tips = "什么角色的武器都做 兼做改造、定制与保养",
                serviceParts = new List<E_EquipPart> { E_EquipPart.Weapon },
                //serviceUnitIds 留空：不限角色
                sellEnabled = true, slotCount = 3, buyRate = 50,
                goodsPool = new List<ShopGoodsEntry>
                {
                    new ShopGoodsEntry(E_ShopGoodsType.Equip, 3025, 140, 2f),   //狼牙细剑（剑士 要求等级3）
                    new ShopGoodsEntry(E_ShopGoodsType.Equip, 3024, 110, 2f),   //秘纹法杖（术士）
                    new ShopGoodsEntry(E_ShopGoodsType.Equip, 3023, 100, 2f),   //追风短弓（游侠）
                },
                //升级改造：扣仓库材料+金币+原先的此装备 产出属性与要求等级更高的同名高级装备
                upgradeEnabled = true,
                upgrades = new List<EquipUpgradeEntry>
                {
                    new EquipUpgradeEntry
                    {
                        fromEquipId = 3021, toEquipId = 3026, goldCost = 120,   //烈焰长剑 → 高级烈焰长剑
                        materials = new List<MaterialCost> { new MaterialCost(4034, 3) },
                    },
                },
                //合成：相当于用金币加额外材料购买这件装备 直接放入装备箱
                craftEnabled = true,
                crafts = new List<CraftEntry>
                {
                    new CraftEntry
                    {
                        resultEquipId = 3027, goldCost = 100,                   //破阵重剑（剑士）
                        materials = new List<MaterialCost> { new MaterialCost(4034, 2), new MaterialCost(4033, 1) },
                    },
                },
                //保养：每次恢复总耐久的50%（恢复量可按点数或百分比配置）
                maintainEnabled = true,
                maintain = new EquipMaintainRule
                {
                    restorePercent = 50, goldCost = 30,
                    materials = new List<MaterialCost> { new MaterialCost(4034, 1) },
                },
            });
            //7012 老王的刺客武器铺：只开升级改造与保养 只受理刺客的武器（演示四项功能可单独开关）
            cfg.Register(new VendorConfig
            {
                id = 7012, name = "老王的刺客武器铺", tips = "只为刺客打造匕首 不卖成品也不接定制",
                serviceParts = new List<E_EquipPart> { E_EquipPart.Weapon },
                serviceUnitIds = new List<int> { 5 },
                sellEnabled = false, craftEnabled = false, buyRate = 40,
                upgradeEnabled = true,
                upgrades = new List<EquipUpgradeEntry>
                {
                    new EquipUpgradeEntry
                    {
                        fromEquipId = 3029, toEquipId = 3030, goldCost = 150,   //影刃双匕 → 高级影刃双匕
                        materials = new List<MaterialCost> { new MaterialCost(4035, 1), new MaterialCost(4034, 2) },
                    },
                },
                //按固定点数恢复耐久（与7011的百分比恢复形成对比）
                maintainEnabled = true,
                maintain = new EquipMaintainRule
                {
                    restoreAmount = 10, goldCost = 20,
                    materials = new List<MaterialCost> { new MaterialCost(4033, 1) },
                },
            });
            //7013 老张的服装铺：开贩卖/升级改造/合成 只受理服装（卖各种各样角色的服装 不提供保养）
            cfg.Register(new VendorConfig
            {
                id = 7013, name = "老张的服装铺", tips = "各路服装应俱全 可改造可定制 暂不提供保养",
                serviceParts = new List<E_EquipPart> { E_EquipPart.Clothing },
                sellEnabled = true, slotCount = 2, buyRate = 45,
                goodsPool = new List<ShopGoodsEntry>
                {
                    new ShopGoodsEntry(E_ShopGoodsType.Equip, 3031, 160, 2f),   //龙鳞战袍（剑士 要求等级2）
                    new ShopGoodsEntry(E_ShopGoodsType.Equip, 3022, 120, 2f),   //秘银铠甲（剑士）
                },
                upgradeEnabled = true,
                upgrades = new List<EquipUpgradeEntry>
                {
                    new EquipUpgradeEntry
                    {
                        fromEquipId = 3022, toEquipId = 3028, goldCost = 130,   //秘银铠甲 → 高级秘银铠甲
                        materials = new List<MaterialCost> { new MaterialCost(4033, 3) },
                    },
                },
                craftEnabled = true,
                crafts = new List<CraftEntry>
                {
                    new CraftEntry
                    {
                        resultEquipId = 3031, goldCost = 110,                   //龙鳞战袍（剑士）
                        materials = new List<MaterialCost> { new MaterialCost(4033, 2) },
                    },
                },
                maintainEnabled = false,
            });
            //7021 普通饰品摊：开贩卖与合成（零售常见饰品 也接普通饰品的定制）
            cfg.Register(new VendorConfig
            {
                id = 7021, name = "街边饰品摊", tips = "零售常见饰品 也接普通饰品的定制",
                sellEnabled = true, slotCount = 2, buyRate = 50,
                goodsPool = new List<ShopGoodsEntry>
                {
                    new ShopGoodsEntry(E_ShopGoodsType.Trinket, 3101, 60, 2f),  //疾风戒指
                    new ShopGoodsEntry(E_ShopGoodsType.Trinket, 3104, 70, 1f),  //壮胆腰带
                },
                craftEnabled = true,
                crafts = new List<CraftEntry>
                {
                    new CraftEntry
                    {
                        //生命项链（生命+5）：与7022花同样的金币与材料 但只能合成普通货
                        resultEquipId = 3102, goldCost = 50,
                        materials = new List<MaterialCost> { new MaterialCost(4033, 2) },
                    },
                },
            });
            //7022 高级饰品行：只开合成 不贩卖成品（用同样的材料与金币能合成属性更高的饰品）
            cfg.Register(new VendorConfig
            {
                id = 7022, name = "秘法饰品行", tips = "不卖成品 同样的材料与金币能造出更好的饰品",
                sellEnabled = false, buyRate = 60,
                craftEnabled = true,
                crafts = new List<CraftEntry>
                {
                    new CraftEntry
                    {
                        //守护指环（生命+8）：消耗与7021完全相同 产出属性更高
                        resultEquipId = 3105, goldCost = 50,
                        materials = new List<MaterialCost> { new MaterialCost(4033, 2) },
                    },
                },
            });
        }


        //任务配置（前置解锁 → 接取 → 达成目标 → 交付领取奖励 见 QuestMgr）
        //30001/30004 为主线任务链（30001在任务板上主动接取 交付30001后自动接取30004）
        //30002/30003 为支线任务链（玩家在任务板上主动接取 交付30002后解锁30003）
        //30008 演示"接取即达成"：接下的瞬间就进入已达成待交付（用于"去和某个NPC谈谈"这类叙事委托）
        private static void RegisterQuests(TBConfigMgr cfg)
        {
            //30001 主线：通关一次幽暗森林（任务板上主动接取 演示通关计数目标）
            cfg.Register(new QuestConfig
            {
                id = 30001, name = "初试身手", type = E_QuestType.Main, autoAccept = false,
                tips = "带领小队通关一次副本[幽暗森林]，向长老证明你们的实力",
                goals = new List<QuestGoal>
                {
                    new QuestGoal(E_QuestGoalType.ClearDungeon, 6001, 1),
                },
                rewardGold = 100,
                rewardItems = new List<QuestRewardItem> { new QuestRewardItem(4031, 2) },
            });

            //30002 支线：击杀野狼（主动接取 演示击杀计数目标）
            cfg.Register(new QuestConfig
            {
                id = 30002, name = "狼患", type = E_QuestType.Side,
                tips = "幽暗森林的野狼袭击了商队，猎杀3只野狼以除狼患",
                goals = new List<QuestGoal>
                {
                    new QuestGoal(E_QuestGoalType.KillEnemy, 11, 3),
                },
                rewardGold = 80, rewardExp = 20,
            });

            //30003 支线：上交狼皮（前置30002 演示收集上交目标：按仓库持有量实时统计 交付时收走）
            cfg.Register(new QuestConfig
            {
                id = 30003, name = "皮匠的委托", type = E_QuestType.Side,
                tips = "皮匠想用狼皮赶制一批护具，收集5张狼皮交给他",
                preQuestIds = new List<int> { 30002 },
                goals = new List<QuestGoal>
                {
                    new QuestGoal(E_QuestGoalType.CollectItem, 4033, 5),
                },
                rewardGold = 120,
                rewardItems = new List<QuestRewardItem> { new QuestRewardItem(4034, 3) },
                //装备奖励演示：皮匠用收走的狼皮赶制出护具回赠
                //每个ID新建一件独立实例（与剑士初始穿着的那件同配置但不同实例）存入其专属角色的装备箱页签
                rewardEquipIds = new List<int> { 3012 },
            });

            //30004 主线：任意成员练到3级（前置30001 自动接取 演示练级实时目标与多类奖励）
            cfg.Register(new QuestConfig
            {
                id = 30004, name = "崭露头角", type = E_QuestType.Main, autoAccept = true,
                tips = "在历练中成长，让团队中任意一名成员达到3级",
                preQuestIds = new List<int> { 30001 },
                goals = new List<QuestGoal>
                {
                    new QuestGoal(E_QuestGoalType.ReachLevel, 0, 3),
                },
                rewardGold = 150, rewardExp = 30,
            });

            //30005 支线：清剿哥布林（前置游戏事件20001「长老的嘱托」 演示"事件触发后解锁任务"
            //首次通关幽暗森林触发过场后 本任务才出现在任务板的可接取列表）
            cfg.Register(new QuestConfig
            {
                id = 30005, name = "长老的托付", type = E_QuestType.Side,
                tips = "长老嘱托你调查森林深处骚动的源头，先清剿盘踞在林中的哥布林",
                preEventIds = new List<int> { 20001 },
                goals = new List<QuestGoal>
                {
                    new QuestGoal(E_QuestGoalType.KillEnemy, 12, 2),
                },
                rewardGold = 100, rewardExp = 15,
            });

            //30006 支线：讨伐三首魔犬（前置游戏事件20009「商人的低语」 演示"偶遇解救→商店解锁→首次进店→解锁支线"完整链路
            //救出商人并通关 → 商店7003出现 → 首次打开商店触发剧情 → 本任务出现在任务板）
            cfg.Register(new QuestConfig
            {
                id = 30006, name = "商人的委托", type = E_QuestType.Side,
                tips = "获救的商人拜托你除掉森林深处的三首魔犬，寻回他遗落的货箱",
                preEventIds = new List<int> { 20009 },
                //双重门槛演示：除前置事件外 本任务还需被20009的"某一任务出现"变化投放后才上任务板
                requireAppear = true,
                goals = new List<QuestGoal>
                {
                    new QuestGoal(E_QuestGoalType.KillEnemy, 13, 1),
                },
                rewardGold = 150, rewardExp = 20,
                //饰品奖励演示：商人从寻回的货箱里取出一件饰品答谢
                //饰品的存放处与装备分流：走仓库饰品栏而不是某个角色的装备箱（见 QuestMgr.GrantRewards）
                rewardEquipIds = new List<int> { 3104 },
            });

            //30007 支线：巡守委托（自动接取 演示"通关n次解锁新副本"的计数环节
            //计数归任务：累计通关幽暗森林3次达成 → 触发事件20013 → 副本6002开放派遣）
            cfg.Register(new QuestConfig
            {
                id = 30007, name = "巡守委托", type = E_QuestType.Side, autoAccept = true,
                tips = "长老想确认幽暗森林是否真正安定，累计肃清3次后向他复命",
                goals = new List<QuestGoal>
                {
                    new QuestGoal(E_QuestGoalType.ClearDungeon, 6001, 3),
                },
                rewardGold = 200, rewardExp = 25,
            });

            //30008 支线：拜访长老（演示"接取即达成"目标：接下的那一刻目标就算满足 任务直接进入"已达成待交付"）
            //用于"去和某个NPC谈谈"这类叙事委托：不需要打怪也不需要收东西 玩家到承接它的NPC处点击即走交付流程
            //那段对话由交付演出40020承载（见 RegisterDialogueScripts）故不必再配一套对话判定
            //交付方由长老50201的 deliverQuests 点名：没列在那里的NPC即便被点击也不会交付本任务
            cfg.Register(new QuestConfig
            {
                id = 30008, name = "长老的口信", type = E_QuestType.Side,
                tips = "任务板上钉着一张字条：接下这桩委托，去和长老谈谈",
                goals = new List<QuestGoal>
                {
                    new QuestGoal(E_QuestGoalType.AutoCompleteOnAccept, 0, 1),
                },
                rewardGold = 50, rewardExp = 10,
            });
        }

        //功能区配置（大厅之外可进入的功能场所：功能商店/任务板与大街等特殊地点）
        //功能区把各类场所的开放判定收拢为同一个可配置对象：
        //  openByDefault=true 一开局就在地点列表里；false 则必须由事件的"开放某一功能区"变化或 unlockEventId 打开；
        //  反过来事件的"关闭某一功能区"变化能把上面三条全压住（连默认开放的也关得掉）直到再次被开放变化打开；
        //  开放/进入/退出三类上报都以功能区ID为主对象 见 FunctionalAreaMgr
        private static void RegisterFunctionalAreas(TBConfigMgr cfg)
        {
            //10001 任务板：默认开放的特殊地点（refId 留0 业务尚未接自定义配置）
            cfg.Register(new FunctionalAreaConfig
            {
                id = 10001, name = "任务板", tips = "大厅门口的木板 张贴着城里的各种委托",
                kind = E_FunctionalAreaKind.Special,
            });

            //10002 大街：默认关闭 由事件20002（交付主线30001）打开 演示"剧情推进解锁新去处"
            cfg.Register(new FunctionalAreaConfig
            {
                id = 10002, name = "大街", tips = "人来人往的主街 往后会有更多去处",
                kind = E_FunctionalAreaKind.Special, openByDefault = false,
            });

            //10003 商人的摊位：默认关闭 由事件20008（救出被困的商人）打开
            //（refId 直连商家7003：本处提供哪些功能页签全部由该商家自己的配置推导 见 VendorInstance.ShopFunctions）
            cfg.Register(new FunctionalAreaConfig
            {
                id = 10003, name = "商人的摊位", tips = "获救的商人在街角摆开了摊子",
                kind = E_FunctionalAreaKind.Shop, refId = 7003, openByDefault = false,
            });
        }

        //游戏事件配置（条件树匹配上报事实 命中后执行变化列表：推动剧情演出/改写世界状态 见 GameEventMgr）
        //过场对话统一由剧本演出（见 RegisterDialogueScripts 401xx段）：事件靠 PlayScript 变化投放剧本 不再内嵌对话行
        private static void RegisterGameEvents(TBConfigMgr cfg)
        {
            //20001 首次通关幽暗森林：长老过场（演示副本通关触发 再次通关不重播）
            //"仅首次"不需要专门的上报类型：DungeonCleared 每次通关都上报累计 门槛count=1（默认）即"发生过就满足"，
            //再配 once=true（默认）触发过一次就不再触发 于是第二次通关不会重播
            //投放剧本40021 走富演出剧本（立绘/高亮/特效 见 RegisterDialogueScripts）
            cfg.Register(new GameEventConfig
            {
                id = 20001, name = "长老的嘱托",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.DungeonCleared, 6001),
                },
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40021),
                },
            });

            //20002 交付主线30001后：新的征程（演示任务交付触发 紧接主线自动续接的节奏 对话见剧本40001）
            cfg.Register(new GameEventConfig
            {
                id = 20002, name = "新的征程",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.QuestDelivered, 30001),
                },
                //一条事件可投下多条变化：演出 + 发一笔资金入库 + 开放大街功能区
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40001),
                    new EventChangeConfig(E_EventChangeType.StoreInGold, 0, value: 300),
                    new EventChangeConfig(E_EventChangeType.OpenFunctionalArea, 10002),
                },
            });

            //20008 获救的商人：偶遇房间"被困的商人"救出（Custom 90201 经副本暂存 通关成功才触发）
            //触发后商人入驻大厅 商店7003出现（解锁判定见 TBDebugView.DrawShops 的 IsTriggered(20008)）
            cfg.Register(new GameEventConfig
            {
                id = 20008, name = "获救的商人",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.Custom, 90201),
                },
                //变化：演出答谢 + 开放商人的摊位功能区10003 + 该摊位开贩卖并上架一件不在配置货池里的暗影结晶
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40024),
                    new EventChangeConfig(E_EventChangeType.OpenFunctionalArea, 10003),
                    new EventChangeConfig(E_EventChangeType.VendorEnableService, 7003, (int)E_VendorService.Sell),
                    new EventChangeConfig(E_EventChangeType.VendorAddGoods, 7003, (int)E_ShopGoodsType.Item, 4035, 260),
                },
            });

            //20009 商人的低语：首次打开商店7003时触发（Custom 90202 由商店页签交互上报）
            //触发后解锁支线30006「商人的委托」（preEventIds 见 RegisterQuests）
            cfg.Register(new GameEventConfig
            {
                id = 20009, name = "商人的低语",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.Custom, 90202),
                },
                //变化：演出 + 支线30006出现在任务板上（任务配了 requireAppear 未出现前不上板）
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40005),
                    new EventChangeConfig(E_EventChangeType.QuestAppear, 30006),
                },
            });

            //20011 看完「获救的商人」答谢后：长老闻讯（演示 EventPlayed 剧情连锁 播完上一段紧跟着播这一段）
            cfg.Register(new GameEventConfig
            {
                id = 20011, name = "长老的赞许",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.EventPlayed, 20008),
                },
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 4004),
                },
            });

            //20012 首次拿到暗影结晶：铁匠捎话（演示 ObtainItem 获得道具触发 购买/带出/任务奖励入仓库都算 once只在首次入手触发）
            cfg.Register(new GameEventConfig
            {
                id = 20012, name = "铁匠的口信",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.ObtainItem, 4035),
                },
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40023),
                },
            });

            //20013 达成巡守委托30007：试炼开放（演示QuestCompleted归档解锁副本6002 达成即开放 不必交付
            //想改成"交回委托才开放"只需把条件叶子的上报类型换成QuestDelivered 一字之差纯配置决定）
            cfg.Register(new GameEventConfig
            {
                id = 20013, name = "腐沼的试炼",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.QuestCompleted, 30007),
                },
                //变化：演出 + 直接开放副本6002 + 把该副本叶子节点"沼底巢窟"（下标5）里5006的抽取权重从0调成2
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40006),
                    new EventChangeConfig(E_EventChangeType.OpenDungeon, 6002),
                    new EventChangeConfig(E_EventChangeType.ModifyDungeonNodeRoomWeight, 6002, 5, 5006, 2),
                },
            });

            //20014 深夜来客：纯剧本事件（演示 PlayScript 变化投放带选项分支的剧本 分支结果记入世界状态）
            //触发条件为业务上报 Custom 90203（正式项目中可挂在"大厅夜间敲门"之类的交互节点上
            //开发期直接用GM面板的「Custom条件ID上报」填90203 或在事件列表里点「触发」）
            cfg.Register(new GameEventConfig
            {
                id = 20014, name = "深夜来客",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.Custom, 90203),
                },
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40022),
                },
            });

            //20015 旅人的去向：拒绝深夜来客后触发（演示对话选项上报的事实同样能连锁出新过场
            //选项里的 reportCustomId=90204 走 GameEventMgr.Notify(Custom,90204) 上报 命中本事件后排在20014之后播）
            cfg.Register(new GameEventConfig
            {
                id = 20015, name = "旅人的去向",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.Custom, 90204),
                },
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40007),
                },
            });

            //20016 猎人的声名：演示"多条件任其一满足"（AnyOf）+ 计数类叶子
            //条件树：根=AnyOf{ 叶子[击败野狼累计5只], 叶子[击败哥布林7只] }（摊平存储 根固定为下标0 子节点指向下标1、2）
            //两路任一达成即可；计数类条件必须 once=true（默认）否则达标后每杀一只都会重复触发
            cfg.Register(new GameEventConfig
            {
                id = 20016, name = "猎人的声名",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_EventConditionNodeType.AnyOf, 1, 2),
                    new EventConditionNode(E_GameEventTriggerType.EnemyDefeated, 11, 0, 5),
                    new EventConditionNode(E_GameEventTriggerType.EnemyDefeated, 12, 0, 7),
                },
                //变化：野狼从此会掉暗影结晶 + 永久提升剑士的生命（基础属性永久修正 本事件无演出）
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.AddUnitLoot, 11, 4035),
                    new EventChangeConfig(E_EventChangeType.ModifyUnitBaseAttribute, 1, (int)E_AttributeType.Life, value: 5),
                },
            });

            //20018 狼群的嚎叫：即时演出演示（进入战斗房间5001当帧就演 不等回大厅）
            //RoomEntered 在副本内立即上报（不像偶遇房间的 customEventId 要暂存到通关才算）故本事件在房间里就触发；
            //投放的剧本40008配 timing=Immediate 于是当场弹出演出面板（演出期间战斗界面被临时关闭 演完原样恢复）；
            //对比：此前各事件投放的剧本均为默认的大厅演出 副本里触发了也要等回大厅才演
            cfg.Register(new GameEventConfig
            {
                id = 20018, name = "狼群的嚎叫",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.RoomEntered, 5001),
                },
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.PlayScript, 40008),
                },
            });

            //20019 皮匠的回礼：演示两条"只记账"的新变化——给某一交互物一次性投放剧本 + 关掉某单位的某件掉落
            //触发条件为交付皮匠的委托30003（本事件不配 PlayScript 故自身没有演出 两条变化都是静默记账 由下游系统按需自取）
            cfg.Register(new GameEventConfig
            {
                id = 20019, name = "皮匠的回礼",
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_GameEventTriggerType.QuestDelivered, 30003),
                },
                changes = new List<EventChangeConfig>
                {
                    //给「获救的商人」(交互物50203)挂一本一次性剧本40024：挂着不动 玩家下次点击它时才入队 入队即被取走（此后不再投）
                    //点击时先入队这条投放的 再由NPC入队它自己配的4035 于是40024先播、40024随后播（待播队列先入先播）
                    //注意：这条剧本的播放时机由玩家点击决定 不参与 EventPlayed 连锁（见 InteractiveObj.ConsumePendingScript）
                    new EventChangeConfig(E_EventChangeType.InteractiveObjPlayScript, 50203, 40024),
                    //关掉野狼掉落的两件东西 正好演示屏蔽的两条路径：
                    //  4035暗影结晶是20016用 AddUnitLoot 追加的必定掉落——本条把它一并跳过（两条变化互为可逆 以最后一次写下的为准）
                    //  4034铁矿石在野狼自己的配置掉落表里——条目还在 只是权重按0处理（抽不到 与“把权重调成0”同一语义 哥布林仍会掉）
                    new EventChangeConfig(E_EventChangeType.RemoveUnitLoot, 11, 4035),
                    new EventChangeConfig(E_EventChangeType.RemoveUnitLoot, 11, 4034),
                },
            });

            //20020 古法合成：演示"可反复触发的事件 + 用取消上报把它的门槛重新变成未满足"（配合交互物50601~50603）
            //条件是三份自定义事实凑齐：90301月光草/90302蛇纹石由两处采集点上报 90303"启动了合成台"由合成台自己上报；
            //⚠️ once 必须显式配 false（默认true）：本事件就是要被反复触发的 每凑齐一轮合成一次；
            //  合成台点击时把这三份事实一并清零（见50603的 cancelReports）于是下一轮能重新凑；
            //  取消上报只扣事实计数——不重算条件树（降低计数不可能新满足条件）也不撤销已触发标记（见 GameEventMgr.CancelNotify）
            //  对本事件没有副作用：once=false 时 triggeredIds 里有没有它都不影响下一次触发
            cfg.Register(new GameEventConfig
            {
                id = 20020, name = "古法合成", once = false,
                conditions = new List<EventConditionNode>
                {
                    new EventConditionNode(E_EventConditionNodeType.AllOf, 1, 2, 3),
                    new EventConditionNode(E_GameEventTriggerType.Custom, 90301),
                    new EventConditionNode(E_GameEventTriggerType.Custom, 90302),
                    new EventConditionNode(E_GameEventTriggerType.Custom, 90303),
                },
                //变化：产出一件暗影结晶（合成产物入仓库）本事件不配 PlayScript 故没有演出 只静默入库
                changes = new List<EventChangeConfig>
                {
                    new EventChangeConfig(E_EventChangeType.StoreInItem, 4035, 0, 0, 1),
                },
            });
        }

        //对话剧本配置（视觉小说式过场演出的脚本 由事件的 PlayScript 变化投放 见 DialoguePanel）
        //过场对话统一由剧本承载：400xx段为富演出剧本（立绘/背景/特效） 401xx段为各事件的纯对话剧本（原 dialogLines 逐句内容迁入）
        //402xx段为任务栏的任务描述剧本（全景式 无说话者 不由事件投放 而是由任务栏交互物直接演出 见 RegisterInteractiveObjs）
        //两种不走 PlayScript 的投放方式也在401xx/402xx段里演示：40009由"为某一交互物投放一条剧本"变化挂到NPC身上等玩家去点（一次性）
        //40010/40011与40022一并构成对话NPC的常规对话候选（每次点击随机抽一本 见 InteractiveObjConfig.scriptIds）
        //演示用立绘/背景一律引用 Assets/Resources 下实际存在的图
        //（大厅剧情40021/40022 沿用 Icon/1、Icon/2、Icon/6 占位）；
        //bgm/sfx 留空（音频包无演示资源 空字段直接跳过 不调 MusicMgr）
        private static void RegisterDialogueScripts(TBConfigMgr cfg)
        {
            //40021 长老的嘱托（事件20001）：多节点 + 左右双立绘对位 + 说话者高亮切换 + 进出场动画 + 震屏/闪白
            cfg.Register(new DialogueScriptConfig
            {
                id = 40021, name = "长老的嘱托",
                nodes = new List<DialogueNodeConfig>
                {
                    //0 旁白起幕：只切背景不放立绘（speakerName为空 姓名框自动隐藏）
                    new DialogueNodeConfig
                    {
                        text = "夜色沉沉，公会大厅的炉火还没熄。",
                        background = "Icon/6",
                    },
                    //1 长老从左侧滑入 并高亮左位
                    new DialogueNodeConfig
                    {
                        speakerName = "长老", speakerSlot = E_DialogueSlot.Left,
                        text = "你们回来了，幽暗森林的阴霾……竟真的被驱散了。",
                        portraitOps = new List<DialoguePortraitOp>
                        {
                            new DialoguePortraitOp { slot = E_DialogueSlot.Left, sprite = "Icon/1", anim = E_DialoguePortraitAnim.SlideIn },
                        },
                    },
                    //2 震屏强调"森林深处的骚动"（特效不阻断推进）
                    new DialogueNodeConfig
                    {
                        speakerName = "长老", speakerSlot = E_DialogueSlot.Left,
                        text = "但这只是开始，森林深处的骚动源头还未查明。",
                        screenEffect = E_DialogueScreenEffect.Shake, effectDuration = 0.5f,
                    },
                    //3 皮匠从右侧淡入 高亮切到右位（左侧长老自动压暗）
                    new DialogueNodeConfig
                    {
                        speakerName = "皮匠", speakerSlot = E_DialogueSlot.Right,
                        text = "长老说的没错，森林边缘这几天的兽群，比往年躁动得多。",
                        portraitOps = new List<DialoguePortraitOp>
                        {
                            new DialoguePortraitOp { slot = E_DialogueSlot.Right, sprite = "Icon/2", anim = E_DialoguePortraitAnim.FadeIn },
                        },
                    },
                    //4 高亮切回左位 闪白强调嘱托
                    new DialogueNodeConfig
                    {
                        speakerName = "长老", speakerSlot = E_DialogueSlot.Left,
                        text = "去找皮匠谈谈吧，他常年在森林边缘走动，或许知道些什么。",
                        screenEffect = E_DialogueScreenEffect.FlashWhite, effectDuration = 0.35f,
                    },
                    //5 皮匠淡出收幕（旁白句 不高亮任何位）
                    new DialogueNodeConfig
                    {
                        text = "皮匠拎起工具箱，先一步出了门。",
                        portraitOps = new List<DialoguePortraitOp>
                        {
                            new DialoguePortraitOp { slot = E_DialogueSlot.Right, sprite = "Icon/2", anim = E_DialoguePortraitAnim.FadeOut },
                        },
                    },
                }
            });

            //40022 深夜来客（事件20014）：演示选项分支——一个内部跳转（jumpToNode）、一个上报事实（reportCustomId）
            cfg.Register(new DialogueScriptConfig
            {
                id = 40022, name = "深夜来客",
                nodes = new List<DialogueNodeConfig>
                {
                    //0 旁白起幕
                    new DialogueNodeConfig
                    {
                        text = "夜里，一位裹着斗篷的旅人叩响了公会的大门。",
                        background = "Icon/6",
                    },
                    //1 分支节点：正文显示完毕后弹出两个选项 阻断推进（玩家不选就不往下走）
                    new DialogueNodeConfig
                    {
                        speakerName = "神秘旅人", speakerSlot = E_DialogueSlot.Center,
                        text = "我在腐沼边上见过不该存在的东西……你们，愿意听吗？",
                        portraitOps = new List<DialoguePortraitOp>
                        {
                            new DialoguePortraitOp { slot = E_DialogueSlot.Center, sprite = "Icon/2", anim = E_DialoguePortraitAnim.FadeIn },
                        },
                        choices = new List<DialogueChoiceConfig>
                        {
                            //内部跳转：进入追问支线（节点2、3）后自然流到收幕节点4
                            new DialogueChoiceConfig { text = "追问那究竟是什么", jumpToNode = 2 },
                            //上报事实：Notify(Custom,90204) 命中事件20015 排在本事件之后播 剧本本身直接跳到收幕
                            new DialogueChoiceConfig { text = "婉拒他的请求", jumpToNode = 4, reportCustomId = 90204 },
                        },
                    },
                    //2 追问支线：抖动立绘 + 闪白
                    new DialogueNodeConfig
                    {
                        speakerName = "神秘旅人", speakerSlot = E_DialogueSlot.Center,
                        text = "三个脑袋的魔犬，趴在沼气里睡觉——它睡着的时候，整片沼泽都在发抖。",
                        screenEffect = E_DialogueScreenEffect.FlashWhite, effectDuration = 0.3f,
                        portraitOps = new List<DialoguePortraitOp>
                        {
                            new DialoguePortraitOp { slot = E_DialogueSlot.Center, sprite = "Icon/2", anim = E_DialoguePortraitAnim.Shake },
                        },
                    },
                    //3 队长从左侧滑入接话 高亮切到左位
                    new DialogueNodeConfig
                    {
                        speakerName = "队长", speakerSlot = E_DialogueSlot.Left,
                        text = "情报我们记下了。等装备齐整，自会去看个明白。",
                        portraitOps = new List<DialoguePortraitOp>
                        {
                            new DialoguePortraitOp { slot = E_DialogueSlot.Left, sprite = "Icon/1", anim = E_DialoguePortraitAnim.SlideIn },
                        },
                    },
                    //4 收幕（两条分支的共同终点：旅人淡出）
                    new DialogueNodeConfig
                    {
                        text = "旅人的身影很快消失在夜色里。",
                        portraitOps = new List<DialoguePortraitOp>
                        {
                            new DialoguePortraitOp { slot = E_DialogueSlot.Center, sprite = "Icon/2", anim = E_DialoguePortraitAnim.FadeOut },
                        },
                    },
                }
            });

            //40001 新的征程（事件20002）：纯对话剧本（无立绘/背景 说话者进 speakerName 走对话式演出）
            //401xx段剧本即原 dialogLines 逐句内容的迁入形态 新增过场对话直接照这个模板配
            cfg.Register(new DialogueScriptConfig
            {
                id = 40001, name = "新的征程",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "队长", text = "初战告捷！大家把状态养好。" },
                    new DialogueNodeConfig { speakerName = "队长", text = "接下来的路只会更难走，都去把自己练强些再出发。" },
                }
            });

            //40002 剑士的凯旋：纯对话剧本（原投放它的成员首通演示事件已随该上报类型一并移除 剧本暂留备用 当前无引用）
            cfg.Register(new DialogueScriptConfig
            {
                id = 40002, name = "剑士的凯旋",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "剑士", text = "这座森林……我曾在这里败走。" },
                    new DialogueNodeConfig { speakerName = "剑士", text = "如今总算亲手跨过去了，心里的疙瘩解开了。" },
                }
            });

            //40003 冒险者的见闻：纯对话剧本（原投放它的成员首通演示事件已随该上报类型一并移除 剧本暂留备用 当前无引用）
            cfg.Register(new DialogueScriptConfig
            {
                id = 40003, name = "冒险者的见闻",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "记录员", text = "又一位冒险者走出了幽暗森林，见闻已记入公会档案。" },
                }
            });

            //40024 获救的商人（事件20008）：纯对话剧本
            cfg.Register(new DialogueScriptConfig
            {
                id = 40024, name = "获救的商人",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "商人", text = "呼……多亏各位相救，我还以为要交代在那片森林里了。" },
                    new DialogueNodeConfig { speakerName = "商人", text = "我在大厅支了个摊位，往后你们买东西一律算便宜些！" },
                }
            });

            //40005 商人的低语（事件20009）：纯对话剧本
            cfg.Register(new DialogueScriptConfig
            {
                id = 40005, name = "商人的低语",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "商人", text = "客人，靠近些说话……我被困时瞥见森林深处有条三个脑袋的魔犬。" },
                    new DialogueNodeConfig { speakerName = "商人", text = "我的货箱还落在它的巢窟附近，若你敢去除掉它，报酬绝不含糊。" },
                }
            });

            //4004 长老的赞许（事件20011）：纯对话剧本
            cfg.Register(new DialogueScriptConfig
            {
                id = 4004, name = "长老的赞许",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "长老", text = "听说你们在森林里救了位商人？做得好。" },
                    new DialogueNodeConfig { speakerName = "长老", text = "公会的名声，就是靠这样一件件小事攒起来的。" },
                }
            });

            //40023 铁匠的口信（事件20012）：纯对话剧本
            cfg.Register(new DialogueScriptConfig
            {
                id = 40023, name = "铁匠的口信",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "铁匠", text = "你手里那块暗影结晶……好东西啊，整个镇上没几个人见过实物。" },
                    new DialogueNodeConfig { speakerName = "铁匠", text = "要是攒够了，随时来找我，给你打件称手的家伙。" },
                }
            });

            //40006 腐沼的试炼（事件20013）：纯对话剧本
            cfg.Register(new DialogueScriptConfig
            {
                id = 40006, name = "腐沼的试炼",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "长老", text = "三次肃清，幽暗森林算是真正安定了。" },
                    new DialogueNodeConfig { speakerName = "长老", text = "那么，是时候了——森林尽头的腐沼深处，才是骚动真正的源头。" },
                    new DialogueNodeConfig { speakerName = "长老", text = "我已吩咐守卫放行，随时可以派遣队伍进入腐沼。" },
                }
            });

            //40007 旅人的去向（事件20015）：纯对话剧本
            cfg.Register(new DialogueScriptConfig
            {
                id = 40007, name = "旅人的去向",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "记录员", text = "那位旅人连夜出了镇子，往腐沼的方向去了。" },
                    new DialogueNodeConfig { speakerName = "记录员", text = "他留下的话我记在档案里了，你们哪天想起来，随时可以来翻。" },
                }
            });

            //40008 狼群的嚎叫（事件20018）：即时演出演示——配 timing=Immediate 进房间当帧就演 不等回大厅
            //副本中开演时战斗界面被临时关闭（见 DialogueMgr.HideBattlePanel）演完原样恢复 战斗现场不受影响
            cfg.Register(new DialogueScriptConfig
            {
                id = 40008, name = "狼群的嚎叫",
                timing = E_ScriptPlayTiming.Immediate,
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { text = "草丛深处传来一声低嚎，队伍停下了脚步。" },
                    new DialogueNodeConfig { speakerName = "剑士", text = "来了——散开，别被包进去！" },
                }
            });

            //40009 商人的谢礼（事件20019投放给交互物50203「获救的商人」的一次性剧本）：
            //演示"事件给某一交互物投放一条剧本"——不由 PlayScript 直接入队 而是挂在那个交互物上等玩家去点
            //点击时它先入队、NPC自己配的4035随后入队 故两本连着播且40009在前；投过一次就被取走 之后点商人只演40004
            cfg.Register(new DialogueScriptConfig
            {
                id = 40009, name = "商人的谢礼",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "商人", text = "皮匠那批护具已经发下去了，守夜的民兵让我捎句话谢你们。" },
                    new DialogueNodeConfig { speakerName = "商人", text = "这点心意收下。往后我摊子上的货，先给你们留着。" },
                }
            });

            //40010/40011 旅人的闲谈（对话NPC50202「神秘旅人」的常规对话候选）：
            //演示"多本剧本里随机抽一本"——NPC配了 scriptIds 候选列表后 每次点击从中随机抽一条入队（抽中哪条即演哪条）
            //与它原有的4032一并构成三条候选；同一本已在待播队列里时本次投放被去重跳过 故连点不会排出一串重复演出
            cfg.Register(new DialogueScriptConfig
            {
                id = 40010, name = "旅人的闲谈·商路",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "神秘旅人", text = "南边的商路又断了半个月，说是狼群下了山。" },
                    new DialogueNodeConfig { speakerName = "神秘旅人", text = "你们若真把狼患除了，这条路上的货价能翻一倍。" },
                }
            });
            cfg.Register(new DialogueScriptConfig
            {
                id = 40011, name = "旅人的闲谈·旧事",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { speakerName = "神秘旅人", text = "二十年前这镇子还没有公会，只有一间漏风的驿站。" },
                    new DialogueNodeConfig { speakerName = "神秘旅人", text = "我在柜台后面听过不少故事，你们的故事，往后也会有人听。" },
                }
            });

            //40014 狼患（任务30002的任务描述剧本）：全景式——节点里不配说话者 面板自动走 fullMap 分支
            //任务描述剧本不需要配任何选项：接取/上一页/下一页三个选项由任务栏交互物注入（见 QuestBoardInteractiveObj.BuildChoices）
            cfg.Register(new DialogueScriptConfig
            {
                id = 40014, name = "委托：狼患",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { text = "—— 狼患 ——", background = "Icon/6" },
                    new DialogueNodeConfig { text = "幽暗森林的野狼近日袭了商队，护卫死伤惨重，商路断了半个月。" },
                    new DialogueNodeConfig { text = "委托：猎杀 3 只野狼，为商路除去狼患。" },
                    new DialogueNodeConfig { text = "报酬：80 金币，全队 20 点经验。" },
                }
            });

            //40015 皮匠的委托（任务30003）：前置任务是30002 未接下30002时点"接取任务"只会得到不可接取的提示
            //（可接取判定全在 QuestMgr.Accept 里 交互物与剧本两边都不再做一套）
            cfg.Register(new DialogueScriptConfig
            {
                id = 40015, name = "委托：皮匠的委托",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { text = "—— 皮匠的委托 ——" },
                    new DialogueNodeConfig { text = "兽群躁动，皮匠想赶制一批护具发给守夜的民兵，缺的正是上好的狼皮。" },
                    new DialogueNodeConfig { text = "委托：收集 5 张狼皮交给他（交付时从仓库收走）。" },
                    new DialogueNodeConfig { text = "报酬：120 金币、铁矿石 ×3，另有一件皮甲相赠。" },
                    new DialogueNodeConfig { text = "（需先接下「狼患」）" },
                }
            });

            //40016 长老的托付（任务30005）：前置游戏事件是20001（首次通关幽暗森林）未触发时同样接不下来
            cfg.Register(new DialogueScriptConfig
            {
                id = 40016, name = "委托：长老的托付",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { text = "—— 长老的托付 ——" },
                    new DialogueNodeConfig { text = "长老把调查森林深处骚动源头的差事交了下来，但要动身得先扫清路上的麻烦。" },
                    new DialogueNodeConfig { text = "委托：清剥盘踞在林中的 2 只哥布林。" },
                    new DialogueNodeConfig { text = "报酬：100 金币，全队 15 点经验。" },
                    new DialogueNodeConfig { text = "（需先见过长老，即首次通关幽暗森林）" },
                }
            });

            //40017 交付演出：长老的托付（任务30005达成后到长老处交付时演出）
            //交付演出是纯对话（不配选项）：交付本身由 DialogueNpcInteractiveObj 直接完成 演出只是随行的剧情
            cfg.Register(new DialogueScriptConfig
            {
                id = 40017, name = "交付：长老的托付",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { text = "长老：林中的哥布林清干净了？干得好。" },
                    new DialogueNodeConfig { text = "长老：这是你应得的报酬，接下来的调查就托付给你了。" },
                }
            });

            //40018 交付演出：狼患（任务30002达成后到长老处交付时演出 与40017一并入队时按交付顺序排在后面）
            cfg.Register(new DialogueScriptConfig
            {
                id = 40018, name = "交付：狼患",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { text = "长老：商路的狼患也除掉了？不愧是你们。" },
                    new DialogueNodeConfig { text = "长老：赏金已经备好，收下吧。" },
                }
            });

            //40019 长老的口信（任务30008的任务描述剧本）：配"接取即达成"型任务的委托文案
            //这类任务没有要打的怪、要收的东西——接下的那一刻目标就算满足 玩家到承接它的NPC处点击即走交付流程
            cfg.Register(new DialogueScriptConfig
            {
                id = 40019, name = "委托：长老的口信",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { text = "—— 长老的口信 ——" },
                    new DialogueNodeConfig { text = "板上钉着一张字条，落款是长老：有事相商，接下这桩委托便来找我。" },
                    new DialogueNodeConfig { text = "委托：去和长老谈谈（接下即算达成，到他那里点击即可交付）。" },
                    new DialogueNodeConfig { text = "报酬：50 金币，全队 10 点经验。" },
                }
            });

            //40020 交付演出：长老的口信（任务30008）：接取即达成的任务 玩家点长老时走的就是这段交付演出
            //"和NPC对话"的剧情全在这里承载 故任务目标本身不需要任何对话判定（见 E_QuestGoalType.AutoCompleteOnAccept）
            cfg.Register(new DialogueScriptConfig
            {
                id = 40020, name = "交付：长老的口信",
                nodes = new List<DialogueNodeConfig>
                {
                    new DialogueNodeConfig { text = "长老：你来了。字条上的事不必声张——腐沼那边的骚动，比想象中来得更早。" },
                    new DialogueNodeConfig { text = "长老：先拿着这些。往后有了消息，我第一个告诉你。" },
                }
            });
        }

        //场景交互物配置（场景里一切可点击的对象 挂哪个交互物组件完全由 type 决定 见 InteractiveObjFactory）
        //ID 按类型分段：5001~50099 区域 / 50101~50199 可拾取 / 50201~50299 对话NPC / 50301~50399 任务栏 / 50401~50499 单位
        //              50501~50599 传送门 / 50601~50699 事件上报物
        //consumeOnInteract（交互完是否消失）默认false：一次性对象（拾取物/宝箱）必须显式配true才会被收走
        //  区域/NPC/任务栏/路标/恢复点/采集点/合成台保持false 玩家可反复交互（恢复点另有用完即锁定交互的机制兜底 见 InteractiveObjMgr.UseGroupEffect）
        //  传送门两种都用得上：双向门配false（可反复进出）单向门配true（穿过去就消失 见50503）
        //连点防护不需要配置：基类给每个交互物加了固定的点击冷却 同一本剧本已在待播队列时也不会重复入队（见 InteractiveObj / GameEventMgr.EnqueueScript）
        //⚠️ 演示数据一律不填 imagePath 与 prefabPath：
        //  Resources/Interactive 下暂无图像、交互物预制体也已撤下（后续会补上带动画与表现效果的新预制体）；
        //  prefabPath 留空即“不支持动态创建”——由场景预先摆放对象、在其交互物组件上填 configId 即可（见 InteractiveObj.configId）；
        //  将来补上预制体后只需把路径填回配置 不需要改任何代码（外观与动画全部由预制体自己承担）
        private static void RegisterInteractiveObjs(TBConfigMgr cfg)
        {
            //10001 公会大厅：区域交互物——点击后 LeftPanel 切到“区域模式” 只列出这里逐条配好的地区
            //副本与功能区混排 由 AreaLocationEntry.kind 决定 refId 指向哪张配置表（两者共用 LocationItem 预制体展示）
            cfg.Register(new InteractiveObjConfig
            {
                id = 5001, title = "公会大厅", hoverTips = "查看大厅里可前往的地点",
                type = E_InteractiveObjType.Area,
                locations = new List<AreaLocationEntry>
                {
                    new AreaLocationEntry(E_AreaLocationKind.Dungeon, 6001),
                    new AreaLocationEntry(E_AreaLocationKind.FunctionalArea, 10001),
                },
            });

            //10002 森林边境：第二个区域 演示条目的 name/intro 覆盖所指向配置自己的名称与 tips
            //（20024腐沼深处由事件20013开放 10003商人的摊位由事件20008开放 未开放时条目上会带标注）
            cfg.Register(new InteractiveObjConfig
            {
                id = 5002, title = "森林边境", hoverTips = "城郊往林子里去的路口",
                type = E_InteractiveObjType.Area,
                locations = new List<AreaLocationEntry>
                {
                    new AreaLocationEntry(E_AreaLocationKind.Dungeon, 6001, "林子外围", "野狼出没的地方"),
                    new AreaLocationEntry(E_AreaLocationKind.Dungeon, 6002),
                    new AreaLocationEntry(E_AreaLocationKind.FunctionalArea, 10003),
                },
            });

            //10101 遗落的药囊：完全免费 + 切场景自动回收（玩家过场忘了拿 离开场景前自动收入仓库）
            //自动回收只认完全免费的拾取物：只要配了金币或材料花费就不会被自动收走（见 InteractiveObjMgr.OnSceneLeaving）
            //下面五条拾取物一律显式配 consumeOnInteract=true：拾取物是一次性对象 收进包里就该从场景里消失
            //（若配成false 同一件会被反复收取——刷物品的口子 只有刻意要做"可反复取用的补给点"时才这么配）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50101, title = "遗落的药囊", hoverTips = "有人落在这里的药水",
                type = E_InteractiveObjType.Pickup,
                consumeOnInteract = true,
                pickupId = 4031, pickupCount = 2, pickupTarget = E_PickupTarget.Warehouse,
                autoCollectOnLeave = true,
            });

            //10102 上锁的货箱：花费金币才能拾取（金币不足时只给提示 不产生任何消耗 也不消失——失败路径一律不收走对象）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50102, title = "上锁的货箱", priceText = "30金币", hoverTips = "撕开它要花点钱",
                type = E_InteractiveObjType.Pickup,
                consumeOnInteract = true,
                pickupId = 4032, pickupCount = 1, pickupTarget = E_PickupTarget.Warehouse,
                costGold = 30,
            });

            //10103 皮匠的工具箱：花费材料才能拾取（材料逐条查仓库持有量 全部够才允许拾取）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50103, title = "皮匠的工具箱", priceText = "狼皮×3", hoverTips = "用三张狼皮换箱里的结晶",
                type = E_InteractiveObjType.Pickup,
                consumeOnInteract = true,
                pickupId = 4035, pickupCount = 1, pickupTarget = E_PickupTarget.Warehouse,
                costItems = new List<PickupCostEntry> { new PickupCostEntry(4033, 3) },
            });

            //10104 弃置的皮甲：装备类拾取——归属角色一律以装备配置自己的 ownerUnitId 为准（皮甲3012属剑士1）
            //故 pickupEquipOwnerUnitId 只作兼底（本例留空）；装备是角色专属的 仓库不收装备 配成仓库也会被按约束改道进装备箱页签
            cfg.Register(new InteractiveObjConfig
            {
                id = 50104, title = "弃置的皮甲", hoverTips = "前一位冒险者留下的护甲",
                type = E_InteractiveObjType.Pickup,
                consumeOnInteract = true,
                pickupId = 3012, pickupIsEquip = true, pickupCount = 1, pickupTarget = E_PickupTarget.EquipBox,
            });

            //10105 尘封的指环：饰品类拾取——饰品只入仓库的饰品栏（装备箱不收饰品 此处故意配成装备箱演示按约束改道 + 告警）
            //仓库饰品栏没有容量查询接口 存不下时会把已扣的花费原样退回（本例免费 不涉及退款）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50105, title = "尘封的指环", hoverTips = "压在石缝里的一枚指环",
                type = E_InteractiveObjType.Pickup,
                consumeOnInteract = true,
                pickupId = 3105, pickupIsEquip = true, pickupCount = 1, pickupTarget = E_PickupTarget.EquipBox,
            });

            //===== 50106~50138 批量创建各物品的可拾取交互物 =====
            //每个物品一个拾取物配置（副本/场景中不再使用ID为0的临时交互物 一律走配置）：
            //  图像对应 InteractiveIcon 中的 图像_{物品ID}（4035/4036暂无图标 imagePath留空 补图后填回即可）；
            //  装备3011~3031 入装备箱（归属以装备配置为准） 饰品3101~3105 入仓库饰品栏 道具入仓库；
            //  全部免费、单件、拾取即消失（consumeOnInteract=true）
            int nextPickupId = 50106;
            int[] equipPickupIds = { 3011, 3012, 3013, 3014, 3015, 3016, 3017, 3018, 3019, 3020, 3021, 3022, 3023, 3024, 3025, 3026, 3027, 3028, 3029, 3030, 3031 };
            for (int i = 0; i < equipPickupIds.Length; ++i)
                RegisterItemPickup(cfg, nextPickupId++, equipPickupIds[i], true, E_PickupTarget.EquipBox);
            int[] trinketPickupIds = { 3101, 3102, 3103, 3104, 3105 };
            for (int i = 0; i < trinketPickupIds.Length; ++i)
                RegisterItemPickup(cfg, nextPickupId++, trinketPickupIds[i], true, E_PickupTarget.Warehouse);
            int[] itemPickupIds = { 4000, 4031, 4032, 4033, 4034, 4035, 4036 };
            for (int i = 0; i < itemPickupIds.Length; ++i)
                RegisterItemPickup(cfg, nextPickupId++, itemPickupIds[i], false, E_PickupTarget.Warehouse);
            
            //50201 长老：对话NPC——承接任务交付 也保留常规对话
            //点击时先交付本NPC deliverQuests 里"已达成待交付"的任务（按配置顺序）各自交付演出同顺序入队；
            //没有可交付的任务时才演出常规对话剧本40021（40021是默认的大厅演出 在大厅点击当帧就演）
            //consumeOnInteract 保持默认false：NPC是要反复交互的对象 交互完不该消失
            cfg.Register(new InteractiveObjConfig
            {
                id = 50201, title = "长老", hoverTips = "公会的长老 似乎有话要说",
                type = E_InteractiveObjType.DialogueNpc,
                scriptId = 40021,
                deliverQuests = new List<NpcQuestEntry>
                {
                    //完成后到长老处点击即交付：30005先、30002后 交付演出40017/40018按此顺序入队播放
                    new NpcQuestEntry(30005, 40017),
                    new NpcQuestEntry(30002, 40018),
                    //30008是"接取即达成"的任务：接下的那一刻就已达成 故玩家接完再点长老走的就是这条交付（演出40020）
                    new NpcQuestEntry(30008, 40020),
                },
            });

            //50202 神秘旅人：对话NPC——投放带选项分支的剧本40022（演示选项的内部跳转与上报事实）
            //演示"多本剧本随机抽一本"：配了 scriptIds 候选列表后 每次点击从三条候选里随机抽一条入队（抽中哪条即演哪条）
            //scriptId=40022 在这里退居兜底：只有把 scriptIds 清空时才会用到（两处都为空则点击只给一条告警）
            //连点也不会排出一串重复演出：同一本剧本已在待播队列里时 GameEventMgr.EnqueueScript 会去重跳过本次投放
            cfg.Register(new InteractiveObjConfig
            {
                id = 50202, title = "神秘旅人", hoverTips = "裹着斗篷的旅人",
                type = E_InteractiveObjType.DialogueNpc,
                scriptId = 40022,
                scriptIds = new List<int> { 40022, 40010, 40011 },
            });

            //50203 获救的商人：对话NPC——投放纯对话剧本40004
            //也是事件20019「为某一交互物投放一条剧本」的目标：交付皮匠的委托30003后 40009被挂到本NPC身上等着
            //下次点击时先入队40009（投放的）再入队40024（自己配的）于是两本连着播且40009在前；40009投过一次就被取走 此后只演40004
            cfg.Register(new InteractiveObjConfig
            {
                id = 50203, title = "获救的商人", hoverTips = "在森林里被你们救下的商人",
                type = E_InteractiveObjType.DialogueNpc,
                scriptId = 40024,
            });

            //50301 任务板：任务栏交互物——点击用 DialoguePanel 全景演出当前页任务的描述剧本
            //并注入"接取任务/上一页/下一页"三个外部选项（循环过页 末页的下一页回首页）
            //翻页即换一本剧本（剧本自带的选项只能同剧本内跳转）故每条任务都要配一本自己的描述剧本（402xx段）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50301, title = "任务板", hoverTips = "张贴着城里的各种委托",
                type = E_InteractiveObjType.QuestBoard,
                quests = new List<QuestBoardEntry>
                {
                    //30002可直接接取；30003有前置任务30002、30005有前置事件20001
                    //两条不满足条件的任务点"接取"只会得到"该任务当前不可接取"的提示（可接取判定全在 QuestMgr.Accept 里）
                    new QuestBoardEntry(30002, 40014),
                    new QuestBoardEntry(30003, 40015),
                    new QuestBoardEntry(30005, 40016),
                    //30008是"接取即达成"的委托：点"接取任务"的那一刻它就成了已达成待交付 接着去点长老即可交付
                    new QuestBoardEntry(30008, 40019),
                },
            });

            //50401 我方单位（剑士）：只在战斗状态且行动预释放期间可交互 且只有作用对象包含我方的行动能点它
            //⚠️ 本轮不做场景表现：BoundUnit 由生成单位表现体的一侧绑定 未绑定时点击只给日志说明（见 UnitInteractiveObj）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50401, title = "剑士", hoverTips = "我方单位 战斗中可作为行动目标",
                type = E_InteractiveObjType.Unit,
                unitKind = E_InteractiveUnitKind.Ally, unitId = 1,
            });

            //50402 敌方单位（野狼）：同我方单位 且只有作用对象包含敌方的行动能点它
            cfg.Register(new InteractiveObjConfig
            {
                id = 50402, title = "野狼", hoverTips = "敌方单位 战斗中可作为行动目标",
                type = E_InteractiveObjType.Unit,
                unitKind = E_InteractiveUnitKind.Enemy, unitId = 11,
            });

            //50403 宝箱（大厅）：中立单位——非战斗状态下可交互（进入战斗后反过来不可交互）
            //掉落表与敌方单位的 loots 同一结构与规则：按权重放回抽取 权重≤0不参与 件数在 min~max 闭区间随机
            //开箱本应在场景里“掉落出来”生成可拾取物 但演示数据没配 chestLootPrefabPath（掉落物预制体未备）故退回直接入库：
            //chestTarget 配仓库即开出的东西直接进团队仓库（饰品进饰品栏）；未配 costGold/costItems 即免费开箱（要演示开箱花费给宝箱配上这两项即可 与拾取花费同一套）
            //宝箱显式配 consumeOnInteract=true：开过的箱子就该从场景里消失（配false则每次点击都会重抽一遍掉落 是刷物品的口子）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50403, title = "尘封的木箱", hoverTips = "大厅角落里的一只木箱",
                type = E_InteractiveObjType.Unit,
                consumeOnInteract = true,
                unitKind = E_InteractiveUnitKind.Neutral, neutralKind = E_NeutralUnitKind.Chest,
                chestDropMin = 1, chestDropMax = 3, chestTarget = E_PickupTarget.Warehouse,
                chestLoots = new List<UnitLootEntry>
                {
                    new UnitLootEntry(4031, false, 5f),    //治疗药水：常见 权重最高
                    new UnitLootEntry(4033, false, 4f),    //狼皮
                    new UnitLootEntry(4034, false, 3f),    //铁矿石
                    new UnitLootEntry(4035, false, 1f),    //暗影结晶：稀有材料
                    new UnitLootEntry(3101, true, 1f),     //疾风戒指：饰品 稀有
                },
            });

            //50404 宝箱（副本内）：同一套掉落逻辑 只把入库目标换成战利品背包
            //（不在副本中时该目标会自动降级走仓库/装备箱并告警 见 InteractiveObjMgr.CanDeposit）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50404, title = "腐坏的箱笼", hoverTips = "林中被野兽啿过的箱笼",
                type = E_InteractiveObjType.Unit,
                consumeOnInteract = true,
                unitKind = E_InteractiveUnitKind.Neutral, neutralKind = E_NeutralUnitKind.Chest,
                chestDropMin = 2, chestDropMax = 2, chestTarget = E_PickupTarget.LootBag,
                chestLoots = new List<UnitLootEntry>
                {
                    new UnitLootEntry(4033, false, 3f),
                    new UnitLootEntry(4031, false, 2f),
                    new UnitLootEntry(3012, true, 1f),     //皮甲：装备 归属以装备配置的 ownerUnitId 为准（剑士）
                },
            });

            //50405 路标：中立单位里最简单的一类——点击只展示说明文案 不产生任何状态变化
            //consumeOnInteract 保持false 故可反复看（配true即成一次性告示 读完就从场景里消失）
            //展示内容取 hoverTips（为空则退回 title）故路标的正文要配在 hoverTips 上
            cfg.Register(new InteractiveObjConfig
            {
                id = 50405, title = "路标",
                hoverTips = "往北：幽暗森林。往东：腐沼深处（守卫尚未放行）。",
                type = E_InteractiveObjType.Unit,
                unitKind = E_InteractiveUnitKind.Neutral, neutralKind = E_NeutralUnitKind.Signpost,
            });

            //50406 全体效果（恢复生命）：对我方全体施放一次 按各自生命上限截断 阵亡成员不吃
            //用完即锁定交互（对象默认留在场景里 本次场景内不可再用）要做成可重复使用需另加次数/冷却配置
            //consumeOnInteract 保持false：恢复点是场景设施 用尽后还留在原地（配true则做成一次性恢复点 用完连对象一起收走）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50406, title = "治疗泉水", hoverTips = "饮一口能缓过来（本次逗留期间只能取用一次）",
                type = E_InteractiveObjType.Unit,
                unitKind = E_InteractiveUnitKind.Neutral, neutralKind = E_NeutralUnitKind.GroupEffect,
                groupEffectType = E_GroupEffectType.HealHp, groupEffectValue = 20,
            });

            //50407 全体效果（恢复法力）：同上 数值取 groupEffectValue 按各自法力上限截断
            cfg.Register(new InteractiveObjConfig
            {
                id = 50407, title = "聚魔石阵", hoverTips = "石阵中魔力涌动（本次逗留期间只能取用一次）",
                type = E_InteractiveObjType.Unit,
                unitKind = E_InteractiveUnitKind.Neutral, neutralKind = E_NeutralUnitKind.GroupEffect,
                groupEffectType = E_GroupEffectType.RestoreMp, groupEffectValue = 10,
            });

            //===== 传送门（50501~50599）：点击直达配置的那一个副本或功能区 不开面板不列表 =====
            //进入流程与大厅地点列表**完全相同**（收口在 SceneTravel 两个入口共用同一套判定与派遣规则）；
            //进不去时 SceneTravel 已给过系统提示 传送门因此不收尾——留在场景里可以再试；只有真正穿过去才收尾
            //⚠️ 演示数据里副本与功能区的 sceneName 一律留空（见 RegisterRoomsAndDungeon 的段头注释）故点了不会真的切场景
            //   要看切场景效果 把目的地那条 FunctionalAreaConfig.sceneName 填上即可 传送门这边不需要改任何东西

            //50501 幽暗森林的门：目的地是副本6001（默认开放）点击即派遣队伍进入
            //consumeOnInteract 保持false 玩家可反复进出（副本撤退回大厅后这道门还在）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50501, title = "幽暗森林的门", hoverTips = "门后是常年不见天日的林子",
                type = E_InteractiveObjType.Portal,
                portalKind = E_AreaLocationKind.Dungeon, portalRefId = 6001,
            });

            //50502 街角的门：目的地是功能区10003「商人的摊位」（默认关闭 由事件20008救出商人后开放）
            //演示"目的地未开放"这条失败路径：救出商人之前点击只弹一条"该地点尚未开放" 门留在原地；救出之后同一道门就能进了
            cfg.Register(new InteractiveObjConfig
            {
                id = 50502, title = "街角的门", hoverTips = "通往街角摊位的小门（似乎还没开张）",
                type = E_InteractiveObjType.Portal,
                portalKind = E_AreaLocationKind.FunctionalArea, portalRefId = 10003,
            });

            //50503 腐沼的单向门：目的地是副本6002（由事件20013开放）且 consumeOnInteract=true 即"单向门"
            //穿过去之后门就从场景里消失（进不去时不算穿过去 门还在原地可以再试）要做双向门把这里改成false
            cfg.Register(new InteractiveObjConfig
            {
                id = 50503, title = "腐沼的裂隙", hoverTips = "只能容一人侧身挤过去的裂隙（过去就回不来了）",
                type = E_InteractiveObjType.Portal,
                portalKind = E_AreaLocationKind.Dungeon, portalRefId = 6002,
                consumeOnInteract = true,
            });

            //===== 事件上报物（50601~50699）：点击时按配置逐条上报事实、再逐条取消上报 =====
            //三个对象合起来演示一轮可重复的"采集 → 合成 → 清空 → 再采集"（事件20020 古法合成 once=false）：
            //  两处采集点各上报一份材料事实（只记账不入仓库）→ 合成台上报"启动了合成台"凑齐第三份 → 事件20020命中并产出暗影结晶
            //  → 合成台随后把这三份事实清零 → 下一轮重新凑（这就是"清空复合上报"的用途）
            //上报走 GameEventMgr.Notify 立即生效（不经副本暂存）故在副本里点也一样当场算数

            //50601 月光草丛：上报的一份 Custom 90301（count=1 即"发生过一次"）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50601, title = "月光草丛", hoverTips = "叶片在暗处泛着微光（可反复采集）",
                type = E_InteractiveObjType.EventReport,
                reports = new List<EventReportEntry>
                {
                    new EventReportEntry(E_GameEventTriggerType.Custom, 90301, 0, 1),
                },
            });

            //50602 蛇纹石矿脉：上报一份 Custom 90302
            cfg.Register(new InteractiveObjConfig
            {
                id = 50602, title = "蛇纹石矿脉", hoverTips = "石面上有蛇鳞一样的纹路（可反复采集）",
                type = E_InteractiveObjType.EventReport,
                reports = new List<EventReportEntry>
                {
                    new EventReportEntry(E_GameEventTriggerType.Custom, 90302, 0, 1),
                },
            });

            //50603 古法合成台：本类型的完整用法——两份列表都配上 且**先把 reports 全部上报完再执行 cancelReports**
            //reports 两条：90303"启动了合成台"（凑齐事件20020的第三份条件 上报的当帧事件就命中并产出）
            //             90304"累计合成过多少次"（没有任何事件用它 只是个一直累加的计数器 可在GM面板的事实计数里看到）
            //cancelReports 三条：把两份材料事实与90303一并清零（count≤0 即整条清零）
            //  ⚠️ 90304刻意**不**清零：它要一直累加 说明"哪些该清、哪些不该清"完全由配置决定
            //  ⚠️ 清零发生在20020触发之后 故本轮的产出不会被抹掉（顺序反了就永远合成不出东西 见 EventReportInteractiveObj）
            cfg.Register(new InteractiveObjConfig
            {
                id = 50603, title = "古法合成台", hoverTips = "把材料放上去 台子会自己动起来（可反复使用）",
                type = E_InteractiveObjType.EventReport,
                reports = new List<EventReportEntry>
                {
                    new EventReportEntry(E_GameEventTriggerType.Custom, 90303, 0, 1),
                    new EventReportEntry(E_GameEventTriggerType.Custom, 90304, 0, 1),
                },
                cancelReports = new List<EventReportEntry>
                {
                    new EventReportEntry(E_GameEventTriggerType.Custom, 90301),
                    new EventReportEntry(E_GameEventTriggerType.Custom, 90302),
                    new EventReportEntry(E_GameEventTriggerType.Custom, 90303),
                },
            });
        }

        //批量注册物品拾取物：图像对应 InteractiveIcon 中的 图像_{物品ID}（没有对应图像的留空 如4035/4036）
        //title 直接取物品配置的名称 免费、单件、拾取即消失（consumeOnInteract）
        private static void RegisterItemPickup(TBConfigMgr cfg, int configId, int itemId, bool isEquip, E_PickupTarget target)
        {
            string name = isEquip ? TBConfigMgr.Instance.GetEquip(itemId)?.name : TBConfigMgr.Instance.GetItem(itemId)?.name;
            if (string.IsNullOrEmpty(name))
                name = (isEquip ? "装备" : "道具") + itemId;
            string icon = "InteractiveIcon/I_" + itemId;
            cfg.Register(new InteractiveObjConfig
            {
                id = configId,
                title = name,
                hoverTips = "可拾取：" + name,
                type = E_InteractiveObjType.Pickup,
                consumeOnInteract = true,
                imagePath = Resources.Load<Sprite>(icon) != null ? icon : "",
                pickupId = itemId,
                pickupIsEquip = isEquip,
                pickupCount = 1,
                pickupTarget = target,
            });
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 我方单位（玩家角色）
    /// 拥有生命/法力/能量/速度等属性，三种行动方式（释放技能/道具使用/特殊招式），
    /// 每回合轮到其行动时从技能池按权重随机抽取若干技能供玩家选择，
    /// 开局穿上配置的两件初始装备（可完全脱下存入装备箱），另可穿戴最多两件饰品，并维护一个自己的随身背包
    /// </summary>
    public class PlayerUnit : BattleUnit
    {
        public override E_Camp Camp => E_Camp.Player;

        #region 行动池（运行时）

        /// <summary>技能池运行时条目（同ID唯一 追加习得的额外次数并入条目的CD窗口可用次数）</summary>
        public List<ActionRuntimeEntry> SkillPool { get; private set; } = new List<ActionRuntimeEntry>();

        /// <summary>
        /// 特殊招式运行时条目（战斗中全部展示，不抽取）
        /// 习得即自动携带：每学会一个新的特殊招式就直接带上，无携带上限，不再需要在大厅中选择换携
        /// </summary>
        public List<ActionRuntimeEntry> SpecialPool { get; private set; } = new List<ActionRuntimeEntry>();

        /// <summary>本回合抽出的技能（轮到该单位行动时刷新，类似手牌）</summary>
        public List<ActionRuntimeEntry> DrawnSkills { get; private set; } = new List<ActionRuntimeEntry>();

        #endregion

        #region 运行时上限（可升级）

        /// <summary>
        /// 每回合从技能池抽取的技能数量（运行时上限 构造时由 Config.skillDrawCount 初始化）
        /// 可经 RaiseSkillDrawCount 提升 不改动共享的 Config 静态数据
        /// </summary>
        public int SkillDrawCount { get; private set; }

        /// <summary>道具背包容量（沿用背包自身容量 升级走 RaiseBagCapacity）</summary>
        public int BagCapacity => Bag != null ? Bag.Capacity : 0;

        /// <summary>
        /// 提升（或调整）技能抽取数上限（正代价升级 负值用于GM调试回退 下限为1）
        /// 纯提升上限的后端能力：正式的花费/门槛升级入口预留 由调用方负责扣代价；GM 中无消耗调用
        /// </summary>
        /// <returns>调整后的技能抽取数</returns>
        public int RaiseSkillDrawCount(int delta)
        {
            SkillDrawCount = Mathf.Max(1, SkillDrawCount + delta);
            return SkillDrawCount;
        }

        /// <summary>
        /// 提升（或调整）道具背包容量（走背包自身 SetCapacity 下限不低于当前已占用格数）
        /// 纯提升上限的后端能力：正式升级入口预留 由调用方负责扣代价；GM 中无消耗调用
        /// </summary>
        /// <returns>调整后的背包容量</returns>
        public int RaiseBagCapacity(int delta)
        {
            return Bag.SetCapacity(Bag.Capacity + delta);
        }

        #endregion

        #region 装备与背包

        /// <summary>
        /// 穿戴中的装备（开局由配置穿上 可完全脱下：卸下存入装备箱 也可从装备箱再穿上或与箱内同部位互换）
        /// 存的是装备实例：身上这一件与箱内同配置的另一件是两件不同的装备 耐久各自独立；
        /// 穿在身上的装备不能直接保养/升级改造（装备商只受理装备箱内的装备 需先卸下入箱）
        /// </summary>
        public List<EquipInstance> Equips { get; private set; } = new List<EquipInstance>();

        /// <summary>饰品栏（最多两件，可拆卸，不可同时装备两个同类饰品）</summary>
        public List<EquipInstance> Trinkets { get; private set; } = new List<EquipInstance>();

        /// <summary>饰品栏上限</summary>
        public const int MaxTrinketCount = 2;

        /// <summary>随身背包（格子可配置，不可叠加）</summary>
        public UnitBag Bag { get; private set; }

        #endregion

        #region 等级与副本统计

        /// <summary>
        /// 等级与经验（每个角色都有自己的当前等级 用于装备的穿戴门槛与技能招式的习得）
        /// 经验由副本结算发放（见 DungeonMgr 的结算与 UnitLevel.CalcDungeonExp）
        /// </summary>
        public UnitLevel LevelInfo { get; private set; }

        /// <summary>
        /// 技能招式账本（本角色专属技能招式的习得情况与各自的当前等级）
        /// 习得由角色升级自动触发；升级在角色面板的技能/招式页中进行，
        /// 升级除了扣代价还需角色自身等级达到配置的门槛
        /// </summary>
        public UnitSkillBook SkillBook { get; private set; }

        /// <summary>
        /// 本次副本中此单位对所有单位的作用次数（经验结算的依据）
        /// 每次行动实际作用到的每个单位各计1次（段数不计 敌我双方都算），
        /// 进入副本时归零（见 InitForDungeon） 未通关时以当时的计数参与结算
        /// </summary>
        public int DungeonActCount { get; private set; }

        #endregion

        public PlayerUnit(UnitConfig config) : base(config)
        {
            Bag = new UnitBag(config.bagCapacity);
            //抽取上限由配置初始化为运行时值（后续可升级 不污染共享的 Config）
            SkillDrawCount = config.skillDrawCount;
            LevelInfo = new UnitLevel(config);
            //账本需要角色等级来判定升级门槛 故在等级信息之后创建
            SkillBook = new UnitSkillBook(config, LevelInfo);

            //按初始等级习得专属技能招式表中已达等级要求的部分
            //（临场技能进技能池参与随机抽取；特殊招式习得即自动携带）
            ApplyLearned(SkillBook.LearnByLevel(LevelInfo.Level));

            //穿上配置的初始装备（之后可完全脱下存入装备箱）每件各自新建一个实例
            for (int i = 0; i < config.initEquipIds.Count; ++i)
            {
                EquipInstance equip = EquipInstance.Create(config.initEquipIds[i]);
                if (equip != null)
                {
                    Equips.Add(equip);
                    ApplyEquipBonuses(equip, E_ModifierSource.Equip);
                }
            }
        }

        #region 装备/饰品

        //把一件装备的加成以修改器的形式挂到属性集上（效果作用在每一场战斗上）
        //修改器的来源标识直接用装备实例本身：同配置的两件装备各自一份加成 互不干扰
        //装备类的加成受这一件当前耐久档位影响（磨损/破损时按配置衰减）；饰品不磨损 恒按配置全额生效
        private void ApplyEquipBonuses(EquipInstance equip, E_ModifierSource source)
        {
            List<EquipBonus> bonuses = equip.Config.bonuses;
            for (int i = 0; i < bonuses.Count; ++i)
            {
                int value = equip.GetBonusValue(bonuses[i].value);
                if (value == 0)
                    continue;
                Attributes.AddModifier(new AttributeModifier(
                    bonuses[i].attributeType, value, source, equip));
            }
        }

        /// <summary>
        /// 重新挂指定的那一件已穿戴装备/饰品的加成（耐久档位变化或保养恢复耐久后调用）
        /// </summary>
        /// <returns>这一件装备是否穿戴在本单位身上（不在身上时无需处理 返回 false）</returns>
        public bool RefreshEquipBonuses(EquipInstance equip)
        {
            if (equip == null)
                return false;
            for (int i = 0; i < Equips.Count; ++i)
            {
                if (Equips[i] != equip)
                    continue;
                Attributes.RemoveModifiersByKey(equip);
                ApplyEquipBonuses(equip, E_ModifierSource.Equip);
                return true;
            }
            for (int i = 0; i < Trinkets.Count; ++i)
            {
                if (Trinkets[i] != equip)
                    continue;
                Attributes.RemoveModifiersByKey(equip);
                ApplyEquipBonuses(equip, E_ModifierSource.Trinket);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 穿戴指定的一件饰品
        /// 规则：最多两件；不可同时装备两个同类（同配置）的饰品
        /// </summary>
        /// <returns>是否穿戴成功</returns>
        public bool EquipTrinket(EquipInstance trinket)
        {
            if (trinket == null || trinket.Kind != E_EquipKind.Trinket)
                return false;
            //副本挑战期间不可更换装备（消耗品除外）
            if (DungeonMgr.Instance.IsRunning)
            {
                Debug.Log($"[装备] 副本挑战期间不能更换装备 {Name} 无法穿戴饰品[{trinket.Name}]");
                return false;
            }
            if (Trinkets.Count >= MaxTrinketCount)
            {
                Debug.Log($"[装备] {Name} 的饰品栏已满");
                return false;
            }
            //同类饰品不可重复穿戴（两件实例不同 但配置相同也算重复）
            for (int i = 0; i < Trinkets.Count; ++i)
            {
                if (Trinkets[i].ConfigId == trinket.ConfigId)
                {
                    Debug.Log($"[装备] {Name} 已装备相同饰品[{trinket.Name}] 不可重复穿戴");
                    return false;
                }
            }
            Trinkets.Add(trinket);
            ApplyEquipBonuses(trinket, E_ModifierSource.Trinket);
            Debug.Log($"[装备] {Name} 穿戴饰品[{trinket.Name}]");
            return true;
        }

        /// <summary>
        /// 拆卸指定的那一件饰品（饰品与装备的卸下入口分开：装备走 Unequip）
        /// </summary>
        /// <returns>是否拆卸成功</returns>
        public bool UnequipTrinket(EquipInstance trinket)
        {
            if (trinket == null)
                return false;
            //副本挑战期间不可更换装备（消耗品除外）
            if (DungeonMgr.Instance.IsRunning)
            {
                Debug.Log($"[装备] 副本挑战期间不能更换装备 {Name} 无法拆卸饰品");
                return false;
            }
            for (int i = 0; i < Trinkets.Count; ++i)
            {
                if (Trinkets[i] != trinket)
                    continue;
                Attributes.RemoveModifiersByKey(trinket);
                Debug.Log($"[装备] {Name} 拆下饰品[{trinket.Name}]");
                Trinkets.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 卸下身上的全部饰品（装备不受影响）
        /// </summary>
        /// <returns>实际被卸下的饰品实例列表（供调用方后续存放/展示）</returns>
        public List<EquipInstance> UnequipAllTrinkets()
        {
            //倒序逐一卸下（同步清理属性修改器）只收集实际卸下成功的饰品
            List<EquipInstance> removed = new List<EquipInstance>();
            for (int i = Trinkets.Count - 1; i >= 0; --i)
            {
                EquipInstance trinket = Trinkets[i];
                if (UnequipTrinket(trinket))
                    removed.Add(trinket);
            }
            return removed;
        }

        /// <summary>
        /// 脱下指定的那一件装备（可完全脱下 卸下后的去向由调用方负责 通常是存入装备箱）
        /// 规则：副本挑战期间不可脱下；穿在身上的装备不能直接保养/升级改造 需先脱下入箱
        /// </summary>
        /// <returns>是否脱下成功</returns>
        public bool Unequip(EquipInstance equip)
        {
            if (equip == null)
                return false;
            //副本挑战期间不可更换装备（消耗品除外）
            if (DungeonMgr.Instance.IsRunning)
            {
                Debug.Log($"[装备] 副本挑战期间不能更换装备 {Name} 无法脱下装备[{equip.Name}]");
                return false;
            }
            for (int i = 0; i < Equips.Count; ++i)
            {
                if (Equips[i] != equip)
                    continue;
                //脱下即同步清掉这一件装备提供的全部加成（回到自身的初始四维属性）
                Attributes.RemoveModifiersByKey(equip);
                Debug.Log($"[装备] {Name} 脱下装备[{equip.Name}]");
                Equips.RemoveAt(i);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 穿上一件装备（身上对应部位需为空位：该部位当前没有穿戴任何装备）
        /// 规则：仅限装备类；专属装备只能由其对应角色穿戴；
        ///       角色当前等级需达到装备要求的等级（requireLevel）；副本挑战期间不可穿戴
        /// </summary>
        /// <returns>是否穿戴成功</returns>
        public bool Equip(EquipInstance newEquip)
        {
            if (newEquip == null || newEquip.Kind != E_EquipKind.Equip)
                return false;
            //副本挑战期间不可更换装备（消耗品除外）
            if (DungeonMgr.Instance.IsRunning)
            {
                Debug.Log($"[装备] 副本挑战期间不能更换装备 {Name} 无法穿戴装备[{newEquip.Name}]");
                return false;
            }
            //专属校验：装备没有通用机制 每件装备只能由它的主人穿戴
            if (newEquip.OwnerUnitId != Config.id)
            {
                Debug.Log($"[装备] [{newEquip.Name}]是其它角色的专属装备 {Name} 无法穿戴");
                return false;
            }
            //等级校验：只有角色当前等级大于等于装备要求等级才能穿戴
            if (!CanWear(newEquip))
            {
                Debug.Log($"[装备] {Name} 当前{LevelInfo.Level}级 未达到[{newEquip.Name}]的要求等级{newEquip.RequireLevel} 无法穿戴");
                return false;
            }
            //部位校验：对应部位已有穿戴装备时不能再穿（需先脱下或与同部位装备互换）
            for (int i = 0; i < Equips.Count; ++i)
            {
                if (Equips[i].Part == newEquip.Part)
                {
                    Debug.Log($"[装备] {Name} 的{(newEquip.Part == E_EquipPart.Weapon ? "武器" : "服装")}部位已有装备[{Equips[i].Name}] 无法直接穿戴[{newEquip.Name}]");
                    return false;
                }
            }
            Equips.Add(newEquip);
            ApplyEquipBonuses(newEquip, E_ModifierSource.Equip);
            Debug.Log($"[装备] {Name} 穿戴装备[{newEquip.Name}]");
            return true;
        }

        /// <summary>
        /// 用一件新装备更换当前穿戴的那一件装备（与装备箱同部位互换见 TeamMgr.SwapEquipWithBox）
        /// 规则：仅限装备类；专属装备只能由其对应角色穿戴；只能同部位互换（武器换武器 服装换服装）；
        ///       角色当前等级需达到装备要求的等级（requireLevel）；副本挑战期间不可更换
        /// </summary>
        /// <param name="wornEquip">身上要被换下的那一件装备</param>
        /// <param name="newEquip">要穿上的那一件新装备</param>
        /// <returns>是否更换成功</returns>
        public bool SwapEquip(EquipInstance wornEquip, EquipInstance newEquip)
        {
            if (wornEquip == null || newEquip == null || newEquip.Kind != E_EquipKind.Equip)
                return false;
            //副本挑战期间不可更换装备（消耗品除外）
            if (DungeonMgr.Instance.IsRunning)
            {
                Debug.Log($"[装备] 副本挑战期间不能更换装备 {Name} 无法更换装备[{newEquip.Name}]");
                return false;
            }
            //专属校验：装备没有通用机制 每件装备只能由它的主人穿戴
            if (newEquip.OwnerUnitId != Config.id)
            {
                Debug.Log($"[装备] [{newEquip.Name}]是其它角色的专属装备 {Name} 无法穿戴");
                return false;
            }
            //等级校验：只有角色当前等级大于等于装备要求等级才能穿戴
            if (!CanWear(newEquip))
            {
                Debug.Log($"[装备] {Name} 当前{LevelInfo.Level}级 未达到[{newEquip.Name}]的要求等级{newEquip.RequireLevel} 无法穿戴");
                return false;
            }
            for (int i = 0; i < Equips.Count; ++i)
            {
                if (Equips[i] != wornEquip)
                    continue;
                //部位校验：只能同部位互换（武器只能和武器互换 服装只能和服装互换）
                if (wornEquip.Part != newEquip.Part)
                {
                    Debug.Log($"[装备] 部位不同无法互换：[{wornEquip.Name}]与[{newEquip.Name}]不是同一部位");
                    return false;
                }
                //原位替换：加成随装备同步换（先清旧装备这一件的修改器 再挂新装备的）
                Attributes.RemoveModifiersByKey(wornEquip);
                Debug.Log($"[装备] {Name} 换下装备[{wornEquip.Name}] 穿上装备[{newEquip.Name}]");
                Equips[i] = newEquip;
                ApplyEquipBonuses(newEquip, E_ModifierSource.Equip);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 判断本角色当前等级能否穿戴指定的那一件装备/饰品
        /// </summary>
        public bool CanWear(EquipInstance equip)
        {
            return equip != null && CanWear(equip.Config);
        }

        /// <summary>
        /// 判断本角色当前等级能否穿戴指定配置的装备/饰品（角色当前等级 ≥ 装备要求等级）
        /// 尚未诞生的装备（商店货算上的商品等）可直接按配置预先判定
        /// </summary>
        public bool CanWear(EquipConfig equip)
        {
            return equip != null && LevelInfo.Level >= equip.requireLevel;
        }

        #endregion

        #region 耐久与作用次数

        /// <summary>
        /// 记一次本单位对某个单位的作用（副本经验结算的计数 段数不计 敌我双方都算）
        /// 由行动执行器在每个实际被作用到的单位上调用一次
        /// </summary>
        public void AddDungeonActCount(int count = 1)
        {
            if (count > 0)
                DungeonActCount += count;
        }

        /// <summary>
        /// 递减武器耐久（本单位每次进行招式/技能/特殊招式行动时调用 道具行动不递减）
        /// </summary>
        public void ConsumeWeaponDurability(int amount = 1)
        {
            ConsumeEquipDurability(E_EquipPart.Weapon, amount);
        }

        /// <summary>
        /// 递减服装耐久（每次任意其它单位对本单位进行作用时调用）
        /// </summary>
        public void ConsumeClothingDurability(int amount = 1)
        {
            ConsumeEquipDurability(E_EquipPart.Clothing, amount);
        }

        //递减指定部位穿戴装备的耐久 耐久档位发生变化时重挂这一件装备的加成（档位越低加成衰减越多）
        //该部位未穿戴装备时（已完全脱下）无事发生
        private void ConsumeEquipDurability(E_EquipPart part, int amount)
        {
            for (int i = 0; i < Equips.Count; ++i)
            {
                EquipInstance equip = Equips[i];
                if (equip.Part != part)
                    continue;
                if (equip.Consume(amount))
                {
                    Attributes.RemoveModifiersByKey(equip);
                    ApplyEquipBonuses(equip, E_ModifierSource.Equip);
                }
            }
        }

        #endregion

        #region 技能招式习得与升级

        /// <summary>
        /// 任意角色达到某一等级时广播（参数：角色单位配置ID、达到的等级 跳级连升逐级广播）
        /// 静态事件：角色实例会随入队/离队/读档反复重建 让事件系统逐个订阅不现实，
        /// 改为在类上开一个口子 由 GameEventMgr.Init 订阅一次（见 E_GameEventTriggerType.UnitLevelReached）
        /// </summary>
        public static event Action<int, int> OnAnyLevelReached;

        /// <summary>
        /// 任意角色习得技能或招式时广播（参数：角色单位配置ID、行动配置ID）
        /// 同为静态事件（理由同 OnAnyLevelReached）见 E_GameEventTriggerType.SkillLearned
        /// </summary>
        public static event Action<int, int> OnAnySkillLearned;

        /// <summary>
        /// 增加经验（副本结算等发经验统一走这里）
        /// 升级后自动检查专属技能招式表：新达等级要求的技能招式自动习得
        /// </summary>
        /// <returns>本次实际提升的等级数</returns>
        public int AddExp(int amount)
        {
            int upCount = LevelInfo.AddExp(amount);
            if (upCount > 0)
            {
                CheckLearnByLevel();
                RaiseLevelReached(upCount);
            }
            return upCount;
        }

        /// <summary>
        /// 直接抬升指定级数（不走经验 由事件的"某一角色升多少级"变化与调试面板调用）
        /// 满级则止 抬升后同样自动补齐新达等级要求的技能招式
        /// </summary>
        /// <returns>本次实际提升的等级数</returns>
        public int LevelUpBy(int count)
        {
            if (count <= 0)
                return 0;
            int before = LevelInfo.Level;
            LevelInfo.SetLevel(before + count);
            int upCount = LevelInfo.Level - before;
            if (upCount > 0)
            {
                CheckLearnByLevel();
                RaiseLevelReached(upCount);
            }
            return upCount;
        }

        /// <summary>
        /// 习得指定技能招式并逐级升到目标等级（由事件的"习得某一技能的某一等级"变化调用）
        /// 已习得且已达目标等级时不做改动；升级受技能自身的满级与角色等级门槛限制 升不上去就停在当前级
        /// </summary>
        /// <returns>最终的技能等级（未能习得时返回0）</returns>
        public int LearnToLevel(int actionId, int level)
        {
            if (!SkillBook.HasLearned(actionId))
                LearnSkill(actionId);
            if (!SkillBook.HasLearned(actionId))
                return 0;
            //逐级升（每次只能升一级 升不上去时 LevelUp 返回0 在此停住）
            while (SkillBook.GetLevel(actionId) < level)
            {
                if (SkillBook.LevelUp(actionId) <= 0)
                    break;
            }
            return SkillBook.GetLevel(actionId);
        }

        //逐级上报"角色达到某等级"这一事实（跳级连升也会把中间每一级都补上报）
        private void RaiseLevelReached(int upCount)
        {
            int top = LevelInfo.Level;
            for (int level = top - upCount + 1; level <= top; ++level)
                OnAnyLevelReached?.Invoke(Config.id, level);
        }

        /// <summary>
        /// 按当前等级检查并自动习得所有已达等级要求的技能招式
        /// （跳级连升也能一次补齐 调试直接设等级后也可手动调用）
        /// </summary>
        /// <returns>本次新习得的行动列表</returns>
        public List<ActionConfig> CheckLearnByLevel()
        {
            List<ActionConfig> learned = SkillBook.LearnByLevel(LevelInfo.Level);
            ApplyLearned(learned);
            return learned;
        }

        //把新习得的技能招式分发到各自的归属：
        //临场技能（技能）加入技能池参与随机抽取；特殊招式（招式）习得即自动携带
        private void ApplyLearned(List<ActionConfig> learned)
        {
            if (learned == null)
                return;
            for (int i = 0; i < learned.Count; ++i)
            {
                ActionConfig action = learned[i];
                if (action.category == E_ActionCategory.Skill)
                    AddSkillToPool(action);
                else if (action.category == E_ActionCategory.Special)
                    SpecialPool.Add(new ActionRuntimeEntry(action));    //学会即带上 无携带上限
                //习得是一条可被事件系统监听的事实（无论来自升级自动习得、公会习得还是事件变化）
                OnAnySkillLearned?.Invoke(Config.id, action.id);
            }
        }

        //把一个已习得的临场技能放入技能池（同ID唯一 可用次数由行动配置的“次数-回合”CD决定）
        private void AddSkillToPool(ActionConfig action)
        {
            ActionLearnEntry entry = FindLearnEntry(action.id);
            SkillPool.Add(new ActionRuntimeEntry(action, entry != null ? entry.weightOverride : 0f));
        }

        //在习得表中查找指定行动的配置条目（用于取权重覆盖 未配置返回 null）
        private ActionLearnEntry FindLearnEntry(int actionId)
        {
            for (int i = 0; i < Config.learnActions.Count; ++i)
            {
                if (Config.learnActions[i].actionId == actionId)
                    return Config.learnActions[i];
            }
            return null;
        }

        /// <summary>
        /// 将已习得的技能招式升一级（由技能公会在扣除材料与金币后调用）
        /// 升级带来的属性加成是永久性的 战斗结算时自动叠加到对应效果的数值上
        /// </summary>
        /// <returns>升级后的等级；不满足条件（未习得/已满级/角色等级未达门槛）时返回0且不做改动</returns>
        public int UpgradeSkill(int actionId)
        {
            return SkillBook.LevelUp(actionId);
        }

        /// <summary>
        /// 直接习得指定技能招式并分发到技能池/携带候选（调试/GM用 不校验角色等级要求）
        /// </summary>
        /// <returns>是否为本次新习得（已习得或配置不存在返回false）</returns>
        public bool LearnSkill(int actionId)
        {
            ActionConfig action = SkillBook.Learn(actionId);
            if (action == null)
                return false;
            ApplyLearned(new List<ActionConfig> { action });
            return true;
        }

        /// <summary>
        /// 数一下技能池中指定临场技能的额外使用次数（原“多份”已并入CD次数：每追加习得一次+1）
        /// </summary>
        public int GetSkillExtraTimes(int actionId)
        {
            for (int i = 0; i < SkillPool.Count; ++i)
                if (SkillPool[i].Config.id == actionId)
                    return SkillPool[i].ExtraTimes;
            return 0;
        }

        /// <summary>
        /// 给指定临场技能追加一次可用次数（GM调试用 代价与上限由调用方把关）
        /// 必须已习得该技能且为临场技能；新次数并入池中同ID条目的CD窗口可用次数（等级存于账本 天然共享）；
        /// 不限次数的技能无可追加；池中无该技能时新建条目
        /// </summary>
        /// <returns>是否追加成功</returns>
        public bool AddSkillExtraTime(int actionId)
        {
            if (!SkillBook.HasLearned(actionId))
            {
                Debug.Log($"[技能] {Name} 未习得该技能 无法追加使用次数");
                return false;
            }
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            if (action == null)
                return false;
            if (action.category != E_ActionCategory.Skill)
            {
                Debug.Log($"[技能] [{action.name}]不是临场技能 不支持追加使用次数");
                return false;
            }
            //池中已有同ID条目：额外次数并入该条目的窗口可用次数
            for (int i = 0; i < SkillPool.Count; ++i)
            {
                if (SkillPool[i].Config.id != actionId)
                    continue;
                if (!SkillPool[i].AddExtraTime())
                {
                    Debug.Log($"[技能] [{action.name}]不限使用次数 无需追加");
                    return false;
                }
                Debug.Log($"[技能] {Name} 给[{action.name}]追加一次使用次数 当前额外+{GetSkillExtraTimes(actionId)}次（CD窗口内可用{SkillPool[i].MaxUseCount}次）");
                return true;
            }
            //池中无条目：新建
            ActionLearnEntry entry = FindLearnEntry(actionId);
            SkillPool.Add(new ActionRuntimeEntry(action, entry != null ? entry.weightOverride : 0f));
            Debug.Log($"[技能] {Name} 的技能池中新建了[{action.name}]条目");
            return true;
        }

        //【遗忘功能停用】遗忘/完全遗忘后端注释保留供回滚（份数并入使用次数后 回滚时需按新模型改写）
        ///// <summary>
        ///// 遗忘一份指定临场技能（份数-1 只剩一份时拒绝；代价由调用方把关）
        ///// </summary>
        ///// <returns>是否遗忘成功</returns>
        //public bool RemoveSkillCopy(int actionId)
        //{
        //    if (GetSkillCopyCount(actionId) <= 1)
        //    {
        //        Debug.Log($"[技能] {Name} 的[{actionId}]只剩一份 不可遗忘");
        //        return false;
        //    }
        //    for (int i = SkillPool.Count - 1; i >= 0; --i)
        //    {
        //        if (SkillPool[i].Config.id == actionId)
        //        {
        //            Debug.Log($"[技能] {Name} 遗忘一份[{SkillPool[i].Config.name}] 剩余 {GetSkillCopyCount(actionId) - 1} 份");
        //            SkillPool.RemoveAt(i);
        //            return true;
        //        }
        //    }
        //    return false;
        //}

        ///// <summary>
        ///// 完全遗忘指定临场技能（移除池中该技能条目→0份 不再参与随机抽取）
        ///// 技能招式的习得状态与等级保留在账本中 复习习得后自动恢复同级；代价与门槛由调用方把关
        ///// </summary>
        ///// <returns>是否清空成功（池中无该技能条目时返回false）</returns>
        //public bool EraseSkillCopies(int actionId)
        //{
        //    int removed = 0;
        //    for (int i = SkillPool.Count - 1; i >= 0; --i)
        //    {
        //        if (SkillPool[i].Config.id == actionId)
        //        {
        //            SkillPool.RemoveAt(i);
        //            ++removed;
        //        }
        //    }
        //    if (removed > 0)
        //        Debug.Log($"[技能] {Name} 完全遗忘[{actionId}] 清空{removed}份（习得状态与等级保留）");
        //    return removed > 0;
        //}

        #endregion

        #region 消耗支付

        /// <summary>
        /// 判断能否支付行动的能量与法力消耗
        /// 能量消耗取实际值（吃到“下一个临场技能强化”的技能能量消耗按倍率放大）
        /// </summary>
        public override bool CanAfford(ActionConfig action)
        {
            return CurrentEnergy >= GetEnergyCost(action) && CurrentMp >= action.manaCost;
        }

        /// <summary>
        /// 支付行动的能量与法力消耗（被强化的临场技能按倍率多扣能量）
        /// </summary>
        public override void PayCost(ActionConfig action)
        {
            CurrentEnergy -= GetEnergyCost(action);
            CurrentMp -= action.manaCost;
        }

        #endregion

        #region 回合流程

        /// <summary>
        /// 进入副本时初始化：除基类的生命/法力/生命条重置外 同步归零本次副本的作用次数计数
        /// </summary>
        public override void InitForDungeon()
        {
            base.InitForDungeon();
            DungeonActCount = 0;
        }

        /// <summary>
        /// 每回合开始：重置能量为最大能量（体力决定）、推进所有行动CD、结算状态
        /// </summary>
        public override void OnRoundStart()
        {
            CurrentEnergy = Attributes.MaxEnergy;

            //推进所有池子的CD
            for (int i = 0; i < SkillPool.Count; ++i) SkillPool[i].TickCd();
            for (int i = 0; i < SpecialPool.Count; ++i) SpecialPool[i].TickCd();

            base.OnRoundStart();
        }

        /// <summary>
        /// 每场战斗开始时调用：把“每场战斗限n次”（无穷回合CD）的条目使用次数重置回满
        /// （普通CD条目的使用次数跨战斗延续 不在此重置）
        /// </summary>
        public void ResetBattleUseCounts()
        {
            for (int i = 0; i < SkillPool.Count; ++i) SkillPool[i].ResetForNewBattle();
            for (int i = 0; i < SpecialPool.Count; ++i) SpecialPool[i].ResetForNewBattle();
        }

        /// <summary>
        /// 轮到该单位行动时：从技能池中按概率权重随机抽取可配置数量个技能供玩家选择（类似抽牌）
        /// 使用次数未就绪的条目也参与抽取（抽出后次数不足则本回合无法使用）；
        /// 池中同ID唯一 抽出的技能按使用次数决定本回合可释放几次
        /// </summary>
        public void DrawSkills()
        {
            DrawnSkills.Clear();

            //收集所有候选条目（包含使用次数未就绪的条目 抽出后由使用时的次数校验拦截）
            List<ActionRuntimeEntry> candidates = new List<ActionRuntimeEntry>(SkillPool);

            //按权重不放回地抽取 skillDrawCount 个
            int drawCount = Mathf.Min(SkillDrawCount, candidates.Count);
            List<float> weights = new List<float>();
            for (int n = 0; n < drawCount; ++n)
            {
                weights.Clear();
                for (int i = 0; i < candidates.Count; ++i)
                    weights.Add(candidates[i].DrawWeight);

                int hitIndex = RandomEx.WeightedIndex(weights);
                if (hitIndex < 0)
                    break;

                DrawnSkills.Add(candidates[hitIndex]);
                candidates.RemoveAt(hitIndex);
            }

            Debug.Log($"[战斗] {Name} 本回合抽出 {DrawnSkills.Count} 个技能");
        }

        #endregion

        #region 存档读档支持（读档用 由 SaveMgr 调用 按存档精确重建运行时状态）

        /// <summary>
        /// 读档用：直接写入抽取数运行时上限（不走 Raise 的下限保护 存档数据以保存时为准）
        /// </summary>
        public void LoadLimits(int skillDrawCount)
        {
            SkillDrawCount = Mathf.Max(1, skillDrawCount);
        }

        /// <summary>
        /// 读档用：清空技能池与携带招式（构造时自动分发的内容作废 随后按存档逐条重建）
        /// </summary>
        public void LoadClearPools()
        {
            SkillPool.Clear();
            SpecialPool.Clear();
        }

        /// <summary>
        /// 读档用：往技能池补回一条（同ID多次调用即还原追加的额外次数 合并进同一条目的窗口可用次数 权重沿用习得表配置）
        /// </summary>
        public void LoadAddSkillPoolEntry(int actionId)
        {
            ActionConfig action = TBConfigMgr.Instance.GetAction(actionId);
            if (action == null || action.category != E_ActionCategory.Skill)
                return;
            //池中已有同ID条目（存档中同ID重复=追加的额外次数）：并入窗口可用次数
            for (int i = 0; i < SkillPool.Count; ++i)
            {
                if (SkillPool[i].Config.id == actionId)
                {
                    SkillPool[i].AddExtraTime();
                    return;
                }
            }
            ActionLearnEntry entry = FindLearnEntry(actionId);
            SkillPool.Add(new ActionRuntimeEntry(action, entry != null ? entry.weightOverride : 0f));
        }

        /// <summary>
        /// 读档用：按技能账本重建特殊招式携带（习得的招式全部自动携带 无需存档逐一记录）
        /// </summary>
        public void LoadRebuildSpecials()
        {
            List<int> learnedSpecials = SkillBook.GetLearnedActionIds(E_ActionCategory.Special);
            for (int i = 0; i < learnedSpecials.Count; ++i)
            {
                ActionConfig action = TBConfigMgr.Instance.GetAction(learnedSpecials[i]);
                if (action != null && action.category == E_ActionCategory.Special)
                    SpecialPool.Add(new ActionRuntimeEntry(action));
            }
        }

        /// <summary>
        /// 读档用：脱下构造时穿上的全部初始装备（连同其属性加成 随后按存档逐件穿回）
        /// </summary>
        public void LoadClearEquips()
        {
            for (int i = 0; i < Equips.Count; ++i)
                Attributes.RemoveModifiersByKey(Equips[i]);
            Equips.Clear();
        }

        /// <summary>
        /// 读档用：直接穿上一件装备并挂上加成（不走穿戴的部位/专属/等级校验 存档允许身上空位）
        /// </summary>
        public void LoadAddEquip(EquipInstance equip)
        {
            if (equip == null || equip.Kind != E_EquipKind.Equip)
                return;
            Equips.Add(equip);
            ApplyEquipBonuses(equip, E_ModifierSource.Equip);
        }

        /// <summary>
        /// 读档用：直接穿上一件饰品并挂上加成（不走副本期间校验 重复/超上限的脏数据跳过）
        /// </summary>
        public void LoadEquipTrinket(EquipInstance trinket)
        {
            if (trinket == null || trinket.Kind != E_EquipKind.Trinket || Trinkets.Count >= MaxTrinketCount)
                return;
            for (int i = 0; i < Trinkets.Count; ++i)
                if (Trinkets[i].ConfigId == trinket.ConfigId)
                    return;
            Trinkets.Add(trinket);
            ApplyEquipBonuses(trinket, E_ModifierSource.Trinket);
        }

        #endregion
    }
}

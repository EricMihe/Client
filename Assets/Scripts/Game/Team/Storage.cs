using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 战利品背包中的一个格子
    /// 材料/贵重品按配置的组上限（TBItemConfig.maxStack）一组一组叠加 一组占一格；
    /// 消耗品不叠加 一瓶占一格；装备/饰品不可叠加 每一件都是独立实例 一件占一格
    /// </summary>
    public class LootSlot
    {
        /// <summary>本格存放的那一件装备/饰品实例（道具格为null）</summary>
        public EquipInstance Equip { get; private set; }

        /// <summary>道具配置ID（装备格为0）</summary>
        public int ItemId { get; private set; }

        /// <summary>本格当前的件数（仅材料组会大于1 装备格恒为1）</summary>
        public int Count { get; private set; }

        /// <summary>是否为装备/饰品格</summary>
        public bool IsEquip => Equip != null;

        public LootSlot(int itemId)
        {
            ItemId = itemId;
            Count = 1;
        }

        public LootSlot(EquipInstance equip)
        {
            Equip = equip;
            Count = 1;
        }

        //格内件数增减（仅供战利品背包内部叠加使用）
        internal void Modify(int delta)
        {
            Count += delta;
        }
    }

    /// <summary>
    /// 战利品背包（副本内临时背包）
    /// 按固定数量的格子存储副本内拿取的战利品（格子数全部副本通用 不随副本配置变化 见 Capacity）：
    ///   材料/贵重品 —— 按配置的组上限（TBItemConfig.maxStack）一组一组叠加 一组占一格
    ///   消耗品/装备/饰品 —— 不叠加 一件（瓶）占一格
    /// 副本挑战成功后由玩家逐格挑选带出到大厅存放（材料/消耗品入仓库 饰品入仓库饰品栏 装备入其主人的装备箱页签，
    /// 见 DungeonMgr.TakeOutLootAt/TakeOutAllLoot），撤退时未带走的内容全部丢弃；
    /// 挑战失败则全部清空
    /// </summary>
    public class LootBag
    {
        /// <summary>格子数量（固定值 全部副本通用：材料一组占一格 消耗品/装备/饰品一件占一格）</summary>
        public const int Capacity = 20000;

        //已拿取的战利品格子列表
        private List<LootSlot> slots = new List<LootSlot>();

        /// <summary>当前拿取的战利品格子列表（只读，供UI展示）</summary>
        public IReadOnlyList<LootSlot> Slots => slots;

        /// <summary>格子是否已用完（材料仍可能叠入未满的组 单件判断用 CanAddItem/CanAddEquip）</summary>
        public bool IsFull => slots.Count >= Capacity;

        /// <summary>指定道具当前是否还拿得下（材料可叠入未满的组 否则需要空格子）</summary>
        public bool CanAddItem(int itemId)
        {
            return !IsFull || FindStackableSlot(itemId) != null;
        }

        /// <summary>装备/饰品当前是否还拿得下（一件占一格 需要空格子）</summary>
        public bool CanAddEquip => !IsFull;

        /// <summary>
        /// 拿取一件道具战利品（材料优先叠入未满的组 消耗品另占一格）
        /// </summary>
        /// <returns>是否拿取成功</returns>
        public bool AddItem(int itemId)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (item == null)
                return false;
            //材料优先叠入已有的未满组（一组占一格）
            LootSlot target = FindStackableSlot(itemId);
            if (target != null)
            {
                target.Modify(1);
                Debug.Log($"[战利品] 拿取战利品[{item.name}]（叠入已有组 占用{slots.Count}/{Capacity}格）");
                return true;
            }
            if (IsFull)
            {
                Debug.Log("[战利品] 战利品背包格子已满 无法继续拿取");
                return false;
            }
            slots.Add(new LootSlot(itemId));
            Debug.Log($"[战利品] 拿取战利品[{item.name}]（占用{slots.Count}/{Capacity}格）");
            return true;
        }

        /// <summary>
        /// 拿取一件装备/饰品战利品（每一件都是独立实例 不可叠加 一件占一格）
        /// 战利品是新诞生的装备 故在此按配置新建实例（满耐久）
        /// </summary>
        /// <returns>是否拿取成功</returns>
        public bool AddEquip(int equipId)
        {
            if (IsFull)
            {
                Debug.Log("[战利品] 战利品背包格子已满 无法继续拿取");
                return false;
            }
            return AddEquip(EquipInstance.Create(equipId));
        }

        /// <summary>
        /// 拿取指定的一件装备/饰品（不叠加 一件占一格）
        /// </summary>
        /// <returns>是否拿取成功</returns>
        public bool AddEquip(EquipInstance equip)
        {
            if (equip == null)
                return false;
            if (IsFull)
            {
                Debug.Log("[战利品] 战利品背包格子已满 无法继续拿取");
                return false;
            }
            slots.Add(new LootSlot(equip));
            Debug.Log($"[战利品] 拿取战利品[{equip.Name}]（占用{slots.Count}/{Capacity}格）");
            return true;
        }

        //查找该道具可继续叠加的材料/贵重品组格子（不可叠组/无未满组返回null）
        private LootSlot FindStackableSlot(int itemId)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (!Warehouse.IsStackableType(item))
                return null;
            for (int i = 0; i < slots.Count; ++i)
            {
                if (!slots[i].IsEquip && slots[i].ItemId == itemId && slots[i].Count < item.maxStack)
                    return slots[i];
            }
            return null;
        }

        /// <summary>
        /// 取出整格内容（结算带出装备/饰品格或整组道具时使用 该格随即释出）
        /// </summary>
        /// <returns>下标非法时返回false</returns>
        public bool RemoveSlotAt(int index)
        {
            if (index < 0 || index >= slots.Count)
                return false;
            slots.RemoveAt(index);
            return true;
        }

        /// <summary>
        /// 从指定格子中取出若干件（仓库只放得下一部分材料时使用 剩下的继续留在本格）
        /// 取空后该格释出
        /// </summary>
        /// <returns>下标/件数非法时返回false</returns>
        public bool ReduceSlotAt(int index, int count)
        {
            if (index < 0 || index >= slots.Count || count <= 0)
                return false;
            LootSlot slot = slots[index];
            if (count >= slot.Count)
                return RemoveSlotAt(index);
            slot.Modify(-count);
            return true;
        }

        /// <summary>
        /// 清空战利品（副本挑战失败时所有拿取的奖励全部清空 撤退时未带走的内容一同丢弃）
        /// </summary>
        public void Clear()
        {
            slots.Clear();
        }
    }

    /// <summary>
    /// 仓库中的一组道具（占一个仓库格子）
    /// 材料按配置的组上限（TBItemConfig.maxStack）一组一组叠加 消耗品固定一组一件
    /// </summary>
    public class ItemStack
    {
        /// <summary>道具配置ID</summary>
        public int ItemId { get; private set; }

        /// <summary>本组当前叠加的件数</summary>
        public int Count { get; private set; }

        public ItemStack(int itemId, int count)
        {
            ItemId = itemId;
            Count = count;
        }

        //组内件数增减（仅供仓库内部叠加/取出使用）
        internal void Modify(int delta)
        {
            Count += delta;
        }
    }

    /// <summary>
    /// 团队仓库（大地图广场房间/大厅中的整队共用仓库）
    /// 从副本中带走的战利品全部存放于此；
    /// 标准游戏仓库实现，玩家进行需要消耗材料的动作时从这里增删查改
    /// 仓库内容分为四个标签页（按类型分页展示）：
    ///   材料 —— 战利品与锻造用料 按配置的数量上限一组一组叠加存放（见 TBItemConfig.maxStack）
    ///   消耗品（道具）—— 不叠加 一件占一格 可取出放入角色随身背包
    ///   贵重品 —— 任务/事件的凭据道具 叠加规则与材料相同 但不可丢弃/卖出（持有情况供任务目标与事件触发监测）
    ///   饰品 —— 每一件都是独立实例 不可叠加 一件占一格 可取出给角色穿戴
    /// 每个标签页独享自己的格子容量（材料每组占一格、消耗品每件占一格、饰品每件占一格 各页互不挤占），
    /// 各页容量可分别扩充（见 ExpandCapacity/ExpandTrinketCapacity），
    /// 存放的内容可丢弃（见 DiscardItem/DiscardStack/DiscardTrinket 贵重品拒绝丢弃）；
    /// 金币作为通用货币不占格 由仓库独立计数存放
    /// </summary>
    public class Warehouse
    {
        /// <summary>每个标签页的初始格子数（材料/消耗品/贵重品/饰品各自独享）</summary>
        public const int DefaultCapacity = 20000;

        /// <summary>每次扩充增加的格子数（只扩充被指定的那一页）</summary>
        public const int ExpandStep = 4;

        //一个标签页的容量账本（各页独享 互不挤占）
        private class Section
        {
            public int Capacity = DefaultCapacity;
            public int ExpandedTimes;
        }

        //仓库中的道具组列表（材料/贵重品按组上限叠加 消耗品一组即一件 三类道具混存 占格按各自类型分页计数）
        private List<ItemStack> itemStacks = new List<ItemStack>();

        //仓库中的饰品实例列表（一个元素就是一件独立的饰品 同配置的两件饰品互不相干 不叠加）
        private List<EquipInstance> trinkets = new List<EquipInstance>();

        //道具类型 -> 该类型标签页的容量账本（构造时按枚举逐页建立）
        private Dictionary<E_TBItemType, Section> itemSections = new Dictionary<E_TBItemType, Section>();

        //饰品标签页的容量账本（饰品不是道具类型 单独记账）
        private Section trinketSection = new Section();

        /// <summary>仓库全部道具内容（只读，供UI按组展示）</summary>
        public IReadOnlyList<ItemStack> ItemStacks => itemStacks;

        /// <summary>仓库中的全部饰品实例（只读，供UI展示）</summary>
        public IReadOnlyList<EquipInstance> Trinkets => trinkets;

        /// <summary>指定道具标签页当前的格子总数（初始为DefaultCapacity 每次扩充上升）</summary>
        public int GetCapacity(E_TBItemType type) => itemSections[type].Capacity;

        /// <summary>指定道具标签页的已扩充次数（供将来的扩充功能区按次数递增计价）</summary>
        public int GetExpandedTimes(E_TBItemType type) => itemSections[type].ExpandedTimes;

        /// <summary>指定道具标签页已占用的格子数（该类型的组数 材料/贵重品一组一格 消耗品一件一格）</summary>
        public int GetUsedSlots(E_TBItemType type)
        {
            int count = 0;
            for (int i = 0; i < itemStacks.Count; ++i)
            {
                TBItemConfig item = TBConfigMgr.Instance.GetItem(itemStacks[i].ItemId);
                if (item != null && item.type == type)
                    ++count;
            }
            return count;
        }

        /// <summary>指定道具标签页剩余的空格子数</summary>
        public int GetFreeSlots(E_TBItemType type)
        {
            int free = GetCapacity(type) - GetUsedSlots(type);
            return free > 0 ? free : 0;
        }

        /// <summary>指定道具标签页的格子是否已占满（材料/贵重品仍可能叠入未满的组 单件判断用 CanAddItem）</summary>
        public bool IsSectionFull(E_TBItemType type) => GetUsedSlots(type) >= GetCapacity(type);

        /// <summary>饰品标签页当前的格子总数</summary>
        public int TrinketCapacity => trinketSection.Capacity;

        /// <summary>饰品标签页的已扩充次数</summary>
        public int TrinketExpandedTimes => trinketSection.ExpandedTimes;

        /// <summary>饰品标签页已占用的格子数（一件一格）</summary>
        public int TrinketUsedSlots => trinkets.Count;

        /// <summary>饰品标签页剩余的空格子数</summary>
        public int TrinketFreeSlots => TrinketCapacity > TrinketUsedSlots ? TrinketCapacity - TrinketUsedSlots : 0;

        /// <summary>金币数量（通用货币 不占道具格 仓库中唯一按数量计数存放的内容）</summary>
        public int Gold { get; private set; }

        /// <summary>道具存入仓库时广播（参数：道具配置ID/实际存入件数 供事件系统上报"道具入库"等 仓库不关心谁在听）</summary>
        public event Action<int, int> OnItemAdded;

        /// <summary>道具离开仓库时广播（参数：道具配置ID/实际离开件数 消耗/卖出/交付扣除/丢弃都算 供事件系统上报"道具出库"）</summary>
        public event Action<int, int> OnItemRemoved;

        /// <summary>获得货币时广播（参数：本次获得的金额 供事件系统累计"共获得多少货币"）</summary>
        public event Action<int> OnGoldGained;

        /// <summary>花出货币时广播（参数：本次花出的金额 供事件系统累计"共花出多少货币"）</summary>
        public event Action<int> OnGoldSpent;

        /// <summary>饰品存入仓库饰品栏时广播（参数：饰品配置ID）</summary>
        public event Action<int> OnTrinketAdded;

        /// <summary>饰品离开仓库饰品栏时广播（参数：饰品配置ID 穿戴/卖出/丢弃都算）</summary>
        public event Action<int> OnTrinketRemoved;

        public Warehouse()
        {
            //按道具类型逐页建立独享的容量账本（材料/消耗品/贵重品各一页）
            foreach (E_TBItemType type in Enum.GetValues(typeof(E_TBItemType)))
                itemSections[type] = new Section();
        }

        /// <summary>
        /// 扩充指定道具标签页的格子（只扩充这一页 其它页不受影响）
        /// 本接口只负责提升容量，扩充的代价（金币/材料）由调用方自行扣除，
        /// 待日后在类似商店的扩充功能区中接入计价（可按各页的 GetExpandedTimes 递增）
        /// </summary>
        /// <returns>是否扩充成功</returns>
        public bool ExpandCapacity(E_TBItemType type, int addSlots = ExpandStep)
        {
            if (addSlots <= 0)
                return false;
            Section section = itemSections[type];
            section.Capacity += addSlots;
            ++section.ExpandedTimes;
            Debug.Log($"[仓库] [{SectionName(type)}]页扩充{addSlots}格 当前占用{GetUsedSlots(type)}/{section.Capacity}（已扩充{section.ExpandedTimes}次）");
            return true;
        }

        /// <summary>
        /// 扩充饰品标签页的格子（扩充代价同样由调用方自行扣除）
        /// </summary>
        /// <returns>是否扩充成功</returns>
        public bool ExpandTrinketCapacity(int addSlots = ExpandStep)
        {
            if (addSlots <= 0)
                return false;
            trinketSection.Capacity += addSlots;
            ++trinketSection.ExpandedTimes;
            Debug.Log($"[仓库] [饰品]页扩充{addSlots}格 当前占用{TrinketUsedSlots}/{TrinketCapacity}（已扩充{TrinketExpandedTimes}次）");
            return true;
        }

        /// <summary>指定道具是否按组叠加存放（材料/贵重品按 maxStack 叠组 其余类型不叠加）</summary>
        public static bool IsStackableType(TBItemConfig item)
        {
            if (item == null || item.maxStack <= 1)
                return false;
            return item.type == E_TBItemType.Material || item.type == E_TBItemType.Valuable;
        }

        //标签页的中文名（日志展示用）
        private static string SectionName(E_TBItemType type)
        {
            switch (type)
            {
                case E_TBItemType.Material: return "材料";
                case E_TBItemType.Valuable: return "贵重品";
                default: return "消耗品";
            }
        }

        /// <summary>查：指定道具当前是否还存得下（材料/贵重品可叠入未满的组不占新格 否则所属标签页需要空格子）</summary>
        public bool CanAddItem(int itemId)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (item == null)
                return false;
            return !IsSectionFull(item.type) || FindStackableStack(itemId) != null;
        }

        /// <summary>查：饰品当前是否还存得下（一件占一格 饰品页需要空格子）</summary>
        public bool CanAddTrinket => TrinketUsedSlots < TrinketCapacity;

        /// <summary>
        /// 增加金币（收支入口在 TeamMgr.AddGold/SpendGold 统一管理）
        /// </summary>
        public void AddGold(int count)
        {
            if (count <= 0)
                return;
            Gold += count;
            OnGoldGained?.Invoke(count);
            //货币是所有金币变动的唯一底层出入口（连绕过 TeamMgr 的 EventChangeExecutor 也走这里）故在此统一广播 UI 刷新 见 RightPanel 订阅
            EventCenter.Instance.EventTrigger(WorldEventType.MoneyChange);
        }

        /// <summary>
        /// 消耗金币
        /// </summary>
        /// <returns>金币不足时返回false 且不做任何扣除</returns>
        public bool SpendGold(int count)
        {
            if (count <= 0 || Gold < count)
                return false;
            Gold -= count;
            OnGoldSpent?.Invoke(count);
            EventCenter.Instance.EventTrigger(WorldEventType.MoneyChange);
            return true;
        }

        /// <summary>
        /// 增：存入指定数量的道具
        /// 材料/贵重品按配置的组上限（TBItemConfig.maxStack）优先叠入未满的组（不占新格） 满组后另起新组占一格；
        /// 消耗品不叠加 每件各占一格；
        /// 所属标签页的格子不够时能存多少存多少 剩下的存不进去（各页独享容量 互不挤占）
        /// </summary>
        /// <returns>实际存入的件数（小于count说明该页格子不够）</returns>
        public int AddItem(int itemId, int count = 1, bool notify = true)
        {
            TBItemConfig config = TBConfigMgr.Instance.GetItem(itemId);
            if (config == null)
                return 0;
            int stored = 0;
            for (int n = 0; n < count; ++n)
            {
                //优先叠入已有的未满组（不消耗新格子）
                ItemStack target = FindStackableStack(itemId);
                if (target != null)
                {
                    target.Modify(1);
                    ++stored;
                    continue;
                }
                //需要另起一组：所属标签页没有空格子就存不下了
                if (IsSectionFull(config.type))
                {
                    Debug.Log($"[仓库] [{SectionName(config.type)}]页格子已满（{GetUsedSlots(config.type)}/{GetCapacity(config.type)}） [{ItemName(itemId)}]还有{count - stored}件无处存放");
                    break;
                }
                itemStacks.Add(new ItemStack(itemId, 1));
                ++stored;
            }
            //实际存入了才广播（一次入库只播一次 携带实际件数）
            if (stored > 0 && notify)
                OnItemAdded?.Invoke(itemId, stored);
            return stored;
        }

        //查找该道具可继续叠加的未满组（材料/贵重品按 maxStack 叠组 不可叠组/无未满组返回null）
        private ItemStack FindStackableStack(int itemId)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (!IsStackableType(item))
                return null;
            for (int i = 0; i < itemStacks.Count; ++i)
            {
                if (itemStacks[i].ItemId == itemId && itemStacks[i].Count < item.maxStack)
                    return itemStacks[i];
            }
            return null;
        }

        //道具名称（日志展示用 配置缺失时回退为ID）
        private string ItemName(int itemId)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            return item != null ? item.name : itemId.ToString();
        }

        /// <summary>
        /// 删：取出/消耗一件道具（从最后一个匹配的组中取出 组空后移除该组）
        /// </summary>
        /// <returns>仓库中没有该道具时返回false</returns>
        public bool RemoveItem(int itemId, bool notify = true)
        {
            for (int i = itemStacks.Count - 1; i >= 0; --i)
            {
                if (itemStacks[i].ItemId != itemId)
                    continue;
                itemStacks[i].Modify(-1);
                if (itemStacks[i].Count <= 0)
                    itemStacks.RemoveAt(i);
                //出库是单件粒度广播（RemoveItems 按件数多次调本方法 事实计数自然累加出总件数）
                if (notify) OnItemRemoved?.Invoke(itemId, 1);
                return true;
            }
            return false;
        }

        /// <summary>
        /// 删：一次消耗指定件数的同一道具（升级/合成/保养扣材料用）
        /// 持有总件数不足时不做任何扣除（避免扣一半失败）
        /// </summary>
        /// <returns>是否扣除成功</returns>
        public bool RemoveItems(int itemId, int count, bool notify = true)
        {
            if (count <= 0)
                return true;
            if (GetCount(itemId) < count)
                return false;
            for (int n = 0; n < count; ++n)
                RemoveItem(itemId, notify);
            return true;
        }

        /// <summary>
        /// 查：获取指定道具的持有总件数（跨组累计）
        /// </summary>
        public int GetCount(int itemId)
        {
            int count = 0;
            for (int i = 0; i < itemStacks.Count; ++i)
                if (itemStacks[i].ItemId == itemId)
                    count += itemStacks[i].Count;
            return count;
        }

        /// <summary>
        /// 筛：按道具类型筛选仓库道具（材料/消耗品分类展示用）
        /// </summary>
        /// <returns>符合类型的道具组列表（材料一组一格 消耗品一组即一件）</returns>
        public List<ItemStack> GetItemsByType(E_TBItemType type)
        {
            List<ItemStack> result = new List<ItemStack>();
            for (int i = 0; i < itemStacks.Count; ++i)
            {
                TBItemConfig item = TBConfigMgr.Instance.GetItem(itemStacks[i].ItemId);
                if (item != null && item.type == type)
                    result.Add(itemStacks[i]);
            }
            return result;
        }

        /// <summary>
        /// 存入一件新的饰品（按配置新建实例 不叠加 一个元素一件）
        /// </summary>
        /// <returns>是否存入成功（非饰品类装备拒绝存入）</returns>
        public bool AddTrinket(int equipId)
        {
            return AddTrinket(EquipInstance.Create(equipId));
        }

        /// <summary>
        /// 存入指定的一件饰品实例（角色卸下的饰品带着它自己的运行时状态回到仓库）
        /// </summary>
        /// <returns>是否存入成功（非饰品类装备/格子已满都拒绝存入）</returns>
        public bool AddTrinket(EquipInstance trinket, bool notify = true)
        {
            if (trinket == null || trinket.Kind != E_EquipKind.Trinket)
            {
                Debug.Log("[仓库] 只有饰品可以存入仓库饰品栏");
                return false;
            }
            //一件饰品占一格 饰品页没有空格子就存不下
            if (!CanAddTrinket)
            {
                Debug.Log($"[仓库] [饰品]页格子已满（{TrinketUsedSlots}/{TrinketCapacity}） 饰品[{trinket.Name}]无处存放");
                return false;
            }
            trinkets.Add(trinket);
            Debug.Log($"[仓库] 饰品[{trinket.Name}]存入仓库（占用{TrinketUsedSlots}/{TrinketCapacity}格）");
            if (notify) OnTrinketAdded?.Invoke(trinket.ConfigId);
            return true;
        }

        /// <summary>
        /// 取出指定的那一件饰品（按实例移除 同配置的其它饰品不受影响）
        /// </summary>
        /// <returns>仓库中没有这一件饰品时返回false</returns>
        public bool RemoveTrinket(EquipInstance trinket, bool notify = true)
        {
            if (trinket == null || !trinkets.Remove(trinket))
                return false;
            if (notify) OnTrinketRemoved?.Invoke(trinket.ConfigId);
            return true;
        }

        #region 丢弃（丢弃的内容直接销毁 不可找回 释出占用的格子 贵重品是任务/事件凭据一律拒绝丢弃）

        /// <summary>
        /// 丢弃一件道具（从最后一个匹配的组中丢一件 组空后释出格子 贵重品不可丢弃）
        /// </summary>
        /// <returns>仓库中没有该道具/该道具是贵重品时返回false</returns>
        public bool DiscardItem(int itemId)
        {
            if (!CanDiscard(itemId))
                return false;
            if (!RemoveItem(itemId))
                return false;
            Debug.Log($"[仓库] 丢弃[{ItemName(itemId)}]x1");
            return true;
        }

        /// <summary>
        /// 丢弃整组道具（材料一次清掉一整组 直接释出这一格 贵重品不可丢弃）
        /// </summary>
        /// <returns>仓库中没有这一组/该组是贵重品时返回false</returns>
        public bool DiscardStack(ItemStack stack)
        {
            if (stack == null || !CanDiscard(stack.ItemId))
                return false;
            if (!itemStacks.Remove(stack))
                return false;
            Debug.Log($"[仓库] 丢弃整组[{ItemName(stack.ItemId)}]x{stack.Count}");
            OnItemRemoved?.Invoke(stack.ItemId, stack.Count);
            return true;
        }

        /// <summary>
        /// 丢弃指定的那一件饰品（按实例丢弃 同配置的其它饰品不受影响）
        /// </summary>
        /// <returns>仓库中没有这一件饰品时返回false</returns>
        public bool DiscardTrinket(EquipInstance trinket)
        {
            if (!RemoveTrinket(trinket))
                return false;
            Debug.Log($"[仓库] 丢弃饰品[{trinket.Name}]（占用{TrinketUsedSlots}/{TrinketCapacity}格）");
            return true;
        }

        //丢弃门槛：贵重品是任务/事件的凭据 丢掉会断掉监测链 一律拒绝
        private bool CanDiscard(int itemId)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (item != null && item.type == E_TBItemType.Valuable)
            {
                Debug.Log($"[仓库] [{item.name}]是贵重品 不可丢弃");
                return false;
            }
            return true;
        }

        #endregion

        /// <summary>
        /// 清空仓库全部内容（道具/饰品/金币 已扩充的容量不因清空而回退）
        /// </summary>
        public void Clear()
        {
            itemStacks.Clear();
            trinkets.Clear();
            Gold = 0;
        }

        #region 存档读档支持（读档用 由 SaveMgr 调用 不走正常增删入口 不广播入库事件）

        /// <summary>
        /// 读档用：清空全部内容并直接写入金币（各标签页容量随后由 LoadSection/LoadTrinketSection 逐页写入）
        /// </summary>
        public void LoadReset(int gold)
        {
            itemStacks.Clear();
            trinkets.Clear();
            foreach (var pair in itemSections)
            {
                pair.Value.Capacity = DefaultCapacity;
                pair.Value.ExpandedTimes = 0;
            }
            trinketSection.Capacity = DefaultCapacity;
            trinketSection.ExpandedTimes = 0;
            Gold = gold > 0 ? gold : 0;
        }

        /// <summary>
        /// 读档用：直接写入指定道具标签页的容量/扩充次数（不走扩充计价与日志）
        /// </summary>
        public void LoadSection(E_TBItemType type, int capacity, int expandedTimes)
        {
            Section section = itemSections[type];
            section.Capacity = capacity > 0 ? capacity : DefaultCapacity;
            section.ExpandedTimes = expandedTimes > 0 ? expandedTimes : 0;
        }

        /// <summary>
        /// 读档用：直接写入饰品标签页的容量/扩充次数
        /// </summary>
        public void LoadTrinketSection(int capacity, int expandedTimes)
        {
            trinketSection.Capacity = capacity > 0 ? capacity : DefaultCapacity;
            trinketSection.ExpandedTimes = expandedTimes > 0 ? expandedTimes : 0;
        }

        /// <summary>
        /// 读档用：按存档原样补回一组道具（保持存档时的叠组布局 不广播 OnItemAdded 避免读档误触发事件）
        /// </summary>
        public void LoadItemStack(int itemId, int count)
        {
            if (itemId == 0 || count <= 0)
                return;
            itemStacks.Add(new ItemStack(itemId, count));
        }

        /// <summary>
        /// 读档用：直接放回一件饰品实例（不做格子容量校验 存档数据以保存时为准）
        /// </summary>
        public void LoadTrinket(EquipInstance trinket)
        {
            if (trinket != null && trinket.Kind == E_EquipKind.Trinket)
                trinkets.Add(trinket);
        }

        #endregion
    }

    /// <summary>
    /// 装备箱（大厅中与仓库并列的另一处存放功能）
    /// 与仓库机制类似 但存放的不是道具/饰品 而是各角色的装备（E_EquipKind.Equip 细分为武器与服装）：
    ///   每一件装备都是不可叠加的独立实例（同配置的两把剑也是两件互不相干的装备 各自有自己的耐久）；
    ///   按角色分页签 每个页签只存放对应角色专属的装备（区分每个角色专属的装备）；
    ///   当有新的角色解锁（加入团队）时添加该角色的新页签；
    ///   每个角色页签独享自己的格子容量（一件装备占一格 各页签互不挤占），
    ///     各页签容量可分别扩充（见 ExpandCapacity），箱内装备可丢弃（见 DiscardEquip）；
    ///   点击箱内装备可与该角色当前穿戴的同部位装备进行更换（武器只能换武器 服装只能换服装），
    ///   换下的装备代替新穿上的装备的位置放回箱内（格子原位互换 总占用不变 见 TeamMgr.SwapEquipWithBox）；
    ///   身上的装备也可完全脱下存入页签（见 TeamMgr.UnequipEquipToBox），空出的部位可从箱内再穿上（见 TeamMgr.EquipFromBox）；
    ///   穿在身上的装备不能直接保养/升级改造：商家只受理箱内装备（见 VendorInstance.GetServiceableEquips）
    /// </summary>
    public class EquipBox
    {
        /// <summary>每个角色页签的初始格子数（各页签独享）</summary>
        public const int DefaultCapacity = 20000;

        /// <summary>每次扩充增加的格子数（只扩充被指定的那一页签）</summary>
        public const int ExpandStep = 2;

        //一个角色页签（存放的装备列表 + 独享的容量账本）
        private class Tab
        {
            public List<EquipInstance> Equips = new List<EquipInstance>();
            public int Capacity = DefaultCapacity;
            public int ExpandedTimes;
        }

        //角色单位配置ID -> 该角色的页签（装备不叠加 一个元素就是一件独立的装备）
        private Dictionary<int, Tab> tabs = new Dictionary<int, Tab>();

        /// <summary>装备存入装备箱时广播（参数：所属角色单位配置ID/装备配置ID 供事件系统上报"装备入库" 装备箱不关心谁在听）</summary>
        public event Action<int, int> OnEquipAdded;

        /// <summary>装备离开装备箱时广播（参数：所属角色单位配置ID/装备配置ID 穿戴/卖出/改造扣除/丢弃都算）</summary>
        public event Action<int, int> OnEquipRemoved;

        //页签的角色顺序（按解锁顺序排列 供UI依次展示）
        private List<int> tabUnitIds = new List<int>();

        /// <summary>已开启页签的角色单位配置ID列表（只读 按解锁顺序）</summary>
        public IReadOnlyList<int> TabUnitIds => tabUnitIds;

        //空页签兜底（角色页签不存在时返回 避免调用方判空）
        private static readonly List<EquipInstance> emptyTab = new List<EquipInstance>();

        /// <summary>指定角色页签当前的格子总数（初始为DefaultCapacity 每次扩充上升 页签不存在返回0）</summary>
        public int GetCapacity(int unitId)
        {
            return tabs.TryGetValue(unitId, out Tab tab) ? tab.Capacity : 0;
        }

        /// <summary>指定角色页签的已扩充次数（供将来的扩充功能区按次数递增计价）</summary>
        public int GetExpandedTimes(int unitId)
        {
            return tabs.TryGetValue(unitId, out Tab tab) ? tab.ExpandedTimes : 0;
        }

        /// <summary>指定角色页签已占用的格子数（页签内的装备件数）</summary>
        public int GetUsedSlots(int unitId)
        {
            return tabs.TryGetValue(unitId, out Tab tab) ? tab.Equips.Count : 0;
        }

        /// <summary>指定角色页签剩余的空格子数</summary>
        public int GetFreeSlots(int unitId)
        {
            int free = GetCapacity(unitId) - GetUsedSlots(unitId);
            return free > 0 ? free : 0;
        }

        /// <summary>指定角色页签的格子是否已占满（换装是原位互换 不受此限）</summary>
        public bool IsTabFull(int unitId) => GetUsedSlots(unitId) >= GetCapacity(unitId);

        /// <summary>查：指定角色页签当前是否还能存入一件装备（一件占一格 该页签需要空格子 页签不存在返回false）</summary>
        public bool CanAddEquip(int unitId)
        {
            return tabs.ContainsKey(unitId) && !IsTabFull(unitId);
        }

        /// <summary>
        /// 扩充指定角色页签的格子（只扩充这一页签 其它角色不受影响）
        /// 本接口只负责提升容量，扩充的代价（金币/材料）由调用方自行扣除，
        /// 待日后在类似商店的扩充功能区中接入计价（可按各页签的 GetExpandedTimes 递增）
        /// </summary>
        /// <returns>是否扩充成功（页签不存在返回false）</returns>
        public bool ExpandCapacity(int unitId, int addSlots = ExpandStep)
        {
            if (addSlots <= 0 || !tabs.TryGetValue(unitId, out Tab tab))
                return false;
            tab.Capacity += addSlots;
            ++tab.ExpandedTimes;
            Debug.Log($"[装备箱] 页签{unitId}扩充{addSlots}格 当前占用{tab.Equips.Count}/{tab.Capacity}（已扩充{tab.ExpandedTimes}次）");
            return true;
        }

        /// <summary>
        /// 为新解锁的角色添加装备箱页签（已存在时忽略 新页签按默认容量开格）
        /// </summary>
        public void AddTab(int unitId)
        {
            if (tabs.ContainsKey(unitId))
                return;
            tabs[unitId] = new Tab();
            tabUnitIds.Add(unitId);
        }

        /// <summary>
        /// 查：指定角色的页签是否已开启（该角色是否已解锁加入团队）
        /// </summary>
        public bool HasTab(int unitId)
        {
            return tabs.ContainsKey(unitId);
        }

        /// <summary>
        /// 获取指定角色页签内的全部装备实例（只读，供UI展示；页签不存在返回空列表）
        /// </summary>
        public IReadOnlyList<EquipInstance> GetEquips(int unitId)
        {
            return tabs.TryGetValue(unitId, out Tab tab) ? tab.Equips : emptyTab;
        }

        /// <summary>
        /// 按配置新建一件装备存入指定角色的页签（商店购入/合成/战利品入箱等新装备诞生处使用）
        /// </summary>
        /// <returns>是否存入成功</returns>
        public bool AddEquip(int unitId, int equipId)
        {
            return AddEquip(unitId, EquipInstance.Create(equipId));
        }

        /// <summary>
        /// 存入指定的一件装备实例到指定角色的页签
        /// 规则：仅限装备类（饰品/道具不入装备箱）；专属装备只能存入其对应角色的页签；该页签格子已满时存不下
        /// </summary>
        /// <returns>是否存入成功</returns>
        public bool AddEquip(int unitId, EquipInstance equip, bool notify = true)
        {
            if (!tabs.TryGetValue(unitId, out Tab tab))
            {
                Debug.Log($"[装备箱] 角色页签不存在 unitId={unitId}");
                return false;
            }
            if (equip == null || equip.Kind != E_EquipKind.Equip)
            {
                Debug.Log("[装备箱] 只有装备可以存入装备箱");
                return false;
            }
            //专属校验：装备没有通用机制 每件装备只能进它主人的页签
            if (equip.OwnerUnitId != unitId)
            {
                Debug.Log($"[装备箱] [{equip.Name}]是其它角色的专属装备 不能存入该页签");
                return false;
            }
            //一件装备占一格 页签容量独享 该页占满则存不下
            if (tab.Equips.Count >= tab.Capacity)
            {
                Debug.Log($"[装备箱] 该角色页签格子已满（{tab.Equips.Count}/{tab.Capacity}） [{equip.Name}]无处存放");
                return false;
            }
            tab.Equips.Add(equip);
            Debug.Log($"[装备箱] 装备[{equip.Name}]存入页签（占用{tab.Equips.Count}/{tab.Capacity}格）");
            if (notify) OnEquipAdded?.Invoke(unitId, equip.ConfigId);
            return true;
        }

        /// <summary>
        /// 获取指定角色页签内指定格子的那一件装备（下标非法返回null）
        /// </summary>
        public EquipInstance GetEquipAt(int unitId, int index)
        {
            IReadOnlyList<EquipInstance> list = GetEquips(unitId);
            if (index < 0 || index >= list.Count)
                return null;
            return list[index];
        }

        /// <summary>
        /// 用另一件装备替换指定格子内的装备（穿戴互换用：换下的装备代替新穿上装备的位置放回箱内）
        /// </summary>
        /// <returns>是否替换成功（页签/下标非法返回false）</returns>
        public bool ReplaceAt(int unitId, int index, EquipInstance equip)
        {
            if (equip == null || !tabs.TryGetValue(unitId, out Tab tab) || index < 0 || index >= tab.Equips.Count)
                return false;
            //原位互换：本格原有的那件离箱（被穿上） 换下的那件入箱
            EquipInstance old = tab.Equips[index];
            tab.Equips[index] = equip;
            if (old != null)
                OnEquipRemoved?.Invoke(unitId, old.ConfigId);
            OnEquipAdded?.Invoke(unitId, equip.ConfigId);
            return true;
        }

        /// <summary>
        /// 移除指定角色页签内指定格子的装备（升级改造扣除原装备、卖出装备时使用）
        /// </summary>
        /// <returns>被移除的那一件装备（页签/下标非法返回null）</returns>
        public EquipInstance RemoveAt(int unitId, int index)
        {
            if (!tabs.TryGetValue(unitId, out Tab tab) || index < 0 || index >= tab.Equips.Count)
                return null;
            EquipInstance equip = tab.Equips[index];
            tab.Equips.RemoveAt(index);
            OnEquipRemoved?.Invoke(unitId, equip.ConfigId);
            return equip;
        }

        /// <summary>
        /// 移除指定角色页签内的那一件指定装备（按实例移除 同配置的其它装备不受影响）
        /// </summary>
        /// <returns>页签内没有这一件装备时返回false</returns>
        public bool RemoveEquip(int unitId, EquipInstance equip, bool notify = true)
        {
            if (equip == null || !tabs.TryGetValue(unitId, out Tab tab))
                return false;
            if (!tab.Equips.Remove(equip))
                return false;
            if (notify) OnEquipRemoved?.Invoke(unitId, equip.ConfigId);
            return true;
        }

        /// <summary>
        /// 丢弃指定角色页签内的那一件装备（直接销毁 不可找回 释出占用的格子）
        /// 丢弃的就是点中的那一件（连带它自己的耐久一同消失） 同配置的其它装备不受影响
        /// </summary>
        /// <returns>页签内没有这一件装备时返回false</returns>
        public bool DiscardEquip(int unitId, EquipInstance equip)
        {
            if (!RemoveEquip(unitId, equip))
                return false;
            Debug.Log($"[装备箱] 丢弃装备[{equip.Name}]（占用{GetUsedSlots(unitId)}/{GetCapacity(unitId)}格）");
            return true;
        }

        /// <summary>
        /// 清空装备箱全部内容（页签与装备 已扩充的容量不因清空而回退）
        /// </summary>
        public void Clear()
        {
            tabs.Clear();
            tabUnitIds.Clear();
        }

        #region 存档读档支持（读档用 由 SaveMgr 调用 不走正常存入校验）

        /// <summary>
        /// 读档用：清空全部页签（页签随后由 LoadTab + LoadEquip 逐个重建）
        /// </summary>
        public void LoadReset()
        {
            tabs.Clear();
            tabUnitIds.Clear();
        }

        /// <summary>
        /// 读档用：重建一个角色页签并直接写入其容量/扩充次数（页签已存在时只覆盖容量账本）
        /// </summary>
        public void LoadTab(int unitId, int capacity, int expandedTimes)
        {
            AddTab(unitId);
            Tab tab = tabs[unitId];
            tab.Capacity = capacity > 0 ? capacity : DefaultCapacity;
            tab.ExpandedTimes = expandedTimes > 0 ? expandedTimes : 0;
        }

        /// <summary>
        /// 读档用：直接把一件装备实例放回指定角色页签（不做容量/专属校验 存档数据以保存时为准）
        /// </summary>
        public void LoadEquip(int unitId, EquipInstance equip)
        {
            if (equip == null)
                return;
            AddTab(unitId);
            tabs[unitId].Equips.Add(equip);
        }

        #endregion
    }
}

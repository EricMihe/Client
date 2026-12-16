using System;
using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 当前所在商店提供的功能集合（位标记 一家商店可同时提供多种功能）
    /// 全部由商家自己的配置推导得出（见 VendorInstance.ShopFunctions）不再单独配置也不单独存一份状态
    /// TitlePanel 按此集合决定进入该商店功能区后显示哪些功能页签
    /// </summary>
    [Flags]
    public enum E_ShopFunction
    {
        /// <summary>无功能（大厅等普通场景）</summary>
        None = 0,
        /// <summary>贩卖装备</summary>
        SellEquipment = 1 << 0,
        /// <summary>贩卖饰品</summary>
        SellAccessory = 1 << 1,
        /// <summary>贩卖道具（消耗品）</summary>
        SellConsumable = 1 << 2,
        /// <summary>贩卖材料</summary>
        SellMaterial = 1 << 3,
        /// <summary>锻造装备（选择要锻造的装备）</summary>
        ForgeEquipment = 1 << 4,
        /// <summary>添加锻造材料</summary>
        ForgeMaterial = 1 << 5,
        /// <summary>修复装备（保养）</summary>
        FixEquipment = 1 << 6,
    }

    /// <summary>
    /// 锻造队列（锻造功能场景中的临时中转：存放已放入的一件装备与逐次添加的材料）
    /// 装备与材料不分先后（升级改造两者都要 合成只需要材料）；
    /// 装备只能放一件（放入后“选装备”页签即隐藏 再放则替换出旧的） 材料就位后由场景侧调起锻造结算
    /// </summary>
    public partial class ForgeQueue
    {
        //队列中的一件装备（连同它的归属角色页签与格子下标 便于结算时回写）
        private EquipInstance equip;
        private int equipOwnerUnitId;
        private int equipBoxIndex;

        //队列中的材料（道具配置ID → 已添加件数）
        private readonly Dictionary<int, int> materials = new Dictionary<int, int>();

        /// <summary>队列内容变化时广播（供UI刷新页签可用状态）</summary>
        public event Action OnChanged;

        /// <summary>队列中是否已放入装备（材料页签的开放条件）</summary>
        public bool HasEquip => equip != null;

        /// <summary>队列中的装备（无则null）</summary>
        public EquipInstance Equip => equip;

        /// <summary>队列中装备归属角色的单位配置ID</summary>
        public int EquipOwnerUnitId => equipOwnerUnitId;

        /// <summary>队列中装备取出时在装备箱页签内的原格子下标</summary>
        public int EquipBoxIndex => equipBoxIndex;

        /// <summary>队列中的材料（只读 道具配置ID → 件数）</summary>
        public IReadOnlyDictionary<int, int> Materials => materials;

        /// <summary>放入一件装备（从装备箱取出后调用 队列中已有装备时替换返回旧的）</summary>
        /// <returns>被替换出的旧装备（无替换返回null）</returns>
        public EquipInstance AddEquip(EquipInstance instance, int ownerUnitId, int boxIndex)
        {
            if (equip != null)
                throw new InvalidOperationException("请先回收已投放的装备或饰品");
            EquipInstance old = equip;
            equip = instance;
            equipOwnerUnitId = ownerUnitId;
            equipBoxIndex = boxIndex;
            Changed();
            return old;
        }

        /// <summary>添加一份材料</summary>
        public void AddMaterial(int itemId, int count = 1)
        {
            if (itemId == 0 || count <= 0)
                return;
            materials.TryGetValue(itemId, out int current);
            materials[itemId] = current + count;
            Changed();
        }

        /// <summary>取走队列中的装备（锻造结算/离开场景返还时使用）</summary>
        public EquipInstance TakeEquip()
        {
            EquipInstance result = equip;
            equip = null;
            equipOwnerUnitId = 0;
            equipBoxIndex = -1;
            Changed();
            return result;
        }

        /// <summary>清空队列（离开锻造场景未结算时 内容返还由调用方处理）</summary>
        public void Clear()
        {
            equip = null;
            equipOwnerUnitId = 0;
            equipBoxIndex = -1;
            materials.Clear();
            output = null;
            Changed();
        }
    }

    /// <summary>
    /// 全局运行时临时状态（不入存档 读档/开新游戏后由流程重置）
    /// </summary>
    public static class GameRuntime
    {
        /// <summary>
        /// 当前派遣队伍选中的团队成员下标（进入副本时以此组建小队 至多3人 见 TeamMgr.DispatchCount）
        /// </summary>
        public static List<int> DispatchIndices { get; } = new List<int>();

        /// <summary>
        /// 当前处于“暂时离队（待命）”状态的团队成员下标
        /// 与 DispatchIndices 互斥：在角色面板点 standby 从派遣名单退下后进入待命（仅UI状态展示用 不影响团队名册）
        /// </summary>
        public static List<int> StandbyIndices { get; } = new List<int>();

        /// <summary>
        /// 当前所在商店提供的功能集合（大厅为None 由当前商家的配置推导得出）
        /// </summary>
        public static E_ShopFunction CurrentShopFunctions => VendorMgr.Instance.GetShopFunctions(CurrentVendorId);

        /// <summary>
        /// 当前所在商店的收购台（大厅为null 同样由当前商家推导得出）
        /// RightPanel的卖出行为只在此不为null且启用时可用
        /// </summary>
        public static TradeCounter CurrentTradeCounter => VendorMgr.Instance.GetTradeCounter(CurrentVendorId);

        //当前商家的存储位（CurrentVendorId 的 setter 要在值变化时广播 故不能用自动属性）
        private static int currentVendorId;

        /// <summary>
        /// 当前所在的商家配置ID（进入商店功能区时写入 退出时归零 0表示不在任何商家处）
        /// 上面两项功能集合与收购台都由它推导 故进入流程只需写这一个值；
        /// 值发生变化时广播 E_ShopContextChange：TitlePanel 的页签集合就是本值的镜像 由状态侧广播、UI侧订阅重算，
        /// 于是所有写入方（SceneTravel 进商店功能区 / TitlePanel 退出回大厅 / Reset）都不必认识任何面板 也不会漏刷页签
        /// </summary>
        public static int CurrentVendorId
        {
            get { return currentVendorId; }
            set
            {
                //值没变就不广播：避免反复写同一个商家时无谓地重算一遍页签
                if (currentVendorId == value)
                    return;
                currentVendorId = value;
                if (!SaveMgr.Instance.IsRestoring)
                    EventCenter.Instance.EventTrigger(WorldEventType.E_ShopContextChange);
            }
        }

        /// <summary>锻造队列（锻造功能场景使用）</summary>
        public static ForgeQueue ForgeQueue { get; } = new ForgeQueue();

        /// <summary>玩家已通过交互物打开投放页签；离场时关闭。</summary>
        public static bool ForgeTabsOpen { get; set; }

        /// <summary>清空全部临时状态（整体替换游戏状态时调用）</summary>
        public static void Reset()
        {
            DispatchIndices.Clear();
            StandbyIndices.Clear();
            CurrentVendorId = 0;
            ForgeTabsOpen = false;
            ForgeQueue.Clear();
        }
    }
}

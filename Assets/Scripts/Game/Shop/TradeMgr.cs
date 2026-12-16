using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 收购台（把商家的收购能力抽成统一形态：商家名 + 收购折扣）
    /// 任何商家都可以开设收购台，玩家在商家处卖出仓库与装备箱中的东西
    /// </summary>
    public class TradeCounter
    {
        /// <summary>商家名称（展示与日志用）</summary>
        public string VendorName { get; private set; }

        /// <summary>收购折扣百分比（出价 = 配置售价 × 此百分比；≤0 表示该商家不收购）</summary>
        public int BuyRate { get; private set; }

        public TradeCounter(string vendorName, int buyRate)
        {
            VendorName = vendorName;
            BuyRate = buyRate;
        }

        /// <summary>本商家是否收购玩家的东西</summary>
        public bool Enabled => BuyRate > 0;

        /// <summary>取商家的收购台</summary>
        public static TradeCounter For(VendorConfig config)
        {
            return config == null ? null : new TradeCounter(config.name, config.buyRate);
        }
    }

    /// <summary>
    /// 交易管理器（卖出功能）
    /// 玩家可在各商家处卖出仓库中的道具/饰品与装备箱中的装备，
    /// 出价 = 配置售价 × 该商家的收购折扣（装备再按这一件自己的当前耐久比例折算 越破损越不值钱）；
    /// 卖出成功即从存放处移除并入账金币
    /// </summary>
    public class TradeMgr : BaseManager<TradeMgr>
    {
        private TradeMgr() { }

        #region 出价

        /// <summary>
        /// 查：商家对一件道具的出价（不收购/无售价配置返回0）
        /// </summary>
        public int GetItemPrice(int itemId, TradeCounter counter)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (item == null || counter == null || !counter.Enabled)
                return 0;
            //贵重品是任务/事件的凭据道具 任何商家都不收购（返回0即UI显示"本店不收"）
            if (item.type == E_TBItemType.Valuable)
                return 0;
            return CalcPrice(item.sellPrice, counter.BuyRate, 1f);
        }

        /// <summary>
        /// 查：商家对指定的那一件装备/饰品的出价（按这一件自己的当前耐久比例折算 饰品不磨损按全额）
        /// </summary>
        public int GetEquipPrice(EquipInstance equip, TradeCounter counter)
        {
            if (equip == null || counter == null || !counter.Enabled)
                return 0;
            return CalcPrice(equip.Config.sellPrice, counter.BuyRate, equip.DurabilityRatio);
        }

        //出价计算：售价 × 收购折扣 × 耐久比例（有售价时至少给1金币）
        private int CalcPrice(int sellPrice, int buyRate, float durabilityRatio)
        {
            if (sellPrice <= 0)
                return 0;
            int price = Mathf.RoundToInt(sellPrice * buyRate / 100f * durabilityRatio);
            return price > 0 ? price : 1;
        }

        #endregion

        #region 卖出

        /// <summary>
        /// 卖出仓库中的一件道具（材料/消耗品）
        /// </summary>
        /// <returns>是否卖出成功（商家不收购/该道具无售价/仓库中没有都返回false）</returns>
        public bool SellWarehouseItem(int itemId, TradeCounter counter)
        {
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (item == null)
                return false;
            int price = GetItemPrice(itemId, counter);
            if (!CheckPrice(price, item.name, counter))
                return false;
            if (!TeamMgr.Instance.Warehouse.RemoveItem(itemId))
                return false;
            TeamMgr.Instance.AddGold(price);
            Debug.Log($"[交易] 在[{counter.VendorName}]卖出[{item.name}] 获得{price}金币");
            return true;
        }

        /// <summary>
        /// 卖出仓库饰品栏中指定的那一件饰品
        /// </summary>
        /// <returns>是否卖出成功（商家不收购/该饰品无售价/仓库中没有这一件都返回false）</returns>
        public bool SellWarehouseTrinket(EquipInstance trinket, TradeCounter counter)
        {
            if (trinket == null)
                return false;
            int price = GetEquipPrice(trinket, counter);
            if (!CheckPrice(price, trinket.Name, counter))
                return false;
            //按实例移除：卖掉的就是玩家点中的那一件 同配置的另一件不受影响
            if (!TeamMgr.Instance.Warehouse.RemoveTrinket(trinket))
                return false;
            TeamMgr.Instance.AddGold(price);
            Debug.Log($"[交易] 在[{counter.VendorName}]卖出[{trinket.Name}] 获得{price}金币");
            return true;
        }

        /// <summary>
        /// 卖出装备箱中指定角色页签内指定格子的那一件装备（穿在身上的装备不能卖 需先换下放回箱内）
        /// </summary>
        /// <param name="unitId">装备所属角色的单位配置ID（装备箱页签）</param>
        /// <param name="boxIndex">该角色页签内的装备格子下标</param>
        /// <param name="counter">收购装备的商家交易柜台</param>
        /// <returns>是否卖出成功（商家不收购/该装备无售价/格子无效都返回false）</returns>
        public bool SellBoxEquip(int unitId, int boxIndex, TradeCounter counter)
        {
            EquipInstance equip = TeamMgr.Instance.EquipBox.GetEquipAt(unitId, boxIndex);
            if (equip == null)
                return false;
            int price = GetEquipPrice(equip, counter);
            if (!CheckPrice(price, equip.Name, counter))
                return false;
            //卖掉的那一件装备连带它自己的耐久一同离手（实例被丢弃 无需另外清理记录）
            if (TeamMgr.Instance.EquipBox.RemoveAt(unitId, boxIndex) == null)
                return false;
            TeamMgr.Instance.AddGold(price);
            Debug.Log($"[交易] 在[{counter.VendorName}]卖出[{equip.Name}] 获得{price}金币");
            return true;
        }

        //出价校验：商家不收购或这件东西没有售价配置时不成交
        private bool CheckPrice(int price, string goodsName, TradeCounter counter)
        {
            if (counter == null || !counter.Enabled)
            {
                Debug.Log($"[交易] [{counter?.VendorName}]不收购玩家的东西");
                return false;
            }
            if (price <= 0)
            {
                Debug.Log($"[交易] [{counter.VendorName}]不收[{goodsName}]");
                return false;
            }
            return true;
        }

        #endregion
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 货架格子（运行时）
    /// 一个格子上架一件从货池抽出的货物，被买走后标记售罄（下次刷新货架时重新上架）
    /// </summary>
    public class ShopSlot
    {
        /// <summary>本格子上架的货物条目</summary>
        public ShopGoodsEntry Goods { get; private set; }

        /// <summary>是否已被买走（售罄的格子等待下次刷新）</summary>
        public bool SoldOut { get; private set; }

        public ShopSlot(ShopGoodsEntry goods)
        {
            Goods = goods;
        }

        /// <summary>货物展示名（按货物类型从对应配置表取名）</summary>
        public string GoodsName
        {
            get
            {
                switch (Goods.goodsType)
                {
                    case E_ShopGoodsType.Trinket:
                    case E_ShopGoodsType.Equip:
                        return TBConfigMgr.Instance.GetEquip(Goods.configId)?.name;
                    default:
                        return TBConfigMgr.Instance.GetItem(Goods.configId)?.name;
                }
            }
        }

        /// <summary>标记为已售出</summary>
        public void MarkSold()
        {
            SoldOut = true;
        }
    }

    /// <summary>
    /// 通用货架（商家贩卖功能的实现 被所有商家的贩卖功能共同复用）
    /// 持有可配置数量的货架格子，刷新时从货池按权重不放回抽取货物上架；
    /// 购买消耗团队金币（TeamMgr.SpendGold），买到的货物按类型入库
    /// （道具/饰品入团队仓库 装备入其专属角色的装备箱页签）
    /// </summary>
    public class ShopShelf
    {
        //货架所属商家的配置ID（取世界状态中本商家被事件变化追加/禁卖的货物用）0=不受世界状态影响
        private int vendorId;

        //货架所属商家的名称（仅用于日志展示）
        private string ownerName;

        //货架格子数量与货池（来自各商家自己的配置）
        private int slotCount;
        private List<ShopGoodsEntry> goodsPool;

        //当前货架（每个元素一个格子）
        private List<ShopSlot> slots = new List<ShopSlot>();

        /// <summary>当前货架格子列表（只读，供UI展示）</summary>
        public IReadOnlyList<ShopSlot> Slots => slots;

        public List<ShopSlotSaveData> Capture()
        {
            var result = new List<ShopSlotSaveData>();
            foreach (ShopSlot slot in slots)
                result.Add(new ShopSlotSaveData { goodsType = (int)slot.Goods.goodsType,
                    configId = slot.Goods.configId, price = slot.Goods.price, soldOut = slot.SoldOut });
            return result;
        }

        public void Restore(List<ShopSlotSaveData> saved)
        {
            slots.Clear();
            foreach (var value in saved)
            {
                var slot = new ShopSlot(new ShopGoodsEntry((E_ShopGoodsType)value.goodsType, value.configId, value.price));
                if (value.soldOut) slot.MarkSold();
                slots.Add(slot);
            }
        }

        /// <param name="vendorId">所属商家的配置ID（合并事件变化追加的货物用）</param>
        /// <param name="ownerName">商家名称（日志展示用）</param>
        /// <param name="slotCount">货架格子数量</param>
        /// <param name="goodsPool">配置的货池（按 weight 权重不放回抽取）</param>
        public ShopShelf(int vendorId, string ownerName, int slotCount, List<ShopGoodsEntry> goodsPool)
        {
            this.vendorId = vendorId;
            this.ownerName = ownerName;
            this.slotCount = slotCount;
            this.goodsPool = goodsPool;
            Refresh();
        }

        /// <summary>
        /// 刷新货架：从货池按权重不放回抽取 slotCount 件货物上架（清空旧货架与售罄标记）
        /// 有效货池 = 配置货池 + 事件变化追加的货物 - 被事件变化禁卖的货物
        /// </summary>
        public void Refresh()
        {
            slots.Clear();

            //收集货池条目与权重（跳过配置不存在的货物 避免上架无效条目）
            List<ShopGoodsEntry> pool = new List<ShopGoodsEntry>();
            List<float> weights = new List<float>();
            for (int i = 0; goodsPool != null && i < goodsPool.Count; ++i)
            {
                ShopGoodsEntry goods = goodsPool[i];
                if (goods == null || !GoodsConfigExists(goods) || IsBanned(goods))
                    continue;
                pool.Add(goods);
                weights.Add(goods.weight);
            }
            //事件变化追加的货物（“某一商店开始贩卖某一装备”投下的 权重固定为1）
            List<WorldVendorGoods> added = vendorId != 0 ? WorldStateStore.Instance.GetVendorGoods(vendorId) : null;
            for (int i = 0; added != null && i < added.Count; ++i)
            {
                ShopGoodsEntry goods = new ShopGoodsEntry(added[i].goodsType, added[i].goodsId, added[i].price);
                if (!GoodsConfigExists(goods) || IsBanned(goods) || InPool(pool, goods))
                    continue;
                pool.Add(goods);
                weights.Add(goods.weight);
            }

            //不放回地按权重抽取上架（货池不足时有多少上多少）
            int count = Mathf.Min(slotCount, pool.Count);
            for (int n = 0; n < count; ++n)
            {
                int hitIndex = RandomEx.WeightedIndex(weights);
                if (hitIndex < 0)
                    break;
                slots.Add(new ShopSlot(pool[hitIndex]));
                pool.RemoveAt(hitIndex);
                weights.RemoveAt(hitIndex);
            }

            Debug.Log($"[商店] [{ownerName}]刷新货架 上架{slots.Count}件货物");
        }

        //该货物是否已被事件变化禁卖（“某一商店不再贩卖某一装备”投下的）
        public bool IsBanned(ShopGoodsEntry goods)
        {
            if (vendorId == 0)
                return false;
            return WorldStateStore.Instance.GetSwitch(WorldStateKey.VendorGoodsBanned(vendorId, goods.goodsType, goods.configId));
        }

        //同种类同配置的货物是否已在待上架池中（变化追加的与配置货池重复时以配置为准）
        private static bool InPool(List<ShopGoodsEntry> pool, ShopGoodsEntry goods)
        {
            for (int i = 0; i < pool.Count; ++i)
                if (pool[i].goodsType == goods.goodsType && pool[i].configId == goods.configId)
                    return true;
            return false;
        }

        /// <summary>
        /// 购买指定格子的货物：扣除团队金币后按货物类型入库
        /// </summary>
        /// <param name="slotIndex">货架格子下标</param>
        /// <returns>是否购买成功（已售罄/金币不足/无处存放都返回false 且不产生任何变化）</returns>
        public bool Buy(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= slots.Count)
                return false;
            ShopSlot slot = slots[slotIndex];
            if (slot.SoldOut || IsBanned(slot.Goods))
            {
                Debug.Log("[商店] 该货物已售出");
                return false;
            }
            //先确认买到手能放得下（装备需要其专属角色已在团队中）再扣钱 避免钱货两失
            if (!CanDeliver(slot.Goods))
                return false;
            //再扣金币（不足则购买失败 不产生任何变化）
            if (slot.Goods.price < 0 || TeamMgr.Instance.Gold < slot.Goods.price) return false;
            if (!SaveMgr.Instance.BeginOperation("购买商品")) return false;
            if (slot.Goods.price > 0 && !TeamMgr.Instance.SpendGold(slot.Goods.price))
                return false;

            string place = Deliver(slot.Goods);
            slot.MarkSold();
            Debug.Log($"[商店] 在[{ownerName}]花费{slot.Goods.price}金币购入[{slot.GoodsName}] 已存入{place}");
            return true;
        }

        //校验货物条目指向的配置是否存在
        private bool GoodsConfigExists(ShopGoodsEntry goods)
        {
            switch (goods.goodsType)
            {
                case E_ShopGoodsType.Trinket:
                case E_ShopGoodsType.Equip:
                    return TBConfigMgr.Instance.GetEquip(goods.configId) != null;
                default:
                    return TBConfigMgr.Instance.GetItem(goods.configId) != null;
            }
        }

        //购买前的存放校验：装备只能进其专属角色的装备箱页签（该角色还未加入团队时无法购入），
        //且对应存放处的格子还得放得下（避免扣了钱却无处存放）
        //public：场景侧的购买前检查要复用它给出具体失败提示（见 ScenePresentationMgr 商品点击）
        public bool CanDeliver(ShopGoodsEntry goods)
        {
            switch (goods.goodsType)
            {
                case E_ShopGoodsType.Trinket:
                    if (!TeamMgr.Instance.Warehouse.CanAddTrinket)
                    {
                        Debug.Log($"[商店] 仓库饰品页格子已满（{TeamMgr.Instance.Warehouse.TrinketUsedSlots}/{TeamMgr.Instance.Warehouse.TrinketCapacity}） 无处存放 无法购入");
                        return false;
                    }
                    return true;
                case E_ShopGoodsType.Equip:
                    EquipConfig equip = TBConfigMgr.Instance.GetEquip(goods.configId);
                    if (equip == null)
                        return false;
                    if (!TeamMgr.Instance.EquipBox.HasTab(equip.ownerUnitId))
                    {
                        Debug.Log($"[商店] [{equip.name}]的专属角色还未加入团队 无处存放 无法购入");
                        return false;
                    }
                    if (!TeamMgr.Instance.EquipBox.CanAddEquip(equip.ownerUnitId))
                    {
                        Debug.Log($"[商店] 该角色的装备箱页签已满（{TeamMgr.Instance.EquipBox.GetUsedSlots(equip.ownerUnitId)}/{TeamMgr.Instance.EquipBox.GetCapacity(equip.ownerUnitId)}） 无处存放 无法购入");
                        return false;
                    }
                    return true;
                default:
                    //道具：材料/贵重品可叠入未满的组不占新格 消耗品需要空格子（各自类型页独立记账）
                    if (!TeamMgr.Instance.Warehouse.CanAddItem(goods.configId))
                    {
                        Debug.Log($"[商店] 仓库对应分页格子已满 无处存放 无法购入");
                        return false;
                    }
                    return true;
            }
        }

        //把购入的货物按类型送入对应存放处 返回存放处名称（日志展示用）
        //购入的装备/饰品都是新诞生的一件（各自新建实例 买两件同款就是两件不同的装备）
        private string Deliver(ShopGoodsEntry goods)
        {
            switch (goods.goodsType)
            {
                case E_ShopGoodsType.Trinket:
                    TeamMgr.Instance.Warehouse.AddTrinket(goods.configId);
                    return "仓库";
                case E_ShopGoodsType.Equip:
                    EquipConfig equip = TBConfigMgr.Instance.GetEquip(goods.configId);
                    TeamMgr.Instance.EquipBox.AddEquip(equip.ownerUnitId, goods.configId);
                    return "装备箱";
                default:
                    TeamMgr.Instance.Warehouse.AddItem(goods.configId);
                    return "仓库";
            }
        }
    }
}

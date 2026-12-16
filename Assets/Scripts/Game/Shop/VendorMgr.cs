using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 商家可受理的一件装备箱内装备（供UI列出可升级改造/可保养的候选项）
    /// </summary>
    public class VendorEquipEntry
    {
        /// <summary>装备所属角色的单位配置ID（装备箱页签）</summary>
        public int UnitId { get; private set; }

        /// <summary>装备在该角色页签内的格子下标（受理时按下标定位）</summary>
        public int BoxIndex { get; private set; }

        /// <summary>被受理的那一件装备（实例 同配置的另一件是另一个条目）</summary>
        public EquipInstance Equip { get; private set; }

        public VendorEquipEntry(int unitId, int boxIndex, EquipInstance equip)
        {
            UnitId = unitId;
            BoxIndex = boxIndex;
            Equip = equip;
        }
    }

    /// <summary>
    /// 商家实例（商店/武器商/服装商/饰品商统一形态，一个配置对应一个实例，可存在多个实例）
    /// 商家是【贩卖 + 升级改造 + 合成 + 保养】四项功能的复合体，
    /// 每项功能由配置独立开启（见 VendorConfig.IsServiceEnabled），开启哪些功能即表现为哪种商家：
    ///   贩卖 —— 复用通用货架（ShopShelf） 购入的货物按类型入库（道具/饰品入仓库 装备入专属角色的装备箱）；
    ///   升级改造 —— 取装备箱中受理范围内的装备 扣仓库材料+金币+原装备 产出更高级的新装备放回装备箱；
    ///   合成 —— 用金币加额外材料直接产出一件装备/饰品（装备入装备箱 饰品入仓库 相当于定制购买）；
    ///   保养 —— 取装备箱中受理范围内的受损装备 扣仓库材料+金币 为其恢复配置量的耐久
    /// 受理范围：只做配置中列出的角色与部位（均可留空表示不限）；
    /// 本店对外提供哪些功能页签由 ShopFunctions 从这四项功能与收购折扣推导（不再另配一份商店场景功能集合）
    /// </summary>
    public class VendorInstance
    {
        /// <summary>商家配置</summary>
        public VendorConfig Config { get; private set; }

        /// <summary>贩卖货架（总是建立 是否展示贩卖入口看 IsServiceEnabled）</summary>
        public ShopShelf Shelf { get; private set; }

        /// <summary>
        /// 本店的收购台（与货架Shelf对称：货架管玩家买入 收购台管玩家卖出）
        /// 一家店各一份 建实例时按配置的收购折扣建好（收购折扣不会运行时变 不必每次取时新建）
        /// </summary>
        public TradeCounter Counter { get; private set; }

        public VendorInstance(VendorConfig config)
        {
            Config = config;
            //货架总是建立：贩卖功能可能由事件变化后开 货池也可能被变化追加
            Shelf = new ShopShelf(config.id, config.name, config.slotCount, config.goodsPool);
            Counter = TradeCounter.For(config);
        }

        /// <summary>
        /// 查：指定功能是否已开启（未开启的功能 UI 上不展示入口）
        /// 世界状态中的开关覆盖配置默认（事件的“商店开放某一功能”可开、“关闭某一功能”可关）
        /// </summary>
        public bool IsServiceEnabled(E_VendorService service)
        {
            return WorldStateStore.Instance.GetSwitch(WorldStateKey.VendorService(Config.id, service), Config.IsServiceEnabled(service));
        }

        /// <summary>
        /// 查：本店提供哪些功能页签（进入承载它的商店功能区后 TitlePanel 按此集合显示页签）
        /// 全部由本商家自己的配置推导 不再另配一份“商店场景功能集合”：
        ///   收购（buyRate>0）—— 四类卖出页签（卖装备/卖饰品/卖道具/卖材料 都是把玩家自己的东西卖给本店）；
        ///   升级改造 —— 锻造两步页签（选装备 + 加材料）；
        ///   合成 —— 只需材料 与升级改造共用“加材料”页签；
        ///   保养 —— 修复页签。
        /// 三项服务（升级改造/合成/保养）的判定走 IsServiceEnabled，事件的“商店开放/关闭某一功能”变化会实时反映到页签上
        /// （“实时”靠的是广播：变化执行后由 EventChangeExecutor 广播 E_ShopContextChange 让 TitlePanel 当场重算 不必等下一次 ShowMe）；
        /// ⚠️ 四类卖出页签看的是 buyRate 而**不是** Sell 服务开关：Sell 管的是贩卖（货架买入），
        /// 贩卖在正式版由场景交互物承担（类似拾东西那样直接拾起来 再加一道货币监测）不占页签，
        /// 故开关 Sell 不会影响任何页签（要改卖出页签得改 buyRate：0=不收购玩家的东西 四类卖出页签全隐）
        /// </summary>
        public E_ShopFunction ShopFunctions
        {
            get
            {
                E_ShopFunction functions = E_ShopFunction.None;
                //四类卖出页签看的是本店收不收购玩家的东西（与 RightPanel 卖出按钮的判定同源：收购台 Enabled 就是 buyRate>0）
                if (Config.buyRate > 0)
                    functions |= E_ShopFunction.SellEquipment | E_ShopFunction.SellAccessory
                        | E_ShopFunction.SellConsumable | E_ShopFunction.SellMaterial;
                //升级改造要先把原装备放入锻造队列 故两步页签都开
                if (IsServiceEnabled(E_VendorService.Upgrade))
                    functions |= E_ShopFunction.ForgeEquipment | E_ShopFunction.ForgeMaterial;
                //合成不需要原装备 只共用“加材料”这一步
                if (IsServiceEnabled(E_VendorService.Craft))
                    functions |= E_ShopFunction.ForgeMaterial;
                if (IsServiceEnabled(E_VendorService.Maintain))
                    functions |= E_ShopFunction.FixEquipment;
                return functions;
            }
        }

        #region 贩卖

        /// <summary>刷新货架（未开启贩卖功能时什么都不做）</summary>
        public void RefreshShelf()
        {
            Shelf?.Refresh();
        }

        /// <summary>
        /// 购买货架上指定格子的货物（购入的货物按类型入库）
        /// </summary>
        /// <returns>是否购买成功（未开启贩卖/已售罄/金币不足都返回false）</returns>
        public bool Buy(int slotIndex)
        {
            if (!IsServiceEnabled(E_VendorService.Sell))
            {
                Debug.Log($"[商家] [{Config.name}]不提供贩卖服务");
                return false;
            }
            return Shelf.Buy(slotIndex);
        }

        #endregion

        #region 受理范围

        /// <summary>
        /// 列出装备箱中本商家能受理的全部装备（部位与受理角色都匹配的装备）
        /// 供UI在升级改造/保养面板里列出候选项
        /// </summary>
        public List<VendorEquipEntry> GetServiceableEquips()
        {
            List<VendorEquipEntry> result = new List<VendorEquipEntry>();
            EquipBox box = TeamMgr.Instance.EquipBox;
            for (int i = 0; i < box.TabUnitIds.Count; ++i)
            {
                int unitId = box.TabUnitIds[i];
                if (!Config.ServesUnit(unitId))
                    continue;
                IReadOnlyList<EquipInstance> equips = box.GetEquips(unitId);
                for (int n = 0; n < equips.Count; ++n)
                {
                    if (!Config.ServesPart(equips[n].Part))
                        continue;
                    result.Add(new VendorEquipEntry(unitId, n, equips[n]));
                }
            }
            return result;
        }

        /// <summary>
        /// 查：本商家能否受理装备箱中指定格子的装备（部位与受理角色都要匹配）
        /// </summary>
        /// <param name="unitId">装备所属角色的单位配置ID（装备箱页签）</param>
        /// <param name="boxIndex">该角色页签内的装备格子下标</param>
        /// <param name="refuseTips">不受理时的原因说明（供UI直接显示）</param>
        public bool CanService(int unitId, int boxIndex, out string refuseTips)
        {
            refuseTips = null;
            if (!Config.ServesUnit(unitId))
            {
                refuseTips = $"[{Config.name}]不受理该角色的装备";
                return false;
            }
            EquipInstance equip = TeamMgr.Instance.EquipBox.GetEquipAt(unitId, boxIndex);
            if (equip == null)
            {
                refuseTips = "装备箱格子无效";
                return false;
            }
            if (!Config.ServesPart(equip.Part))
            {
                refuseTips = $"[{Config.name}]不受理该部位的装备";
                return false;
            }
            return true;
        }

        #endregion

        #region 升级改造

        /// <summary>
        /// 查：指定装备对应的改造条目（本商家不受理该装备的改造时返回null）
        /// </summary>
        public EquipUpgradeEntry GetUpgradeEntry(int equipId)
        {
            if (!IsServiceEnabled(E_VendorService.Upgrade) || Config.upgrades == null)
                return null;
            for (int i = 0; i < Config.upgrades.Count; ++i)
                if (Config.upgrades[i] != null && Config.upgrades[i].fromEquipId == equipId)
                    return Config.upgrades[i];
            return null;
        }

        /// <summary>
        /// 升级改造装备箱中指定格子的那一件装备：
        /// 扣除仓库材料 + 金币 + 原先的此装备，产出属性与要求等级更高的一件全新装备放回装备箱原格子
        /// </summary>
        /// <param name="unitId">装备所属角色的单位配置ID（装备箱页签）</param>
        /// <param name="boxIndex">该角色页签内的装备格子下标</param>
        /// <returns>是否改造成功（不受理/无改造条目/材料或金币不足都返回false 且不产生任何变化）</returns>
        public bool Upgrade(int unitId, int boxIndex)
        {
            if (!IsServiceEnabled(E_VendorService.Upgrade))
            {
                Debug.Log($"[商家] [{Config.name}]不提供升级改造服务");
                return false;
            }
            if (!CanService(unitId, boxIndex, out string refuseTips))
            {
                Debug.Log($"[商家] {refuseTips}");
                return false;
            }

            EquipInstance oldEquip = TeamMgr.Instance.EquipBox.GetEquipAt(unitId, boxIndex);
            EquipUpgradeEntry entry = GetUpgradeEntry(oldEquip.ConfigId);
            if (entry == null)
            {
                Debug.Log($"[商家] [{Config.name}]不能改造[{oldEquip.Name}]");
                return false;
            }
            EquipConfig newConfig = TBConfigMgr.Instance.GetEquip(entry.toEquipId);
            //产出的新装备必须仍是同一角色专属的同部位装备 否则视为配置错误
            if (newConfig == null || newConfig.ownerUnitId != unitId || newConfig.part != oldEquip.Part)
            {
                Debug.Log($"[商家] [{oldEquip.Name}]的改造产出配置有误 无法改造");
                return false;
            }
            //先判定够不够 不足则显示不能进行升级改造（不产生任何变化）
            if (!VendorCost.CanAfford(entry.goldCost, entry.materials, out string lackTips))
            {
                Debug.Log($"[商家] 不能改造[{oldEquip.Name}]：{lackTips}");
                return false;
            }
            VendorCost.Pay(entry.goldCost, entry.materials);

            //改造是一换一：原先的那一件装备连带它的耐久一同消失
            //新诞生的那一件放入原格子（新实例天然满耐久 即改造后耐久自动全部恢复）
            EquipInstance newEquip = EquipInstance.Create(newConfig);
            TeamMgr.Instance.EquipBox.ReplaceAt(unitId, boxIndex, newEquip);
            Debug.Log($"[商家] 在[{Config.name}]将[{oldEquip.Name}]改造为[{newEquip.Name}]（要求等级{newConfig.requireLevel} 耐久{newEquip.Durability}/{newEquip.MaxDurability}） 已放入装备箱");
            return true;
        }

        #endregion

        #region 合成

        /// <summary>
        /// 合成本商家能合成的装备/饰品（相当于用金币加额外材料购买这件货物）
        /// 扣除仓库材料 + 金币，合成好的装备放入其专属角色的装备箱页签 合成好的饰品放入仓库饰品栏
        /// </summary>
        /// <param name="craftIndex">可合成清单下标</param>
        /// <returns>是否合成成功（不提供合成/下标无效/材料或金币不足都返回false）</returns>
        public bool Craft(int craftIndex)
        {
            if (!IsServiceEnabled(E_VendorService.Craft))
            {
                Debug.Log($"[商家] [{Config.name}]不提供合成服务");
                return false;
            }
            if (Config.crafts == null || craftIndex < 0 || craftIndex >= Config.crafts.Count)
                return false;
            CraftEntry entry = Config.crafts[craftIndex];
            EquipConfig result = TBConfigMgr.Instance.GetEquip(entry.resultEquipId);
            if (result == null)
            {
                Debug.Log($"[商家] [{Config.name}]的合成产出配置有误 无法合成");
                return false;
            }
            //两条分支共用的缺口说明（饰品入仓库 / 装备入装备箱）
            string lackTips;

            if (result.kind == E_EquipKind.Trinket)
            {
                //饰品：合成好的放入仓库饰品栏
                if (!TeamMgr.Instance.Warehouse.CanAddTrinket)
                {
                    Debug.Log($"[商家] 仓库格子已满 无处存放[{result.name}] 无法合成");
                    return false;
                }
                if (!VendorCost.CanAfford(entry.goldCost, entry.materials, out lackTips))
                {
                    Debug.Log($"[商家] 不能合成[{result.name}]：{lackTips}");
                    return false;
                }
                VendorCost.Pay(entry.goldCost, entry.materials);
                //合成出的是全新的一件饰品（新建实例 与仓库里已有的同款是两件不同的饰品）
                TeamMgr.Instance.Warehouse.AddTrinket(EquipInstance.Create(result));
                Debug.Log($"[商家] 在[{Config.name}]合成[{result.name}] 已放入仓库");
                return true;
            }

            //装备：受理部位要匹配 且其专属角色的装备箱页签有空位
            if (!Config.ServesPart(result.part))
            {
                Debug.Log($"[商家] [{Config.name}]不受理该类装备的合成");
                return false;
            }
            if (!TeamMgr.Instance.EquipBox.HasTab(result.ownerUnitId))
            {
                Debug.Log($"[商家] [{result.name}]的专属角色还未加入团队 无处存放 无法合成");
                return false;
            }
            if (!TeamMgr.Instance.EquipBox.CanAddEquip(result.ownerUnitId))
            {
                Debug.Log($"[商家] 该角色的装备箱页签已满 无处存放[{result.name}] 无法合成");
                return false;
            }
            if (!VendorCost.CanAfford(entry.goldCost, entry.materials, out lackTips))
            {
                Debug.Log($"[商家] 不能合成[{result.name}]：{lackTips}");
                return false;
            }
            VendorCost.Pay(entry.goldCost, entry.materials);

            //合成出的是全新的一件装备（实例新建 天然满耐久）
            TeamMgr.Instance.EquipBox.AddEquip(result.ownerUnitId, EquipInstance.Create(result));
            Debug.Log($"[商家] 在[{Config.name}]合成[{result.name}] 已放入装备箱");
            return true;
        }

        #endregion

        #region 保养

        /// <summary>
        /// 保养装备箱中指定格子的那一件受损装备：扣除仓库材料 + 金币，为这一件装备恢复配置量的耐久
        /// </summary>
        /// <param name="unitId">装备所属角色的单位配置ID（装备箱页签）</param>
        /// <param name="boxIndex">该角色页签内的装备格子下标</param>
        /// <returns>是否保养成功（不受理/耐久已满/材料或金币不足都返回false 且不产生任何变化）</returns>
        public bool Maintain(int unitId, int boxIndex)
        {
            if (!IsServiceEnabled(E_VendorService.Maintain))
            {
                Debug.Log($"[商家] [{Config.name}]不提供保养服务");
                return false;
            }
            if (!CanService(unitId, boxIndex, out string refuseTips))
            {
                Debug.Log($"[商家] {refuseTips}");
                return false;
            }

            EquipInstance equip = TeamMgr.Instance.EquipBox.GetEquipAt(unitId, boxIndex);
            if (equip.IsFullDurability)
            {
                Debug.Log($"[商家] [{equip.Name}]耐久完好 无需保养");
                return false;
            }
            EquipMaintainRule rule = Config.maintain;
            if (!VendorCost.CanAfford(rule.goldCost, rule.materials, out string lackTips))
            {
                Debug.Log($"[商家] 不能保养[{equip.Name}]：{lackTips}");
                return false;
            }
            VendorCost.Pay(rule.goldCost, rule.materials);

            //耐久就在这一件装备自身上 恢复只影响它（箱内装备不可能同时穿在身上 无需重挂加成）
            int restored = equip.Restore(GetRestoreAmount(equip));
            Debug.Log($"[商家] 在[{Config.name}]保养[{equip.Name}] 恢复{restored}点耐久（当前{equip.Durability}/{equip.MaxDurability}）");
            return true;
        }

        /// <summary>
        /// 查：本商家单次保养为指定的那一件装备恢复的耐久点数（按点数配置优先 否则按总耐久百分比折算）
        /// </summary>
        public int GetRestoreAmount(EquipInstance equip)
        {
            EquipMaintainRule rule = Config.maintain;
            if (rule.restoreAmount > 0)
                return rule.restoreAmount;
            int amount = equip.MaxDurability * rule.restorePercent / 100;
            return amount > 0 ? amount : 1;
        }

        #endregion
    }

    /// <summary>
    /// 商家管理器
    /// 按商家配置维护多个商家实例（杂货铺/黑市/武器铺/服装铺/饰品行等），
    /// 每个实例首次访问时创建（开启贩卖的会自动刷新一次货架）；
    /// 开放列表按配置的解锁事件收口（见 IsVendorOpen / GetOpenVendorIds）
    /// </summary>
    public class VendorMgr : BaseManager<VendorMgr>
    {
        //商家配置ID -> 商家实例
        private Dictionary<int, VendorInstance> vendors = new Dictionary<int, VendorInstance>();

        private VendorMgr() { }

        public List<VendorShelfSaveData> CaptureShelves()
        {
            var result = new List<VendorShelfSaveData>();
            foreach (var pair in vendors)
                result.Add(new VendorShelfSaveData { vendorId = pair.Key, slots = pair.Value.Shelf.Capture() });
            return result;
        }

        public void RestoreShelves(List<VendorShelfSaveData> data)
        {
            Clear();
            if (data == null) return;
            foreach (var saved in data) GetVendor(saved.vendorId).Shelf.Restore(saved.slots);
        }

        /// <summary>
        /// 获取（或首次创建）指定配置的商家实例
        /// </summary>
        /// <returns>商家实例；配置不存在返回null</returns>
        public VendorInstance GetVendor(int vendorId)
        {
            if (vendors.TryGetValue(vendorId, out VendorInstance vendor))
                return vendor;

            VendorConfig config = TBConfigMgr.Instance.GetVendor(vendorId);
            if (config == null)
                return null;

            //首次访问时创建实例（构造时自动刷新一次货架 若开启贩卖）
            vendor = new VendorInstance(config);
            vendors[vendorId] = vendor;
            return vendor;
        }

        /// <summary>
        /// 查：指定商家提供哪些功能页签（无商家/配置不存在返回None 见 VendorInstance.ShopFunctions）
        /// </summary>
        public E_ShopFunction GetShopFunctions(int vendorId)
        {
            //0 表示“当前不在任何商家处”：直接返回None（否则 GetVendor(0) 会让 TBConfigMgr 打一条“未找到商家配置 id=0”的错误日志 而本接口会被UI刷页签时反复调用）
            if (vendorId == 0)
                return E_ShopFunction.None;
            VendorInstance vendor = GetVendor(vendorId);
            return vendor != null ? vendor.ShopFunctions : E_ShopFunction.None;
        }

        /// <summary>
        /// 取：指定商家的收购台（无商家/配置不存在返回null 见 VendorInstance.Counter）
        /// </summary>
        public TradeCounter GetTradeCounter(int vendorId)
        {
            //0 表示“当前不在任何商家处”：直接返回null（理由同 GetShopFunctions）
            if (vendorId == 0)
                return null;
            VendorInstance vendor = GetVendor(vendorId);
            return vendor != null ? vendor.Counter : null;
        }

        /// <summary>
        /// 指定商家当前是否开放（配置了解锁事件的 触发后才开放 未配置的默认开放）
        /// 解锁规则收口在此处：UI只管展示开放列表 不判断事件（见 GetOpenVendorIds）
        /// 另：承载本商家的功能区被事件的“开放某一功能区”变化打开时商家一并开放、被“关闭某一功能区”变化关掉时商家也一并关闭
        /// </summary>
        public bool IsVendorOpen(int vendorId)
        {
            VendorConfig config = TBConfigMgr.Instance.GetVendor(vendorId);
            if (config == null)
                return false;
            //承载本商家的商店功能区（没挂在功能区上的商家为null）
            FunctionalAreaConfig area = FunctionalAreaMgr.Instance.FindShopAreaByVendor(vendorId);
            //关闭优先：承载它的功能区被关掉时商家跟着一起关
            //（必须摆在下面那条 unlockEventId 短路之前：否则像商家7003这种自己的解锁事件与开放功能区是同一个的 事件一触发就永远为真 关了区店还开着）
            if (area != null && WorldStateStore.Instance.GetSwitch(WorldStateKey.AreaClosed(area.id)))
                return false;
            if (config.unlockEventId == 0 || GameEventMgr.Instance.IsTriggered(config.unlockEventId))
                return true;
            return area != null && WorldStateStore.Instance.GetSwitch(WorldStateKey.AreaOpen(area.id));
        }

        /// <summary>
        /// 收集当前开放的全部商家配置ID（按ID升序 供大厅展示与页签遍历）
        /// </summary>
        public List<int> GetOpenVendorIds()
        {
            List<int> result = new List<int>();
            foreach (var pair in TBConfigMgr.Instance.AllVendors)
            {
                if (IsVendorOpen(pair.Key))
                    result.Add(pair.Key);
            }
            result.Sort();
            return result;
        }

        /// <summary>
        /// 清空所有商家实例（重新加载配置表时调用 下次访问时按新配置重建）
        /// </summary>
        public void Clear()
        {
            vendors.Clear();
        }
    }
}

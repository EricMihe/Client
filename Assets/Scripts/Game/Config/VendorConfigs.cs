using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 一条材料消耗需求（升级改造/合成/保养时从仓库扣除的材料）
    /// </summary>
    [System.Serializable]
    public class MaterialCost
    {
        /// <summary>材料道具配置ID（指向 TBItemConfig）</summary>
        public int itemId;

        /// <summary>需要消耗的件数</summary>
        public int count = 1;

        public MaterialCost() { }

        public MaterialCost(int itemId, int count = 1)
        {
            this.itemId = itemId;
            this.count = count;
        }
    }

    /// <summary>
    /// 装备升级改造条目：把一件旧装备改造成另一件更高级的装备
    /// 消耗：仓库材料 + 金币 + 装备箱中的原装备；产出：新装备放入装备箱（新装备属性与要求等级更高）
    /// </summary>
    [System.Serializable]
    public class EquipUpgradeEntry
    {
        /// <summary>被改造的原装备配置ID（必须存在于对应角色的装备箱页签中）</summary>
        public int fromEquipId;

        /// <summary>改造产出的新装备配置ID（同一角色专属 同一部位）</summary>
        public int toEquipId;

        /// <summary>改造所需金币</summary>
        public int goldCost;

        /// <summary>改造所需材料（从仓库扣除）</summary>
        public List<MaterialCost> materials = new List<MaterialCost>();
    }

    /// <summary>
    /// 合成条目：用金币加额外材料直接产出一件装备/饰品（相当于定制购买）
    /// 装备商合成的装备放入其专属角色的装备箱页签；饰品商合成的饰品放入仓库饰品栏
    /// </summary>
    [System.Serializable]
    public class CraftEntry
    {
        /// <summary>合成产出的装备/饰品配置ID</summary>
        public int resultEquipId;

        /// <summary>合成所需金币</summary>
        public int goldCost;

        /// <summary>合成所需材料（从仓库扣除）</summary>
        public List<MaterialCost> materials = new List<MaterialCost>();
    }

    /// <summary>
    /// 保养规则：为受损装备恢复耐久
    /// 消耗：仓库材料 + 金币；产出：同一件装备恢复配置量的耐久（原地恢复 不更换装备）
    /// </summary>
    [System.Serializable]
    public class EquipMaintainRule
    {
        /// <summary>单次保养恢复的耐久点数（可配置；配置≤0 时按 restorePercent 计算）</summary>
        public int restoreAmount;

        /// <summary>单次保养恢复总耐久的百分比（restoreAmount≤0 时生效；100 表示完全修复）</summary>
        public int restorePercent = 100;

        /// <summary>保养所需金币</summary>
        public int goldCost;

        /// <summary>保养所需材料（从仓库扣除）</summary>
        public List<MaterialCost> materials = new List<MaterialCost>();
    }

    /// <summary>
    /// 商家配置（商店/武器商/服装商/饰品商统一为一种配置，一个配置对应一个商家实例，可存在多个实例）
    /// 商家是【贩卖 + 升级改造 + 合成 + 保养】四项功能的复合体，每项均可独立配置开启，
    /// 开启哪些功能即表现为哪种商家：
    /// 如：只开贩卖的杂货铺、四项全开的武器铺、只接定制的饰品行
    /// </summary>
    [System.Serializable]
    public class VendorConfig
    {
        /// <summary>商家唯一ID</summary>
        public int id;

        /// <summary>商家名称（如“老李的武器铺”）</summary>
        public string name;

        /// <summary>商家描述</summary>
        public string tips;

        /// <summary>
        /// 服务的角色单位配置ID列表（可指定多个 如战士、骑士）
        /// 升级改造/合成装备/保养只受理这些角色的装备；留空表示不限角色
        /// </summary>
        public List<int> serviceUnitIds = new List<int>();

        /// <summary>
        /// 受理的装备部位列表（如只配武器即表现为武器商 只配服装即表现为服装商）
        /// 升级改造/合成装备/保养只受理这些部位的装备；留空表示不限部位
        /// </summary>
        public List<E_EquipPart> serviceParts = new List<E_EquipPart>();

        #region 贩卖功能

        /// <summary>是否开启贩卖功能</summary>
        public bool sellEnabled;

        /// <summary>货架格子数量（每次刷新上架的货物数量上限）</summary>
        public int slotCount = 3;

        /// <summary>货池（刷新货架时按 weight 权重不放回抽取）</summary>
        public List<ShopGoodsEntry> goodsPool = new List<ShopGoodsEntry>();

        /// <summary>
        /// 收购折扣百分比（玩家卖出仓库/装备箱东西时的出价 = 配置售价 × 此百分比）
        /// 配置≤0 表示本商家不收购玩家物品
        /// </summary>
        public int buyRate = 50;

        #endregion

        #region 升级改造功能

        /// <summary>是否开启升级改造功能</summary>
        public bool upgradeEnabled;

        /// <summary>可受理的改造清单（原装备 → 新装备）</summary>
        public List<EquipUpgradeEntry> upgrades = new List<EquipUpgradeEntry>();

        #endregion

        #region 合成功能

        /// <summary>是否开启合成功能</summary>
        public bool craftEnabled;

        /// <summary>可合成清单（产出的装备放入其专属角色的装备箱页签 产出的饰品放入仓库饰品栏）</summary>
        public List<CraftEntry> crafts = new List<CraftEntry>();

        #endregion

        #region 保养功能

        /// <summary>是否开启保养功能</summary>
        public bool maintainEnabled;

        /// <summary>保养规则（恢复量与消耗）</summary>
        public EquipMaintainRule maintain = new EquipMaintainRule();

        #endregion

        /// <summary>指定游戏事件触发后 本商家才在大厅开放（如救出商人后才出现杂货摊 0表示默认开放 见 VendorMgr.IsVendorOpen）</summary>
        public int unlockEventId;

        /// <summary>玩家进入本商家时上报的自定义条件ID（Custom触发 用于“首次进店”类事件 0表示无上报 见 TBDebugView.DrawVendors）</summary>
        public int enterCustomEventId;

        /// <summary>
        /// 查：本商家是否受理指定角色的装备（serviceUnitIds 留空表示不限角色）
        /// </summary>
        public bool ServesUnit(int unitId)
        {
            if (serviceUnitIds == null || serviceUnitIds.Count == 0)
                return true;
            for (int i = 0; i < serviceUnitIds.Count; ++i)
                if (serviceUnitIds[i] == unitId)
                    return true;
            return false;
        }

        /// <summary>
        /// 查：本商家是否受理指定部位的装备（serviceParts 留空表示不限部位）
        /// </summary>
        public bool ServesPart(E_EquipPart part)
        {
            if (serviceParts == null || serviceParts.Count == 0)
                return true;
            for (int i = 0; i < serviceParts.Count; ++i)
                if (serviceParts[i] == part)
                    return true;
            return false;
        }

        /// <summary>
        /// 查：指定功能是否已开启
        /// </summary>
        public bool IsServiceEnabled(E_VendorService service)
        {
            switch (service)
            {
                case E_VendorService.Sell: return sellEnabled;
                case E_VendorService.Upgrade: return upgradeEnabled;
                case E_VendorService.Craft: return craftEnabled;
                case E_VendorService.Maintain: return maintainEnabled;
            }
            return false;
        }
    }
}

using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 商家消耗结算工具（装备商的升级改造/合成/保养 与饰品商的合成共用）
    /// 统一负责“金币 + 仓库材料”的够不够判定、消耗扣除与消耗说明文本；
    /// 判定与扣除分离：调用方先判定再扣除，避免扣了一半才发现不足
    /// </summary>
    public static class VendorCost
    {
        /// <summary>
        /// 判：金币与材料是否足够
        /// </summary>
        /// <param name="goldCost">所需金币数量</param>
        /// <param name="materials">所需材料及数量（为空时无材料消耗）</param>
        /// <param name="lackTips">不足时的缺口说明（供UI直接显示“不能进行”的原因）</param>
        /// <returns>是否足够支付</returns>
        public static bool CanAfford(int goldCost, List<MaterialCost> materials, out string lackTips)
        {
            lackTips = null;
            if (goldCost > 0 && TeamMgr.Instance.Gold < goldCost)
            {
                lackTips = $"金币不足（需要{goldCost} 持有{TeamMgr.Instance.Gold}）";
                return false;
            }
            if (materials == null)
                return true;
            for (int i = 0; i < materials.Count; ++i)
            {
                MaterialCost cost = materials[i];
                if (cost == null || cost.count <= 0)
                    continue;
                int has = TeamMgr.Instance.Warehouse.GetCount(cost.itemId);
                if (has >= cost.count)
                    continue;
                string itemName = TBConfigMgr.Instance.GetItem(cost.itemId)?.name;
                lackTips = $"材料不足：[{itemName}]需要{cost.count} 持有{has}";
                return false;
            }
            return true;
        }

        /// <summary>
        /// 扣：一次性扣除金币与全部材料（内部会先做一次够不够判定 不足则不做任何扣除）
        /// </summary>
        /// <returns>是否扣除成功</returns>
        public static bool Pay(int goldCost, List<MaterialCost> materials)
        {
            if (!CanAfford(goldCost, materials, out string lackTips))
            {
                Debug.Log($"[商家] {lackTips}");
                return false;
            }
            if (goldCost > 0)
                TeamMgr.Instance.SpendGold(goldCost);
            if (materials == null)
                return true;
            for (int i = 0; i < materials.Count; ++i)
            {
                MaterialCost cost = materials[i];
                if (cost == null || cost.count <= 0)
                    continue;
                TeamMgr.Instance.Warehouse.RemoveItems(cost.itemId, cost.count);
            }
            return true;
        }

        /// <summary>
        /// 查：消耗说明文本（供UI展示 如“100金币 + 铁锭x2”）
        /// </summary>
        public static string CostText(int goldCost, List<MaterialCost> materials)
        {
            StringBuilder builder = new StringBuilder();
            if (goldCost > 0)
                builder.Append($"{goldCost}金币");
            if (materials != null)
            {
                for (int i = 0; i < materials.Count; ++i)
                {
                    MaterialCost cost = materials[i];
                    if (cost == null || cost.count <= 0)
                        continue;
                    if (builder.Length > 0)
                        builder.Append(" + ");
                    builder.Append($"{TBConfigMgr.Instance.GetItem(cost.itemId)?.name}x{cost.count}");
                }
            }
            return builder.Length > 0 ? builder.ToString() : "无消耗";
        }
    }
}

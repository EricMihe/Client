using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>场景锻造托管：输入、剩余材料与产物只有此处持有所有权。</summary>
    public partial class ForgeQueue
    {
        private EquipInstance output;
        public EquipInstance Output => output;
        public bool IsEmpty => equip == null && output == null && materials.Count == 0;
        public int Revision { get; private set; }

        private void Changed()
        {
            ++Revision;
            if (SaveMgr.Instance.IsRestoring || OnChanged == null) return;
            foreach (Action callback in OnChanged.GetInvocationList())
                try { callback(); } catch (Exception e) { Debug.LogException(e); }
        }

        public bool DepositEquip(EquipInstance instance, int ownerId, int index)
        {
            if (instance == null || equip != null || !CanDeposit()) return false;
            if (!SaveMgr.Instance.BeginOperation("投放装备或饰品")) return false;
            bool removed = instance.Kind == E_EquipKind.Trinket
                ? TeamMgr.Instance.Warehouse.RemoveTrinket(instance, false)
                : TeamMgr.Instance.EquipBox.RemoveEquip(ownerId, instance, false);
            if (!removed) return false;
            AddEquip(instance, instance.OwnerUnitId, index);
            return true;
        }

        public bool DepositMaterial(int id, int count = 1)
        {
            if (!CanDeposit() || count <= 0 || TBConfigMgr.Instance.GetItem(id)?.type != E_TBItemType.Material
                || id == TeamMgr.GoldItemId || TeamMgr.Instance.Warehouse.GetCount(id) < count) return false;
            if (!SaveMgr.Instance.BeginOperation("投放材料")) return false;
            if (!TeamMgr.Instance.Warehouse.RemoveItems(id, count, false)) return false;
            AddMaterial(id, count);
            return true;
        }

        private static bool CanDeposit()
        {
            if (GameRuntime.CurrentVendorId == 0 || DungeonMgr.Instance.IsRunning || SceneMgr.Instance.IsLoading) return false;
            VendorInstance vendor = VendorMgr.Instance.GetVendor(GameRuntime.CurrentVendorId);
            return vendor != null && (vendor.IsServiceEnabled(E_VendorService.Upgrade) || vendor.IsServiceEnabled(E_VendorService.Craft));
        }

        public bool ReclaimInput()
        {
            if (equip == null) return true;
            if (!ReturnEquip(equip, false)) return false;
            TakeEquip();
            return true;
        }

        public bool ReclaimOutput()
        {
            if (output == null) return true;
            // 产物的获得事实只在真正入库时产生，输入返还不重复上报获得。
            EquipInstance value = output;
            output = null;
            if (!ReturnEquip(value, true)) { output = value; return false; }
            Changed();
            return true;
        }

        public int ReclaimMaterial(int id)
        {
            if (!materials.TryGetValue(id, out int count)) return 0;
            int returned = TeamMgr.Instance.Warehouse.AddItem(id, count, false);
            if (returned == count) materials.Remove(id);
            else materials[id] = count - returned;
            if (returned > 0) Changed();
            return returned;
        }

        /// <summary>只移除实际回收成功的内容；容量不足时保留余量，调用方不得清空队列。</summary>
        public bool ReclaimAll()
        {
            ReclaimInput();
            ReclaimOutput();
            foreach (int id in new List<int>(materials.Keys)) ReclaimMaterial(id);
            return IsEmpty;
        }

        private static bool ReturnEquip(EquipInstance value, bool notify)
        {
            return value.Kind == E_EquipKind.Trinket
                ? TeamMgr.Instance.Warehouse.AddTrinket(value, notify)
                : TeamMgr.Instance.EquipBox.AddEquip(value.OwnerUnitId, value, notify);
        }

        public sealed class Recipe
        {
            public int ResultId;
            public int Gold;
            public bool Upgrade;
            public Dictionary<int, int> Costs;
        }

        /// <summary>合并同种材料需求；匹配多条时由交互物提供明确的选择。</summary>
        public List<Recipe> FindRecipes(int resultId, out string message)
        {
            var result = new List<Recipe>();
            message = "没有满足条件的配方（请检查投放材料、原装备、金币与商家服务）";
            if (!CanDeposit()) return result;
            if (output != null) { message = "请先领取上一次的产物"; return result; }
            VendorInstance vendor = VendorMgr.Instance.GetVendor(GameRuntime.CurrentVendorId);
            if (equip != null && vendor.IsServiceEnabled(E_VendorService.Upgrade))
            {
                foreach (EquipUpgradeEntry entry in vendor.Config.upgrades)
                    if (entry != null && entry.fromEquipId == equip.ConfigId)
                        AddRecipe(result, vendor, entry.toEquipId, entry.goldCost, entry.materials, true, resultId);
            }
            else if (equip == null && vendor.IsServiceEnabled(E_VendorService.Craft))
            {
                foreach (CraftEntry entry in vendor.Config.crafts)
                    if (entry != null)
                        AddRecipe(result, vendor, entry.resultEquipId, entry.goldCost, entry.materials, false, resultId);
            }
            return result;
        }

        private void AddRecipe(List<Recipe> matches, VendorInstance vendor, int id, int gold,
            List<MaterialCost> costs, bool upgrade, int wantedId)
        {
            if (wantedId != 0 && wantedId != id || gold < 0 || TeamMgr.Instance.Gold < gold) return;
            EquipConfig config = TBConfigMgr.Instance.GetEquip(id);
            if (config == null) return;
            if (config.kind == E_EquipKind.Equip && (!vendor.Config.ServesUnit(config.ownerUnitId)
                || !vendor.Config.ServesPart(config.part) || !TeamMgr.Instance.EquipBox.HasTab(config.ownerUnitId))) return;
            if (upgrade && (config.kind != equip.Kind || (config.kind == E_EquipKind.Equip
                && (config.ownerUnitId != equip.OwnerUnitId || config.part != equip.Part)))) return;
            var needed = new Dictionary<int, int>();
            foreach (MaterialCost cost in costs ?? new List<MaterialCost>())
            {
                if (cost == null || cost.count <= 0 || TBConfigMgr.Instance.GetItem(cost.itemId) == null) return;
                needed.TryGetValue(cost.itemId, out int old);
                long total = (long)old + cost.count;
                if (total > int.MaxValue) return;
                needed[cost.itemId] = (int)total;
            }
            foreach (var cost in needed)
                if (!materials.TryGetValue(cost.Key, out int count) || count < cost.Value) return;
            matches.Add(new Recipe { ResultId = id, Gold = gold, Costs = needed, Upgrade = upgrade });
        }

        public bool Execute(Recipe selected, out string message)
        {
            message = "配方已失效，请重新检查";
            if (selected == null) return false;
            List<Recipe> matches = FindRecipes(selected.ResultId, out message);
            Recipe recipe = matches.Find(r => r.Gold == selected.Gold && r.Upgrade == selected.Upgrade && SameCosts(r.Costs, selected.Costs));
            if (recipe == null) return false;
            EquipInstance product = EquipInstance.Create(recipe.ResultId);
            if (product == null || !SaveMgr.Instance.BeginOperation("升级合成")) return false;
            // 先完成托管转移，再广播扣金币事实，监听方不会看到半扣材料状态。
            foreach (var cost in recipe.Costs)
            {
                materials[cost.Key] -= cost.Value;
                if (materials[cost.Key] == 0) materials.Remove(cost.Key);
            }
            if (recipe.Upgrade) { equip = null; equipOwnerUnitId = 0; equipBoxIndex = -1; }
            output = product;
            if (recipe.Gold > 0) TeamMgr.Instance.SpendGold(recipe.Gold);
            Changed();
            message = "已生产：" + product.Name + "；剩余材料可拾回或离场自动回收";
            return true;
        }

        private static bool SameCosts(Dictionary<int, int> a, Dictionary<int, int> b)
        {
            if (b == null || a.Count != b.Count) return false;
            foreach (var pair in a) if (!b.TryGetValue(pair.Key, out int count) || pair.Value != count) return false;
            return true;
        }

        public ForgeSaveData Capture()
        {
            var data = new ForgeSaveData { input = Snapshot(equip), output = Snapshot(output), ownerId = equipOwnerUnitId, boxIndex = equipBoxIndex };
            foreach (var pair in materials) data.materials.Add(new ItemStackSaveData { itemId = pair.Key, count = pair.Value });
            return data;
        }

        private static EquipSaveData Snapshot(EquipInstance value) => value == null ? null : new EquipSaveData { equipId = value.ConfigId, durability = value.Durability };

        public void Restore(ForgeSaveData data)
        {
            Clear();
            if (data == null) return;
            equip = data.input == null || data.input.equipId == 0 ? null : EquipInstance.CreateForLoad(data.input.equipId, data.input.durability);
            output = data.output == null || data.output.equipId == 0 ? null : EquipInstance.CreateForLoad(data.output.equipId, data.output.durability);
            equipOwnerUnitId = data.ownerId;
            equipBoxIndex = data.boxIndex;
            foreach (var value in data.materials) materials.Add(value.itemId, value.count);
            Changed();
        }
    }
}

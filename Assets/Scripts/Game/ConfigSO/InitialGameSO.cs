using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>正式新游戏和GM共用的可调整初始内容；不修改已读取的旧档。</summary>
    [CreateAssetMenu(menuName = "TB配置/初始游戏")]
    public class InitialGameSO : TBConfigSO
    {
        public InitialGameConfig config = new InitialGameConfig();
        public static InitialGameConfig Current { get; private set; }
        public override string CategoryName => "初始游戏";
        public override int RuntimeId => config.id;
        public override string DisplayName => "新游戏初始内容";
        public override void InstallTo(TBConfigMgr mgr) { Current = config; }
    }

    [Serializable]
    public class InitialGameConfig
    {
        public int id = 1;
        public List<int> memberIds = new List<int> { 1, 2, 3, 4, 5 };
        public List<int> dispatchUnitIds = new List<int> { 1, 2, 3 };
        public int gold = 600;
        public List<PickupCostEntry> items = new List<PickupCostEntry>();
        public List<int> equipIds = new List<int>();
        public List<int> trinketIds = new List<int>();
        public int startingBagItemId = 4031;
        public int bagItemsPerMember = 1;

        public void Apply()
        {
            TeamMgr team = TeamMgr.Instance;
            if (memberIds == null || new HashSet<int>(memberIds).Count != memberIds.Count)
                throw new InvalidOperationException("初始成员配置为空或重复");
            foreach (int id in memberIds)
            {
                PlayerUnit unit = team.AddMember(id);
                if (unit == null) throw new InvalidOperationException("初始角色不存在：" + id);
                for (int i = 0; i < bagItemsPerMember; ++i)
                    if (!unit.Bag.AddItem(startingBagItemId)) throw new InvalidOperationException("初始随身道具无法入库");
            }
            foreach (PickupCostEntry item in items)
                if (item.count <= 0 || team.Warehouse.AddItem(item.itemId, item.count) != item.count)
                    throw new InvalidOperationException("初始仓库道具无法完整入库");
            foreach (int id in equipIds)
            {
                EquipInstance equip = EquipInstance.Create(id);
                if (equip == null || !team.EquipBox.AddEquip(equip.OwnerUnitId, equip))
                    throw new InvalidOperationException("初始装备无法入库：" + id);
            }
            foreach (int id in trinketIds)
                if (!team.Warehouse.AddTrinket(id)) throw new InvalidOperationException("初始饰品无法入库：" + id);
            if (gold < 0) throw new InvalidOperationException("初始金币不能为负数");
            team.AddGold(gold);
            GameRuntime.DispatchIndices.Clear();
            foreach (int id in dispatchUnitIds)
            {
                int index = memberIds.IndexOf(id);
                if (index < 0 || GameRuntime.DispatchIndices.Contains(index) || GameRuntime.DispatchIndices.Count >= TeamMgr.DispatchCount)
                    throw new InvalidOperationException("初始派遣配置非法");
                GameRuntime.DispatchIndices.Add(index);
            }
        }
    }
}

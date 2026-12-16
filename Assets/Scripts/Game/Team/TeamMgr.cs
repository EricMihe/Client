using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 团队管理器（大厅相关功能）
    /// 维护玩家团队中的所有角色（供队伍UI获取展示属性/装备/饰品穿戴情况）、
    /// 团队共用仓库（含仓库与角色间的道具/饰品流转），
    /// 以及进入副本前的派遣选择（从团队成员中选取至少一人、至多三人组成小队）
    /// </summary>
    public class TeamMgr : BaseManager<TeamMgr>
    {
        /// <summary>进入副本时的派遣人数上限</summary>
        public const int DispatchCount = 3;

        //团队中的所有角色（我方单位）
        private List<PlayerUnit> members = new List<PlayerUnit>();

        /// <summary>团队所有角色（只读，供队伍UI展示）</summary>
        public IReadOnlyList<PlayerUnit> Members => members;

        /// <summary>团队共用仓库（位于大地图广场房间/大厅）</summary>
        public Warehouse Warehouse { get; private set; } = new Warehouse();

        /// <summary>
        /// 团队装备箱（大厅中与仓库并列的存放功能 按角色分页签存放各自的装备
        /// 新角色解锁时自动添加其页签 装备的脱下入箱/从箱穿上/同部位互换见
        /// UnequipEquipToBox/EquipFromBox/SwapEquipWithBox）
        /// </summary>
        public EquipBox EquipBox { get; private set; } = new EquipBox();

        /// <summary>角色加入团队时广播（参数：角色单位配置ID 供事件系统上报"角色加入" 读档重建不广播）</summary>
        public event Action<int> OnMemberJoined;

        /// <summary>角色暂时离队时广播（参数：角色单位配置ID 装备箱页签保留 日后可重新入队）</summary>
        public event Action<int> OnMemberLeft;

        private TeamMgr() { }

        #region 金币（通用货币）

        /// <summary>
        /// 金币的道具配置ID（指向金币的道具配置 供UI取名称/描述展示；
        /// 金币作为通用货币不占仓库道具格 由仓库独立计数 商店购买等消费统一走 SpendGold）
        /// </summary>
        public const int GoldItemId = 4000;

        /// <summary>当前团队持有的金币数量</summary>
        public int Gold => Warehouse.Gold;

        /// <summary>
        /// 增加金币（战利品/任务奖励等入账统一走这里）
        /// </summary>
        public void AddGold(int count)
        {
            if (count <= 0)
                return;
            Warehouse.AddGold(count);
            Debug.Log($"[金币] 获得{count}金币 当前持有{Gold}");
        }

        /// <summary>
        /// 消耗金币（商店购买等消费统一走这里）
        /// </summary>
        /// <returns>金币不足时返回false 且不做任何扣除</returns>
        public bool SpendGold(int count)
        {
            if (!Warehouse.SpendGold(count))
            {
                Debug.Log($"[金币] 金币不足（需要{count} 持有{Gold}）");
                return false;
            }
            Debug.Log($"[金币] 消耗{count}金币 剩余{Gold}");
            return true;
        }

        #endregion

        #region 团队成员管理

        /// <summary>
        /// 按单位配置ID添加一名团队角色
        /// </summary>
        /// <returns>创建出的角色实例；配置不存在返回null</returns>
        public PlayerUnit AddMember(int unitConfigId)
        {
            UnitConfig config = TBConfigMgr.Instance.GetUnit(unitConfigId);
            if (config == null)
                return null;

            PlayerUnit member = new PlayerUnit(config);
            members.Add(member);
            //新角色解锁：装备箱同步添加该角色的专属页签
            EquipBox.AddTab(config.id);
            //世界状态中可能记有该角色的永久属性修正（事件变化投下的） 组建时一并应用
            WorldStateStore.Instance.ApplyAttrDeltas(member);
            Debug.Log($"[团队] 新角色[{member.Name}]加入团队");
            if (!SaveMgr.Instance.IsRestoring) OnMemberJoined?.Invoke(config.id);
            return member;
        }

        /// <summary>
        /// 按单位配置ID移除一名团队角色（调试/GM锁定角色用）
        /// 角色离队前先卸下全部饰品存入仓库（仓库格子不够时剩下的随角色一同移除）；
        /// 装备箱页签及其内容保留（重新解锁时直接沿用）；副本挑战期间不可移除
        /// </summary>
        /// <returns>是否移除成功（团队中没有该角色/副本期间都返回false）</returns>
        public bool RemoveMember(int unitConfigId)
        {
            //副本挑战期间不可移除角色（派遣队伍中可能正持有该角色）
            if (DungeonMgr.Instance.IsRunning)
            {
                Debug.Log("[团队] 副本挑战期间不能移除团队角色");
                return false;
            }
            for (int i = 0; i < members.Count; ++i)
            {
                if (members[i].Config.id != unitConfigId)
                    continue;
                PlayerUnit member = members[i];
                //身上的饰品尽量卸下入库（仓库满时剩下的随角色移除 不阻断锁定流程）
                List<EquipInstance> worn = member.UnequipAllTrinkets();
                for (int t = 0; t < worn.Count; ++t)
                    Warehouse.AddTrinket(worn[t]);
                members.RemoveAt(i);
                RemoveMemberIndex(GameRuntime.DispatchIndices, i);
                RemoveMemberIndex(GameRuntime.StandbyIndices, i);
                Debug.Log($"[团队] 角色[{member.Name}]离开团队（装备箱页签保留）");
                OnMemberLeft?.Invoke(unitConfigId);
                return true;
            }
            return false;
        }

        private static void RemoveMemberIndex(List<int> indices, int removed)
        {
            for (int i = indices.Count - 1; i >= 0; --i)
            {
                if (indices[i] == removed) indices.RemoveAt(i);
                else if (indices[i] > removed) --indices[i];
            }
        }

        /// <summary>
        /// 获取指定下标的角色（当玩家在队伍UI中选择一个角色时，
        /// 通过该角色实例展示其属性、当前装备和饰品穿戴情况等）
        /// </summary>
        public PlayerUnit GetMember(int index)
        {
            if (index < 0 || index >= members.Count)
                return null;
            return members[index];
        }

        /// <summary>
        /// 按单位配置ID获取团队中的角色（装备箱页签、装备商受理时根据角色ID反查角色用）
        /// </summary>
        /// <returns>对应角色；团队中没有该角色返回null</returns>
        public PlayerUnit GetMemberByUnitId(int unitId)
        {
            for (int i = 0; i < members.Count; ++i)
                if (members[i].Config.id == unitId)
                    return members[i];
            return null;
        }

        /// <summary>
        /// 卸下团队中所有成员身上的饰品并存入仓库（装备不受影响）
        /// 逐件卸下：仓库格子不够时剩下的饰品保持穿戴（避免卸下后无处存放而丢失）
        /// </summary>
        /// <returns>实际被卸下并存入仓库的饰品实例列表（供UI展示）</returns>
        public List<EquipInstance> UnequipAllMemberTrinkets()
        {
            List<EquipInstance> removed = new List<EquipInstance>();
            for (int i = 0; i < members.Count; ++i)
            {
                PlayerUnit member = members[i];
                //先拷一份当前穿戴列表 避免卸下过程中修改正在遍历的集合
                List<EquipInstance> worn = new List<EquipInstance>(member.Trinkets);
                for (int t = 0; t < worn.Count; ++t)
                {
                    if (!Warehouse.CanAddTrinket)
                    {
                        Debug.Log($"[团队] 仓库格子已满 剩下的饰品保持穿戴（已卸下存入{removed.Count}件）");
                        return removed;
                    }
                    //卸下的原件放入仓库存放（不是新建一件）
                    if (!member.UnequipTrinket(worn[t]))
                        continue;
                    Warehouse.AddTrinket(worn[t]);
                    removed.Add(worn[t]);
                }
            }

            Debug.Log($"[团队] 已卸下全部成员的饰品并存入仓库 共{removed.Count}件");
            return removed;
        }

        #endregion

        #region 仓库流转（大厅中使用 副本期间禁止更换装备）

        /// <summary>
        /// 将成员身上的那一件饰品卸下并存入仓库（卸下的就是那一件 带着自己的运行时状态进仓库）
        /// </summary>
        /// <returns>是否流转成功（仓库格子已满时不卸下 避免饰品无处存放）</returns>
        public bool UnequipTrinketToWarehouse(int memberIndex, EquipInstance trinket)
        {
            PlayerUnit member = GetMember(memberIndex);
            if (member == null)
                return false;
            //先确认仓库放得下 再从身上卸下
            if (!Warehouse.CanAddTrinket)
            {
                Debug.Log($"[团队] 仓库饰品页格子已满（{Warehouse.TrinketUsedSlots}/{Warehouse.TrinketCapacity}） 无法卸下饰品入库");
                return false;
            }
            if (!member.UnequipTrinket(trinket))
                return false;
            Warehouse.AddTrinket(trinket);
            return true;
        }

        /// <summary>
        /// 从仓库取出指定的那一件饰品给成员穿戴
        /// </summary>
        /// <returns>是否流转成功（仓库无这一件饰品/穿戴失败都返回false 且不改动仓库）</returns>
        public bool EquipTrinketFromWarehouse(int memberIndex, EquipInstance trinket)
        {
            PlayerUnit member = GetMember(memberIndex);
            if (member == null || trinket == null)
                return false;
            //先确认仓库中确实有这一件饰品（按实例比对 同配置的另一件不算）
            bool inWarehouse = false;
            for (int i = 0; i < Warehouse.Trinkets.Count; ++i)
            {
                if (Warehouse.Trinkets[i] == trinket)
                {
                    inWarehouse = true;
                    break;
                }
            }
            if (!inWarehouse)
                return false;
            //先尝试穿戴（饰品栏已满/重复穿戴会失败）成功后才从仓库移除
            if (!member.EquipTrinket(trinket))
                return false;
            Warehouse.RemoveTrinket(trinket);
            return true;
        }

        /// <summary>
        /// 将成员随身背包中指定格子的道具存入仓库（不叠加 一件占一格）
        /// </summary>
        /// <returns>是否流转成功（仓库格子已满时不从背包取出 避免道具丢失）</returns>
        public bool StoreBagItemToWarehouse(int memberIndex, int bagIndex)
        {
            PlayerUnit member = GetMember(memberIndex);
            if (member == null)
                return false;
            //先看仓库存不存得下 存不下就不从背包里拿出来
            int itemId = member.Bag.GetItemAt(bagIndex);
            if (itemId == 0)
                return false;
            if (!Warehouse.CanAddItem(itemId))
            {
                TBItemConfig config = TBConfigMgr.Instance.GetItem(itemId);
                Debug.Log($"[团队] 仓库{(config?.type == E_TBItemType.Material ? "材料" : "消耗品")}页格子已满 无法存入[{config?.name}]");
                return false;
            }
            if (member.Bag.RemoveAt(bagIndex) == 0)
                return false;
            Warehouse.AddItem(itemId);
            Debug.Log($"[团队] {member.Name} 将[{TBConfigMgr.Instance.GetItem(itemId)?.name}]存入仓库");
            return true;
        }

        /// <summary>
        /// 从仓库取出一个消耗品放入成员随身背包（仅限消耗品 材料不可携带）
        /// </summary>
        /// <returns>是否流转成功（背包已满/仓库数量不足都返回false）</returns>
        public bool TakeItemFromWarehouse(int memberIndex, int itemId)
        {
            PlayerUnit member = GetMember(memberIndex);
            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (member == null || item == null)
                return false;
            if (item.type != E_TBItemType.Consumable)
            {
                Debug.Log($"[团队] [{item.name}]不是消耗品 不能放入随身背包");
                return false;
            }
            if (member.Bag.IsFull)
            {
                Debug.Log($"[团队] {member.Name} 的随身背包已满");
                return false;
            }
            if (!Warehouse.RemoveItem(itemId))
                return false;
            member.Bag.AddItem(itemId);
            Debug.Log($"[团队] {member.Name} 从仓库取出[{item.name}]放入随身背包");
            return true;
        }

        #endregion

        #region 装备箱流转（大厅中使用 副本期间禁止更换装备）

        /// <summary>
        /// 点击装备箱中一件装备 与成员当前穿戴的同部位装备进行更换（武器只能换武器 服装只能换服装）：
        /// 换下的装备代替新穿上的装备的位置放回箱内（箱内格子原位互换 双侧都保序）
        /// </summary>
        /// <param name="memberIndex">团队成员下标</param>
        /// <param name="boxIndex">该角色页签内被点击的装备格子下标</param>
        /// <param name="wornEquip">要换下的当前穿戴的那一件装备</param>
        /// <returns>是否更换成功（箱内格子无效/穿戴失败都返回false 且不改动装备箱）</returns>
        public bool SwapEquipWithBox(int memberIndex, int boxIndex, EquipInstance wornEquip)
        {
            PlayerUnit member = GetMember(memberIndex);
            if (member == null || wornEquip == null)
                return false;
            //取出箱内被点击格子里的那一件装备（null表示格子无效）
            EquipInstance newEquip = EquipBox.GetEquipAt(member.Config.id, boxIndex);
            if (newEquip == null)
                return false;
            //先尝试穿戴侧的更换（副本期间/专属不符/未穿戴该装备都会失败）成功后才改动箱子
            if (!member.SwapEquip(wornEquip, newEquip))
                return false;
            //换下的那一件装备放回箱内原格子（代替新穿上的装备的位置）
            EquipBox.ReplaceAt(member.Config.id, boxIndex, wornEquip);
            Debug.Log($"[装备箱] {member.Name} 用箱内[{newEquip.Name}]换下[{wornEquip.Name}] 换下的装备已放回箱内原格子");
            return true;
        }

        /// <summary>
        /// 将成员身上穿戴的那一件装备完全脱下并存入其装备箱页签（脱下的就是那一件 带着自己的耐久入箱）
        /// 穿在身上的装备不能直接保养/升级改造：需要维修保养时先走本接口卸下入箱
        /// </summary>
        /// <returns>是否流转成功（该角色页签格子已满时不脱下 避免装备无处存放）</returns>
        public bool UnequipEquipToBox(int memberIndex, EquipInstance wornEquip)
        {
            PlayerUnit member = GetMember(memberIndex);
            if (member == null || wornEquip == null)
                return false;
            //先确认装备箱页签放得下 再从身上脱下
            if (!EquipBox.CanAddEquip(member.Config.id))
            {
                Debug.Log($"[装备箱] {member.Name} 的装备箱页签格子已满（{EquipBox.GetUsedSlots(member.Config.id)}/{EquipBox.GetCapacity(member.Config.id)}） 无法脱下装备入箱");
                return false;
            }
            if (!member.Unequip(wornEquip))
                return false;
            EquipBox.AddEquip(member.Config.id, wornEquip);
            return true;
        }

        /// <summary>
        /// 从装备箱取出指定格子的那一件装备给成员穿上（成员身上对应部位需为空位）
        /// </summary>
        /// <param name="memberIndex">团队成员下标</param>
        /// <param name="boxIndex">该角色页签内被点击的装备格子下标</param>
        /// <returns>是否流转成功（箱内格子无效/对应部位已有装备/穿戴失败都返回false 且不改动装备箱）</returns>
        public bool EquipFromBox(int memberIndex, int boxIndex)
        {
            PlayerUnit member = GetMember(memberIndex);
            if (member == null)
                return false;
            //取出箱内被点击格子里的那一件装备（null表示格子无效）
            EquipInstance equip = EquipBox.GetEquipAt(member.Config.id, boxIndex);
            if (equip == null)
                return false;
            //先尝试穿戴侧的穿上（副本期间/专属不符/等级不足/部位已有装备都会失败）成功后才改动箱子
            if (!member.Equip(equip))
                return false;
            EquipBox.RemoveEquip(member.Config.id, equip);
            Debug.Log($"[装备箱] {member.Name} 从箱内穿上[{equip.Name}]");
            return true;
        }

        #endregion

        #region 存档读档支持

        /// <summary>
        /// 读档用：清空全部团队成员（不走 RemoveMember 的饰品入库逻辑 由读档流程按存档重建）
        /// 仓库与装备箱由各自的 LoadReset 原地清空（实例不可替换 事件系统订阅了仓库的入库事件）
        /// </summary>
        public void LoadReset()
        {
            members.Clear();
        }

        #endregion

        #region 派遣

        /// <summary>
        /// 从团队成员中选取角色组成派遣队伍（进入副本用）
        /// </summary>
        /// <param name="memberIndices">选取的成员下标（至少一个、至多三个且不重复）</param>
        /// <returns>派遣队伍；选取不合法时返回null</returns>
        public List<PlayerUnit> Dispatch(List<int> memberIndices)
        {
            if (memberIndices == null || memberIndices.Count < 1 || memberIndices.Count > DispatchCount)
            {
                Debug.Log($"[团队] 派遣失败：须选取1~{DispatchCount}个角色");
                return null;
            }

            List<PlayerUnit> team = new List<PlayerUnit>();
            for (int i = 0; i < memberIndices.Count; ++i)
            {
                PlayerUnit member = GetMember(memberIndices[i]);
                //下标非法或重复选取都视为派遣失败
                if (member == null || team.Contains(member))
                {
                    Debug.Log("[团队] 派遣失败：选取的角色不合法或重复");
                    return null;
                }
                team.Add(member);
            }
            return team;
        }

        #endregion
    }
}

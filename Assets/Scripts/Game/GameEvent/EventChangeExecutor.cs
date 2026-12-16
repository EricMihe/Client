using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 事件变化执行器
    /// 事件触发后按配置顺序逐条执行 changes 列表（见 EventChangeConfig），变化分两类走两条路：
    ///   声明式——只往世界状态档案（WorldStateStore）记一笔"世界从此变成什么样"，
    ///            由商店/公会/副本/掉落/任务/剧本等下游系统在自己的查询入口按需自取，事件不指挥任何人；
    ///   命令式——立即调用下游系统的写入接口做一次动作（入库/入队/接取任务/升级/待播剧本等），
    ///            全部按"能做就做 做不了就作罢"处理（如出库时持有不足只打日志不报错 不阻断后续变化）；
    /// 剧本演出也只是其中一种变化（PlayScript）：没配这条变化的事件就是纯标记事件 不演出
    /// </summary>
    public static class EventChangeExecutor
    {
        /// <summary>
        /// 执行一个事件的全部变化（按配置顺序 单条变化出错只跳过该条 不影响其余变化）
        /// </summary>
        /// <param name="config">刚触发的事件配置</param>
        public static void Execute(GameEventConfig config)
        {
            if (config == null || config.changes == null)
                return;
            for (int i = 0; i < config.changes.Count; ++i)
                Execute(config.changes[i], config);
        }

        /// <summary>
        /// 执行一条变化（GM面板可单独调用某条变化做效果验证）
        /// </summary>
        /// <param name="change">要执行的变化配置</param>
        /// <param name="source">产生这条变化的事件（可为null 仅用于日志与待播剧本的归属登记）</param>
        public static void Execute(EventChangeConfig change, GameEventConfig source = null)
        {
            if (change == null)
                return;
            switch (change.type)
            {
                case E_EventChangeType.AddSceneInteractiveObj:
                case E_EventChangeType.CloseSceneInteractiveObj:
                    if (string.IsNullOrWhiteSpace(change.sceneName) || string.IsNullOrWhiteSpace(change.pointName)
                        || TBConfigMgr.Instance.GetInteractiveObj(change.targetId) == null)
                    {
                        Debug.LogWarning("[事件变化] 场景投放缺少有效场景、挂点或交互物配置");
                        break;
                    }
                    string placementKey = SceneLayoutCatalog.PlacementKey(change.sceneName, change.pointName, change.targetId);
                    if (change.type == E_EventChangeType.AddSceneInteractiveObj)
                        WorldStateStore.Instance.SetSwitch("consumed|" + placementKey, false);
                    WorldStateStore.Instance.SetSwitch(placementKey, change.type == E_EventChangeType.AddSceneInteractiveObj);
                    break;
                #region 声明式：写世界状态档案 由下游按需自取

                case E_EventChangeType.OpenFunctionalArea:
                    //开放与关闭互斥 最后一次变化说了算：先抹掉可能存在的关闭标记（否则会被 IsOpen 的关闭优先判定压住 开了也不生效）
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.AreaClosed(change.targetId), false);
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.AreaOpen(change.targetId), true);
                    //功能区开放本身也是一条可被其它事件监听的事实
                    GameEventMgr.Instance.Notify(E_GameEventTriggerType.AreaOpened, change.targetId);
                    break;

                case E_EventChangeType.CloseFunctionalArea:
                    //关闭：立起关闭标记 并抹掉开放标记（承载本区的商家会跟着一起关 见 VendorMgr.IsVendorOpen 的关闭优先判定）
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.AreaClosed(change.targetId), true);
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.AreaOpen(change.targetId), false);
                    break;

                case E_EventChangeType.VendorEnableService:
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.VendorService(change.targetId, (E_VendorService)change.subTargetId), true);
                    NotifyShopContextIfCurrent(change.targetId);
                    break;

                case E_EventChangeType.VendorDisableService:
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.VendorService(change.targetId, (E_VendorService)change.subTargetId), false);
                    NotifyShopContextIfCurrent(change.targetId);
                    break;

                case E_EventChangeType.VendorAddGoods:
                    //上架：解除可能存在的下架屏蔽 再登记动态货池条目
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.VendorGoodsBanned(change.targetId, (E_ShopGoodsType)change.subTargetId, change.extraId), false);
                    WorldStateStore.Instance.AddVendorGoods(change.targetId, (E_ShopGoodsType)change.subTargetId, change.extraId, change.value);
                    break;

                case E_EventChangeType.VendorRemoveGoods:
                    //下架：动态追加项直接删掉 配置自带的货池条目靠屏蔽开关挡住
                    WorldStateStore.Instance.RemoveVendorGoods(change.targetId, (E_ShopGoodsType)change.subTargetId, change.extraId);
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.VendorGoodsBanned(change.targetId, (E_ShopGoodsType)change.subTargetId, change.extraId), true);
                    break;

                case E_EventChangeType.OpenDungeon:
                    //同功能区：先抹掉关闭标记再立开放标记
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.DungeonClosed(change.targetId), false);
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.DungeonOpen(change.targetId), true);
                    break;

                case E_EventChangeType.CloseDungeon:
                    //只影响大厅能不能派遣（已开始的副本不会被打断 见 DungeonMgr.IsRunning）；已写下的节点池权重覆盖不跟着收回
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.DungeonClosed(change.targetId), true);
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.DungeonOpen(change.targetId), false);
                    break;

                case E_EventChangeType.ModifyDungeonNodeRoomWeight:
                    //value 是整数 故事件只能把节点池权重调成整数（≤0即该房间在此节点不再被抽中 见 WorldStateStore.SetNodeRoomWeight）
                    WorldStateStore.Instance.SetNodeRoomWeight(change.targetId, change.subTargetId, change.extraId, change.value);
                    break;

                case E_EventChangeType.AddUnitLoot:
                    //追加：先解除可能存在的掉落屏蔽（与商家的“开始贩卖某物”解除下架屏蔽同一范式 两条变化因此互为可逆 以最后一次写下的为准）
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.UnitLootBanned(change.targetId, change.subTargetId), false);
                    WorldStateStore.Instance.AddUnitLoot(change.targetId, change.subTargetId);
                    break;

                case E_EventChangeType.AddScriptBranch:
                    // 旧事件保持只读，先按永久映射解析，绝不把旧下标当作当前排列位置。
                    try
                    {
                        DialogueScriptConfig script = TBConfigMgr.Instance.GetDialogueScript(change.targetId);
                        string nodeId = string.IsNullOrEmpty(change.scriptNodeId)
                            ? DialogueFlow.LegacyNodeId(script, change.subTargetId) : change.scriptNodeId;
                        WorldStateStore.Instance.AddScriptBranch(change.targetId, nodeId, change.branch);
                    }
                    catch (System.ArgumentException e)
                    {
                        Debug.LogWarning($"[事件变化] 剧本{change.targetId}追加分支失败：{e.Message}");
                    }
                    catch (System.InvalidOperationException e)
                    {
                        Debug.LogWarning($"[事件变化] 剧本{change.targetId}追加分支失败：{e.Message}");
                    }
                    break;

                case E_EventChangeType.QuestAppear:
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.QuestAppear(change.targetId), true);
                    //任务出现同样是一条可被其它事件监听的事实
                    GameEventMgr.Instance.Notify(E_GameEventTriggerType.QuestAppeared, change.targetId);
                    break;

                case E_EventChangeType.ModifyUnitBaseAttribute:
                    ModifyBaseAttribute(change.targetId, (E_AttributeType)change.subTargetId, change.value);
                    break;

                case E_EventChangeType.InteractiveObjPlayScript:
                    //一次性投放：这里只把剧本挂到那个交互物上（不立即入队）玩家点击它时才入队并被取走 见 InteractiveObj.ConsumePendingScript
                    WorldStateStore.Instance.AddInteractiveObjScript(change.targetId, change.subTargetId);
                    break;

                case E_EventChangeType.RemoveUnitLoot:
                    //屏蔽的是“这个单位掉这件物品”这件事：配置掉落表里命中的条目权重按0处理 事件追加的必定掉落也一并跳过
                    WorldStateStore.Instance.SetSwitch(WorldStateKey.UnitLootBanned(change.targetId, change.subTargetId), true);
                    break;

                #endregion

                #region 命令式：立即调下游接口

                case E_EventChangeType.PlayScript:
                    GameEventMgr.Instance.EnqueueScript(change.targetId, source != null ? source.id : 0);
                    break;

                case E_EventChangeType.MemberJoin:
                    TeamMgr.Instance.AddMember(change.targetId);
                    break;

                case E_EventChangeType.MemberLeave:
                    TeamMgr.Instance.RemoveMember(change.targetId);
                    break;

                case E_EventChangeType.StoreInItem:
                    TeamMgr.Instance.Warehouse.AddItem(change.targetId, Mathf.Max(1, change.value));
                    break;

                case E_EventChangeType.TakeOutItem:
                    TakeOutItem(change.targetId, Mathf.Max(1, change.value));
                    break;

                case E_EventChangeType.StoreInEquip:
                    StoreInEquip(change.targetId);
                    break;

                case E_EventChangeType.TakeOutEquip:
                    TakeOutEquip(change.targetId);
                    break;

                case E_EventChangeType.StoreInTrinket:
                    TeamMgr.Instance.Warehouse.AddTrinket(change.targetId);
                    break;

                case E_EventChangeType.TakeOutTrinket:
                    TakeOutTrinket(change.targetId);
                    break;

                case E_EventChangeType.StoreInGold:
                    TeamMgr.Instance.Warehouse.AddGold(change.value);
                    break;

                case E_EventChangeType.TakeOutGold:
                    if (!TeamMgr.Instance.Warehouse.SpendGold(change.value))
                        Debug.Log($"[事件变化] 货币不足 跳过出库{change.value}金币");
                    break;

                case E_EventChangeType.QuestAutoAccept:
                    if (QuestMgr.Instance.Accept(change.targetId) == null)
                        Debug.Log($"[事件变化] 任务{change.targetId}当前不可接取 跳过自动接取");
                    break;

                case E_EventChangeType.QuestAutoAbandon:
                    if (!QuestMgr.Instance.Abandon(change.targetId))
                        Debug.Log($"[事件变化] 任务{change.targetId}未在进行中 跳过自动放弃");
                    break;

                case E_EventChangeType.MemberLevelUp:
                    LevelUpMember(change.targetId, change.value);
                    break;

                case E_EventChangeType.MemberLearnSkillLevel:
                    LearnSkillLevel(change.targetId, change.subTargetId, Mathf.Max(1, change.value));
                    break;

                #endregion

                default:
                    Debug.LogWarning($"[事件变化] 未实现的变化类型[{change.type}]（事件{(source != null ? source.name : "?")}）");
                    break;
            }
        }

        #region 命令式变化的具体落地

        //永久修改基础属性：记档案（供之后入队/读档重建的成员补上）并立即作用到已在队中的该角色
        private static void ModifyBaseAttribute(int unitId, E_AttributeType type, int delta)
        {
            if (delta == 0)
                return;
            WorldStateStore.Instance.AddAttrDelta(unitId, type, delta);
            PlayerUnit member = TeamMgr.Instance.GetMemberByUnitId(unitId);
            member?.Attributes.ModifyBase(type, delta);
        }

        //道具出库：持有不足就只扣能扣的部分（"没有就作罢"）
        private static void TakeOutItem(int itemId, int count)
        {
            Warehouse warehouse = TeamMgr.Instance.Warehouse;
            int have = warehouse.GetCount(itemId);
            if (have <= 0)
            {
                Debug.Log($"[事件变化] 仓库没有道具{itemId} 跳过出库");
                return;
            }
            warehouse.RemoveItems(itemId, Mathf.Min(have, count));
        }

        //装备入库：装备是角色专属 存入其专属角色的装备箱页签（页签不存在即该角色还没来过 作罢）
        private static void StoreInEquip(int equipId)
        {
            EquipConfig config = TBConfigMgr.Instance.GetEquip(equipId);
            if (config == null)
                return;
            if (!TeamMgr.Instance.EquipBox.AddEquip(config.ownerUnitId, equipId))
                Debug.Log($"[事件变化] 装备{equipId}入库失败（专属角色{config.ownerUnitId}的页签不存在或已满）跳过");
        }

        //装备出库：从专属角色页签里挑一件同配置的装备移除（没有就作罢）
        private static void TakeOutEquip(int equipId)
        {
            EquipConfig config = TBConfigMgr.Instance.GetEquip(equipId);
            if (config == null)
                return;
            IReadOnlyList<EquipInstance> equips = TeamMgr.Instance.EquipBox.GetEquips(config.ownerUnitId);
            for (int i = 0; i < equips.Count; ++i)
            {
                if (equips[i].ConfigId != equipId)
                    continue;
                TeamMgr.Instance.EquipBox.RemoveEquip(config.ownerUnitId, equips[i]);
                return;
            }
            Debug.Log($"[事件变化] 装备箱没有装备{equipId} 跳过出库");
        }

        //饰品出库：从仓库饰品栏挑一件同配置的饰品移除（没有就作罢）
        private static void TakeOutTrinket(int equipId)
        {
            IReadOnlyList<EquipInstance> trinkets = TeamMgr.Instance.Warehouse.Trinkets;
            for (int i = 0; i < trinkets.Count; ++i)
            {
                if (trinkets[i].ConfigId != equipId)
                    continue;
                TeamMgr.Instance.Warehouse.RemoveTrinket(trinkets[i]);
                return;
            }
            Debug.Log($"[事件变化] 仓库没有饰品{equipId} 跳过出库");
        }

        //角色升多少级：直接抬等级（不走经验）并补齐新达等级要求的技能招式（角色不在队中则作罢）
        private static void LevelUpMember(int unitId, int count)
        {
            if (count <= 0)
                return;
            PlayerUnit member = TeamMgr.Instance.GetMemberByUnitId(unitId);
            if (member == null)
            {
                Debug.Log($"[事件变化] 角色{unitId}不在队中 跳过升级");
                return;
            }
            member.LevelUpBy(count);
        }

        //角色习得某技能到某等级：未习得先习得 再逐级升到目标等级（角色不在队中则作罢）
        private static void LearnSkillLevel(int unitId, int actionId, int level)
        {
            PlayerUnit member = TeamMgr.Instance.GetMemberByUnitId(unitId);
            if (member == null)
            {
                Debug.Log($"[事件变化] 角色{unitId}不在队中 跳过习得技能{actionId}");
                return;
            }
            member.LearnToLevel(actionId, level);
        }

        //商家服务开关变化后通知UI重算页签（上面 VendorEnableService/VendorDisableService 两条变化专用）
        //只有改的正是“当前所在商家”才需要广播：页签集合只由 GameRuntime.CurrentVendorId 推导（见 VendorInstance.ShopFunctions），
        //改别家店对页签没有任何影响；vendorId=0 也不是合法商家（且会与“不在任何商家处”的 CurrentVendorId=0 误撞）一并跳过；
        //仍是广播而非直接调面板：与本执行器“声明式变化不指挥任何人”的分工一致（见类注释）
        private static void NotifyShopContextIfCurrent(int vendorId)
        {
            if (vendorId != 0 && vendorId == GameRuntime.CurrentVendorId)
                EventCenter.Instance.EventTrigger(WorldEventType.E_ShopContextChange);
        }

        #endregion
    }
}

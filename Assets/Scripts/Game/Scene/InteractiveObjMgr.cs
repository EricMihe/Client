using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 场景交互物管理器（交互物的注册表 以及"要动到别人家状态"那部分逻辑的唯一收口）
    /// 派生类只负责"点击后想干什么" 涉及花费结算、入库路由、掉落抽取与全体效果的部分都在这里统一裁决：
    ///   ① 注册表——交互物 OnEnable/OnDisable 时进出 切场景自动回收靠它找到场景里还活着的拾取物；
    ///   ② 可拾取物——配置式（场景摆放）与运行时式（宝箱掉落生成）共用同一套：花费校验 → 容量预检 → 扣费 → 入库 → 收尾；
    ///   ③ 中立单位——宝箱开箱抽取掉落并在场景中生成“掉落出来”的可拾取物（未配掉落预制体时退回直接入库）/ 路标展示说明 / 全体效果恢复我方全体生命或法力；
    ///   ④ 入库路由——战利品背包只在副本运行期存在；装备只能入其专属角色的装备箱页签；饰品只入仓库饰品栏
    ///      （配置的目标与这些硬约束冲突时按约束改道并给出日志 见 DepositEquip）
    /// 每条**成功**路径的末尾都调 InteractiveObj.FinishInteract（对象是否随之消失由配置 consumeOnInteract 决定）
    /// 失败路径（花费不足/存不下/抽不出东西等）一律不调 对象因此留在场景里可以再试；
    /// 切场景自动回收是唯一无条件收走的场合 故直接用 Consume（见 OnSceneLeaving）
    /// 本管理器不持久化任何状态：拾取物与宝箱的"已收取"只体现在场景对象是否还在（重新进场景由场景自己决定摆不摆）
    /// </summary>
    public class InteractiveObjMgr : BaseManager<InteractiveObjMgr>
    {
        //场景里当前存活的交互物（进出由 InteractiveObj 的 OnEnable/OnDisable 驱动）
        private readonly List<InteractiveObj> liveObjs = new List<InteractiveObj>();

        private InteractiveObjMgr() { }

        /// <summary>场景里当前存活的交互物（只读 供调试与场景侧查询 不要通过它增删）</summary>
        public IReadOnlyList<InteractiveObj> LiveObjs => liveObjs;

        #region 注册表

        /// <summary>交互物启用时登记（由 InteractiveObj.OnEnable 调用 重复登记自动忽略）</summary>
        public void Register(InteractiveObj obj)
        {
            if (obj == null || liveObjs.Contains(obj))
                return;
            liveObjs.Add(obj);
        }

        /// <summary>交互物禁用或销毁时注销（由 InteractiveObj.OnDisable 调用 没登记过则什么都不做）</summary>
        public void Unregister(InteractiveObj obj)
        {
            if (obj == null)
                return;
            liveObjs.Remove(obj);
        }

        /// <summary>
        /// 切场景前调用（由 SceneMgr 的两个加载入口挂钩）：
        /// 把配了"切场景自动回收"且**完全免费**的拾取物收入配置指定的存储（玩家过场忘了拿也不会丢）
        /// 需要花费的拾取物一律不自动回收：那是玩家要主动决定买不买的东西 不能替他花钱
        /// </summary>
        public void OnSceneLeaving()
        {
            //遍历快照：回收会消耗对象（OnDisable 会回头改注册表）不要边遍历边改
            List<InteractiveObj> snapshot = new List<InteractiveObj>(liveObjs);
            for (int i = 0; i < snapshot.Count; ++i)
            {
                PickupInteractiveObj pickup = snapshot[i] as PickupInteractiveObj;
                if (pickup == null || pickup.Consumed)
                    continue;
                InteractiveObjConfig config = pickup.Config;
                if (config == null || !config.autoCollectOnLeave || !IsFree(config))
                    continue;
                if (Deposit(config.pickupIsEquip, config.pickupId, config.pickupCount, config.pickupTarget, config.pickupEquipOwnerUnitId))
                {
                    Debug.Log($"[交互物] 拾取物[{config.id}]在切场景前自动收入");
                    pickup.Consume();
                }
            }
        }

        #endregion

        #region 可拾取交互物

        /// <summary>
        /// 尝试拾取一个可拾取交互物（点击时由 PickupInteractiveObj 调用）
        /// 顺序是"先查花费 → 再查存不存得下 → 才扣费 → 最后入库"：任何一步不成立都不产生任何消耗 只给一条提示
        /// </summary>
        /// <returns>是否拾取成功（成功后按 PickupInteractiveObj.FinishInteract 的规则决定对象是否被收走）</returns>
        public bool TryPickup(PickupInteractiveObj obj)
        {
            if (obj == null || obj.Consumed)
                return false;
            //拾取内容：配置式取自配置 运行时式（宝箱掉落）取自对象上直接指定的值
            int id = obj.PickupId;
            bool isEquip = obj.PickupIsEquip;
            int count = obj.PickupCount;
            E_PickupTarget target = obj.PickupTarget;
            int ownerUnitId = obj.PickupEquipOwnerUnitId;
            if (id == 0)
            {
                Debug.LogWarning($"[交互物] 拾取物[{obj.configId}]没有可拾取的内容 无法拾取");
                return false;
            }

            //花费只对有配置的拾取物生效（宝箱掉落出来的运行时拾取物一律免费）
            InteractiveObjConfig config = obj.Config;
            string reason;

            //花费不够：不扣任何东西 直接告诉玩家缺什么
            if (config != null && !CheckCost(config, out reason))
            {
                Tip(reason);
                return false;
            }

            //存不下：同样不扣费（免得扣了钱却没拿到东西）
            if (!CanDeposit(isEquip, id, count, target, ownerUnitId, out reason))
            {
                Tip(reason);
                return false;
            }

            if (config != null)
                PayCost(config);
            if (!Deposit(isEquip, id, count, target, ownerUnitId))
            {
                //能走到这里只剩"没有容量预检接口"的那一类（仓库饰品栏）存不下 把刚扣的花费原样退回
                if (config != null)
                    RefundCost(config);
                Tip("存放空间不足 没能拾取");
                return false;
            }
            Tip($"获得[{ItemName(isEquip, id)}]" + (isEquip || count <= 1 ? "" : $" ×{count}"));
            //收尾统一走 FinishInteract：运行时式（宝箱掉落）一律收走 配置式按 consumeOnInteract 决定（见 PickupInteractiveObj）
            obj.FinishInteract();
            return true;
        }

        #endregion

        #region 中立单位（宝箱/路标/全体效果）

        /// <summary>
        /// 使用一个中立单位交互物（点击时由 UnitInteractiveObj 调用 已过"非战斗状态"的门控）
        /// 具体行为按 neutralKind 分派；后续补充新的中立单位种类时在这里加一个分支即可
        /// </summary>
        public void UseNeutralUnit(UnitInteractiveObj obj)
        {
            if (obj == null)
                return;
            InteractiveObjConfig config = obj.Config;
            if (config == null)
                return;
            switch (config.neutralKind)
            {
                case E_NeutralUnitKind.Chest:
                    OpenChest(obj, config);
                    break;
                case E_NeutralUnitKind.Signpost:
                    ShowSignpost(obj, config);
                    break;
                case E_NeutralUnitKind.GroupEffect:
                    UseGroupEffect(obj, config);
                    break;
                default:
                    Debug.LogWarning($"[交互物] 中立单位[{config.id}]的种类[{config.neutralKind}]还没有实现对应行为");
                    break;
            }
        }

        //开箱：先过开箱花费（与拾取共用 costGold/costItems）→ 按掉落表放回抽取若干件（与敌方单位掉落同一套权重语义 见 DungeonMgr.AppendUnitLoots）
        //→ 在宝箱位置逐件“掉落出来”生成可拾取交互物（玩家再逐个点击拾取 走同一套入库路由）→ 收尾（按 consumeOnInteract 决定是否收走宝箱）
        //未配掉落物预制体（chestLootPrefabPath 留空）时退回旧的“直接入库”行为 以免掉落物凭空消失
        //“开成功”才算交互完成：花费不足、抽不出东西、一件都存不下这三种失败一律不收走宝箱（玩家腾出钱和空间后还能再来开）
        private void OpenChest(UnitInteractiveObj obj, InteractiveObjConfig config)
        {
            if (obj.Consumed)
                return;
            if (config.chestLoots == null || config.chestLoots.Count == 0)
            {
                //配置里就没有掉落表：开箱动作本身是成功的（只是里面没东西）故同样走收尾
                Tip("这个宝箱是空的");
                obj.FinishInteract();
                return;
            }

            //开箱花费：不够就不开 不扣任何东西（与拾取同一套花费校验）
            if (!CheckCost(config, out string reason))
            {
                Tip(reason);
                return;
            }

            //掉落抽取（放回抽取：命中后不从表里移除 故同一个宝箱可以掉出多件同款 与单位掉落一致）
            int dropCount = RollDropCount(config.chestDropMin, config.chestDropMax);
            List<float> weights = new List<float>();
            for (int i = 0; i < config.chestLoots.Count; ++i)
                weights.Add(config.chestLoots[i].weight);
            List<UnitLootEntry> rolled = new List<UnitLootEntry>();
            for (int n = 0; n < dropCount; ++n)
            {
                int hitIndex = RandomEx.WeightedIndex(weights);
                if (hitIndex < 0)
                    break;   //权重全为≤0 抽不出任何东西
                rolled.Add(config.chestLoots[hitIndex]);
            }
            //抽不出东西就不开箱不扣费
            if (rolled.Count == 0)
            {
                Tip("这个宝箱是空的");
                return;
            }

            //到这里才真正开箱：扣开箱花费
            PayCost(config);

            //掉落物预制体齐备时在场景里逐件“掉落出来”；否则退回直接入库（避免掉落物凭空消失）
            if (!string.IsNullOrEmpty(config.chestLootPrefabPath))
            {
                Vector3 origin = obj.transform.position;
                for (int i = 0; i < rolled.Count; ++i)
                {
                    UnitLootEntry entry = rolled[i];
                    SpawnLootPickup(origin, entry.isEquip, entry.id, config.chestTarget, config.chestLootPrefabPath);
                }
                Tip($"宝箱开启了 掉出 {rolled.Count} 件物品");
            }
            else
            {
                Debug.LogWarning($"[交互物] 宝箱[{config.id}]未配 chestLootPrefabPath 掉落物无法在场景中生成 已退回直接入库");
                int obtained = 0;
                for (int i = 0; i < rolled.Count; ++i)
                {
                    UnitLootEntry entry = rolled[i];
                    if (Deposit(entry.isEquip, entry.id, 1, config.chestTarget, 0))
                        ++obtained;
                    else
                        Debug.LogWarning($"[交互物] 宝箱[{config.id}]抽中的[{ItemName(entry.isEquip, entry.id)}]存不下 已跳过");
                }
                if (obtained == 0)
                {
                    //一件都没存进去：把刚扣的开箱花费退回 且不消耗宝箱（玩家腾出空间后还能再来开）
                    RefundCost(config);
                    Tip("宝箱里的东西放不下 没能取出");
                    return;
                }
                Tip($"开箱得到 {obtained} 件物品" + (obtained < rolled.Count ? "（还有一些放不下）" : ""));
            }
            obj.FinishInteract();
        }

        //在场景中生成一个“掉落出来”的可拾取物（宝箱开箱用）：没有配置 免费拾取 入库目标沿用宝箱的 chestTarget
        //位置在宝箱附近小幅散开 免得多件掉落物完全重叠；预制体加载失败时该件退回直接入库 不至于凭空消失
        private void SpawnLootPickup(Vector3 origin, bool isEquip, int id, E_PickupTarget target, string prefabPath)
        {
            GameObject prefab = ResMgr.Instance.Load<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[交互物] 掉落物预制体[{prefabPath}]加载失败 该件[{ItemName(isEquip, id)}]退回直接入库");
                Deposit(isEquip, id, 1, target, 0);
                return;
            }
            Vector3 pos = origin + new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(-0.4f, 0.4f), 0f);
            GameObject go = Object.Instantiate(prefab, pos, Quaternion.identity);
            go.name = ItemName(isEquip, id);
            PickupInteractiveObj pickup = go.GetComponent<PickupInteractiveObj>();
            if (pickup == null)
            {
                //预制体上原本挂着别的交互物组件时换成可拾取的（一个对象只应有一个交互物组件）
                InteractiveObj other = go.GetComponent<InteractiveObj>();
                if (other != null)
                {
                    other.enabled = false;   //立即停用 避免同帧内新旧两个组件都响应鼠标消息
                    Object.Destroy(other);
                }
                pickup = go.AddComponent<PickupInteractiveObj>();
            }
            pickup.SetupRuntimePickup(id, isEquip, 1, target, ItemName(isEquip, id));
        }

        //路标：只展示说明文案 不产生任何状态变化（默认不收走对象 可以反复看；配了 consumeOnInteract 则读完即消失 可做一次性告示）
        //没有内容可展示时视为失败：不收走对象（免得玩家一次都没看到就没了）
        private void ShowSignpost(UnitInteractiveObj obj, InteractiveObjConfig config)
        {
            string text = !string.IsNullOrEmpty(config.hoverTips) ? config.hoverTips : config.title;
            if (string.IsNullOrEmpty(text))
            {
                Debug.LogWarning($"[交互物] 路标[{config.id}]既没有配 hoverTips 也没有配 title 无内容可展示");
                return;
            }
            Tip(text, 4f);
            obj.FinishInteract();
        }

        //全体效果：对我方全体施放一次（作用范围恒为我方全体 数值取 groupEffectValue 按各自上限截断）
        //用完即锁定：对象默认留在场景里但本次场景内不可再用（免得反复点击无限回血；要做成可重复使用需要另加次数/冷却配置）
        //配了 consumeOnInteract 的（一次性恢复点）则连带从场景里收走
        private void UseGroupEffect(UnitInteractiveObj obj, InteractiveObjConfig config)
        {
            if (config.groupEffectValue <= 0)
            {
                Debug.LogWarning($"[交互物] 全体效果[{config.id}]的 groupEffectValue 为{config.groupEffectValue} 无任何效果");
                return;
            }
            IReadOnlyList<PlayerUnit> members = TeamMgr.Instance.Members;
            if (members == null || members.Count == 0)
            {
                Tip("队伍里没有可作用的成员");
                return;
            }

            bool isHeal = config.groupEffectType == E_GroupEffectType.HealHp;
            int affected = 0;
            for (int i = 0; i < members.Count; ++i)
            {
                PlayerUnit member = members[i];
                if (member == null || !member.IsAlive)
                    continue;   //阵亡成员不吃普通治疗（与战斗中的治疗同一规则）
                if (isHeal)
                    member.Heal(config.groupEffectValue);
                else
                    member.RestoreMana(config.groupEffectValue);
                ++affected;
            }

            string what = isHeal ? "生命" : "法力";
            if (affected == 0)
            {
                Tip($"没有可恢复{what}的成员");
                return;
            }
            Tip($"全体恢复{what} {config.groupEffectValue} 点（{affected}名成员）");
            //先只做交互锁定：恢复类交互物默认是场景设施 用尽后应当还留在原地（销毁是帧末生效 锁定能立刻挡住同帧内的重复点击）
            obj.interactionLocked = true;
            obj.FinishInteract();
        }

        #endregion

        #region 花费（金币 + 材料）

        //是否完全免费（金币与材料都没有花费 切场景自动回收只认完全免费的拾取物）
        private static bool IsFree(InteractiveObjConfig config)
        {
            if (config.costGold > 0)
                return false;
            for (int i = 0; config.costItems != null && i < config.costItems.Count; ++i)
            {
                if (config.costItems[i] != null && config.costItems[i].count > 0)
                    return false;
            }
            return true;
        }

        //花费校验：金币与材料全部够才算够（reason 里给出第一条缺的东西 便于直接提示玩家）
        private static bool CheckCost(InteractiveObjConfig config, out string reason)
        {
            reason = null;
            if (config.costGold > 0 && TeamMgr.Instance.Gold < config.costGold)
            {
                reason = $"金币不足（需要{config.costGold} 当前{TeamMgr.Instance.Gold}）";
                return false;
            }
            for (int i = 0; config.costItems != null && i < config.costItems.Count; ++i)
            {
                PickupCostEntry cost = config.costItems[i];
                if (cost == null || cost.count <= 0)
                    continue;
                int held = TeamMgr.Instance.Warehouse.GetCount(cost.itemId);
                if (held < cost.count)
                {
                    TBItemConfig item = TBConfigMgr.Instance.GetItem(cost.itemId);
                    string itemName = item != null ? item.name : cost.itemId.ToString();
                    reason = $"[{itemName}]不足（需要{cost.count} 当前{held}）";
                    return false;
                }
            }
            return true;
        }

        //扣花费（调用前必须已通过 CheckCost）
        private static void PayCost(InteractiveObjConfig config)
        {
            if (config.costGold > 0)
                TeamMgr.Instance.SpendGold(config.costGold);
            for (int i = 0; config.costItems != null && i < config.costItems.Count; ++i)
            {
                PickupCostEntry cost = config.costItems[i];
                if (cost == null || cost.count <= 0)
                    continue;
                TeamMgr.Instance.Warehouse.RemoveItems(cost.itemId, cost.count);
            }
        }

        //退回花费（只在"已扣费但入库失败"时用 材料退回的是刚腾出来的那部分空间 一定放得下）
        private static void RefundCost(InteractiveObjConfig config)
        {
            if (config.costGold > 0)
                TeamMgr.Instance.AddGold(config.costGold);
            for (int i = 0; config.costItems != null && i < config.costItems.Count; ++i)
            {
                PickupCostEntry cost = config.costItems[i];
                if (cost == null || cost.count <= 0)
                    continue;
                TeamMgr.Instance.Warehouse.AddItem(cost.itemId, cost.count);
            }
        }

        #endregion

        #region 入库路由（拾取物与宝箱掉落共用）

        /// <summary>
        /// 容量预检：目标存储当前是否放得下这一批东西（放不下时 reason 给出原因 便于直接提示玩家）
        /// 仓库的饰品栏没有容量查询接口 这一类只能等实际存入时才知道结果（失败会退回花费）
        /// </summary>
        private static bool CanDeposit(bool isEquip, int id, int count, E_PickupTarget target, int fallbackOwnerUnitId, out string reason)
        {
            reason = null;
            if (id == 0 || count <= 0)
            {
                reason = "没有可存入的内容";
                return false;
            }

            //战利品背包只在副本运行期存在 不在副本中时改走常规入库路由（仓库/装备箱）
            LootBag lootBag = DungeonMgr.Instance.IsRunning ? DungeonMgr.Instance.LootBag : null;
            if (target == E_PickupTarget.LootBag && lootBag == null)
                Debug.LogWarning($"[交互物] 目标存储是战利品背包但当下不在副本中 改走仓库/装备箱 id={id}");

            if (lootBag != null && target == E_PickupTarget.LootBag)
            {
                bool ok = isEquip ? lootBag.CanAddEquip : lootBag.CanAddItem(id);
                if (!ok)
                    reason = "战利品背包放不下";
                return ok;
            }

            if (!isEquip)
            {
                if (!TeamMgr.Instance.Warehouse.CanAddItem(id))
                {
                    reason = "仓库对应标签页放不下";
                    return false;
                }
                return true;
            }

            EquipConfig equip = TBConfigMgr.Instance.GetEquip(id);
            if (equip == null)
            {
                reason = "装备配置缺失";
                return false;
            }
            if (equip.kind == E_EquipKind.Trinket)
                return true;   //饰品入仓库饰品栏 该栏没有容量查询接口 留给实际存入时判定
            int ownerUnitId = equip.ownerUnitId != 0 ? equip.ownerUnitId : fallbackOwnerUnitId;
            if (ownerUnitId == 0)
            {
                reason = "这件装备没有配归属角色 无处可存";
                return false;
            }
            if (!TeamMgr.Instance.EquipBox.CanAddEquip(ownerUnitId))
            {
                reason = "归属角色的装备箱页签已满";
                return false;
            }
            return true;
        }

        /// <summary>
        /// 把一批东西存入配置指定的存储（道具按件数叠组存入 装备/饰品按件数逐件生成独立实例）
        /// </summary>
        /// <returns>是否至少存入了一件（一件都没存进去才算失败）</returns>
        private static bool Deposit(bool isEquip, int id, int count, E_PickupTarget target, int fallbackOwnerUnitId)
        {
            if (id == 0)
                return false;
            if (count < 1)
                count = 1;
            if (isEquip)
            {
                int stored = 0;
                for (int n = 0; n < count; ++n)
                {
                    if (DepositEquip(id, target, fallbackOwnerUnitId))
                        ++stored;
                }
                return stored > 0;
            }
            return DepositItem(id, count, target) > 0;
        }

        //道具入库：返回实际存入的件数（战利品背包逐件拿取 仓库按组叠加存入）
        private static int DepositItem(int itemId, int count, E_PickupTarget target)
        {
            LootBag lootBag = DungeonMgr.Instance.IsRunning ? DungeonMgr.Instance.LootBag : null;
            if (target == E_PickupTarget.LootBag && lootBag != null)
            {
                int stored = 0;
                for (int n = 0; n < count; ++n)
                {
                    if (!lootBag.AddItem(itemId))
                        break;
                    ++stored;
                }
                return stored;
            }
            //装备箱只收装备 道具配到装备箱时按约束改道入仓库
            if (target == E_PickupTarget.EquipBox)
                Debug.LogWarning($"[交互物] 道具[{itemId}]的目标存储是装备箱 但装备箱只收装备 已改道入仓库");
            return TeamMgr.Instance.Warehouse.AddItem(itemId, count);
        }

        //装备/饰品入库（一件一件存 每件都是各自独立的实例）
        //硬约束：装备箱只收装备类且装备只能入其专属角色的页签；仓库只收饰品（没有存装备的接口）
        //故配置的目标与实际约束冲突时按约束改道 而不是直接失败
        private static bool DepositEquip(int equipId, E_PickupTarget target, int fallbackOwnerUnitId)
        {
            EquipConfig equip = TBConfigMgr.Instance.GetEquip(equipId);
            if (equip == null)
                return false;

            LootBag lootBag = DungeonMgr.Instance.IsRunning ? DungeonMgr.Instance.LootBag : null;
            if (target == E_PickupTarget.LootBag && lootBag != null)
                return lootBag.AddEquip(equipId);

            if (equip.kind == E_EquipKind.Trinket)
            {
                //饰品只入仓库的饰品栏（装备箱不收饰品 配到装备箱也按约束改道）
                if (target == E_PickupTarget.EquipBox)
                    Debug.LogWarning($"[交互物] 饰品[{equipId}]的目标存储是装备箱 但装备箱只收装备 已改道入仓库饰品栏");
                return TeamMgr.Instance.Warehouse.AddTrinket(equipId);
            }

            //装备：归属角色以装备配置为准（每件装备都是某个角色专属）拾取配置里的归属只作兜底
            int ownerUnitId = equip.ownerUnitId != 0 ? equip.ownerUnitId : fallbackOwnerUnitId;
            if (ownerUnitId == 0)
            {
                Debug.LogWarning($"[交互物] 装备[{equipId}]没有配归属角色 无法存入装备箱");
                return false;
            }
            if (target == E_PickupTarget.Warehouse)
                Debug.LogWarning($"[交互物] 装备[{equipId}]的目标存储是仓库 但仓库只收饰品 已改道入角色[{ownerUnitId}]的装备箱");
            return TeamMgr.Instance.EquipBox.AddEquip(ownerUnitId, equipId);
        }

        #endregion

        #region 工具

        //掉落件数：在[下限,上限]闭区间内随机（RandomEx.Range 是半开区间 故上限+1）上限配得比下限小时按下限处理
        private static int RollDropCount(int min, int max)
        {
            if (min <= 0)
                return 0;
            int upper = max > min ? max : min;
            return RandomEx.Range(min, upper + 1);
        }

        //道具或装备的展示名（配置缺失时退回ID字符串 便于日志与提示里定位）
        private static string ItemName(bool isEquip, int id)
        {
            if (isEquip)
            {
                EquipConfig equip = TBConfigMgr.Instance.GetEquip(id);
                return equip != null ? equip.name : id.ToString();
            }
            TBItemConfig item = TBConfigMgr.Instance.GetItem(id);
            return item != null ? item.name : id.ToString();
        }

        //统一走系统提示（顶部短暂显示后自动收起）面板没加载时静默跳过
        private static void Tip(string text, float duration = 2f)
        {
            if (TipPanel.Instance == null || string.IsNullOrEmpty(text))
                return;
            TipPanel.Instance.ShowSystemTip(text, duration);
        }

        #endregion
    }
}

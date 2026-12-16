using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 一条动态货池追加项（事件的"某一商店开始贩卖某物"变化产生 见 E_EventChangeType.VendorAddGoods）
    /// </summary>
    public class WorldVendorGoods
    {
        /// <summary>商家配置ID</summary>
        public int vendorId;

        /// <summary>货物类型</summary>
        public E_ShopGoodsType goodsType;

        /// <summary>货物配置ID（道具→TBItemConfig 饰品/装备→EquipConfig）</summary>
        public int goodsId;

        /// <summary>售价（金币）</summary>
        public int price;
    }

    /// <summary>
    /// 一条动态剧本分支追加项（事件的"为某一剧本添加某一分支"变化产生 见 E_EventChangeType.AddScriptBranch）
    /// </summary>
    public class WorldScriptBranch
    {
        /// <summary>剧本配置ID</summary>
        public int scriptId;

        /// <summary>追加到的稳定节点ID，与选项业务branchId无关</summary>
        public string nodeId;

        /// <summary>追加的选项内容（播放时与该节点配置里的固定选项合并 追加项排在后面）</summary>
        public DialogueChoiceConfig choice;
    }

    /// <summary>
    /// 一条副本节点房间池的权重覆盖项（事件的"调整某一副本某一节点池中某一房间的抽取占比"变化产生 见 E_EventChangeType.ModifyDungeonNodeRoomWeight）
    /// 覆盖的是节点池条目上的权重 不改房间配置也不改节点配置 故只对写下的那一个 副本+节点+房间 生效
    /// </summary>
    public class WorldNodeRoomWeight
    {
        /// <summary>副本配置ID</summary>
        public int dungeonId;

        /// <summary>节点在 DungeonConfig.nodes 列表中的下标</summary>
        public int nodeIndex;

        /// <summary>房间配置ID</summary>
        public int roomId;

        /// <summary>覆盖后的抽取权重（≤0 即该房间在此节点不再被抽中）</summary>
        public float weight;
    }

    /// <summary>
    /// 世界状态档案（事件的"声明式变化"落地处）
    /// 事件触发后产生的声明式变化不去指挥任何系统，而是在这里记一笔"世界从此变成什么样"，
    /// 各下游系统（商店/公会/副本/掉落/任务/剧本/属性）在自己的查询入口按需自取叠加，
    /// 从而保持"事件只记账 各系统按需自取"的既有分工（见 GameEventMgr）；
    /// 开关类状态用 (key → 开/关) 记录并可覆盖配置默认值（"关闭某功能"就是写一条false）；
    /// 追加类内容（货池/掉落/剧本分支）用列表记录；副本节点房间池的权重覆盖用四维列表记录；属性修改用累计增减量记录；
    /// 全部内容随存档持久化（见 SaveMgr.CaptureWorldState）
    /// </summary>
    public class WorldStateStore : BaseManager<WorldStateStore>
    {
        //开关类状态覆盖表（key 由 WorldStateKey 生成 值true=开启 false=关闭 未登记=按配置默认值）
        private Dictionary<string, bool> switches = new Dictionary<string, bool>();

        //动态货池追加项（商家ID → 追加的货物列表）
        private List<WorldVendorGoods> vendorGoods = new List<WorldVendorGoods>();

        //副本节点房间池的权重覆盖项（同一 副本+节点+房间 只保留一条 以最后一次为准）
        private List<WorldNodeRoomWeight> nodeRoomWeights = new List<WorldNodeRoomWeight>();

        //动态掉落追加项（单位ID → 追加的道具ID列表）
        private Dictionary<int, List<int>> unitLoots = new Dictionary<int, List<int>>();

        //交互物待投剧本项（交互物配置ID → 挂着待投放的剧本ID列表 点击时取走最早一条 见 InteractiveObjPlayScript）
        private Dictionary<int, List<int>> interactiveObjScripts = new Dictionary<int, List<int>>();

        //动态剧本分支追加项
        private List<WorldScriptBranch> scriptBranches = new List<WorldScriptBranch>();

        //角色基础属性的永久累计增减量（key=角色单位ID*100+属性枚举值 → 增减量 由 TeamMgr 组建成员时应用）
        private Dictionary<int, int> attrDeltas = new Dictionary<int, int>();

        public event System.Action OnChanged;

        private WorldStateStore() { }

        /// <summary>
        /// 清空全部世界状态（重开存档/读档前调用 之后由存档逐条写回）
        /// </summary>
        public void Clear()
        {
            switches.Clear();
            vendorGoods.Clear();
            nodeRoomWeights.Clear();
            unitLoots.Clear();
            interactiveObjScripts.Clear();
            scriptBranches.Clear();
            attrDeltas.Clear();
        }

        #region 开关类状态

        /// <summary>
        /// 写一条开关状态（同 key 重复写以最后一次为准 故"开启后又关闭"按时间顺序生效）
        /// </summary>
        public void SetSwitch(string key, bool on)
        {
            if (string.IsNullOrEmpty(key))
                return;
            switches[key] = on;
            OnChanged?.Invoke();
            Debug.Log($"[世界状态] {key} = {(on ? "开启" : "关闭")}");
        }

        /// <summary>
        /// 查一条开关状态（未被任何变化写过时返回配置的默认值 defaultOn）
        /// </summary>
        public bool GetSwitch(string key, bool defaultOn = false)
        {
            if (!string.IsNullOrEmpty(key) && switches.TryGetValue(key, out bool on))
                return on;
            return defaultOn;
        }

        /// <summary>全部开关状态（只读 供存档采集与GM面板展示）</summary>
        public IReadOnlyDictionary<string, bool> AllSwitches => switches;

        /// <summary>读档用：直写一条开关状态（不打日志）</summary>
        public void LoadSwitch(string key, bool on)
        {
            if (!string.IsNullOrEmpty(key))
                switches[key] = on;
        }

        #endregion

        #region 商店动态货池

        /// <summary>
        /// 追加一条动态货物（同一商家重复追加同一货物时只保留一条 以最新售价为准）
        /// </summary>
        public void AddVendorGoods(int vendorId, E_ShopGoodsType goodsType, int goodsId, int price)
        {
            for (int i = 0; i < vendorGoods.Count; ++i)
            {
                WorldVendorGoods exist = vendorGoods[i];
                if (exist.vendorId == vendorId && exist.goodsType == goodsType && exist.goodsId == goodsId)
                {
                    exist.price = price;
                    return;
                }
            }
            vendorGoods.Add(new WorldVendorGoods { vendorId = vendorId, goodsType = goodsType, goodsId = goodsId, price = price });
            Debug.Log($"[世界状态] 商家{vendorId}上架货物[{goodsType} {goodsId}] 售价{price}");
        }

        /// <summary>
        /// 移除一条动态货物追加项（配置里自带的货池条目改由屏蔽开关处理 见 WorldStateKey.VendorGoodsBanned）
        /// </summary>
        public void RemoveVendorGoods(int vendorId, E_ShopGoodsType goodsType, int goodsId)
        {
            for (int i = vendorGoods.Count - 1; i >= 0; --i)
            {
                WorldVendorGoods exist = vendorGoods[i];
                if (exist.vendorId == vendorId && exist.goodsType == goodsType && exist.goodsId == goodsId)
                    vendorGoods.RemoveAt(i);
            }
        }

        /// <summary>
        /// 查：指定商家的全部动态追加货物（无追加时返回空列表 调用方直接遍历即可）
        /// </summary>
        public List<WorldVendorGoods> GetVendorGoods(int vendorId)
        {
            List<WorldVendorGoods> result = new List<WorldVendorGoods>();
            for (int i = 0; i < vendorGoods.Count; ++i)
                if (vendorGoods[i].vendorId == vendorId)
                    result.Add(vendorGoods[i]);
            return result;
        }

        /// <summary>全部动态货物（只读 供存档采集）</summary>
        public IReadOnlyList<WorldVendorGoods> AllVendorGoods => vendorGoods;

        #endregion

        #region 副本节点房间池权重覆盖 / 单位动态掉落

        /// <summary>
        /// 覆盖某副本某节点池中某房间的抽取权重（同一处重复覆盖以最后一次为准 故"调高后又调低"按时间顺序生效）
        /// 权重≤0 即该房间在此节点不再被抽中；配置里的节点池条目本身不动 故之后可再被改回来
        /// （只影响抽取概率 不会把房间从池里删掉：剔除房间请用 RoomConfig.excludeIfEventTriggered）
        /// </summary>
        public void SetNodeRoomWeight(int dungeonId, int nodeIndex, int roomId, float weight)
        {
            for (int i = 0; i < nodeRoomWeights.Count; ++i)
            {
                WorldNodeRoomWeight exist = nodeRoomWeights[i];
                if (exist.dungeonId == dungeonId && exist.nodeIndex == nodeIndex && exist.roomId == roomId)
                {
                    exist.weight = weight;
                    Debug.Log($"[世界状态] 副本{dungeonId}节点{nodeIndex}房间{roomId}的抽取权重改为{weight}");
                    return;
                }
            }
            nodeRoomWeights.Add(new WorldNodeRoomWeight { dungeonId = dungeonId, nodeIndex = nodeIndex, roomId = roomId, weight = weight });
            Debug.Log($"[世界状态] 副本{dungeonId}节点{nodeIndex}房间{roomId}的抽取权重改为{weight}");
        }

        /// <summary>
        /// 查：某副本某节点池中某房间的抽取权重（未被任何变化覆盖过时返回节点池条目上的配置值 defaultWeight）
        /// </summary>
        public float GetNodeRoomWeight(int dungeonId, int nodeIndex, int roomId, float defaultWeight)
        {
            for (int i = 0; i < nodeRoomWeights.Count; ++i)
            {
                WorldNodeRoomWeight exist = nodeRoomWeights[i];
                if (exist.dungeonId == dungeonId && exist.nodeIndex == nodeIndex && exist.roomId == roomId)
                    return exist.weight;
            }
            return defaultWeight;
        }

        /// <summary>全部节点房间池权重覆盖项（只读 供存档采集）</summary>
        public IReadOnlyList<WorldNodeRoomWeight> AllNodeRoomWeights => nodeRoomWeights;

        /// <summary>追加一件贵重物品到某单位的掉落池（重复追加自动忽略）</summary>
        public void AddUnitLoot(int unitId, int itemId) => AddToBucket(unitLoots, unitId, itemId, "单位", "掉落");

        /// <summary>查：某单位被追加的掉落道具ID列表（无追加时返回null 调用方判空）</summary>
        public List<int> GetUnitLoots(int unitId) => unitLoots.TryGetValue(unitId, out List<int> list) ? list : null;

        /// <summary>全部单位掉落追加项（只读 供存档采集）</summary>
        public IReadOnlyDictionary<int, List<int>> AllUnitLoots => unitLoots;

        /// <summary>
        /// 查：某单位的某件掉落物是否已被事件屏蔽（配置掉落表里命中的条目抽不到 追加的必定掉落也一并跳过
        /// 见 E_EventChangeType.RemoveUnitLoot 与 DungeonMgr.AppendUnitLoots）
        /// </summary>
        public bool IsUnitLootBanned(int unitId, int itemId) => GetSwitch(WorldStateKey.UnitLootBanned(unitId, itemId));

        //"主对象ID → 追加ID列表"型档案的写入逻辑（重复项忽略 单位动态掉落与交互物待投剧本共用）
        private void AddToBucket(Dictionary<int, List<int>> buckets, int ownerId, int valueId, string ownerLabel, string valueLabel)
        {
            if (!buckets.TryGetValue(ownerId, out List<int> list))
            {
                list = new List<int>();
                buckets[ownerId] = list;
            }
            if (list.Contains(valueId))
                return;
            list.Add(valueId);
            Debug.Log($"[世界状态] {ownerLabel}{ownerId}追加{valueLabel}{valueId}");
        }

        /// <summary>读档用：直写一条节点房间池权重覆盖项（不打日志）</summary>
        public void LoadNodeRoomWeight(int dungeonId, int nodeIndex, int roomId, float weight)
        {
            for (int i = 0; i < nodeRoomWeights.Count; ++i)
            {
                WorldNodeRoomWeight exist = nodeRoomWeights[i];
                if (exist.dungeonId == dungeonId && exist.nodeIndex == nodeIndex && exist.roomId == roomId)
                {
                    exist.weight = weight;
                    return;
                }
            }
            nodeRoomWeights.Add(new WorldNodeRoomWeight { dungeonId = dungeonId, nodeIndex = nodeIndex, roomId = roomId, weight = weight });
        }

        /// <summary>读档用：直写一条单位掉落追加项（不打日志）</summary>
        public void LoadUnitLoot(int unitId, int itemId) => LoadToBucket(unitLoots, unitId, itemId);

        private void LoadToBucket(Dictionary<int, List<int>> buckets, int ownerId, int valueId)
        {
            if (!buckets.TryGetValue(ownerId, out List<int> list))
            {
                list = new List<int>();
                buckets[ownerId] = list;
            }
            if (!list.Contains(valueId))
                list.Add(valueId);
        }

        #endregion

        #region 剧本动态分支

        /// <summary>
        /// 为某剧本的稳定节点追加一个选项（复制并稳定化引用，不修改源事件配置）
        /// </summary>
        public void AddScriptBranch(int scriptId, string nodeId, DialogueChoiceConfig choice)
        {
            if (choice == null)
                return;
            LoadScriptBranch(scriptId, nodeId, choice);
            Debug.Log($"[世界状态] 剧本{scriptId}节点{nodeId}追加分支[{choice.text}]");
        }

        /// <summary>
        /// 查：某剧本稳定节点被追加的选项（无追加时返回null 调用方判空 见 DialoguePanel）
        /// </summary>
        public List<DialogueChoiceConfig> GetScriptBranches(int scriptId, string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId)) return null;
            List<DialogueChoiceConfig> result = null;
            for (int i = 0; i < scriptBranches.Count; ++i)
            {
                WorldScriptBranch branch = scriptBranches[i];
                if (branch.scriptId != scriptId || branch.nodeId != nodeId || branch.choice == null)
                    continue;
                if (result == null)
                    result = new List<DialogueChoiceConfig>();
                result.Add(branch.choice);
            }
            return result;
        }

        /// <summary>全部剧本分支追加项（只读 供存档采集）</summary>
        public IReadOnlyList<WorldScriptBranch> AllScriptBranches => scriptBranches;

        /// <summary>读档用：校验并写入稳定节点分支（不打日志、不执行事件，失效引用抛错）</summary>
        public void LoadScriptBranch(int scriptId, string nodeId, DialogueChoiceConfig choice)
        {
            DialogueScriptConfig script = TBConfigMgr.Instance.GetDialogueScript(scriptId);
            if (DialogueFlow.FindNode(script, nodeId) < 0)
                throw new System.InvalidOperationException($"剧本{scriptId}的追加节点{nodeId}不存在或不唯一");
            DialogueChoiceConfig stable = DialogueFlow.StableChoice(script, choice);
            scriptBranches.Add(new WorldScriptBranch { scriptId = scriptId, nodeId = nodeId, choice = stable });
        }

        #endregion

        #region 交互物待投剧本

        /// <summary>
        /// 为某个交互物挂上一条待投放的剧本（事件的“为某一交互物投放一条剧本”变化产生）
        /// 挂着不动：等玩家点击那个交互物时才入队并被取走（一次性 见 TakeInteractiveObjScript）；
        /// 同一交互物同一条剧本只挂一份（重复投放自动忽略 与追加掉落同一范式）
        /// </summary>
        public void AddInteractiveObjScript(int objId, int scriptId)
            => AddToBucket(interactiveObjScripts, objId, scriptId, "交互物", "待投剧本");

        /// <summary>
        /// 取走某个交互物挂着的最早一条待投剧本（取出即从档案里移除 故每条只会投放一次）
        /// 由 InteractiveObj 在点击时调用：先把这条入队 再由交互物自己的逻辑入队它配置的固定剧本
        /// 于是投放的这条排在前面先播（待播队列先入先播）
        /// </summary>
        /// <returns>剧本配置ID（0=没有待投剧本）</returns>
        public int TakeInteractiveObjScript(int objId)
        {
            if (!interactiveObjScripts.TryGetValue(objId, out List<int> list) || list.Count == 0)
                return 0;
            int scriptId = list[0];
            list.RemoveAt(0);
            //取空后把键一并摘掉（存档采集与GM面板因此不会看到空列表）
            if (list.Count == 0)
                interactiveObjScripts.Remove(objId);
            return scriptId;
        }

        /// <summary>全部交互物待投剧本项（只读 供存档采集）</summary>
        public IReadOnlyDictionary<int, List<int>> AllInteractiveObjScripts => interactiveObjScripts;

        /// <summary>读档用：直写一条交互物待投剧本项（不打日志）</summary>
        public void LoadInteractiveObjScript(int objId, int scriptId) => LoadToBucket(interactiveObjScripts, objId, scriptId);

        #endregion

        #region 角色基础属性永久修改

        /// <summary>
        /// 累加一名角色某项基础属性的永久增减量（已在队中的成员立即生效 之后入队/读档重建的成员由 TeamMgr 补上）
        /// </summary>
        public void AddAttrDelta(int unitId, E_AttributeType type, int delta)
        {
            if (delta == 0)
                return;
            int key = AttrKey(unitId, type);
            attrDeltas.TryGetValue(key, out int old);
            attrDeltas[key] = old + delta;
            Debug.Log($"[世界状态] 角色{unitId}基础{type}永久{(delta > 0 ? "+" : "")}{delta}（累计{old + delta}）");
        }

        /// <summary>
        /// 查：一名角色某项基础属性的永久累计增减量（无修改返回0）
        /// </summary>
        public int GetAttrDelta(int unitId, E_AttributeType type)
        {
            attrDeltas.TryGetValue(AttrKey(unitId, type), out int delta);
            return delta;
        }

        /// <summary>
        /// 把某角色的全部永久属性修改应用到其属性面板上（组建/重建成员时调用 见 TeamMgr.AddMember）
        /// </summary>
        public void ApplyAttrDeltas(PlayerUnit unit)
        {
            if (unit == null || unit.Config == null)
                return;
            int unitId = unit.Config.id;
            foreach (E_AttributeType type in System.Enum.GetValues(typeof(E_AttributeType)))
            {
                int delta = GetAttrDelta(unitId, type);
                if (delta != 0)
                    unit.Attributes.ModifyBase(type, delta);
            }
        }

        /// <summary>全部属性修改项（只读 供存档采集 key=角色单位ID*100+属性枚举值）</summary>
        public IReadOnlyDictionary<int, int> AllAttrDeltas => attrDeltas;

        /// <summary>读档用：直写一条属性修改项（不打日志 不应用到成员 由成员重建时统一应用）</summary>
        public void LoadAttrDelta(int unitId, E_AttributeType type, int delta)
        {
            if (delta != 0)
                attrDeltas[AttrKey(unitId, type)] = delta;
        }

        //属性档案的复合key（角色单位ID*100+属性枚举值 属性种类远少于100 足够容纳）
        private static int AttrKey(int unitId, E_AttributeType type) => unitId * 100 + (int)type;

        /// <summary>把复合key还原成角色单位ID与属性类型（存档写回用）</summary>
        public static void SplitAttrKey(int key, out int unitId, out E_AttributeType type)
        {
            unitId = key / 100;
            type = (E_AttributeType)(key % 100);
        }

        #endregion
    }

    /// <summary>
    /// 世界状态开关的key生成器（统一在此拼字符串 避免各处硬编码拼错）
    /// key 形如 "类别|主对象ID|副对象ID|第三维ID" 全部由声明式变化写入、由各下游系统查询
    /// </summary>
    public static class WorldStateKey
    {
        /// <summary>功能区已开放（见 E_EventChangeType.OpenFunctionalArea）</summary>
        public static string AreaOpen(int areaId) => $"AreaOpen|{areaId}";

        /// <summary>功能区已被关闭（压过 AreaOpen 与配置的默认开放/解锁事件 见 E_EventChangeType.CloseFunctionalArea）</summary>
        public static string AreaClosed(int areaId) => $"AreaClosed|{areaId}";

        /// <summary>商家某项功能的开关覆盖（见 VendorEnableService/VendorDisableService）</summary>
        public static string VendorService(int vendorId, E_VendorService service) => $"VendorSvc|{vendorId}|{(int)service}";

        /// <summary>商家某件货物被下架（配置自带货池条目的屏蔽开关 见 VendorRemoveGoods）</summary>
        public static string VendorGoodsBanned(int vendorId, E_ShopGoodsType type, int goodsId) => $"VendorBan|{vendorId}|{(int)type}|{goodsId}";

        /// <summary>副本已开放（见 OpenDungeon）</summary>
        public static string DungeonOpen(int dungeonId) => $"DungeonOpen|{dungeonId}";

        /// <summary>副本已被关闭（压过 DungeonOpen 与配置的解锁事件 见 CloseDungeon）</summary>
        public static string DungeonClosed(int dungeonId) => $"DungeonClosed|{dungeonId}";

        /// <summary>任务已出现在任务板上（见 QuestAppear）</summary>
        public static string QuestAppear(int questId) => $"QuestAppear|{questId}";

        /// <summary>某单位的某件掉落物已被屏蔽（配置掉落表与追加的必定掉落都不再掉出 见 RemoveUnitLoot）</summary>
        public static string UnitLootBanned(int unitId, int itemId) => $"UnitLootBan|{unitId}|{itemId}";
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace TBGame
{
    /// <summary>统一保存准入、原子文件替换、恢复事务及跨异步操作的前置快照。</summary>
    public partial class SaveMgr
    {
        public bool HasValidGame { get; private set; }
        public bool IsRestoring { get; private set; }
        public string CurrentSceneName { get; set; } = "Map";
        public bool HasOperationSnapshot => operationSnapshot != null;
        public bool OperationFaulted { get; private set; }
        private SaveGameData operationSnapshot;
        private int stableFrame;
        private bool writing;

        /// <summary>在任何扣物、上报或取走一次性剧本之前调用。嵌套功能共享最外层快照。</summary>
        public bool BeginOperation(string name)
        {
            if (!HasValidGame || IsRestoring || OperationFaulted) return false;
            stableFrame = Time.frameCount + 2;
            if (operationSnapshot != null) return true;
            if (DungeonMgr.Instance.IsRunning) return false;
            try
            {
                SaveGameData before = Capture();
                if (!WriteAtomic(AutoSlotIndex, before, "操作前：" + name, true)) return false;
                operationSnapshot = before;
                return true;
            }
            catch (Exception e)
            {
                LastOpMsg = "无法建立安全快照，操作未执行：" + e.Message;
                Debug.LogWarning("[存档] " + LastOpMsg);
                return false;
            }
        }

        public void MarkOperationFault(Exception error)
        {
            OperationFaulted = true;
            Debug.LogException(error);
            LastOpMsg = "功能执行异常，已保留操作前临时档，请返回菜单重新加载";
        }

        private void TryCompleteOperation()
        {
            if (operationSnapshot == null || IsRestoring || OperationFaulted) return;
            if (SceneMgr.Instance.IsLoading || DungeonMgr.Instance.IsRunning || DialogueMgr.Instance.IsPlaying
                || GameActionPanel.HoldsOperation || GameEventMgr.Instance.HasPlayablePending())
            {
                stableFrame = Time.frameCount + 2;
                return;
            }
            if (Time.frameCount < stableFrame) return;
            operationSnapshot = null;
        }

        /// <summary>先完整序列化并刷盘，再原子替换；失败时绝不退化为覆盖写原档。</summary>
        private bool WriteAtomic(int index, SaveGameData source, string name, bool automatic)
        {
            if (writing) throw new InvalidOperationException("保存正在进行，请勿重入");
            writing = true;
            try
            {
                Validate(source);
                SaveGameData data = JsonUtility.FromJson<SaveGameData>(JsonUtility.ToJson(source));
                data.saveName = string.IsNullOrEmpty(name) ? "手动存档 " + index : name;
                data.saveTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                data.isAuto = automatic;
                byte[] bytes = new UTF8Encoding(false).GetBytes(JsonUtility.ToJson(data, true));
                Directory.CreateDirectory(SaveDir);
                string path = SlotPath(index);
                string temporary = path + ".tmp";
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
                else File.Move(temporary, path);
                slotCache = null;
                LastOpMsg = "已保存到" + (index == AutoSlotIndex ? "临时档" : "独立档位 " + index);
            }
            finally { writing = false; }
            if (!IsRestoring) NotifySafely(OnSaved, index);
            return true;
        }

        private bool ReplaceGame(int index, SaveGameData requested)
        {
            if (IsRestoring || writing || SceneMgr.Instance.IsLoading || DialogueMgr.Instance.IsPlaying)
            {
                LastOpMsg = "场景或演出正在执行，暂不能替换游戏";
                return false;
            }
            SaveGameData backup = null;
            bool wasValid = HasValidGame;
            int oldSlot = CurrentSlot;
            int oldPlaySlot = PlaySlot;
            bool changed = false;
            try
            {
                if (requested != null) Validate(requested);
                backup = Capture();
                HasValidGame = false;
                IsRestoring = true;
                changed = true;
                if (requested == null)
                {
                    ResetRuntime();
                    CurrentSceneName = "Map";
                    // 新游戏的获得/入队事实是真实发生的，恢复旧档则不重新上报。
                    IsRestoring = false;
                    OnNewGameSetup?.Invoke();
                    QuestMgr.Instance.Init();
                    IsRestoring = true;
                    requested = Capture();
                    Validate(requested);
                }
                else Restore(requested);
                // 从手动档开始游玩也只建立临时副本，不修改手动源档。
                WriteAtomic(AutoSlotIndex, requested, index == AutoSlotIndex ? requested.saveName : "从独立档位 " + index + " 继续", true);
                HasValidGame = true;
                CurrentSlot = AutoSlotIndex;
                PlaySlot = AutoSlotIndex;
                operationSnapshot = null;
                OperationFaulted = false;
                pendingAuto = false;
                autoTimer = 0;
            }
            catch (Exception e)
            {
                if (changed && backup != null)
                {
                    IsRestoring = true;
                    try { Restore(backup); }
                    catch (Exception rollbackError)
                    {
                        HasValidGame = false;
                        OperationFaulted = true;
                        Debug.LogException(rollbackError);
                        LastOpMsg = "恢复失败且回滚异常，已禁止保存；磁盘原档仍保留";
                        return false;
                    }
                }
                HasValidGame = wasValid;
                CurrentSlot = oldSlot;
                PlaySlot = oldPlaySlot;
                LastOpMsg = "读档/初始化失败，已保持原游戏：" + e.Message;
                Debug.LogWarning("[存档] " + LastOpMsg);
                return false;
            }
            finally { IsRestoring = false; }
            DialogueMgr.Instance.AbortPlayback();
            LastOpMsg = "游戏已准备就绪；后续自动保存只写临时档";
            NotifySafely(OnGameReplaced, index);
            NotifySafely(OnLoaded, index);
            return true;
        }

        private static void NotifySafely(Action<int> signal, int index)
        {
            if (signal == null) return;
            foreach (Action<int> listener in signal.GetInvocationList())
                try { listener(index); } catch (Exception e) { Debug.LogException(e); }
        }

        /// <summary>对完整对象图与外部配置引用做预检；不再静默跳过失效物品或角色。</summary>
        private static void Validate(SaveGameData data)
        {
            Require(data != null && data.version == SaveVersion, "不支持的存档版本");
            Require(data.team != null && data.quest != null && data.gameEvent != null && data.worldState != null, "存档缺少核心模块");
            // 新增字段向旧v4档兼容；核心模块缺失不自动修补。
            data.forge = data.forge ?? new ForgeSaveData();
            data.shelves = data.shelves ?? new List<VendorShelfSaveData>();
            data.dispatchIndices = data.dispatchIndices ?? new List<int>();
            data.standbyIndices = data.standbyIndices ?? new List<int>();
            if (string.IsNullOrEmpty(data.sceneName)) data.sceneName = "Map";
            ValidateGraph(data);
            ValidateDialogueSaveData(data);
            TBConfigMgr cfg = TBConfigMgr.Instance;
            TeamSaveData team = data.team;
            Require(team.gold >= 0 && team.warehouseTrinketCapacity > 0, "仓库容量或金币非法");
            var sections = new HashSet<int>();
            foreach (var section in team.warehouseSections)
                Require(Enum.IsDefined(typeof(E_TBItemType), section.type) && sections.Add(section.type)
                    && section.capacity > 0 && section.expandedTimes >= 0, "仓库页签非法或重复");
            Require(sections.Count == Enum.GetValues(typeof(E_TBItemType)).Length, "仓库页签不完整");
            foreach (var item in team.warehouseItems) ValidateItem(item, cfg);
            foreach (var value in team.warehouseTrinkets) ValidateEquip(value, cfg, E_EquipKind.Trinket);
            Require(team.warehouseTrinkets.Count <= team.warehouseTrinketCapacity, "饰品容量不足");
            foreach (var section in team.warehouseSections)
            {
                int used = team.warehouseItems.FindAll(i => (int)cfg.AllItems[i.itemId].type == section.type).Count;
                Require(used <= section.capacity, "道具容量不足");
            }
            var tabs = new HashSet<int>();
            foreach (var tab in team.equipBoxTabs)
            {
                Require(cfg.AllUnits.ContainsKey(tab.unitId) && tabs.Add(tab.unitId) && tab.capacity > 0
                    && tab.equips.Count <= tab.capacity, "装备箱页签非法或重复");
                foreach (var value in tab.equips) ValidateEquip(value, cfg, E_EquipKind.Equip, tab.unitId);
            }
            var units = new HashSet<int>();
            foreach (var member in team.members)
            {
                Require(cfg.AllUnits.ContainsKey(member.unitId) && units.Add(member.unitId) && tabs.Contains(member.unitId), "成员或装备箱引用失效");
                Require(member.level > 0 && member.exp >= 0 && member.skillDrawCount > 0 && member.bagCapacity > 0
                    && member.bagItemIds.Count <= member.bagCapacity, "成员数值非法");
                foreach (int id in member.bagItemIds)
                    Require(cfg.AllItems.ContainsKey(id) && cfg.AllItems[id].type == E_TBItemType.Consumable, "背包道具失效");
                foreach (var skill in member.learnedSkills)
                    Require(cfg.AllActions.ContainsKey(skill.actionId) && skill.level > 0, "技能账本失效");
                foreach (int id in member.skillPoolActionIds) Require(cfg.AllActions.ContainsKey(id), "技能池引用失效");
                foreach (var value in member.wornEquips) ValidateEquip(value, cfg, E_EquipKind.Equip, member.unitId);
                foreach (var value in member.trinkets) ValidateEquip(value, cfg, E_EquipKind.Trinket);
                Require(member.trinkets.Count <= PlayerUnit.MaxTrinketCount, "饰品穿戴数量非法");
            }
            foreach (int id in data.dispatchIndices) Require(id >= 0 && id < team.members.Count, "派遣成员失效");
            foreach (int id in data.standbyIndices) Require(id >= 0 && id < team.members.Count, "待命成员失效");
            foreach (var quest in data.quest.activeQuests)
                Require(cfg.AllQuests.ContainsKey(quest.questId) && quest.progress.Count == cfg.AllQuests[quest.questId].goals.Count, "任务或目标结构变更");
            foreach (int id in data.quest.deliveredIds) Require(cfg.AllQuests.ContainsKey(id), "已交付任务失效");
            foreach (int id in data.gameEvent.triggeredIds) Require(cfg.AllGameEvents.ContainsKey(id), "事件记录失效");
            foreach (var script in data.gameEvent.pendingScripts)
                Require(cfg.AllDialogueScripts.ContainsKey(script.scriptId) && Enum.IsDefined(typeof(E_ScriptPlayTiming), script.timing), "待播剧本失效");
            foreach (var fact in data.gameEvent.facts)
                Require(Enum.IsDefined(typeof(E_GameEventTriggerType), fact.reportType) && fact.count >= 0, "事实记录非法");
            if (data.forge.input != null && data.forge.input.equipId != 0) ValidateEquip(data.forge.input, cfg);
            if (data.forge.output != null && data.forge.output.equipId != 0) ValidateEquip(data.forge.output, cfg);
            var materialIds = new HashSet<int>();
            foreach (var item in data.forge.materials)
                Require(cfg.AllItems.ContainsKey(item.itemId) && item.count > 0 && materialIds.Add(item.itemId), "托管材料非法");
            foreach (var shelf in data.shelves)
            {
                Require(cfg.AllVendors.ContainsKey(shelf.vendorId), "商家引用失效");
                foreach (var slot in shelf.slots)
                {
                    Require(Enum.IsDefined(typeof(E_ShopGoodsType), slot.goodsType) && slot.price >= 0, "商品价格或类型非法");
                    bool equipment = (E_ShopGoodsType)slot.goodsType == E_ShopGoodsType.Equip || (E_ShopGoodsType)slot.goodsType == E_ShopGoodsType.Trinket;
                    Require(equipment ? cfg.AllEquips.ContainsKey(slot.configId) : cfg.AllItems.ContainsKey(slot.configId), "商品引用失效");
                }
            }
            if (data.areaId != 0)
                Require(cfg.AllFunctionalAreas.ContainsKey(data.areaId)
                    && (string.IsNullOrEmpty(cfg.AllFunctionalAreas[data.areaId].sceneName)
                        || cfg.AllFunctionalAreas[data.areaId].sceneName == data.sceneName), "功能区与场景不一致");
            Require(Application.CanStreamedLevelBeLoaded(data.sceneName), "存档场景未加入构建列表：" + data.sceneName);
        }

        private static void ValidateGraph(object value)
        {
            if (value == null) throw new InvalidDataException("存档包含空模块或空条目");
            Type type = value.GetType();
            if (type.IsValueType || value is string) return;
            if (value is IEnumerable list)
            {
                foreach (object item in list) ValidateGraph(item);
                return;
            }
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                object child = field.GetValue(value);
                if (field.FieldType == typeof(string) || (value is ForgeSaveData && (field.Name == "input" || field.Name == "output"))) continue;
                ValidateGraph(child);
            }
        }

        private static void ValidateItem(ItemStackSaveData item, TBConfigMgr cfg)
        {
            Require(cfg.AllItems.ContainsKey(item.itemId) && item.count > 0, "道具引用或数量非法");
            TBItemConfig config = cfg.AllItems[item.itemId];
            Require(item.count <= (Warehouse.IsStackableType(config) ? Math.Max(1, config.maxStack) : 1), "道具叠组超出上限");
        }

        private static void ValidateEquip(EquipSaveData value, TBConfigMgr cfg, E_EquipKind? kind = null, int owner = 0)
        {
            Require(cfg.AllEquips.ContainsKey(value.equipId), "装备引用失效：" + value.equipId);
            EquipConfig config = cfg.AllEquips[value.equipId];
            Require((kind == null || config.kind == kind) && (owner == 0 || config.ownerUnitId == owner), "装备类型或归属不匹配");
            Require(value.durability >= 0 && value.durability <= config.maxDurability, "装备耐久非法");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }
    }
}

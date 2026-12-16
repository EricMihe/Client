using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 回合制玩法配置中心
    /// 统一管理所有行动/状态/单位/道具/装备/房间/副本配置的注册与查询
    /// 目前通过代码注册（见 TBDemoData），后期可无缝替换为 Excel/Json 表加载
    /// </summary>
    public class TBConfigMgr : BaseManager<TBConfigMgr>
    {
        private Dictionary<int, ActionConfig> actionDic = new Dictionary<int, ActionConfig>();
        private Dictionary<int, StatusConfig> statusDic = new Dictionary<int, StatusConfig>();
        private Dictionary<int, UnitConfig> unitDic = new Dictionary<int, UnitConfig>();
        private Dictionary<int, TBItemConfig> itemDic = new Dictionary<int, TBItemConfig>();
        private Dictionary<int, EquipConfig> equipDic = new Dictionary<int, EquipConfig>();
        private Dictionary<int, RoomConfig> roomDic = new Dictionary<int, RoomConfig>();
        private Dictionary<int, DungeonConfig> dungeonDic = new Dictionary<int, DungeonConfig>();
        private Dictionary<int, VendorConfig> vendorDic = new Dictionary<int, VendorConfig>();
        private Dictionary<int, QuestConfig> questDic = new Dictionary<int, QuestConfig>();
        private Dictionary<int, GameEventConfig> gameEventDic = new Dictionary<int, GameEventConfig>();
        private Dictionary<int, DialogueScriptConfig> dialogueScriptDic = new Dictionary<int, DialogueScriptConfig>();
        private Dictionary<int, InteractiveObjConfig> interactiveObjDic = new Dictionary<int, InteractiveObjConfig>();
        private Dictionary<int, FunctionalAreaConfig> functionalAreaDic = new Dictionary<int, FunctionalAreaConfig>();

        private TBConfigMgr() { }

        #region 注册接口

        public void Register(ActionConfig config) => Add(actionDic, config.id, config, "行动");
        public void Register(StatusConfig config) => Add(statusDic, config.id, config, "状态");
        public void Register(UnitConfig config) => Add(unitDic, config.id, config, "单位");
        public void Register(TBItemConfig config) => Add(itemDic, config.id, config, "道具");
        public void Register(EquipConfig config) => Add(equipDic, config.id, config, "装备");
        public void Register(RoomConfig config) => Add(roomDic, config.id, config, "房间");
        public void Register(DungeonConfig config) => Add(dungeonDic, config.id, config, "副本");
        public void Register(VendorConfig config) => Add(vendorDic, config.id, config, "商家");
        public void Register(QuestConfig config) => Add(questDic, config.id, config, "任务");
        public void Register(GameEventConfig config) => Add(gameEventDic, config.id, config, "游戏事件");
        public void Register(DialogueScriptConfig config) => Add(dialogueScriptDic, config.id, config, "剧本");
        public void Register(InteractiveObjConfig config) => Add(interactiveObjDic, config.id, config, "交互物");
        public void Register(FunctionalAreaConfig config) => Add(functionalAreaDic, config.id, config, "功能区");

        //统一的添加逻辑 重复ID时给出警告并覆盖 便于排查配置错误
        private void Add<T>(Dictionary<int, T> dic, int id, T config, string label)
        {
            if (dic.ContainsKey(id))
                Debug.LogWarning($"TBConfigMgr:{label}配置ID重复 id={id} 将被覆盖");
            dic[id] = config;
        }

        #endregion

        #region 查询接口

        public ActionConfig GetAction(int id) => Get(actionDic, id, "行动");
        public StatusConfig GetStatus(int id) => Get(statusDic, id, "状态");
        public UnitConfig GetUnit(int id) => Get(unitDic, id, "单位");
        public TBItemConfig GetItem(int id) => Get(itemDic, id, "道具");
        public EquipConfig GetEquip(int id) => Get(equipDic, id, "装备");
        public RoomConfig GetRoom(int id) => Get(roomDic, id, "房间");
        public DungeonConfig GetDungeon(int id) => Get(dungeonDic, id, "副本");
        public VendorConfig GetVendor(int id) => Get(vendorDic, id, "商家");
        public QuestConfig GetQuest(int id) => Get(questDic, id, "任务");
        public GameEventConfig GetGameEvent(int id) => Get(gameEventDic, id, "游戏事件");
        public DialogueScriptConfig GetDialogueScript(int id) => Get(dialogueScriptDic, id, "剧本");
        public InteractiveObjConfig GetInteractiveObj(int id) => Get(interactiveObjDic, id, "交互物");
        public FunctionalAreaConfig GetFunctionalArea(int id) => Get(functionalAreaDic, id, "功能区");

        //统一的查询逻辑 查不到时给出错误日志 便于排查配置遗漏
        private T Get<T>(Dictionary<int, T> dic, int id, string label) where T : class
        {
            if (dic.TryGetValue(id, out T config))
                return config;
            Debug.LogError($"TBConfigMgr:未找到{label}配置 id={id}");
            return null;
        }

        #endregion

        #region 遍历接口（调试/GM工具/配置迁移用）

        /// <summary>全部行动配置（只读 供调试工具与配置迁移遍历 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, ActionConfig> AllActions => actionDic;

        /// <summary>全部状态配置（只读 供调试工具与配置迁移遍历 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, StatusConfig> AllStatuses => statusDic;

        /// <summary>全部房间配置（只读 供调试工具与配置迁移遍历 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, RoomConfig> AllRooms => roomDic;

        /// <summary>全部剧本配置（只读 供调试工具与配置迁移遍历 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, DialogueScriptConfig> AllDialogueScripts => dialogueScriptDic;

        /// <summary>全部单位配置（只读 供调试工具遍历展示 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, UnitConfig> AllUnits => unitDic;

        /// <summary>全部道具配置（只读 供调试工具遍历展示 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, TBItemConfig> AllItems => itemDic;

        /// <summary>全部装备/饰品配置（只读 供调试工具遍历展示 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, EquipConfig> AllEquips => equipDic;

        /// <summary>全部任务配置（只读 供任务板遍历展示可接取任务 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, QuestConfig> AllQuests => questDic;

        /// <summary>全部游戏事件配置（只读 供 GameEventMgr 遍历匹配触发条件 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, GameEventConfig> AllGameEvents => gameEventDic;

        /// <summary>全部商家配置（只读 供 VendorMgr 收集当前开放的商家与地点列表枚举展示 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, VendorConfig> AllVendors => vendorDic;

        /// <summary>全部副本配置（只读 供 DungeonMgr 收集当前开放的副本 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, DungeonConfig> AllDungeons => dungeonDic;

        /// <summary>全部场景交互物配置（只读 供场景生成侧遍历 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, InteractiveObjConfig> AllInteractiveObjs => interactiveObjDic;

        /// <summary>全部功能区配置（只读 供 FunctionalAreaMgr 收集当前开放的功能区 不要通过它修改配置）</summary>
        public IReadOnlyDictionary<int, FunctionalAreaConfig> AllFunctionalAreas => functionalAreaDic;

        #endregion

        /// <summary>
        /// 清空所有已注册配置（用于重新加载配置表）
        /// </summary>
        public void Clear()
        {
            actionDic.Clear();
            statusDic.Clear();
            unitDic.Clear();
            itemDic.Clear();
            equipDic.Clear();
            roomDic.Clear();
            dungeonDic.Clear();
            vendorDic.Clear();
            questDic.Clear();
            gameEventDic.Clear();
            dialogueScriptDic.Clear();
            interactiveObjDic.Clear();
            functionalAreaDic.Clear();
        }
    }
}

using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 交互物创建工厂（预制体无关）
    /// 两件事分开决定：
    /// 1. 用哪个预制体 —— 由配置的 prefabPath 决定（Resources下的完整路径 外观与动画全归预制体管）；
    /// 2. 挂哪个组件 —— 由配置的 type 决定（行为完全由类型决定 与预制体长什么样无关）。
    /// 因此同一套预制体可以复用于任意类型的交互物；以后新增带动画/特效的预制体只需要改配置的 prefabPath，
    /// 不需要改任何代码。
    ///
    /// prefabPath 留空表示该交互物不支持动态创建（返回null并给出日志）此时应由场景预先摆放对象，
    /// 在对象上填 configId 并挂好对应类型的组件（或用 Attach 补挂）
    /// </summary>
    public static class InteractiveObjFactory
    {
        /// <summary>
        /// 按配置ID创建一个交互物（配置缺失/未填预制体/预制体加载失败时返回null并给出日志）
        /// </summary>
        /// <param name="configId">交互物配置ID</param>
        /// <param name="position">世界坐标</param>
        /// <param name="parent">父对象（null表示挂在场景根上）</param>
        /// <param name="rotation">朝向（默认不旋转）</param>
        public static InteractiveObj Create(int configId, Vector3 position, Transform parent = null, Quaternion rotation = default)
        {
            InteractiveObjConfig config = TBConfigMgr.Instance.GetInteractiveObj(configId);
            if (config == null)
                return null;
            string path = string.IsNullOrEmpty(config.prefabPath) ? DefaultPath(config.type) : config.prefabPath;
            GameObject prefab = ResMgr.Instance.Load<GameObject>(path);
            if (prefab == null && path != DefaultPath(config.type))
                prefab = ResMgr.Instance.Load<GameObject>(DefaultPath(config.type));
            if (prefab == null)
            {
                Debug.LogWarning($"[交互物] 预制体[{config.prefabPath}]加载失败 无法创建交互物 id={configId}");
                return null;
            }
            if (rotation.Equals(default(Quaternion))) rotation = Quaternion.identity;
            GameObject go = Object.Instantiate(prefab, position, rotation, parent);
            //对象名用配置的展示名 便于在场景层级里辨认（配置没填名称时沿用预制体名）
            go.name = string.IsNullOrEmpty(config.title) ? prefab.name : config.title;
            return Attach(go, config);
        }

        /// <summary>
        /// 给一个已存在的对象按配置类型挂上对应的交互物组件并初始化
        /// （场景里预先摆放的对象用它补挂组件；工厂内部创建后也走这里 两条路的行为完全一致）
        /// 对象上已有正确类型的组件时直接复用初始化 不重复挂
        /// </summary>
        public static T CreatePresentation<T>(string path, string fallback, Vector3 position, Transform parent) where T : InteractiveObj
        {
            GameObject prefab = string.IsNullOrEmpty(path) ? null : Resources.Load<GameObject>(path);
            if (prefab == null) prefab = Resources.Load<GameObject>(fallback);
            if (prefab == null) throw new System.InvalidOperationException("缺少表现预制体：" + fallback);
            GameObject go = Object.Instantiate(prefab, position, Quaternion.identity, parent);
            T target = null;
            foreach (InteractiveObj component in go.GetComponentsInChildren<InteractiveObj>(true))
            {
                if (component.gameObject == go && component.GetType() == typeof(T) && target == null)
                    target = (T)component;
                else { component.enabled = false; Object.Destroy(component); }
            }
            if (target == null) target = go.AddComponent<T>();
            target.SetupByConfig(0);
            target.PlacementIdentity = null;
            target.RuntimeAction = null;
            target.interactionLocked = false;
            target.EnsureClickCollider();
            return target;
        }

        public static InteractiveObj Attach(GameObject go, InteractiveObjConfig config)
        {
            if (go == null || config == null)
                return null;
            System.Type want = ComponentTypeOf(config.type);
            InteractiveObj target = go.GetComponent(want) as InteractiveObj;
            if (target == null)
            {
                //预制体上原本挂着的交互物组件与本配置的类型不符时换成正确的（一个对象只应有一个交互物组件）
                InteractiveObj other = go.GetComponent<InteractiveObj>();
                if (other != null)
                {
                    Debug.LogWarning($"[交互物] 对象[{go.name}]上已有的组件[{other.GetType().Name}]与配置类型[{config.type}]不符 替换为[{want.Name}]");
                    other.enabled = false;   //立即停用 避免同帧内新旧两个组件都响应鼠标消息
                    Object.Destroy(other);
                }
                target = go.AddComponent(want) as InteractiveObj;
            }
            if (target == null)
            {
                Debug.LogError($"[交互物] 组件[{want.Name}]挂载失败 id={config.id}");
                return null;
            }
            target.SetupByConfig(config.id);
            return target;
        }

        /// <summary>
        /// 按交互物类型取对应的组件类型
        /// 新增一种交互物类型时只需要改这里 + 写一个派生类 + 在 E_InteractiveObjType 里加成员
        /// </summary>
        public static string DefaultPath(E_InteractiveObjType type)
        {
            switch (type)
            {
                case E_InteractiveObjType.Area: return "InteractiveObj/L_Base";
                case E_InteractiveObjType.Pickup: return "InteractiveObj/I_Base";
                case E_InteractiveObjType.DialogueNpc: return "InteractiveObj/N_Base";
                case E_InteractiveObjType.QuestBoard: return "InteractiveObj/Q_Base";
                case E_InteractiveObjType.Portal: return "InteractiveObj/P_Base";
                case E_InteractiveObjType.EventReport: return "InteractiveObj/E_Base";
                case E_InteractiveObjType.ManualSave: return "InteractiveObj/S_Base";
                case E_InteractiveObjType.AddMaterials: return "InteractiveObj/AddMaterials";
                case E_InteractiveObjType.Synthesis: return "InteractiveObj/Synthesis";
                default: return "InteractiveObj/U_Base";
            }
        }

        private static System.Type ComponentTypeOf(E_InteractiveObjType type)
        {
            switch (type)
            {
                case E_InteractiveObjType.Area: return typeof(AreaInteractiveObj);
                case E_InteractiveObjType.Pickup: return typeof(PickupInteractiveObj);
                case E_InteractiveObjType.DialogueNpc: return typeof(DialogueNpcInteractiveObj);
                case E_InteractiveObjType.QuestBoard: return typeof(QuestBoardInteractiveObj);
                case E_InteractiveObjType.Unit: return typeof(UnitInteractiveObj);
                case E_InteractiveObjType.Portal: return typeof(PortalInteractiveObj);
                case E_InteractiveObjType.EventReport: return typeof(EventReportInteractiveObj);
                case E_InteractiveObjType.ManualSave: return typeof(ManualSaveInteractiveObj);
                case E_InteractiveObjType.AddMaterials: return typeof(AddMaterialsInteractiveObj);
                case E_InteractiveObjType.Synthesis: return typeof(SynthesisInteractiveObj);
                default: return typeof(InteractiveObj);   //将来加了枚举成员但还没写派生类时退化成基类（可点击但无行为）
            }
        }
    }
}

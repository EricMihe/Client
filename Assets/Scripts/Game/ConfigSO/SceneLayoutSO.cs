using System;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>独立的场景运行时布局：修改挂点和投放不需要改场景管理器。</summary>
    [CreateAssetMenu(menuName = "TB配置/场景布局")]
    public class SceneLayoutSO : TBConfigSO
    {
        public SceneLayoutConfig config = new SceneLayoutConfig();
        public override string CategoryName => "场景布局";
        public override int RuntimeId => config.id;
        public override string DisplayName => config.sceneName;
        public override void InstallTo(TBConfigMgr mgr) => SceneLayoutCatalog.Register(config);
    }

    [Serializable]
    public class ScenePlacement
    {
        /// <summary>相对挂点根对象的路径，如 P_1</summary>
        public string pointName;
        /// <summary>交互物配置ID</summary>
        public int configId;
        /// <summary>未被事件覆盖时是否投放</summary>
        public bool enabled = true;
    }

    [Serializable]
    public class SceneLayoutConfig
    {
        /// <summary>布局唯一ID</summary>
        public int id;
        /// <summary>场景名，不含扩展名</summary>
        public string sceneName;
        /// <summary>场景根挂点路径</summary>
        public string pointRoot = "Point";
        /// <summary>对应功能区ID（大厅/副本为0）</summary>
        public int areaId;
        /// <summary>是否使用副本单位与路线挂点</summary>
        public bool dungeonRoom;
        public int[] playerPoints = { 1, 2, 3 };
        public int playerActionPoint = 4;
        public int[] enemyPoints = { 5, 6, 7 };
        public int enemyActionPoint = 8;
        public int[] routePoints = { 9, 10, 11 };
        public int routeConfigId = 50001;
        /// <summary>商店货架展示位；空数组表示不生成货架</summary>
        public int[] shopPoints = new int[0];
        /// <summary>锻造输入展示位：装备/饰品优先，其余为材料组</summary>
        public int[] forgePoints = new int[0];
        public int outputPoint = 25;
        public float moveSeconds = 0.2f;
        public float enemyActSeconds = 0.45f;
        public List<ScenePlacement> placements = new List<ScenePlacement>();
    }

    public static class SceneLayoutCatalog
    {
        private static readonly Dictionary<string, SceneLayoutConfig> layouts = new Dictionary<string, SceneLayoutConfig>();
        public static IEnumerable<SceneLayoutConfig> All => layouts.Values;
        public static void Register(SceneLayoutConfig config)
        {
            if (config != null && !string.IsNullOrWhiteSpace(config.sceneName))
                layouts[config.sceneName] = config;
        }
        public static SceneLayoutConfig Get(string sceneName) => layouts.TryGetValue(sceneName, out var config) ? config : null;

        public static string PlacementKey(string scene, string point, int configId) =>
            "placement|" + Uri.EscapeDataString(scene) + "|" + Uri.EscapeDataString(point) + "|" + configId;

        public static bool TryParseKey(string key, out string scene, out string point, out int configId)
        {
            scene = point = null;
            configId = 0;
            if (key == null || !key.StartsWith("placement|", StringComparison.Ordinal)) return false;
            string[] parts = key.Split('|');
            if (parts.Length != 4 || !int.TryParse(parts[3], out configId) || configId <= 0) return false;
            scene = Uri.UnescapeDataString(parts[1]);
            point = Uri.UnescapeDataString(parts[2]);
            return !string.IsNullOrWhiteSpace(scene) && !string.IsNullOrWhiteSpace(point);
        }
    }
}

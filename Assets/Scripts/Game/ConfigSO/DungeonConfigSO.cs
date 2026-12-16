using UnityEngine;

namespace TBGame
{
    /// <summary>副本配置</summary>
    [CreateAssetMenu(fileName = "DungeonConfigSO", menuName = "TB配置/副本")]
    public class DungeonConfigSO : TBConfigSO
    {
        public DungeonConfig config = new DungeonConfig();
        public override string CategoryName => "副本";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

using UnityEngine;

namespace TBGame
{
    /// <summary>房间配置（副本路线节点）</summary>
    [CreateAssetMenu(fileName = "RoomConfigSO", menuName = "TB配置/房间")]
    public class RoomConfigSO : TBConfigSO
    {
        public RoomConfig config = new RoomConfig();
        public override string CategoryName => "房间";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

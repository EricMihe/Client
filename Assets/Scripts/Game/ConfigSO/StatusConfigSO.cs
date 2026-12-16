using UnityEngine;

namespace TBGame
{
    /// <summary>状态配置（战斗中施加的状态）</summary>
    [CreateAssetMenu(fileName = "StatusConfigSO", menuName = "TB配置/状态")]
    public class StatusConfigSO : TBConfigSO
    {
        public StatusConfig config = new StatusConfig();
        public override string CategoryName => "状态";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

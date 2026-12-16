using UnityEngine;

namespace TBGame
{
    /// <summary>功能区配置（大厅之外可进入的功能场所 商店/公会/任务板等特殊地点的统一开放与进出载体）</summary>
    [CreateAssetMenu(fileName = "FunctionalAreaConfigSO", menuName = "TB配置/功能区")]
    public class FunctionalAreaConfigSO : TBConfigSO
    {
        public FunctionalAreaConfig config = new FunctionalAreaConfig();
        public override string CategoryName => "功能区";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

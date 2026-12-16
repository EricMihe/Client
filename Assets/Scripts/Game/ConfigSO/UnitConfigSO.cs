using UnityEngine;

namespace TBGame
{
    /// <summary>单位配置（我方角色与敌人）</summary>
    [CreateAssetMenu(fileName = "UnitConfigSO", menuName = "TB配置/单位")]
    public class UnitConfigSO : TBConfigSO
    {
        public UnitConfig config = new UnitConfig();
        public override string CategoryName => "单位";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

using UnityEngine;

namespace TBGame
{
    /// <summary>装备/饰品配置</summary>
    [CreateAssetMenu(fileName = "EquipConfigSO", menuName = "TB配置/装备")]
    public class EquipConfigSO : TBConfigSO
    {
        public EquipConfig config = new EquipConfig();
        public override string CategoryName => "装备";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

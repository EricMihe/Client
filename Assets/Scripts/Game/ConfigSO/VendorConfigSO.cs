using UnityEngine;

namespace TBGame
{
    /// <summary>商家配置（商店/武器商/服装商/饰品商统一形态 按开启的功能区分）</summary>
    [CreateAssetMenu(fileName = "VendorConfigSO", menuName = "TB配置/商家")]
    public class VendorConfigSO : TBConfigSO
    {
        public VendorConfig config = new VendorConfig();
        public override string CategoryName => "商家";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

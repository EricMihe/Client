using UnityEngine;

namespace TBGame
{
    /// <summary>道具配置（同ID安装时覆盖TBDemoData的演示注册）</summary>
    [CreateAssetMenu(fileName = "ItemConfigSO", menuName = "TB配置/道具")]
    public class ItemConfigSO : TBConfigSO
    {
        public TBItemConfig config = new TBItemConfig();
        public override string CategoryName => "道具";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

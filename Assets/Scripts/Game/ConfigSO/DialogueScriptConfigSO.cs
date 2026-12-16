using UnityEngine;

namespace TBGame
{
    /// <summary>对话剧本配置</summary>
    [CreateAssetMenu(fileName = "DialogueScriptConfigSO", menuName = "TB配置/剧本")]
    public class DialogueScriptConfigSO : TBConfigSO
    {
        public DialogueScriptConfig config = new DialogueScriptConfig();
        public override string CategoryName => "剧本";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

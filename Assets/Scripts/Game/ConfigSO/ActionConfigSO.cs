using UnityEngine;

namespace TBGame
{
    /// <summary>行动配置（技能/招式/道具触发的行动）</summary>
    [CreateAssetMenu(fileName = "ActionConfigSO", menuName = "TB配置/行动")]
    public class ActionConfigSO : TBConfigSO
    {
        public ActionConfig config = new ActionConfig();
        public override string CategoryName => "行动";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

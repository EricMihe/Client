using UnityEngine;

namespace TBGame
{
    /// <summary>任务配置</summary>
    [CreateAssetMenu(fileName = "QuestConfigSO", menuName = "TB配置/任务")]
    public class QuestConfigSO : TBConfigSO
    {
        public QuestConfig config = new QuestConfig();
        public override string CategoryName => "任务";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

using UnityEngine;

namespace TBGame
{
    /// <summary>游戏事件配置（对话演出触发）</summary>
    [CreateAssetMenu(fileName = "GameEventConfigSO", menuName = "TB配置/游戏事件")]
    public class GameEventConfigSO : TBConfigSO
    {
        public GameEventConfig config = new GameEventConfig();
        public override string CategoryName => "游戏事件";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.name : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

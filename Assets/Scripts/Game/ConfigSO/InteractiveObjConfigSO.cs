using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 场景交互物配置（区域集合体/可拾取物/对话NPC/任务栏/单位五类场景可点击对象的数据源）
    /// 行为完全由 config.type 决定 编辑器会按 type 隐藏无关字段（见 TBConfigSOEditor）
    /// </summary>
    [CreateAssetMenu(fileName = "InteractiveObjConfigSO", menuName = "TB配置/场景交互物")]
    public class InteractiveObjConfigSO : TBConfigSO
    {
        public InteractiveObjConfig config = new InteractiveObjConfig();
        public override string CategoryName => "场景交互物";
        public override int RuntimeId => config != null ? config.id : 0;
        public override string DisplayName => config != null ? config.title : "";
        public override void InstallTo(TBConfigMgr mgr) => mgr.Register(config);
    }
}

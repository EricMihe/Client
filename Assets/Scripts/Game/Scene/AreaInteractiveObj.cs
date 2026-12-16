using UnityEngine;
using UnityEngine.Events;

namespace TBGame
{
    /// <summary>
    /// 区域交互物（type=Area）：多个副本或功能区的集合体
    /// 点击后打开 LeftPanel 并把配置里逐条配好的地区条目列出来（副本与功能区共用 LocationItem 预制体展示）；
    /// 条目点击后的去向由 LeftPanel 按 kind 分派（副本=派遣队伍进入 功能区=进入功能区）本类只负责把面板打开并交出配置
    /// </summary>
    public class AreaInteractiveObj : InteractiveObj
    {
        protected override void OnInteract()
        {
            InteractiveObjConfig config = Config;
            if (config == null)
                return;
            if (config.locations == null || config.locations.Count == 0)
            {
                Debug.LogWarning($"[交互物] 区域[{config.id}]没有配置任何地区条目 打开面板也是空的");
                return;
            }
            //面板未加载时 UIMgr 会在加载完成后回调（已加载则同步回调）故这里拿到的实例一定可用
            UIMgr.Instance.ShowPanel<LeftPanel>(E_UILayer.Middle, (UnityAction<LeftPanel>)(panel =>
            {
                if (panel != null)
                    panel.ShowArea(config);
            }));
            //面板已交出配置 收尾与对象存活与否无关（配了 consumeOnInteract 的一次性地区入口会就此消失）
            FinishInteract();
        }
    }
}

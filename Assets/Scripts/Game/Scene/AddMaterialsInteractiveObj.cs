namespace TBGame
{
    /// <summary>开启当前商家的装备、饰品与材料投放页签。</summary>
    public class AddMaterialsInteractiveObj : InteractiveObj
    {
        protected override void OnInteract()
        {
            if (TitlePanel.OpenForgeTabs()) FinishInteract();
            else TipPanel.Instance?.ShowSystemTip("当前商家没有开放升级或合成服务");
        }
    }
}

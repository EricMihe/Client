namespace TBGame
{
    /// <summary>打开独立手动档位窗口；仅确认保存时写入选中的档位。</summary>
    public class ManualSaveInteractiveObj : InteractiveObj
    {
        protected override void OnInteract()
        {
            if (!GameActionPanel.OpenManualSave())
                TipPanel.Instance?.ShowSystemTip("当前无法手动保存，请等待功能执行完毕");
        }
    }
}

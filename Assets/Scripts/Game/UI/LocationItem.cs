using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 地点条目（LeftPanel 的列表条目 副本与功能区共用这一个预制体）
/// 纯展示用：三个字段都由 LeftPanel 在重建列表时直接填值（填不上时沿用预制体自带内容）
/// 悬停行为由 LeftPanel 统一绑（见 UIItemUtil.AddHover）；点击行为直接绑到 clickButton 上（见 LeftPanel.RefreshList）
/// </summary>
public class LocationItem : MonoBehaviour
{
    /// <summary>地点名称（如"黑商""任务板"）</summary>
    public TextMeshProUGUI locationName;

    /// <summary>条目上的简短介绍（空则用所指向配置的兜底文案 见 LeftPanel.BuildIntro）</summary>
    public TextMeshProUGUI locationDescription;

    /// <summary>地点图片（按 Resources/Icon/{配置ID} 查找 加载失败沿用预制体上的默认图）</summary>
    public Image locationImage;

    /// <summary>条目上的点击按钮（预制体里已赋好 LeftPanel 重建列表时把前往行为绑到它的 onClick 上）</summary>
    public Button clickButton;
}

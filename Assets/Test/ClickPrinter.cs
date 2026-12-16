using UnityEngine;

/// <summary>
/// 测试用：点击带有 PolygonCollider2D 的 2D 对象时打印提示
/// </summary>
public class ClickPrinter : MonoBehaviour
{
    [Tooltip("点击时打印的提示内容")]
    public string message = "对象被点击了！";

    private void OnMouseDown()
    {
        Debug.Log($"[ClickPrinter] {gameObject.name}: {message}", gameObject);
    }
}

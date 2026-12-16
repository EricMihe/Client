using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 动态创建的条目预制体的通用交互工具（点击/鼠标进出事件挂接）
/// </summary>
public static class UIItemUtil
{
    /// <summary>
    /// 为条目实例挂接点击事件：优先使用根上已有的Button组件，
    /// 否则在第一个可射线检测的图形控件上添加EventTrigger点击事件
    /// </summary>
    public static void AddClick(GameObject item, UnityAction onClick)
    {
        if (item == null || onClick == null)
            return;
        Button button = item.GetComponent<Button>();
        if (button != null)
        {
            button.onClick.AddListener(onClick);
            return;
        }
        UIBehaviour target = FindRaycastTarget(item);
        if (target == null)
        {
            Debug.LogWarning($"[条目交互] {item.name} 上找不到可点击的控件");
            return;
        }
        UIMgr.AddCustomEventListener(target, EventTriggerType.PointerClick, (data) => onClick());
    }

    /// <summary>
    /// 为条目实例挂接鼠标进入/离开事件（悬停提示等）
    /// </summary>
    public static void AddHover(GameObject item, UnityAction onEnter, UnityAction onExit)
    {
        if (item == null)
            return;
        UIBehaviour target = FindRaycastTarget(item);
        if (target == null)
            return;
        if (onEnter != null)
            UIMgr.AddCustomEventListener(target, EventTriggerType.PointerEnter, (data) => onEnter());
        if (onExit != null)
            UIMgr.AddCustomEventListener(target, EventTriggerType.PointerExit, (data) => onExit());
    }

    //查找实例上第一个可接收射线检测的图形控件（优先根对象）
    private static UIBehaviour FindRaycastTarget(GameObject item)
    {
        Graphic[] graphics = item.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; ++i)
        {
            if (graphics[i].raycastTarget)
                return graphics[i];
        }
        return graphics.Length > 0 ? graphics[0] : null;
    }
    
}

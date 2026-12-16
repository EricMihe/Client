using UnityEngine;

public static class GameObjectEx
{
    /// <summary>
    /// 获取游戏对象身上的组件，如果没有则添加对应的组件并返回
    /// </summary>
    public static T GetOrAddComponent<T>(this GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        if (component == null)
        {
            component = go.AddComponent<T>();
        }
        return component;
    }
}

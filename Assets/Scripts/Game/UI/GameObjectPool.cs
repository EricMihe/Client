using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 轻量级游戏对象池（按预制体名称分桶）
/// Get：池中有空闲实例则复用（重新挂到指定父节点并激活），不足时实例化新对象；
/// Release：清理运行时挂接的交互监听（Button.onClick/EventTrigger）后失活回池；
/// 池根对象跨场景常驻 适用于高频创建销毁的UI条目（BagItem/FightItem/EffectItem/TipItem等）
/// </summary>
public static class GameObjectPool
{
    private class PoolBucket
    {
        public Stack<GameObject> items = new Stack<GameObject>();
    }

    //预制体名称 → 回收桶（条目预制体命名唯一 以名为键 避免实例被外部销毁后引用失效）
    private static readonly Dictionary<string, PoolBucket> pools = new Dictionary<string, PoolBucket>();

    //池根（隐藏且跨场景常驻）
    private static Transform poolRoot;

    /// <summary>从池中取出一个实例（不足则新建 实例名保持与预制体一致便于再次入池）</summary>
    public static GameObject Get(GameObject prefab, Transform parent)
    {
        if (prefab == null)
            return null;
        string key = prefab.name;
        if (pools.TryGetValue(key, out PoolBucket bucket))
        {
            while (bucket.items.Count > 0)
            {
                GameObject obj = bucket.items.Pop();
                if (obj == null)
                    continue;
                obj.transform.SetParent(parent, false);
                obj.SetActive(true);
                return obj;
            }
        }
        GameObject instance = Object.Instantiate(prefab, parent);
        instance.name = key;
        return instance;
    }

    /// <summary>回收一个实例：清理交互监听后失活入池（对象已被外部销毁时忽略）</summary>
    public static void Release(GameObject obj)
    {
        if (obj == null)
            return;
        CleanListeners(obj);
        obj.transform.SetParent(GetPoolRoot(), false);
        obj.SetActive(false);

        string key = obj.name;
        if (!pools.TryGetValue(key, out PoolBucket bucket))
        {
            bucket = new PoolBucket();
            pools[key] = bucket;
        }
        bucket.items.Push(obj);
    }

    /// <summary>清空指定预制体的回收桶（切换游戏状态时可选调用）</summary>
    public static void Clear(string prefabName)
    {
        if (!pools.TryGetValue(prefabName, out PoolBucket bucket))
            return;
        while (bucket.items.Count > 0)
        {
            GameObject obj = bucket.items.Pop();
            if (obj != null)
                Object.Destroy(obj);
        }
    }

    //清理复用前挂接的运行时交互监听（避免复用时监听堆积导致一次点击触发多次回调）
    private static void CleanListeners(GameObject obj)
    {
        Button[] buttons = obj.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; ++i)
            buttons[i].onClick.RemoveAllListeners();
        Toggle[] toggles = obj.GetComponentsInChildren<Toggle>(true);
        for (int i = 0; i < toggles.Length; ++i)
            toggles[i].onValueChanged.RemoveAllListeners();
        EventTrigger[] triggers = obj.GetComponentsInChildren<EventTrigger>(true);
        for (int i = 0; i < triggers.Length; ++i)
            //只清空条目不销毁组件：Destroy延迟到帧末才执行 而同帧内Release后紧接Get复用同一实例时
            //新挂的监听会被加到这个待销毁组件上 帧末随之一起被销毁 导致复用条目的点击/悬停全部失效
            triggers[i].triggers.Clear();
    }

    private static Transform GetPoolRoot()
    {
        if (poolRoot != null)
            return poolRoot;
        GameObject obj = new GameObject("[GameObjectPool]");
        Object.DontDestroyOnLoad(obj);
        poolRoot = obj.transform;
        return poolRoot;
    }
}

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>
/// 场景切换管理器 主要用于切换场景
/// </summary>
public class SceneMgr : BaseManager<SceneMgr>
{
    private SceneMgr() { }

    public bool IsLoading { get; private set; }
    public System.Func<string, IEnumerator> PrepareScene { get; set; }

    public bool CanLoad(string name) => !IsLoading && !string.IsNullOrEmpty(name) && Application.CanStreamedLevelBeLoaded(name);

    //同步切换场景的方法
    public void LoadScene(string name, UnityAction callBack = null)
    {
        LoadSceneAsyn(name, callBack);
    }

    //异步切换场景的方法
    public bool LoadSceneAsyn(string name, UnityAction callBack = null, UnityAction onArrived = null)
    {
        if (!CanLoad(name))
        {
            Debug.LogWarning("[场景] 正在加载或场景未加入构建列表：" + name);
            return false;
        }
        if (TBGame.SaveMgr.Instance.HasValidGame && !TBGame.SaveMgr.Instance.BeginOperation("切换场景")) return false;
        IsLoading = true;
        try
        {
            if (TBGame.SaveMgr.Instance.HasValidGame && !TBGame.GameRuntime.ForgeQueue.ReclaimAll())
            {
                IsLoading = false;
                Debug.LogWarning("[场景] 投放物未能全部回收，请先清理仓库容量");
                return false;
            }
            TBGame.GameRuntime.ForgeTabsOpen = false;
            MonoMgr.Instance.StartCoroutine(GuardedLoad(name, callBack, onArrived));
        }
        catch (System.Exception e)
        {
            IsLoading = false;
            TBGame.SaveMgr.Instance.MarkOperationFault(e);
            return false;
        }
        return true;
    }

    private IEnumerator GuardedLoad(string name, UnityAction callback, UnityAction onArrived)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(ReallyLoadSceneAsyn(name, callback, onArrived));
        while (stack.Count > 0)
        {
            object current = null;
            bool more = false;
            System.Exception failure = null;
            try
            {
                more = stack.Peek().MoveNext();
                if (more) current = stack.Peek().Current;
            }
            catch (System.Exception e) { failure = e; }
            if (failure != null)
            {
                IsLoading = false;
                TBGame.SaveMgr.Instance.MarkOperationFault(failure);
                yield break;
            }
            if (!more) { stack.Pop(); continue; }
            if (current is IEnumerator nested) stack.Push(nested);
            else yield return current;
        }
        IsLoading = false;
    }

    private IEnumerator ReallyLoadSceneAsyn(string name, UnityAction callBack, UnityAction onArrived)
    {
        EventCenter.Instance.EventTrigger(WorldEventType.E_SceneLeaving);
        AsyncOperation ao = SceneManager.LoadSceneAsync(name);
        if (ao == null) throw new System.InvalidOperationException("场景加载请求失败：" + name);
        //不停的在协同程序中每帧检测是否加载结束 如果加载结束就不会进这个循环每帧执行了
        while (!ao.isDone)
        {
            //可以在这里利用事件中心 每一帧将进度发送给想要得到的地方
            EventCenter.Instance.EventTrigger<float>(WorldEventType.E_SceneLoadChange, ao.progress);
            yield return 0;
        }
        //避免最后一帧直接结束了 没有同步1出去
        EventCenter.Instance.EventTrigger<float>(WorldEventType.E_SceneLoadChange, 1);

        onArrived?.Invoke();
        if (PrepareScene != null) yield return PrepareScene(name);
        if (TBGame.SaveMgr.Instance.HasValidGame && !TBGame.DungeonMgr.Instance.IsRunning)
            TBGame.SaveMgr.Instance.CurrentSceneName = name;
        callBack?.Invoke();
    }
}

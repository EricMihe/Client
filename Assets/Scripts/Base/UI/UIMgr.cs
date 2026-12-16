using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

/// <summary>
/// 层级枚举
/// </summary>
public enum E_UILayer
{
    /// <summary>
    /// 最底层
    /// </summary>
    Bottom,
    /// <summary>
    /// 中层
    /// </summary>
    Middle,
    /// <summary>
    /// 高层
    /// </summary>
    Top,
    /// <summary>
    /// 系统层 最高层
    /// </summary>
    System,
}

/// <summary>
/// UI面板加载方式
/// </summary>
public enum E_LoadMode
{
    /// <summary>
    /// 通过AssetBundle加载
    /// </summary>
    AssetBundle,
    /// <summary>
    /// 通过Resources加载
    /// </summary>
    Resources,
}

/// <summary>
/// 管理所有UI面板的管理器
/// 注意：面板预设体名要和面板类名一致！！！！！
/// </summary>
public class UIMgr : BaseManager<UIMgr>
{
    /// <summary>
    /// 主要用于里式替换原则 在字典中 用父类容器装载子类对象
    /// </summary>
    private abstract class BasePanelInfo { }

    /// <summary>
    /// 用于存储面板信息 和加载完成的回调函数的
    /// </summary>
    /// <typeparam name="T">面板的类型</typeparam>
    private class PanelInfo<T> : BasePanelInfo where T:BasePanel
    {
        public T panel;
        public UnityAction<T> callBack;
        public bool isHide;
        public UnityAction onFailed;

        public PanelInfo(UnityAction<T> callBack)
        {
            this.callBack += callBack;
        }
    }


    private Camera uiCamera;
    private Canvas uiCanvas;
    private EventSystem uiEventSystem;

    //IsPointerOverUI 即时射线检测复用的结果缓存（避免每帧新建List）
    private readonly List<RaycastResult> pointerRaycastResults = new List<RaycastResult>();

    //层级父对象
    private Transform bottomLayer;
    private Transform middleLayer;
    private Transform topLayer;
    private Transform systemLayer;

    /// <summary>
    /// 用于存储所有的面板对象
    /// </summary>
    private Dictionary<string, BasePanelInfo> panelDic = new Dictionary<string, BasePanelInfo>();

    public Camera UiCamera { get => uiCamera; set => uiCamera = value; }
    public Canvas UiCanvas { get => uiCanvas; set => uiCanvas = value; }

    /// <summary>
    /// 获取面板在字典中的键 未指定实例ID时退化为纯类型名 保持原有单实例行为兼容
    /// </summary>
    /// <typeparam name="T">面板的类型</typeparam>
    /// <param name="instanceId">实例ID 为空时表示默认单实例</param>
    private static string GetPanelKey<T>(string instanceId) where T : BasePanel
    {
        string panelName = typeof(T).Name;
        return string.IsNullOrEmpty(instanceId) ? panelName : panelName + "_" + instanceId;
    }

    private UIMgr()
    {
        //动态创建唯一的Canvas和EventSystem（摄像机）
        uiCamera = GameObject.Instantiate(ResMgr.Instance.Load<GameObject>("UI/UICamera")).GetComponent<Camera>();
        //ui摄像机过场景不移除 专门用来渲染UI面板
        GameObject.DontDestroyOnLoad(uiCamera.gameObject);

        //动态创建Canvas
        uiCanvas = GameObject.Instantiate(ResMgr.Instance.Load<GameObject>("UI/Canvas")).GetComponent<Canvas>();
        //设置使用的UI摄像机
        uiCanvas.worldCamera = uiCamera;
        //过场景不移除
        GameObject.DontDestroyOnLoad(uiCanvas.gameObject);

        //找到层级父对象
        bottomLayer = uiCanvas.transform.Find("Bottom");
        middleLayer = uiCanvas.transform.Find("Middle");
        topLayer = uiCanvas.transform.Find("Top");
        systemLayer = uiCanvas.transform.Find("System");

        //动态创建EventSystem
        uiEventSystem = GameObject.Instantiate(ResMgr.Instance.Load<GameObject>("UI/EventSystem")).GetComponent<EventSystem>();
        GameObject.DontDestroyOnLoad(uiEventSystem.gameObject);
    }

    /// <summary>
    /// 指针是否悬停在UI元素上（场景交互门用：面板覆盖区域内的场景交互物据此阻断点击）
    /// </summary>
    public bool IsPointerOverUI()
    {
        if (uiEventSystem == null)
            return false;
        //不用 EventSystem.IsPointerOverGameObject()：它返回的是输入模块上一帧处理后的缓存值，
        //在面板刚隐藏、或本帧 OnMouseDown 早于 EventSystem 更新时会读到过期结果，
        //表现为“先点一下别处再点交互物这一瞬间才响应”。这里用当前鼠标位置即时做一次UI射线检测 结果永远是当帧真值
        PointerEventData pointerData = new PointerEventData(uiEventSystem) { position = Input.mousePosition };
        pointerRaycastResults.Clear();
        uiEventSystem.RaycastAll(pointerData, pointerRaycastResults);
        //只统计UI层的命中（Physics2DRaycaster/PhysicsRaycaster也会把场景碰撞体返回到结果列表 它们不是UI 不能阻断场景交互）
        for (int i = 0; i < pointerRaycastResults.Count; i++)
        {
            if (pointerRaycastResults[i].gameObject.layer == uiCanvas.gameObject.layer)
                return true;
        }
        return false;
    }

    /// <summary>
    /// 获取对应层级的父对象
    /// </summary>
    /// <param name="layer">层级枚举值</param>
    /// <returns></returns>
    public Transform GetLayerFather(E_UILayer layer)
    {
        switch (layer)
        {
            case E_UILayer.Bottom:
                return bottomLayer;
            case E_UILayer.Middle:
                return middleLayer;
            case E_UILayer.Top:
                return topLayer;
            case E_UILayer.System:
                return systemLayer;
            default:
                return null;
        }
    }

    /// <summary>
    /// 显示面板
    /// </summary>
    /// <typeparam name="T">面板的类型</typeparam>
    /// <param name="layer">面板显示的层级</param>
    /// <param name="callBack">由于可能是异步加载 因此通过委托回调的形式 将加载完成的面板传递出去进行使用</param>
    /// <param name="isSync">是否采用同步加载 默认为false</param>
    /// <param name="loadMode">面板加载方式 默认AssetBundle</param>
    /// <param name="instanceId">实例ID 不传时为原有单实例行为 传入不同ID可同屏显示多个同类型面板</param>
    /// <param name="onFailed">面板资源加载失败、加载完成后的显示或回调发生异常、加载中被隐藏时的回调</param>
    public void ShowPanel<T>(E_UILayer layer = E_UILayer.Middle, UnityAction<T> callBack = null, bool isSync = false, E_LoadMode loadMode = E_LoadMode.Resources, string instanceId = null, UnityAction onFailed = null) where T:BasePanel
    {
        //获取面板名 预设体名必须和面板类名一致 
        string panelName = typeof(T).Name;
        //字典键 有实例ID时为 类型名_实例ID 否则为纯类型名 兼容原有单实例行为
        string panelKey = GetPanelKey<T>(instanceId);
        //存在面板
        if(panelDic.ContainsKey(panelKey))
        {
            //取出字典中已经占好位置的数据
            PanelInfo<T> panelInfo = panelDic[panelKey] as PanelInfo<T>;
            //正在异步加载中
            if(panelInfo.panel == null)
            {
                //如果之前显示了又隐藏 现在又想显示 那么直接设为false
                panelInfo.isHide = false;
                panelInfo.onFailed += onFailed;

                //如果正在异步加载 应该等待它加载完毕 只需要记录回调函数 加载完后去调用即可
                if (callBack != null)
                    panelInfo.callBack += callBack;
            }
            else//已经加载结束
            {
                //如果是失活状态 直接激活面板 就可以显示了
                if (!panelInfo.panel.gameObject.activeSelf)
                    panelInfo.panel.gameObject.SetActive(true);

                panelInfo.isHide = false;
                //重显示时提到本层级末尾（同级中最靠上）：否则早于其它面板实例化的面板被后打开的面板压在下面
                //（如副本中先开战利品子面板再开行动面板 再点战利品页签时应重新盖到行动面板之上）
                panelInfo.panel.transform.SetAsLastSibling();
                //如果要显示面板 会执行一次面板的默认显示逻辑
                panelInfo.panel.ShowMe();
                //如果存在回调 直接返回出去即可
                callBack?.Invoke(panelInfo.panel);
            }
            return;
        }

        //不存在面板 先存入字典当中 占个位置 之后如果又显示 我才能得到字典中的信息进行判断
        panelDic.Add(panelKey, new PanelInfo<T>(callBack) { onFailed = onFailed });

        //不存在面板 加载面板
        if (loadMode == E_LoadMode.Resources)
        {
            //通过Resources加载
            string resPath = "UI/" + panelName;
            if (isSync)
            {
                GameObject res = ResMgr.Instance.Load<GameObject>(resPath);
                OnPanelLoaded<T>(res, layer, panelKey);
            }
            else
            {
                ResMgr.Instance.LoadAsync<GameObject>(resPath, (res) =>
                {
                    OnPanelLoaded<T>(res, layer, panelKey);
                });
            }
        }
        else
        {
            //通过AssetBundle加载 资源名仍为面板类名 多实例共用同一份预设体资源
            ABResMgr.Instance.LoadResAsync<GameObject>("ui", panelName, (res) =>
            {
                OnPanelLoaded<T>(res, layer, panelKey);
            }, isSync);
        }
    }

    /// <summary>
    /// 面板加载完成后的公共处理逻辑
    /// </summary>
    private void OnPanelLoaded<T>(GameObject res, E_UILayer layer, string panelKey) where T : BasePanel
    {
        if (!panelDic.TryGetValue(panelKey, out BasePanelInfo info)) return;
        PanelInfo<T> panelInfo = info as PanelInfo<T>;
        if (panelInfo == null) return;
        if (res == null)
        {
            panelDic.Remove(panelKey);
            panelInfo.onFailed?.Invoke();
            Debug.LogError("[UI] 面板资源加载失败：" + typeof(T).Name);
            return;
        }
        //表示异步加载结束前 就想要隐藏该面板了 
        if (panelInfo.isHide)
        {
            panelDic.Remove(panelKey);
            return;
        }

        //层级的处理
        Transform father = GetLayerFather(layer);
        //避免没有按指定规则传递层级参数 避免为空
        if (father == null)
            father = middleLayer;
        //将面板预设体创建到对应父对象下 并且保持原本的缩放大小
        GameObject panelObj = GameObject.Instantiate(res, father, false);

        //获取对应UI组件返回出去
        T panel = panelObj.GetOrAddComponent<T>();
        panelInfo.panel = panel;
        UnityAction<T> completed = panelInfo.callBack;
        panelInfo.callBack = null;
        try
        {
            panel.ShowMe();
            completed?.Invoke(panel);
        }
        catch (System.Exception e)
        {
            panelInfo.onFailed?.Invoke();
            Debug.LogException(e);
        }
        finally { panelInfo.onFailed = null; }
    }

    /// <summary>
    /// 隐藏面板
    /// </summary>
    /// <typeparam name="T">面板类型</typeparam>
    /// <param name="isDestory">是否销毁 默认仅失活复用</param>
    /// <param name="instanceId">实例ID 不传时操作的是默认单实例</param>
    public void HidePanel<T>(bool isDestory = false, string instanceId = null) where T : BasePanel
    {
        string panelKey = GetPanelKey<T>(instanceId);
        if (panelDic.ContainsKey(panelKey))
        {
            //取出字典中已经占好位置的数据
            PanelInfo<T> panelInfo = panelDic[panelKey] as PanelInfo<T>;
            //但是正在加载中
            if(panelInfo.panel == null)
            {
                //修改隐藏表示 表示 这个面板即将要隐藏
                panelInfo.isHide = true;
                //既然要隐藏了 回调函数都不会调用了 直接置空
                panelInfo.callBack = null;
                panelInfo.onFailed?.Invoke();
                panelInfo.onFailed = null;
            }
            else//已经加载结束
            {
                //执行默认的隐藏面板想要做的事情
                panelInfo.isHide = true;
                panelInfo.panel.HideMe();
                //如果要销毁  就直接将面板销毁从字典中移除记录
                if (isDestory)
                {
                    //销毁面板
                    GameObject.Destroy(panelInfo.panel.gameObject);
                    //从容器中移除
                    panelDic.Remove(panelKey);
                }
                //如果不销毁 那么就只是失活 下次再显示的时候 直接复用即可
                else
                    panelInfo.panel.gameObject.SetActive(false);
            }
        }
    }

    /// <summary>
    /// 获取面板
    /// </summary>
    /// <typeparam name="T">面板的类型</typeparam>
    /// <param name="callBack">获取到面板后的回调</param>
    /// <param name="instanceId">实例ID 不传时获取的是默认单实例</param>
    public void GetPanel<T>( UnityAction<T> callBack, string instanceId = null ) where T:BasePanel
    {
        string panelKey = GetPanelKey<T>(instanceId);
        if (panelDic.ContainsKey(panelKey))
        {
            //取出字典中已经占好位置的数据
            PanelInfo<T> panelInfo = panelDic[panelKey] as PanelInfo<T>;
            //正在加载中
            if(panelInfo.panel == null)
            {
                //加载中 应该等待加载结束 再通过回调传递给外部去使用
                panelInfo.callBack += callBack;
            }
            else if(!panelInfo.isHide)//加载结束 并且没有隐藏
            {
                callBack?.Invoke(panelInfo.panel);
            }
        }
    }


    /// <summary>
    /// 为控件添加自定义事件
    /// </summary>
    /// <param name="control">对应的控件</param>
    /// <param name="type">事件的类型</param>
    /// <param name="callBack">响应的函数</param>
    public static void AddCustomEventListener(UIBehaviour control, EventTriggerType type, UnityAction<BaseEventData> callBack)
    {
        //这种逻辑主要是用于保证 控件上只会挂载一个EventTrigger
        EventTrigger trigger = control.GetComponent<EventTrigger>();
        if (trigger == null)
            trigger = control.gameObject.AddComponent<EventTrigger>();

        EventTrigger.Entry entry = new EventTrigger.Entry();
        entry.eventID = type;
        entry.callback.AddListener(callBack);

        trigger.triggers.Add(entry);
    }
}

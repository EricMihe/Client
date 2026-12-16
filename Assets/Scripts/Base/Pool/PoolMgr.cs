using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 一个资源的GameObject池（闲置栈 + 使用中列表 + 容量上限）
/// </summary>
public class PoolData
{
    //闲置对象栈（记录池里还没被使用的对象）
    private Stack<GameObject> dataStack = new Stack<GameObject>();

    //使用中列表（记录已取出在用的对象 下标0是最早使用的那一个）
    private List<GameObject> usedList = new List<GameObject>();

    //容量上限（池允许同时存在的对象数量 取自PoolObj.maxNum）
    private int maxNum;

    //本池的根节点（开启层级归置时 归还回来的对象挂在它下面）
    private GameObject rootObj;

    //获取池里闲置对象的数量
    public int Count => dataStack.Count;

    public int UsedCount => usedList.Count;

    /// <summary>
    /// 使用中数量是否还没到上限（小于上限返回true 表示还可以再实例化新对象）
    /// </summary>
    public bool NeedCreate => usedList.Count < maxNum;

    /// <summary>
    /// 初始化构造函数
    /// </summary>
    /// <param name="root">池的总根节点（开启层级归置时作为父节点）</param>
    /// <param name="name">本池的名字（在总根节点下建一个同名子节点）</param>
    /// <param name="usedObj">第一个已经在用的对象（刚实例化出来就算使用中 不入闲置栈）</param>
    public PoolData(GameObject root, string name, GameObject usedObj)
    {
        //开启层级归置时 会动态创建一个与池同名的子节点作为父节点
        if(PoolMgr.isOpenLayout)
        {
            //创建本池的父节点
            rootObj = new GameObject(name);
            //挂到池的总根节点下
            rootObj.transform.SetParent(root.transform);
        }

        //传进来的这个对象已经在使用中 直接登记进使用中列表
        PushUsedList(usedObj);

        PoolObj poolObj = usedObj.GetComponent<PoolObj>();
        if (poolObj == null)
        {
            Debug.LogError("[对象池] 使用对象池的物体必须挂载PoolObj脚本 否则读不到容量上限配置");
            return;
        }
        //读取容量上限配置
        maxNum = poolObj.maxNum;
    }

    /// <summary>
    /// 从池里取出一个对象（没有闲置的就回收最早使用的那一个）
    /// </summary>
    /// <returns>已激活、可直接使用的游戏对象</returns>
    public GameObject Pop()
    {
        //取出的对象
        GameObject obj;

        if (Count > 0)
        {
            //池里有闲置对象 直接弹栈取用
            obj = dataStack.Pop();
            //取出来就是要用了 登记进使用中列表
            usedList.Add(obj);
        }
        else
        {
            //池空了：取使用中列表里最早的那个（下标0）回收来用
            obj = usedList[0];
            //先从使用中列表里移除
            usedList.RemoveAt(0);
            //再追加到列表尾部 表示它变成了最新使用的
            usedList.Add(obj);
        }

        //激活对象
        obj.SetActive(true);
        //脱离父节点（开启层级归置时 归还的对象平时挂在池的根节点下）
        if (PoolMgr.isOpenLayout)
            obj.transform.SetParent(null);

        return obj;
    }

    /// <summary>
    /// 归还一个对象到池里（失活并挂回本池的根节点）
    /// </summary>
    /// <param name="obj">要归还的对象</param>
    public void Push(GameObject obj)
    {
        //失活对象
        obj.SetActive(false);
        //开启层级归置时挂回本池的根节点下
        if (PoolMgr.isOpenLayout)
            obj.transform.SetParent(rootObj.transform);
        //压入闲置栈
        dataStack.Push(obj);
        //对象已经归还 要从使用中列表里移除
        usedList.Remove(obj);
    }


    /// <summary>
    /// 把对象登记到使用中列表（新实例化的对象不入闲置栈 直接算使用中）
    /// </summary>
    /// <param name="obj">新实例化出来的对象</param>
    public void PushUsedList(GameObject obj)
    {
        usedList.Add(obj);
    }
}

/// <summary>
/// 纯数据对象池的存储基类（只做类型标记 让字典能统一存放不同泛型参数的池）
/// </summary>
public abstract class PoolObjectBase { }

/// <summary>
/// 泛型对象池（存纯数据结构对象 也就是不继承MonoBehaviour的类 用队列缓存复用）
/// </summary>
/// <typeparam name="T">被池化的对象类型</typeparam>
public class PoolObject<T> : PoolObjectBase where T:class
{
    public Queue<T> poolObjs = new Queue<T>();
}

/// <summary>
/// 池化对象接口（纯数据类要被对象池复用必须实现它 归还时靠它重置数据）
/// </summary>
public interface IPoolObject
{
    /// <summary>
    /// 重置对象数据（归还入池时调用 清掉上一轮使用留下的状态）
    /// </summary>
    void ResetInfo();
}

/// <summary>
/// 对象池管理器（GameObject池与纯数据池两套 全局单例）
/// </summary>
public class PoolMgr : BaseManager<PoolMgr>
{
    //GameObject对象池容器
    //键=实例化时用的资源名 值=该资源对应的池
    private Dictionary<string, PoolData> poolDic = new Dictionary<string, PoolData>();

    /// <summary>
    /// 纯数据对象池容器（存不继承MonoBehaviour的类）
    /// 键=命名空间_类型名 值=对应的泛型池
    /// </summary>
    private Dictionary<string, PoolObjectBase> poolObjectDic = new Dictionary<string, PoolObjectBase>();

    //所有GameObject池的总根节点
    private GameObject poolObj;

    //是否开启层级归置（开启时归还的对象挂到Pool根节点下 便于在Hierarchy里查看）
    public static bool isOpenLayout = true;

    private PoolMgr() {

        //构造时若总根节点为空且开启了归置 就创建它
        if (poolObj == null && isOpenLayout)
            poolObj = new GameObject("Pool");

    }

    /// <summary>
    /// 从GameObject池取一个可用对象（池里没有就实例化新的）
    /// </summary>
    /// <param name="name">Resources下的资源名（同时也是池的键）</param>
    /// <returns>已激活、可直接使用的游戏对象</returns>
    public GameObject GetObj(string name)
    {
        //防御：总根节点被销毁后重新创建
        if (poolObj == null && isOpenLayout)
            poolObj = new GameObject("Pool");

        GameObject obj;

        #region GameObject池取用（没有就实例化 有就从池里取）
        if(!poolDic.ContainsKey(name) ||
            (poolDic[name].Count == 0 && poolDic[name].NeedCreate))
        {
            //需要新实例化的两种情况
            //池里没有可用对象时 通过Resources加载并实例化一个GameObject
            obj = GameObject.Instantiate(Resources.Load<GameObject>(name));
            //Instantiate出来的对象默认带(Clone)后缀 会把池的键名弄脏
            //这里改回资源名 保证归还时能按名字找回对应的池
            obj.name = name;

            //首次取用该资源：建池
            if(!poolDic.ContainsKey(name))
                poolDic.Add(name, new PoolData(poolObj, name, obj));
            else//池已存在：新实例化的对象要登记进使用中列表
                poolDic[name].PushUsedList(obj);
        }
        //池里有闲置对象（或已达上限需要回收最早的）直接从池里取
        else
        {
            obj = poolDic[name].Pop();
        }

        #endregion
        return obj;

    }

    /// <summary>
    /// 从纯数据池取一个对象（不继承MonoBehaviour的类 需要有无参构造）
    /// </summary>
    /// <typeparam name="T">对象类型</typeparam>
    /// <returns>可复用的对象实例（池里没有则新建一个）</returns>
    public T GetObj<T>(string nameSpace = "") where T: class, IPoolObject,new()
    {
        //池名：命名空间_类型名（同一类型可按命名空间分成不同的池）
        string poolName = nameSpace + "_" + typeof(T).Name;
        //有这个池
        if(poolObjectDic.ContainsKey(poolName))
        {
            PoolObject<T> pool = poolObjectDic[poolName] as PoolObject<T>;
            //池里有可复用的对象就直接取
            if(pool.poolObjs.Count > 0)
            {
                //出队取出 不在这里重置（重置发生在归还入池时）
                T obj = pool.poolObjs.Dequeue() as T;
                return obj;
            }
            //池是空的
            else
            {
                //new T() 要求类型有无参构造函数
                T obj = new T();
                return obj;
            }
        }
        else//没有这个池
        {
            T obj = new T();
            return obj;
        }
        
    }

    /// <summary>
    /// 归还一个GameObject到池里
    /// </summary>
    /// <param name="obj">要归还的对象（按它的name找回对应的池）</param>
    public void PushObj(GameObject obj)
    {     
        poolDic[obj.name].Push(obj);
    }

    /// <summary>
    /// 归还一个纯数据对象到泛型池（归还前会重置数据）
    /// </summary>
    /// <typeparam name="T">对象类型</typeparam>
    public void PushObj<T>(T obj, string nameSpace = "") where T:class,IPoolObject
    {
        //传进来的是null 没必要入池
        if (obj == null)
            return;        
        //池名：命名空间_类型名（泛型类型还要把类型参数拼进去）
        string poolName = nameSpace + "_" + typeof(T).Name;
        var ids = typeof(T).GetGenericArguments();
        if(ids.Length > 0)
        {
            poolName += "<";
            foreach (var id in ids)
            {
                poolName += id.Name + ",";
            }
            poolName += ">";
        }
        
        //找池
        PoolObject<T> pool;
        if (poolObjectDic.ContainsKey(poolName))
            //有就直接拿来用
            pool = poolObjectDic[poolName] as PoolObject<T>;
        else//没有就建一个
        {
            pool = new PoolObject<T>();
            poolObjectDic.Add(poolName, pool);
        }
        //归还前重置数据 保证下一轮取用时是干净的
        obj.ResetInfo();
        if (obj != null)
        {
            pool.poolObjs.Enqueue(obj);
        }   
    }

    /// <summary>
    /// 清空全部池（GameObject池与纯数据池都清 总根节点一并丢弃）
    /// 切换场景等需要整体重置时使用
    /// </summary>
    public void ClearPool()
    {
        poolDic.Clear();
        poolObj = null;
        poolObjectDic.Clear();
    }
}


using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using static RelateCenter;

public class RelateCenter : BaseManager<RelateCenter>
{
    public const int ProceedLevelBase = 100;
    private RelateCenter() { }

    public Dictionary<IRelate, int> relatedObjects = new Dictionary<IRelate, int>();

    private int relatedObjectID = 0;

    private DynamicUndirectedGraph dynamicUndirectedGraph = new DynamicUndirectedGraph();

    private Dictionary<int, Dictionary<ICompare, EventInfoBase>> relateObjectProceedAction=new Dictionary<int, Dictionary<ICompare, EventInfoBase>>();

    private Dictionary<int, Dictionary<RelateEntity, EventInfoBase>> relateObjectRelateAction = new Dictionary<int, Dictionary<RelateEntity, EventInfoBase>>();


    public int AddRelatedObject(IRelate relatedObject)
    {
        if (!relatedObjects.ContainsKey(relatedObject))
        {
            relatedObjects[relatedObject] = relatedObjectID;
            return relatedObjectID++;
        }
        return -1;
    }

    /// <summary>
    /// 注销关联对象，清理所有递进事件、关联事件和图顶点，并从对象字典中移除
    /// </summary>
    public bool Unregister(IRelate relatedObject)
    {
        if (!relatedObjects.ContainsKey(relatedObject))
            return false;

        RemoveAllProceed(relatedObject);
        RemoveAllRelated(relatedObject);
        relatedObjects.Remove(relatedObject);
        return true;
    }

    public void AddProceed<T>(T obj, ICompare v, UnityAction<T> action, int level = -1) where T : class, IRelate 
    {
        var currentlevel = level + ProceedLevelBase;

        if (!relateObjectProceedAction.ContainsKey(obj.Id) || relateObjectProceedAction[obj.Id] == null)
        {
            relateObjectProceedAction[obj.Id] = new Dictionary<ICompare, EventInfoBase>();
            CreateEvent(obj, v, action, currentlevel);
        }
        else if (relateObjectProceedAction[obj.Id].Count < 1)
        {
            CreateEvent(obj, v, action, currentlevel);
        }
        else
        {
            var localRemove = new List<ICompare>();
            bool found = false;
            foreach (var item in relateObjectProceedAction[obj.Id].Keys.ToList())
            {
                if (item == null)
                {
                    localRemove.Add(item);
                    continue;
                }
                //去重用严格身份 Equals，使通配 RelateData_Any 与具体条件互不混淆
                if (item.Equals(v))
                {
                    found = true;
                    if (relateObjectProceedAction[obj.Id][item] != null && relateObjectProceedAction[obj.Id][item] is ProceedEventInfo<T> a)
                    {
                        if (a.executionLevel == currentlevel) a.actions += action;
                        else CreateEvent(obj, v, action, currentlevel);
                    }
                    else
                    {
                        relateObjectProceedAction[obj.Id][item] = new ProceedEventInfo<T>(action, currentlevel);
                    }
                    break;
                }
            }
            if (!found) CreateEvent(obj, v, action, currentlevel);

            if (localRemove.Count > 0)
            {
                foreach (var item in localRemove)
                    relateObjectProceedAction[obj.Id].Remove(item);
            }
        }
    }

    public bool RemoveAllProceed(IRelate relatedObject)
    {
        if (relatedObjects.ContainsKey(relatedObject) && relateObjectProceedAction.ContainsKey(relatedObject.Id))
        {
            relateObjectProceedAction.Remove(relatedObject.Id);
            return true;
        }
        return false;
    }

    public bool RemoveProceed(IRelate relatedObject, ICompare v)
    {
        if (relatedObjects.ContainsKey(relatedObject) 
            && relateObjectProceedAction.ContainsKey(relatedObject.Id) 
            && relateObjectProceedAction[relatedObject.Id].Count > 0)
        {
            var localRemove = new List<ICompare>();
            bool removed = false;
            foreach (var item in relateObjectProceedAction[relatedObject.Id].Keys.ToList())
            {
                if (item == null)
                {
                    localRemove.Add(item);
                    continue;
                }
                //移除时用严格身份 Equals，只移除完全匹配的条件（含通配 RelateData_Any）
                if (item.Equals(v))
                {
                    localRemove.Add(item);
                    removed = true;
                }
            }

            if (localRemove.Count > 0)
            {
                foreach (var item in localRemove)
                    relateObjectProceedAction[relatedObject.Id].Remove(item);
            }
            return removed;
        }
        return false;
    }

    /// <summary>
    /// 添加关联事件，obj1为触发对象，obj2为被关联对象（触发对象和被关联对象的关系由action中定义），v1和v2为触发对象和被关联对象的关联数据（在触发事件时进行比较），level为事件等级（数值越大优先级越高，默认-1，递进事件默认为100以上）
    /// 注意：关联事件的level直接使用原始值，不经过ProceedLevelBase偏移（与递进事件AddProceed不同）
    /// </summary>
    /// <typeparam name="T1"></typeparam>
    /// <typeparam name="T2"></typeparam>
    /// <param name="obj1"></param>
    /// <param name="obj2"></param>
    /// <param name="v1"></param>
    /// <param name="v2"></param>
    /// <param name="action"></param>
    /// <param name="level"></param>
    /// <returns></returns>
    public int AddRelated<T1, T2>(T1 obj1, T2 obj2, ICompare v1, ICompare v2, UnityAction<T1, T2> action, int level = -1) 
        where T1 : class, IRelate where T2 : class, IRelate
    {
        int edge = dynamicUndirectedGraph.AddEdge(relatedObjects[obj1], relatedObjects[obj2]);
        if (edge == -1) return -1;

        if (!relateObjectRelateAction.ContainsKey(edge) || relateObjectRelateAction[edge] == null)
        {
            relateObjectRelateAction[edge] = new Dictionary<RelateEntity, EventInfoBase>();
            CreateEvent(obj1, obj2, v1, v2, action, edge, level);
        }
        else if (relateObjectRelateAction[edge].Count < 1)
        {
            CreateEvent(obj1, obj2, v1, v2, action, edge, level);
        }
        else
        {
            var localRemove = new List<RelateEntity>();
            bool found = false;
            foreach (var item in relateObjectRelateAction[edge].Keys.ToList())
            {
                if (item == null)
                {
                    localRemove.Add(item);
                    continue;
                }
                if (item.relates[0] == obj1 && item.relates[1] == obj2)
                {
                    //正向匹配（去重用严格身份 Equals，使通配 RelateData_Any 与具体条件互不混淆）
                    if (item.compares[0].Equals(v1) && item.compares[1].Equals(v2))
                    {
                        found = true;
                        if (relateObjectRelateAction[edge][item] != null && relateObjectRelateAction[edge][item] is RelateEventInfo<T1, T2> a)
                        {
                            if (a.executionLevel == level) a.actions += action;
                            else CreateEvent(obj1, obj2, v1, v2, action, edge, level);
                        }
                        else
                        {
                            //类型不匹配，不替换旧值，创建新事件
                            CreateEvent(obj1, obj2, v1, v2, action, edge, level);
                        }
                        break;
                    }
                    //compare不匹配，继续遍历
                }
                else if (item.relates[0] == obj2 && item.relates[1] == obj1)
                {
                    //反向匹配（去重用严格身份 Equals，使通配 RelateData_Any 与具体条件互不混淆）
                    if (item.compares[0].Equals(v2) && item.compares[1].Equals(v1))
                    {
                        found = true;
                        if (relateObjectRelateAction[edge][item] != null && relateObjectRelateAction[edge][item] is RelateEventInfo<T2, T1> a)
                        {
                            if (a.executionLevel == level) a.actionsR += action;
                            else CreateEvent(obj1, obj2, v1, v2, action, edge, level);
                        }
                        else
                        {
                            //类型不匹配，不替换旧值，创建新事件
                            CreateEvent(obj1, obj2, v1, v2, action, edge, level);
                        }
                        break;
                    }
                    //compare不匹配，继续遍历
                }
                //方向不匹配，继续遍历
            }
            if (!found) CreateEvent(obj1, obj2, v1, v2, action, edge, level);

            if (localRemove.Count > 0)
            {
                foreach (var item in localRemove)
                    relateObjectRelateAction[edge].Remove(item);
            }
        }
        return edge;
    }

    public bool RemoveAllRelated(IRelate relatedObject)
    {
        if (relatedObjects.ContainsKey(relatedObject))
        {
            var allEdge = dynamicUndirectedGraph.GetIncidentEdgeIds(relatedObjects[relatedObject]);
            if (allEdge != null && allEdge.Count > 0)
            {
                foreach (var edge in allEdge)
                {
                    if (relateObjectRelateAction.ContainsKey(edge))
                    {

                        relateObjectRelateAction.Remove(edge);
                    }
                }
            }

            return dynamicUndirectedGraph.RemoveVertex(relatedObjects[relatedObject]);
        }
        return false;
    }

    public bool RemoveRelated(IRelate relatedObject1, IRelate relatedObject2)
    {
        if (relatedObjects.ContainsKey(relatedObject1) && relatedObjects.ContainsKey(relatedObject2))
        {
            var edge = dynamicUndirectedGraph.GetEdge(relatedObjects[relatedObject1], relatedObjects[relatedObject2]);
            if (edge != -1)
            {
                if (relateObjectRelateAction.ContainsKey(edge))
                {
                    relateObjectRelateAction.Remove(edge);
                }
            }

            return dynamicUndirectedGraph.RemoveEdge(relatedObjects[relatedObject1], relatedObjects[relatedObject2]);
        }
        return false;
    }

    public bool RemoveRelatedWithValue(IRelate obj1, IRelate obj2, ICompare v1, ICompare v2)
    {
        if (relatedObjects.ContainsKey(obj1) && relatedObjects.ContainsKey(obj2))
        {
            var edge = dynamicUndirectedGraph.GetEdge(relatedObjects[obj1], relatedObjects[obj2]);
            if (edge != -1)
            {
                if (relateObjectRelateAction.ContainsKey(edge) && relateObjectRelateAction[edge] != null && relateObjectRelateAction[edge].Count > 0)
                {
                    var localRemove = new List<RelateEntity>();
                    foreach (var item in relateObjectRelateAction[edge].Keys.ToList())
                    {
                        if (item == null
                            || item.relates[0] == null || item.relates[1] == null
                            || item.compares[0] == null || item.compares[1] == null)
                        {
                            localRemove.Add(item);
                            continue;
                        }
                        if ((item.relates[0] == obj1 && item.relates[1] == obj2) || (item.relates[0] == obj2 && item.relates[1] == obj1))
                        {
                            //移除时用严格身份 Equals，只移除完全匹配的条件（含通配 RelateData_Any）
                            if (item.compares[0].Equals(v1) && item.compares[1].Equals(v2)) localRemove.Add(item);
                        }
                    }

                    if (localRemove.Count > 0)
                    {
                        foreach (var item in localRemove)
                            relateObjectRelateAction[edge].Remove(item);
                    }
                }
                else return false;
            }
            return dynamicUndirectedGraph.RemoveEdge(relatedObjects[obj1], relatedObjects[obj2]);
        }
        return false;
    }

    public bool Trigger(IRelate relatedObject)
    {
        if (!relatedObjects.ContainsKey(relatedObject))
            return false;

        //使用局部集合，避免重入时共享状态被污染
        var pendingEvents = new List<EventInfoBase>();
        var localRemoveProceed = new List<ICompare>();
        var localRemoveRelate = new List<RelateEntity>();

        //===处理递进事件===
        if (relateObjectProceedAction.ContainsKey(relatedObject.Id) 
            && relateObjectProceedAction[relatedObject.Id].Count > 0)
        {
            foreach (var item in relateObjectProceedAction[relatedObject.Id])
            {
                if (item.Key == null)
                {
                    localRemoveProceed.Add(item.Key);
                    continue;
                }
                if (item.Key.Compare(relatedObject.GetData()))
                {
                    if (item.Value != null)
                    {
                        item.Value.AddIRelateObject(relatedObject);
                        pendingEvents.Add(item.Value);
                    }
                }
            }

            if (localRemoveProceed.Count > 0)
            {
                foreach (var item in localRemoveProceed)
                    relateObjectProceedAction[relatedObject.Id].Remove(item);
            }
            //不再 return，继续处理关联事件
        }

        //===处理关联事件===
        var allEdge = dynamicUndirectedGraph.GetIncidentEdgeIds(relatedObjects[relatedObject]);
        if (allEdge != null && allEdge.Count > 0)
        {
            foreach (var edge in allEdge)
            {
                if (relateObjectRelateAction.ContainsKey(edge) && relateObjectRelateAction[edge].Count > 0)
                {
                    foreach (var item in relateObjectRelateAction[edge])
                    {
                        if (item.Key == null
                           || item.Key.relates[0] == null || item.Key.relates[1] == null
                           || item.Key.compares[0] == null || item.Key.compares[1] == null)
                        {
                            localRemoveRelate.Add(item.Key);
                            continue;
                        }
                        if (item.Key.compares[0].Compare(item.Key.relates[0].GetData())
                            && item.Key.compares[1].Compare(item.Key.relates[1].GetData()))
                        {
                            if (item.Value != null)
                            {
                                item.Value.AddIRelateObject(item.Key.relates[0], item.Key.relates[1]);
                                pendingEvents.Add(item.Value);
                            }
                        }
                    }

                    if (localRemoveRelate.Count > 0)
                    {
                        foreach (var item in localRemoveRelate)
                            relateObjectRelateAction[edge].Remove(item);
                        localRemoveRelate.Clear();
                    }
                }
            }
        }

        //===按优先级执行事件（降序）===
        if (pendingEvents.Count > 0)
        {
            pendingEvents.Sort((a, b) => b.executionLevel.CompareTo(a.executionLevel));
            foreach (var evt in pendingEvents)
                evt.Do();
            return true;
        }
        return false;
    }

    private void CreateEvent<T1, T2>(T1 obj1, T2 obj2, ICompare v1, ICompare v2, UnityAction<T1, T2> action, int edge, int level)
        where T1 : class, IRelate where T2 : class, IRelate
    {
        RelateEventInfo<T1, T2> e = new RelateEventInfo<T1, T2>(action, level);
        relateObjectRelateAction[edge].Add(new RelateEntity(obj1, obj2, v1, v2), e);
    }

    private void CreateEvent<T>(T obj, ICompare v, UnityAction<T> action, int level)
                where T : class, IRelate
    {
        ProceedEventInfo<T> e = new ProceedEventInfo<T>(action, level);
        relateObjectProceedAction[obj.Id].Add(v, e);
    }

    public class RelateEntity
    {
        public IRelate[] relates = new IRelate[2];
        public ICompare[] compares = new ICompare[2];
        public RelateEntity(IRelate relate1, IRelate relate2, ICompare compare1, ICompare compare2)
        {
            this.relates[0] = relate1;
            this.relates[1] = relate2;
            this.compares[0] = compare1;
            this.compares[1] = compare2;
        }

        public override bool Equals(object obj)
        {
            if (obj is RelateEntity other)
                return System.Collections.Generic.EqualityComparer<IRelate>.Default.Equals(relates[0], other.relates[0])
                    && System.Collections.Generic.EqualityComparer<IRelate>.Default.Equals(relates[1], other.relates[1])
                    && System.Collections.Generic.EqualityComparer<ICompare>.Default.Equals(compares[0], other.compares[0])
                    && System.Collections.Generic.EqualityComparer<ICompare>.Default.Equals(compares[1], other.compares[1]);
            return false;
        }

        public override int GetHashCode()
        {
            int hash = 17;
            hash = hash * 31 + (relates[0]?.GetHashCode() ?? 0);
            hash = hash * 31 + (relates[1]?.GetHashCode() ?? 0);
            hash = hash * 31 + (compares[0]?.GetHashCode() ?? 0);
            hash = hash * 31 + (compares[1]?.GetHashCode() ?? 0);
            return hash;
        }
    }

    public class ProceedEventInfo<T> : EventInfoBase where T : class, IRelate
    {
        private T _obj;
        public UnityAction<T> actions;

        public ProceedEventInfo(UnityAction<T> action, int level = -1)
        {
            actions += action;
            executionLevel = level;
        }

        public override void AddIRelateObject(IRelate obj)
        {
            _obj = (T)obj;
        }

        public override void Do()
        {

            if (_obj != null)
            {
                if (actions != null) actions?.Invoke(_obj);
                _obj = null;
            }
            else
            {
                UnityEngine.Debug.Log("没有添加参数");
            }
        }
    }

    public class RelateEventInfo<T1, T2> : EventInfoBase where T1 : class, IRelate where T2 : class, IRelate
    {
        private T1 _obj1;
        private T2 _obj2;

        public UnityAction<T1, T2> actions;
        public UnityAction<T2, T1> actionsR;
        public RelateEventInfo(UnityAction<T1, T2> action, int level = -1)
        {
            actions += action;
            executionLevel = level;
        }

        public RelateEventInfo(UnityAction<T2, T1> action, int level = -1)
        {
            actionsR += action;
            executionLevel = level;
        }

        public override void AddIRelateObject(IRelate obj1, IRelate obj2)
        {
            _obj1 = (T1)obj1;
            _obj2 = (T2)obj2;
        }

        public override void Do()
        {
            if (_obj1 != null && _obj2 != null)
            {
                if (actions != null) actions?.Invoke(_obj1, _obj2);
                if (actionsR != null) actionsR?.Invoke(_obj2, _obj1);
                _obj1 = null;
                _obj2 = null;
            }
            else
            {
                UnityEngine.Debug.Log("没有添加参数");
            }
        }
    }
}

public interface IRelate
{
    public int Id { get; }
    bool IsHasWait { get; }
    void Refresh();
    void RefreshLate();
    ICompare GetData();
}

public class RelatedObject<T> : IRelate where T : IRelatedData<T>, new()
{
    private int id=-1;

    private T currentData;

    private bool isHasWait = false;
    public int Id => id;

    /// <summary>
    /// 获取当前数据，最好不要直接修改，而是通过newData修改，但是在修改后需要调用Refresh()或者RefreshLate()进行刷新可以直接修改
    /// </summary>
    /// <returns></returns>
    ICompare IRelate.GetData()
    {
        return currentData;
    }

    /// <summary>
    /// ！！！（设置关联对象值）设置完所有字段后需仅一次更新（Refresh()或者RefreshLate()）！！！
    /// </summary>
    public T newData;

    /// <summary>
    /// 用于后刷新帧更新的标识
    /// </summary>
    public bool IsHasWait
    {
        get => isHasWait;
    }

    /// <summary>
    /// 在newData重新设置后调用刷新数据触发关联
    /// </summary>
    public void Refresh()
    {
        if (SetData(newData)) return;
        else Debug.Log("无变化");
    }
    /// <summary>
    /// 在监听的关联函数中newData重新设置后调用刷新数据触发关联
    /// </summary>
    public void RefreshLate()
    {
        isHasWait = true;
        if (MonoMgr.Instance.SetRelateValueLate(this)) return;
        else Debug.Log("没注册");
    }
    /// <summary>
    /// 传入新的数据设置触发关联
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public bool SetData(T value)
    {
        if(value .Compare(currentData))
        {
            return false;
        }
        else
        {
            isHasWait = false;

            //交换 currentData 和 newData，使两者成为不同对象但数据相同
            //这样外部修改 newData 字段不会影响 currentData，同时复用旧对象避免 GC
            var temp = currentData;
            currentData = value;         // currentData 指向新数据
            newData = temp;              // newData 指向旧对象
            newData.CopyData(currentData); // 将新数据复制到 newData，使两者数据一致

            return RelateCenter.Instance.Trigger(this);
        }
    }

    /// <summary>
    /// 获取当前的数据
    /// </summary>
    /// <returns></returns>
    public T GetData()
    {
        return currentData;
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="value">初始数据</param>
    public RelatedObject(T value)
    {
        newData = value;
        currentData = new T();
        currentData.CopyData(newData);
        var _id = RelateCenter.Instance.AddRelatedObject(this);
        if (_id != -1) id = _id;
        else UnityEngine.Debug.Log("该对象以注册");
       
    }
    /// <summary>
    /// 
    /// </summary>
    /// <param name="value">初始数据</param>
    /// <param name="relateValue">关联数据</param>
    /// <param name="action">触发事件</param>
    /// <param name="level">事件等级</param>
    public RelatedObject(T value, ICompare relateValue, UnityAction<RelatedObject<T>> action, int level = -1)
    {
        newData = value;
        currentData = new T();
        currentData.CopyData(newData);
        var _id = RelateCenter.Instance.AddRelatedObject(this);
        if (_id != -1)
        {
            id = _id;
            RelateCenter.Instance.AddProceed(this, relateValue, action, level);
            RelateCenter.Instance.Trigger(this);
        }
        else
        {
            UnityEngine.Debug.Log("该对象以注册");
        }
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="value">初始数据</param>
    /// <param name="relateValue1">关联数据</param>
    /// <param name="obj">关联对象</param>
    /// <param name="relateValue2">关联对象的关联数据</param>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    public RelatedObject(T value, ICompare relateValue1, IRelate obj, ICompare relateValue2, 
        UnityAction<IRelate, IRelate> action, int level=-1)
    {
        newData = value;
        currentData = new T();
        currentData.CopyData(newData);
        var _id = RelateCenter.Instance.AddRelatedObject(this);

        if (_id != -1)
        {
            id = _id;
            if (RelateCenter.Instance.AddRelated(this, obj, relateValue1, relateValue2, action,level) != -1)
                RelateCenter.Instance.Trigger(this);
            else UnityEngine.Debug.Log("添加关联失败");
        }
        else
        {
            UnityEngine.Debug.Log("该对象以注册");
        }
    }
    /// <summary>
    /// 
    /// </summary>
    /// <param name="value">初始数据</param>
    /// <param name="relateValue1">关联数据</param>
    /// <param name="obj">关联（触发型）对象</param>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    public RelatedObject(T value, ICompare relateValue1, RelateTrigger obj,
       UnityAction<RelatedObject<T>, RelateTrigger> action, int level = -1)
    {
        newData = value;
        currentData = new T();
        currentData.CopyData(newData);
        var _id = RelateCenter.Instance.AddRelatedObject(this);

        if (_id != -1)
        {
            id = _id;
            ICompare relateValue2 = new RelateData_Bool() { yesorno = false };

            if (RelateCenter.Instance.AddRelated(this, obj, relateValue1, relateValue2, action, level) != -1)
                RelateCenter.Instance.Trigger(this);
            else UnityEngine.Debug.Log("添加关联失败");
        }
        else
        {
            UnityEngine.Debug.Log("该对象以注册");
        }
    }
    /// <summary>
    /// 添加递进事件
    /// </summary>
    /// <param name="relateValue">关联数据</param>
    /// <param name="action">触发事件</param>
    /// <param name="level">事件等级</param>
    public void AddProceed(ICompare relateValue, UnityAction<RelatedObject<T>> action, int level = -1)
    {
        if (this.id != -1)
        {
            RelateCenter.Instance.AddProceed(this, relateValue, action, level);
            RelateCenter.Instance.Trigger(this);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
        }
    }
    /// <summary>
    /// 移除递进事件
    /// </summary>
    /// <param name="relateValue">关联数据</param>
    public void RemoveProceed(ICompare relateValue)
    {
        if (this.id != -1 )
        {
            RelateCenter.Instance.RemoveProceed(this, relateValue);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
        }
    }
    /// <summary>
    /// 移除所有递进事件
    /// </summary>
    public void RemoveAllProceed()
    {
        if (this.id != -1)
        {
            RelateCenter.Instance.RemoveAllProceed(this);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
        }
    }
    /// <summary>
    /// 添加关联事件
    /// </summary>
    /// <typeparam name="T2">关联对象类型</typeparam>
    /// <param name="relateValue1">关联数据</param>
    /// <param name="obj">关联对象</param>
    /// <param name="relateValue2">关联对象的关联数据</param>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    /// <returns></returns>
    public bool AddRelate<T2>(ICompare relateValue1, T2 obj, ICompare relateValue2, 
        UnityAction<RelatedObject<T>, T2> action, int level = -1) where T2 :class, IRelate
    {

        if (this .id != -1 && obj.Id != -1)
        {
            if (RelateCenter.Instance.AddRelated(this, obj, relateValue1, relateValue2, action, level) != -1)
                RelateCenter.Instance.Trigger(this);
            else
            {
                UnityEngine.Debug.Log("添加关联失败");
                return false;
            }
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            return false;
        }
        return true;
    }
    /// <summary>
    /// 添加关联事件
    /// </summary>
    /// <param name="relateValue1">关联数据</param>
    /// <param name="obj">关联（触发型）对象</param>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    /// <returns></returns>
    public bool AddRelate(ICompare relateValue1, RelateTrigger obj, UnityAction<RelatedObject<T>, RelateTrigger> action, int level = -1)
    {

        if (this.id != -1 && obj.Id != -1)
        {
            ICompare relateValue2 = new RelateData_Bool() { yesorno = false };

            if (RelateCenter.Instance.AddRelated(this, obj, relateValue1, relateValue2, action, level) != -1)
                RelateCenter.Instance.Trigger(this);
            else
            {
                UnityEngine.Debug.Log("添加关联失败");
                return false;
            }
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            return false;
        }
        return true;
    }

    /// <summary>
    /// 移除关联对象
    /// </summary>
    /// <param name="obj"></param>
    /// <returns></returns>
    public bool RemoveRelate(IRelate obj)
    {
        if (this.id != -1&& obj.Id !=-1)
        {
            return RelateCenter.Instance.RemoveRelated(this,obj);           
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            return false;
        }
    }
    /// <summary>
    /// 根据关联数据移除关联对象
    /// </summary>
    /// <param name="relateValue1">关联数据</param>
    /// <param name="obj">关联对象</param>
    /// <param name="relateValue2">关联对象的关联数据</param>
    /// <returns></returns>
    public bool RemoveRelateWithData(ICompare relateValue1, IRelate obj, ICompare relateValue2)
    {
        if (this.id != -1 && obj.Id != -1)
        {
            return RelateCenter.Instance.RemoveRelatedWithValue(this, obj, relateValue1,relateValue2);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            return false;
        } 
    }

    //public bool RemoveRelateWithValue(ICompare relateValue1,RelateTrigger obj )
    //{
    //    if (this.id != -1 && obj.Id != -1)
    //    {
    //        ICompare relateValue2 = new RelateValue_Bool() { isopen = false };
    //        return RelateCenter.Instance.RemoveRelatedWithValue(this, obj, relateValue1, relateValue2);
    //    }
    //    else
    //    {
    //        UnityEngine.Debug.Log("对象未注册");
    //        return false;
    //    }
    //}

    /// <summary>
    /// 移除所有关联对象
    /// </summary>
    /// <returns></returns>
    public bool RemoveAllRelated()
    {
        if (this.id != -1)
        {
            return RelateCenter.Instance.RemoveAllRelated(this);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            return false;
        }
    }

    /// <summary>
    /// 注销对象，清理所有递进事件、关联事件并从管理器中移除。对象销毁时应调用
    /// </summary>
    public void Unregister()
    {
        if (this.id != -1)
        {
            RelateCenter.Instance.Unregister(this);
            id = -1;
        }
    }
}

/// <summary>
/// 触发型关联对象（不携带数据，触发即进行比较触发关联事件）
/// </summary>
public class RelateTrigger : IRelate
{

    public bool IsHasWait => isHasWait;

    private int id = -1;

    private RelateData_Bool currentData;

    private bool isHasWait = false;
    public int Id => id;

    ICompare IRelate.GetData()
    {
        return currentData;
    }

    /// <summary>
    /// 触发事件
    /// </summary>
    public void Refresh()
    {
        isHasWait = false;
        currentData.yesorno = true;
        if (RelateCenter.Instance.Trigger(this))
        {
            currentData.yesorno = false;
            return;
        }
        else
        {
            currentData.yesorno = false;
            Debug.Log("无变化");
        }
    }
    /// <summary>
    /// 在关联事件中的触发事件
    /// </summary>
    public void RefreshLate()
    {
        isHasWait = true;
        if (MonoMgr.Instance.SetRelateValueLate(this)) return;
        else Debug.Log("没注册");
    }

    public RelateTrigger()
    {
        currentData = new RelateData_Bool();
        currentData.yesorno = false;
        var _id = RelateCenter.Instance.AddRelatedObject(this);
        if (_id != -1) id = _id;
        else UnityEngine.Debug.Log("该对象以注册");
    }
    /// <summary>
    /// 
    /// </summary>
    /// <param name="value">是否初始触发</param>
    /// <param name="action">触发事件</param>
    /// <param name="level">事件等级</param>
    public RelateTrigger(bool value, UnityAction<RelateTrigger> action, int level = -1)
    {
        currentData = new RelateData_Bool();
        currentData.yesorno = value;
        var _id = RelateCenter.Instance.AddRelatedObject(this);

        if (_id != -1)
        {
            id = _id;

            ICompare relateValue = new RelateData_Bool() { yesorno = true };

            RelateCenter.Instance.AddProceed(this,relateValue,action, level);
                RelateCenter.Instance.Trigger(this);
        }
        else
        {
            UnityEngine.Debug.Log("该对象以注册");
        }
        currentData.yesorno = false;
    }
    /// <summary>
    /// 
    /// </summary>
    /// <param name="value">是否初始触发</param>
    /// <param name="obj">关联对象</param>
    /// <param name="relateValue2">关联对象的关联数据</param>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    public RelateTrigger(bool value, IRelate obj, ICompare relateValue2,
        UnityAction<IRelate, IRelate> action,int level = -1)
    {
        currentData = new RelateData_Bool();
        currentData.yesorno = value;
        var _id = RelateCenter.Instance.AddRelatedObject(this);

        if (_id != -1)
        {
            id = _id;

            ICompare relateValue1=new RelateData_Bool() { yesorno = true };
            if (RelateCenter.Instance.AddRelated(this, obj, relateValue1, relateValue2, action, level) != -1)
                if (value) RelateCenter.Instance.Trigger(this);
            else UnityEngine.Debug.Log("添加关联失败");

        }
        else
        {
            UnityEngine.Debug.Log("该对象以注册");
        }
        currentData.yesorno = false;
    }
    /// <summary>
    /// 
    /// </summary>
    /// <param name="value">是否初始触发</param>
    /// <param name="obj">关联（触发型）对象</param>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    public RelateTrigger(bool value, RelateTrigger obj,
        UnityAction<RelateTrigger, RelateTrigger> action, int level = -1)
    {
        currentData = new RelateData_Bool();
        currentData.yesorno = value;
        var _id = RelateCenter.Instance.AddRelatedObject(this);

        if (_id != -1)
        {
            id = _id;

            ICompare relateValue1 = new RelateData_Bool() { yesorno = true };
            ICompare relateValue2 = new RelateData_Bool() { yesorno = false };
            if (RelateCenter.Instance.AddRelated(this, obj, relateValue1, relateValue2, action, level) != -1)
                if(value)RelateCenter.Instance.Trigger(this);
            else UnityEngine.Debug.Log("添加关联失败");
        }
        else
        {
            UnityEngine.Debug.Log("该对象以注册");
        }
        currentData.yesorno = false;
    }

    /// <summary>
    /// 添加递进事件
    /// </summary>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    public void AddProceed(UnityAction<RelateTrigger> action, int level = -1)
    {
        if (this.id != -1)
        {
            ICompare relateValue = new RelateData_Bool() { yesorno = true };
            RelateCenter.Instance.AddProceed(this, relateValue, action, level);
            RelateCenter.Instance.Trigger(this);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
        }
    }
    /// <summary>
    /// 移除所有递进事件
    /// </summary>
    public void RemoveProceed()
    {
        if (this.id != -1)
        {
            RelateCenter.Instance.RemoveAllProceed(this);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
        }
    }
    /// <summary>
    /// 添加关联事件
    /// </summary>
    /// <typeparam name="T2">关联对象类型</typeparam>
    /// <param name="obj">关联对象</param>
    /// <param name="relateValue2">关联对象的关联数据</param>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    /// <returns></returns>
    public bool AddRelate<T2>(T2 obj, ICompare relateValue2,
       UnityAction<RelateTrigger, T2> action, int level=-1) where T2 : class, IRelate
    {

        if (this.id != -1 && obj.Id != -1)
        {
            ICompare relateValue1 = new RelateData_Bool() { yesorno = true };

            if (RelateCenter.Instance.AddRelated(this, obj, relateValue1, relateValue2, action, level) != -1)
            {
                RelateCenter.Instance.Trigger(this);
                currentData.yesorno = false;
            }
            else
            {
                UnityEngine.Debug.Log("添加关联失败");
                currentData.yesorno = false;
                return false;
            }
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            currentData.yesorno = false;
            return false;
        }
        currentData.yesorno = false;
        return true;
    }
    /// <summary>
    /// 添加关联事件
    /// </summary>
    /// <param name="obj">关联（触发型）对象</param>
    /// <param name="action">关联事件</param>
    /// <param name="level">事件等级</param>
    /// <returns></returns>
    public bool AddRelate(RelateTrigger obj,UnityAction<RelateTrigger, RelateTrigger> action, int level = -1)
    {

        if (this.id != -1 && obj.Id != -1)
        {
            ICompare relateValue1 = new RelateData_Bool() { yesorno = true };
            ICompare relateValue2 = new RelateData_Bool() { yesorno = false};

            if (RelateCenter.Instance.AddRelated(this, obj, relateValue1, relateValue2, action, level) != -1)
            {
                RelateCenter.Instance.Trigger(this);
                currentData.yesorno = false;
            }
            else
            {
                UnityEngine.Debug.Log("添加关联失败");
                currentData.yesorno = false;
                return false;
            }
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            currentData.yesorno = false;
            return false;
        }
        currentData.yesorno = false;
        return true;
    }
    /// <summary>
    /// 移除关联对象（以及对应的关联事件）
    /// </summary>
    /// <param name="obj">关联对象</param>
    /// <returns></returns>
    public bool RemoveRelate(IRelate obj)
    {
        if (this.id != -1 && obj.Id != -1)
        {
            return RelateCenter.Instance.RemoveRelated(this, obj);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            return false;
        }
    }
    /// <summary>
    /// 根据数据移除关联对象（以及对应的关联事件）
    /// </summary>
    /// <param name="obj">关联对象</param>
    /// <param name="relateValue2">关联对象的关联数据</param>
    /// <returns></returns>
    public bool RemoveRelateWithData(IRelate obj,ICompare relateValue2)
    {
        if (this.id != -1 && obj.Id != -1)
        {
            ICompare relateValue1 = new RelateData_Bool() { yesorno = true };
            return RelateCenter.Instance.RemoveRelatedWithValue(this, obj, relateValue1, relateValue2);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            return false;
        }
    }

    //public bool RemoveRelateWithValue(RelateTrigger obj)
    //{
    //    if (this.id != -1 && obj.Id != -1)
    //    {
    //        ICompare relateValue1 = new RelateValue_Bool() { isopen = true };
    //        ICompare relateValue2 = new RelateValue_Bool() { isopen = false };
    //        return RelateCenter.Instance.RemoveRelatedWithValue(this, obj, relateValue1, relateValue2);
    //    }
    //    else
    //    {
    //        UnityEngine.Debug.Log("对象未注册");
    //        return false;
    //    }
    //}

    /// <summary>
    /// 移除所有关联对象（以及对应的关联数据）
    /// </summary>
    /// <returns></returns>
    public bool RemoveAllRelated()
    {
        if (this.id != -1)
        {
            return RelateCenter.Instance.RemoveAllRelated(this);
        }
        else
        {
            UnityEngine.Debug.Log("对象未注册");
            return false;
        }
    }

    /// <summary>
    /// 注销对象，清理所有递进事件、关联事件并从管理器中移除。对象销毁时应调用
    /// </summary>
    public void Unregister()
    {
        if (this.id != -1)
        {
            RelateCenter.Instance.Unregister(this);
            id = -1;
        }
    }

}


public interface ICompare
{
    public bool Compare(ICompare t);

}

public interface IRelatedData<T> : ICompare where T : IRelatedData<T>
{
    /// <summary>
    /// 比较两个数据是否相等（定义数据的相等规则）
    /// </summary>
    /// <param name="t"></param>
    /// <returns></returns>
    public bool Compare(T t);

    bool ICompare.Compare(ICompare t)
    {
        if (t is T _t)
        {
            return Compare(_t);
        }
        else return false;
    }
    public void CopyData(T t);
}

/// <summary>
/// 关联数据基类：新建数据类型时继承本类，
/// 只需重写 Compare 定义相等规则，Equals 会自动复用 Compare，
/// 无需再单独重写 Equals/GetHashCode。
/// </summary>
public abstract class RelatedDataBase<T> : IRelatedData<T> where T : RelatedDataBase<T>
{
    /// <summary>
    /// 定义两个数据是否相等（唯一需要编写的比较逻辑，Equals 会自动复用）
    /// </summary>
    public abstract bool Compare(T t);

    /// <summary>
    /// 拷贝数据
    /// </summary>
    public abstract void CopyData(T t);

    /// <summary>
    /// 自动复用 Compare，子类无需重写
    /// </summary>
    public sealed override bool Equals(object obj)
    {
        if (obj is T other)
            return Compare(other);
        return false;
    }

    /// <summary>
    /// 统一返回常量，保证"相等对象哈希必须相同"的契约恒成立。
    /// 关联数据字典规模很小（每个对象仅少量触发条件），哈希退化为常量不影响实际查找性能。
    /// 如需高性能哈希，子类可重写本方法（但必须与 Compare 使用的字段保持一致）。
    /// </summary>
    public override int GetHashCode() => 0;
}

public class RelateData_Bool : RelatedDataBase<RelateData_Bool>
{
    public bool yesorno = false;

    public override bool Compare(RelateData_Bool t)
    {
        return this.yesorno == t.yesorno;
    }

    public override void CopyData(RelateData_Bool t)
    {
        this.yesorno = t.yesorno;
    }
}

/// <summary>
/// 通配符关联数据：作为关联事件的监测条件使用。
/// 当关联事件某一侧的监测条件设为本类型时，该侧匹配任意值——
/// 即只要对方对象的值发生变化（触发 Trigger），并满足对方条件，关联事件即触发。
/// 两侧都设为本类型时，任意一方值变化都会触发。
/// 说明：本类型只在 Compare（触发匹配）时表现为通配；作为字典 key 身份时（去重/移除）
/// 仍是一个独立且一致的 key（所有 Any 相等，但与具体数据类型不相等），因此不会与具体条件互相混淆。
/// </summary>
public class RelateData_Any : ICompare
{
    /// <summary>
    /// 通配匹配：与任何数据比较都返回 true
    /// </summary>
    public bool Compare(ICompare t) => true;

    /// <summary>
    /// 字典 key 身份：所有 RelateData_Any 视为相等，但与具体数据类型不相等
    /// </summary>
    public override bool Equals(object obj) => obj is RelateData_Any;

    /// <summary>
    /// 所有实例返回同一常量哈希，与 Equals 保持一致
    /// </summary>
    public override int GetHashCode() => typeof(RelateData_Any).GetHashCode();
}

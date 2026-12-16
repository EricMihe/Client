/// <summary>
/// 事件类型 枚举
/// </summary>
public enum WorldEventType
{
    /// <summary>
    /// 场景切换时进度变化获取
    /// </summary>
    E_SceneLoadChange,

    /// <summary>
    /// 即将离开当前场景（无参 在真正开始加载新场景之前广播）
    /// 供业务层在场景对象被销毁前做收尾（如交互物的切场景自动回收）
    /// </summary>
    E_SceneLeaving,

    #region 背包相关
    ItemCellBeginDrag,
    ItemCellEndDrag,
    ItemCellDrag,
    ItemCellEnter,
    ItemCellExit,
    #endregion

    #region 角色信息相关
    MoneyChange,
    GemChange,
    #endregion





    /// <summary>
    /// 输入系统触发攻击1 行为
    /// </summary>
    E_Input_Attack1,

    /// <summary>
    /// 输入系统触发技能1 行为
    /// </summary>
    E_Input_Skill1,
    /// <summary>
    /// 输入系统触发技能2 行为
    /// </summary>
    E_Input_Skill2,
    /// <summary>
    /// 输入系统触发技能3 行为
    /// </summary>
    E_Input_Skill3,

    /// <summary>
    /// 水平热键 -1~1的事件监听
    /// </summary>
    E_Input_Horizontal,

    /// <summary>
    /// 竖直热键 -1~1的事件监听
    /// </summary>
    E_Input_Vertical,

    /// <summary>
    /// 当前所在商店的上下文发生变化（无参 由 GameRuntime.CurrentVendorId 的 setter 与商家服务开关变化广播）
    /// 三个广播时机：进入商店功能区、退出商店回大厅、事件的“商店开放/关闭某一功能”改写了**当前所在商家**的服务开关；
    /// TitlePanel 订阅它重算页签可见性——页签集合是运行时状态的镜像 与“从哪个入口进来”无关（大厅地点列表与传送门同样生效），
    /// 故由状态侧广播、UI侧订阅：写入方不必认识任何面板 也不会漏刷（与 EventChangeExecutor“声明式变化不指挥任何人”的分工一致）
    /// 追加在末尾而非上面场景那一组旁边：保持既有成员的下标不变（与 E_EventChangeType/E_InteractiveObjType 同一约定）
    /// </summary>
    E_ShopContextChange,
}

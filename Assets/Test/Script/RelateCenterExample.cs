using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 自定义关联数据类型，携带一个 int 值
/// 继承 RelatedDataBase 后只需写 Compare 和 CopyData，
/// Equals/GetHashCode 由基类自动处理
/// </summary>
public class RelateData_Int : RelatedDataBase<RelateData_Int>
{
    public int value = 0;

    public override bool Compare(RelateData_Int t)
    {
        return this.value == t.value;
    }

    public override void CopyData(RelateData_Int t)
    {
        this.value = t.value;
    }
}

/// <summary>
/// RelateCenter 使用示例
/// 展示递进事件、关联事件、触发型对象和注销清理的用法
/// 将此脚本挂载到场景中的 GameObject 上即可运行
/// </summary>
public class RelateCenterExample : MonoBehaviour
{
    // 携带数据的关联对象
    private RelatedObject<RelateData_Int> healthObj;
    private RelatedObject<RelateData_Int> manaObj;

    // 用于演示通配符（RelateData_Any）：护盾对象
    private RelatedObject<RelateData_Int> shieldObj;

    // 触发型关联对象（不携带数据，触发即比较）
    private RelateTrigger attackTrigger;

    private int simulateStep = 0;

    void Start()
    {
        Debug.Log("====== RelateCenter 使用示例 ======");

        // === 1. 递进事件示例 ===
        // 创建携带 int 数据的关联对象，初始血量 100
        // 当血量变为 50 时触发递进事件
        // 注意：递进事件的 level 会加上 ProceedLevelBase(100)，所以 level=0 实际为 100
        healthObj = new RelatedObject<RelateData_Int>(
            new RelateData_Int { value = 100 },                   // 初始数据
            new RelateData_Int { value = 50 },                     // 触发条件：value == 50
            (obj) => { Debug.Log("[递进事件] 血量变为 50！"); },    // 回调
            level: 0                                                // 事件等级
        );

        // === 2. 关联事件示例 ===
        // 创建另一个关联对象，初始蓝量 100
        manaObj = new RelatedObject<RelateData_Int>(
            new RelateData_Int { value = 100 }
        );

        // 递进事件 + 通配符：将监测条件设为 RelateData_Any，
        // 表示“只要蓝量变成任意值”都触发（递进事件也支持通配）
        manaObj.AddProceed(
            new RelateData_Any(),
            (obj) => { Debug.Log($"[通配递进] 蓝量发生变化，当前蓝量={obj.newData.value}"); },
            level: 0
        );

        // 当血量为 0 且蓝量为 0 时触发关联事件
        // 注意：关联事件的 level 直接使用原始值，不经过 ProceedLevelBase 偏移
        healthObj.AddRelate(
            new RelateData_Int { value = 0 },                       // healthObj 的触发条件
            manaObj,                                                // 关联对象
            new RelateData_Int { value = 0 },                       // manaObj 的触发条件
            (health, mana) =>
            {
                Debug.Log("[关联事件] 血量和蓝量同时为 0，角色死亡！");
            },
            level: 10                                               // 高优先级
        );

        // === 3. 触发型对象示例 ===
        // RelateTrigger 不携带数据，调用 Refresh() 时触发
        // value=false 表示初始不触发
        attackTrigger = new RelateTrigger(
            value: false,                                           // 初始不触发
            action: (trigger) => { Debug.Log("[触发事件] 攻击触发！"); },
            level: 0
        );

        // === 4. 通配符（RelateData_Any）关联事件示例 ===
        // 护盾对象：将 healthObj 侧的监测条件设为 RelateData_Any，
        // 表示“只要血量变成任意值”都触发（护盾侧同样用 Any，即两侧任意变化均触发）
        shieldObj = new RelatedObject<RelateData_Int>(
            new RelateData_Int { value = 100 }
        );
        shieldObj.AddRelate(
            new RelateData_Any(),                                   // shieldObj 侧：任意值
            healthObj,                                              // 关联对象：血量
            new RelateData_Any(),                                   // healthObj 侧：任意值
            (shield, health) =>
            {
                Debug.Log($"[通配关联] 血量变化触发护盾联动！当前血量={health.newData.value}");
            },
            level: 5
        );

        // 每秒执行一步模拟
        InvokeRepeating(nameof(Simulate), 1f, 1.5f);
    }

    void Simulate()
    {
        simulateStep++;
        switch (simulateStep)
        {
            case 1:
                Debug.Log("--- 步骤1: 血量变为 50（应触发递进事件）---");
                // 通过 newData 修改数据，然后 Refresh 触发关联检查
                healthObj.newData.value = 50;
                healthObj.Refresh();
                break;

            case 2:
                Debug.Log("--- 步骤2: 触发攻击（应触发触发型事件）---");
                attackTrigger.Refresh();
                break;

            case 3:
                Debug.Log("--- 步骤3: 蓝量归零（不触发关联事件，因血量仍为50）---");
                manaObj.newData.value = 0;
                manaObj.Refresh();
                break;

            case 4:
                Debug.Log("--- 步骤4: 血量归零（应触发关联事件：双零死亡）---");
                healthObj.newData.value = 0;
                healthObj.Refresh();
                break;
            case 5:
                Debug.Log("--- 步骤5: 血量归零（应触发关联事件：双零死亡）---");
                healthObj.newData.value = 0;
                healthObj.Refresh();
                break;

            case 6:
                Debug.Log("--- 步骤6: 注销清理所有对象 ---");
                // 对象不再使用时调用 Unregister 清理所有事件和关联
                // 防止内存泄漏和无效引用
                healthObj.Unregister();
                manaObj.Unregister();
                shieldObj.Unregister();
                attackTrigger.Unregister();
                CancelInvoke(nameof(Simulate));
                Debug.Log("====== 示例结束 ======");
                break;
        }
    }

    void OnDestroy()
    {
        // 组件销毁时确保清理，防止内存泄漏
        healthObj?.Unregister();
        manaObj?.Unregister();
        shieldObj?.Unregister();
        attackTrigger?.Unregister();
    }
}

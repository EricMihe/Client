using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 可拾取交互物（type=Pickup）：点击拾取并按配置存入仓库/装备箱/战利品背包
    /// 花费校验与扣费、入库路由、切场景自动回收全部收口在 InteractiveObjMgr 本类只负责发起与已收取的拦截；
    /// 完全免费且配了 autoCollectOnLeave 的拾取物 玩家过场忘了拿也会在切场景前自动收入（见 InteractiveObjMgr.OnSceneLeaving）
    ///
    /// 两种拾取内容来源：
    ///   配置式——场景里按 InteractiveObjConfig 摆放/创建的拾取物（有 configId 花费、入库目标、自动回收都取自配置）；
    ///   运行时式——宝箱开箱时“掉落出来”动态生成的拾取物（没有配置 由 SetupRuntimePickup 直接指定内容 故一律免费、不参与切场景自动回收）
    /// InteractiveObjMgr 统一通过下面的 Pickup* 属性读取内容 无需关心是哪一种来源
    /// </summary>
    public class PickupInteractiveObj : InteractiveObj
    {
        //运行时直接指定的拾取内容（宝箱掉落生成时用 没有配置）
        private int runtimeId;
        private bool runtimeIsEquip;
        private int runtimeCount = 1;
        private E_PickupTarget runtimeTarget;
        private bool runtimeAssigned;

        /// <summary>是否为运行时指定的拾取物（宝箱掉落 没有配置 故无花费、不自动回收）</summary>
        public bool IsRuntimePickup => runtimeAssigned;

        /// <summary>拾取内容ID（运行时式取运行时值 否则取配置 都没有时为0）</summary>
        public int PickupId => runtimeAssigned ? runtimeId : (Config != null ? Config.pickupId : 0);

        /// <summary>拾取内容是否为装备/饰品</summary>
        public bool PickupIsEquip => runtimeAssigned ? runtimeIsEquip : (Config != null && Config.pickupIsEquip);

        /// <summary>拾取数量（至少1）</summary>
        public int PickupCount => runtimeAssigned ? runtimeCount : (Config != null ? Config.pickupCount : 1);

        /// <summary>拾取后的入库目标</summary>
        public E_PickupTarget PickupTarget => runtimeAssigned ? runtimeTarget : (Config != null ? Config.pickupTarget : E_PickupTarget.Warehouse);

        /// <summary>存入装备箱时的兜底归属角色ID（运行时式没有兜底归属 归属一律以装备配置为准）</summary>
        public int PickupEquipOwnerUnitId => runtimeAssigned ? 0 : (Config != null ? Config.pickupEquipOwnerUnitId : 0);

        /// <summary>
        /// 运行时指定拾取内容（宝箱开箱“掉落出来”时用）：没有配置 故免费拾取、不参与切场景自动回收
        /// </summary>
        public void SetupRuntimePickup(int id, bool isEquip, int count, E_PickupTarget target, string titleText)
        {
            runtimeAssigned = true;
            runtimeId = id;
            runtimeIsEquip = isEquip;
            runtimeCount = count < 1 ? 1 : count;
            runtimeTarget = target;
            title = titleText;
        }

        protected override void OnInteract()
        {
            if (Consumed)
                return;
            //花费够不够、存到哪里、存不存得下全部由管理器统一裁决（配置式与运行时式共用同一套入库路由）
            InteractiveObjMgr.Instance.TryPickup(this);
        }

        /// <summary>
        /// 交互收尾：运行时式拾取物（宝箱掉落生成的 没有配置可查）一律收走——它本就是一件一次掉出来的东西
        /// 配置式拾取物才按 consumeOnInteract 决定留不留（配 false 即同一件能被反复收取 配置时自行斟酌）
        /// 已被消耗时直接跳过：同基类 避免重复收尾时对同一个对象销毁两次
        /// </summary>
        public override void FinishInteract()
        {
            if (Consumed)
                return;
            if (runtimeAssigned)
                Consume();
            else
                base.FinishInteract();
        }
    }
}

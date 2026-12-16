using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 功能区管理器（大厅之外可进入的功能场所的开放判定与进出上报收口）
    /// 开放判定先看有没有被"关闭某一功能区"变化关掉（关掉即不开放 压过下面三条 直到再次被开放变化打开）；
    /// 未被关闭时三者任一成立即开放：配置默认开放 / 配置的解锁事件已触发 / 世界状态中被"开放某一功能区"变化打开；
    /// 进出由 UI 调用 Enter/Exit 上报，事件系统据此累计"进入过某功能区多少次"等事实。
    /// 本管理器只做判定与上报，不负责场景切换（切场景交由 UI 按 FunctionalAreaConfig.sceneName 自行处理）
    /// </summary>
    public class FunctionalAreaMgr : BaseManager<FunctionalAreaMgr>
    {
        //当前所在的功能区ID（0=不在任何功能区中 退出时归零 一次只能待在一处）
        private int currentAreaId;

        /// <summary>当前所在的功能区ID（0=在大厅或未进入任何功能区）</summary>
        public int CurrentAreaId => currentAreaId;

        private FunctionalAreaMgr() { }

        /// <summary>读档恢复上下文，不重复产生进入或退出事实。</summary>
        public void RestoreArea(int areaId)
        {
            currentAreaId = areaId;
            FunctionalAreaConfig config = areaId == 0 ? null : TBConfigMgr.Instance.GetFunctionalArea(areaId);
            GameRuntime.CurrentVendorId = config != null && config.kind == E_FunctionalAreaKind.Shop ? config.refId : 0;
        }

        /// <summary>
        /// 指定功能区当前是否开放（与副本的 DungeonMgr.IsDungeonOpen、商家的 VendorMgr.IsVendorOpen 同构）
        /// 被"关闭某一功能区"变化关掉的一律不开放（压过配置的默认开放与解锁事件）
        /// </summary>
        public bool IsOpen(int areaId)
        {
            FunctionalAreaConfig config = TBConfigMgr.Instance.GetFunctionalArea(areaId);
            if (config == null)
                return false;
            //关闭优先：不先查这一条就连配置默认开放的功能区也关不掉
            if (WorldStateStore.Instance.GetSwitch(WorldStateKey.AreaClosed(areaId)))
                return false;
            //被变化直接开放过的以世界状态为准（可绕过配置的默认与解锁事件）
            if (WorldStateStore.Instance.GetSwitch(WorldStateKey.AreaOpen(areaId)))
                return true;
            if (config.openByDefault)
                return true;
            return config.unlockEventId != 0 && GameEventMgr.Instance.IsTriggered(config.unlockEventId);
        }

        /// <summary>
        /// 收集当前开放的全部功能区ID（按ID升序 供大厅地点列表展示）
        /// </summary>
        public List<int> GetOpenAreaIds()
        {
            List<int> ids = new List<int>();
            foreach (var pair in TBConfigMgr.Instance.AllFunctionalAreas)
            {
                if (IsOpen(pair.Key))
                    ids.Add(pair.Key);
            }
            ids.Sort();
            return ids;
        }

        /// <summary>
        /// 按种类收集当前开放的功能区配置（如只列出全部开放的商店 或全部开放的公会）
        /// </summary>
        public List<FunctionalAreaConfig> GetOpenAreas(E_FunctionalAreaKind kind)
        {
            List<FunctionalAreaConfig> result = new List<FunctionalAreaConfig>();
            foreach (var pair in TBConfigMgr.Instance.AllFunctionalAreas)
            {
                if (pair.Value.kind == kind && IsOpen(pair.Key))
                    result.Add(pair.Value);
            }
            result.Sort((a, b) => a.id.CompareTo(b.id));
            return result;
        }

        /// <summary>
        /// 按关联的业务配置ID反查功能区（商店类传商家配置ID 公会类传技能公会配置ID）
        /// </summary>
        /// <returns>对应功能区配置；没有功能区关联该业务时返回null</returns>
        public FunctionalAreaConfig FindByRef(E_FunctionalAreaKind kind, int refId)
        {
            foreach (var pair in TBConfigMgr.Instance.AllFunctionalAreas)
            {
                if (pair.Value.kind == kind && pair.Value.refId == refId)
                    return pair.Value;
            }
            return null;
        }

        /// <summary>
        /// 按商家配置ID反查承载它的商店功能区（商店类功能区的 refId 就是商家配置ID 中间不再经商店场景一层）
        /// </summary>
        /// <returns>对应功能区配置；没有功能区承载该商家时返回null</returns>
        public FunctionalAreaConfig FindShopAreaByVendor(int vendorId)
        {
            //vendorId=0 表示“无商家”：不能拿去反查（功能区的 refId=0 是“暂无关联业务”的占位 会被误当成匹配）
            if (vendorId == 0)
                return null;
            return FindByRef(E_FunctionalAreaKind.Shop, vendorId);
        }

        /// <summary>
        /// 进入一个功能区（上报"某一功能区进入" 未开放的进不去）
        /// 已在别的功能区中时先按退出处理那一处（一次只待在一处）
        /// </summary>
        /// <returns>是否进入成功</returns>
        public bool Enter(int areaId)
        {
            if (!IsOpen(areaId))
            {
                Debug.Log($"[功能区] 功能区{areaId}尚未开放 无法进入");
                return false;
            }
            if (currentAreaId == areaId)
                return true;
            if (currentAreaId != 0)
                Exit();
            currentAreaId = areaId;
            FunctionalAreaConfig config = TBConfigMgr.Instance.GetFunctionalArea(areaId);
            Debug.Log($"[功能区] 进入[{config.name}]");
            GameEventMgr.Instance.Notify(E_GameEventTriggerType.AreaEntered, areaId);
            return true;
        }

        /// <summary>
        /// 退出当前所在的功能区（上报"某一功能区退出" 不在任何功能区中时忽略）
        /// </summary>
        /// <returns>是否退出了一处功能区</returns>
        public bool Exit()
        {
            if (currentAreaId == 0)
                return false;
            int leaving = currentAreaId;
            currentAreaId = 0;
            FunctionalAreaConfig config = TBConfigMgr.Instance.GetFunctionalArea(leaving);
            Debug.Log($"[功能区] 退出[{(config != null ? config.name : leaving.ToString())}]");
            GameEventMgr.Instance.Notify(E_GameEventTriggerType.AreaExited, leaving);
            return true;
        }

        /// <summary>
        /// 清空所在位置（读档/回到主菜单时调用 世界状态中的开放记录不受影响）
        /// </summary>
        public void Clear()
        {
            currentAreaId = 0;
        }
    }
}

using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 场景转移的统一收口：“从当前所在的地方去某一个副本或功能区”这一件事的唯一实现
    /// 收口它的原因是去同一个地方可以有多个入口——大厅地点列表（LeftPanel 的条目）与场景里的传送门交互物（PortalInteractiveObj），
    /// 两者的开放判定、派遣规则、切场景时机必须完全一致，否则同一个副本从列表进得去、从传送门进不去；
    /// 职责边界沿用既有分工：判定与上报仍在 FunctionalAreaMgr / DungeonMgr（它们不碰场景），
    /// 本类只负责把“判定 → 建立上下文 → 进入 → 切场景”这几步按固定顺序串起来，并且**不动任何UI**——
    /// 调用方拿到 true 之后自己收拾自己的界面（LeftPanel 关掉自己 传送门按 consumeOnInteract 决定要不要消失）；
    /// “不动UI”指的是不替调用方开关面板，不包括建立运行时上下文：进商店功能区要写 GameRuntime.CurrentVendorId，
    /// 写完由它的 setter 广播、TitlePanel 自己订阅重算页签（本类仍然不认识任何面板 见 WorldEventType.E_ShopContextChange）
    /// </summary>
    public static class SceneTravel
    {
        /// <summary>
        /// 进入一处功能区：开放判定 → 进入上报 → 按种类建立商家上下文 → 按配置的 sceneName 切场景（留空即不切场景 只切UI页签）
        /// 切场景是调用链这一侧的职责（见 FunctionalAreaMgr 的类注释：它只做判定与上报）
        /// </summary>
        /// <param name="areaId">功能区配置ID</param>
        /// <returns>是否成功进入（失败时已给过系统提示 调用方不必再提示）</returns>
        public static bool EnterFunctionalArea(int areaId)
        {
            if (!CanTravel() || !FunctionalAreaMgr.Instance.IsOpen(areaId))
            {
                Tip("该地点尚未开放");
                return false;
            }
            FunctionalAreaConfig config = TBConfigMgr.Instance.GetFunctionalArea(areaId);
            if (!string.IsNullOrEmpty(config.sceneName) && !SceneMgr.Instance.CanLoad(config.sceneName))
            {
                Tip("目标场景不可加载，请检查构建列表");
                return false;
            }
            if (!SaveMgr.Instance.BeginOperation("进入功能区")) return false;
            if (!string.IsNullOrEmpty(config.sceneName))
                return SceneMgr.Instance.LoadSceneAsyn(config.sceneName, onArrived: () => CommitArea(areaId));
            if (!GameRuntime.ForgeQueue.ReclaimAll())
            {
                Tip("投放物未能全部回收，请先清理仓库容量");
                return false;
            }
            CommitArea(areaId);
            return true;
        }

        private static void CommitArea(int areaId)
        {
            if (!FunctionalAreaMgr.Instance.Enter(areaId))
                throw new System.InvalidOperationException("进入功能区失败：" + areaId);
            FunctionalAreaConfig config = TBConfigMgr.Instance.GetFunctionalArea(areaId);
            //建立“当前所在功能场景”的上下文：商店类的 refId 直连商家配置ID（见 E_FunctionalAreaKind.Shop），
            //商家是页签集合/收购台/修复服务的唯一推导源 故这里只需写这一个值；
            //非商店类（特殊地点）一律归零——一次只待在一处（见 FunctionalAreaMgr.Enter）故从商店直接进另一处特殊地点就等于退出了商店；
            //写入即广播页签重算（见 GameRuntime.CurrentVendorId 的 setter）且必须赶在切场景之前：
            //切了场景后 TitlePanel 会重新 ShowMe 再刷一遍 但 sceneName 留空时根本不切场景 靠的就是这一次广播
            GameRuntime.CurrentVendorId = (config != null && config.kind == E_FunctionalAreaKind.Shop) ? config.refId : 0;
            //进入商家功能区即按功能集合开放锻造页签（不再需要先点投放交互物 交互物现在只是直接点开页签）
            GameRuntime.ForgeTabsOpen = (GameRuntime.CurrentShopFunctions & (E_ShopFunction.ForgeEquipment | E_ShopFunction.ForgeMaterial)) != 0;
            EventCenter.Instance.EventTrigger(WorldEventType.E_ShopContextChange);
        }

        public static bool ReturnToMap()
        {
            if (!CanTravel() || !SceneMgr.Instance.CanLoad("Map")
                || !SaveMgr.Instance.BeginOperation("返回大厅")) return false;
            return SceneMgr.Instance.LoadSceneAsyn("Map", onArrived: () =>
            {
                FunctionalAreaMgr.Instance.Exit();
                GameRuntime.CurrentVendorId = 0;
                GameRuntime.ForgeTabsOpen = false;
                EventCenter.Instance.EventTrigger(WorldEventType.E_ShopContextChange);
            });
        }

        private static bool CanTravel() => SceneInputGate.CanOperateUI && !DungeonMgr.Instance.IsRunning;

        /// <summary>
        /// 进入一个副本：开放判定 → 未在挑战中 → 组建派遣队伍 → 开副本
        /// 副本内的切场景不在这一侧：由场景层按房间自己的 sceneName 处理（与功能区不同 见 DungeonMgr.EnterRoom）
        /// </summary>
        /// <param name="dungeonId">副本配置ID</param>
        /// <returns>是否成功进入（失败时已给过系统提示 调用方不必再提示）</returns>
        public static bool EnterDungeon(int dungeonId)
        {
            if (!CanTravel() || !DungeonMgr.Instance.IsDungeonOpen(dungeonId))
            {
                Tip("该副本尚未开放");
                return false;
            }
            if (DungeonMgr.Instance.IsRunning)
            {
                Tip("已在副本挑战中");
                return false;
            }
            List<int> memberIndices = BuildDispatchIndices();
            if (memberIndices.Count == 0)
            {
                Tip("还没有派遣任何成员 请先在角色面板中派遣");
                return false;
            }
            if (!SaveMgr.Instance.BeginOperation("进入副本")) return false;
            if (!GameRuntime.ForgeQueue.ReclaimAll())
            {
                Tip("投放物未能全部回收，请先清理仓库容量");
                return false;
            }
            List<PlayerUnit> team = TeamMgr.Instance.Dispatch(memberIndices);
            if (team == null)
            {
                Tip("派遣失败 无法进入副本");
                return false;
            }
            if (!DungeonMgr.Instance.StartDungeon(dungeonId, team))
            {
                Tip("进入副本失败");
                return false;
            }
            return true;
        }

        //组建派遣队伍的下标列表：直接用玩家在角色面板中选定的派遣名单（见 GameRuntime.DispatchIndices 与 CharacterPanel 的 departure/standby 按钮）
        //名单为空时不自动补人：派遣与否完全由玩家决定（调用方据此提示“没有可派遣的成员”）
        private static List<int> BuildDispatchIndices()
        {
            List<int> memberIndices = new List<int>();
            int memberCount = TeamMgr.Instance.Members != null ? TeamMgr.Instance.Members.Count : 0;
            for (int i = 0; i < GameRuntime.DispatchIndices.Count && memberIndices.Count < TeamMgr.DispatchCount; ++i)
            {
                int index = GameRuntime.DispatchIndices[i];
                //只收合法且不重复的下标（名单由UI维护 这里只做一道兼容性过滤）
                if (index >= 0 && index < memberCount && !memberIndices.Contains(index))
                    memberIndices.Add(index);
            }
            return memberIndices;
        }

        //统一走系统提示（提示面板没加载时静默跳过）
        private static void Tip(string text)
        {
            if (TipPanel.Instance == null || string.IsNullOrEmpty(text))
                return;
            TipPanel.Instance.ShowSystemTip(text);
        }
    }
}

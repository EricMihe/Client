using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace TBGame
{
    /// <summary>场景表现只引用模型，不持有商品、掉落或锻造物品的所有权。</summary>
    public sealed class ScenePresentationMgr : BaseManager<ScenePresentationMgr>
    {
        private SceneLayoutConfig layout;
        private Transform pointRoot;
        private Transform viewRoot;
        private readonly Dictionary<string, InteractiveObj> placements = new Dictionary<string, InteractiveObj>();
        private readonly Dictionary<BattleUnit, UnitInteractiveObj> units = new Dictionary<BattleUnit, UnitInteractiveObj>();
        private readonly Dictionary<BattleUnit, Vector3> homePositions = new Dictionary<BattleUnit, Vector3>();
        private readonly List<GameObject> transientViews = new List<GameObject>();
        private readonly Dictionary<int, Sprite> itemSprites = new Dictionary<int, Sprite>();
        private ActionPanel actionPanel;
        private bool initialized;
        private bool dirty;
        private int moving;
        private int sceneVersion;
        public bool IsMoving => moving > 0;
        public float EnemyActSeconds => layout == null ? 0.45f : Mathf.Max(0f, layout.enemyActSeconds);
        private ScenePresentationMgr() { }

        public void Init()
        {
            if (initialized) return;
            initialized = true;
            SceneMgr.Instance.PrepareScene = PrepareScene;
            DungeonMgr.Instance.PrepareRoom = PrepareRoom;
            BattleMgr.Instance.OnBattlePrepared += OnBattlePrepared;
            BattleMgr.Instance.OnBattleEnded += _ => { ReturnUnitsHome(); MarkDirty(); };
            DungeonMgr.Instance.OnLootOptionsShown += _ => MarkDirty();
            DungeonMgr.Instance.OnNodeOptionsRefreshed += _ => MarkDirty();
            DungeonMgr.Instance.OnDungeonSettled += MarkDirty;
            //同步挂起剧本消费（在 DungeonMgr 播发 OnDungeonEnded 的当帧生效）：
            //通关结算刚产生的大厅剧本此刻还在副本场景里 不挂起就会被同帧的 TryPlayPending 抢在回大厅之前演出来
            //恢复时机见 ReturnAfterDungeon
            DungeonMgr.Instance.OnDungeonEnded += _ => { DialogueMgr.Instance.SuspendPlayback(); Run(ReturnAfterDungeon()); };
            WorldStateStore.Instance.OnChanged += MarkDirty;
            GameEventMgr.Instance.OnEventTriggered += _ => MarkDirty();
            GameRuntime.ForgeQueue.OnChanged += MarkDirty;
            SaveMgr.Instance.OnGameReplaced += _ => ClearScene();
            foreach (Sprite sprite in Resources.LoadAll<Sprite>("InteractiveIcon"))
            {
                int split = sprite.name.LastIndexOf('_');
                if (split >= 0 && int.TryParse(sprite.name.Substring(split + 1), out int id))
                {
                    if (itemSprites.ContainsKey(id)) Debug.LogWarning("[场景表现] 拾取物图像ID重复：" + id);
                    else itemSprites.Add(id, sprite);
                }
            }
        }

        public void MarkDirty() { dirty = true; }

        public void Tick()
        {
            if (viewRoot == null || !SaveMgr.Instance.HasValidGame || SaveMgr.Instance.IsRestoring
                || SaveMgr.Instance.OperationFaulted || SceneMgr.Instance.IsLoading) return;
            try
            {
                foreach (var pair in units)
                    if (pair.Value != null)
                        pair.Value.interactionLocked = !pair.Key.IsAlive;
                if (!dirty) return;
                dirty = false;
                DungeonMgr.Instance.RefreshAvailableRoutes();
                SyncPlacements();
                SyncTransientViews();
            }
            catch (Exception e) { SaveMgr.Instance.MarkOperationFault(e); }
        }

        private IEnumerator PrepareScene(string sceneName)
        {
            Debug.Log($"[场景调试] PrepareScene 开始: sceneName={sceneName}");
            ClearScene();
            if (!SaveMgr.Instance.HasValidGame)
            {
                Debug.Log("[场景调试] HasValidGame=false 中止"); yield break;
            }
            layout = SceneLayoutCatalog.Get(sceneName);
            if (layout == null)
            {
                Debug.Log($"[场景调试] 场景[{sceneName}]无布局配置 不接管"); yield break;
            }
            Debug.Log($"[场景调试] 布局找到: dungeonRoom={layout.dungeonRoom}  IsRunning={DungeonMgr.Instance.IsRunning}  State={DungeonMgr.Instance.State}");
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name.Trim() == layout.pointRoot.Trim()) { pointRoot = root.transform; break; }
            }
            if (pointRoot == null) throw new InvalidOperationException(sceneName + " 缺少挂点根：" + layout.pointRoot);
            viewRoot = new GameObject("RuntimePresentation").transform;
            UIMgr.Instance.HidePanel<RightPanel>();
            UIMgr.Instance.HidePanel<LeftPanel>();
            UIMgr.Instance.HidePanel<CharacterPanel>();
            UIMgr.Instance.HidePanel<QuestPanel>();
            yield return ShowPanel<TipPanel>(E_UILayer.System);
            yield return ShowPanel<TitlePanel>(E_UILayer.Middle);
            if (DungeonMgr.Instance.IsRunning)
            {
                Debug.Log("[场景调试] 副本运行中 准备显示ActionPanel");
                yield return ShowPanel<ActionPanel>(E_UILayer.Middle, panel =>
                {
                    actionPanel = panel;
                    Debug.Log($"[场景调试] ActionPanel回调: panel={panel}");
                });
                Debug.Log($"[场景调试] ActionPanel已显示 actionPanel={actionPanel}");
                SyncUnits();
            }
            else
            {
                Debug.Log("[场景调试] 非副本场景 隐藏ActionPanel");
                UIMgr.Instance.HidePanel<ActionPanel>();
            }
            SyncPlacements();
            SyncTransientViews();
            dirty = false;
            Debug.Log("[场景调试] PrepareScene 完成");
        }

        private static IEnumerator ShowPanel<T>(E_UILayer layer, Action<T> ready = null) where T : BasePanel
        {
            bool done = false;
            bool failed = false;
            UIMgr.Instance.ShowPanel<T>(layer, panel => { ready?.Invoke(panel); done = true; },
                onFailed: () => { failed = true; done = true; });
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!done && Time.realtimeSinceStartup < deadline) yield return null;
            if (!done || failed) throw new InvalidOperationException("场景界面未能就绪：" + typeof(T).Name);
        }

        private bool PrepareRoom(RoomConfig room, Action complete)
        {
            if (string.IsNullOrEmpty(room.sceneName) || !SceneMgr.Instance.CanLoad(room.sceneName)) return false;
            BattleMgr.Instance.ResetBattle();
            return SceneMgr.Instance.LoadSceneAsyn(room.sceneName,
                () => Run(CompleteRoom(complete)), onArrived: () =>
                {
                    FunctionalAreaMgr.Instance.Exit();
                    GameRuntime.CurrentVendorId = 0;
                });
        }

        private static IEnumerator CompleteRoom(Action complete)
        {
            // 加载回调仍在加载锁内；先归还一帧，房间事实触发的演出再由统一队列处理。
            while (SceneMgr.Instance.IsLoading) yield return null;
            if (!SaveMgr.Instance.OperationFaulted) complete();
        }

        private static IEnumerator ReturnAfterDungeon()
        {
            yield return null;
            //挂起在 OnDungeonEnded 里已同步置位：这里等演出/面板收尾完 → 恢复并立即发起回大厅的加载
            //（恢复时 ReturnToMap 已同步置起 IsLoading 加载期间 TryPlayPending 仍被 SceneMgr.IsLoading 挡住
            //  大厅剧本只会在地图场景加载完成后才开演）
            while (SceneMgr.Instance.IsLoading || DialogueMgr.Instance.IsPlaying || GameActionPanel.IsOpen)
                yield return null;
            DialogueMgr.Instance.ResumePlayback();
            if (!SaveMgr.Instance.OperationFaulted && !SceneTravel.ReturnToMap())
                throw new InvalidOperationException("副本结束后未能返回大厅");
        }

        private void ClearScene()
        {
            ++sceneVersion;
            if (viewRoot != null) { viewRoot.gameObject.SetActive(false); Object.Destroy(viewRoot.gameObject); }
            layout = null;
            pointRoot = viewRoot = null;
            actionPanel = null;
            placements.Clear();
            units.Clear();
            homePositions.Clear();
            transientViews.Clear();
            dirty = false;
        }

        private Transform Point(string path)
        {
            Transform point = pointRoot == null ? null : pointRoot.Find(path);
            if (point == null) throw new InvalidOperationException(layout?.sceneName + " 缺少挂点：" + path);
            return point;
        }
        private Vector3 Position(int number) => Point("P_" + number).position;

        private void SyncPlacements()
        {
            var wanted = new Dictionary<string, ScenePlacement>();
            foreach (ScenePlacement placement in layout.placements)
            {
                string key = SceneLayoutCatalog.PlacementKey(layout.sceneName, placement.pointName, placement.configId);
                if (WorldStateStore.Instance.GetSwitch(key, placement.enabled)) wanted[key] = placement;
            }
            foreach (var state in WorldStateStore.Instance.AllSwitches)
            {
                if (!SceneLayoutCatalog.TryParseKey(state.Key, out string scene, out string point, out int id)
                    || scene != layout.sceneName) continue;
                if (state.Value) wanted[state.Key] = new ScenePlacement { pointName = point, configId = id };
                else wanted.Remove(state.Key);
            }
            foreach (string key in new List<string>(placements.Keys))
            {
                if (wanted.ContainsKey(key) && !WorldStateStore.Instance.GetSwitch("consumed|" + key)) continue;
                RemoveView(placements[key]);
                placements.Remove(key);
            }
            foreach (var pair in wanted)
            {
                // 副本中的已消耗对象保留空引用占位，避免世界变化刷新时在本房间重新生成。
                if (placements.ContainsKey(pair.Key) || WorldStateStore.Instance.GetSwitch("consumed|" + pair.Key)) continue;
                InteractiveObj obj = InteractiveObjFactory.Create(pair.Value.configId, Point(pair.Value.pointName).position, viewRoot);
                if (obj == null) throw new InvalidOperationException("无法生成投放：" + pair.Key);
                obj.PlacementIdentity = pair.Key;
                placements.Add(pair.Key, obj);
            }
        }

        private void OnBattlePrepared()
        {
            if (viewRoot == null) return;
            SyncUnits();
            actionPanel?.RefreshBattleState();
        }

        private void SyncUnits()
        {
            foreach (UnitInteractiveObj obj in units.Values) RemoveView(obj);
            units.Clear();
            homePositions.Clear();
            if (!layout.dungeonRoom || DungeonMgr.Instance.Team == null) return;
            var players = DungeonMgr.Instance.Team;
            if (players.Count > layout.playerPoints.Length) throw new InvalidOperationException("我方单位挂点不足");
            for (int i = 0; i < players.Count; ++i) SpawnUnit(players[i], layout.playerPoints[i]);
            BattleField field = BattleMgr.Instance.Field;
            if (field == null) return;
            if (field.EnemyUnits.Count > layout.enemyPoints.Length) throw new InvalidOperationException("敌方单位挂点不足");
            for (int i = 0; i < field.EnemyUnits.Count; ++i) SpawnUnit(field.EnemyUnits[i], layout.enemyPoints[i]);
        }

        private void SpawnUnit(BattleUnit unit, int point)
        {
            string path = string.IsNullOrEmpty(unit.Config.prefabPath) ? "InteractiveObj/U_" + unit.Config.id : unit.Config.prefabPath;
            UnitInteractiveObj obj = InteractiveObjFactory.CreatePresentation<UnitInteractiveObj>(path, "InteractiveObj/U_Base", Position(point), viewRoot);
            obj.BoundUnit = unit;
            obj.Setup(unit.Name);
            units.Add(unit, obj);
            homePositions.Add(unit, Position(point));
        }

        private InteractiveObj ItemView(int id, string title, Vector3 position, Func<bool> action, string price = "", Func<string> failTips = null)
        {
            InteractiveObj obj = InteractiveObjFactory.CreatePresentation<InteractiveObj>("InteractiveObj/I_Base", "InteractiveObj/I_Base", position, viewRoot);
            obj.Setup(title, price);
            if (itemSprites.TryGetValue(id, out Sprite sprite))
            {
                SpriteRenderer renderer = obj.GetComponentInChildren<SpriteRenderer>();
                if (renderer != null) renderer.sprite = sprite;
                obj.EnsureClickCollider();
            }
            obj.RuntimeAction = () =>
            {
                bool success = action();
                MarkDirty();
                if (!success)
                {
                    //失败提示：调用方可给出本次失败的具体原因（商店未开放/已售出/金币不足/无处存放等）
                    //没给或给了空串时退回通用提示
                    string tips = failTips != null ? failTips() : null;
                    if (string.IsNullOrEmpty(tips))
                        tips = "操作未完成，请检查金币、容量和当前条件";
                    TipPanel.Instance?.ShowSystemTip(tips);
                }
                return success;
            };
            transientViews.Add(obj.gameObject);
            return obj;
        }

        private void SyncTransientViews()
        {
            foreach (GameObject obj in transientViews)
                if (obj != null) { obj.SetActive(false); Object.Destroy(obj); }
            transientViews.Clear();
            DungeonMgr dungeon = DungeonMgr.Instance;
            if (layout.dungeonRoom && dungeon.IsRunning)
            {
                if (dungeon.State == E_DungeonState.WaitLootPick)
                {
                    for (int i = 0; i < dungeon.LootOptions.Count; ++i)
                    {
                        LootOption loot = dungeon.LootOptions[i];
                        //已捡起的条目保留在列表里不删 只跳过其场景表现（剩余掉落位置不变）
                        if (loot.Picked)
                            continue;
                        int enemy = Mathf.Clamp(loot.SourceEnemyIndex, 0, layout.enemyPoints.Length - 1);
                        Vector3 origin = Position(layout.enemyPoints[enemy]);
                        Vector3 offset = new Vector3((i % 3 - 1) * 0.55f, -0.4f - (i / 3) * 0.4f, -0.1f);
                        InteractiveObj obj = ItemView(loot.Id, loot.Name, origin + offset,
                            () => dungeon.PickLoot(dungeon.LootOptions.IndexOf(loot)));
                        if (!loot.Presented) { loot.Presented = true; Run(Fly(obj.transform, origin, origin + offset, 0.25f)); }
                    }
                    //路线与掉落共存：有路线直接显示路线（点击即跳过剩余掉落进入下一房）
                    //走到树尽头没有路线时才显示“结束拾取”（触发通关结算 见 DungeonMgr.FinishLootPickAfter）
                    if (dungeon.NodeOptions.Count > 0)
                    {
                        if (dungeon.NodeOptions.Count > layout.routePoints.Length) throw new InvalidOperationException("路线挂点不足");
                        for (int i = 0; i < dungeon.NodeOptions.Count; ++i)
                        {
                            DungeonNodeConfig node = dungeon.NodeOptions[i];
                            InteractiveObj route = InteractiveObjFactory.Create(layout.routeConfigId, Position(layout.routePoints[i]), viewRoot);
                            if (route == null) throw new InvalidOperationException("缺少路线交互物配置");
                            route.Setup(node.name);
                            route.ApplyImage(node.spritePath);
                            route.RuntimeAction = () => dungeon.SelectNode(dungeon.NodeOptions.IndexOf(node));
                            transientViews.Add(route.gameObject);
                        }
                    }
                    else
                    {
                        InteractiveObj next = InteractiveObjFactory.Create(layout.routeConfigId, Position(layout.routePoints[0]), viewRoot);
                        if (next == null) throw new InvalidOperationException("缺少路线交互物配置");
                        next.Setup("结束拾取，继续前进", "", "未拾取的掉落将放弃");
                        next.RuntimeAction = () => { dungeon.FinishLootPick(); MarkDirty(); return true; };
                        transientViews.Add(next.gameObject);
                    }
                }
                if (dungeon.State == E_DungeonState.WaitNodeSelect)
                {
                    if (dungeon.NodeOptions.Count > layout.routePoints.Length) throw new InvalidOperationException("路线挂点不足");
                    for (int i = 0; i < dungeon.NodeOptions.Count; ++i)
                    {
                        DungeonNodeConfig node = dungeon.NodeOptions[i];
                        InteractiveObj route = InteractiveObjFactory.Create(layout.routeConfigId, Position(layout.routePoints[i]), viewRoot);
                        if (route == null) throw new InvalidOperationException("缺少路线交互物配置");
                        route.Setup(node.name);
                        route.ApplyImage(node.spritePath);
                        route.RuntimeAction = () => dungeon.SelectNode(dungeon.NodeOptions.IndexOf(node));
                        transientViews.Add(route.gameObject);
                    }
                }
                return;
            }
            //CurrentVendorId=0 是“不在任何商家处”的合法哨兵（见 GameRuntime.Reset/FunctionalAreaMgr）故先挡掉再查表 否则非商店场景每次都会打出“未找到商家配置 id=0”错误日志
            VendorInstance vendor = GameRuntime.CurrentVendorId != 0 ? VendorMgr.Instance.GetVendor(GameRuntime.CurrentVendorId) : null;
            if (vendor != null && vendor.IsServiceEnabled(E_VendorService.Sell))
            {
                var slots = vendor.Shelf.Slots;
                if (slots.Count > layout.shopPoints.Length && layout.shopPoints.Length > 0)
                    throw new InvalidOperationException("商品展示挂点少于货架格数");
                for (int i = 0; i < slots.Count && i < layout.shopPoints.Length; ++i)
                {
                    ShopSlot slot = slots[i];
                    if (slot.SoldOut) continue;
                    int index = i;
                    string failTips = null;
                    ItemView(slot.Goods.configId, slot.GoodsName, Position(layout.shopPoints[i]),
                        () =>
                        {
                            //购买前置判定逐条给出失败原因（替代原先笼统的“操作未完成”）
                            if (GameRuntime.CurrentVendorId != vendor.Config.id) { failTips = "已离开该商店"; return false; }
                            if (!VendorMgr.Instance.IsVendorOpen(vendor.Config.id)) { failTips = "该商店尚未开放"; return false; }
                            if (index >= vendor.Shelf.Slots.Count || !ReferenceEquals(slot, vendor.Shelf.Slots[index])) { failTips = "货物已不在货架上"; return false; }
                            if (slot.SoldOut || vendor.Shelf.IsBanned(slot.Goods)) { failTips = "该货物已售出"; return false; }
                            if (!vendor.Shelf.CanDeliver(slot.Goods)) { failTips = "仓库或装备箱已满，无处存放"; return false; }
                            if (TeamMgr.Instance.Gold < slot.Goods.price) { failTips = "金币不足，无法购买"; return false; }
                            failTips = null;
                            return vendor.Buy(index);
                        },
                        slot.Goods.price + " 金币",
                        () => failTips);
                }
            }
            if (layout.forgePoints.Length == 0) return;
            ForgeQueue queue = GameRuntime.ForgeQueue;
            int place = 0;
            if (queue.Equip != null)
            {
                EquipInstance input = queue.Equip;
                ItemView(input.ConfigId, input.Name + "（投放中）", ForgePosition(place++),
                    () => ReferenceEquals(queue.Equip, input) && queue.ReclaimInput());
            }
            var materialIds = new List<int>(queue.Materials.Keys);
            materialIds.Sort();
            foreach (int id in materialIds)
                ItemView(id, TBConfigMgr.Instance.GetItem(id)?.name + " ×" + queue.Materials[id], ForgePosition(place++),
                    () => queue.ReclaimMaterial(id) > 0);
            if (queue.Output != null)
            {
                EquipInstance output = queue.Output;
                ItemView(output.ConfigId, output.Name + "（领取产物）", Position(layout.outputPoint),
                    () => ReferenceEquals(queue.Output, output) && queue.ReclaimOutput());
            }
        }

        private Vector3 ForgePosition(int index) => Position(layout.forgePoints[index % layout.forgePoints.Length])
            + new Vector3(0, -(index / layout.forgePoints.Length) * 0.5f, 0);

        public IEnumerator MoveActor(BattleUnit unit, bool forward)
        {
            if (unit == null || !units.TryGetValue(unit, out UnitInteractiveObj obj) || obj == null) yield break;
            Vector3 target = forward ? Position(unit is PlayerUnit ? layout.playerActionPoint : layout.enemyActionPoint) : homePositions[unit];
            int version = sceneVersion;
            ++moving;
            try
            {
                PlayAnimation(obj.transform, "Move");
                yield return Fly(obj.transform, obj.transform.position, target, Mathf.Max(0f, layout.moveSeconds));
                if (version == sceneVersion && obj != null) PlayAnimation(obj.transform, "Idle");
            }
            finally { --moving; }
        }

        private void ReturnUnitsHome()
        {
            foreach (var pair in units)
                if (pair.Value != null) pair.Value.transform.position = homePositions[pair.Key];
        }

        public static void PlayAnimation(Transform target, string state)
        {
            Animator animator = target == null ? null : target.GetComponentInChildren<Animator>();
            int hash = Animator.StringToHash(state);
            if (animator != null && animator.runtimeAnimatorController != null && animator.HasState(0, hash)) animator.CrossFade(hash, 0.05f);
        }

        public GameObject SpawnEffect(string resourcePath, Vector3 position, float lifetime = 3f)
        {
            GameObject prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab == null) return null;
            GameObject effect = Object.Instantiate(prefab, position, Quaternion.identity, viewRoot);
            if (lifetime > 0) Object.Destroy(effect, lifetime);
            return effect;
        }

        public bool PlayScript(int id) => DialogueMgr.Instance.PlayNow(id);

        private static IEnumerator Fly(Transform target, Vector3 from, Vector3 to, float seconds)
        {
            float elapsed = 0;
            while (target != null && elapsed < seconds)
            {
                elapsed += Time.unscaledDeltaTime;
                target.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / seconds)));
                yield return null;
            }
            if (target != null) target.position = to;
        }

        private static void RemoveView(InteractiveObj obj)
        {
            if (obj == null) return;
            obj.gameObject.SetActive(false);
            Object.Destroy(obj.gameObject);
        }

        /// <summary>逐层驱动协程，异步异常保留操作前快照并禁止继续修改状态。</summary>
        public static void Run(IEnumerator routine) => MonoMgr.Instance.StartCoroutine(Guard(routine));
        private static IEnumerator Guard(IEnumerator routine)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(routine);
            try
            {
                while (stack.Count > 0 && !SaveMgr.Instance.OperationFaulted)
                {
                    object current = null;
                    bool more = false;
                    Exception failure = null;
                    try { more = stack.Peek().MoveNext(); if (more) current = stack.Peek().Current; }
                    catch (Exception e) { failure = e; }
                    if (failure != null) { SaveMgr.Instance.MarkOperationFault(failure); yield break; }
                    if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                    if (current is IEnumerator nested) stack.Push(nested);
                    else yield return current;
                }
            }
            finally { while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose(); }
        }
    }
}

using UnityEngine;
using UnityEngine.UI;

namespace TBGame
{
    /// <summary>
    /// 场景交互物基类（区域集合体/可拾取物/对话NPC/任务栏/单位/传送门/事件上报物等一切可点击的场景对象）
    /// 挂载要求：同一对象上需有 Collider/2D碰撞体（OnMouseDown依赖主摄像机的物理射线检测）；
    /// 交互准入统一走 CanInteractNow（默认取 SceneInputGate.CanInteractScene 单位交互物重写成战斗/预释放门控）；
    /// 悬停时在 TipPanel 的 interactiveTipPoint 位置显示名称与价格（InteractiveTip预制体）；
    /// 具体交互行为由派生类重写 OnInteract（拾取/演出剧本/打开面板/确认行动目标等）
    ///
    /// ⚠️ 预制体无关：外观与动画全部由预制体自己承担（带Animator/粒子/发光/缩放动画都行 什么都没有也行）
    /// 本类只按配置填展示数据、赋图、登记到 InteractiveObjMgr；承载组件找不到时一律跳过而不报错，
    /// 故预制体可随时替换或新增而不需要改任何代码（挂哪个组件由配置type决定 见 InteractiveObjFactory）
    /// </summary>
    public class InteractiveObj : MonoBehaviour
    {
        /// <summary>交互物配置ID（0=未指定 此时 Config 为null 只用下面三个手填的展示字段）</summary>
        public int configId;

        /// <summary>展示名称（悬停提示与场景标签用）</summary>
        public string title;

        /// <summary>价格文本（空表示不显示价格行）</summary>
        public string priceText = "";

        /// <summary>额外悬停说明（可选 空则不显示额外说明）</summary>
        public string hoverTips = "";

        /// <summary>交互锁定（场景侧业务锁定 锁定时点击与悬停提示都不响应）</summary>
        public bool interactionLocked;

        //两次点击之间的最小间隔（秒）：挡住手抖连点与销毁生效前同帧内的重复点击
        //交互物一律走这一道冷却（拾取物/宝箱靠 Consumed 再挡一层 NPC/任务栏靠剧本队列去重再挡一层 见 GameEventMgr.EnqueueScript）
        private const float ClickInterval = 0.4f;

        //上一次点击生效的时刻（用不受timeScale影响的时钟：演出期间timeScale可能被改 冷却时长不该跟着变）
        private float lastClickTime = float.MinValue;

        //配置缓存（配置库运行期不变 只查一次；查不到时同样缓存下来不再重查 避免反复刷配置缺失的错误日志）
        private InteractiveObjConfig cachedConfig;
        private bool configQueried;

        /// <summary>
        /// 本交互物的配置（按 configId 查配置库；未指定ID或查不到时为null 调用处一律判空）
        /// </summary>
        public InteractiveObjConfig Config
        {
            get
            {
                if (configQueried)
                    return cachedConfig;
                configQueried = true;
                if (configId <= 0)
                    return null;   //未指定配置ID（场景里手摆并手填展示字段的用法）不去查表
                cachedConfig = TBConfigMgr.Instance.GetInteractiveObj(configId);
                return cachedConfig;
            }
        }

        /// <summary>
        /// 动态创建交互物时的统一初始化入口（名称/价格/额外说明）
        /// </summary>
        public virtual void Setup(string titleText, string price = "", string tips = "")
        {
            title = titleText;
            priceText = price ?? "";
            hoverTips = tips ?? "";
        }

        /// <summary>
        /// 按配置初始化（填 configId 后由 InteractiveObjFactory 或场景侧调用）
        /// 展示字段一律以配置为准 派生类可重写它补充自己那一类的初始化（如单位交互物绑定战斗单位）
        /// </summary>
        public virtual void SetupByConfig(int id)
        {
            configId = id;
            configQueried = false;
            cachedConfig = null;
            Consumed = false;
            InteractiveObjConfig config = Config;
            if (config == null)
            {
                //id<=0 是“未指定配置ID 场景里手摆并手填展示字段”的合法用法（货架商品/战利品等表现体都走这条）不警告
                if (id > 0)
                    Debug.LogWarning($"[交互物] 配置ID[{id}]查不到 本对象只保留预制体上的展示内容");
                return;
            }
            Setup(config.title, config.priceText, config.hoverTips);
            ApplyImage(config.imagePath);
            EnsureClickCollider();
        }

        /// <summary>
        /// 按配置的图像路径赋图（路径存的是相对Resources的完整路径 见 TBResourcePath）
        /// 预制体无关：图像缺失或预制体上没有可赋图的组件时一律跳过 保持预制体自带外观不报错
        /// （若预制体用 Animator 驱动图像 这里赋的图会被动画覆盖 这是预期行为 外观归预制体管）
        /// </summary>
        public void ApplyImage(string imagePath)
        {
            if (string.IsNullOrEmpty(imagePath))
                return;
            Sprite sprite = ResMgr.Instance.Load<Sprite>(imagePath);
            if (sprite == null)
            {
                Debug.LogWarning($"[交互物] 图像[{imagePath}]加载失败 保持预制体自带外观 id={configId}");
                return;
            }
            SpriteRenderer spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer != null)
            {
                spriteRenderer.sprite = sprite;
                SizeColliderToSprite(spriteRenderer);
                return;
            }
            Image image = GetComponentInChildren<Image>();
            if (image != null)
            {
                image.sprite = sprite;
                SizeColliderToRectTransform(image);
            }
            //两者都没有说明预制体用别的方式表现（粒子/自定义材质/纯模型）不强行塞图
        }

        /// <summary>
        /// 当前是否允许交互（默认走场景交互门：对话演出中/指针在UI上/预释放期间一律不响应）
        /// 单位交互物重写它换成自己的门控（我方/敌方要求战斗状态且预释放期间 中立单位要求非战斗状态）
        /// </summary>
        protected virtual bool CanInteractNow()
        {
            return SceneInputGate.CanInteractScene;
        }

        /// <summary>本交互物是否已被消耗（拾取物被收取/宝箱被打开后置true 杜绝重复入库 也挡住销毁生效前同帧内的重复点击）</summary>
        public bool Consumed { get; protected set; }
        public string PlacementIdentity { get; set; }
        public System.Func<bool> RuntimeAction { get; set; }

        public void EnsureClickCollider()
        {
            SizeColliderToSprite(GetComponentInChildren<SpriteRenderer>());
        }

        /// <summary>
        /// 交互成功后的收尾：按配置的 consumeOnInteract 决定本交互物是否从场景中消失（各类型通用的公共开关）
        /// 必须由“交互成功”的一方调用：拾取/开箱的成功路径在 InteractiveObjMgr NPC/区域/任务栏/中立单位/传送门/事件上报物在各自的 OnInteract 里；
        /// 失败路径（花费不足/存不下/没有可交付的任务等）一律不要调用 交互物因此留在场景里可以再试；
        /// 配 false 时本方法什么都不做 交互物留在场景里可反复交互（拾取物/宝箱配 false 即可被反复收取 配置时自行斟酌）
        /// 已被消耗时直接跳过：同一场交互可能收尾多次（如任务栏被收走后 面板里的翻页回调还会再走一遍开页逻辑）
        /// </summary>
        public virtual void FinishInteract()
        {
            if (Consumed)
                return;
            InteractiveObjConfig config = Config;
            if (config != null && config.consumeOnInteract)
                Consume();
        }

        /// <summary>
        /// 消耗掉本交互物（无条件从场景里移除 用于切场景自动回收这类“必须消失”的场合）：标记已消耗并销毁对象
        /// 预制体无关：默认直接销毁 将来要做“飞向背包/开箱动画”这类表现时重写它 先播动画再调 base.Consume()
        /// </summary>
        public virtual void Consume()
        {
            Consumed = true;
            if (!string.IsNullOrEmpty(PlacementIdentity) && !DungeonMgr.Instance.IsRunning)
                WorldStateStore.Instance.SetSwitch("consumed|" + PlacementIdentity, true);
            Destroy(gameObject);
        }

        //启用时登记到交互物管理器（切场景自动回收、宝箱抽取与全体效果都要靠这张注册表找到场景里的交互物）
        //⚠️ 派生类若要自己的 OnEnable/OnDisable 必须调用 base 否则不会进出注册表
        protected virtual void OnEnable()
        {
            InteractiveObjMgr.Instance.Register(this);
        }

        //禁用与销毁时注销（切场景销毁对象会走这里 注册表因此不会残留已销毁的对象）
        protected virtual void OnDisable()
        {
            InteractiveObjMgr.Instance.Unregister(this);
        }

        //点击交互：先过连点冷却 再过交互门/业务锁定/已消耗 最后交给派生类的具体行为
        //顺序有讲究：投放剧本必须在 OnInteract 之前入队（待播队列先入先播 于是投放的这条排在交互物自己的固定剧本前面）
        private void OnMouseDown()
        {
            if (Time.unscaledTime - lastClickTime < ClickInterval)
            {
                Debug.Log($"[交互物调试] {name} 冷却未过"); return;
            }
            if (!CanInteractNow())
            {
                Debug.Log($"[交互物调试] {name} CanInteractNow=false  CanOperateUI={SceneInputGate.CanOperateUI}  IsPointerOverUI={UIMgr.Instance.IsPointerOverUI()}  IsInBattle={SceneInputGate.IsInBattle}  IsPreCasting={ActionPanel.IsPreCasting}  DialoguePlaying={DialogueMgr.Instance.IsPlaying}  SceneLoading={SceneMgr.Instance.IsLoading}  IsMoving={ScenePresentationMgr.Instance.IsMoving}");
                return;
            }
            if (interactionLocked)
            {
                Debug.Log($"[交互物调试] {name} interactionLocked=true"); return;
            }
            if (Consumed)
            {
                Debug.Log($"[交互物调试] {name} Consumed=true"); return;
            }
            if (!SaveMgr.Instance.BeginOperation("场景交互"))
            {
                Debug.Log($"[交互物调试] {name} BeginOperation=false  HasValidGame={SaveMgr.Instance.HasValidGame}  IsRestoring={SaveMgr.Instance.IsRestoring}  OperationFaulted={SaveMgr.Instance.OperationFaulted}  DungeonRunning={DungeonMgr.Instance.IsRunning}");
                return;
            }
            lastClickTime = Time.unscaledTime;
            try
            {
                ConsumePendingScript();
                if (Config?.type == E_InteractiveObjType.ManualSave && GameEventMgr.Instance.HasPlayablePending()) return;
                if (RuntimeAction != null) RuntimeAction();
                else OnInteract();
            }
            catch (System.Exception e)
            {
                Debug.LogError($"[交互物调试] {name} OnInteract异常: {e}");
                SaveMgr.Instance.MarkOperationFault(e);
            }
        }

        //取走并投放事件挂在本交互物上的一次性剧本（见 E_EventChangeType.InteractiveObjPlayScript）
        //必须在 OnInteract 之前调用：待播队列先入先播 于是事件投放的这条排在交互物自己配置的固定剧本前面
        //取走即从世界状态档案里移除 故每条只会投放一次（未配 configId 的手摆对象没有档案可查 直接跳过）
        private void ConsumePendingScript()
        {
            if (configId <= 0)
                return;
            int scriptId = WorldStateStore.Instance.TakeInteractiveObjScript(configId);
            if (scriptId == 0)
                return;
            //刻意不传 sourceEventId：这条剧本什么时候播由玩家点击决定 语义上不属于"事件演出播完"
            //故不参与 EventPlayed 连锁（需要连锁的剧情请把剧本直接配在事件的 PlayScript 变化上）
            GameEventMgr.Instance.EnqueueScript(scriptId);
        }

        //悬停进入：在交互物下方显示名称与价格提示（传入自身 transform 让提示定位并跟随本交互物 已消耗的对象不再给提示）
        private void OnMouseEnter()
        {
            if (!CanInteractNow() || interactionLocked || Consumed)
                return;
            if (TipPanel.Instance != null)
                TipPanel.Instance.ShowInteractiveTip(title, priceText, transform);
            if (!string.IsNullOrEmpty(hoverTips) && TipPanel.Instance != null)
                TipPanel.Instance.ShowExtraTip(hoverTips);
        }

        //悬停离开：收起提示
        private void OnMouseExit()
        {
            if (TipPanel.Instance != null)
            {
                TipPanel.Instance.HideInteractiveTip();
                TipPanel.Instance.HideExtraTip();
            }
        }

        /// <summary>
        /// 根据 SpriteRenderer 的精灵范围自动调整 2D 碰撞体（没有则新建）
        /// 让动态创建的交互物无需在预制体上手动配碰撞体，点击区域自动贴合图片范围
        /// </summary>
        private void SizeColliderToSprite(SpriteRenderer sr)
        {
            if (sr == null || sr.sprite == null)
                return;
            var col = GetComponent<ClickPrinter>();
            if (col == null)
                col = gameObject.AddComponent<ClickPrinter>();
            // Bounds spriteBounds = sr.sprite.bounds;
            // Vector3 min = new Vector3(float.MaxValue, float.MaxValue, 0);
            // Vector3 max = new Vector3(float.MinValue, float.MinValue, 0);
            // for (int x = -1; x <= 1; x += 2)
            //     for (int y = -1; y <= 1; y += 2)
            //     {
            //         Vector3 corner = spriteBounds.center + Vector3.Scale(spriteBounds.extents, new Vector3(x, y, 0));
            //         Vector3 local = transform.InverseTransformPoint(sr.transform.TransformPoint(corner));
            //         min = Vector3.Min(min, local);
            //         max = Vector3.Max(max, local);
            //     }
            // col.size = max - min;
            // col.offset = (max + min) * 0.5f;
        }

        /// <summary>
        /// 根据 Image（UI）的 RectTransform 范围自动调整 2D 碰撞体（没有则新建）
        /// </summary>
        private void SizeColliderToRectTransform(Image img)
        {
            if (img == null)
                return;
            BoxCollider2D col = GetComponent<BoxCollider2D>();
            if (col == null)
                col = gameObject.AddComponent<BoxCollider2D>();
            RectTransform rt = img.rectTransform;
            Vector2 size = rt.sizeDelta;
            Vector2 anchoredPos = rt.anchoredPosition;
            col.size = size;
            col.offset = anchoredPos;
        }

        /// <summary>具体交互行为由派生类实现（购买/拾取/选择路线/打开任务介绍等）</summary>
        protected virtual void OnInteract() { }
    }
}

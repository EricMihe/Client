using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 功能区配置（大厅之外可进入的功能场所：功能商店、技能公会、以及任务板/大街等特殊地点）
    /// 功能区是"开放/进入/退出"这三类上报与"开放某一功能区"这类变化的统一载体：
    /// 各类功能场所原本各有一套开放判定（VendorConfig.unlockEventId 等），
    /// 功能区把它们收拢为同一个可配置对象，事件的变化只需指向功能区ID即可开放任意一种场所；
    /// 是否开放由 FunctionalAreaMgr 判定（默认开放 / 指定事件触发后开放 / 被变化直接开放；被"关闭某一功能区"变化关掉时压过这三条）
    /// </summary>
    [System.Serializable]
    public class FunctionalAreaConfig
    {
        [TBResourcePath(typeof(UnityEngine.Sprite), "Icon")]
        public string icon;

        /// <summary>功能区唯一ID（10001+ 区间 见 Docs/配置与内容开发规范.md §2.1）</summary>
        public int id;

        /// <summary>功能区名称（大厅地点列表展示用 如"老李的武器铺""刺客公会""任务板"）</summary>
        public string name;

        /// <summary>功能区描述（地点列表的提示文案）</summary>
        public string tips;

        /// <summary>功能区种类（决定 refId 指向哪种配置）</summary>
        public E_FunctionalAreaKind kind = E_FunctionalAreaKind.Shop;

        /// <summary>
        /// 关联的业务配置ID（商店=商家配置ID 公会=技能公会配置ID 特殊地点=业务自定义标识）
        /// 商店类功能区直连商家：本处提供哪些功能页签全部由该商家自己的配置决定（见 VendorInstance.ShopFunctions）
        /// 0 表示本功能区暂无关联业务（占位用 如尚未接功能的大街）
        /// </summary>
        public int refId;

        /// <summary>进入本功能区时切换到的场景名（空=不切场景 仅切UI页签）</summary>
        public string sceneName;

        /// <summary>是否默认开放（false 时必须由事件的"开放某一功能区"变化或 unlockEventId 打开；true 也能被"关闭某一功能区"变化关掉）</summary>
        public bool openByDefault = true;

        /// <summary>指定游戏事件触发后开放（0=不用这条判定 与 openByDefault/变化开放三者任一成立即开放 但被"关闭某一功能区"变化关掉时三条都不算）</summary>
        public int unlockEventId;
    }
}

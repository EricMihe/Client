using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 传送门交互物（type=Portal）：点击直达配置的那一个副本或功能区
    /// 与区域交互物（type=Area）的区别：区域配的是一张“地点列表”、点击后打开面板由玩家挑，
    /// 传送门只配**一个**目的地，不开面板不列表，点击就走与地点列表**完全相同**的进入流程
    /// （开放判定 → 进入上报或派遣队伍 → 切场景 见 SceneTravel 两个入口共用同一套规则）；
    /// 进不去时（目的地未开放/已在副本挑战中/团队里没有可派遣的成员）SceneTravel 已给过系统提示，
    /// 本类因此**不收尾**——门留在场景里可以再试；只有真正穿过去才 FinishInteract，
    /// 故配 consumeOnInteract=true 即“单向门”（穿过去之后门就没了 进不去时门还在原地）
    /// </summary>
    public class PortalInteractiveObj : InteractiveObj
    {
        protected override void OnInteract()
        {
            InteractiveObjConfig config = Config;
            if (config == null)
                return;   //未指定配置ID的手摆对象没有目的地可去（基类 SetupByConfig 已给过告警）
            if (config.portalRefId <= 0)
            {
                Debug.LogWarning($"[交互物] 传送门[{config.id}]没有配置目的地(portalRefId) 本次点击无效");
                return;
            }

            //按目的地种类分派：副本=派遣队伍进入 功能区=进入并按其 sceneName 切场景
            bool entered = config.portalKind == E_AreaLocationKind.Dungeon
                ? SceneTravel.EnterDungeon(config.portalRefId)
                : SceneTravel.EnterFunctionalArea(config.portalRefId);
            if (!entered)
                return;   //失败路径不收尾：提示已给过 门留在原地可以再试（见基类 FinishInteract 的约定）
            FinishInteract();
        }
    }
}

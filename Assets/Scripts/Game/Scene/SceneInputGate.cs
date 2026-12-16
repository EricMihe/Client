using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 场景交互门（所有场景交互物点击/悬停前的统一准入判定）
    /// 阻断规则：
    /// 1. 对话面板正在演出时 任何场景交互物都不可交互（对话优先）；
    /// 2. 指针悬停在UI元素上时不可交互（面板覆盖区域下的交互物不能被透点）；
    /// 3. 行动预释放期间普通交互物锁定（此时只有敌我单位可被点击作为行动目标）；
    /// 4. 交互物自身的 interactionLocked（场景侧的业务锁定 如未满足购买/拾取条件）
    /// 另外对外提供战斗状态判定：敌我单位要求“在战斗中”才可交互 中立单位要求“不在战斗中”才可交互
    /// （两类单位的门控方向相反 故不在这里合并成一道门 由单位交互物各自取用 见 UnitInteractiveObj.CanInteractNow）
    /// </summary>
    public static class SceneInputGate
    {
        /// <summary>业务UI统一准入；不包含鼠标悬停检测，避免把UI本身挡住。</summary>
        public static bool CanOperateUI => SaveMgr.Instance.HasValidGame && !SaveMgr.Instance.IsRestoring
            && !SaveMgr.Instance.OperationFaulted && !SceneMgr.Instance.IsLoading
            && !DialogueMgr.Instance.IsPlaying && !GameActionPanel.IsOpen
            && !ScenePresentationMgr.Instance.IsMoving;

        /// <summary>
        /// 当前是否处于战斗中（战斗状态机停在 None/Victory/Defeat 时都算不在战斗里）
        /// </summary>
        public static bool IsInBattle
        {
            get
            {
                E_BattleState state = BattleMgr.Instance.State;
                return state == E_BattleState.Running || state == E_BattleState.WaitPlayerAction;
            }
        }

        /// <summary>当前是否允许响应场景交互物的交互（对话演出/指针在UI上/预释放期间一律不允许）</summary>
        public static bool CanInteractScene
        {
            get
            {
                if (TBCheatView.BlocksGameInput)
                    return false;
                if (!CanOperateUI)
                    return false;
                if (ActionPanel.IsPreCasting || IsInBattle)
                    return false;
                if (UIMgr.Instance.IsPointerOverUI())
                    return false;
                return true;
            }
        }

        /// <summary>当前是否允许点击场景中的敌我单位（仅战斗中且行动预释放期间开放 对话与UI覆盖判定仍生效）</summary>
        public static bool CanInteractUnit
        {
            get
            {
                if (TBCheatView.BlocksGameInput)
                    return false;
                //敌我单位必须在战斗状态下才能交互（预释放期间本就在战斗中 这里仍显式判定：
                //战斗已分出胜负而预释放状态没来得及清时 不能还让人点单位当行动目标）
                if (!IsInBattle)
                    return false;
                if (!ActionPanel.IsPreCasting)
                    return false;
                if (!CanOperateUI)
                    return false;
                if (UIMgr.Instance.IsPointerOverUI())
                    return false;
                return true;
            }
        }
    }
}

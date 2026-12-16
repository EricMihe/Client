using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 回合制战斗管理器
    /// 负责一场战斗的完整流程：
    ///   回合开始 —— 结算多生命单位的复活、重置我方能量、结算状态效果、敌方抽取行动意图
    ///   出手顺序 —— 所有存活单位按速度从快到慢依次行动
    ///   我方回合 —— 抽取技能（手牌）、等待玩家在四种行动方式中任选并执行（能量足够可多次行动）
    ///   敌方回合 —— AI自动使出回合开始时抽取的意图技能（作用对象按距离概率权重随机）
    ///   敌我双方所有单位行动完毕算一回合，循环直到一方全灭
    /// 战斗结束后：临时状态消失、我方阵亡单位以1点生命复活（只要有人存活）、生命法力维持现状
    /// </summary>
    public class BattleMgr : BaseManager<BattleMgr>
    {
        /// <summary>当前战斗状态</summary>
        public E_BattleState State { get; private set; } = E_BattleState.None;

        /// <summary>当前回合数（从1开始）</summary>
        public int Round { get; private set; }

        /// <summary>当前战场</summary>
        public BattleField Field { get; private set; }

        /// <summary>行动执行器</summary>
        public ActionExecutor Executor { get; private set; }

        /// <summary>当前正在行动的单位</summary>
        public BattleUnit ActingUnit { get; private set; }

        /// <summary>
        /// 我方单位行动时当前选中的行动大类
        /// 每次轮到我方单位行动时默认选中“释放技能”（供UI读取/写入）
        /// </summary>
        public E_ActionCategory SelectedCategory { get; set; }

        //本回合的出手队列（按速度从快到慢排序）
        private List<BattleUnit> turnQueue = new List<BattleUnit>();
        //出手队列中的当前下标
        private int turnIndex;
        private int battleVersion;
        private bool executingAction;
        public event Action OnBattlePrepared;

        #region 对外事件（供UI监听）

        /// <summary>回合开始事件（参数：回合数）</summary>
        public event Action<int> OnRoundStarted;

        /// <summary>轮到我方单位行动事件（此时已完成抽牌，等待玩家操作）</summary>
        public event Action<PlayerUnit> OnPlayerTurnStarted;

        /// <summary>敌方单位进入待释放状态事件（行动执行前广播 供UI展示敌方即将使出的行动名称）</summary>
        public event Action<EnemyUnit> OnEnemyPreCast;

        /// <summary>敌方单位行动完毕事件</summary>
        public event Action<EnemyUnit> OnEnemyActed;

        /// <summary>战斗结束事件（参数：是否胜利）</summary>
        public event Action<bool> OnBattleEnded;

        #endregion

        private BattleMgr() { }

        #region 战斗流程

        public void ResetBattle()
        {
            ++battleVersion;
            State = E_BattleState.None;
            ActingUnit = null;
            Field = null;
            Executor = null;
            turnQueue.Clear();
            executingAction = false;
        }

        /// <summary>
        /// 开始一场战斗
        /// </summary>
        /// <param name="players">我方参战单位（最多三个）</param>
        /// <param name="enemies">敌方参战单位（最多三个）</param>
        public void StartBattle(List<PlayerUnit> players, List<EnemyUnit> enemies)
        {
            ResetBattle();
            Field = new BattleField();
            Field.Setup(players, enemies);
            Executor = new ActionExecutor(Field);

            Round = 0;
            State = E_BattleState.Running;
            Debug.Log("========== 战斗开始 ==========");
            //每场战斗开始时重置战斗日志
            BattleLog.Clear();
            BattleLog.Add("========== 战斗开始 ==========");

            //“每场战斗限n次”（无穷回合CD）的技能招式条目在开战时把使用次数回满
            for (int i = 0; i < players.Count; ++i)
                players[i].ResetBattleUseCounts();

            OnBattlePrepared?.Invoke();
            ScenePresentationMgr.Run(BeginBattle(battleVersion));
        }

        private IEnumerator BeginBattle(int version)
        {
            yield return null;
            while (Paused && version == battleVersion) yield return null;
            if (version == battleVersion) StartNewRound();
        }

        private static bool Paused => SceneMgr.Instance.IsLoading || DialogueMgr.Instance.IsPlaying
            || GameActionPanel.IsOpen || GameEventMgr.Instance.HasPlayablePending();

        //开始新回合
        private void StartNewRound()
        {
            ++Round;
            Debug.Log($"---------- 第 {Round} 回合 ----------");
            BattleLog.Add($"---------- 第 {Round} 回合 ----------");

            //回合开始最先结算待复活：上回合被打空一条生命的多生命单位在此以满血启用下一条生命
            //（身上所有状态保留 复活后本回合正常抽取意图并参与出手）
            List<BattleUnit> fieldUnits = Field.GetAllUnits();
            for (int i = 0; i < fieldUnits.Count; ++i)
                fieldUnits[i].TryReviveForNewRound();

            //回合开始处理：我方重置能量并推进CD 双方结算状态效果
            List<BattleUnit> allUnits = Field.GetAllAliveUnits();
            for (int i = 0; i < allUnits.Count; ++i)
                allUnits[i].OnRoundStart();

            //状态结算可能导致单位死亡 先检查战斗是否结束
            if (CheckBattleEnd())
                return;

            //敌方AI在回合开始时就定型本回合的具体行动：
            //按权重抽取技能后 立刻依据此刻（状态结算后）的战场情况权重随机锁定作用对象
            for (int i = 0; i < Field.EnemyUnits.Count; ++i)
            {
                if (Field.EnemyUnits[i].IsAlive)
                    Field.EnemyUnits[i].DrawIntent(Field);
            }

            //按速度从快到慢构建本回合的出手队列（速度快的优先行动）
            turnQueue = Field.GetAllAliveUnits();
            turnQueue.Sort((a, b) => b.Attributes.Speed.CompareTo(a.Attributes.Speed));
            turnIndex = 0;

            OnRoundStarted?.Invoke(Round);
            ProceedNextTurn();
        }

        //推进到出手队列中的下一个单位
        private void ProceedNextTurn()
        {
            ScenePresentationMgr.Run(AdvanceTurn(battleVersion, ActingUnit));
        }

        private IEnumerator AdvanceTurn(int version, BattleUnit previous)
        {
            yield return null;
            while (Paused && version == battleVersion) yield return null;
            if (version != battleVersion) yield break;
            yield return ScenePresentationMgr.Instance.MoveActor(previous, false);
            while (version == battleVersion)
            {
                while (Paused && version == battleVersion) yield return null;
                if (version != battleVersion || CheckBattleEnd()) yield break;
                if (turnIndex >= turnQueue.Count)
                {
                    ActingUnit = null;
                    StartNewRound();
                    yield break;
                }
                BattleUnit unit = turnQueue[turnIndex++];
                if (!unit.IsAlive) continue;
                ActingUnit = unit;
                yield return ScenePresentationMgr.Instance.MoveActor(unit, true);
                while (Paused && version == battleVersion) yield return null;
                if (version != battleVersion) yield break;
                Executor.ExecutePendingRepeats(unit);
                if (CheckBattleEnd()) yield break;
                if (unit is PlayerUnit player)
                {
                    StartPlayerTurn(player);
                    yield break;
                }
                if (unit is EnemyUnit enemy) yield return ExecuteEnemyTurn(enemy, version);
                if (version != battleVersion || CheckBattleEnd()) yield break;
                yield return ScenePresentationMgr.Instance.MoveActor(unit, false);
                ActingUnit = null;
                yield return null;
            }
        }

        //我方单位回合：抽取技能后等待玩家操作
        private void StartPlayerTurn(PlayerUnit player)
        {
            //从技能池按概率权重抽取可配置数量个技能（类似抽牌）
            player.DrawSkills();
            //默认选中“释放技能”行动
            SelectedCategory = E_ActionCategory.Skill;

            State = E_BattleState.WaitPlayerAction;
            Debug.Log($"[战斗] 轮到我方 {player.Name} 行动（能量{player.CurrentEnergy} 法力{player.CurrentMp}）");
            OnPlayerTurnStarted?.Invoke(player);
        }

        //敌方单位回合：AI自动使出回合开始时定型的意图（每回合只释放一次技能）
        private IEnumerator ExecuteEnemyTurn(EnemyUnit enemy, int version)
        {
            if (enemy.Intent != null)
            {
                ActionConfig intent = enemy.Intent;

                //进入待释放状态：先广播供UI展示本次要使出的行动名称（行动完毕的 OnEnemyActed 负责收起）
                OnEnemyPreCast?.Invoke(enemy);
                float elapsed = 0;
                while (elapsed < ScenePresentationMgr.Instance.EnemyActSeconds || Paused)
                {
                    if (version != battleVersion) yield break;
                    if (!Paused) elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
                if (version != battleVersion) yield break;

                //优先对回合开始时锁定的作用对象使出；落空（无法执行/目标丢失）时：
                //已确定要释放的技能不变 改为依据当前战场重新加权评估目标并使出
                if (!Executor.Execute(enemy, intent, null, enemy.IntentTargets))
                {
                    BattleLog.Add($"{enemy.Name} 改为按当前战场重新选择[{intent.name}]的作用对象");
                    Executor.Execute(enemy, intent);
                }

                enemy.ClearIntent();
            }

            OnEnemyActed?.Invoke(enemy);
        }

        //检查战斗是否结束 若结束则进行收尾处理
        private bool CheckBattleEnd()
        {
            if (State == E_BattleState.Victory || State == E_BattleState.Defeat)
                return true;

            bool playerWiped = Field.IsCampWiped(E_Camp.Player);
            bool enemyWiped = Field.IsCampWiped(E_Camp.Enemy);
            if (!playerWiped && !enemyWiped)
                return false;

            State = playerWiped ? E_BattleState.Defeat : E_BattleState.Victory;
            Debug.Log($"========== 战斗结束 {(State == E_BattleState.Victory ? "胜利" : "失败")} ==========");

            //战斗收尾：临时状态消失 待续行动清空（生命法力维持现状 不自动回满）
            for (int i = 0; i < Field.PlayerUnits.Count; ++i)
                Field.PlayerUnits[i].OnBattleEnd();

            //胜利时：只要有一个单位存活 其它阵亡单位以1点生命复活
            if (State == E_BattleState.Victory)
            {
                for (int i = 0; i < Field.PlayerUnits.Count; ++i)
                    Field.PlayerUnits[i].ReviveWithOneHp();
            }

            ActingUnit = null;
            OnBattleEnded?.Invoke(State == E_BattleState.Victory);
            return true;
        }

        #endregion

        #region 玩家操作接口（供UI调用）

        /// <summary>当前正在行动的我方单位（非我方回合返回null）</summary>
        public PlayerUnit ActingPlayer => State == E_BattleState.WaitPlayerAction ? ActingUnit as PlayerUnit : null;

        /// <summary>
        /// 使用本回合抽出的技能（释放技能行动）
        /// 抽出的技能按条目的使用次数决定本回合可释放几次（追加习得的额外次数并入窗口次数），
        /// 用掉最后一次后进入CD回充；不限次数（cdTimes为负）的技能可反复使用
        /// </summary>
        /// <param name="drawnIndex">抽出技能列表中的下标</param>
        /// <param name="target">单体行动的指定目标（群体/自身行动传null）</param>
        public bool UseDrawnSkill(int drawnIndex, BattleUnit target = null)
        {
            PlayerUnit player = ActingPlayer;
            if (!SceneInputGate.CanOperateUI || executingAction || player == null || drawnIndex < 0 || drawnIndex >= player.DrawnSkills.Count)
                return false;

            ActionRuntimeEntry entry = player.DrawnSkills[drawnIndex];
            //使用次数已耗尽（仍在CD回充中被抽出 或本窗口次数已用完）不可使用
            if (!entry.IsReady)
            {
                Debug.Log($"[行动] 技能[{entry.Config.name}]使用次数不足 本回合无法使用");
                return false;
            }

            executingAction = true;
            try
            {
                if (!Executor.Execute(player, entry.Config, target)) return false;
                entry.ConsumeUse();
                CheckBattleEnd();
                return true;
            }
            catch (Exception e) { SaveMgr.Instance.MarkOperationFault(e); return false; }
            finally { executingAction = false; }
        }

        /// <summary>
        /// 使用特殊招式（招式池全部展示，不做抽取）
        /// </summary>
        /// <param name="specialIndex">特殊招式池中的下标</param>
        /// <param name="target">单体行动的指定目标（群体/自身行动传null）</param>
        public bool UseSpecialAction(int specialIndex, BattleUnit target = null)
        {
            PlayerUnit player = ActingPlayer;
            if (!SceneInputGate.CanOperateUI || executingAction || player == null || specialIndex < 0 || specialIndex >= player.SpecialPool.Count)
                return false;

            ActionRuntimeEntry entry = player.SpecialPool[specialIndex];
            if (!entry.IsReady)
            {
                Debug.Log($"[行动] 特殊招式[{entry.Config.name}]使用次数不足");
                return false;
            }

            executingAction = true;
            try
            {
                if (!Executor.Execute(player, entry.Config, target)) return false;
                entry.ConsumeUse();
                CheckBattleEnd();
                return true;
            }
            catch (Exception e) { SaveMgr.Instance.MarkOperationFault(e); return false; }
            finally { executingAction = false; }
        }

        /// <summary>
        /// 使用道具（道具使用行动）
        /// 从当前行动单位自己的背包中取出道具使出，使用成功后道具消耗
        /// </summary>
        /// <param name="bagIndex">背包格子下标</param>
        /// <param name="target">单体行动的指定目标（群体/自身行动传null）</param>
        public bool UseItem(int bagIndex, BattleUnit target = null)
        {
            PlayerUnit player = ActingPlayer;
            if (!SceneInputGate.CanOperateUI || executingAction || player == null)
                return false;

            int itemId = player.Bag.GetItemAt(bagIndex);
            if (itemId == 0)
                return false;

            TBItemConfig item = TBConfigMgr.Instance.GetItem(itemId);
            if (item == null || item.type != E_TBItemType.Consumable)
            {
                Debug.Log("[行动] 该道具不可在战斗中使用");
                return false;
            }

            ActionConfig action = TBConfigMgr.Instance.GetAction(item.actionId);
            if (action == null || !Executor.Execute(player, action, target))
                return false;

            //使用成功后消耗道具
            player.Bag.RemoveAt(bagIndex);
            Debug.Log($"[行动] {player.Name} 使用了道具[{item.name}]");
            CheckBattleEnd();
            return true;
        }

        /// <summary>
        /// 结束当前我方单位的行动 轮到下一个单位
        /// </summary>
        public void EndPlayerTurn()
        {
            if (!SceneInputGate.CanOperateUI || executingAction || State != E_BattleState.WaitPlayerAction)
                return;

            State = E_BattleState.Running;
            ProceedNextTurn();
        }

        #endregion
    }
}

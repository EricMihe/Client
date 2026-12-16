using UnityEngine;

namespace TBGame
{
    /// <summary>
    /// 事件上报交互物（type=EventReport）：点击时按配置逐条上报事实、再逐条取消上报
    /// 上报走 GameEventMgr.Notify（立即生效 不经副本暂存 故在副本里点也一样当场算数），每条都可能连锁触发事件；
    /// 取消上报走 GameEventMgr.CancelNotify（只扣事实计数：不重算条件树 也不撤销已触发的事件标记）；
    /// 两份列表的执行顺序有讲究——**先把 reports 全部上报完毕 再执行 cancelReports**：
    /// 典型用法是“合成台”，几种材料的事实凑齐触发了合成事件，随后把这些材料事实清掉，下一次合成才能重新凑；
    /// 若反过来先取消再上报，本次上报的量会被同一次的取消抹掉，复合条件永远凑不出来
    /// </summary>
    public class EventReportInteractiveObj : InteractiveObj
    {
        protected override void OnInteract()
        {
            InteractiveObjConfig config = Config;
            if (config == null)
                return;   //未指定配置ID的手摆对象没有事实可上报（基类 SetupByConfig 已给过告警）

            bool hasReport = config.reports != null && config.reports.Count > 0;
            bool hasCancel = config.cancelReports != null && config.cancelReports.Count > 0;
            if (!hasReport && !hasCancel)
            {
                Debug.LogWarning($"[交互物] 事件上报物[{config.id}]上报与取消上报两份列表都是空的 本次点击什么也不会发生");
                return;   //不收尾：配置漏填不算“交互成功” 补好配置后这个对象还能用
            }

            if (hasReport)
            {
                for (int i = 0; i < config.reports.Count; ++i)
                {
                    EventReportEntry entry = config.reports[i];
                    if (entry == null)
                        continue;   //列表里的空元素（编辑器上加了条目没填）跳过
                    GameEventMgr.Instance.Notify(entry.reportType, entry.targetId, entry.subTargetId, entry.count);
                }
            }

            if (hasCancel)
            {
                for (int i = 0; i < config.cancelReports.Count; ++i)
                {
                    EventReportEntry entry = config.cancelReports[i];
                    if (entry == null)
                        continue;
                    GameEventMgr.Instance.CancelNotify(entry.reportType, entry.targetId, entry.subTargetId, entry.count);
                }
            }

            //两份列表都已执行完 算交互成功：配 consumeOnInteract=true 即“一次性上报点”（用完就没）
            FinishInteract();
        }
    }
}

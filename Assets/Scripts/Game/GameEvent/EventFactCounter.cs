using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 一条事实计数记录（供存档采集与GM面板展示）
    /// </summary>
    public struct EventFactRecord
    {
        /// <summary>上报类型</summary>
        public E_GameEventTriggerType reportType;

        /// <summary>主对象配置ID</summary>
        public int targetId;

        /// <summary>副对象配置ID</summary>
        public int subTargetId;

        /// <summary>累计次数（货币类为累计金额 道具类为累计件数）</summary>
        public int count;
    }

    /// <summary>
    /// 事实计数表（事件条件树的唯一数据来源）
    /// 每次上报都给"上报类型+主对象+副对象"这一三元组累加一次（货币累加金额 道具累加件数），
    /// 于是所有触发条件都能统一表述为"某三元组的累计次数 ≥ 门槛"：
    /// 门槛1 = 普通的"发生过即可"，门槛N = "多少次"类条件，
    /// 条件树的 AND/OR 求值因此完全无状态（随时重算 不需要为每个事件的每个叶子单独记"已满足"），
    /// 配置侧增删条件树节点也不会让旧存档错位（存的是事实 不是节点满足状态）；
    /// 查询时把某一维填0表示该维度任意（对该维度的全部记录求和）
    /// </summary>
    public class EventFactCounter
    {
        //三元组编码 → 累计次数（编码见 Encode 可逆 便于存档遍历还原）
        private Dictionary<long, int> counts = new Dictionary<long, int>();

        /// <summary>清空全部事实计数（重开存档/读档前调用）</summary>
        public void Clear() => counts.Clear();

        /// <summary>
        /// 累加一次事实（amount≤0 时按1计 同一三元组反复上报即累加）
        /// </summary>
        /// <returns>累加后的累计次数</returns>
        public int Add(E_GameEventTriggerType reportType, int targetId, int subTargetId, int amount = 1)
        {
            if (amount <= 0)
                amount = 1;
            long key = Encode(reportType, targetId, subTargetId);
            counts.TryGetValue(key, out int old);
            int value = old + amount;
            counts[key] = value;
            return value;
        }

        /// <summary>
        /// 扣减一次事实（“取消上报”的底层实现 见 GameEventMgr.CancelNotify）
        /// amount&gt;0 时扣掉这么多且扣到0为止（不会扣成负数）；amount≤0 表示把这条记录整条清零；
        /// 扣到0就**把记录从表里删掉**而不是留一条0值——这样 Collect() 不会往存档与GM面板里塞无意义的0记录
        /// 与 GetCount 不同：本方法**不做通配**（targetId/subTargetId 填0就是精确匹配“该维度为0”的那条记录），
        /// 因为“扣减该维度的全部记录”在数量分配上是有歧义的（扣谁、各扣多少），要做复合清零请逐条配明确的三元组
        /// </summary>
        /// <returns>扣减后剩下的累计次数（0=已清零并删除 记录本就不存在时也返回0）</returns>
        public int Subtract(E_GameEventTriggerType reportType, int targetId, int subTargetId, int amount = 0)
        {
            long key = Encode(reportType, targetId, subTargetId);
            if (!counts.TryGetValue(key, out int old))
                return 0;
            int value = amount <= 0 ? 0 : old - amount;
            if (value <= 0)
            {
                counts.Remove(key);
                return 0;
            }
            counts[key] = value;
            return value;
        }

        /// <summary>
        /// 查：某三元组的累计次数（targetId/subTargetId 填0表示该维度任意 对该维度求和）
        /// </summary>
        public int GetCount(E_GameEventTriggerType reportType, int targetId, int subTargetId)
        {
            //两维都指定时可直接命中 无需遍历（绝大多数条件走这条路）
            if (targetId != 0 && subTargetId != 0)
                return counts.TryGetValue(Encode(reportType, targetId, subTargetId), out int exact) ? exact : 0;

            int sum = 0;
            foreach (var pair in counts)
            {
                Decode(pair.Key, out E_GameEventTriggerType type, out int target, out int sub);
                if (type != reportType)
                    continue;
                if (targetId != 0 && target != targetId)
                    continue;
                if (subTargetId != 0 && sub != subTargetId)
                    continue;
                sum += pair.Value;
            }
            return sum;
        }

        /// <summary>
        /// 收集全部事实计数记录（写档与GM面板展示用 按类型/主对象/副对象排序保证档案稳定）
        /// </summary>
        public List<EventFactRecord> Collect()
        {
            List<EventFactRecord> records = new List<EventFactRecord>();
            foreach (var pair in counts)
            {
                Decode(pair.Key, out E_GameEventTriggerType type, out int target, out int sub);
                records.Add(new EventFactRecord { reportType = type, targetId = target, subTargetId = sub, count = pair.Value });
            }
            records.Sort((a, b) =>
            {
                int cmp = ((int)a.reportType).CompareTo((int)b.reportType);
                if (cmp != 0)
                    return cmp;
                cmp = a.targetId.CompareTo(b.targetId);
                return cmp != 0 ? cmp : a.subTargetId.CompareTo(b.subTargetId);
            });
            return records;
        }

        /// <summary>
        /// 读档用：直写一条事实计数（覆盖式 不做累加）
        /// </summary>
        public void Load(E_GameEventTriggerType reportType, int targetId, int subTargetId, int count)
        {
            if (count <= 0)
                return;
            counts[Encode(reportType, targetId, subTargetId)] = count;
        }

        //三元组编码：类型占高16位 主对象占中24位 副对象占低24位（配置ID远小于1600万 足够容纳）
        private static long Encode(E_GameEventTriggerType reportType, int targetId, int subTargetId)
        {
            long type = (long)(int)reportType & 0xFFFF;
            long target = (long)targetId & 0xFFFFFF;
            long sub = (long)subTargetId & 0xFFFFFF;
            return (type << 48) | (target << 24) | sub;
        }

        //编码还原（存档采集与通配求和时用）
        private static void Decode(long key, out E_GameEventTriggerType reportType, out int targetId, out int subTargetId)
        {
            reportType = (E_GameEventTriggerType)(int)((key >> 48) & 0xFFFF);
            targetId = (int)((key >> 24) & 0xFFFFFF);
            subTargetId = (int)(key & 0xFFFFFF);
        }
    }
}

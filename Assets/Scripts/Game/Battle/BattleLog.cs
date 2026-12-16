using System.Collections.Generic;

namespace TBGame
{
    /// <summary>
    /// 战斗日志中心
    /// 收集战斗过程中的行动提示信息（谁使用了什么行动、作用对象、伤害结果等），
    /// 供UI以列表形式展示；逻辑层只管往里写，展示层轮询/订阅读取即可
    /// </summary>
    public static class BattleLog
    {
        /// <summary>最多保留的日志条数（超出后丢弃最早的）</summary>
        public const int MaxEntries = 200;

        //日志条目列表（下标越大越新）
        private static List<string> entries = new List<string>();

        /// <summary>全部日志条目（只读 下标越大越新）</summary>
        public static IReadOnlyList<string> Entries => entries;

        /// <summary>日志变化事件（新增/清空时触发 供UI刷新）</summary>
        public static event System.Action OnChanged;

        /// <summary>
        /// 追加一条日志
        /// </summary>
        public static void Add(string message)
        {
            entries.Add(message);
            //超出上限时丢弃最早的条目
            if (entries.Count > MaxEntries)
                entries.RemoveAt(0);
            OnChanged?.Invoke();
        }

        /// <summary>
        /// 清空全部日志（每场战斗开始时调用）
        /// </summary>
        public static void Clear()
        {
            entries.Clear();
            OnChanged?.Invoke();
        }
    }
}

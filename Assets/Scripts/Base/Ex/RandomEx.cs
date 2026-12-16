using System;
using System.Collections.Generic;

/// <summary>
/// 全局伪随机工具类。
/// 提供一个可复现（可设种子）的确定性随机数生成器，以及游戏中常用的
/// 概率判定、区间取值、洗牌、加权抽取等便捷方法，可直接静态调用。
/// 同时内置 PRD（Pseudo Random Distribution，伪随机分布）支持，
/// 用于实现「越没触发越容易触发」的公平化随机（如暴击、掉落）。
/// </summary>
public static class RandomEx
{
    // 全局默认随机源。默认以时间做种，保证每次运行随机序列不同。
    private static Rng _global = new Rng(MakeTimeSeed());

    #region Seed / Global Control

    /// <summary>
    /// 获取当前全局随机源所使用的种子。
    /// 可在以时间做种后读取该值并保存，用于之后完整复现同一随机序列。
    /// </summary>
    public static ulong CurrentSeed => _global.Seed;

    /// <summary>
    /// 使用指定种子重置全局随机源，之后产生的随机序列可完全复现。
    /// 常用于回放、联机同步、单元测试等需要确定性的场景。
    /// </summary>
    /// <param name="seed">随机种子</param>
    public static void SetSeed(ulong seed)
    {
        _global = new Rng(seed == 0 ? 1UL : seed);
    }

    /// <summary>
    /// 使用一个 32 位整数种子重置全局随机源（<see cref="SetSeed(ulong)"/> 的便捷重载）。
    /// </summary>
    /// <param name="seed">随机种子</param>
    public static void SetSeed(int seed)
    {
        SetSeed((ulong)(uint)seed);
    }

    /// <summary>
    /// 使用一个字符串种子重置全局随机源，便于用可读文本（如关卡名、房间号）做种。
    /// 相同字符串在任何平台都会得到相同种子。
    /// </summary>
    /// <param name="seed">字符串种子</param>
    public static void SetSeed(string seed)
    {
        SetSeed(HashString(seed));
    }

    /// <summary>
    /// 使用当前时间重新随机化全局随机源，并返回本次实际使用的种子。
    /// 返回值可保存下来，之后通过 <see cref="SetSeed(ulong)"/> 复现同一序列。
    /// </summary>
    /// <returns>本次随机化实际使用的种子</returns>
    public static ulong Randomize()
    {
        ulong seed = MakeTimeSeed();
        _global = new Rng(seed);
        return seed;
    }

    // 将任意字符串稳定地哈希为 64 位种子（FNV-1a 变体，跨平台一致）。
    private static ulong HashString(string s)
    {
        if (string.IsNullOrEmpty(s))
            return 1UL;

        ulong hash = 1469598103934665603UL; // FNV offset basis
        for (int i = 0; i < s.Length; i++)
        {
            hash ^= s[i];
            hash *= 1099511628211UL;         // FNV prime
        }
        return hash == 0 ? 1UL : hash;
    }

    /// <summary>
    /// 创建一个独立的随机源实例（与全局源互不影响）。
    /// 适用于需要多个互相隔离的随机序列的场景。
    /// </summary>
    /// <param name="seed">种子；传 0 则以时间做种</param>
    public static Rng CreateRng(ulong seed = 0)
    {
        return new Rng(seed == 0 ? MakeTimeSeed() : seed);
    }

    private static ulong MakeTimeSeed()
    {
        // 结合高精度计时与时间戳，尽量降低同一帧内重复的概率。
        ulong s = (ulong)DateTime.UtcNow.Ticks;
        s ^= (ulong)Environment.TickCount * 0x9E3779B97F4A7C15UL;
        return s == 0 ? 1UL : s;
    }

    #endregion

    #region Global Convenience API

    /// <summary>
    /// 返回 [0, 1) 区间内的随机双精度浮点数。
    /// </summary>
    public static double NextDouble() => _global.NextDouble();

    /// <summary>
    /// 返回 [0f, 1f) 区间内的随机单精度浮点数。
    /// </summary>
    public static float NextFloat() => _global.NextFloat();

    /// <summary>
    /// 返回 [minInclusive, maxExclusive) 区间内的随机整数。
    /// </summary>
    public static int Range(int minInclusive, int maxExclusive) => _global.Range(minInclusive, maxExclusive);

    /// <summary>
    /// 返回 [minInclusive, maxInclusive] 区间内的随机浮点数（闭区间）。
    /// </summary>
    public static float Range(float minInclusive, float maxInclusive) => _global.Range(minInclusive, maxInclusive);

    /// <summary>
    /// 以指定概率返回 true。
    /// </summary>
    /// <param name="probability">触发概率，取值 [0, 1]</param>
    public static bool Chance(float probability) => _global.Chance(probability);

    /// <summary>
    /// 从列表中随机取一个元素。
    /// </summary>
    public static T Pick<T>(IReadOnlyList<T> list) => _global.Pick(list);

    /// <summary>
    /// 使用 Fisher-Yates 算法就地洗牌。
    /// </summary>
    public static void Shuffle<T>(IList<T> list) => _global.Shuffle(list);

    /// <summary>
    /// 按权重随机抽取一个索引（权重越大越容易被抽中）。
    /// </summary>
    /// <returns>命中的索引；若权重全为 0 或列表为空返回 -1。</returns>
    public static int WeightedIndex(IReadOnlyList<float> weights) => _global.WeightedIndex(weights);

    #endregion

    #region PRD (Pseudo Random Distribution)

    /// <summary>
    /// 计算 PRD（伪随机分布）中，为使实际期望概率等于 <paramref name="expectedChance"/>
    /// 所需的增量常数 C。每次未触发时命中概率累加 C，触发后重置。
    /// 结果可缓存后配合 <see cref="PrdState"/> 使用。
    /// </summary>
    /// <param name="expectedChance">期望的平均触发概率，取值 (0, 1]</param>
    public static float PrdConstant(float expectedChance)
    {
        if (expectedChance <= 0f) return 0f;
        if (expectedChance >= 1f) return 1f;

        // 通过二分法迭代求解 C，使其对应的期望概率逼近 expectedChance。
        float cUpper = expectedChance;
        float cLower = 0f;
        float cMid = 0f;
        float cLast = 1f;

        while (cMid != cLast)
        {
            cLast = cMid;
            cMid = (cUpper + cLower) * 0.5f;
            if (PrdChanceToExpected(cMid) > expectedChance)
                cUpper = cMid;
            else
                cLower = cMid;
        }

        return cMid;
    }

    // 由增量常数 C 反推其对应的平均触发概率。
    private static float PrdChanceToExpected(float c)
    {
        float sumNumerator = 0f;
        float sumDenominator = 0f;
        int maxFail = (int)Math.Ceiling(1f / c);

        float pProcOnN;
        float pThisAttempt;
        float pAlreadyFailed = 1f;

        for (int n = 1; n <= maxFail; n++)
        {
            pProcOnN = Math.Min(1f, n * c) * pAlreadyFailed;
            pAlreadyFailed -= pProcOnN;

            pThisAttempt = n * pProcOnN;
            sumNumerator += pThisAttempt;
            sumDenominator += pProcOnN;
        }

        return sumDenominator <= 0f ? 0f : 1f / (sumNumerator / sumDenominator);
    }

    #endregion

    /// <summary>
    /// 确定性伪随机数生成器实例，基于 SplitMix64 播种的 xorshift128+ 算法，
    /// 相同种子在任何平台都会产生相同的随机序列。
    /// </summary>
    public sealed class Rng
    {
        private ulong _s0;
        private ulong _s1;

        /// <summary>
        /// 获取创建该随机源时所使用的种子。
        /// </summary>
        public ulong Seed { get; }

        public Rng(ulong seed)
        {
            if (seed == 0) seed = 1UL;
            Seed = seed;
            // 用 SplitMix64 从单个种子扩展出两个非零状态（会消耗局部变量 seed）。
            _s0 = SplitMix64(ref seed);
            _s1 = SplitMix64(ref seed);
            if (_s0 == 0 && _s1 == 0) _s1 = 1UL;
        }

        /// <summary>
        /// 生成下一个 64 位无符号随机整数（xorshift128+）。
        /// </summary>
        public ulong NextULong()
        {
            ulong x = _s0;
            ulong y = _s1;
            _s0 = y;
            x ^= x << 23;
            _s1 = x ^ y ^ (x >> 17) ^ (y >> 26);
            return _s1 + y;
        }

        /// <summary>
        /// 返回 [0, 1) 区间内的随机双精度浮点数。
        /// </summary>
        public double NextDouble()
        {
            // 取高 53 位映射到 [0,1)，保证均匀分布。
            return (NextULong() >> 11) * (1.0 / 9007199254740992.0);
        }

        /// <summary>
        /// 返回 [0f, 1f) 区间内的随机单精度浮点数。
        /// </summary>
        public float NextFloat()
        {
            return (float)((NextULong() >> 40) * (1.0 / 16777216.0));
        }

        /// <summary>
        /// 返回 [minInclusive, maxExclusive) 区间内的随机整数。
        /// </summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (minInclusive >= maxExclusive)
                return minInclusive;

            ulong range = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)(NextULong() % range));
        }

        /// <summary>
        /// 返回 [minInclusive, maxInclusive] 区间内的随机浮点数（闭区间）。
        /// </summary>
        public float Range(float minInclusive, float maxInclusive)
        {
            if (minInclusive >= maxInclusive)
                return minInclusive;
            return minInclusive + (maxInclusive - minInclusive) * NextFloat();
        }

        /// <summary>
        /// 以指定概率返回 true。
        /// </summary>
        /// <param name="probability">触发概率，取值 [0, 1]</param>
        public bool Chance(float probability)
        {
            if (probability <= 0f) return false;
            if (probability >= 1f) return true;
            return NextFloat() < probability;
        }

        /// <summary>
        /// 从列表中随机取一个元素。
        /// </summary>
        /// <exception cref="ArgumentException">当列表为空时抛出</exception>
        public T Pick<T>(IReadOnlyList<T> list)
        {
            if (list == null || list.Count == 0)
                throw new ArgumentException("Cannot pick from a null or empty list.");
            return list[Range(0, list.Count)];
        }

        /// <summary>
        /// 使用 Fisher-Yates 算法就地洗牌。
        /// </summary>
        public void Shuffle<T>(IList<T> list)
        {
            if (list == null) return;
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        /// <summary>
        /// 按权重随机抽取一个索引（权重越大越容易被抽中）。
        /// </summary>
        /// <returns>命中的索引；若权重全为 0 或列表为空返回 -1。</returns>
        public int WeightedIndex(IReadOnlyList<float> weights)
        {
            if (weights == null || weights.Count == 0)
                return -1;

            float total = 0f;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] > 0f)
                    total += weights[i];
            }

            if (total <= 0f)
                return -1;

            float roll = NextFloat() * total;
            for (int i = 0; i < weights.Count; i++)
            {
                if (weights[i] <= 0f) continue;
                roll -= weights[i];
                if (roll < 0f)
                    return i;
            }

            // 浮点误差兜底：返回最后一个有效权重的索引。
            for (int i = weights.Count - 1; i >= 0; i--)
            {
                if (weights[i] > 0f)
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// 基于 PRD（伪随机分布）判定是否触发，并更新累计状态。
        /// 相比朴素随机，可避免长时间连续不触发或连续触发的极端情况。
        /// </summary>
        /// <param name="state">调用方持有的累计状态（首次传入默认值即可）</param>
        /// <param name="constant">由 <see cref="PrdConstant"/> 计算出的增量常数 C</param>
        /// <returns>本次是否触发</returns>
        public bool ChancePrd(ref PrdState state, float constant)
        {
            state.FailCount++;
            float currentChance = constant * state.FailCount;
            if (NextFloat() < currentChance)
            {
                state.FailCount = 0;
                return true;
            }
            return false;
        }

        // SplitMix64：将单个种子高质量地扩展为多个状态字。
        private static ulong SplitMix64(ref ulong state)
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>
    /// PRD 累计状态，记录自上次触发以来的连续失败次数。
    /// 每个独立的伪随机事件（如某个技能的暴击）应持有一份自己的状态。
    /// </summary>
    public struct PrdState
    {
        /// <summary>自上次成功触发以来的连续失败次数。</summary>
        public int FailCount;
    }
}

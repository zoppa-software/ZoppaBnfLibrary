namespace Ebnf;

/// <summary>シミュレーションやテンプレート用の擬似乱数を生成します。</summary>
public static class RandomNumbers
{
#if NETSTANDARD2_0
    private static readonly Random Generator = new();
#endif

    /// <summary>最小値と最大値を含む範囲から整数を 1 個返します。</summary>
    public static int Next(int min, int max)
    {
        if (min > max) throw new ArgumentOutOfRangeException(nameof(max));
#if NETSTANDARD2_0
        lock (Generator)
        {
            if (max < int.MaxValue) return Generator.Next(min, max + 1);
            // 上限を 1 増やせない場合は、範囲全体を 1 ずらす。
            if (min > int.MinValue) return Generator.Next(min - 1, max) + 1;
            var bytes = new byte[sizeof(int)];
            Generator.NextBytes(bytes);
            return BitConverter.ToInt32(bytes, 0);
        }
#else
        return (int)Random.Shared.NextInt64(min, (long)max + 1);
#endif
    }

    /// <summary>両端を含む範囲から重複を許して生成します。列挙するたびに再抽選します。</summary>
    public static IEnumerable<int> Next(int min, int max, int count)
    {
        if (min > max) throw new ArgumentOutOfRangeException(nameof(max));
        return Enumerable.Range(0, count).Select(_ => Next(min, max));
    }
}

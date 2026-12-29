namespace Mixiang.Rules;

/// <summary>
/// JS <c>String.prototype.localeCompare</c>（Node v26.13.0 / en-US 默认 ICU 排序）在 ASCII 标识符上的确定性对照。
/// 实现 ICU 默认“主权重（忽略大小写的字母序，标点/数字/字母分档）→ 次权重（本项目 ASCII 不含变音符）→ 三级权重（小写先于大写）”
/// 的比较顺序；用于规则 ID、fireId 顺序、事件同批排序与规范化键排序，避免把 Node 的 localeCompare 误当 Ordinal。
/// 非 ASCII 字符按码点排在 ASCII 之后作为确定性回退（当前 v1 夹具与混合大小写变体 ID 均为 ASCII）。
/// </summary>
public static class JsCollation
{
    // Node v26.13.0 / en-US 下 ASCII 可打印字符的主权重分档（大小写字母共享主权重，由三级权重区分小写/大写）。
    private static readonly int[] PunctuationPrimaryOrder =
    [
        32, 95, 45, 44, 59, 58, 33, 63, 46, 39, 34, 40, 41, 91, 93, 123, 125, 64, 42, 47, 92,
        38, 35, 37, 96, 94, 43, 60, 61, 62, 124, 126, 36,
    ];

    private static readonly int[] AsciiPrimary = BuildAsciiPrimary();

    private static int[] BuildAsciiPrimary()
    {
        var table = new int[128];
        for (var i = 0; i < table.Length; i++) table[i] = 1000 + i;
        var rank = 0;
        foreach (var c in PunctuationPrimaryOrder) table[c] = rank++;
        for (var c = '0'; c <= '9'; c++) table[c] = rank++;
        for (var i = 0; i < 26; i++)
        {
            table['a' + i] = rank;
            table['A' + i] = rank;
            rank++;
        }
        return table;
    }

    private static int Primary(char c)
    {
        if (c < 128) return AsciiPrimary[c];
        return 1000 + c;
    }

    private static int Tertiary(char c)
    {
        if (c >= 'A' && c <= 'Z') return 1;
        return 0;
    }

    public static int Compare(string? a, string? b)
    {
        a ??= string.Empty;
        b ??= string.Empty;
        if (ReferenceEquals(a, b)) return 0;
        var minLen = Math.Min(a.Length, b.Length);
        // ICU 默认先比较整个字符串的主权重序列。
        for (var i = 0; i < minLen; i++)
        {
            var pa = Primary(a[i]);
            var pb = Primary(b[i]);
            if (pa != pb) return pa < pb ? -1 : 1;
        }
        if (a.Length != b.Length) return a.Length < b.Length ? -1 : 1;
        // 主权重全部相同（只可能是大小写差异）：再比较三级权重，小写先于大写。
        for (var i = 0; i < minLen; i++)
        {
            var ta = Tertiary(a[i]);
            var tb = Tertiary(b[i]);
            if (ta != tb) return ta < tb ? -1 : 1;
        }
        return 0;
    }

    public static IOrderedEnumerable<string> OrderBy(IEnumerable<string> values) => values.OrderBy(x => x, Comparer.Instance);

    public sealed class Comparer : IComparer<string>
    {
        public static readonly Comparer Instance = new();
        public int Compare(string? x, string? y) => JsCollation.Compare(x, y);
    }
}

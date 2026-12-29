using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mixiang.Rules;

/// <summary>
/// 与 TypeScript 侧 stableStringify/JSON.stringify 对齐的规范 JSON 写入器：
/// - 对象键按 UTF-16 码元序（Ordinal）递归排序；数组保持原顺序；
/// - 字符串只转义 "、\ 与 U+0000..U+001F 控制字符，非 ASCII（中文、≠、≥ 等）按字面 UTF-8 输出；
/// - 整数无小数点；当前 ResultHash 载荷只含整数/布尔/字符串/null，不依赖浮点格式。
/// </summary>
public static class StableJson
{
    public static string Stringify(JsonNode? node)
    {
        var sb = new StringBuilder();
        Write(sb, node);
        return sb.ToString();
    }

    public static string Sha256Hex(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
#if NETSTANDARD2_1
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(bytes);
        var sb = new StringBuilder(hash.Length * 2);
        foreach (var b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        return sb.ToString();
#else
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
#endif
    }

    private static void Write(StringBuilder sb, JsonNode? node)
    {
        if (node is null)
        {
            sb.Append("null");
            return;
        }
        switch (node)
        {
            case JsonObject obj:
            {
                sb.Append('{');
                var props = obj.ToList();
                props.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
                for (var i = 0; i < props.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteString(sb, props[i].Key);
                    sb.Append(':');
                    Write(sb, props[i].Value);
                }
                sb.Append('}');
                return;
            }
            case JsonArray arr:
            {
                sb.Append('[');
                for (var i = 0; i < arr.Count; i++)
                {
                    if (i > 0) sb.Append(',');
                    Write(sb, arr[i]);
                }
                sb.Append(']');
                return;
            }
            case JsonValue value:
            {
                WriteValue(sb, value);
                return;
            }
            default:
                throw new InvalidOperationException($"Unsupported JSON node: {node.GetType().Name}");
        }
    }

    private static void WriteValue(StringBuilder sb, JsonValue value)
    {
        switch (value.GetValueKind())
        {
            case JsonValueKind.String:
                WriteString(sb, value.GetValue<string>());
                return;
            case JsonValueKind.Number:
                if (value.TryGetValue<long>(out var l))
                {
                    sb.Append(l.ToString(CultureInfo.InvariantCulture));
                    return;
                }
                if (value.TryGetValue<int>(out var i))
                {
                    sb.Append(i.ToString(CultureInfo.InvariantCulture));
                    return;
                }
                if (value.TryGetValue<decimal>(out var dec) && dec == decimal.Truncate(dec) && dec >= long.MinValue && dec <= long.MaxValue)
                {
                    sb.Append(decimal.Truncate(dec).ToString("0", CultureInfo.InvariantCulture));
                    return;
                }
                sb.Append(FormatJsNumber(value.GetValue<double>()));
                return;
            case JsonValueKind.True:
                sb.Append("true");
                return;
            case JsonValueKind.False:
                sb.Append("false");
                return;
            case JsonValueKind.Null:
                sb.Append("null");
                return;
            default:
                throw new InvalidOperationException($"Unsupported JSON value kind: {value.GetValueKind()}");
        }
    }

    /// <summary>JS JSON.stringify 对字符串的转义规则；非 ASCII 不转义，也不转义 /。</summary>
    public static void WriteString(StringBuilder sb, string text)
    {
        sb.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20)
                    {
                        sb.Append("\\u");
                        sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }
                    break;
            }
        }
        sb.Append('"');
    }

    /// <summary>
    /// 最短往返十进制；仅用于调试/非哈希字段。ResultHash 载荷不含浮点。
    /// 将 .NET 的 E-08 规范化为 JS 风格 e-8（保留正指数的 +）。
    /// </summary>
    public static string FormatJsNumber(double d)
    {
        if (double.IsNaN(d) || double.IsInfinity(d))
        {
            throw new ArgumentOutOfRangeException(nameof(d), "JSON 不支持 NaN/Infinity");
        }
        if (d == 0) return "0";
        var s = d.ToString("R", CultureInfo.InvariantCulture);
        var eIdx = s.IndexOfAny(['e', 'E']);
        if (eIdx < 0) return s;
        var mantissa = s[..eIdx];
        var exp = int.Parse(s[(eIdx + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        var sign = exp >= 0 ? "+" : "-";
        return $"{mantissa}e{sign}{Math.Abs(exp)}";
    }
}

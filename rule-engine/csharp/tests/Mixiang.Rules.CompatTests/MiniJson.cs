using System.Globalization;
using System.Text;

namespace Mixiang.Rules.Compat;

/// <summary>
/// Minimal JSON reader for lock/assets metadata used by the compatibility launcher.
/// Kept independent of System.Text.Json so the launcher process never loads the
/// .NET 10 shared-framework JSON assembly before/while checking the closure.
/// </summary>
internal static class MiniJson
{
    public static Dictionary<string, object?> ParseObjectFile(string path)
    {
        var parsed = Parse(File.ReadAllText(path));
        return parsed as Dictionary<string, object?>
            ?? throw new FormatException($"JSON 根不是对象: {path}");
    }

    public static object? Parse(string text)
    {
        var index = 0;
        var value = ParseValue(text, ref index);
        SkipWhitespace(text, ref index);
        if (index != text.Length) throw new FormatException($"JSON 尾部有多余内容: offset={index}");
        return value;
    }

    private static object? ParseValue(string text, ref int index)
    {
        SkipWhitespace(text, ref index);
        if (index >= text.Length) throw new FormatException("JSON 意外结束");
        return text[index] switch
        {
            '{' => ParseObject(text, ref index),
            '[' => ParseArray(text, ref index),
            '"' => ParseString(text, ref index),
            't' => ParseLiteral(text, ref index, "true", true),
            'f' => ParseLiteral(text, ref index, "false", false),
            'n' => ParseLiteral(text, ref index, "null", null),
            _ => ParseNumber(text, ref index),
        };
    }

    private static Dictionary<string, object?> ParseObject(string text, ref int index)
    {
        index++; // {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        SkipWhitespace(text, ref index);
        if (index < text.Length && text[index] == '}') { index++; return result; }
        while (true)
        {
            SkipWhitespace(text, ref index);
            if (index >= text.Length || text[index] != '"') throw new FormatException($"JSON 对象键不是字符串: offset={index}");
            var key = ParseString(text, ref index);
            SkipWhitespace(text, ref index);
            if (index >= text.Length || text[index] != ':') throw new FormatException($"JSON 对象缺少冒号: offset={index}");
            index++;
            result[key] = ParseValue(text, ref index);
            SkipWhitespace(text, ref index);
            if (index >= text.Length) throw new FormatException("JSON 对象未闭合");
            if (text[index] == ',') { index++; continue; }
            if (text[index] == '}') { index++; return result; }
            throw new FormatException($"JSON 对象分隔符错误: offset={index}");
        }
    }

    private static List<object?> ParseArray(string text, ref int index)
    {
        index++; // [
        var result = new List<object?>();
        SkipWhitespace(text, ref index);
        if (index < text.Length && text[index] == ']') { index++; return result; }
        while (true)
        {
            result.Add(ParseValue(text, ref index));
            SkipWhitespace(text, ref index);
            if (index >= text.Length) throw new FormatException("JSON 数组未闭合");
            if (text[index] == ',') { index++; continue; }
            if (text[index] == ']') { index++; return result; }
            throw new FormatException($"JSON 数组分隔符错误: offset={index}");
        }
    }

    private static string ParseString(string text, ref int index)
    {
        index++; // opening quote
        var builder = new StringBuilder();
        while (index < text.Length)
        {
            var ch = text[index++];
            if (ch == '"') return builder.ToString();
            if (ch != '\\') { builder.Append(ch); continue; }
            if (index >= text.Length) break;
            var esc = text[index++];
            switch (esc)
            {
                case '"': builder.Append('"'); break;
                case '\\': builder.Append('\\'); break;
                case '/': builder.Append('/'); break;
                case 'b': builder.Append('\b'); break;
                case 'f': builder.Append('\f'); break;
                case 'n': builder.Append('\n'); break;
                case 'r': builder.Append('\r'); break;
                case 't': builder.Append('\t'); break;
                case 'u':
                    if (index + 4 > text.Length) throw new FormatException("JSON \\u 转义不完整");
                    builder.Append((char)int.Parse(text.AsSpan(index, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    index += 4;
                    break;
                default: throw new FormatException($"未知 JSON 转义: \\{esc}");
            }
        }
        throw new FormatException("JSON 字符串未闭合");
    }

    private static object? ParseLiteral(string text, ref int index, string literal, object? value)
    {
        if (index + literal.Length > text.Length || string.CompareOrdinal(text, index, literal, 0, literal.Length) != 0)
            throw new FormatException($"JSON 字面量错误: offset={index}");
        index += literal.Length;
        return value;
    }

    private static double ParseNumber(string text, ref int index)
    {
        var start = index;
        while (index < text.Length && (char.IsDigit(text[index]) || text[index] is '-' or '+' or '.' or 'e' or 'E')) index++;
        if (start == index) throw new FormatException($"JSON 值错误: offset={index}");
        return double.Parse(text.AsSpan(start, index - start), NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private static void SkipWhitespace(string text, ref int index)
    {
        while (index < text.Length && text[index] is ' ' or '\t' or '\r' or '\n') index++;
    }
}

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mixiang.Rules;

public sealed class FieldDiff
{
    public required string Path { get; init; }
    public required string Kind { get; init; }
    public string Expected { get; init; } = string.Empty;
    public string Actual { get; init; } = string.Empty;
    public required string Message { get; init; }
}

public sealed class CompareOptions
{
    public double CupPosePositionTolerance { get; init; }
    public double CupPoseQuaternionTolerance { get; init; }
    public List<FieldDiff> Diffs { get; } = [];
    public int Checked { get; set; }
}

public sealed class CompareResult
{
    public List<FieldDiff> Diffs { get; init; } = [];
    public int Checked { get; init; }
    public bool Ok => Diffs.Count == 0;
}

/// <summary>
/// 字段级深度比对器：字符串/布尔/null/整数/对象键集合/数组顺序全部精确比较；
/// 仅 cupPoses.cup.NN.basePosition/baseQuaternion 分量使用绝对浮点容差（|expected-actual| <= tol）。
/// 输出 JSON 路径，如 $.cases[0].steps[0].expect.goal.completion。
/// </summary>
public static class JsonComparer
{
    /// <summary>JsonNode 数字可能是 int/long/double（来自解析或构造）；统一按 double 精确读出。</summary>
    public static double AsDouble(JsonNode node)
    {
        if (node is JsonValue v)
        {
            if (v.TryGetValue<double>(out var d)) return d;
            if (v.TryGetValue<long>(out var l)) return l;
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<decimal>(out var dec)) return (double)dec;
        }
        return double.Parse(node.ToJsonString(), CultureInfo.InvariantCulture);
    }

    private static readonly Regex PosePathRegexInstance = new(
        @"(?:^|\.)cupPoses\.cup\.\d+\.(basePosition|baseQuaternion)\[\d+\]$",
        RegexOptions.CultureInvariant);

    private static Regex PosePathRegex() => PosePathRegexInstance;

    public static double ToleranceFor(string path, CompareOptions options)
    {
        var match = PosePathRegex().Match(path);
        if (!match.Success) return 0;
        return match.Groups[1].Value == "basePosition"
            ? options.CupPosePositionTolerance
            : options.CupPoseQuaternionTolerance;
    }

    public static CompareResult Compare(JsonNode? expected, JsonNode? actual, string path, double cupPosePositionTolerance, double cupPoseQuaternionTolerance)
    {
        var options = new CompareOptions
        {
            CupPosePositionTolerance = cupPosePositionTolerance,
            CupPoseQuaternionTolerance = cupPoseQuaternionTolerance,
        };
        CompareInner(expected, actual, path, options);
        return new CompareResult { Diffs = options.Diffs, Checked = options.Checked };
    }

    private static void Push(CompareOptions options, string path, string kind, string expected, string actual, string message)
    {
        options.Diffs.Add(new FieldDiff
        {
            Path = path,
            Kind = kind,
            Expected = expected,
            Actual = actual,
            Message = message,
        });
    }

    private static string Preview(JsonNode? node)
    {
        if (node is null) return "null";
        var text = node.ToJsonString();
        return text.Length > 240 ? text[..237] + "..." : text;
    }

    private static string TypeName(JsonNode? node)
    {
        if (node is null) return "null";
        if (node is JsonObject) return "object";
        if (node is JsonArray) return "array";
        var kind = node.GetValueKind();
        return kind switch
        {
            JsonValueKind.String => "string",
            JsonValueKind.Number => "number",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            JsonValueKind.Null => "null",
            _ => "unknown",
        };
    }

    private static void CompareInner(JsonNode? expected, JsonNode? actual, string path, CompareOptions options)
    {
        if (expected is JsonArray expectedArray)
        {
            if (actual is not JsonArray actualArray)
            {
                Push(options, path, "type", TypeName(expected), TypeName(actual), $"类型不一致：expected={TypeName(expected)} actual={TypeName(actual)}");
                options.Checked += 1;
                return;
            }
            if (expectedArray.Count != actualArray.Count)
            {
                Push(options, path, "array-length", Preview(expected), Preview(actual),
                    $"数组长度不一致：expected={expectedArray.Count} actual={actualArray.Count}");
            }
            var common = Math.Min(expectedArray.Count, actualArray.Count);
            for (var i = 0; i < common; i++)
            {
                CompareInner(expectedArray[i], actualArray[i], $"{path}[{i}]", options);
            }
            for (var i = common; i < expectedArray.Count; i++)
            {
                Push(options, $"{path}[{i}]", "missing", Preview(expectedArray[i]), "<missing>", "expected 字段存在但 actual 缺失");
                options.Checked += 1;
            }
            for (var i = common; i < actualArray.Count; i++)
            {
                Push(options, $"{path}[{i}]", "unexpected", "<missing>", Preview(actualArray[i]), "actual 多出 expected 中不存在的字段");
                options.Checked += 1;
            }
            return;
        }

        if (expected is JsonObject expectedObject)
        {
            if (actual is not JsonObject actualObject)
            {
                Push(options, path, "type", TypeName(expected), TypeName(actual), $"类型不一致：expected={TypeName(expected)} actual={TypeName(actual)}");
                options.Checked += 1;
                return;
            }
            var keys = expectedObject.Select(kv => kv.Key)
                .Concat(actualObject.Select(kv => kv.Key))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToList();
            foreach (var key in keys)
            {
                var childPath = $"{path}.{key}";
                var hasExpected = expectedObject.TryGetPropertyValue(key, out var expectedValue);
                var hasActual = actualObject.TryGetPropertyValue(key, out var actualValue);
                if (!hasExpected)
                {
                    Push(options, childPath, "unexpected", "<missing>", Preview(actualValue), "actual 多出 expected 中不存在的字段");
                    options.Checked += 1;
                }
                else if (!hasActual)
                {
                    Push(options, childPath, "missing", Preview(expectedValue), "<missing>", "expected 字段存在但 actual 缺失");
                    options.Checked += 1;
                }
                else
                {
                    CompareInner(expectedValue, actualValue, childPath, options);
                }
            }
            return;
        }

        options.Checked += 1;
        if (expected is null || actual is null)
        {
            if (expected is null && actual is null) return;
            var expectedText = Preview(expected);
            var actualText = Preview(actual);
            Push(options, path, "type", TypeName(expected), TypeName(actual), $"类型不一致：expected={TypeName(expected)} actual={TypeName(actual)}");
            return;
        }

        var expectedKind = expected.GetValueKind();
        var actualKind = actual.GetValueKind();
        if (expectedKind == JsonValueKind.Number && actualKind == JsonValueKind.Number)
        {
            var e = AsDouble(expected);
            var a = AsDouble(actual);
            var tolerance = ToleranceFor(path, options);
            if (double.IsFinite(tolerance) && tolerance > 0)
            {
                var delta = Math.Abs(e - a);
                if (delta > tolerance)
                {
                    Push(options, path, "value", Preview(expected), Preview(actual),
                        $"值不一致：expected={Preview(expected)} actual={Preview(actual)}（超出容差 {tolerance.ToString("R", CultureInfo.InvariantCulture)}，差值 {delta.ToString("R", CultureInfo.InvariantCulture)}）");
                }
                return;
            }
            if (e != a)
            {
                Push(options, path, "value", Preview(expected), Preview(actual), $"值不一致：expected={Preview(expected)} actual={Preview(actual)}");
            }
            return;
        }

        var expectedBool = expectedKind is JsonValueKind.True or JsonValueKind.False;
        var actualBool = actualKind is JsonValueKind.True or JsonValueKind.False;
        if (expectedBool && actualBool)
        {
            if (expected.GetValue<bool>() != actual.GetValue<bool>())
            {
                Push(options, path, "value", Preview(expected), Preview(actual), $"值不一致：expected={Preview(expected)} actual={Preview(actual)}");
            }
            return;
        }
        if (expectedKind != actualKind)
        {
            Push(options, path, "type", TypeName(expected), TypeName(actual), $"类型不一致：expected={TypeName(expected)} actual={TypeName(actual)}");
            return;
        }

        var same = expectedKind switch
        {
            JsonValueKind.String => expected.GetValue<string>() == actual.GetValue<string>(),
            JsonValueKind.Null => true,
            _ => Preview(expected) == Preview(actual),
        };
        if (!same)
        {
            Push(options, path, "value", Preview(expected), Preview(actual), $"值不一致：expected={Preview(expected)} actual={Preview(actual)}");
        }
    }
}

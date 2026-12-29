using System.Text.Json.Nodes;

namespace Mixiang.Rules;

public sealed class CupSpec
{
    public required string Id { get; init; }
    public string? NodeName { get; init; }
    public required double[] Rest { get; init; }
    public required double[] Position { get; init; }
    public required double[] RotationXYZW { get; init; }
}

/// <summary>
/// 只读加载冻结的 nodes.json（rest/rotationXYZW），并实现与 three3d-core.js 一致的杯基准位姿逻辑。
/// </summary>
public sealed class PoseManifest
{
    public const double RaiseLift = 0.385;
    public const double AnomalyLift = 0.34;
    public const double AnomalyBob = 0.05;
    public const double AnomalySwayX = 0.03;
    public const double AnomalySwayZ = 0.025;

    private readonly Dictionary<string, CupSpec> _byId;

    private PoseManifest(Dictionary<string, CupSpec> byId) => _byId = byId;

    public CupSpec Get(string id)
    {
        if (!_byId.TryGetValue(id, out var spec)) throw new KeyNotFoundException($"nodes.json 缺少杯子节点：{id}");
        return spec;
    }

    public static PoseManifest Load(string manifestPath)
    {
        var root = JsonNode.Parse(File.ReadAllText(manifestPath)) as JsonObject
            ?? throw new FormatException("nodes.json 顶层不是对象");
        var nodes = root["nodes"] as JsonObject ?? throw new FormatException("nodes.json 缺少 nodes");
        var byId = new Dictionary<string, CupSpec>(StringComparer.Ordinal);
        foreach (var (nodeName, node) in nodes)
        {
            if (node is not JsonObject spec) continue;
            var id = spec["id"]?.GetValue<string>();
            if (string.IsNullOrEmpty(id)) continue;
            var rest = (spec["rest"] ?? spec["position"])!.AsArray().Select(x => x!.GetValue<double>()).ToArray();
            var position = spec["position"]!.AsArray().Select(x => x!.GetValue<double>()).ToArray();
            var rotation = spec["rotationXYZW"]!.AsArray().Select(x => x!.GetValue<double>()).ToArray();
            byId[id] = new CupSpec
            {
                Id = id,
                NodeName = nodeName,
                Rest = rest,
                Position = position,
                RotationXYZW = rotation,
            };
        }
        return new PoseManifest(byId);
    }

    public sealed class CupDescription
    {
        public required string Id { get; init; }
        public bool Exists { get; init; }
        public bool Raised { get; init; }
        public string? Owner { get; init; }
        public string? SeatId { get; init; }
        public string? Occupant { get; init; }
        public bool Anomaly { get; init; }
    }

    /// <summary>从当前世界与轮次推导杯子的逻辑状态；无主悬空只在开轮后、cup.06 无主且未举起时成立。</summary>
    public static CupDescription DescribeWorldCup(WorldState world, int round, string cupId)
    {
        world.Objects.TryGetValue(cupId, out var obj);
        var owner = world.Relations.Belongs.TryGetValue(cupId, out var o) ? o : null;
        string? seatId = null;
        if (world.Relations.Corresponds.TryGetValue(cupId, out var corr))
        {
            seatId = corr.FirstOrDefault(x => world.Objects.TryGetValue(x, out var so) && so.Type == "Seat");
        }
        string? occupant = null;
        if (seatId is not null)
        {
            occupant = world.Relations.SeatedAt.Keys
                .OrderBy(k => k, StringComparer.Ordinal)
                .FirstOrDefault(g => world.Relations.SeatedAt[g] == seatId);
        }
        var exists = obj is not null && obj.Exists;
        var raised = obj is not null && obj.Raised;
        var anomaly = exists && cupId == "cup.06" && !raised && owner is null && round > 0;
        return new CupDescription
        {
            Id = cupId,
            Exists = exists,
            Raised = raised,
            Owner = owner,
            SeatId = seatId,
            Occupant = occupant,
            Anomaly = anomaly,
        };
    }

    public static string CupPhaseLabel(CupDescription desc)
    {
        if (!desc.Exists) return "不存在";
        if (desc.Anomaly) return "悬空异常（无主）";
        if (desc.Raised) return "已举杯";
        if (desc.Owner is not null) return "已落碟";
        return "初态落碟";
    }

    /// <summary>规范基准姿态：杯底中心 rest；举起时 y + 0.385；cup.06 未举起清除倾斜，其余保留各自朝向。</summary>
    public (double[] Position, double[] Quaternion) ComputeBasePose(string cupId, bool raised)
    {
        var spec = Get(cupId);
        var position = (double[])spec.Rest.Clone();
        var quaternion = (double[])spec.RotationXYZW.Clone();
        if (cupId == "cup.06" && !raised)
        {
            quaternion[0] = 0;
            quaternion[1] = 0;
            quaternion[2] = 0;
            quaternion[3] = 1;
        }
        if (raised) position[1] += RaiseLift;
        return (position, quaternion);
    }
}

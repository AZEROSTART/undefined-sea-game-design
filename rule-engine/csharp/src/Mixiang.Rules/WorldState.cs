using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mixiang.Rules;

public static class Vocabulary
{
    public static readonly string[] EventKinds =
    [
        "RoundStarted", "BellRung", "ObserveStarted", "RaiseSucceeded", "AllSeatedRaised", "Leave",
    ];

    /// <summary>顺序即同批事件排序优先级（与 replay/spec.ts TRUSTED_EVENT_PRIORITY 一致）。</summary>
    public static readonly IReadOnlyDictionary<string, int> EventPriority = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["RoundStarted"] = 0,
        ["ObserveStarted"] = 0,
        ["BellRung"] = 1,
        ["RaiseSucceeded"] = 2,
        ["AllSeatedRaised"] = 3,
        ["Leave"] = 4,
    };

    public static readonly string[] CupIds = ["cup.01", "cup.02", "cup.03", "cup.04", "cup.05", "cup.06"];
}

public sealed class WorldObject
{
    public required string Id { get; init; }
    public required string Type { get; init; }
    public bool Exists { get; set; } = true;
    public bool Visible { get; set; } = true;
    public List<string> Identities { get; set; } = [];
    public bool Raised { get; set; }
    public string? Name { get; set; }
    public int? RoundRingCount { get; set; }
    public int? TotalRingCount { get; set; }
    public int? DelayTicks { get; set; }
    public string? AnchorSeatId { get; set; }

    public WorldObject Clone() => new()
    {
        Id = Id,
        Type = Type,
        Exists = Exists,
        Visible = Visible,
        Identities = [.. Identities],
        Raised = Raised,
        Name = Name,
        RoundRingCount = RoundRingCount,
        TotalRingCount = TotalRingCount,
        DelayTicks = DelayTicks,
        AnchorSeatId = AnchorSeatId,
    };

    public JsonObject ToJson()
    {
        var o = new JsonObject
        {
            ["id"] = Id,
            ["type"] = Type,
            ["exists"] = Exists,
            ["visible"] = Visible,
            ["identities"] = new JsonArray(Identities.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["raised"] = Raised,
        };
        if (Name is not null) o["name"] = Name;
        if (RoundRingCount is not null) o["roundRingCount"] = RoundRingCount.Value;
        if (TotalRingCount is not null) o["totalRingCount"] = TotalRingCount.Value;
        if (DelayTicks is not null) o["delayTicks"] = DelayTicks.Value;
        if (AnchorSeatId is not null) o["anchorSeatId"] = AnchorSeatId;
        return o;
    }
}

public sealed class Relations
{
    public Dictionary<string, string> Belongs { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> SeatedAt { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Follows { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Facing { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Observes { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Reflects { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, List<string>> Corresponds { get; set; } = new(StringComparer.Ordinal);

    public Relations Clone() => new()
    {
        Belongs = new Dictionary<string, string>(Belongs, StringComparer.Ordinal),
        SeatedAt = new Dictionary<string, string>(SeatedAt, StringComparer.Ordinal),
        Follows = new Dictionary<string, string>(Follows, StringComparer.Ordinal),
        Facing = new Dictionary<string, string>(Facing, StringComparer.Ordinal),
        Observes = new Dictionary<string, string>(Observes, StringComparer.Ordinal),
        Reflects = new Dictionary<string, string>(Reflects, StringComparer.Ordinal),
        Corresponds = Corresponds.ToDictionary(kv => kv.Key, kv => kv.Value.ToList(), StringComparer.Ordinal),
    };
}

public sealed class RaiseRecord
{
    public required string GuestId { get; init; }
    public required string SeatId { get; init; }
    public required string CupId { get; init; }
    public RaiseRecord Clone() => new() { GuestId = GuestId, SeatId = SeatId, CupId = CupId };
    public JsonObject ToJson() => new() { ["guestId"] = GuestId, ["seatId"] = SeatId, ["cupId"] = CupId };
}

public sealed class LegalLeaveRecord
{
    public required string SeatId { get; init; }
    public required string GuestId { get; init; }
    public required string IssuerRuleId { get; init; }
    public LegalLeaveRecord Clone() => new() { SeatId = SeatId, GuestId = GuestId, IssuerRuleId = IssuerRuleId };
    public JsonObject ToJson() => new() { ["seatId"] = SeatId, ["guestId"] = GuestId, ["issuerRuleId"] = IssuerRuleId };
}

public sealed class RoundStats
{
    public List<RaiseRecord> RaiseRecords { get; set; } = [];
    public List<LegalLeaveRecord> LegalLeaves { get; set; } = [];
    public Dictionary<string, int> EventCounts { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> Streaks { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, int> Cumulative { get; set; } = new(StringComparer.Ordinal);

    public static RoundStats Empty() => new();

    public RoundStats Clone() => new()
    {
        RaiseRecords = RaiseRecords.Select(r => r.Clone()).ToList(),
        LegalLeaves = LegalLeaves.Select(r => r.Clone()).ToList(),
        EventCounts = new Dictionary<string, int>(EventCounts, StringComparer.Ordinal),
        Streaks = new Dictionary<string, int>(Streaks, StringComparer.Ordinal),
        Cumulative = new Dictionary<string, int>(Cumulative, StringComparer.Ordinal),
    };
}

public sealed class ProofTags
{
    public bool Tie { get; set; }
    public bool Follow { get; set; }
    public bool Reflection { get; set; }
    public ProofTags Clone() => new() { Tie = Tie, Follow = Follow, Reflection = Reflection };
    public JsonObject ToJson()
    {
        var o = new JsonObject();
        if (Tie) o["tie"] = true;
        if (Follow) o["follow"] = true;
        if (Reflection) o["reflection"] = true;
        return o;
    }
}

public sealed class WorldState
{
    public Dictionary<string, WorldObject> Objects { get; set; } = new(StringComparer.Ordinal);
    public Relations Relations { get; set; } = new();
    public RoundStats RoundStats { get; set; } = new();
    public List<JsonNode?> Anomalies { get; set; } = [];
    public List<JsonNode?> Conflicts { get; set; } = [];
    public Dictionary<string, ProofTags> ProofTags { get; set; } = new(StringComparer.Ordinal);
    public List<string> ProofLedger { get; set; } = [];
    public Dictionary<string, string?> FrozenSeatPositions { get; set; } = new(StringComparer.Ordinal);
    public List<string> RingOrder { get; set; } = [];
    public string? FocusId { get; set; }

    public WorldState Clone()
    {
        var clone = new WorldState
        {
            Objects = Objects.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal),
            Relations = Relations.Clone(),
            RoundStats = RoundStats.Clone(),
            Anomalies = Anomalies.Select(a => a?.DeepClone()).ToList(),
            Conflicts = Conflicts.Select(c => c?.DeepClone()).ToList(),
            ProofTags = ProofTags.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal),
            ProofLedger = ProofLedger.ToList(),
            FrozenSeatPositions = new Dictionary<string, string?>(FrozenSeatPositions, StringComparer.Ordinal),
            RingOrder = RingOrder.ToList(),
            FocusId = FocusId,
        };
        return clone;
    }

    /// <summary>
    /// 当前世界模型对应的完整 JSON 形状（不做排序/归一化），用于 initialWorld 全树自洽校验：
    /// 任何被模型静默丢弃的字段（例如未知对象键）都会在原始夹具与重建世界之间形成字段差异。
    /// </summary>
    public JsonObject ToWorldJson()
    {
        var objects = new JsonObject();
        foreach (var (id, obj) in Objects)
        {
            objects[id] = obj.ToJson();
        }
        JsonObject StringMap(Dictionary<string, string> map)
        {
            var o = new JsonObject();
            foreach (var (key, value) in map) o[key] = value;
            return o;
        }
        JsonObject StringListMap(Dictionary<string, List<string>> map)
        {
            var o = new JsonObject();
            foreach (var (key, value) in map)
            {
                o[key] = new JsonArray(value.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
            }
            return o;
        }
        JsonObject IntMap(Dictionary<string, int> map)
        {
            var o = new JsonObject();
            foreach (var (key, value) in map) o[key] = value;
            return o;
        }
        var rel = new JsonObject
        {
            ["belongs"] = StringMap(Relations.Belongs),
            ["seatedAt"] = StringMap(Relations.SeatedAt),
            ["follows"] = StringMap(Relations.Follows),
            ["facing"] = StringMap(Relations.Facing),
            ["observes"] = StringMap(Relations.Observes),
            ["reflects"] = StringMap(Relations.Reflects),
            ["corresponds"] = StringListMap(Relations.Corresponds),
        };
        var stats = new JsonObject
        {
            ["raiseRecords"] = new JsonArray(RoundStats.RaiseRecords.Select(r => (JsonNode?)r.ToJson()).ToArray()),
            ["legalLeaves"] = new JsonArray(RoundStats.LegalLeaves.Select(r => (JsonNode?)r.ToJson()).ToArray()),
            ["eventCounts"] = IntMap(RoundStats.EventCounts),
            ["streaks"] = IntMap(RoundStats.Streaks),
            ["cumulative"] = IntMap(RoundStats.Cumulative),
        };
        var proofTags = new JsonObject();
        foreach (var (id, tags) in ProofTags) proofTags[id] = tags.ToJson();
        var frozen = new JsonObject();
        foreach (var (id, seat) in FrozenSeatPositions)
        {
            frozen[id] = seat is null ? null : JsonValue.Create(seat);
        }
        return new JsonObject
        {
            ["objects"] = objects,
            ["relations"] = rel,
            ["roundStats"] = stats,
            ["anomalies"] = new JsonArray(Anomalies.Select(a => a?.DeepClone()).ToArray()),
            ["conflicts"] = new JsonArray(Conflicts.Select(c => c?.DeepClone()).ToArray()),
            ["proofTags"] = proofTags,
            ["proofLedger"] = new JsonArray(ProofLedger.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["frozenSeatPositions"] = frozen,
            ["ringOrder"] = new JsonArray(RingOrder.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["focusId"] = FocusId is null ? null : JsonValue.Create(FocusId),
        };
    }

    public static WorldState FromJson(JsonObject root)
    {
        var world = new WorldState();
        foreach (var (id, node) in root["objects"]!.AsObject())
        {
            var o = node!.AsObject();
            world.Objects[id] = new WorldObject
            {
                Id = o["id"]!.GetValue<string>(),
                Type = o["type"]!.GetValue<string>(),
                Exists = o["exists"]?.GetValue<bool>() ?? true,
                Visible = o["visible"]?.GetValue<bool>() ?? true,
                Identities = (o["identities"]?.AsArray() ?? []).Select(x => x!.GetValue<string>()).ToList(),
                Raised = o["raised"]?.GetValue<bool>() ?? false,
                Name = OptionalString(o, "name"),
                RoundRingCount = OptionalInt(o, "roundRingCount"),
                TotalRingCount = OptionalInt(o, "totalRingCount"),
                DelayTicks = OptionalInt(o, "delayTicks"),
                AnchorSeatId = OptionalString(o, "anchorSeatId"),
            };
        }
        var rel = root["relations"]!.AsObject();
        world.Relations = new Relations
        {
            Belongs = ReadStringMap(rel, "belongs"),
            SeatedAt = ReadStringMap(rel, "seatedAt"),
            Follows = ReadStringMap(rel, "follows"),
            Facing = ReadStringMap(rel, "facing"),
            Observes = ReadStringMap(rel, "observes"),
            Reflects = ReadStringMap(rel, "reflects"),
            Corresponds = ReadCorresponds(rel, "corresponds"),
        };
        var rs = root["roundStats"]!.AsObject();
        var stats = new RoundStats();
        foreach (var r in rs["raiseRecords"]!.AsArray())
        {
            var ro = r!.AsObject();
            stats.RaiseRecords.Add(new RaiseRecord
            {
                GuestId = ro["guestId"]!.GetValue<string>(),
                SeatId = ro["seatId"]!.GetValue<string>(),
                CupId = ro["cupId"]!.GetValue<string>(),
            });
        }
        foreach (var r in rs["legalLeaves"]!.AsArray())
        {
            var lo = r!.AsObject();
            stats.LegalLeaves.Add(new LegalLeaveRecord
            {
                SeatId = lo["seatId"]!.GetValue<string>(),
                GuestId = lo["guestId"]!.GetValue<string>(),
                IssuerRuleId = lo["issuerRuleId"]!.GetValue<string>(),
            });
        }
        stats.EventCounts = ReadIntMap(rs, "eventCounts");
        stats.Streaks = ReadIntMap(rs, "streaks");
        stats.Cumulative = ReadIntMap(rs, "cumulative");
        world.RoundStats = stats;
        world.Anomalies = (root["anomalies"]?.AsArray() ?? []).Select(x => x?.DeepClone()).ToList();
        world.Conflicts = (root["conflicts"]?.AsArray() ?? []).Select(x => x?.DeepClone()).ToList();
        if (root["proofTags"] is JsonObject pt)
        {
            foreach (var (id, node) in pt)
            {
                var o = node!.AsObject();
                world.ProofTags[id] = new ProofTags
                {
                    Tie = o["tie"]?.GetValue<bool>() ?? false,
                    Follow = o["follow"]?.GetValue<bool>() ?? false,
                    Reflection = o["reflection"]?.GetValue<bool>() ?? false,
                };
            }
        }
        world.ProofLedger = (root["proofLedger"]?.AsArray() ?? []).Select(x => x!.GetValue<string>()).ToList();
        if (root["frozenSeatPositions"] is JsonObject fsp)
        {
            foreach (var (id, node) in fsp)
            {
                world.FrozenSeatPositions[id] = node is null ? null : node.GetValue<string>();
            }
        }
        world.RingOrder = (root["ringOrder"]?.AsArray() ?? []).Select(x => x!.GetValue<string>()).ToList();
        world.FocusId = OptionalString(root, "focusId");
        return world;
    }

    public static string? OptionalString(JsonObject o, string key)
    {
        return o.TryGetPropertyValue(key, out var node) && node is not null ? node.GetValue<string>() : null;
    }

    public static int? OptionalInt(JsonObject o, string key)
    {
        return o.TryGetPropertyValue(key, out var node) && node is not null ? node.GetValue<int>() : null;
    }

    private static Dictionary<string, string> ReadStringMap(JsonObject parent, string key)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (parent[key] is not JsonObject obj) return result;
        foreach (var (k, v) in obj) result[k] = v!.GetValue<string>();
        return result;
    }

    private static Dictionary<string, List<string>> ReadCorresponds(JsonObject parent, string key)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (parent[key] is not JsonObject obj) return result;
        foreach (var (k, v) in obj)
        {
            result[k] = v!.AsArray().Select(x => x!.GetValue<string>()).ToList();
        }
        return result;
    }

    private static Dictionary<string, int> ReadIntMap(JsonObject parent, string key)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (parent[key] is not JsonObject obj) return result;
        foreach (var (k, v) in obj) result[k] = v!.GetValue<int>();
        return result;
    }

    private static JsonObject SortedStringObject(Dictionary<string, string> map)
    {
        var o = new JsonObject();
        foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            o[key] = map[key];
        }
        return o;
    }

    private static JsonObject SortedStringListObject(Dictionary<string, List<string>> map)
    {
        var o = new JsonObject();
        foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var arr = new JsonArray();
            foreach (var v in map[key].Distinct(StringComparer.Ordinal).OrderBy(v => v, StringComparer.Ordinal))
            {
                arr.Add(v);
            }
            o[key] = arr;
        }
        return o;
    }

    private static JsonObject SortedIntObject(Dictionary<string, int> map)
    {
        var o = new JsonObject();
        foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            o[key] = map[key];
        }
        return o;
    }

    /// <summary>
    /// normalizeWorld 的 C# 对照：对象按 ID 排序、身份排序；关系映射按键排序；corresponds 值去重排序；
    /// raiseRecords/legalLeaves/anomalies/conflicts 按规范键排序；proofLedger 排序去重。
    /// 返回新世界，不修改输入。
    /// </summary>
    public WorldState Normalize()
    {
        var w = new WorldState
        {
            Objects = new Dictionary<string, WorldObject>(StringComparer.Ordinal),
            Relations = new Relations
            {
                Belongs = SortedDict(Relations.Belongs),
                SeatedAt = SortedDict(Relations.SeatedAt),
                Follows = SortedDict(Relations.Follows),
                Facing = SortedDict(Relations.Facing),
                Observes = SortedDict(Relations.Observes),
                Reflects = SortedDict(Relations.Reflects),
                Corresponds = new Dictionary<string, List<string>>(StringComparer.Ordinal),
            },
            RoundStats = new RoundStats
            {
                RaiseRecords = RoundStats.RaiseRecords
                    .Select(r => r.Clone())
                    .OrderBy(r => $"{r.GuestId}|{r.SeatId}|{r.CupId}", JsCollation.Comparer.Instance)
                    .ToList(),
                LegalLeaves = RoundStats.LegalLeaves
                    .Select(r => r.Clone())
                    .OrderBy(r => $"{r.SeatId}|{r.GuestId}|{r.IssuerRuleId}", JsCollation.Comparer.Instance)
                    .ToList(),
                EventCounts = SortedDict(RoundStats.EventCounts),
                Streaks = SortedDict(RoundStats.Streaks),
                Cumulative = SortedDict(RoundStats.Cumulative),
            },
            Anomalies = Anomalies
                .Select(a => a?.DeepClone())
                .OrderBy(a => a?["key"]?.GetValue<string>() ?? string.Empty, JsCollation.Comparer.Instance)
                .ToList(),
            Conflicts = Conflicts
                .Select(c => NormalizeConflict(c))
                .OrderBy(c => c?["key"]?.GetValue<string>() ?? string.Empty, JsCollation.Comparer.Instance)
                .ToList(),
            ProofTags = new Dictionary<string, ProofTags>(StringComparer.Ordinal),
            ProofLedger = ProofLedger.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList(),
            FrozenSeatPositions = new Dictionary<string, string?>(StringComparer.Ordinal),
            RingOrder = RingOrder.ToList(),
            FocusId = FocusId,
        };
        foreach (var id in Objects.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var obj = Objects[id];
            var copy = new WorldObject
            {
                Id = obj.Id,
                Type = obj.Type,
                Exists = obj.Exists,
                Visible = obj.Visible,
                Identities = obj.Identities.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList(),
                Raised = obj.Raised,
                Name = obj.Name,
                RoundRingCount = obj.RoundRingCount,
                TotalRingCount = obj.TotalRingCount,
                DelayTicks = obj.DelayTicks,
                AnchorSeatId = obj.AnchorSeatId,
            };
            w.Objects[id] = copy;
        }
        foreach (var key in Relations.Corresponds.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            w.Relations.Corresponds[key] = Relations.Corresponds[key]
                .Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();
        }
        foreach (var key in ProofTags.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            w.ProofTags[key] = ProofTags[key].Clone();
        }
        foreach (var key in FrozenSeatPositions.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            w.FrozenSeatPositions[key] = FrozenSeatPositions[key];
        }
        return w;
    }

    private static JsonNode? NormalizeConflict(JsonNode? conflict)
    {
        if (conflict is not JsonObject obj) return conflict?.DeepClone();
        var copy = (JsonObject)obj.DeepClone();
        if (copy["sources"] is JsonArray sources)
        {
            copy["sources"] = new JsonArray(sources.Select(s => s?.GetValue<string>() ?? string.Empty)
                .OrderBy(s => s, StringComparer.Ordinal)
                .Distinct(StringComparer.Ordinal)
                .Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
        }
        if (copy["values"] is JsonArray values)
        {
            foreach (var v in values)
            {
                if (v is JsonObject vo && vo["sources"] is JsonArray vs)
                {
                    vo["sources"] = new JsonArray(vs.Select(s => s?.GetValue<string>() ?? string.Empty)
                        .OrderBy(s => s, StringComparer.Ordinal)
                        .Distinct(StringComparer.Ordinal)
                        .Select(s => (JsonNode?)JsonValue.Create(s)).ToArray());
                }
            }
        }
        return copy;
    }

    private static Dictionary<string, T> SortedDict<T>(Dictionary<string, T> map)
    {
        var result = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal)) result[key] = map[key];
        return result;
    }

    /// <summary>worldForHash 对应的 JSON 形状（对象键最终由 StableJson 递归排序）。</summary>
    public JsonObject ToHashJson()
    {
        var normalized = Normalize();
        var objects = new JsonObject();
        foreach (var (id, obj) in normalized.Objects)
        {
            objects[id] = obj.ToJson();
        }
        var rel = new JsonObject
        {
            ["belongs"] = SortedStringObject(normalized.Relations.Belongs),
            ["seatedAt"] = SortedStringObject(normalized.Relations.SeatedAt),
            ["follows"] = SortedStringObject(normalized.Relations.Follows),
            ["facing"] = SortedStringObject(normalized.Relations.Facing),
            ["observes"] = SortedStringObject(normalized.Relations.Observes),
            ["reflects"] = SortedStringObject(normalized.Relations.Reflects),
            ["corresponds"] = SortedStringListObject(normalized.Relations.Corresponds),
        };
        var stats = new JsonObject
        {
            ["raiseRecords"] = new JsonArray(normalized.RoundStats.RaiseRecords.Select(r => (JsonNode?)r.ToJson()).ToArray()),
            ["legalLeaves"] = new JsonArray(normalized.RoundStats.LegalLeaves.Select(r => (JsonNode?)r.ToJson()).ToArray()),
            ["eventCounts"] = SortedIntObject(normalized.RoundStats.EventCounts),
            ["streaks"] = SortedIntObject(normalized.RoundStats.Streaks),
            ["cumulative"] = SortedIntObject(normalized.RoundStats.Cumulative),
        };
        var proofTags = new JsonObject();
        foreach (var (id, tags) in normalized.ProofTags) proofTags[id] = tags.ToJson();
        var frozen = new JsonObject();
        foreach (var (id, seat) in normalized.FrozenSeatPositions)
        {
            frozen[id] = seat is null ? null : JsonValue.Create(seat);
        }
        return new JsonObject
        {
            ["objects"] = objects,
            ["relations"] = rel,
            ["roundStats"] = stats,
            ["anomalies"] = new JsonArray(normalized.Anomalies.Select(a => a?.DeepClone()).ToArray()),
            ["conflicts"] = new JsonArray(normalized.Conflicts.Select(c => c?.DeepClone()).ToArray()),
            ["proofTags"] = proofTags,
            ["proofLedger"] = new JsonArray(normalized.ProofLedger.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["frozenSeatPositions"] = frozen,
            ["ringOrder"] = new JsonArray(normalized.RingOrder.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["focusId"] = normalized.FocusId is null ? null : JsonValue.Create(normalized.FocusId),
        };
    }
}

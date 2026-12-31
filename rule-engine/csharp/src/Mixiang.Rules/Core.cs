using System.Text.Json.Nodes;

namespace Mixiang.Rules;

public static class RootIds
{
    public const string Operator = "operator.player";
    public const string Banquet = "banquet.01";
    public const string Bell = "bell.01";
    public const string InputSource = "operator.player";
}

public sealed class SeatStatus
{
    public required string SeatId { get; init; }
    public bool Resolved { get; init; }
    public string? Via { get; init; }
    public required string Reason { get; init; }
    public List<string> BlockedBy { get; init; } = [];
    public string? GuestId { get; init; }
    public string? CupId { get; init; }

    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["seatId"] = SeatId,
            ["resolved"] = Resolved,
            ["via"] = Via is null ? null : JsonValue.Create(Via),
            ["reason"] = Reason,
            ["blockedBy"] = new JsonArray(BlockedBy.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["guestId"] = GuestId is null ? null : JsonValue.Create(GuestId),
            ["cupId"] = CupId is null ? null : JsonValue.Create(CupId),
        };
    }
}

public sealed class GoalState
{
    public int Completion { get; init; }
    public List<string> ResolvedSeats { get; init; } = [];
    public Dictionary<string, SeatStatus> SeatStatus { get; init; } = new(StringComparer.Ordinal);

    public JsonObject ToJson()
    {
        var statuses = new JsonObject();
        foreach (var key in SeatStatus.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            statuses[key] = SeatStatus[key].ToJson();
        }
        return new JsonObject
        {
            ["completion"] = Completion,
            ["resolvedSeats"] = new JsonArray(ResolvedSeats.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["seatStatus"] = statuses,
        };
    }
}

public sealed class EventInstance
{
    public int Serial { get; init; }
    public required string Type { get; init; }
    public required string SourceRuleId { get; init; }
    public required string SourceKind { get; init; }
    public string? SubjectId { get; init; }
    public string? TargetId { get; init; }
    public string? GuestId { get; init; }
    public string? SeatId { get; init; }
    public string? CupId { get; init; }
    public bool? Legal { get; init; }
    public string? SignerRuleId { get; init; }
    public List<string>? Members { get; init; }
    public List<string>? SourceFireIds { get; init; }

    public JsonObject ToJson()
    {
        var o = new JsonObject
        {
            ["serial"] = Serial,
            ["type"] = Type,
            ["sourceRuleId"] = SourceRuleId,
            ["sourceKind"] = SourceKind,
        };
        if (SubjectId is not null) o["subjectId"] = SubjectId;
        if (TargetId is not null) o["targetId"] = TargetId;
        if (GuestId is not null) o["guestId"] = GuestId;
        if (SeatId is not null) o["seatId"] = SeatId;
        if (CupId is not null) o["cupId"] = CupId;
        if (Legal is not null) o["legal"] = Legal.Value;
        if (SignerRuleId is not null) o["signerRuleId"] = SignerRuleId;
        if (Members is not null)
        {
            o["members"] = new JsonArray(Members.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
        }
        if (SourceFireIds is not null)
        {
            o["sourceFireIds"] = new JsonArray(SourceFireIds.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
        }
        return o;
    }
}

public sealed class EventLogEntry
{
    public int Step { get; init; }
    public required string Direction { get; init; }
    public int EventId { get; init; }
    public required string Type { get; init; }
    public required string SourceRuleId { get; init; }
    public string? SubjectId { get; init; }
    public string? TargetId { get; init; }
}

public sealed class TraceFire
{
    public string? FireId { get; set; }
    public int? EventId { get; init; }
    public List<int> ProducedEventIds { get; set; } = [];
    public required string RuleId { get; init; }
    public required Dictionary<string, string> Binding { get; init; }
    public required string Action { get; init; }
    public required string Status { get; init; }
    public List<string>? TargetIds { get; init; }
    public string? Reason { get; init; }
    public string? Outcome { get; set; }
    public string? RejectionReason { get; set; }
}

public sealed class TraceMiss
{
    public required string RuleId { get; init; }
    public required string Reason { get; init; }
    public string? SubjectId { get; init; }
}

public sealed class StepTrace
{
    public int Step { get; init; }
    public required string Kind { get; init; }
    public EventInstance? Event { get; init; }
    public int? EventId { get; init; }
    public List<TraceFire> Fires { get; init; } = [];
    public List<TraceMiss> Misses { get; init; } = [];
    public List<EventInstance> EventsDispatched { get; init; } = [];
    public List<string> Diff { get; init; } = [];
    public GoalState GoalBefore { get; init; } = new();
    public GoalState Goal { get; init; } = new();
}

public sealed class EvidenceSlot
{
    public required string SourceSnapshotId { get; init; }
    public required string ObjectId { get; init; }
    public required string ConflictType { get; init; }
    public required string VisiblePhenomenon { get; init; }
    public int Version { get; init; }
    public int RetainedAtRound { get; init; }
}

public sealed class Snapshot
{
    public required string SnapshotId { get; init; }
    public string? ParentId { get; init; }
    public required string BranchId { get; init; }
    public int Round { get; init; }
    public required WorldState World { get; init; }
    public required RuleDef?[] ActivePlayerRules { get; init; }
    public List<string> ActiveGrayRules { get; init; } = [];
    public List<string> TriggerLocks { get; init; } = [];
    public EvidenceSlot? EvidenceAtInput { get; init; }
    public List<string> Unlocks { get; init; } = [];
    public int Seed { get; init; }
    public int Version { get; init; }
    public required GoalState Goal { get; init; }
    public required string ResultHash { get; init; }
    public List<EventLogEntry> EventLog { get; init; } = [];
    public List<StepTrace> Trace { get; init; } = [];
    public List<string> Children { get; init; } = [];
    /// <summary>产生该快照的输入类型：ring / silentOpen / focus / manualLeave；S0 为 null。</summary>
    public string? InputCommand { get; init; }
    /// <summary>focus 输入的注视目标（移开视线时为 null）；其它输入为 null。</summary>
    public string? InputTargetId { get; init; }
}

public static class WorldQueries
{
    public static List<string> GetOccupants(WorldState world, string seatId)
    {
        return world.Relations.SeatedAt
            .Where(kv => kv.Value == seatId)
            .Select(kv => kv.Key)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
    }

    public static string? GetOccupant(WorldState world, string seatId)
    {
        return GetOccupants(world, seatId).FirstOrDefault();
    }

    public static List<string> GetCorresponding(WorldState world, string id, string targetType)
    {
        if (!world.Relations.Corresponds.TryGetValue(id, out var list)) return [];
        return list
            .Where(other => world.Objects.TryGetValue(other, out var obj) && obj.Type == targetType)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
    }

    public static bool HasIdentityConflict(WorldState world, string objectId, string identity)
    {
        var key = $"identity:{objectId}:{identity}";
        return world.Conflicts.Any(c =>
            c is JsonObject co
            && co["key"]?.GetValue<string>() == key
            && co["type"]?.GetValue<string>() == "Identity");
    }

    public static bool IsEligibleGuest(WorldState world, string id)
    {
        if (!world.Objects.TryGetValue(id, out var obj) || !obj.Exists) return false;
        if (!obj.Identities.Contains("Guest")) return false;
        if (obj.Identities.Contains("Nonexistent")) return false;
        if (HasIdentityConflict(world, id, "Guest")) return false;
        if (HasIdentityConflict(world, id, "Nonexistent")) return false;
        return true;
    }

    public static List<string> EffectiveSeatedGuests(WorldState world)
    {
        return world.Relations.SeatedAt.Keys
            .OrderBy(x => x, StringComparer.Ordinal)
            .Where(id => IsEligibleGuest(world, id))
            .ToList();
    }

    public static string? DirectAnchor(WorldState world, string id)
    {
        if (world.Relations.SeatedAt.TryGetValue(id, out var seated)
            && world.Objects.TryGetValue(seated, out var seatObj)
            && seatObj.Type == "Seat")
        {
            return seated;
        }
        if (!world.Objects.TryGetValue(id, out var obj) || !obj.Exists) return null;
        if (obj.Type == "Seat") return id;
        if (obj.Type == "Operator" || obj.Type == "Banquet" || obj.Type == "Bell") return null;
        if (obj.AnchorSeatId is not null
            && world.Objects.TryGetValue(obj.AnchorSeatId, out var anchor)
            && anchor.Type == "Seat")
        {
            return obj.AnchorSeatId;
        }
        if (obj.Type == "Cup" || obj.Type == "Reflection")
        {
            var seat = GetCorresponding(world, id, "Seat").FirstOrDefault();
            if (seat is not null) return seat;
        }
        return null;
    }

    /// <summary>开轮冻结距离：记录每个对象在桌面的逻辑锚点；跟随取目标的一层锚点。</summary>
    public static Dictionary<string, string?> ComputeFrozenPositions(WorldState world)
    {
        var positions = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var id in world.Objects.Keys.OrderBy(x => x, StringComparer.Ordinal))
        {
            var obj = world.Objects[id];
            if (!obj.Exists || obj.Type == "Operator" || obj.Type == "Banquet" || obj.Type == "Bell")
            {
                positions[id] = null;
                continue;
            }
            if (world.Relations.Follows.TryGetValue(id, out var follow) && follow != id)
            {
                positions[id] = DirectAnchor(world, follow);
            }
            else
            {
                positions[id] = DirectAnchor(world, id);
            }
        }
        return positions;
    }

    public static int RingDistance(WorldState world, string anchorA, string anchorB)
    {
        var n = world.RingOrder.Count;
        var a = world.RingOrder.IndexOf(anchorA);
        var b = world.RingOrder.IndexOf(anchorB);
        if (a < 0 || b < 0 || n == 0) return -1;
        var d = Math.Abs(a - b);
        return Math.Min(d, n - d);
    }

    public static List<string> NearestGuests(WorldState world, string subjectId)
    {
        if (!world.FrozenSeatPositions.TryGetValue(subjectId, out var subjectPos) || subjectPos is null) return [];
        int? best = null;
        var result = new List<string>();
        foreach (var id in world.Objects.Keys.OrderBy(x => x, StringComparer.Ordinal))
        {
            var obj = world.Objects[id];
            if (!obj.Exists || id == subjectId) continue;
            if (obj.Type == "Operator") continue;
            if (!obj.Identities.Contains("Guest")) continue;
            if (obj.Identities.Contains("Nonexistent")) continue;
            if (!world.FrozenSeatPositions.TryGetValue(id, out var pos) || pos is null) continue;
            var dist = RingDistance(world, subjectPos, pos);
            if (dist < 0) continue;
            if (best is null || dist < best)
            {
                best = dist;
                result = [id];
            }
            else if (dist == best)
            {
                result.Add(id);
            }
        }
        return result.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    /// <summary>由公开事实派生六席完成度；与 TS world.ts computeGoal 对齐（当前仅需无冲突路径）。</summary>
    public static GoalState ComputeGoal(WorldState world, IEnumerable<string>? activeGrayRules = null)
    {
        var gray = activeGrayRules?.ToHashSet(StringComparer.Ordinal);
        var seatIds = world.RingOrder
            .Concat(world.Objects.Values.Where(o => o.Type == "Seat").Select(o => o.Id))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
        var status = new Dictionary<string, SeatStatus>(StringComparer.Ordinal);
        var resolved = new List<string>();
        foreach (var seatId in seatIds)
        {
            if (!world.Objects.TryGetValue(seatId, out var seatObj) || seatObj.Type != "Seat") continue;
            var cupId = GetCorresponding(world, seatId, "Cup").FirstOrDefault();
            var guestId = GetOccupant(world, seatId);
            var blockedBy = ConflictBlocksSeat(world, seatId, guestId, cupId);
            SeatStatus st;
            if (blockedBy.Count > 0)
            {
                st = new SeatStatus
                {
                    SeatId = seatId,
                    Resolved = false,
                    Via = null,
                    Reason = "BlockedByConflict",
                    BlockedBy = blockedBy,
                    GuestId = guestId,
                    CupId = cupId,
                };
            }
            else if (guestId is not null)
            {
                var eligible = IsEligibleGuest(world, guestId);
                var owns = cupId is not null
                    && world.Relations.Belongs.TryGetValue(cupId, out var owner)
                    && owner == guestId;
                var raised = cupId is not null
                    && world.RoundStats.RaiseRecords.Any(r => r.GuestId == guestId && r.SeatId == seatId && r.CupId == cupId);
                if (eligible && owns && raised)
                {
                    st = new SeatStatus
                    {
                        SeatId = seatId,
                        Resolved = true,
                        Via = "Fulfillment",
                        Reason = "Fulfilled",
                        BlockedBy = [],
                        GuestId = guestId,
                        CupId = cupId,
                    };
                }
                else
                {
                    var reason = !eligible
                        ? "GuestNotEligible"
                        : cupId is null
                            ? "CupMissing"
                            : !owns
                                ? "CupOwnerMismatch"
                                : "NoRaiseRecord";
                    st = new SeatStatus
                    {
                        SeatId = seatId,
                        Resolved = false,
                        Via = null,
                        Reason = reason,
                        BlockedBy = [],
                        GuestId = guestId,
                        CupId = cupId,
                    };
                }
            }
            else
            {
                var leave = cupId is not null
                    ? world.RoundStats.LegalLeaves.FirstOrDefault(r =>
                        r.SeatId == seatId
                        && (gray is null || gray.Contains(r.IssuerRuleId))
                        && r.IssuerRuleId.StartsWith("gray.", StringComparison.Ordinal))
                    : null;
                if (leave is not null)
                {
                    st = new SeatStatus
                    {
                        SeatId = seatId,
                        Resolved = true,
                        Via = "LegalLeave",
                        Reason = "LegalLeaveRecorded",
                        BlockedBy = [],
                        GuestId = null,
                        CupId = cupId,
                    };
                }
                else
                {
                    st = new SeatStatus
                    {
                        SeatId = seatId,
                        Resolved = false,
                        Via = null,
                        Reason = "EmptySeatNoLegalLeave",
                        BlockedBy = [],
                        GuestId = null,
                        CupId = cupId,
                    };
                }
            }
            status[seatId] = st;
            if (st.Resolved) resolved.Add(seatId);
        }
        resolved.Sort(StringComparer.Ordinal);
        return new GoalState { Completion = resolved.Count, ResolvedSeats = resolved, SeatStatus = status };
    }

    private static List<string> ConflictBlocksSeat(WorldState world, string seatId, string? guestId, string? cupId)
    {
        var keys = world.Conflicts
            .Select(c => c?["key"]?.GetValue<string>())
            .Where(k => k is not null)
            .Select(k => k!)
            .ToHashSet(StringComparer.Ordinal);
        var blocked = new List<string>();
        void Add(string key)
        {
            if (keys.Contains(key) && !blocked.Contains(key)) blocked.Add(key);
        }
        Add($"seat:{seatId}");
        if (guestId is not null)
        {
            Add($"guestSeat:{guestId}");
            Add($"identity:{guestId}:Guest");
            Add($"identity:{guestId}:Nonexistent");
            Add($"residual:{guestId}@{seatId}");
        }
        if (cupId is not null) Add($"owner:{cupId}");
        blocked.Sort(StringComparer.Ordinal);
        return blocked;
    }
}

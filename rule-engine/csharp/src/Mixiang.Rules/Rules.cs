using System.Globalization;
using System.Text.Json.Nodes;

namespace Mixiang.Rules;

public sealed class BindingFilter
{
    public required string Kind { get; init; }
    public string? Identity { get; init; }
}

public sealed class EntityExpr
{
    public required string Kind { get; init; }
    public string? Name { get; init; }
    public string? TargetType { get; init; }
    public List<BindingFilter>? Filters { get; init; }
    public string? Field { get; init; }
    public string? Id { get; init; }
    public string? Type { get; init; }
    public EntityExpr? Of { get; init; }
}

public sealed class Condition
{
    public required string Kind { get; init; }
    public EntityExpr? Target { get; init; }
    public bool Exists { get; init; }
    public string? Property { get; init; }
    public string? Op { get; init; }
    public JsonNode? Value { get; init; }
    public EntityExpr? Set { get; init; }
    public string? Relation { get; init; }
    public EntityExpr? Left { get; init; }
    public EntityExpr? Right { get; init; }
    public string? Event { get; init; }
    public string? Mode { get; init; }
}

public sealed class EventTrigger
{
    public required string Event { get; init; }
    public string? ObserverId { get; init; }
    public bool? Legal { get; init; }
    public string? GuestId { get; init; }
}

public sealed class SubjectSelector
{
    public required string Kind { get; init; }
    public string? Type { get; init; }
    public string? Identity { get; init; }
    public string? AlsoIdentity { get; init; }
    public string? ExcludeIdentity { get; init; }
    public string? Seated { get; init; }
    public string? Id { get; init; }
}

public sealed class ActionDef
{
    public required string Kind { get; init; }
    public string Polarity { get; init; } = "add";
    public EntityExpr? Target { get; init; }
    public string? TokenValue { get; init; }
    public string? Identity { get; init; }
    public bool SignLegalLeave { get; init; }
}

public sealed class RuleDef
{
    public required string Id { get; init; }
    public required string OwnerKind { get; init; }
    public string? Label { get; init; }
    public EventTrigger? Trigger { get; init; }
    public required SubjectSelector Subject { get; init; }
    public List<Condition> Conditions { get; init; } = [];
    public Condition? Exception { get; init; }
    public required ActionDef Action { get; init; }
    public bool AutoActivateOnProof { get; init; }
    /// <summary>原始 JSON AST，用于 ResultHash 的稳定序列化（保留可选字段是否出现）。</summary>
    public required JsonNode Raw { get; init; }
}

public static class RuleParser
{
    public static RuleDef Parse(JsonNode node)
    {
        var o = node.AsObject();
        var id = o["id"]?.GetValue<string>() ?? throw new FormatException("Rule missing id");
        var ownerKind = o["ownerKind"]?.GetValue<string>() ?? "player";
        var subject = ParseSubject(o["subject"]?.AsObject() ?? throw new FormatException($"Rule {id} missing subject"));
        var action = ParseAction(o["action"]?.AsObject() ?? throw new FormatException($"Rule {id} missing action"));
        var conditions = new List<Condition>();
        if (o["conditions"] is JsonArray conds)
        {
            foreach (var c in conds) conditions.Add(ParseCondition(c!.AsObject()));
        }
        Condition? exception = null;
        if (o.TryGetPropertyValue("exception", out var exc) && exc is not null)
        {
            exception = ParseCondition(exc.AsObject());
        }
        EventTrigger? trigger = null;
        if (o.TryGetPropertyValue("trigger", out var tr) && tr is not null)
        {
            var to = tr.AsObject();
            trigger = new EventTrigger
            {
                Event = to["event"]!.GetValue<string>(),
                ObserverId = WorldState.OptionalString(to, "observerId"),
                Legal = to.TryGetPropertyValue("legal", out var l) && l is not null ? l.GetValue<bool>() : null,
                GuestId = WorldState.OptionalString(to, "guestId"),
            };
        }
        return new RuleDef
        {
            Id = id,
            OwnerKind = ownerKind,
            Label = WorldState.OptionalString(o, "label"),
            Trigger = trigger,
            Subject = subject,
            Conditions = conditions,
            Exception = exception,
            Action = action,
            AutoActivateOnProof = o["autoActivateOnProof"]?.GetValue<bool>() ?? false,
            Raw = node.DeepClone(),
        };
    }

    private static SubjectSelector ParseSubject(JsonObject o)
    {
        var kind = o["kind"]!.GetValue<string>();
        return new SubjectSelector
        {
            Kind = kind,
            Type = WorldState.OptionalString(o, "type"),
            Identity = WorldState.OptionalString(o, "identity"),
            AlsoIdentity = WorldState.OptionalString(o, "alsoIdentity"),
            ExcludeIdentity = WorldState.OptionalString(o, "excludeIdentity"),
            Seated = WorldState.OptionalString(o, "seated"),
            Id = WorldState.OptionalString(o, "id"),
        };
    }

    private static ActionDef ParseAction(JsonObject o)
    {
        var kind = o["kind"]!.GetValue<string>();
        EntityExpr? target = null;
        string? token = null;
        if (o.TryGetPropertyValue("target", out var tn) && tn is not null)
        {
            var to = tn.AsObject();
            if (to["kind"]?.GetValue<string>() == "token")
            {
                token = to["value"]!.GetValue<string>();
            }
            else
            {
                target = ParseEntity(tn);
            }
        }
        return new ActionDef
        {
            Kind = kind,
            Polarity = WorldState.OptionalString(o, "polarity") ?? "add",
            Target = target,
            TokenValue = token,
            Identity = WorldState.OptionalString(o, "identity"),
            SignLegalLeave = o["signLegalLeave"]?.GetValue<bool>() ?? false,
        };
    }

    public static EntityExpr ParseEntity(JsonNode node)
    {
        var o = node.AsObject();
        var kind = o["kind"]!.GetValue<string>();
        EntityExpr? of = null;
        if (o.TryGetPropertyValue("of", out var ofNode) && ofNode is not null)
        {
            of = ParseEntity(ofNode);
        }
        List<BindingFilter>? filters = null;
        if (o["filters"] is JsonArray fa)
        {
            filters = [];
            foreach (var f in fa)
            {
                var fo = f!.AsObject();
                filters.Add(new BindingFilter
                {
                    Kind = fo["kind"]!.GetValue<string>(),
                    Identity = WorldState.OptionalString(fo, "identity"),
                });
            }
        }
        return new EntityExpr
        {
            Kind = kind,
            Name = WorldState.OptionalString(o, "name"),
            TargetType = WorldState.OptionalString(o, "targetType"),
            Filters = filters,
            Field = WorldState.OptionalString(o, "field"),
            Id = WorldState.OptionalString(o, "id"),
            Type = WorldState.OptionalString(o, "type"),
            Of = of,
        };
    }

    private static Condition ParseCondition(JsonObject o)
    {
        var kind = o["kind"]!.GetValue<string>();
        EntityExpr? target = null;
        EntityExpr? set = null;
        EntityExpr? left = null;
        EntityExpr? right = null;
        if (o.TryGetPropertyValue("target", out var tn) && tn is not null) target = ParseEntity(tn);
        if (o.TryGetPropertyValue("set", out var sn) && sn is not null) set = ParseEntity(sn);
        if (o.TryGetPropertyValue("left", out var ln) && ln is not null) left = ParseEntity(ln);
        if (o.TryGetPropertyValue("right", out var rn) && rn is not null) right = ParseEntity(rn);
        return new Condition
        {
            Kind = kind,
            Target = target,
            Exists = o["exists"]?.GetValue<bool>() ?? false,
            Property = WorldState.OptionalString(o, "property"),
            Op = WorldState.OptionalString(o, "op"),
            Value = o.TryGetPropertyValue("value", out var v) ? v?.DeepClone() : null,
            Set = set,
            Relation = WorldState.OptionalString(o, "relation"),
            Left = left,
            Right = right,
            Event = WorldState.OptionalString(o, "event"),
            Mode = WorldState.OptionalString(o, "mode"),
        };
    }
}

public sealed class EvalContext
{
    public required WorldState World { get; init; }
    public EvidenceSlot? Evidence { get; init; }
    public EventInstance? Event { get; init; }
}

public static class ExprEvaluator
{
    public static List<string> ResolveEntities(EntityExpr expr, Dictionary<string, string> env, EvalContext ctx)
    {
        var world = ctx.World;
        bool ExistsObj(string? id) => id is not null && world.Objects.TryGetValue(id, out var o) && o.Exists;
        switch (expr.Kind)
        {
            case "self":
                return env.TryGetValue("self", out var self) && ExistsObj(self) ? [self] : [];
            case "binding":
                return env.TryGetValue(expr.Name!, out var bound) && ExistsObj(bound) ? [bound] : [];
            case "const":
                return ExistsObj(expr.Id) ? [expr.Id!] : [];
            case "event":
            {
                var e = ctx.Event;
                if (e is null) return [];
                string? id = expr.Field switch
                {
                    "subjectId" => e.SubjectId,
                    "targetId" => e.TargetId,
                    "observerId" => RootIds.Operator,
                    "seatId" => e.SeatId ?? e.TargetId,
                    "cupId" => e.CupId ?? e.TargetId,
                    "guestId" => e.GuestId ?? e.SubjectId,
                    _ => null,
                };
                return ExistsObj(id) ? [id!] : [];
            }
            case "ofType":
                return world.Objects.Keys
                    .OrderBy(k => k, StringComparer.Ordinal)
                    .Where(id => world.Objects[id].Exists && world.Objects[id].Type == expr.Type)
                    .ToList();
            case "corresponding":
            {
                var result = new List<string>();
                foreach (var src in ResolveEntities(expr.Of!, env, ctx))
                {
                    if (!world.Relations.Corresponds.TryGetValue(src, out var list)) continue;
                    foreach (var dst in list)
                    {
                        if (ExistsObj(dst) && world.Objects[dst].Type == expr.TargetType) result.Add(dst);
                    }
                }
                return SortedUnique(result);
            }
            case "ownerOf":
            {
                var result = new List<string>();
                foreach (var src in ResolveEntities(expr.Of!, env, ctx))
                {
                    if (world.Relations.Belongs.TryGetValue(src, out var owner) && ExistsObj(owner)) result.Add(owner);
                }
                return SortedUnique(result);
            }
            case "ownedBy":
            {
                var owners = ResolveEntities(expr.Of!, env, ctx).ToHashSet(StringComparer.Ordinal);
                var result = new List<string>();
                foreach (var id in world.Relations.Belongs.Keys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    if (owners.Contains(world.Relations.Belongs[id]) && ExistsObj(id)) result.Add(id);
                }
                return SortedUnique(result);
            }
            case "seatOf":
            {
                var result = new List<string>();
                foreach (var src in ResolveEntities(expr.Of!, env, ctx))
                {
                    if (world.Relations.SeatedAt.TryGetValue(src, out var seat) && ExistsObj(seat)) result.Add(seat);
                }
                return SortedUnique(result);
            }
            case "occupantOf":
            {
                var result = new List<string>();
                foreach (var seat in ResolveEntities(expr.Of!, env, ctx))
                {
                    result.AddRange(WorldQueries.GetOccupants(world, seat));
                }
                return SortedUnique(result);
            }
            case "followTarget":
            {
                var result = new List<string>();
                foreach (var src in ResolveEntities(expr.Of!, env, ctx))
                {
                    if (world.Relations.Follows.TryGetValue(src, out var target) && ExistsObj(target)) result.Add(target);
                }
                return SortedUnique(result);
            }
            case "reflectTarget":
            {
                var result = new List<string>();
                foreach (var src in ResolveEntities(expr.Of!, env, ctx))
                {
                    if (world.Relations.Reflects.TryGetValue(src, out var target) && ExistsObj(target)) result.Add(target);
                }
                return SortedUnique(result);
            }
            case "focusTarget":
            {
                var result = new List<string>();
                foreach (var src in ResolveEntities(expr.Of!, env, ctx))
                {
                    if (world.Relations.Observes.TryGetValue(src, out var target) && ExistsObj(target)) result.Add(target);
                }
                return SortedUnique(result);
            }
            case "nearestGuests":
            {
                var result = new List<string>();
                foreach (var src in ResolveEntities(expr.Of!, env, ctx))
                {
                    result.AddRange(WorldQueries.NearestGuests(world, src));
                }
                return SortedUnique(result);
            }
            default:
                throw new NotSupportedException($"ENTITY_EXPR_NOT_COVERED:{expr.Kind}");
        }
    }

    public static List<string> SortedUnique(IEnumerable<string> values)
    {
        return values.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    public static bool RelationHolds(string relation, string left, string right, WorldState world)
    {
        return relation switch
        {
            "BelongsTo" => world.Relations.Belongs.TryGetValue(left, out var owner) && owner == right,
            "SeatedAt" => world.Relations.SeatedAt.TryGetValue(left, out var seat) && seat == right,
            "CorrespondsTo" => world.Relations.Corresponds.TryGetValue(left, out var list) && list.Contains(right),
            "NearestTo" => WorldQueries.NearestGuests(world, left).Contains(right),
            "Observes" => world.Relations.Observes.TryGetValue(left, out var obs) && obs == right,
            "Reflects" => world.Relations.Reflects.TryGetValue(left, out var refl) && refl == right,
            _ => false,
        };
    }

    public static bool BindingMatches(string id, List<BindingFilter>? filters, EvalContext ctx)
    {
        if (filters is null || filters.Count == 0) return true;
        if (!ctx.World.Objects.TryGetValue(id, out var obj) || !obj.Exists) return false;
        foreach (var f in filters)
        {
            switch (f.Kind)
            {
                case "EmptySeat":
                    if (obj.Type != "Seat" || WorldQueries.GetOccupants(ctx.World, id).Count > 0) return false;
                    break;
                case "HasIdentity":
                    if (!obj.Identities.Contains(f.Identity!)) return false;
                    break;
                case "NotIdentity":
                    if (obj.Identities.Contains(f.Identity!)) return false;
                    break;
                case "Seated":
                    if (!ctx.World.Relations.SeatedAt.ContainsKey(id)) return false;
                    break;
                case "Unseated":
                    if (ctx.World.Relations.SeatedAt.ContainsKey(id)) return false;
                    break;
                default:
                    throw new NotSupportedException($"BINDING_FILTER_NOT_COVERED:{f.Kind}");
            }
        }
        return true;
    }

    public static List<string> CandidateBindingIds(EntityExpr expr, EvalContext ctx)
    {
        return ctx.World.Objects.Keys
            .OrderBy(k => k, StringComparer.Ordinal)
            .Where(id =>
            {
                var obj = ctx.World.Objects[id];
                if (!obj.Exists) return false;
                if (expr.TargetType is not null && obj.Type != expr.TargetType) return false;
                return BindingMatches(id, expr.Filters, ctx);
            })
            .ToList();
    }

    public static object? EvalProperty(string id, string property, EvalContext ctx)
    {
        if (!ctx.World.Objects.TryGetValue(id, out var obj)) return null;
        switch (property)
        {
            case "identity":
                return obj.Identities.OrderBy(x => x, StringComparer.Ordinal).ToList();
            case "roundRingCount":
                return obj.RoundRingCount ?? 0;
            case "totalRingCount":
                return obj.TotalRingCount ?? 0;
            case "raised":
                return obj.Raised;
            case "exists":
                return obj.Exists;
            case "retainedEvidenceType":
            {
                var ev = ctx.Evidence;
                if (ev is null || ev.ObjectId != id) return null;
                if (!ProofChainComplete(ctx.World, id)) return null;
                return ev.ConflictType;
            }
            case "isRetainedCupOwner":
            {
                var ev = ctx.Evidence;
                if (ev is null || !ctx.World.Objects.ContainsKey(ev.ObjectId)) return false;
                return ctx.World.Relations.Belongs.TryGetValue(ev.ObjectId, out var owner) && owner == id;
            }
            case "ownerless":
                return !ctx.World.Relations.Belongs.ContainsKey(id);
            default:
                return null;
        }
    }

    private static bool ProofChainComplete(WorldState world, string objectId)
    {
        return world.ProofTags.TryGetValue(objectId, out var tags) && tags.Tie && tags.Follow && tags.Reflection;
    }

    private static List<string> IdentitySetOf(JsonNode? value)
    {
        if (value is JsonArray arr)
        {
            return arr.Select(x => x?.GetValue<string>() ?? string.Empty)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();
        }
        if (value is null) return [];
        return [ValueToString(value)];
    }

    private static string ValueToString(JsonNode value)
    {
        return value.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.String => value.GetValue<string>(),
            System.Text.Json.JsonValueKind.Number => value.ToJsonString(),
            System.Text.Json.JsonValueKind.True => "true",
            System.Text.Json.JsonValueKind.False => "false",
            _ => value.ToJsonString(),
        };
    }

    public static bool CompareValues(object? actual, string op, JsonNode? expected)
    {
        if (op == "contains" || op == "notContains")
        {
            bool found;
            if (actual is IEnumerable<string> list)
            {
                found = expected is JsonArray arr
                    ? arr.Any(x => list.Contains(x?.GetValue<string>() ?? string.Empty))
                    : list.Contains(ValueToString(expected!));
            }
            else if (actual is string s)
            {
                found = s.Contains(ValueToString(expected!), StringComparison.Ordinal);
            }
            else
            {
                return op == "notContains";
            }
            return op == "contains" ? found : !found;
        }
        if (actual is IEnumerable<string> set)
        {
            if (op == "=" || op == "≠")
            {
                var a = set.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
                var b = IdentitySetOf(expected);
                var equal = a.Count == b.Count && a.SequenceEqual(b, StringComparer.Ordinal);
                return op == "=" ? equal : !equal;
            }
            return false;
        }
        if (actual is int or long or double && expected is not null && expected.GetValueKind() == System.Text.Json.JsonValueKind.Number)
        {
            var a = Convert.ToDouble(actual, CultureInfo.InvariantCulture);
            var b = expected.GetValue<double>();
            return op switch
            {
                "=" => a == b,
                "≠" => a != b,
                ">" => a > b,
                "≥" => a >= b,
                "<" => a < b,
                "≤" => a <= b,
                _ => false,
            };
        }
        var actualStr = actual switch
        {
            bool b => b ? "true" : "false",
            string s => s,
            null => null,
            _ => Convert.ToString(actual, CultureInfo.InvariantCulture),
        };
        var expectedStr = expected switch
        {
            null => null,
            JsonValue v when v.GetValueKind() == System.Text.Json.JsonValueKind.Null => null,
            JsonValue v when v.GetValueKind() == System.Text.Json.JsonValueKind.True => "true",
            JsonValue v when v.GetValueKind() == System.Text.Json.JsonValueKind.False => "false",
            JsonValue v when v.GetValueKind() == System.Text.Json.JsonValueKind.String => v.GetValue<string>(),
            _ => expected.ToJsonString(),
        };
        return op switch
        {
            "=" => actualStr == expectedStr,
            "≠" => actualStr != expectedStr,
            _ => false,
        };
    }

    private static bool IsBindingVar(EntityExpr expr, Dictionary<string, string> env)
    {
        return expr.Kind == "binding" && !env.ContainsKey(expr.Name!);
    }

    private static string EnvKey(Dictionary<string, string> env)
    {
        var o = new System.Text.Json.Nodes.JsonObject();
        foreach (var (k, v) in env) o[k] = v;
        return StableJson.Stringify(o);
    }

    public static List<Dictionary<string, string>> ExpandCondition(Condition cond, Dictionary<string, string> env, EvalContext ctx)
    {
        if (cond.Kind != "Relation")
        {
            return EvalConditionBoolean(cond, env, ctx) ? [new Dictionary<string, string>(env, StringComparer.Ordinal)] : [];
        }
        var leftBinding = IsBindingVar(cond.Left!, env) ? cond.Left : null;
        var rightBinding = IsBindingVar(cond.Right!, env) ? cond.Right : null;
        var leftIds = leftBinding is null ? ResolveEntities(cond.Left!, env, ctx) : [];
        var rightIds = rightBinding is null ? ResolveEntities(cond.Right!, env, ctx) : [];
        if (leftBinding is null && leftIds.Count == 0) return [];
        if (rightBinding is null && rightIds.Count == 0) return [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var output = new List<Dictionary<string, string>>();
        void Emit(Dictionary<string, string> next)
        {
            var key = EnvKey(next);
            if (seen.Add(key))
            {
                output.Add(next);
            }
        }
        if (leftBinding is null && rightBinding is null)
        {
            foreach (var l in leftIds)
            {
                foreach (var r in rightIds)
                {
                    if (RelationHolds(cond.Relation!, l, r, ctx.World))
                    {
                        return [new Dictionary<string, string>(env, StringComparer.Ordinal)];
                    }
                }
            }
            return [];
        }
        if (leftBinding is not null && rightBinding is null)
        {
            foreach (var l in CandidateBindingIds(leftBinding, ctx))
            {
                foreach (var r in rightIds)
                {
                    if (RelationHolds(cond.Relation!, l, r, ctx.World))
                    {
                        var next = new Dictionary<string, string>(env, StringComparer.Ordinal) { [leftBinding.Name!] = l };
                        Emit(next);
                    }
                }
            }
            return output;
        }
        if (leftBinding is null && rightBinding is not null)
        {
            foreach (var l in leftIds)
            {
                foreach (var r in CandidateBindingIds(rightBinding, ctx))
                {
                    if (RelationHolds(cond.Relation!, l, r, ctx.World))
                    {
                        var next = new Dictionary<string, string>(env, StringComparer.Ordinal) { [rightBinding.Name!] = r };
                        Emit(next);
                    }
                }
            }
            return output;
        }
        foreach (var l in CandidateBindingIds(leftBinding!, ctx))
        {
            foreach (var r in CandidateBindingIds(rightBinding!, ctx))
            {
                if (RelationHolds(cond.Relation!, l, r, ctx.World))
                {
                    var next = new Dictionary<string, string>(env, StringComparer.Ordinal)
                    {
                        [leftBinding!.Name!] = l,
                        [rightBinding!.Name!] = r,
                    };
                    Emit(next);
                }
            }
        }
        return output;
    }

    public static bool EvalConditionBoolean(Condition cond, Dictionary<string, string> env, EvalContext ctx)
    {
        switch (cond.Kind)
        {
            case "Existence":
            {
                var ids = ResolveEntities(cond.Target!, env, ctx);
                return (ids.Count > 0) == cond.Exists;
            }
            case "Property":
            {
                var ids = ResolveEntities(cond.Target!, env, ctx);
                if (ids.Count == 0) return false;
                return ids.All(id => CompareValues(EvalProperty(id, cond.Property!, ctx), cond.Op!, cond.Value));
            }
            case "Count":
            {
                var count = ResolveEntities(cond.Set!, env, ctx).Count;
                return CompareValues(count, cond.Op!, cond.Value);
            }
            case "Relation":
            {
                if (IsBindingVar(cond.Left!, env) || IsBindingVar(cond.Right!, env))
                {
                    return ExpandCondition(cond, env, ctx).Count > 0;
                }
                var leftIds = ResolveEntities(cond.Left!, env, ctx);
                var rightIds = ResolveEntities(cond.Right!, env, ctx);
                return leftIds.Any(l => rightIds.Any(r => RelationHolds(cond.Relation!, l, r, ctx.World)));
            }
            case "Streak":
            {
                var source = cond.Mode == "consecutive" ? ctx.World.RoundStats.Streaks : ctx.World.RoundStats.Cumulative;
                var actual = source.TryGetValue(cond.Event!, out var v) ? v : 0;
                return CompareValues(actual, cond.Op!, cond.Value);
            }
            default:
                throw new NotSupportedException($"CONDITION_KIND_NOT_COVERED:{cond.Kind}");
        }
    }
}

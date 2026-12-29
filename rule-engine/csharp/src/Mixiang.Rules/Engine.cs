using System.Text.Json.Nodes;

namespace Mixiang.Rules;

public sealed class SimulationLimits
{
    public int MaxSteps { get; init; } = 64;
    public int MaxBindingsPerRule { get; init; } = 32;
    public int MaxQueue { get; init; } = 128;
    public static SimulationLimits Default => new();
}

public sealed class EngineConfig
{
    public int Version { get; init; } = 1;
    public int Seed { get; init; } = 20261229;
    public SimulationLimits Limits { get; init; } = SimulationLimits.Default;
}

public sealed class SimulationAbortException : Exception
{
    public string Code { get; }
    public int Steps { get; }
    public SimulationAbortException(string code, string message, int steps = 0) : base(message)
    {
        Code = code;
        Steps = steps;
    }
}

public sealed class RuleEngine
{
    public Dictionary<string, Snapshot> Timeline { get; } = new(StringComparer.Ordinal);
    public EngineConfig Config { get; }
    public int Seed => Config.Seed;
    public int Version => Config.Version;
    private string _currentSnapshotId = "snap.0000";
    private int _snapshotSeq = 0;
    private readonly Dictionary<string, RuleDef> _grayRules;

    public RuleEngine(WorldState rootWorld, EngineConfig config, IReadOnlyDictionary<string, RuleDef>? grayRules = null)
    {
        Config = config;
        _grayRules = grayRules is null
            ? new Dictionary<string, RuleDef>(StringComparer.Ordinal)
            : new Dictionary<string, RuleDef>(grayRules, StringComparer.Ordinal);
        var world = rootWorld.Clone();
        var activePlayerRules = new RuleDef?[4];
        var activeGrayRules = new List<string>();
        var triggerLocks = new List<string>();
        var unlocks = new List<string>();
        var goal = WorldQueries.ComputeGoal(world, activeGrayRules);
        var resultHash = ComputeResultHash(
            Version,
            Seed,
            round: 0,
            world,
            activePlayerRules,
            activeGrayRules,
            triggerLocks,
            evidenceAtInput: null,
            unlocks,
            goal);
        var root = new Snapshot
        {
            SnapshotId = "snap.0000",
            ParentId = null,
            BranchId = "main",
            Round = 0,
            World = world,
            ActivePlayerRules = activePlayerRules,
            ActiveGrayRules = activeGrayRules,
            TriggerLocks = triggerLocks,
            EvidenceAtInput = null,
            Unlocks = unlocks,
            Seed = Seed,
            Version = Version,
            Goal = goal,
            ResultHash = resultHash,
        };
        Timeline[root.SnapshotId] = root;
        _currentSnapshotId = root.SnapshotId;
    }

    public Snapshot GetCurrent() => Timeline[_currentSnapshotId];
    public Snapshot? GetSnapshot(string id) => Timeline.TryGetValue(id, out var snap) ? snap : null;
    public EvidenceSlot? GetEvidence() => null;

    public List<Snapshot> GetHistory(Snapshot snapshot)
    {
        var path = new List<Snapshot>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Snapshot? cur = snapshot;
        while (cur is not null && seen.Add(cur.SnapshotId))
        {
            path.Add(cur);
            cur = cur.ParentId is null ? null : GetSnapshot(cur.ParentId);
        }
        path.Reverse();
        return path;
    }

    public static string ComputeResultHash(
        int version,
        int seed,
        int round,
        WorldState world,
        RuleDef?[] activePlayerRules,
        List<string> activeGrayRules,
        List<string> triggerLocks,
        EvidenceSlot? evidenceAtInput,
        List<string> unlocks,
        GoalState goal)
    {
        var rules = new JsonArray();
        foreach (var rule in activePlayerRules
                     .Where(r => r is not null)
                     .Select(r => r!)
                     .OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            rules.Add(rule.Raw.DeepClone());
        }
        JsonNode? evidenceNode = evidenceAtInput is null
            ? null
            : new JsonObject
            {
                ["sourceSnapshotId"] = evidenceAtInput.SourceSnapshotId,
                ["objectId"] = evidenceAtInput.ObjectId,
                ["conflictType"] = evidenceAtInput.ConflictType,
                ["visiblePhenomenon"] = evidenceAtInput.VisiblePhenomenon,
                ["version"] = evidenceAtInput.Version,
                ["retainedAtRound"] = evidenceAtInput.RetainedAtRound,
            };
        var payload = new JsonObject
        {
            ["version"] = version,
            ["seed"] = seed,
            ["round"] = round,
            ["world"] = world.ToHashJson(),
            ["activePlayerRules"] = rules,
            ["activeGrayRules"] = new JsonArray(activeGrayRules.OrderBy(x => x, StringComparer.Ordinal).Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["triggerLocks"] = new JsonArray(triggerLocks.OrderBy(x => x, StringComparer.Ordinal).Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["evidenceAtInput"] = evidenceNode,
            ["unlocks"] = new JsonArray(unlocks.OrderBy(x => x, StringComparer.Ordinal).Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            ["goal"] = goal.ToJson(),
        };
        return StableJson.Sha256Hex(StableJson.Stringify(payload));
    }

    /// <summary>提交一次敲钟（ring）输入；rules 为满 4 槽（可含 null）的输入规则。</summary>
    public Snapshot Ring(RuleDef?[] rules, IReadOnlyList<string>? activateGray = null, IReadOnlyList<string>? grantUnlocks = null)
    {
        if (activateGray is { Count: > 0 }) throw new NotSupportedException("GRAY_RULES_NOT_COVERED");
        if (grantUnlocks is { Count: > 0 }) throw new NotSupportedException("UNLOCK_TOKENS_NOT_COVERED");
        var baseSnap = GetCurrent();
        var padded = PadRules(rules);
        var activePlayerRules = padded.Select(r => r).ToArray();
        var activeGrayRules = baseSnap.ActiveGrayRules.ToList();
        var unlocks = baseSnap.Unlocks.ToList();
        var result = SimulateRing(baseSnap, activePlayerRules, activeGrayRules, unlocks);
        var snapshotId = $"snap.{++_snapshotSeq:D4}";
        var branchId = baseSnap.Children.Count == 0 ? baseSnap.BranchId : $"branch:{snapshotId}";
        var snapshot = new Snapshot
        {
            SnapshotId = snapshotId,
            ParentId = baseSnap.SnapshotId,
            BranchId = branchId,
            Round = result.Round,
            World = result.World,
            ActivePlayerRules = activePlayerRules,
            ActiveGrayRules = activeGrayRules,
            TriggerLocks = result.TriggerLocks,
            EvidenceAtInput = null,
            Unlocks = unlocks,
            Seed = Seed,
            Version = Version,
            Goal = result.Goal,
            ResultHash = result.ResultHash,
            EventLog = result.EventLog,
            Trace = result.Trace,
        };
        Timeline[snapshotId] = snapshot;
        baseSnap.Children.Add(snapshotId);
        _currentSnapshotId = snapshotId;
        return snapshot;
    }

    private static RuleDef?[] PadRules(RuleDef?[]? rules)
    {
        var outRules = new RuleDef?[4];
        if (rules is null) return outRules;
        for (var i = 0; i < 4; i++) outRules[i] = i < rules.Length ? rules[i] : null;
        return outRules;
    }

    private sealed class ProposalSource
    {
        public required string RuleId { get; init; }
        public string? FireId { get; set; }
    }

    private sealed class RaiseProposal
    {
        public required string GuestId { get; init; }
        public required string SeatId { get; init; }
        public required string CupId { get; init; }
        public List<ProposalSource> Sources { get; init; } = [];
        public string Key => $"{GuestId}|{SeatId}|{CupId}";
    }

    private sealed class RingProposal
    {
        public required string BellId { get; init; }
        public required ProposalSource Source { get; init; }
    }

    private sealed class Collector
    {
        public Dictionary<string, RaiseProposal> Raises { get; } = new(StringComparer.Ordinal);
        public List<RingProposal> Rings { get; } = [];
    }

    private sealed class PlanResult
    {
        public required string Status { get; init; }
        public List<string>? TargetIds { get; init; }
        public string? TargetKey { get; init; }
        public string? Reason { get; init; }
        public string? ProposalKind { get; init; }
        public RaiseProposal? Raise { get; init; }
        public RingProposal? Ring { get; init; }
    }

    private sealed class ApplyResult
    {
        public List<EventInstance> Events { get; init; } = [];
        public HashSet<string> AcceptedFireIds { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> RejectedFireIds { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<int>> ProducedEventIdsByFire { get; } = new(StringComparer.Ordinal);
        public List<string> Diff { get; } = [];
    }

    private sealed class SimResult
    {
        public required WorldState World { get; init; }
        public int Round { get; init; }
        public required GoalState Goal { get; init; }
        public required string ResultHash { get; init; }
        public List<StepTrace> Trace { get; init; } = [];
        public List<EventLogEntry> EventLog { get; init; } = [];
        public List<string> TriggerLocks { get; init; } = [];
    }

    private SimResult SimulateRing(Snapshot baseSnap, RuleDef?[] activePlayerRules, List<string> activeGrayRules, List<string> unlocks)
    {
        if (activeGrayRules.Count > 0) throw new NotSupportedException("GRAY_RULES_NOT_COVERED");
        var working = baseSnap.World.Clone();
        var round = baseSnap.Round + 1;
        working.RoundStats = RoundStats.Empty();
        foreach (var id in working.Objects.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var obj = working.Objects[id];
            if (obj.Type == "Bell" && obj.RoundRingCount is not null) obj.RoundRingCount = 0;
        }
        working.FrozenSeatPositions = WorldQueries.ComputeFrozenPositions(working);

        var queue = new List<EventInstance>();
        var serial = 1;
        EventInstance MakeEvent(string type, string sourceRuleId, string sourceKind,
            string? subjectId = null, string? targetId = null, string? guestId = null,
            string? seatId = null, string? cupId = null, bool? legal = null,
            string? signerRuleId = null, List<string>? members = null, List<string>? sourceFireIds = null)
        {
            return new EventInstance
            {
                Serial = serial++,
                Type = type,
                SourceRuleId = sourceRuleId,
                SourceKind = sourceKind,
                SubjectId = subjectId,
                TargetId = targetId,
                GuestId = guestId,
                SeatId = seatId,
                CupId = cupId,
                Legal = legal,
                SignerRuleId = signerRuleId,
                Members = members,
                SourceFireIds = sourceFireIds,
            };
        }

        queue.Add(MakeEvent("RoundStarted", "system.round", "system"));
        var bellIds = working.Objects.Keys
            .OrderBy(k => k, StringComparer.Ordinal)
            .Where(id => working.Objects[id].Type == "Bell" && working.Objects[id].Exists)
            .ToList();
        if (bellIds.Count == 0)
        {
            throw new SimulationAbortException("CounterOverflow", "找不到可响起的钟");
        }
        queue.Add(MakeEvent("BellRung", "system.ringInput", "input", subjectId: bellIds[0], targetId: bellIds[0]));

        var trace = new List<StepTrace>();
        var eventLog = new List<EventLogEntry>();
        var steps = 0;
        var needsReview = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var locksList = new List<string>();

        var orderedRules = activePlayerRules
            .Where(r => r is not null)
            .Select(r => r!)
            .OrderBy(r => r.Id, StringComparer.Ordinal)
            .ToList();

        while (queue.Count > 0 || needsReview)
        {
            if (steps >= Config.Limits.MaxSteps)
            {
                throw new SimulationAbortException("StepLimitExceeded", "推演无法收束：超过单次输入最大步数，已回滚整个输入", steps);
            }
            var fingerprint = Fingerprint(working, queue, needsReview, locksList);
            if (!seen.Add(fingerprint))
            {
                throw new SimulationAbortException("ExactStateCycle", "推演无法收束：规范化状态精确重复且无出口，已回滚整个输入", steps);
            }

            var beforeStep = StableJson.Stringify(working.ToHashJson());
            var goalBeforeFull = WorldQueries.ComputeGoal(working, activeGrayRules);
            var priorNeedsReview = needsReview;
            EventInstance? popped = null;
            if (queue.Count > 0)
            {
                popped = queue[0];
                queue.RemoveAt(0);
            }
            var isReview = popped is null;
            var isRoundStartStep = popped?.Type == "RoundStarted";
            if (popped is not null)
            {
                eventLog.Add(new EventLogEntry
                {
                    Step = steps,
                    Direction = "popped",
                    EventId = popped.Serial,
                    Type = popped.Type,
                    SourceRuleId = popped.SourceRuleId,
                });
                if (popped.Type == "BellRung" && popped.SubjectId is not null
                    && working.Objects.TryGetValue(popped.SubjectId, out var bell)
                    && bell.Type == "Bell")
                {
                    var nextRound = (bell.RoundRingCount ?? 0) + 1;
                    var nextTotal = (bell.TotalRingCount ?? 0) + 1;
                    if (nextRound > int.MaxValue || nextTotal > int.MaxValue)
                    {
                        throw new SimulationAbortException("CounterOverflow", "钟响计数将溢出 32 位非负整数上限，已回滚整个输入", steps);
                    }
                    bell.RoundRingCount = nextRound;
                    bell.TotalRingCount = nextTotal;
                }
                var stats = working.RoundStats;
                foreach (var kind in Vocabulary.EventKinds)
                {
                    if (kind == popped.Type)
                    {
                        var next = (stats.Streaks.TryGetValue(kind, out var cur) ? cur : 0) + 1;
                        if (next > int.MaxValue) throw new SimulationAbortException("CounterOverflow", "连续事件计数溢出，已回滚整个输入", steps);
                        stats.Streaks[kind] = next;
                    }
                    else if (stats.Streaks.TryGetValue(kind, out var cur) && cur != 0)
                    {
                        stats.Streaks[kind] = 0;
                    }
                }
                var nextCount = (stats.EventCounts.TryGetValue(popped.Type, out var c) ? c : 0) + 1;
                var nextCum = (stats.Cumulative.TryGetValue(popped.Type, out var cu) ? cu : 0) + 1;
                if (nextCount > int.MaxValue || nextCum > int.MaxValue)
                {
                    throw new SimulationAbortException("CounterOverflow", "事件统计计数溢出，已回滚整个输入", steps);
                }
                stats.EventCounts[popped.Type] = nextCount;
                stats.Cumulative[popped.Type] = nextCum;
            }

            var view = working.Clone();
            var ctx = new EvalContext { World = view, Evidence = null, Event = popped };
            var fires = new List<TraceFire>();
            var misses = new List<TraceMiss>();
            var collector = new Collector();

            foreach (var rule in orderedRules)
            {
                var isPersistent = rule.Trigger is null;
                var shouldEvaluate = isRoundStartStep
                    ? rule.Trigger is not null && popped is not null && TriggerMatches(rule.Trigger, popped)
                    : isReview
                        ? isPersistent
                        : isPersistent || (rule.Trigger is not null && popped is not null && TriggerMatches(rule.Trigger, popped));
                if (!shouldEvaluate) continue;
                if (isPersistent) throw new NotSupportedException("PERSISTENT_RULE_NOT_COVERED");

                var subjects = SelectSubjects(rule.Subject, ctx);
                if (subjects.Count == 0)
                {
                    misses.Add(new TraceMiss { RuleId = rule.Id, Reason = "NoSubjectMatch" });
                    continue;
                }
                if (subjects.Count > Config.Limits.MaxBindingsPerRule)
                {
                    throw new SimulationAbortException("BindingLimitExceeded", $"推演无法收束：规则 {rule.Id} 单步绑定数超过 {Config.Limits.MaxBindingsPerRule}，已回滚整个输入", steps);
                }
                var completeBindings = new List<Dictionary<string, string>>();
                foreach (var subject in subjects)
                {
                    var states = new List<Dictionary<string, string>>
                    {
                        new(StringComparer.Ordinal) { ["self"] = subject },
                    };
                    foreach (var cond in rule.Conditions)
                    {
                        var nextStates = new List<Dictionary<string, string>>();
                        foreach (var state in states)
                        {
                            nextStates.AddRange(ExprEvaluator.ExpandCondition(cond, state, ctx));
                        }
                        states = nextStates;
                        if (states.Count == 0) break;
                    }
                    if (states.Count == 0)
                    {
                        misses.Add(new TraceMiss { RuleId = rule.Id, SubjectId = subject, Reason = "ConditionsNotSatisfied" });
                    }
                    foreach (var state in states)
                    {
                        completeBindings.Add(state);
                        if (completeBindings.Count > Config.Limits.MaxBindingsPerRule)
                        {
                            throw new SimulationAbortException("BindingLimitExceeded", $"推演无法收束：规则 {rule.Id} 单步绑定数超过 {Config.Limits.MaxBindingsPerRule}，已回滚整个输入", steps);
                        }
                    }
                }

                foreach (var env in completeBindings)
                {
                    var exceptionHit = rule.Exception is not null && ExprEvaluator.EvalConditionBoolean(rule.Exception, env, ctx);
                    if (exceptionHit)
                    {
                        misses.Add(new TraceMiss { RuleId = rule.Id, SubjectId = env["self"], Reason = "Exception" });
                        continue;
                    }
                    var plan = PlanAction(rule, env, ctx);
                    var fireId = $"S{steps}.E{(popped is not null ? popped.Serial.ToString() : "R")}.{rule.Id}.{fires.Count}";
                    if (plan.Status == "skipped")
                    {
                        fires.Add(new TraceFire
                        {
                            FireId = fireId,
                            EventId = popped?.Serial,
                            RuleId = rule.Id,
                            Binding = new Dictionary<string, string>(env, StringComparer.Ordinal),
                            Action = rule.Action.Kind,
                            Status = "skipped",
                            Reason = plan.Reason,
                            TargetIds = plan.TargetIds,
                        });
                        misses.Add(new TraceMiss { RuleId = rule.Id, SubjectId = env["self"], Reason = plan.Reason ?? "Skipped" });
                        continue;
                    }
                    if (plan.Raise is not null)
                    {
                        var source = new ProposalSource { RuleId = rule.Id, FireId = fireId };
                        plan.Raise.Sources.Add(source);
                        if (!collector.Raises.TryGetValue(plan.Raise.Key, out var existing))
                        {
                            collector.Raises[plan.Raise.Key] = plan.Raise;
                        }
                        else
                        {
                            existing.Sources.Add(source);
                        }
                    }
                    else if (plan.Ring is not null)
                    {
                        plan.Ring.Source.FireId = fireId;
                        collector.Rings.Add(plan.Ring);
                    }
                    else
                    {
                        throw new NotSupportedException("PROPOSAL_NOT_COVERED");
                    }
                    fires.Add(new TraceFire
                    {
                        FireId = fireId,
                        EventId = popped?.Serial,
                        RuleId = rule.Id,
                        Binding = new Dictionary<string, string>(env, StringComparer.Ordinal),
                        Action = rule.Action.Kind,
                        Status = plan.Status,
                        TargetIds = plan.TargetIds,
                        Reason = plan.Reason,
                    });
                }
            }

            var applied = ApplyProposals(working, view, collector, MakeEvent);
            foreach (var fire in fires)
            {
                if (fire.FireId is null) continue;
                fire.ProducedEventIds = applied.ProducedEventIdsByFire.TryGetValue(fire.FireId, out var produced)
                    ? produced.OrderBy(x => x).ToList()
                    : [];
                if (fire.Status == "skipped") fire.Outcome = "skipped";
                else if (fire.Status == "ambiguous") fire.Outcome = "ambiguous";
                else if (applied.AcceptedFireIds.Contains(fire.FireId)) fire.Outcome = fire.Status == "noop" ? "noop" : "accepted";
                else if (applied.RejectedFireIds.TryGetValue(fire.FireId, out var rejection))
                {
                    fire.Outcome = "rejected";
                    fire.RejectionReason = rejection;
                }
                else
                {
                    fire.Outcome = "skipped";
                    fire.RejectionReason = fire.RejectionReason ?? "提案未写入";
                }
            }

            var batch = NormalizeEventBatch(applied.Events);
            if (queue.Count + batch.Count > Config.Limits.MaxQueue)
            {
                throw new SimulationAbortException("QueueLimitExceeded", "推演无法收束：事件队列超过上限，已回滚整个输入", steps);
            }
            queue.AddRange(batch);
            foreach (var ev in batch)
            {
                eventLog.Add(new EventLogEntry
                {
                    Step = steps,
                    Direction = "dispatched",
                    EventId = ev.Serial,
                    Type = ev.Type,
                    SourceRuleId = ev.SourceRuleId,
                });
            }

            var goal = WorldQueries.ComputeGoal(working, activeGrayRules);
            var afterStep = StableJson.Stringify(working.ToHashJson());
            var factChanged = beforeStep != afterStep;
            needsReview = popped?.Type == "RoundStarted"
                ? priorNeedsReview || factChanged
                : factChanged;

            trace.Add(new StepTrace
            {
                Step = steps,
                Kind = isReview ? "review" : "event",
                Event = popped,
                EventId = popped?.Serial,
                Fires = fires,
                Misses = misses,
                EventsDispatched = batch,
                GoalBefore = goalBeforeFull,
                Goal = goal,
            });
            steps += 1;
        }

        var normalized = working.Normalize();
        var finalGoal = WorldQueries.ComputeGoal(normalized, activeGrayRules);
        var locksSorted = locksList.OrderBy(x => x, StringComparer.Ordinal).ToList();
        var resultHash = ComputeResultHash(
            Version,
            Seed,
            round,
            normalized,
            activePlayerRules,
            activeGrayRules,
            locksSorted,
            evidenceAtInput: null,
            unlocks,
            finalGoal);
        return new SimResult
        {
            World = normalized,
            Round = round,
            Goal = finalGoal,
            ResultHash = resultHash,
            Trace = trace,
            EventLog = eventLog,
            TriggerLocks = locksSorted,
        };
    }

    private static string Fingerprint(WorldState world, List<EventInstance> queue, bool needsReview, List<string> locks)
    {
        var queueArr = new JsonArray();
        foreach (var e in queue)
        {
            var o = new JsonObject
            {
                ["type"] = e.Type,
                ["sourceRuleId"] = e.SourceRuleId,
                ["sourceKind"] = e.SourceKind,
            };
            if (e.SubjectId is not null) o["subjectId"] = e.SubjectId;
            if (e.TargetId is not null) o["targetId"] = e.TargetId;
            if (e.GuestId is not null) o["guestId"] = e.GuestId;
            if (e.SeatId is not null) o["seatId"] = e.SeatId;
            if (e.CupId is not null) o["cupId"] = e.CupId;
            if (e.Legal is not null) o["legal"] = e.Legal.Value;
            if (e.SignerRuleId is not null) o["signerRuleId"] = e.SignerRuleId;
            if (e.Members is not null) o["members"] = new JsonArray(e.Members.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
            queueArr.Add(o);
        }
        var payload = new JsonObject
        {
            ["world"] = world.ToHashJson(),
            ["queue"] = queueArr,
            ["needsReview"] = needsReview,
            ["locks"] = new JsonArray(locks.OrderBy(x => x, StringComparer.Ordinal).Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
        };
        return StableJson.Stringify(payload);
    }

    private static bool TriggerMatches(EventTrigger trigger, EventInstance ev)
    {
        if (trigger.Event != ev.Type) return false;
        if (trigger.Legal is not null && ev.Legal != trigger.Legal) return false;
        if (trigger.GuestId is not null && ev.GuestId != trigger.GuestId && ev.SubjectId != trigger.GuestId) return false;
        // EventInstance 当前没有 observerId 字段；与 TS 一致，undefined 时不拦。
        return true;
    }

    private static List<string> SelectSubjects(SubjectSelector selector, EvalContext ctx)
    {
        var world = ctx.World;
        switch (selector.Kind)
        {
            case "id":
                return world.Objects.TryGetValue(selector.Id!, out var obj) && obj.Exists ? [selector.Id!] : [];
            case "eventSubject":
            {
                var e = ctx.Event;
                if (e is null) return [];
                var id = e.GuestId ?? e.SubjectId;
                return id is not null && world.Objects.TryGetValue(id, out var o) && o.Exists ? [id] : [];
            }
            case "provenMaster":
                return world.ProofLedger
                    .Where(id => world.Objects.TryGetValue(id, out var o) && o.Exists)
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .ToList();
            case "type":
                return world.Objects.Keys
                    .OrderBy(k => k, StringComparer.Ordinal)
                    .Where(id =>
                    {
                        var obj = world.Objects[id];
                        if (!obj.Exists) return false;
                        if (selector.Type is not null && obj.Type != selector.Type) return false;
                        if (selector.Identity is not null && !obj.Identities.Contains(selector.Identity)) return false;
                        if (selector.AlsoIdentity is not null && !obj.Identities.Contains(selector.AlsoIdentity)) return false;
                        if (selector.ExcludeIdentity is not null && obj.Identities.Contains(selector.ExcludeIdentity)) return false;
                        if (selector.Seated == "seated" && !world.Relations.SeatedAt.ContainsKey(id)) return false;
                        if (selector.Seated == "unseated" && world.Relations.SeatedAt.ContainsKey(id)) return false;
                        return true;
                    })
                    .ToList();
            default:
                throw new NotSupportedException($"SUBJECT_KIND_NOT_COVERED:{selector.Kind}");
        }
    }

    private static PlanResult PlanAction(RuleDef rule, Dictionary<string, string> env, EvalContext ctx)
    {
        var view = ctx.World;
        var selfId = env["self"];
        var source = new ProposalSource { RuleId = rule.Id };
        var act = rule.Action;
        var polarity = act.Polarity;
        if (!view.Objects.TryGetValue(selfId, out var subject)) return new PlanResult { Status = "skipped", Reason = "SubjectMissing" };
        if (subject.Type == "Banquet") return new PlanResult { Status = "skipped", Reason = "TargetProtected" };

        if (act.Kind == "Ring")
        {
            if (subject.Type != "Bell") return new PlanResult { Status = "skipped", Reason = "SubjectNotBell" };
            return new PlanResult
            {
                Status = "proposed",
                TargetIds = [selfId],
                TargetKey = selfId,
                Ring = new RingProposal { BellId = selfId, Source = source },
            };
        }
        if (act.Kind != "Raise")
        {
            throw new NotSupportedException($"ACTION_NOT_COVERED:{act.Kind}");
        }
        if (polarity != "add" && polarity != "remove")
        {
            throw new NotSupportedException($"POLARITY_NOT_COVERED:{polarity}");
        }
        var targetExpr = act.Target;
        if (targetExpr is null) return new PlanResult { Status = "skipped", Reason = "TargetMissing" };
        var resolved = ExprEvaluator.ResolveEntities(targetExpr, env, ctx);
        if (resolved.Count == 0) return new PlanResult { Status = "skipped", Reason = "TargetMissing" };
        if (resolved.Count > 1) throw new NotSupportedException("AMBIGUOUS_TARGET_NOT_COVERED");
        var targetId = resolved[0];
        var targetObj = view.Objects[targetId];
        if (targetObj.Type != "Cup")
        {
            return new PlanResult { Status = "skipped", Reason = "TargetNotCup", TargetIds = resolved };
        }
        if (!WorldQueries.IsEligibleGuest(view, selfId))
        {
            return new PlanResult { Status = "skipped", Reason = "GuestNotEligible", TargetIds = resolved };
        }
        if (!view.Relations.SeatedAt.TryGetValue(selfId, out var seatId))
        {
            return new PlanResult { Status = "skipped", Reason = "NotSeated", TargetIds = resolved };
        }
        var correspondingCups = WorldQueries.GetCorresponding(view, seatId, "Cup");
        if (!correspondingCups.Contains(targetId))
        {
            return new PlanResult { Status = "skipped", Reason = "NotCorrespondingCup", TargetIds = resolved };
        }
        if (!view.Relations.Belongs.TryGetValue(targetId, out var owner) || owner != selfId)
        {
            return new PlanResult { Status = "skipped", Reason = "DoesNotOwnCup", TargetIds = resolved };
        }
        if (polarity == "remove") throw new NotSupportedException("RAISE_REMOVE_NOT_COVERED");
        return new PlanResult
        {
            Status = "proposed",
            TargetIds = resolved,
            TargetKey = $"{seatId}|{targetId}",
            ProposalKind = "raise",
            Raise = new RaiseProposal { GuestId = selfId, SeatId = seatId, CupId = targetId },
        };
    }

    private static List<string> FireIdsOf(IEnumerable<ProposalSource> sources)
    {
        return ExprEvaluator.SortedUnique(sources.Select(s => s.FireId).Where(id => !string.IsNullOrEmpty(id)).Select(id => id!));
    }

    private static ApplyResult ApplyProposals(
        WorldState working,
        WorldState view,
        Collector collector,
        Func<string, string, string, string?, string?, string?, string?, string?, bool?, string?, List<string>?, List<string>?, EventInstance> makeEvent)
    {
        var result = new ApplyResult();
        void AcceptSources(IEnumerable<ProposalSource> sources)
        {
            foreach (var s in sources)
            {
                if (s.FireId is not null)
                {
                    result.AcceptedFireIds.Add(s.FireId);
                    if (!result.ProducedEventIdsByFire.ContainsKey(s.FireId)) result.ProducedEventIdsByFire[s.FireId] = [];
                }
            }
        }
        void RecordProduced(IEnumerable<ProposalSource> sources, EventInstance ev)
        {
            foreach (var fireId in FireIdsOf(sources))
            {
                if (!result.ProducedEventIdsByFire.TryGetValue(fireId, out var list))
                {
                    list = [];
                    result.ProducedEventIdsByFire[fireId] = list;
                }
                if (!list.Contains(ev.Serial)) list.Add(ev.Serial);
            }
        }

        // 5) Ring：每个成功提案产生一次钟响事件（计数在消费事件时递增）
        foreach (var r in collector.Rings
                     .OrderBy(x => $"{x.Source.RuleId}|{x.BellId}", StringComparer.Ordinal)
                     .ToList())
        {
            AcceptSources([r.Source]);
            var bellEvent = makeEvent("BellRung", r.Source.RuleId, "rule",
                r.BellId, r.BellId, null, null, null, null, null, null, FireIdsOf([r.Source]));
            result.Events.Add(bellEvent);
            RecordProduced([r.Source], bellEvent);
        }

        // 6) Raise：同人同杯合并；成功者恰好覆盖步首全部有效入席宾客且非空时派发一次全员举杯
        var stepStartSeated = WorldQueries.EffectiveSeatedGuests(view);
        var successfulRaisers = new HashSet<string>(StringComparer.Ordinal);
        var raiseList = collector.Raises.Values.OrderBy(r => r.Key, StringComparer.Ordinal).ToList();
        foreach (var r in raiseList)
        {
            AcceptSources(r.Sources);
            if (working.Objects.TryGetValue(r.GuestId, out var guest)) guest.Raised = true;
            if (working.Objects.TryGetValue(r.CupId, out var cup)) cup.Raised = true;
            var already = working.RoundStats.RaiseRecords.Any(x => x.GuestId == r.GuestId && x.SeatId == r.SeatId && x.CupId == r.CupId);
            if (!already)
            {
                working.RoundStats.RaiseRecords.Add(new RaiseRecord { GuestId = r.GuestId, SeatId = r.SeatId, CupId = r.CupId });
                result.Diff.Add($"raise:{r.GuestId}@{r.SeatId}:{r.CupId}");
            }
            successfulRaisers.Add(r.GuestId);
            var sourceIds = ExprEvaluator.SortedUnique(r.Sources.Select(s => s.RuleId));
            var raiseEvent = makeEvent("RaiseSucceeded", string.Join("+", sourceIds), "rule",
                r.GuestId, r.CupId, r.GuestId, r.SeatId, r.CupId, null, null, null, FireIdsOf(r.Sources));
            result.Events.Add(raiseEvent);
            RecordProduced(r.Sources, raiseEvent);
            if (r.GuestId == r.CupId)
            {
                throw new NotSupportedException("SELF_RAISE_ANOMALY_NOT_COVERED");
            }
        }
        if (successfulRaisers.Count > 0 && stepStartSeated.Count > 0)
        {
            var same = successfulRaisers.Count == stepStartSeated.Count && stepStartSeated.All(successfulRaisers.Contains);
            if (same)
            {
                var members = stepStartSeated.OrderBy(x => x, StringComparer.Ordinal).ToList();
                var allRaiseSources = raiseList.SelectMany(r => r.Sources).ToList();
                var membersJoined = string.Join(",", members);
                var allRaisedEvent = makeEvent("AllSeatedRaised", "system.allSeatedRaised", "system",
                    membersJoined, membersJoined, null, null, null, null, null, members, FireIdsOf(allRaiseSources));
                result.Events.Add(allRaisedEvent);
                RecordProduced(allRaiseSources, allRaisedEvent);
                result.Diff.Add($"allSeatedRaised:{membersJoined}");
            }
        }

        // 6b) 同轮后续写入若造成离席/换主/失去资格，立即清掉不再成立的举杯记录
        var beforePrune = working.RoundStats.RaiseRecords.Count;
        working.RoundStats.RaiseRecords = working.RoundStats.RaiseRecords.Where(r =>
        {
            if (!working.Objects.TryGetValue(r.GuestId, out var guest) || !guest.Exists) return false;
            if (!guest.Identities.Contains("Guest") || guest.Identities.Contains("Nonexistent")) return false;
            if (!working.Relations.SeatedAt.TryGetValue(r.GuestId, out var seat) || seat != r.SeatId) return false;
            if (!WorldQueries.GetCorresponding(working, r.SeatId, "Cup").Contains(r.CupId)) return false;
            if (!working.Relations.Belongs.TryGetValue(r.CupId, out var owner) || owner != r.GuestId) return false;
            return true;
        }).ToList();
        if (working.RoundStats.RaiseRecords.Count != beforePrune) result.Diff.Add("pruneInvalidRaiseRecords");

        foreach (var list in result.ProducedEventIdsByFire.Values) list.Sort();
        return result;
    }

    private static List<EventInstance> NormalizeEventBatch(List<EventInstance> events)
    {
        return events
            .Select((e, index) => (e, index))
            .OrderBy(x => Vocabulary.EventPriority[x.e.Type])
            .ThenBy(x => x.e.SourceRuleId ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(x => x.e.SubjectId ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(x => x.e.TargetId ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(x => x.e.Type, StringComparer.Ordinal)
            .ThenBy(x => x.e.Members is null ? string.Empty : string.Join(",", x.e.Members), StringComparer.Ordinal)
            .ThenBy(x => x.e.Legal is null ? string.Empty : (x.e.Legal.Value ? "true" : "false"), StringComparer.Ordinal)
            .ThenBy(x => x.index)
            .Select(x => x.e)
            .ToList();
    }
}

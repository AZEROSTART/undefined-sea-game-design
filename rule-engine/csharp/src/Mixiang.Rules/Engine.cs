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

public sealed class EvidenceInput
{
    public required string ObjectId { get; init; }
    public string? ConflictType { get; init; }
    public string? VisiblePhenomenon { get; init; }
    public string? SourceSnapshotId { get; init; }
}

public sealed class EvidenceOutcome
{
    public bool Ok { get; init; }
    public EvidenceSlot? Evidence { get; init; }
    public string? Code { get; init; }
    public string? Message { get; init; }
}

public sealed class PreviewOutcome
{
    public bool Ok { get; init; }
    public string Phase { get; init; } = "simulation";
    public List<ValidationIssue> Issues { get; init; } = [];
    public string? Code { get; init; }
    public string? Message { get; init; }
    public Snapshot? BaseSnapshot { get; init; }
    public Snapshot? PreviewSnapshot { get; init; }
    public bool SilentOpen { get; init; }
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
    private EvidenceSlot? _evidenceSlot;
    private static readonly HashSet<string> KnownUnlocks = new(StringComparer.Ordinal) { "become:Nonexistent" };

    public static Dictionary<string, RuleDef> LoadDefaultGrayRules()
    {
        var dict = new Dictionary<string, RuleDef>(StringComparer.Ordinal);
        foreach (var (id, node) in TrustedSpec.TrustedGrayRules())
        {
            if (node is not null) dict[id] = RuleParser.Parse(node);
        }
        return dict;
    }

    public RuleEngine(WorldState rootWorld, EngineConfig config, IReadOnlyDictionary<string, RuleDef>? grayRules = null)
    {
        Config = config;
        _grayRules = grayRules is null
            ? LoadDefaultGrayRules()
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
    public EvidenceSlot? GetEvidence() => CloneEvidence(_evidenceSlot);

    public static EvidenceSlot? CloneEvidence(EvidenceSlot? ev)
    {
        if (ev is null) return null;
        return new EvidenceSlot
        {
            SourceSnapshotId = ev.SourceSnapshotId,
            ObjectId = ev.ObjectId,
            ConflictType = ev.ConflictType,
            VisiblePhenomenon = ev.VisiblePhenomenon,
            Version = ev.Version,
            RetainedAtRound = ev.RetainedAtRound,
        };
    }

    public EvidenceOutcome RetainEvidence(EvidenceInput input, bool confirmReplace = false)
    {
        if (_evidenceSlot is not null && !confirmReplace)
        {
            return new EvidenceOutcome
            {
                Ok = false,
                Code = "EVIDENCE_REPLACE_CONFIRM",
                Message = "异常保留槽已有证据；替换需显式确认",
            };
        }
        var sourceId = input.SourceSnapshotId ?? _currentSnapshotId;
        if (!Timeline.TryGetValue(sourceId, out var source))
        {
            return new EvidenceOutcome
            {
                Ok = false,
                Code = "EVIDENCE_SOURCE_MISSING",
                Message = $"来源快照不存在：{sourceId}",
            };
        }
        if (!source.World.Objects.TryGetValue(input.ObjectId, out var obj) || !obj.Exists)
        {
            return new EvidenceOutcome
            {
                Ok = false,
                Code = "EVIDENCE_OBJECT_MISSING",
                Message = $"对象不存在：{input.ObjectId}",
            };
        }
        var evidence = new EvidenceSlot
        {
            SourceSnapshotId = sourceId,
            ObjectId = input.ObjectId,
            ConflictType = input.ConflictType ?? "Ownerless",
            VisiblePhenomenon = input.VisiblePhenomenon ?? "悬空",
            Version = Version,
            RetainedAtRound = source.Round,
        };
        _evidenceSlot = evidence;
        return new EvidenceOutcome { Ok = true, Evidence = CloneEvidence(evidence) };
    }

    public bool ClearEvidence()
    {
        var cleared = _evidenceSlot is not null;
        _evidenceSlot = null;
        return cleared;
    }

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
                     .OrderBy(r => r.Id, JsCollation.Comparer.Instance))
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
        return OpenRound(rules, silentOpen: false, activateGray, grantUnlocks);
    }

    /// <summary>提交一次静默开轮（silentOpen）：不产生输入钟响，只消费回合开始与规则连锁。</summary>
    public Snapshot SilentOpen(RuleDef?[] rules, IReadOnlyList<string>? activateGray = null, IReadOnlyList<string>? grantUnlocks = null)
    {
        return OpenRound(rules, silentOpen: true, activateGray, grantUnlocks);
    }

    /// <summary>
    /// 无副作用预演：与 Ring/SilentOpen 共用草稿校验与真实模拟器，但不写时间线、不移动当前快照、
    /// 不改异常槽/分支/发现；返回一个未注册的 preview 快照供 UI 展示差异。
    /// </summary>
    public PreviewOutcome Preview(RuleDef?[] rules, bool silentOpen = false, IReadOnlyList<string>? activateGray = null, IReadOnlyList<string>? grantUnlocks = null)
    {
        var baseSnap = GetCurrent();
        var issues = new List<ValidationIssue>();
        var activateList = (activateGray ?? []).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var grantList = (grantUnlocks ?? []).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        foreach (var gid in activateList)
        {
            if (!_grayRules.ContainsKey(gid)) issues.Add(new ValidationIssue { Code = "UNKNOWN_GRAY_RULE", Message = $"未知灰色规则：{gid}" });
        }
        foreach (var u in grantList)
        {
            if (!KnownUnlocks.Contains(u)) issues.Add(new ValidationIssue { Code = "UNKNOWN_UNLOCK", Message = $"未知解锁令牌：{u}" });
        }
        var rawDraft = new JsonArray();
        if (rules is not null)
        {
            foreach (var r in rules) rawDraft.Add(r is null ? null : r.Raw.DeepClone());
        }
        var effectiveUnlocks = baseSnap.Unlocks.Concat(grantList).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        issues.AddRange(DraftValidator.ValidateDraft(rawDraft, baseSnap.World, effectiveUnlocks));
        if (issues.Count > 0)
        {
            return new PreviewOutcome { Ok = false, Phase = "validation", Issues = issues, BaseSnapshot = baseSnap, SilentOpen = silentOpen, Code = issues[0].Code, Message = issues[0].Message };
        }
        var padded = PadRules(rules);
        var activeGrayRules = baseSnap.ActiveGrayRules.Concat(activateList).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var unlocks = baseSnap.Unlocks.Concat(grantList).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var keptRuleIds = ComputeKeptRuleIds(baseSnap, padded, activeGrayRules);
        var initialLocks = baseSnap.TriggerLocks.Where(key => keptRuleIds.Contains(key.Split('|')[0])).ToList();
        var evidenceAtInput = CloneEvidence(_evidenceSlot);
        try
        {
            var result = Simulate(baseSnap, padded, activeGrayRules, unlocks, initialLocks,
                silentOpen ? "silentOpen" : "ring", null, null, evidenceAtInput, keptRuleIds);
            var synthetic = new Snapshot
            {
                SnapshotId = $"preview:{baseSnap.SnapshotId}",
                ParentId = baseSnap.SnapshotId,
                BranchId = "preview",
                Round = result.Round,
                World = result.World,
                ActivePlayerRules = padded,
                ActiveGrayRules = result.ActiveGrayRules,
                TriggerLocks = result.TriggerLocks,
                EvidenceAtInput = evidenceAtInput,
                Unlocks = unlocks,
                Seed = Seed,
                Version = Version,
                Goal = result.Goal,
                ResultHash = result.ResultHash,
                EventLog = result.EventLog,
                Trace = result.Trace,
                Children = [],
                InputCommand = silentOpen ? "silentOpen" : "ring",
                InputTargetId = null,
            };
            return new PreviewOutcome { Ok = true, Phase = "ok", BaseSnapshot = baseSnap, PreviewSnapshot = synthetic, SilentOpen = silentOpen };
        }
        catch (SimulationAbortException ex)
        {
            return new PreviewOutcome { Ok = false, Phase = "simulation", Code = ex.Code, Message = ex.Message, BaseSnapshot = baseSnap, SilentOpen = silentOpen };
        }
    }

    /// <summary>回溯到时间线已有快照：只改当前指针，不删除旧分支、不新增快照。</summary>
    public Snapshot Backtrack(string snapshotId)
    {
        if (!Timeline.TryGetValue(snapshotId, out var snapshot))
        {
            throw new KeyNotFoundException($"快照不存在：{snapshotId}");
        }
        _currentSnapshotId = snapshotId;
        return snapshot;
    }

    private Snapshot OpenRound(RuleDef?[] rules, bool silentOpen, IReadOnlyList<string>? activateGray, IReadOnlyList<string>? grantUnlocks)
    {
        var baseSnap = GetCurrent();
        // 草稿校验先于任何状态/序号变更：支持动作的非法草稿被拒绝后时间线保持不变。
        var preIssues = new List<ValidationIssue>();
        var activateList = (activateGray ?? []).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var grantList = (grantUnlocks ?? []).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        foreach (var gid in activateList)
        {
            if (!_grayRules.ContainsKey(gid))
            {
                preIssues.Add(new ValidationIssue { Code = "UNKNOWN_GRAY_RULE", Message = $"未知灰色规则：{gid}" });
            }
        }
        foreach (var u in grantList)
        {
            if (!KnownUnlocks.Contains(u))
            {
                preIssues.Add(new ValidationIssue { Code = "UNKNOWN_UNLOCK", Message = $"未知解锁令牌：{u}" });
            }
        }
        var rawDraft = new JsonArray();
        if (rules is not null)
        {
            foreach (var r in rules)
            {
                rawDraft.Add(r is null ? null : r.Raw.DeepClone());
            }
        }
        var effectiveUnlocks = baseSnap.Unlocks
            .Concat(grantList)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
        var issues = DraftValidator.ValidateDraft(rawDraft, baseSnap.World, effectiveUnlocks);
        preIssues.AddRange(issues);
        if (preIssues.Count > 0) throw new RuleValidationException(preIssues);

        var padded = PadRules(rules);
        var activePlayerRules = padded.Select(r => r).ToArray();
        var activeGrayRules = baseSnap.ActiveGrayRules.Concat(activateList)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
        var unlocks = baseSnap.Unlocks.Concat(grantList)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        // 规则锁名空间：只有 ID 与内容都保持不变的规则保留锁；重装重置（对应 TS canonicalRule 比较）。
        var keptRuleIds = ComputeKeptRuleIds(baseSnap, activePlayerRules, activeGrayRules);
        var initialLocks = baseSnap.TriggerLocks
            .Where(key => keptRuleIds.Contains(key.Split('|')[0]))
            .ToList();
        var evidenceAtInput = CloneEvidence(_evidenceSlot);

        var result = Simulate(baseSnap, activePlayerRules, activeGrayRules, unlocks, initialLocks,
            silentOpen ? "silentOpen" : "ring", null, null, evidenceAtInput, keptRuleIds);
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
            ActiveGrayRules = result.ActiveGrayRules,
            TriggerLocks = result.TriggerLocks,
            EvidenceAtInput = evidenceAtInput,
            Unlocks = unlocks,
            Seed = Seed,
            Version = Version,
            Goal = result.Goal,
            ResultHash = result.ResultHash,
            EventLog = result.EventLog,
            Trace = result.Trace,
            InputCommand = silentOpen ? "silentOpen" : "ring",
            InputTargetId = null,
        };
        Timeline[snapshotId] = snapshot;
        baseSnap.Children.Add(snapshotId);
        _currentSnapshotId = snapshotId;
        return snapshot;
    }

    private HashSet<string> ComputeKeptRuleIds(Snapshot baseSnap, RuleDef?[] activePlayerRules, List<string> activeGrayRules)
    {
        var baseRuleMap = new Dictionary<string, RuleDef>(StringComparer.Ordinal);
        foreach (var r in baseSnap.ActivePlayerRules) if (r is not null) baseRuleMap[r.Id] = r;
        foreach (var gid in baseSnap.ActiveGrayRules)
        {
            if (_grayRules.TryGetValue(gid, out var g)) baseRuleMap[g.Id] = g;
        }
        var newRuleMap = new Dictionary<string, RuleDef>(StringComparer.Ordinal);
        foreach (var r in activePlayerRules) if (r is not null) newRuleMap[r.Id] = r;
        foreach (var gid in activeGrayRules)
        {
            if (_grayRules.TryGetValue(gid, out var g)) newRuleMap[g.Id] = g;
        }
        var keptRuleIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (rid, rule) in newRuleMap)
        {
            if (baseRuleMap.TryGetValue(rid, out var old)
                && StableJson.Stringify(old.Raw) == StableJson.Stringify(rule.Raw))
            {
                keptRuleIds.Add(rid);
            }
        }
        return keptRuleIds;
    }

    /// <summary>手动离席输入：移除占座边与举杯记录，派发 legal=false 的 Leave；不签发合法离席记录。</summary>
    public Snapshot ManualLeave(string? guestId, string? seatId)
    {
        var baseSnap = GetCurrent();
        var issues = new List<ValidationIssue>();
        if (string.IsNullOrEmpty(guestId) || string.IsNullOrEmpty(seatId))
        {
            issues.Add(new ValidationIssue { Code = "INVALID_LEAVE", Message = "手动离开必须提供 guestId 与 seatId" });
        }
        else if (!baseSnap.World.Relations.SeatedAt.TryGetValue(guestId, out var seated) || seated != seatId)
        {
            issues.Add(new ValidationIssue { Code = "NOT_SEATED", Message = $"{guestId} 当前并未入席 {seatId}" });
        }
        if (issues.Count > 0) throw new RuleValidationException(issues);

        var activePlayerRules = baseSnap.ActivePlayerRules.Select(r => r).ToArray();
        var activeGrayRules = baseSnap.ActiveGrayRules.ToList();
        var unlocks = baseSnap.Unlocks.ToList();
        var keptRuleIds = ComputeKeptRuleIds(baseSnap, activePlayerRules, activeGrayRules);
        var initialLocks = baseSnap.TriggerLocks
            .Where(key => keptRuleIds.Contains(key.Split('|')[0]))
            .ToList();
        var evidenceAtInput = CloneEvidence(_evidenceSlot);
        var result = Simulate(baseSnap, activePlayerRules, activeGrayRules, unlocks, initialLocks,
            "manualLeave", guestId, seatId, evidenceAtInput, keptRuleIds);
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
            ActiveGrayRules = result.ActiveGrayRules,
            TriggerLocks = result.TriggerLocks,
            EvidenceAtInput = evidenceAtInput,
            Unlocks = unlocks,
            Seed = Seed,
            Version = Version,
            Goal = result.Goal,
            ResultHash = result.ResultHash,
            EventLog = result.EventLog,
            Trace = result.Trace,
            InputCommand = "manualLeave",
            InputTargetId = guestId,
        };
        Timeline[snapshotId] = snapshot;
        baseSnap.Children.Add(snapshotId);
        _currentSnapshotId = snapshotId;
        return snapshot;
    }

    /// <summary>注视输入：targetId 为 null 表示移开视线；同一目标不生成新快照。非法目标不写时间线。</summary>
    public Snapshot Focus(string? targetId, bool targetProvided = true)
    {
        var baseSnap = GetCurrent();
        var issues = new List<ValidationIssue>();
        if (!targetProvided)
        {
            issues.Add(new ValidationIssue { Code = "INVALID_FOCUS_TARGET", Message = "焦点输入必须提供 targetId（可为 null）" });
        }
        else if (targetId is not null)
        {
            if (!baseSnap.World.Objects.TryGetValue(targetId, out var target) || !target.Exists || target.Type == "Banquet")
            {
                issues.Add(new ValidationIssue { Code = "INVALID_FOCUS_TARGET", Message = $"不能注视目标：{targetId}" });
            }
        }
        if (issues.Count > 0) throw new RuleValidationException(issues);
        if (targetId == baseSnap.World.FocusId) return baseSnap;

        var activePlayerRules = baseSnap.ActivePlayerRules.Select(r => r).ToArray();
        var activeGrayRules = baseSnap.ActiveGrayRules.ToList();
        var unlocks = baseSnap.Unlocks.ToList();
        var keptRuleIds = ComputeKeptRuleIds(baseSnap, activePlayerRules, activeGrayRules);
        var initialLocks = baseSnap.TriggerLocks
            .Where(key => keptRuleIds.Contains(key.Split('|')[0]))
            .ToList();
        var evidenceAtInput = CloneEvidence(_evidenceSlot);
        var result = Simulate(baseSnap, activePlayerRules, activeGrayRules, unlocks, initialLocks,
            "focus", null, null, evidenceAtInput, keptRuleIds, targetId);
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
            ActiveGrayRules = result.ActiveGrayRules,
            TriggerLocks = result.TriggerLocks,
            EvidenceAtInput = evidenceAtInput,
            Unlocks = unlocks,
            Seed = Seed,
            Version = Version,
            Goal = result.Goal,
            ResultHash = result.ResultHash,
            EventLog = result.EventLog,
            Trace = result.Trace,
            InputCommand = "focus",
            InputTargetId = targetId,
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
        public bool Gray { get; init; }
        public string? LockKey { get; set; }
        public string? FireId { get; set; }
    }

    private sealed class Proposal
    {
        public required string Kind { get; init; }
        public string? ObjectId { get; init; }
        public string? Value { get; init; }
        public string? Identity { get; init; }
        public string? GuestId { get; init; }
        public string? SeatId { get; init; }
        public string? CupId { get; init; }
        public bool SignLegalLeave { get; init; }
        public required ProposalSource Source { get; init; }
    }

    private sealed class RaiseProposal
    {
        public required string GuestId { get; init; }
        public required string SeatId { get; init; }
        public required string CupId { get; init; }
        public List<ProposalSource> Sources { get; init; } = [];
        public string Key => $"{GuestId}|{SeatId}|{CupId}";
    }

    private sealed class IdentityCollectorEntry
    {
        public required string ObjectId { get; init; }
        public required string Identity { get; init; }
        public List<ProposalSource> Adds { get; } = [];
        public List<ProposalSource> Removes { get; } = [];
    }

    private sealed class SeatEnterProposal
    {
        public required string GuestId { get; init; }
        public required string SeatId { get; init; }
        public required ProposalSource Source { get; init; }
    }

    private sealed class SeatLeaveProposal
    {
        public required string GuestId { get; init; }
        public required string SeatId { get; init; }
        public bool SignLegalLeave { get; init; }
        public required ProposalSource Source { get; init; }
    }

    private sealed class Collector
    {
        public Dictionary<string, List<(string? Value, ProposalSource Source)>> Owners { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<(string? Value, ProposalSource Source)>> Follows { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<(string? Value, ProposalSource Source)>> Faces { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<(string? Value, ProposalSource Source)>> Reflects { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<(string? Value, ProposalSource Source)>> Names { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, IdentityCollectorEntry> Identities { get; } = new(StringComparer.Ordinal);
        public List<SeatEnterProposal> SeatEnters { get; } = [];
        public List<SeatLeaveProposal> SeatLeaves { get; } = [];
        public List<Proposal> Rings { get; } = [];
        public Dictionary<string, RaiseProposal> Raises { get; } = new(StringComparer.Ordinal);
        public List<JsonObject> Anomalies { get; } = [];
        public List<(string ObjectId, string Tag)> ProofTags { get; } = [];
    }

    private sealed class PlanResult
    {
        public required string Status { get; init; }
        public List<string>? TargetIds { get; init; }
        public string? TargetKey { get; init; }
        public string? Reason { get; init; }
        public Proposal? Proposal { get; init; }
        public List<JsonObject>? Anomalies { get; init; }
        public List<(string ObjectId, string Tag)>? ProofTags { get; init; }
    }

    private sealed class ApplyResult
    {
        public List<EventInstance> Events { get; init; } = [];
        public HashSet<string> AcceptedFireIds { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> RejectedFireIds { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<int>> ProducedEventIdsByFire { get; } = new(StringComparer.Ordinal);
        public HashSet<string> AcceptedLockKeys { get; } = new(StringComparer.Ordinal);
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
        public List<string> ActiveGrayRules { get; init; } = [];
    }

    private SimResult Simulate(
        Snapshot baseSnap,
        RuleDef?[] activePlayerRules,
        List<string> activeGrayRules,
        List<string> unlocks,
        List<string> initialLocks,
        string command,
        string? manualGuestId,
        string? manualSeatId,
        EvidenceSlot? evidenceAtInput,
        HashSet<string> keptRuleIds,
        string? focusTargetId = null)
    {
        var isOpen = command is "ring" or "silentOpen";
        var silentOpen = command == "silentOpen";
        var working = baseSnap.World.Clone();
        var round = isOpen ? baseSnap.Round + 1 : baseSnap.Round;
        // 换规则重查：冲突来源规则已变更/移除的非残留冲突在开轮重查时清除；残留冲突由状态重算。
        if (isOpen)
        {
            working.Conflicts = working.Conflicts.Where(c =>
            {
                if (c is not JsonObject co) return true;
                if (co["type"]?.GetValue<string>() == "ResidualSeat") return true;
                if (co["sources"] is not JsonArray sources) return true;
                return sources.All(src => src is JsonValue v && v.TryGetValue<string>(out var rid) && keptRuleIds.Contains(rid));
            }).ToList();
        }
        if (isOpen)
        {
            working.RoundStats = RoundStats.Empty();
            foreach (var id in working.Objects.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                var obj = working.Objects[id];
                if (obj.Type == "Bell" && obj.RoundRingCount is not null) obj.RoundRingCount = 0;
            }
            working.FrozenSeatPositions = WorldQueries.ComputeFrozenPositions(working);
        }

        var evidenceUsable = evidenceAtInput is not null
            && evidenceAtInput.Version == Version
            && Timeline.ContainsKey(evidenceAtInput.SourceSnapshotId)
            && working.Objects.TryGetValue(evidenceAtInput.ObjectId, out var evCheck)
            && evCheck.Exists;
        var evidence = evidenceUsable ? evidenceAtInput : null;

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

        var needsReview = false;
        if (isOpen)
        {
            queue.Add(MakeEvent("RoundStarted", "system.round", "system"));
            if (!silentOpen)
            {
                var bellIds = working.Objects.Keys
                    .OrderBy(k => k, StringComparer.Ordinal)
                    .Where(id => working.Objects[id].Type == "Bell" && working.Objects[id].Exists)
                    .ToList();
                if (bellIds.Count == 0)
                {
                    throw new SimulationAbortException("CounterOverflow", "找不到可响起的钟");
                }
                queue.Add(MakeEvent("BellRung", "system.ringInput", "input", subjectId: bellIds[0], targetId: bellIds[0]));
            }
            else
            {
                needsReview = true;
            }
        }
        else if (command == "focus")
        {
            if (baseSnap.World.FocusId != focusTargetId)
            {
                working.Relations.Observes.Remove(RootIds.Operator);
                if (focusTargetId is not null) working.Relations.Observes[RootIds.Operator] = focusTargetId;
                working.FocusId = focusTargetId;
                if (focusTargetId is not null)
                {
                    queue.Add(MakeEvent("ObserveStarted", "system.focusInput", "input",
                        subjectId: focusTargetId, targetId: focusTargetId));
                }
                needsReview = true;
            }
        }
        else if (command == "manualLeave")
        {
            if (manualGuestId is not null && manualSeatId is not null
                && working.Relations.SeatedAt.TryGetValue(manualGuestId, out var seatedNow)
                && seatedNow == manualSeatId)
            {
                working.Relations.SeatedAt.Remove(manualGuestId);
                RemoveRaiseRecordsByGuest(working, manualGuestId);
                queue.Add(MakeEvent("Leave", "system.manualLeave", "input",
                    subjectId: manualGuestId, targetId: manualSeatId,
                    guestId: manualGuestId, seatId: manualSeatId, legal: false));
                needsReview = true;
            }
        }

        var trace = new List<StepTrace>();
        var eventLog = new List<EventLogEntry>();
        var steps = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var locks = new HashSet<string>(initialLocks, StringComparer.Ordinal);

        var orderedRules = activePlayerRules
            .Where(r => r is not null)
            .Select(r => r!)
            .ToList();
        foreach (var gid in activeGrayRules)
        {
            if (_grayRules.TryGetValue(gid, out var g)) orderedRules.Add(g);
        }
        orderedRules = orderedRules.OrderBy(r => r.Id, JsCollation.Comparer.Instance).ToList();

        while (queue.Count > 0 || needsReview)
        {
            if (steps >= Config.Limits.MaxSteps)
            {
                throw new SimulationAbortException("StepLimitExceeded", "推演无法收束：超过单次输入最大步数，已回滚整个输入", steps);
            }
            var fingerprint = Fingerprint(working, queue, needsReview, locks);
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
                    SubjectId = popped.SubjectId,
                    TargetId = popped.TargetId,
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
            var ctx = new EvalContext { World = view, Evidence = evidence, Event = popped };
            var fires = new List<TraceFire>();
            var misses = new List<TraceMiss>();
            var collector = new Collector();
            var effectiveByRule = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var immediateLocks = new List<string>();
            var processedPersistent = new List<string>();

            foreach (var rule in orderedRules)
            {
                var isPersistent = rule.Trigger is null;
                var shouldEvaluate = isRoundStartStep
                    ? rule.Trigger is not null && popped is not null && TriggerMatches(rule.Trigger, popped)
                    : isReview
                        ? isPersistent
                        : isPersistent || (rule.Trigger is not null && popped is not null && TriggerMatches(rule.Trigger, popped));
                if (!shouldEvaluate) continue;

                var subjects = SelectSubjects(rule.Subject, ctx);
                if (subjects.Count == 0)
                {
                    misses.Add(new TraceMiss { RuleId = rule.Id, Reason = "NoSubjectMatch" });
                    if (isPersistent)
                    {
                        processedPersistent.Add(rule.Id);
                        effectiveByRule[rule.Id] = new HashSet<string>(StringComparer.Ordinal);
                    }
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
                if (isPersistent)
                {
                    processedPersistent.Add(rule.Id);
                    if (!effectiveByRule.ContainsKey(rule.Id)) effectiveByRule[rule.Id] = new HashSet<string>(StringComparer.Ordinal);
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
                    if (plan.Proposal is not null) plan.Proposal.Source.FireId = fireId;

                    if (isPersistent)
                    {
                        var envNode = new JsonObject();
                        foreach (var (k, v) in env) envNode[k] = v;
                        var key = $"{rule.Id}|{StableJson.Stringify(envNode)}|{plan.TargetKey ?? string.Empty}";
                        effectiveByRule[rule.Id].Add(key);
                        if (locks.Contains(key))
                        {
                            misses.Add(new TraceMiss { RuleId = rule.Id, SubjectId = env["self"], Reason = "AlreadyTriggered" });
                            continue;
                        }
                        if (plan.Status == "ambiguous" || plan.Proposal is null)
                        {
                            immediateLocks.Add(key);
                        }
                        else
                        {
                            plan.Proposal.Source.LockKey = key;
                        }
                    }

                    CollectPlan(collector, plan);
                    fires.Add(new TraceFire
                    {
                        FireId = fireId,
                        EventId = popped?.Serial,
                        RuleId = rule.Id,
                        Binding = new Dictionary<string, string>(env, StringComparer.Ordinal),
                        Action = rule.Action.Kind,
                        Status = plan.Status == "ambiguous" ? "ambiguous" : plan.Status == "noop" ? "noop" : "proposed",
                        TargetIds = plan.TargetIds,
                        Reason = plan.Reason,
                    });
                }
            }

            // 持久规则触发锁：条件变假/目标缺失则解除（在 apply 前按本步有效绑定清理）。
            foreach (var rid in processedPersistent)
            {
                var effective = effectiveByRule.TryGetValue(rid, out var eff) ? eff : new HashSet<string>(StringComparer.Ordinal);
                var prefix = $"{rid}|";
                foreach (var key in locks.Where(k => k.StartsWith(prefix, StringComparison.Ordinal) && !effective.Contains(k)).ToList())
                {
                    locks.Remove(key);
                }
            }

            var applied = ApplyProposals(working, view, collector, MakeEvent);
            if (evidence is not null)
            {
                var cupId = evidence.ObjectId;
                if (ProofChainComplete(working, cupId))
                {
                    var reflectionId = WorldQueries.GetCorresponding(working, cupId, "Reflection").FirstOrDefault();
                    var reflected = reflectionId is not null
                        && working.Relations.Reflects.TryGetValue(reflectionId, out var refl)
                        ? refl
                        : null;
                    var owner = working.Relations.Belongs.TryGetValue(cupId, out var o) ? o : null;
                    if (reflected is not null && owner == reflected)
                    {
                        AddProofLedger(working, owner);
                    }
                }
            }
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
            foreach (var key in immediateLocks.Concat(applied.AcceptedLockKeys))
            {
                locks.Add(key);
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
                    SubjectId = ev.SubjectId,
                    TargetId = ev.TargetId,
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
                Diff = applied.Diff.ToList(),
                GoalBefore = goalBeforeFull,
                Goal = goal,
            });
            steps += 1;
        }

        // 证明成立后由系统启用灰色 G（在快照冻结前）
        foreach (var gid in _grayRules.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList())
        {
            var g = _grayRules[gid];
            if (g.AutoActivateOnProof && working.ProofLedger.Count > 0 && !activeGrayRules.Contains(gid))
            {
                activeGrayRules.Add(gid);
            }
        }
        activeGrayRules.Sort(StringComparer.Ordinal);

        var normalized = working.Normalize();
        var finalGoal = WorldQueries.ComputeGoal(normalized, activeGrayRules);
        var locksSorted = locks.OrderBy(x => x, StringComparer.Ordinal).ToList();
        var resultHash = ComputeResultHash(
            Version,
            Seed,
            round,
            normalized,
            activePlayerRules,
            activeGrayRules,
            locksSorted,
            evidenceAtInput: evidenceAtInput,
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
            ActiveGrayRules = activeGrayRules.ToList(),
        };
    }

    private static bool ProofChainComplete(WorldState world, string objectId)
    {
        return world.ProofTags.TryGetValue(objectId, out var tags) && tags.Tie && tags.Follow && tags.Reflection;
    }

    private static bool AddProofTag(WorldState world, string objectId, string tag)
    {
        if (!world.ProofTags.TryGetValue(objectId, out var tags))
        {
            tags = new ProofTags();
            world.ProofTags[objectId] = tags;
        }
        switch (tag)
        {
            case "tie":
                if (tags.Tie) return false;
                tags.Tie = true;
                return true;
            case "follow":
                if (tags.Follow) return false;
                tags.Follow = true;
                return true;
            case "reflection":
                if (tags.Reflection) return false;
                tags.Reflection = true;
                return true;
            default:
                return false;
        }
    }

    private static bool AddProofLedger(WorldState world, string ownerId)
    {
        if (world.ProofLedger.Contains(ownerId)) return false;
        world.ProofLedger.Add(ownerId);
        world.ProofLedger.Sort(StringComparer.Ordinal);
        return true;
    }

    private static string Fingerprint(WorldState world, List<EventInstance> queue, bool needsReview, HashSet<string> locks)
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

    private static bool ContainsNearest(EntityExpr? expr)
    {
        if (expr is null) return false;
        if (expr.Kind == "nearestGuests") return true;
        return ContainsNearest(expr.Of);
    }

    private static PlanResult PlanAction(RuleDef rule, Dictionary<string, string> env, EvalContext ctx)
    {
        var view = ctx.World;
        var selfId = env["self"];
        var source = new ProposalSource { RuleId = rule.Id, Gray = rule.OwnerKind == "gray" };
        var act = rule.Action;
        var polarity = string.IsNullOrEmpty(act.Polarity) ? "add" : act.Polarity;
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
                Proposal = new Proposal { Kind = "ring", ObjectId = selfId, Source = source },
            };
        }
        if (act.Kind == "Become")
        {
            if (string.IsNullOrEmpty(act.Identity)) return new PlanResult { Status = "skipped", Reason = "MissingIdentity" };
            return new PlanResult
            {
                Status = "proposed",
                TargetIds = [selfId],
                TargetKey = $"identity:{act.Identity}",
                Proposal = new Proposal
                {
                    Kind = polarity == "remove" ? "identityRemove" : "identityAdd",
                    ObjectId = selfId,
                    Identity = act.Identity,
                    Source = source,
                },
            };
        }
        if (act.Kind == "Display" && act.Target is null && act.TokenValue is not null)
        {
            if (subject.Type != "Badge") return new PlanResult { Status = "skipped", Reason = "InvalidDisplaySubject" };
            return new PlanResult
            {
                Status = "proposed",
                TargetIds = [selfId],
                TargetKey = $"name:{act.TokenValue}",
                Proposal = new Proposal { Kind = "name", ObjectId = selfId, Value = act.TokenValue, Source = source },
            };
        }
        if (act.Kind is not ("Belong" or "SeatAt" or "Raise" or "Follow" or "Face" or "Display"))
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
        if (resolved.Count > 1)
        {
            var proofTags = new List<(string ObjectId, string Tag)>();
            if (ContainsNearest(targetExpr)) proofTags.Add((selfId, "tie"));
            var anomaly = new JsonObject
            {
                ["key"] = $"ambiguous:{rule.Id}:{selfId}:{string.Join(",", resolved)}",
                ["type"] = "TargetAmbiguous",
                ["message"] = "无法唯一指认：目标并列，不按 ID 偷选",
                ["subjectId"] = selfId,
                ["blocking"] = false,
                ["details"] = new JsonObject
                {
                    ["ruleId"] = rule.Id,
                    ["action"] = act.Kind,
                    ["candidates"] = new JsonArray(resolved.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                },
            };
            return new PlanResult
            {
                Status = "ambiguous",
                TargetIds = resolved,
                TargetKey = $"ambiguous:{string.Join(",", resolved)}",
                Anomalies = [anomaly],
                ProofTags = proofTags,
            };
        }
        var targetId = resolved[0];
        var targetObj = view.Objects[targetId];

        if (act.Kind == "Belong")
        {
            if (subject.Type is not ("Cup" or "Badge" or "Reflection"))
            {
                return new PlanResult { Status = "skipped", Reason = "InvalidBelongSubject", TargetIds = resolved };
            }
            if (polarity == "remove")
            {
                var current = view.Relations.Belongs.TryGetValue(selfId, out var curOwner) ? curOwner : null;
                if (current != targetId) return new PlanResult { Status = "skipped", Reason = "NotCurrentOwner", TargetIds = resolved };
                return new PlanResult
                {
                    Status = "proposed",
                    TargetIds = resolved,
                    TargetKey = targetId,
                    Proposal = new Proposal { Kind = "owner", ObjectId = selfId, Value = null, Source = source },
                };
            }
            if (targetObj.Type == "Banquet")
            {
                return new PlanResult { Status = "skipped", Reason = "TargetProtected", TargetIds = resolved };
            }
            var already = view.Relations.Belongs.TryGetValue(selfId, out var existingOwner) && existingOwner == targetId;
            return new PlanResult
            {
                Status = already ? "noop" : "proposed",
                TargetIds = resolved,
                TargetKey = targetId,
                Proposal = new Proposal { Kind = "owner", ObjectId = selfId, Value = targetId, Source = source },
            };
        }

        if (act.Kind == "SeatAt")
        {
            if (targetObj.Type != "Seat")
            {
                return new PlanResult { Status = "skipped", Reason = "TargetNotSeat", TargetIds = resolved };
            }
            var guest = view.Objects[selfId];
            if (polarity == "remove")
            {
                if (!view.Relations.SeatedAt.TryGetValue(selfId, out var currentSeat) || currentSeat is null)
                {
                    return new PlanResult { Status = "skipped", Reason = "NotSeated", TargetIds = resolved };
                }
                if (currentSeat != targetId) return new PlanResult { Status = "skipped", Reason = "DifferentSeat", TargetIds = resolved };
                if (!(rule.OwnerKind == "gray" && act.SignLegalLeave) && !guest.Identities.Contains("Guest"))
                {
                    return new PlanResult { Status = "skipped", Reason = "MissingGuestIdentity", TargetIds = resolved };
                }
                return new PlanResult
                {
                    Status = "proposed",
                    TargetIds = resolved,
                    TargetKey = targetId,
                    Proposal = new Proposal
                    {
                        Kind = "seatLeave",
                        GuestId = selfId,
                        SeatId = targetId,
                        SignLegalLeave = act.SignLegalLeave,
                        Source = source,
                    },
                };
            }
            if (!guest.Identities.Contains("Guest")) return new PlanResult { Status = "skipped", Reason = "MissingGuestIdentity", TargetIds = resolved };
            if (guest.Identities.Contains("Nonexistent")) return new PlanResult { Status = "skipped", Reason = "NonexistentCannotSeat", TargetIds = resolved };
            if (!WorldQueries.IsEligibleGuest(view, selfId)) return new PlanResult { Status = "skipped", Reason = "GuestNotEligible", TargetIds = resolved };
            var current = view.Relations.SeatedAt.TryGetValue(selfId, out var cs) ? cs : null;
            if (current is not null && current != targetId)
            {
                return new PlanResult { Status = "skipped", Reason = "AlreadySeatedElsewhere", TargetIds = resolved };
            }
            var status = current == targetId ? "noop" : "proposed";
            if (current is null)
            {
                var occupant = WorldQueries.GetOccupant(view, targetId);
                if (occupant is not null && occupant != selfId)
                {
                    return new PlanResult { Status = "skipped", Reason = "SeatOccupied", TargetIds = resolved };
                }
            }
            return new PlanResult
            {
                Status = status,
                TargetIds = resolved,
                TargetKey = targetId,
                Proposal = new Proposal { Kind = "seatEnter", GuestId = selfId, SeatId = targetId, Source = source },
            };
        }

        if (act.Kind == "Follow")
        {
            if (polarity == "remove")
            {
                var currentFollow = view.Relations.Follows.TryGetValue(selfId, out var cf) ? cf : null;
                if (currentFollow != targetId) return new PlanResult { Status = "skipped", Reason = "NotCurrentFollowTarget", TargetIds = resolved };
                return new PlanResult
                {
                    Status = "proposed",
                    TargetIds = resolved,
                    TargetKey = targetId,
                    Proposal = new Proposal { Kind = "follow", ObjectId = selfId, Value = null, Source = source },
                };
            }
            if (targetObj.Type == "Banquet") return new PlanResult { Status = "skipped", Reason = "TargetProtected", TargetIds = resolved };
            return new PlanResult
            {
                Status = "proposed",
                TargetIds = resolved,
                TargetKey = targetId,
                Proposal = new Proposal { Kind = "follow", ObjectId = selfId, Value = targetId, Source = source },
            };
        }

        if (act.Kind == "Face")
        {
            if (targetObj.Type == "Banquet") return new PlanResult { Status = "skipped", Reason = "TargetProtected", TargetIds = resolved };
            if (subject.Type is not ("Cup" or "Seat" or "Reflection") && !subject.Identities.Contains("Guest"))
            {
                return new PlanResult { Status = "skipped", Reason = "InvalidFaceSubject", TargetIds = resolved };
            }
            return new PlanResult
            {
                Status = "proposed",
                TargetIds = resolved,
                TargetKey = targetId,
                Proposal = new Proposal { Kind = "face", ObjectId = selfId, Value = polarity == "remove" ? null : targetId, Source = source },
            };
        }

        if (act.Kind == "Display")
        {
            if (subject.Type != "Reflection") return new PlanResult { Status = "skipped", Reason = "InvalidDisplaySubject", TargetIds = resolved };
            if (targetObj.Type == "Banquet") return new PlanResult { Status = "skipped", Reason = "TargetProtected", TargetIds = resolved };
            return new PlanResult
            {
                Status = "proposed",
                TargetIds = resolved,
                TargetKey = targetId,
                Proposal = new Proposal { Kind = "reflects", ObjectId = selfId, Value = targetId, Source = source },
            };
        }

        // Raise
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
            Proposal = new Proposal { Kind = "raise", GuestId = selfId, SeatId = seatId, CupId = targetId, Source = source },
        };
    }

    private static void CollectPlan(Collector collector, PlanResult plan)
    {
        var p = plan.Proposal;
        if (p is null)
        {
            if (plan.Anomalies is not null) collector.Anomalies.AddRange(plan.Anomalies);
            if (plan.ProofTags is not null) collector.ProofTags.AddRange(plan.ProofTags);
            return;
        }
        switch (p.Kind)
        {
            case "owner":
                if (!collector.Owners.TryGetValue(p.ObjectId!, out var list))
                {
                    list = [];
                    collector.Owners[p.ObjectId!] = list;
                }
                list.Add((p.Value, p.Source));
                break;
            case "follow":
                if (!collector.Follows.TryGetValue(p.ObjectId!, out var followList))
                {
                    followList = [];
                    collector.Follows[p.ObjectId!] = followList;
                }
                followList.Add((p.Value, p.Source));
                break;
            case "face":
                if (!collector.Faces.TryGetValue(p.ObjectId!, out var faceList))
                {
                    faceList = [];
                    collector.Faces[p.ObjectId!] = faceList;
                }
                faceList.Add((p.Value, p.Source));
                break;
            case "reflects":
                if (!collector.Reflects.TryGetValue(p.ObjectId!, out var reflectsList))
                {
                    reflectsList = [];
                    collector.Reflects[p.ObjectId!] = reflectsList;
                }
                reflectsList.Add((p.Value, p.Source));
                break;
            case "name":
                if (!collector.Names.TryGetValue(p.ObjectId!, out var nameList))
                {
                    nameList = [];
                    collector.Names[p.ObjectId!] = nameList;
                }
                nameList.Add((p.Value, p.Source));
                break;
            case "identityAdd":
            case "identityRemove":
            {
                var key = $"{p.ObjectId}\u0000{p.Identity}";
                if (!collector.Identities.TryGetValue(key, out var entry))
                {
                    entry = new IdentityCollectorEntry { ObjectId = p.ObjectId!, Identity = p.Identity! };
                    collector.Identities[key] = entry;
                }
                if (p.Kind == "identityAdd") entry.Adds.Add(p.Source);
                else entry.Removes.Add(p.Source);
                break;
            }
            case "seatEnter":
                collector.SeatEnters.Add(new SeatEnterProposal { GuestId = p.GuestId!, SeatId = p.SeatId!, Source = p.Source });
                break;
            case "seatLeave":
                collector.SeatLeaves.Add(new SeatLeaveProposal
                {
                    GuestId = p.GuestId!,
                    SeatId = p.SeatId!,
                    SignLegalLeave = p.SignLegalLeave,
                    Source = p.Source,
                });
                break;
            case "ring":
                collector.Rings.Add(p);
                break;
            case "raise":
            {
                var key = $"{p.GuestId}|{p.SeatId}|{p.CupId}";
                if (!collector.Raises.TryGetValue(key, out var existing))
                {
                    existing = new RaiseProposal { GuestId = p.GuestId!, SeatId = p.SeatId!, CupId = p.CupId! };
                    collector.Raises[key] = existing;
                }
                existing.Sources.Add(p.Source);
                break;
            }
            default:
                throw new NotSupportedException($"PROPOSAL_KIND_NOT_COVERED:{p.Kind}");
        }
        if (plan.Anomalies is not null) collector.Anomalies.AddRange(plan.Anomalies);
        if (plan.ProofTags is not null) collector.ProofTags.AddRange(plan.ProofTags);
    }

    private static List<string> FireIdsOf(IEnumerable<ProposalSource> sources)
    {
        return ExprEvaluator.SortedUnique(sources.Select(s => s.FireId).Where(id => !string.IsNullOrEmpty(id)).Select(id => id!));
    }

    private static bool AddAnomaly(WorldState world, JsonObject anomaly)
    {
        var key = anomaly["key"]?.GetValue<string>();
        if (world.Anomalies.Any(a => a?["key"]?.GetValue<string>() == key)) return false;
        world.Anomalies.Add(anomaly);
        return true;
    }

    private static void UpsertConflict(WorldState world, JsonObject conflict)
    {
        var key = conflict["key"]?.GetValue<string>();
        for (var i = 0; i < world.Conflicts.Count; i++)
        {
            if (world.Conflicts[i]?["key"]?.GetValue<string>() == key)
            {
                world.Conflicts[i] = conflict;
                return;
            }
        }
        world.Conflicts.Add(conflict);
    }

    private static void RemoveConflict(WorldState world, string key)
    {
        world.Conflicts.RemoveAll(c => c?["key"]?.GetValue<string>() == key);
    }

    private static bool RemoveRaiseRecordsByGuest(WorldState world, string guestId)
    {
        var before = world.RoundStats.RaiseRecords.Count;
        world.RoundStats.RaiseRecords.RemoveAll(r => r.GuestId == guestId);
        return world.RoundStats.RaiseRecords.Count != before;
    }

    private static bool RemoveRaiseRecordsByCup(WorldState world, string cupId)
    {
        var before = world.RoundStats.RaiseRecords.Count;
        world.RoundStats.RaiseRecords.RemoveAll(r => r.CupId == cupId);
        return world.RoundStats.RaiseRecords.Count != before;
    }

    private static string ValueKey(string? value)
    {
        return value is null ? "null" : StableJson.Stringify(JsonValue.Create(value));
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
                if (s.LockKey is not null) result.AcceptedLockKeys.Add(s.LockKey);
                if (s.FireId is not null) result.AcceptedFireIds.Add(s.FireId);
            }
        }
        void RejectSources(IEnumerable<ProposalSource> sources, string reason)
        {
            foreach (var fireId in FireIdsOf(sources))
            {
                if (!result.AcceptedFireIds.Contains(fireId) && !result.RejectedFireIds.ContainsKey(fireId))
                {
                    result.RejectedFireIds[fireId] = reason;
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

        // 1) 动作目标并列产生的异常与证明标签（tie）
        foreach (var anomaly in collector.Anomalies)
        {
            AddAnomaly(working, (JsonObject)anomaly.DeepClone());
        }
        foreach (var (tagObjectId, tag) in collector.ProofTags)
        {
            AddProofTag(working, tagObjectId, tag);
        }

        // 2) 单值属性：Owner / Follow / Face / Reflects（灰色优先 > 同值合并 > 异值互斥）
        void ApplySingleProperty(
            Dictionary<string, List<(string? Value, ProposalSource Source)>> map,
            string propertyPrefix,
            string conflictType,
            string propertyName,
            Func<string, string?> readCurrent,
            Func<string, string?> readViewOld,
            Action<string, string?> writeCurrent,
            Action<string, string?> onAcceptedChange)
        {
            foreach (var objectId in map.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList())
            {
                var proposals = map[objectId];
                var oldValue = readViewOld(objectId);
                var key = $"{propertyPrefix}:{objectId}";
                var groups = proposals
                    .GroupBy(p => ValueKey(p.Value), StringComparer.Ordinal)
                    .Select(g => new
                    {
                        Value = g.First().Value,
                        Key = g.Key,
                        Raw = g.Select(x => x.Source).ToList(),
                        Sources = ExprEvaluator.SortedUnique(g.Select(x => x.Source.RuleId)),
                        Gray = g.Any(x => x.Source.Gray),
                    })
                    .OrderBy(g => g.Key, JsCollation.Comparer.Instance)
                    .ToList();
                if (groups.Count == 1)
                {
                    RemoveConflict(working, key);
                    AcceptSources(groups[0].Raw);
                    var value = groups[0].Value;
                    var current = readCurrent(objectId);
                    if (current != value)
                    {
                        writeCurrent(objectId, value);
                        onAcceptedChange(objectId, value);
                    }
                    continue;
                }
                var grayGroups = groups.Where(g => g.Gray).ToList();
                if (grayGroups.Count == 1)
                {
                    var winner = grayGroups[0];
                    var rejected = ExprEvaluator.SortedUnique(
                        groups.Where(g => g.Value != winner.Value).SelectMany(g => g.Sources));
                    RemoveConflict(working, key);
                    var anomaly = new JsonObject
                    {
                        ["key"] = $"gray.override:{propertyPrefix}:{objectId}",
                        ["type"] = "GrayOverride",
                        ["message"] = "灰色规则优先于普通提案，保留被拒来源并生成越界",
                        ["objectId"] = objectId,
                        ["blocking"] = false,
                        ["details"] = new JsonObject
                        {
                            ["property"] = propertyName,
                            ["oldValue"] = oldValue is null ? null : JsonValue.Create(oldValue),
                            ["winner"] = winner.Value is null ? null : JsonValue.Create(winner.Value),
                            ["winnerSources"] = new JsonArray(winner.Sources.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                            ["rejectedSources"] = new JsonArray(rejected.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                        },
                    };
                    AddAnomaly(working, anomaly);
                    var losingRaw = groups.Where(g => g != winner).SelectMany(g => g.Raw).ToList();
                    AcceptSources(winner.Raw);
                    RejectSources(losingRaw, "灰色优先：被灰色规则覆盖");
                    foreach (var src in losingRaw)
                    {
                        if (src.LockKey is not null) result.AcceptedLockKeys.Add(src.LockKey);
                    }
                    if (readCurrent(objectId) != winner.Value)
                    {
                        writeCurrent(objectId, winner.Value);
                        onAcceptedChange(objectId, winner.Value);
                    }
                    continue;
                }
                var valuesArr = new JsonArray();
                foreach (var g in groups)
                {
                    valuesArr.Add(new JsonObject
                    {
                        ["value"] = g.Value is null ? null : JsonValue.Create(g.Value),
                        ["sources"] = new JsonArray(g.Sources.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                        ["gray"] = g.Gray,
                    });
                }
                var sourcesAll = ExprEvaluator.SortedUnique(groups.SelectMany(g => g.Sources));
                var message = $"同轮互斥：{propertyName} 收到不同值，保留旧值作为稳定锚点";
                UpsertConflict(working, new JsonObject
                {
                    ["key"] = key,
                    ["type"] = conflictType,
                    ["property"] = propertyName,
                    ["objectId"] = objectId,
                    ["oldValue"] = oldValue is null ? null : JsonValue.Create(oldValue),
                    ["values"] = valuesArr.DeepClone(),
                    ["sources"] = new JsonArray(sourcesAll.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                    ["message"] = message,
                });
                var valueKey = string.Join("|", groups.Select(g => g.Key));
                AddAnomaly(working, new JsonObject
                {
                    ["key"] = $"mutual.exclusion:{propertyPrefix}:{objectId}:{valueKey}",
                    ["type"] = "MutualExclusion",
                    ["message"] = message,
                    ["objectId"] = objectId,
                    ["blocking"] = true,
                    ["details"] = new JsonObject
                    {
                        ["property"] = propertyName,
                        ["oldValue"] = oldValue is null ? null : JsonValue.Create(oldValue),
                        ["values"] = valuesArr.DeepClone(),
                    },
                });
                RejectSources(groups.SelectMany(g => g.Raw), $"同轮互斥：{propertyName} 保留旧值");
            }
        }

        ApplySingleProperty(
            collector.Owners, "owner", "Owner", "Owner",
            id => working.Relations.Belongs.TryGetValue(id, out var v) ? v : null,
            id => view.Relations.Belongs.TryGetValue(id, out var v) ? v : null,
            (id, value) =>
            {
                if (value is null) working.Relations.Belongs.Remove(id);
                else working.Relations.Belongs[id] = value;
            },
            (id, value) =>
            {
                if (RemoveRaiseRecordsByCup(working, id)) result.Diff.Add($"clearRaiseRecords:cup:{id}");
                if (value is not null && value == id)
                {
                    AddAnomaly(working, new JsonObject
                    {
                        ["key"] = $"self.owner:{id}",
                        ["type"] = "SelfReference",
                        ["message"] = "自己属于自己：自指关系合法，仅提示越界",
                        ["objectId"] = id,
                        ["blocking"] = false,
                        ["details"] = new JsonObject { ["objectId"] = id, ["ownerId"] = value },
                    });
                }
            });

        ApplySingleProperty(
            collector.Follows, "follow", "Follow", "FollowTarget",
            id => working.Relations.Follows.TryGetValue(id, out var v) ? v : null,
            id => view.Relations.Follows.TryGetValue(id, out var v) ? v : null,
            (id, value) =>
            {
                if (value is null) working.Relations.Follows.Remove(id);
                else working.Relations.Follows[id] = value;
            },
            (id, value) =>
            {
                if (value is not null) AddProofTag(working, id, "follow");
            });

        ApplySingleProperty(
            collector.Faces, "face", "Facing", "Facing",
            id => working.Relations.Facing.TryGetValue(id, out var v) ? v : null,
            id => view.Relations.Facing.TryGetValue(id, out var v) ? v : null,
            (id, value) =>
            {
                if (value is null) working.Relations.Facing.Remove(id);
                else working.Relations.Facing[id] = value;
            },
            (_, _) => { });

        ApplySingleProperty(
            collector.Reflects, "reflects", "Reflects", "DisplaySource",
            id => working.Relations.Reflects.TryGetValue(id, out var v) ? v : null,
            id => view.Relations.Reflects.TryGetValue(id, out var v) ? v : null,
            (id, value) =>
            {
                if (value is null) return;
                working.Relations.Reflects[id] = value;
            },
            (id, value) =>
            {
                if (value is null) return;
                var cupId = WorldQueries.GetCorresponding(working, id, "Cup").FirstOrDefault();
                if (cupId is not null) AddProofTag(working, cupId, "reflection");
            });

        ApplySingleProperty(
            collector.Names, "name", "Name", "Name",
            id => working.Objects.TryGetValue(id, out var o) ? o.Name : null,
            id => view.Objects.TryGetValue(id, out var o) ? o.Name : null,
            (id, value) =>
            {
                if (value is null) return;
                if (working.Objects.TryGetValue(id, out var o)) o.Name = value;
            },
            (_, _) => { });

        // 3) IdentitySet：集合可合并；同轮同一身份增删互斥。
        foreach (var entry in collector.Identities.Values
                     .OrderBy(e => $"{e.ObjectId}|{e.Identity}", JsCollation.Comparer.Instance)
                     .ToList())
        {
            if (!working.Objects.TryGetValue(entry.ObjectId, out var obj)) continue;
            if (obj.Type == "Banquet") continue;
            var key = $"identity:{entry.ObjectId}:{entry.Identity}";
            var oldValue = obj.Identities.Contains(entry.Identity);
            void ApplyAdd()
            {
                if (oldValue) return;
                obj.Identities = ExprEvaluator.SortedUnique([.. obj.Identities, entry.Identity]);
                result.Diff.Add($"identity:+{entry.ObjectId}:{entry.Identity}");
                if (entry.Identity == "Guest" && obj.Type is not ("Guest" or "Operator"))
                {
                    AddAnomaly(working, new JsonObject
                    {
                        ["key"] = $"cross.identity:{entry.ObjectId}:Guest",
                        ["type"] = "CrossCategoryIdentity",
                        ["message"] = "身份越界：非宾客类别获得宾客身份，原类型保留",
                        ["objectId"] = entry.ObjectId,
                        ["blocking"] = false,
                        ["details"] = new JsonObject { ["objectId"] = entry.ObjectId, ["identity"] = "Guest" },
                    });
                }
                if (entry.Identity == "Nonexistent") RemoveRaiseRecordsByGuest(working, entry.ObjectId);
            }
            void ApplyRemove()
            {
                if (!oldValue) return;
                obj.Identities = obj.Identities.Where(i => i != entry.Identity).ToList();
                result.Diff.Add($"identity:-{entry.ObjectId}:{entry.Identity}");
                if (entry.Identity == "Guest") RemoveRaiseRecordsByGuest(working, entry.ObjectId);
            }
            if (entry.Adds.Count > 0 && entry.Removes.Count > 0)
            {
                var grayAdd = entry.Adds.Any(s => s.Gray);
                var grayRemove = entry.Removes.Any(s => s.Gray);
                if (grayAdd != grayRemove)
                {
                    RemoveConflict(working, key);
                    var winnerAdd = grayAdd;
                    var winnerSources = ExprEvaluator.SortedUnique((winnerAdd ? entry.Adds : entry.Removes).Select(s => s.RuleId));
                    var rejected = ExprEvaluator.SortedUnique((winnerAdd ? entry.Removes : entry.Adds).Select(s => s.RuleId));
                    AddAnomaly(working, new JsonObject
                    {
                        ["key"] = $"gray.override:identity:{entry.ObjectId}:{entry.Identity}",
                        ["type"] = "GrayOverride",
                        ["message"] = "灰色提案优先于普通提案，保留被拒来源并生成越界",
                        ["objectId"] = entry.ObjectId,
                        ["blocking"] = false,
                        ["details"] = new JsonObject
                        {
                            ["property"] = "Identity",
                            ["identity"] = entry.Identity,
                            ["oldValue"] = oldValue,
                            ["winner"] = winnerAdd ? "add" : "remove",
                            ["winnerSources"] = new JsonArray(winnerSources.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                            ["rejectedSources"] = new JsonArray(rejected.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                        },
                    });
                    var winnerRaw = winnerAdd ? entry.Adds : entry.Removes;
                    var loserRaw = winnerAdd ? entry.Removes : entry.Adds;
                    AcceptSources(winnerRaw);
                    RejectSources(loserRaw, "灰色优先：被灰色规则覆盖");
                    foreach (var src in loserRaw)
                    {
                        if (src.LockKey is not null) result.AcceptedLockKeys.Add(src.LockKey);
                    }
                    if (winnerAdd) ApplyAdd();
                    else ApplyRemove();
                    continue;
                }
                var valuesArr = new JsonArray
                {
                    new JsonObject
                    {
                        ["value"] = true,
                        ["sources"] = new JsonArray(ExprEvaluator.SortedUnique(entry.Adds.Select(s => s.RuleId)).Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                        ["gray"] = entry.Adds.Any(s => s.Gray),
                    },
                    new JsonObject
                    {
                        ["value"] = false,
                        ["sources"] = new JsonArray(ExprEvaluator.SortedUnique(entry.Removes.Select(s => s.RuleId)).Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                        ["gray"] = entry.Removes.Any(s => s.Gray),
                    },
                };
                var sourcesAll = ExprEvaluator.SortedUnique(entry.Adds.Concat(entry.Removes).Select(s => s.RuleId));
                var message = $"同轮互斥：身份 {entry.Identity} 同时被增删，保留旧成员资格作为锚点";
                UpsertConflict(working, new JsonObject
                {
                    ["key"] = key,
                    ["type"] = "Identity",
                    ["property"] = "Identity",
                    ["objectId"] = entry.ObjectId,
                    ["oldValue"] = oldValue,
                    ["values"] = valuesArr.DeepClone(),
                    ["sources"] = new JsonArray(sourcesAll.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                    ["message"] = message,
                });
                AddAnomaly(working, new JsonObject
                {
                    ["key"] = $"mutual.exclusion:identity:{entry.ObjectId}:{entry.Identity}",
                    ["type"] = "MutualExclusion",
                    ["message"] = message,
                    ["objectId"] = entry.ObjectId,
                    ["blocking"] = true,
                    ["details"] = new JsonObject
                    {
                        ["property"] = "Identity",
                        ["identity"] = entry.Identity,
                        ["oldValue"] = oldValue,
                        ["values"] = valuesArr.DeepClone(),
                    },
                });
                RejectSources(entry.Adds.Concat(entry.Removes), $"同轮互斥：身份 {entry.Identity} 保留旧锚点");
                continue;
            }
            if (entry.Adds.Count > 0)
            {
                RemoveConflict(working, key);
                AcceptSources(entry.Adds);
                ApplyAdd();
            }
            else if (entry.Removes.Count > 0)
            {
                RemoveConflict(working, key);
                AcceptSources(entry.Removes);
                ApplyRemove();
            }
        }

        // 4) 席位：同轮争抢/一人多席/入席离席冲突互斥；同值重复收敛。
        var guestValues = new Dictionary<string, Dictionary<string, List<ProposalSource>>>(StringComparer.Ordinal);
        var seatValues = new Dictionary<string, Dictionary<string, List<ProposalSource>>>(StringComparer.Ordinal);
        void AddSeatValue(Dictionary<string, Dictionary<string, List<ProposalSource>>> map, string id, string? value, ProposalSource source)
        {
            if (!map.TryGetValue(id, out var inner))
            {
                inner = new Dictionary<string, List<ProposalSource>>(StringComparer.Ordinal);
                map[id] = inner;
            }
            var vk = ValueKey(value);
            if (!inner.TryGetValue(vk, out var list))
            {
                list = [];
                inner[vk] = list;
            }
            list.Add(source);
        }
        foreach (var p in collector.SeatEnters.OrderBy(x => $"{x.GuestId}|{x.SeatId}|{x.Source.RuleId}", JsCollation.Comparer.Instance))
        {
            AddSeatValue(guestValues, p.GuestId, p.SeatId, p.Source);
            AddSeatValue(seatValues, p.SeatId, p.GuestId, p.Source);
        }
        foreach (var p in collector.SeatLeaves.OrderBy(x => $"{x.GuestId}|{x.SeatId}|{x.Source.RuleId}", JsCollation.Comparer.Instance))
        {
            AddSeatValue(guestValues, p.GuestId, null, p.Source);
            AddSeatValue(seatValues, p.SeatId, null, p.Source);
        }
        var conflictedGuests = new HashSet<string>(StringComparer.Ordinal);
        var conflictedSeats = new HashSet<string>(StringComparer.Ordinal);
        JsonArray ToConflictValues(Dictionary<string, List<ProposalSource>> inner)
        {
            var arr = new JsonArray();
            foreach (var (vk, sources) in inner.OrderBy(kv => kv.Key, JsCollation.Comparer.Instance))
            {
                var value = vk == "null" ? null : JsonNode.Parse(vk);
                arr.Add(new JsonObject
                {
                    ["value"] = value,
                    ["sources"] = new JsonArray(ExprEvaluator.SortedUnique(sources.Select(s => s.RuleId)).Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                    ["gray"] = sources.Any(s => s.Gray),
                });
            }
            return arr;
        }
        foreach (var guestId in guestValues.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var inner = guestValues[guestId];
            var key = $"guestSeat:{guestId}";
            if (inner.Count > 1)
            {
                conflictedGuests.Add(guestId);
                var valuesArr = ToConflictValues(inner);
                var oldValue = view.Relations.SeatedAt.TryGetValue(guestId, out var os) ? os : null;
                var sourcesAll = ExprEvaluator.SortedUnique(inner.Values.SelectMany(x => x).Select(s => s.RuleId));
                var message = $"同轮互斥：{guestId} 同时被安排到多个席位/离席，保留旧边作为锚点";
                UpsertConflict(working, new JsonObject
                {
                    ["key"] = key,
                    ["type"] = "Seat",
                    ["property"] = "SeatedAt",
                    ["objectId"] = guestId,
                    ["oldValue"] = oldValue is null ? null : JsonValue.Create(oldValue),
                    ["values"] = valuesArr.DeepClone(),
                    ["sources"] = new JsonArray(sourcesAll.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                    ["message"] = message,
                });
                AddAnomaly(working, new JsonObject
                {
                    ["key"] = $"seat.contention:guest:{guestId}:{string.Join("|", inner.Keys)}",
                    ["type"] = "SeatContention",
                    ["message"] = "一人抢两席或同轮入席与离席冲突，不静默覆盖",
                    ["subjectId"] = guestId,
                    ["blocking"] = true,
                    ["details"] = new JsonObject
                    {
                        ["guestId"] = guestId,
                        ["oldValue"] = oldValue is null ? null : JsonValue.Create(oldValue),
                        ["values"] = valuesArr.DeepClone(),
                    },
                });
            }
            else
            {
                RemoveConflict(working, key);
            }
        }
        foreach (var seatId in seatValues.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var inner = seatValues[seatId];
            var key = $"seat:{seatId}";
            if (inner.Count > 1)
            {
                conflictedSeats.Add(seatId);
                var valuesArr = ToConflictValues(inner);
                var oldValue = WorldQueries.GetOccupant(view, seatId);
                var sourcesAll = ExprEvaluator.SortedUnique(inner.Values.SelectMany(x => x).Select(s => s.RuleId));
                var message = $"同轮互斥：多个主体争抢 {seatId}，保留旧占座作为锚点";
                UpsertConflict(working, new JsonObject
                {
                    ["key"] = key,
                    ["type"] = "Seat",
                    ["property"] = "SeatedAt",
                    ["objectId"] = seatId,
                    ["oldValue"] = oldValue is null ? null : JsonValue.Create(oldValue),
                    ["values"] = valuesArr.DeepClone(),
                    ["sources"] = new JsonArray(sourcesAll.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                    ["message"] = message,
                });
                AddAnomaly(working, new JsonObject
                {
                    ["key"] = $"seat.contention:seat:{seatId}:{string.Join("|", inner.Keys)}",
                    ["type"] = "SeatContention",
                    ["message"] = "争抢同席，不静默覆盖",
                    ["seatId"] = seatId,
                    ["blocking"] = true,
                    ["details"] = new JsonObject
                    {
                        ["seatId"] = seatId,
                        ["oldValue"] = oldValue is null ? null : JsonValue.Create(oldValue),
                        ["values"] = valuesArr.DeepClone(),
                    },
                });
            }
            else
            {
                RemoveConflict(working, key);
            }
        }

        // 离席提案（灰色 L 合法离席未在本轮覆盖，但保持通用实现）。
        foreach (var group in collector.SeatLeaves
                     .GroupBy(p => $"{p.GuestId}|{p.SeatId}", StringComparer.Ordinal)
                     .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var list = group.ToList();
            var guestId = list[0].GuestId;
            var seatId = list[0].SeatId;
            if (conflictedGuests.Contains(guestId) || conflictedSeats.Contains(seatId))
            {
                RejectSources(list.Select(p => p.Source), "同轮互斥：席位冲突，离席提案未写入");
                continue;
            }
            if (!working.Relations.SeatedAt.TryGetValue(guestId, out var cur) || cur != seatId)
            {
                RejectSources(list.Select(p => p.Source), "离席前置条件已失效");
                continue;
            }
            working.Relations.SeatedAt.Remove(guestId);
            result.Diff.Add($"seat:{guestId}@none");
            AcceptSources(list.Select(p => p.Source));
            RemoveRaiseRecordsByGuest(working, guestId);
            var sign = list.Any(p => p.SignLegalLeave);
            if (sign)
            {
                var signer = list.Where(p => p.SignLegalLeave).Select(p => p.Source.RuleId).OrderBy(x => x, StringComparer.Ordinal).First();
                if (!working.RoundStats.LegalLeaves.Any(r => r.SeatId == seatId && r.GuestId == guestId && r.IssuerRuleId == signer))
                {
                    working.RoundStats.LegalLeaves.Add(new LegalLeaveRecord { SeatId = seatId, GuestId = guestId, IssuerRuleId = signer });
                }
                var leaveEvent = makeEvent("Leave", signer, "rule",
                    guestId, seatId, guestId, seatId, null, true, signer, null, FireIdsOf(list.Select(p => p.Source)));
                result.Events.Add(leaveEvent);
                RecordProduced(list.Select(p => p.Source), leaveEvent);
            }
            else
            {
                var sourceIds = ExprEvaluator.SortedUnique(list.Select(p => p.Source.RuleId));
                var leaveEvent = makeEvent("Leave", sourceIds[0], "rule",
                    guestId, seatId, guestId, seatId, null, false, null, null, FireIdsOf(list.Select(p => p.Source)));
                result.Events.Add(leaveEvent);
                RecordProduced(list.Select(p => p.Source), leaveEvent);
            }
        }

        // 入席提案合并：同 guest|seat 合并，冲突/前置失效拒绝。
        foreach (var group in collector.SeatEnters
                     .GroupBy(p => $"{p.GuestId}|{p.SeatId}", StringComparer.Ordinal)
                     .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var list = group.ToList();
            var guestId = list[0].GuestId;
            var seatId = list[0].SeatId;
            var sources = list.Select(p => p.Source).ToList();
            if (conflictedGuests.Contains(guestId) || conflictedSeats.Contains(seatId))
            {
                RejectSources(sources, "同轮互斥：席位冲突，入席提案未写入");
                continue;
            }
            var currentSeat = working.Relations.SeatedAt.TryGetValue(guestId, out var cs) ? cs : null;
            if (currentSeat == seatId)
            {
                AcceptSources(sources);
                continue;
            }
            if (currentSeat is not null)
            {
                RejectSources(sources, "目标主体已另有席位");
                continue;
            }
            if (WorldQueries.GetOccupant(working, seatId) is not null)
            {
                RejectSources(sources, "目标席位已被占用");
                continue;
            }
            working.Relations.SeatedAt[guestId] = seatId;
            result.Diff.Add($"seat:{guestId}@{seatId}");
            AcceptSources(sources);
            RemoveRaiseRecordsByGuest(working, guestId);
            working.RoundStats.LegalLeaves.RemoveAll(r => r.SeatId == seatId);
            if (guestId == seatId)
            {
                AddAnomaly(working, new JsonObject
                {
                    ["key"] = $"self.seat:{guestId}",
                    ["type"] = "SelfReference",
                    ["message"] = "自我入席：席位成为宾客并坐上自己（合法，仅提示）",
                    ["subjectId"] = guestId,
                    ["seatId"] = seatId,
                    ["blocking"] = false,
                    ["details"] = new JsonObject { ["guestId"] = guestId, ["seatId"] = seatId },
                });
            }
        }

        // 5) Ring：每个成功提案产生一次钟响事件（计数在消费事件时递增）
        foreach (var r in collector.Rings
                     .OrderBy(x => $"{x.Source.RuleId}|{x.ObjectId}", JsCollation.Comparer.Instance)
                     .ToList())
        {
            AcceptSources([r.Source]);
            var bellEvent = makeEvent("BellRung", r.Source.RuleId, "rule",
                r.ObjectId, r.ObjectId, null, null, null, null, null, null, FireIdsOf([r.Source]));
            result.Events.Add(bellEvent);
            RecordProduced([r.Source], bellEvent);
        }

        // 6) Raise：同人同杯合并；成功者恰好覆盖步首全部有效入席宾客且非空时派发一次全员举杯
        var stepStartSeated = WorldQueries.EffectiveSeatedGuests(view);
        var successfulRaisers = new HashSet<string>(StringComparer.Ordinal);
        var raiseList = collector.Raises.Values.OrderBy(r => r.Key, JsCollation.Comparer.Instance).ToList();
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
                AddAnomaly(working, new JsonObject
                {
                    ["key"] = $"self.raise:{r.GuestId}:{r.CupId}",
                    ["type"] = "SelfReference",
                    ["message"] = "自己举起自己：合法收敛，显示自指/悬浮越界",
                    ["subjectId"] = r.GuestId,
                    ["objectId"] = r.CupId,
                    ["blocking"] = false,
                    ["details"] = new JsonObject { ["guestId"] = r.GuestId, ["cupId"] = r.CupId, ["seatId"] = r.SeatId },
                });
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

        // 7) 失去宾客身份但仍有占座边：生成 ResidualSeat 冲突与阻断异常（不能悄悄删除占座）。
        working.Conflicts.RemoveAll(c => c is JsonObject co && co["type"]?.GetValue<string>() == "ResidualSeat");
        foreach (var guestId in working.Relations.SeatedAt.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList())
        {
            var seatId = working.Relations.SeatedAt[guestId];
            if (working.Objects.TryGetValue(guestId, out var guest) && guest.Exists && !guest.Identities.Contains("Guest"))
            {
                var key = $"residual:{guestId}@{seatId}";
                var message = $"席位 {seatId} 仍记得一个已不是宾客的对象 {guestId}";
                UpsertConflict(working, new JsonObject
                {
                    ["key"] = key,
                    ["type"] = "ResidualSeat",
                    ["property"] = "Identity",
                    ["objectId"] = guestId,
                    ["oldValue"] = seatId,
                    ["values"] = new JsonArray(new JsonObject
                    {
                        ["value"] = "SeatedWithoutGuest",
                        ["sources"] = new JsonArray((JsonNode?)JsonValue.Create("system.qualification")),
                        ["gray"] = false,
                    }),
                    ["sources"] = new JsonArray((JsonNode?)JsonValue.Create("system.qualification")),
                    ["message"] = message,
                });
                AddAnomaly(working, new JsonObject
                {
                    ["key"] = key,
                    ["type"] = "ResidualSeat",
                    ["message"] = message,
                    ["subjectId"] = guestId,
                    ["seatId"] = seatId,
                    ["blocking"] = true,
                    ["details"] = new JsonObject { ["guestId"] = guestId, ["seatId"] = seatId },
                });
            }
        }

        foreach (var list in result.ProducedEventIdsByFire.Values) list.Sort();
        return result;
    }

    private static List<EventInstance> NormalizeEventBatch(List<EventInstance> events)
    {
        return events
            .Select((e, index) => (e, index))
            .OrderBy(x => Vocabulary.EventPriority[x.e.Type])
            .ThenBy(x => x.e.SourceRuleId ?? string.Empty, JsCollation.Comparer.Instance)
            .ThenBy(x => x.e.SubjectId ?? string.Empty, JsCollation.Comparer.Instance)
            .ThenBy(x => x.e.TargetId ?? string.Empty, JsCollation.Comparer.Instance)
            .ThenBy(x => x.e.Type, JsCollation.Comparer.Instance)
            .ThenBy(x => x.e.Members is null ? string.Empty : string.Join(",", x.e.Members), JsCollation.Comparer.Instance)
            .ThenBy(x => x.e.Legal is null ? string.Empty : (x.e.Legal.Value ? "true" : "false"), JsCollation.Comparer.Instance)
            .ThenBy(x => x.index)
            .Select(x => x.e)
            .ToList();
    }
}

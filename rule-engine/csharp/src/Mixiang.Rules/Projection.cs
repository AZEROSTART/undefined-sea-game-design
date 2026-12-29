using System.Text.Json.Nodes;

namespace Mixiang.Rules;

/// <summary>
/// 把引擎快照投影为跨引擎字段级可比的 ExpectedState 形状（与 replay/projection.ts 对齐）。
/// 只读观察：不执行规则、不写时间线、不含任何预期常量。
/// </summary>
public static class Projector
{
    public static JsonObject ProjectState(RuleEngine engine, PoseManifest manifest)
    {
        var snapshot = engine.GetCurrent();
        return ProjectSnapshot(engine, snapshot, manifest, engine.GetEvidence());
    }

    public static JsonObject ProjectSnapshot(RuleEngine engine, Snapshot snapshot, PoseManifest manifest, EvidenceSlot? evidence)
    {
        var world = snapshot.World;
        var trace = snapshot.Trace;

        var poppedCounts = new JsonObject();
        var dispatchedCounts = new JsonObject();
        foreach (var kind in Vocabulary.EventKinds)
        {
            poppedCounts[kind] = trace.Count(s => s.Event is not null && s.Event.Type == kind);
            dispatchedCounts[kind] = snapshot.EventLog.Count(e => e.Direction == "dispatched" && e.Type == kind);
        }

        var eventsDispatched = new JsonArray();
        foreach (var step in trace)
        {
            foreach (var ev in step.EventsDispatched)
            {
                eventsDispatched.Add(ev.ToJson());
            }
        }

        var popped = new JsonArray();
        foreach (var step in trace.Where(s => s.Event is not null))
        {
            popped.Add(new JsonObject
            {
                ["step"] = step.Step,
                ["serial"] = step.Event!.Serial,
                ["type"] = step.Event.Type,
                ["sourceRuleId"] = step.Event.SourceRuleId,
            });
        }

        var identities = new JsonObject();
        foreach (var id in world.Objects.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var ids = world.Objects[id].Identities;
            if (ids.Count > 0)
            {
                identities[id] = new JsonArray(ids.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
            }
        }

        var raised = new JsonObject();
        foreach (var id in Vocabulary.CupIds)
        {
            raised[id] = world.Objects.TryGetValue(id, out var obj) && obj.Raised;
        }

        var seatIds = world.RingOrder
            .Concat(world.Objects.Values.Where(o => o.Type == "Seat").Select(o => o.Id))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
        var occupants = new JsonObject();
        foreach (var seatId in seatIds)
        {
            var list = world.Relations.SeatedAt
                .Where(kv => kv.Value == seatId)
                .Select(kv => kv.Key)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();
            occupants[seatId] = new JsonArray(list.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
        }

        var traceArr = new JsonArray();
        foreach (var step in trace)
        {
            var fires = new JsonArray();
            foreach (var fire in step.Fires)
            {
                var fo = new JsonObject
                {
                    ["ruleId"] = fire.RuleId,
                    ["status"] = fire.Status,
                };
                if (fire.Outcome is not null) fo["outcome"] = fire.Outcome;
                if (fire.RejectionReason is not null) fo["rejectionReason"] = fire.RejectionReason;
                if (fire.TargetIds is not null)
                {
                    fo["targetIds"] = new JsonArray(fire.TargetIds.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray());
                }
                fires.Add(fo);
            }
            var misses = new JsonArray();
            foreach (var miss in step.Misses)
            {
                var mo = new JsonObject
                {
                    ["ruleId"] = miss.RuleId,
                    ["reason"] = miss.Reason,
                };
                if (miss.SubjectId is not null) mo["subjectId"] = miss.SubjectId;
                misses.Add(mo);
            }
            traceArr.Add(new JsonObject
            {
                ["step"] = step.Step,
                ["kind"] = step.Kind,
                ["event"] = step.Event is null
                    ? null
                    : new JsonObject
                    {
                        ["serial"] = step.Event.Serial,
                        ["type"] = step.Event.Type,
                        ["sourceRuleId"] = step.Event.SourceRuleId,
                    },
                ["eventId"] = step.EventId is null ? null : step.EventId.Value,
                ["goalCompletion"] = step.Goal.Completion,
                ["resolvedSeats"] = new JsonArray(step.Goal.ResolvedSeats.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                ["fires"] = fires,
                ["misses"] = misses,
            });
        }

        world.Objects.TryGetValue(RootIds.Bell, out var bell);

        var tags = new JsonObject();
        foreach (var id in world.ProofTags.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            tags[id] = world.ProofTags[id].ToJson();
        }

        var state = new JsonObject
        {
            ["ok"] = true,
            ["snapshotId"] = snapshot.SnapshotId,
            ["parentId"] = snapshot.ParentId is null ? null : JsonValue.Create(snapshot.ParentId),
            ["branchId"] = snapshot.BranchId,
            ["round"] = snapshot.Round,
            ["seed"] = snapshot.Seed,
            ["version"] = snapshot.Version,
            ["resultHash"] = snapshot.ResultHash,
            ["goal"] = snapshot.Goal.ToJson(),
            ["counts"] = new JsonObject
            {
                ["traceSteps"] = trace.Count,
                ["eventLogEntries"] = snapshot.EventLog.Count,
                ["popped"] = poppedCounts,
                ["dispatched"] = dispatchedCounts,
                ["raiseRecords"] = world.RoundStats.RaiseRecords.Count,
                ["legalLeaves"] = world.RoundStats.LegalLeaves.Count,
                ["anomalies"] = world.Anomalies.Count,
                ["conflicts"] = world.Conflicts.Count,
                ["bellRoundRingCount"] = bell?.RoundRingCount ?? 0,
                ["bellTotalRingCount"] = bell?.TotalRingCount ?? 0,
            },
            ["seats"] = new JsonObject
            {
                ["seatedAt"] = StringMapJson(world.Relations.SeatedAt),
                ["occupants"] = occupants,
            },
            ["relations"] = new JsonObject
            {
                ["belongs"] = StringMapJson(world.Relations.Belongs),
                ["seatedAt"] = StringMapJson(world.Relations.SeatedAt),
                ["follows"] = StringMapJson(world.Relations.Follows),
                ["facing"] = StringMapJson(world.Relations.Facing),
                ["observes"] = StringMapJson(world.Relations.Observes),
                ["reflects"] = StringMapJson(world.Relations.Reflects),
                ["corresponds"] = StringListMapJson(world.Relations.Corresponds),
            },
            ["identities"] = identities,
            ["raised"] = raised,
            ["proof"] = new JsonObject
            {
                ["tags"] = tags,
                ["ledger"] = new JsonArray(world.ProofLedger.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            },
            ["ruleState"] = new JsonObject
            {
                ["activePlayerRuleSlots"] = new JsonArray(snapshot.ActivePlayerRules
                    .Select(r => r is null ? null : (JsonNode?)JsonValue.Create(r.Id)).ToArray()),
                ["activeGrayRules"] = new JsonArray(snapshot.ActiveGrayRules.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                ["triggerLocks"] = new JsonArray(snapshot.TriggerLocks.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                ["unlocks"] = new JsonArray(snapshot.Unlocks.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                ["focusId"] = world.FocusId is null ? null : JsonValue.Create(world.FocusId),
            },
            ["worldStats"] = new JsonObject
            {
                ["raiseRecords"] = new JsonArray(world.RoundStats.RaiseRecords
                    .OrderBy(r => $"{r.GuestId}|{r.SeatId}|{r.CupId}", StringComparer.Ordinal)
                    .Select(r => (JsonNode?)r.ToJson()).ToArray()),
                ["legalLeaves"] = new JsonArray(world.RoundStats.LegalLeaves
                    .OrderBy(r => $"{r.SeatId}|{r.GuestId}|{r.IssuerRuleId}", StringComparer.Ordinal)
                    .Select(r => (JsonNode?)r.ToJson()).ToArray()),
                ["eventCounts"] = IntMapJson(world.RoundStats.EventCounts),
                ["streaks"] = IntMapJson(world.RoundStats.Streaks),
                ["cumulative"] = IntMapJson(world.RoundStats.Cumulative),
            },
            ["events"] = new JsonObject
            {
                ["dispatched"] = eventsDispatched,
                ["popped"] = popped,
                ["trace"] = traceArr,
            },
            ["anomalies"] = new JsonArray(world.Anomalies.Select(a => a?.DeepClone()).ToArray()),
            ["conflicts"] = new JsonArray(world.Conflicts.Select(c => c?.DeepClone()).ToArray()),
            ["cupPoses"] = ProjectCupPoses(snapshot, manifest),
            ["chapter"] = Chapter.Derive(engine, snapshot, evidence),
            ["evidence"] = EvidenceJson(evidence),
        };
        return state;
    }

    public static JsonObject ProjectCupPoses(Snapshot snapshot, PoseManifest manifest)
    {
        var poses = new JsonObject();
        foreach (var id in Vocabulary.CupIds)
        {
            var desc = PoseManifest.DescribeWorldCup(snapshot.World, snapshot.Round, id);
            var (position, quaternion) = manifest.ComputeBasePose(id, desc.Raised);
            poses[id] = new JsonObject
            {
                ["raised"] = desc.Raised,
                ["anomaly"] = desc.Anomaly,
                ["hoverWeight"] = desc.Anomaly ? 1 : 0,
                ["owner"] = desc.Owner is null ? null : JsonValue.Create(desc.Owner),
                ["seatId"] = desc.SeatId is null ? null : JsonValue.Create(desc.SeatId),
                ["occupant"] = desc.Occupant is null ? null : JsonValue.Create(desc.Occupant),
                ["phaseLabel"] = PoseManifest.CupPhaseLabel(desc),
                ["basePosition"] = new JsonArray(position.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
                ["baseQuaternion"] = new JsonArray(quaternion.Select(x => (JsonNode?)JsonValue.Create(x)).ToArray()),
            };
        }
        return poses;
    }

    private static JsonNode? EvidenceJson(EvidenceSlot? evidence)
    {
        if (evidence is null) return null;
        return new JsonObject
        {
            ["sourceSnapshotId"] = evidence.SourceSnapshotId,
            ["objectId"] = evidence.ObjectId,
            ["conflictType"] = evidence.ConflictType,
            ["visiblePhenomenon"] = evidence.VisiblePhenomenon,
            ["version"] = evidence.Version,
            ["retainedAtRound"] = evidence.RetainedAtRound,
        };
    }

    private static JsonObject StringMapJson(Dictionary<string, string> map)
    {
        var o = new JsonObject();
        foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            o[key] = map[key];
        }
        return o;
    }

    private static JsonObject StringListMapJson(Dictionary<string, List<string>> map)
    {
        var o = new JsonObject();
        foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            o[key] = new JsonArray(map[key]
                .Distinct(StringComparer.Ordinal)
                .OrderBy(v => v, StringComparer.Ordinal)
                .Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
        }
        return o;
    }

    private static JsonObject IntMapJson(Dictionary<string, int> map)
    {
        var o = new JsonObject();
        foreach (var key in map.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            o[key] = map[key];
        }
        return o;
    }
}

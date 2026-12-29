using System.Text.Json.Nodes;

namespace Mixiang.Rules;

/// <summary>
/// 章节状态派生（chapter.ts 的逻辑投影）：里程碑、阶段、提示权重全部由真实快照事实计算，
/// 不读取预期 JSON。当前覆盖 prologue/bell/retain 等无结局分支，其余阶段按同一公式实现。
/// </summary>
public static class Chapter
{
    private static readonly string[] StepLabels = ["听钟", "留证", "实验一", "实验二", "实验三", "证认", "登记", "裁定", "结局"];

    private static readonly IReadOnlyDictionary<string, int> StageIndex = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["prologue"] = 0,
        ["bell"] = 0,
        ["retain"] = 1,
        ["nearest"] = 2,
        ["seatMaster"] = 3,
        ["reflection"] = 4,
        ["proof"] = 5,
        ["registration"] = 6,
        ["danger"] = 7,
        ["dangerSeated"] = 7,
        ["ruling"] = 7,
        ["ending"] = 8,
        ["free"] = 8,
    };

    private sealed class EndingFacts
    {
        public bool ProofOwner { get; init; }
        public bool OperatorNonexistent { get; init; }
        public bool OperatorNotSeated { get; init; }
        public bool GrayL { get; init; }
        public bool GrayN { get; init; }
        public bool LegalSafeLeave { get; init; }
        public bool CompletionSix { get; init; }
        public bool IsEnding { get; init; }
    }

    private static EndingFacts EvaluateEndingFacts(Snapshot snapshot)
    {
        var world = snapshot.World;
        var op = RootIds.Operator;
        world.Objects.TryGetValue(op, out var opObj);
        var proofOwner = world.ProofLedger.Contains(op);
        var operatorNonexistent = opObj is not null && opObj.Identities.Contains("Nonexistent");
        var operatorNotSeated = !world.Relations.SeatedAt.ContainsKey(op);
        var grayL = snapshot.ActiveGrayRules.Contains("gray.L");
        var grayN = snapshot.ActiveGrayRules.Contains("gray.N");
        var legalSafeLeave = false;
        foreach (var rec in world.RoundStats.LegalLeaves)
        {
            if (rec.GuestId != op || rec.IssuerRuleId != "gray.L") continue;
            if (snapshot.Goal.SeatStatus.TryGetValue(rec.SeatId, out var seat)
                && seat.Resolved && seat.Via == "LegalLeave")
            {
                legalSafeLeave = true;
                break;
            }
        }
        var completionSix = snapshot.Goal.Completion == 6;
        var isEnding = proofOwner && operatorNonexistent && operatorNotSeated && grayL && grayN && legalSafeLeave && completionSix;
        return new EndingFacts
        {
            ProofOwner = proofOwner,
            OperatorNonexistent = operatorNonexistent,
            OperatorNotSeated = operatorNotSeated,
            GrayL = grayL,
            GrayN = grayN,
            LegalSafeLeave = legalSafeLeave,
            CompletionSix = completionSix,
            IsEnding = isEnding,
        };
    }

    private static long JsRound(double x) => (long)Math.Floor(x + 0.5);

    private static (int Mist, int Cloud, int Overlap) NormalizeWeights(double mist, double cloud, double overlap)
    {
        var m = Math.Max(0, mist);
        var c = Math.Max(0, cloud);
        var o = Math.Max(0, overlap);
        var sum = m + c + o;
        if (sum == 0) sum = 1;
        var mi = JsRound((m / sum) * 100);
        var ci = JsRound((c / sum) * 100);
        var oi = 100 - mi - ci;
        if (oi < 0)
        {
            oi = 0;
            mi = JsRound((m / (m + c == 0 ? 1 : m + c)) * 100);
            ci = 100 - mi;
        }
        return ((int)mi, (int)ci, (int)oi);
    }

    public static JsonObject Derive(RuleEngine engine, Snapshot snapshot, EvidenceSlot? evidence)
    {
        var history = engine.GetHistory(snapshot);
        var world = snapshot.World;
        var opId = RootIds.Operator;
        world.Objects.TryGetValue(opId, out var opObj);
        var endings = history.Select(EvaluateEndingFacts).ToList();
        var endingCurrent = endings.Count > 0 && endings[^1].IsEnding;
        var endingAchieved = endings.Any(e => e.IsEnding);

        string? evidenceCupId = null;
        if (evidence is not null && evidence.ConflictType == "Ownerless"
            && world.Objects.TryGetValue(evidence.ObjectId, out var evObj)
            && evObj.Exists && evObj.Type == "Cup")
        {
            evidenceCupId = evidence.ObjectId;
        }
        var evidenceRetained = evidenceCupId is not null;
        ProofTags tags = new();
        if (evidenceCupId is not null && world.ProofTags.TryGetValue(evidenceCupId, out var foundTags)) tags = foundTags;
        var tie = tags.Tie;
        var follow = tags.Follow;
        var reflection = tags.Reflection;
        var proofOwnerId = world.ProofLedger.Contains(opId) ? opId : null;
        var proof = proofOwnerId is not null;
        var opIdentities = opObj?.Identities ?? [];
        var operatorGuest = opIdentities.Contains("Guest");
        var operatorNonexistent = opIdentities.Contains("Nonexistent");
        var operatorSeated = world.Relations.SeatedAt.ContainsKey(opId);
        var grayG = snapshot.ActiveGrayRules.Contains("gray.G");
        var grayL = snapshot.ActiveGrayRules.Contains("gray.L");
        var grayN = snapshot.ActiveGrayRules.Contains("gray.N");
        var endingFacts = endings.Count > 0 ? endings[^1] : EvaluateEndingFacts(snapshot);
        var legalSafeLeave = endingFacts.LegalSafeLeave;
        var hasRound = history.Any(s => s.Round >= 1);
        var everFiveResolved = history.Any(s => s.Round >= 1 && s.Goal.Completion >= 5);
        var sandboxComplete = snapshot.Goal.Completion == 6;
        var storyEnding = endingCurrent;
        var dangerousCompletion = sandboxComplete && !endingCurrent && operatorSeated && operatorGuest;

        string stageId;
        if (endingCurrent) stageId = "ending";
        else if (endingAchieved) stageId = "free";
        else if (operatorNonexistent) stageId = "ruling";
        else if (operatorGuest && operatorSeated) stageId = "dangerSeated";
        else if (proof)
        {
            if (operatorGuest) stageId = "danger";
            else stageId = "registration";
        }
        else if (tie && follow && reflection && evidenceRetained) stageId = "proof";
        else if (!everFiveResolved) stageId = hasRound ? "bell" : "prologue";
        else if (!evidenceRetained) stageId = "retain";
        else if (!tie) stageId = "nearest";
        else if (!follow) stageId = "seatMaster";
        else if (!reflection) stageId = "reflection";
        else stageId = "proof";

        var stageIndex = StageIndex[stageId];
        var steps = new JsonArray();
        for (var index = 0; index < StepLabels.Length; index++)
        {
            var state = index < stageIndex || (stageIndex == StepLabels.Length - 1 && index <= stageIndex)
                ? "done"
                : index == stageIndex
                    ? "current"
                    : "upcoming";
            if (stageId is "ending" or "free") state = "done";
            steps.Add(new JsonObject
            {
                ["index"] = index,
                ["label"] = StepLabels[index],
                ["state"] = state,
            });
        }

        var warnings = new List<string>();
        if (sandboxComplete && !endingCurrent && !endingAchieved)
        {
            warnings.Add(dangerousCompletion
                ? "当前是沙盒 6/6：操作者被登记入席，属于危险完成，不是剧情安全结局。"
                : "当前是沙盒 6/6，不是剧情安全结局；可以继续证明链，或回溯到 5/6 保留点 / 重新开始。");
        }
        if (operatorNonexistent && !endingCurrent && !endingAchieved)
        {
            warnings.Add("操作者已是不存在者；还需要本轮灰规 L 签发的合法离席记录、灰规 L/N 均激活且完成度 6/6，才构成安全结局。");
        }
        if (!endingCurrent && !endingAchieved && sandboxComplete && !evidenceRetained && !proof)
        {
            warnings.Add("提示：当前 6/6 没有保留无主杯证据；想走剧情线可点“撤销一步/回溯”回到第一次敲钟后的 5/6，或“重新开始”。");
        }

        var unownedCups = world.Objects.Values.Count(o => o.Type == "Cup" && o.Exists && !world.Relations.Belongs.ContainsKey(o.Id));
        var selfAnomalies = world.Anomalies.Count(a =>
        {
            var type = a?["type"]?.GetValue<string>();
            return type is "SelfReference" or "CrossCategoryIdentity";
        });
        double mist = 20;
        double cloud = 20;
        double overlap = 0;
        var completion = snapshot.Goal.Completion;
        if (completion < 5) mist += 25;
        else if (completion == 5)
        {
            mist += 12;
            cloud += 8;
        }
        else cloud += 12;
        mist += Math.Min(12, unownedCups * 6);
        mist += Math.Min(30, world.Conflicts.Count * 20);
        var blockingAnomalies = world.Anomalies.Count(a =>
        {
            var type = a?["type"]?.GetValue<string>();
            var blocking = a?["blocking"]?.GetValue<bool>() ?? false;
            return blocking && type != "ResidualSeat";
        });
        mist += Math.Min(15, blockingAnomalies * 5);
        overlap += Math.Min(45, selfAnomalies * 15);
        if (tie)
        {
            mist += 10;
            overlap += 5;
        }
        if (follow) cloud += 12;
        if (reflection) cloud += 12;
        if (proof)
        {
            cloud += 22;
            overlap += 10;
        }
        if (operatorGuest && !operatorSeated)
        {
            cloud += 12;
            overlap += 10;
        }
        if (operatorSeated)
        {
            overlap += 60;
            cloud = Math.Max(0, cloud - 10);
        }
        if (operatorNonexistent)
        {
            overlap += 15;
            cloud += 8;
        }
        if (legalSafeLeave)
        {
            cloud += 25;
            overlap += 10;
            mist = Math.Max(4, mist - 15);
        }
        if (endingAchieved)
        {
            cloud += 20;
            overlap = Math.Min(overlap, 55);
            mist = Math.Min(mist, 25);
        }
        if (endingCurrent)
        {
            cloud += 20;
            overlap = Math.Min(overlap, 35);
            mist = Math.Min(mist, 15);
        }
        if (evidenceRetained)
        {
            overlap += 5;
            mist += 3;
        }
        if (sandboxComplete && !endingCurrent) overlap += 12;

        var reasons = new List<string>();
        if (world.Conflicts.Count > 0) reasons.Add($"有 {world.Conflicts.Count} 项规则冲突还在僵持");
        if (tie) reasons.Add("最近选择出现并列，第六杯仍悬着");
        if (unownedCups > 0) reasons.Add($"还有 {unownedCups} 只杯子没有主人");
        if (completion < 6) reasons.Add($"还有 {6 - completion} 席没有解决");
        var tagCount = (tie ? 1 : 0) + (follow ? 1 : 0) + (reflection ? 1 : 0);
        if (evidenceRetained && tagCount > 0 && !proof) reasons.Add($"保留杯已留下 {tagCount}/3 条关系线索");
        if (selfAnomalies > 0) reasons.Add("出现自指或身份叠加的越界");
        if (proof) reasons.Add("证明成立：世界看见了桌外的操作者");
        if (operatorGuest && !operatorSeated) reasons.Add("操作者已被登记为宾客，但还没有入席");
        if (operatorSeated) reasons.Add("操作者正坐在第六席：危险的交叠");
        if (operatorNonexistent) reasons.Add("操作者已成为不存在者");
        if (legalSafeLeave) reasons.Add("本轮已有灰色规则签发的合法离席记录");
        if (endingAchieved) reasons.Add("这条分支已达成安全结局");
        if (evidenceRetained) reasons.Add($"异常保留槽让 {evidenceCupId} 维持一小块旧相位");

        string phase;
        if (endingCurrent) phase = "cloud";
        else if (overlap >= 25 && overlap >= cloud && overlap >= mist) phase = "overlap";
        else if (cloud > mist) phase = "cloud";
        else phase = "mist";
        var phaseLabel = phase == "cloud" ? "云海" : phase == "overlap" ? "交叠" : "黑雾";
        var weights = NormalizeWeights(mist, cloud, overlap);

        var milestones = new JsonObject
        {
            ["hasRound"] = hasRound,
            ["everFiveResolved"] = everFiveResolved,
            ["evidenceRetained"] = evidenceRetained,
            ["tie"] = tie,
            ["follow"] = follow,
            ["reflection"] = reflection,
            ["proof"] = proof,
            ["operatorGuest"] = operatorGuest,
            ["operatorSeated"] = operatorSeated,
            ["operatorNonexistent"] = operatorNonexistent,
            ["grayG"] = grayG,
            ["grayL"] = grayL,
            ["grayN"] = grayN,
            ["legalSafeLeave"] = legalSafeLeave,
            ["sandboxComplete"] = sandboxComplete,
            ["storyEnding"] = storyEnding,
            ["endingAchieved"] = endingAchieved,
            ["dangerousCompletion"] = dangerousCompletion,
        };

        JsonNode? evidenceHeld = null;
        if (evidenceRetained && evidenceCupId is not null)
        {
            evidenceHeld = new JsonObject
            {
                ["objectId"] = evidenceCupId,
                ["label"] = $"{evidenceCupId} · 无主异常（保留中）",
            };
        }

        return new JsonObject
        {
            ["stageId"] = stageId,
            ["stageIndex"] = stageIndex,
            ["stepsTotal"] = StepLabels.Length,
            ["steps"] = steps,
            ["milestones"] = milestones,
            ["evidenceCupId"] = evidenceCupId is null ? null : JsonValue.Create(evidenceCupId),
            ["proofOwnerId"] = proofOwnerId is null ? null : JsonValue.Create(proofOwnerId),
            ["sandboxComplete"] = sandboxComplete,
            ["storyEnding"] = storyEnding,
            ["endingAchieved"] = endingAchieved,
            ["dangerousCompletion"] = dangerousCompletion,
            ["warnings"] = new JsonArray(warnings.Select(w => (JsonNode?)JsonValue.Create(w)).ToArray()),
            ["endingText"] = new JsonArray(
                (JsonNode?)JsonValue.Create("不存在的人可以离开宴会。"),
                (JsonNode?)JsonValue.Create("已经离开宴会的人不再存在。")),
            ["presentation"] = new JsonObject
            {
                ["phase"] = phase,
                ["phaseLabel"] = phaseLabel,
                ["mist"] = weights.Mist,
                ["cloud"] = weights.Cloud,
                ["overlap"] = weights.Overlap,
                ["reasons"] = new JsonArray(reasons.Take(8).Select(r => (JsonNode?)JsonValue.Create(r)).ToArray()),
                ["evidenceHeld"] = evidenceHeld,
            },
        };
    }
}

using System.Text.Json.Nodes;

namespace Mixiang.Rules;

/// <summary>单条路线发现条目；未发现的标题/类别/观察/含义与未解锁的 hint2/hint3 保持 null，不向界面泄露。</summary>
public sealed class DiscoveryEntry
{
    public required string Id { get; init; }
    public int Order { get; init; }
    public string? Category { get; init; }
    public string? CategoryLabel { get; init; }
    public string? Title { get; init; }
    public required string Hint1 { get; init; }
    public string? Hint2 { get; init; }
    public string? Hint3 { get; init; }
    public int HintsUnlocked { get; init; }
    public string? Observed { get; init; }
    public string? Meaning { get; init; }
    public bool Discovered { get; init; }
    public string? FirstSnapshotId { get; init; }
    public int? FirstRound { get; init; }
    public bool ActiveInCurrent { get; init; }

    public JsonObject ToJson()
    {
        var o = new JsonObject
        {
            ["id"] = Id,
            ["order"] = Order,
            ["category"] = Category is null ? null : JsonValue.Create(Category),
            ["categoryLabel"] = CategoryLabel is null ? null : JsonValue.Create(CategoryLabel),
            ["title"] = Title is null ? null : JsonValue.Create(Title),
            ["hint1"] = Hint1,
            ["hint2"] = Hint2 is null ? null : JsonValue.Create(Hint2),
            ["hint3"] = Hint3 is null ? null : JsonValue.Create(Hint3),
            ["hintsUnlocked"] = HintsUnlocked,
            ["observed"] = Observed is null ? null : JsonValue.Create(Observed),
            ["meaning"] = Meaning is null ? null : JsonValue.Create(Meaning),
            ["discovered"] = Discovered,
            ["firstSnapshotId"] = FirstSnapshotId is null ? null : JsonValue.Create(FirstSnapshotId),
            ["firstRound"] = FirstRound is null ? null : JsonValue.Create(FirstRound.Value),
            ["activeInCurrent"] = ActiveInCurrent,
        };
        return o;
    }
}

public sealed class DiscoveryState
{
    public int Total { get; init; }
    public int DiscoveredCount { get; init; }
    public List<DiscoveryEntry> Entries { get; init; } = [];
    public int CurrentCompletion { get; init; }
    public bool CurrentSix { get; init; }
    public bool SafeEscapeCurrent { get; init; }
    public bool SafeEscapeAchieved { get; init; }

    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["total"] = Total,
            ["discoveredCount"] = DiscoveredCount,
            ["entries"] = new JsonArray(Entries.Select(e => (JsonNode?)e.ToJson()).ToArray()),
            ["currentCompletion"] = CurrentCompletion,
            ["currentSix"] = CurrentSix,
            ["safeEscapeCurrent"] = SafeEscapeCurrent,
            ["safeEscapeAchieved"] = SafeEscapeAchieved,
        };
    }
}

/// <summary>
/// 十条路线发现手记（逐行移植自 rule-engine/src/discoveries.ts）：只读投影当前分支历史，
/// 按真实触发链、绑定对象与有效状态变化识别 A–D、H1–H3、X1–X2、W；不匹配规则文本/ID/标签/槽位顺序，
/// 不按固定对象 ID 判定；回溯按 parent 链重算、分叉不继承；线索三层渐进解锁且不泄露配方。
/// </summary>
public static class Discoveries
{
    public static readonly string[] RouteIds = ["A", "B", "C", "D", "H1", "H2", "H3", "X1", "X2", "W"];

    private sealed class DiscoverySpec
    {
        public required string Id { get; init; }
        public required string Category { get; init; }
        public required string CategoryLabel { get; init; }
        public required string Title { get; init; }
        public required string Hint1 { get; init; }
        public required string Hint2 { get; init; }
        public required string Hint3 { get; init; }
        public required string Observed { get; init; }
        public required string Meaning { get; init; }
        public required Func<Snapshot, IReadOnlyList<Snapshot>, bool> Detect { get; init; }
        public Func<Snapshot, bool>? Active { get; init; }
        public required Func<IReadOnlyList<Snapshot>, bool> Warmup { get; init; }
    }

    private static readonly DiscoverySpec[] Specs =
    [
        new DiscoverySpec
        {
            Id = "A",
            Category = "combination",
            CategoryLabel = "既有组合",
            Title = "空椅赴宴 · 空席成为宾客",
            Hint1 = "第六把椅子空着。空着的东西，也能被写成一个“宾客”吗？",
            Hint2 = "空着的位置若有了身份，能不能自己坐到位置上？",
            Hint3 = "坐上去还不够：那一席的杯子，也得在下一声钟响前有主人。",
            Observed = "空席以宾客身份坐到自己的席位上，对应杯归它；再敲一次钟，空椅举起杯子，完成 6/6。",
            Meaning = "席位与宾客之间只隔着一条身份记录；“入席”甚至不要求一个真正的人。",
            Detect = (snapshot, _) => SeatedGuestOfType(snapshot.World, "Seat"),
            Warmup = history => AnySnapshot(history, s => ExistingObjects(s.World).Any(o => o.Type == "Seat" && o.Identities.Count > 0)),
        },
        new DiscoverySpec
        {
            Id = "B",
            Category = "combination",
            CategoryLabel = "既有组合",
            Title = "注视登记 · 操作者入席",
            Hint1 = "你一直看着桌子。如果让空位被你看见，它会记住你吗？",
            Hint2 = "把“看向空席”当成一次真实发生的事，而不是一个状态。",
            Hint3 = "被看见之后，还得有人把空位和你连在一起；杯子与举杯才会跟上。",
            Observed = "被你注视的空席记住了操作者：你成为宾客、入席该空席并拥有对应杯；再敲钟得到危险的 6/6。",
            Meaning = "“被看见”就足以被登记——世界会把你写进它正在等待的位置。",
            Detect = OperatorSeatedByThisGaze,
            Active = OperatorSeatedAsGuestState,
            Warmup = history => AnySnapshot(history, s =>
                s.InputCommand == "focus"
                || s.World.FocusId != null
                || s.World.Relations.Observes.Count > 0
                || ExistingObjects(s.World).Any(o => o.Type == "Operator" && o.Identities.Contains("Guest"))),
        },
        new DiscoverySpec
        {
            Id = "C",
            Category = "combination",
            CategoryLabel = "既有组合",
            Title = "自主觉醒 · 钟声与举杯的循环",
            Hint1 = "钟声为什么一定要由你敲响？如果钟自己一直响下去，会停在哪一声？",
            Hint2 = "众人举杯之后，钟能不能反过来再响一次？",
            Hint3 = "循环需要一条停下来的边界；响到第三次之后，看看回合开始时的变化，而不是只盯完成度。",
            Observed = "钟声与举杯在一轮内连锁三次后，已入席宾客获得“自主者”身份；本轮仍停在 5/6。静默开新轮时，他们会不等你敲钟就举杯。",
            Meaning = "重复的规则会让人学会规则本身。5/6 不是失败，是世界已经变了而席位没变。",
            Detect = (snapshot, _) => AutonomousGuestAfterThreeRingsInTrace(snapshot),
            Active = AutonomousGuestState,
            Warmup = history => AnySnapshot(history, s =>
                SnapshotHasThreeRings(s)
                || Count(s.World.RoundStats.EventCounts, "BellRung") >= 2
                || ExistingObjects(s.World).Any(o => o.Type == "Bell" && ((o.RoundRingCount ?? 0) >= 2 || (o.TotalRingCount ?? 0) > s.Round))
                || ExistingObjects(s.World).Any(o => o.Identities.Contains("Autonomous"))),
        },
        new DiscoverySpec
        {
            Id = "D",
            Category = "combination",
            CategoryLabel = "既有组合",
            Title = "杯赴宴 · 对应杯成为宾客",
            Hint1 = "杯子一定要由人举起来吗？如果杯子自己就是赴宴者呢？",
            Hint2 = "空席对应的杯子，能不能先被当成一位宾客？",
            Hint3 = "它得坐进那个席位，才有资格谈“自己的杯子”和举杯。",
            Observed = "空席对应的杯子成为宾客、坐进那个席位，并拥有自己；再敲钟，它举起自己，完成 6/6。",
            Meaning = "杯子与人的界线同样可以被身份覆盖；“自己举自己”被世界当成合法的一席。",
            Detect = (snapshot, _) => SeatedGuestOfType(snapshot.World, "Cup"),
            Warmup = history => AnySnapshot(history, s => ExistingObjects(s.World).Any(o => o.Type == "Cup" && o.Identities.Count > 0)),
        },
        new DiscoverySpec
        {
            Id = "H1",
            Category = "hidden",
            CategoryLabel = "隐藏解法",
            Title = "倒影映名赴宴 · 影子先映出你",
            Hint1 = "水下那个总慢半拍的影子，也能被登记成宾客吗？",
            Hint2 = "它先得在水里映出你——不是杯子，是屏幕外的人。",
            Hint3 = "映出你、再入席只是前半句；杯子归谁、谁举杯，可以留到下一轮再补。",
            Observed = "空席对应的倒影先映出操作者，再以宾客身份入席；补上归属后再敲钟，影子举起对应杯，完成 6/6。",
            Meaning = "倒影先承认了屏幕外的你，才被允许入席；世界认“到场”，依据的是名册上被写成什么，而不是谁有身体。",
            Detect = (snapshot, history) => ReflectionGuestMirrorsOperatorState(snapshot) && ReflectionDisplayedOperatorRecently(snapshot, history),
            Active = ReflectionGuestMirrorsOperatorState,
            Warmup = history => AnyReflection(history, (reflection, snapshot) =>
            {
                var w = snapshot.World;
                var defaultCup = WorldQueries.GetCorresponding(w, reflection.Id, "Cup").FirstOrDefault();
                var reflects = w.Relations.Reflects.TryGetValue(reflection.Id, out var r) ? r : null;
                return reflection.Identities.Count > 0 || IsSeated(w, reflection.Id) || reflects != defaultCup;
            }),
        },
        new DiscoverySpec
        {
            Id = "H2",
            Category = "hidden",
            CategoryLabel = "隐藏解法",
            Title = "钟自鸣赴宴 · 坐下的钟自己再响一声",
            Hint1 = "每一声钟响，都是钟在说话。如果说话的钟也想坐下呢？",
            Hint2 = "坐上桌的钟，能不能不等你，自己再多响一声？",
            Hint3 = "让它响到某一声就停，别没完没了；归属和举杯是后面的事。",
            Observed = "钟先成为宾客、入席空席，并在无人再敲时自己额外响起；补上归属后再敲钟，钟以宾客身份举起对应杯，完成 6/6。",
            Meaning = "连定界局用来启动规则的钟，也能被写成赴宴者，还能自己替自己敲响——谁有资格入席并没有不可跨越的底线。",
            Detect = BellSelfRangWhileSeatedGuest,
            Active = BellSeatedWithExtraRingState,
            Warmup = history => AnyBell(history, (bell, snapshot) =>
                bell.Identities.Count > 0
                || IsSeated(snapshot.World, bell.Id)
                || (bell.RoundRingCount ?? 0) >= 2
                || (bell.TotalRingCount ?? 0) > snapshot.Round),
        },
        new DiscoverySpec
        {
            Id = "H3",
            Category = "hidden",
            CategoryLabel = "隐藏解法",
            Title = "有名空牌赴宴 · 空牌先亮起你的名字",
            Hint1 = "五张工牌都没有名字，第六张也没有主人。没有主人的空白工牌，能当作一位宾客吗？",
            Hint2 = "在它坐下之前，先让那张无主的空牌亮起你的名字。",
            Hint3 = "名字亮起来之后，它才坐得住；杯子的归属和举杯可以下一轮再补。",
            Observed = "无主的空白工牌先亮起操作者名，再成为宾客并入席；补上归属后再敲钟，它举起对应杯，完成 6/6。",
            Meaning = "先有名，才有席：被抹掉名字的工牌仍能承载一个名字并被计成“人”，定界局抹掉的只是记录。",
            Detect = (snapshot, _) => Badges(snapshot.World).Any(b =>
                b.Identities.Contains("Guest") && IsSeated(snapshot.World, b.Id) && b.Name == "OperatorName" && !snapshot.World.Relations.Belongs.ContainsKey(b.Id)),
            Warmup = history => AnyBadge(history, (badge, snapshot) =>
                badge.Name != "Blank" || badge.Identities.Count > 0 || IsSeated(snapshot.World, badge.Id)),
        },
        new DiscoverySpec
        {
            Id = "X1",
            Category = "anomaly",
            CategoryLabel = "异常路线",
            Title = "顶名 · 空白工牌亮起操作者名",
            Hint1 = "五张空白工牌属于五名失踪守界员。如果让这些空白亮起别人的名字，会发生什么？",
            Hint2 = "名字该亮在哪几张牌上，又该留在哪一张之外？",
            Hint3 = "想想“属于谁”和“谁的名字”之间的关系；别把名字写到不该有的牌上。",
            Observed = "属于失踪守界员的空白工牌全部亮起操作者名，无主的那张仍保持空白；完成度仍是 5/6，世界没有判定谁“赢”了。",
            Meaning = "失踪者的名字可以被覆盖，而覆盖它的是屏幕外的你；定界局抹掉的从来不只是记录。",
            Detect = (snapshot, _) =>
            {
                var w = snapshot.World;
                var all = Badges(w);
                var wardenBadges = all.Where(b => IsMissingWardenBadge(w, b)).ToList();
                if (wardenBadges.Count == 0) return false;
                return wardenBadges.All(b => b.Name == "OperatorName")
                    && all.All(b => IsMissingWardenBadge(w, b) || b.Name != "OperatorName");
            },
            Warmup = history => AnyBadge(history, (badge, _) => badge.Name != "Blank" || badge.Identities.Count > 0),
        },
        new DiscoverySpec
        {
            Id = "X2",
            Category = "anomaly",
            CategoryLabel = "异常路线",
            Title = "被宣布不存在 · 人还坐在席上",
            Hint1 = "如果一个人被正式写成“不存在者”，他还会留在自己的座位上吗？",
            Hint2 = "“不存在”可以只改身份，不必先让他离席。",
            Hint3 = "把已入席的人写进“不存在者”名册，同时别让灰色规则替他们签离席。",
            Observed = "被写成“不存在者”的守界员仍坐在原位，但相关席位被标为“宾客资格无效”，完成度从 5/6 掉到 0/6。",
            Meaning = "“不存在”不是离开，而是被从计数里划掉；人还在席上，名字已经先被移走。",
            Detect = (snapshot, _) => ExistingObjects(snapshot.World).Any(o =>
                o.Type == "Guest" && o.Identities.Contains("Nonexistent") && IsSeated(snapshot.World, o.Id)),
            Warmup = history => AnySnapshot(history, s =>
                s.World.RoundStats.LegalLeaves.Count > 0
                || s.Unlocks.Contains("become:Nonexistent")
                || ExistingObjects(s.World).Any(o => o.Identities.Contains("Nonexistent"))),
        },
        new DiscoverySpec
        {
            Id = "W",
            Category = "wallbreaker",
            CategoryLabel = "破壁者路线",
            Title = "破壁 · 空白工牌合法离席",
            Hint1 = "一张空白工牌被当成宾客请入席，又被写成“不存在者”——它算不算“合法离席”？",
            Hint2 = "先让那张无主的空白牌入席，再把它写成不存在；离席得由灰色规则签个字才算数。",
            Hint3 = "想想哪两条灰色规则会让“不存在的人”离开，而这次被签走的是无主的空牌而不是你。",
            Observed = "无主空白工牌以宾客身份入席、被写成不存在者，随后由灰规 L 签发合法离席；第六席以合法离席记录解决，完成度 6/6，但这不是安全脱身。",
            Meaning = "定界局用来抹除人的程序，可以被一张空白工牌满足。6/6 只说明六席都被处理；安全脱身仍要求操作者本人没有被登记入席。",
            Detect = (snapshot, _) =>
            {
                var w = snapshot.World;
                return w.RoundStats.LegalLeaves.Any(rec =>
                {
                    if (!rec.IssuerRuleId.StartsWith("gray.", StringComparison.Ordinal)) return false;
                    if (!w.Objects.TryGetValue(rec.GuestId, out var guest) || !guest.Exists) return false;
                    return guest.Type == "Badge" && !w.Relations.Belongs.ContainsKey(guest.Id) && guest.Name == "Blank";
                });
            },
            Warmup = history => AnySnapshot(history, s =>
                s.World.RoundStats.LegalLeaves.Count > 0
                || s.ActiveGrayRules.Any(id => id.StartsWith("gray.", StringComparison.Ordinal))
                || Badges(s.World).Any(b => b.Identities.Count > 0 || IsSeated(s.World, b.Id) || b.Name != "Blank")),
        },
    ];

    private static int Count(Dictionary<string, int> map, string key) => map.TryGetValue(key, out var n) ? n : 0;

    private static List<WorldObject> ExistingObjects(WorldState world)
    {
        return world.Objects.Values.Where(o => o.Exists).OrderBy(o => o.Id, StringComparer.Ordinal).ToList();
    }

    private static bool IsSeated(WorldState world, string objectId) => world.Relations.SeatedAt.ContainsKey(objectId);

    private static bool SeatedGuestOfType(WorldState world, string type)
    {
        return ExistingObjects(world).Any(o => o.Type == type && o.Identities.Contains("Guest") && IsSeated(world, o.Id));
    }

    private static WorldObject? OwnerOf(WorldState world, string objectId)
    {
        if (!world.Relations.Belongs.TryGetValue(objectId, out var ownerId)) return null;
        return world.Objects.TryGetValue(ownerId, out var owner) && owner.Exists ? owner : null;
    }

    private static List<WorldObject> Badges(WorldState world) => ExistingObjects(world).Where(o => o.Type == "Badge").ToList();

    private static bool IsMissingWardenBadge(WorldState world, WorldObject badge)
    {
        var owner = OwnerOf(world, badge.Id);
        return owner != null && owner.Identities.Contains("MissingWarden");
    }

    private static WorldObject? OperatorOf(WorldState world) => ExistingObjects(world).FirstOrDefault(o => o.Type == "Operator");

    private static Snapshot? ParentOf(Snapshot snapshot, IReadOnlyList<Snapshot> history)
    {
        if (history.Count < 2) return null;
        var previous = history[^2];
        return previous.SnapshotId == snapshot.ParentId ? previous : null;
    }

    private static bool SnapshotHasThreeRings(Snapshot snapshot)
    {
        var w = snapshot.World;
        var bellRings = ExistingObjects(w).Any(o => o.Type == "Bell" && (o.RoundRingCount ?? 0) >= 3);
        return bellRings || Count(w.RoundStats.EventCounts, "BellRung") >= 3;
    }

    private static string? ObservedSeatId(Snapshot snapshot)
    {
        if (snapshot.InputCommand != "focus") return null;
        foreach (var entry in snapshot.EventLog)
        {
            if (entry.Type == "ObserveStarted") return entry.TargetId ?? entry.SubjectId;
        }
        foreach (var step in snapshot.Trace)
        {
            if (step.Event?.Type == "ObserveStarted") return step.Event.TargetId ?? step.Event.SubjectId;
        }
        return null;
    }

    private static bool OperatorSeatedByThisGaze(Snapshot snapshot, IReadOnlyList<Snapshot> history)
    {
        var seat = ObservedSeatId(snapshot);
        if (seat is null) return false;
        var parent = ParentOf(snapshot, history);
        if (parent is null) return false;
        if (parent.World.Relations.SeatedAt.Values.Contains(seat)) return false;
        var op = OperatorOf(snapshot.World);
        if (op is null || !op.Identities.Contains("Guest")) return false;
        return snapshot.World.Relations.SeatedAt.TryGetValue(op.Id, out var seated) && seated == seat;
    }

    private static bool OperatorSeatedAsGuestState(Snapshot snapshot)
    {
        var op = OperatorOf(snapshot.World);
        return op != null && op.Identities.Contains("Guest") && IsSeated(snapshot.World, op.Id);
    }

    private static bool AutonomousGuestAfterThreeRingsInTrace(Snapshot snapshot)
    {
        var world = snapshot.World;
        var autonomousGuests = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in ExistingObjects(world))
        {
            if (o.Type == "Guest" && o.Identities.Contains("Autonomous") && IsSeated(world, o.Id)) autonomousGuests.Add(o.Id);
        }
        if (autonomousGuests.Count == 0) return false;
        var bellRingsSeen = 0;
        foreach (var step in snapshot.Trace)
        {
            if (step.Event?.Type == "BellRung") bellRingsSeen += 1;
            if (bellRingsSeen < 3) continue;
            foreach (var fire in step.Fires)
            {
                if (fire.Outcome != "accepted" || fire.Action != "Become") continue;
                if (!fire.Binding.TryGetValue("self", out var selfId) || selfId is null || !autonomousGuests.Contains(selfId)) continue;
                if (step.Diff.Contains($"identity:+{selfId}:Autonomous")) return true;
            }
        }
        return false;
    }

    private static bool AutonomousGuestState(Snapshot snapshot)
    {
        return ExistingObjects(snapshot.World).Any(o =>
            o.Type == "Guest" && o.Identities.Contains("Autonomous") && IsSeated(snapshot.World, o.Id));
    }

    private static bool ReflectionGuestMirrorsOperatorState(Snapshot snapshot)
    {
        var world = snapshot.World;
        var op = OperatorOf(world);
        if (op is null) return false;
        return ExistingObjects(world).Any(o =>
            o.Type == "Reflection"
            && o.Identities.Contains("Guest")
            && IsSeated(world, o.Id)
            && world.Relations.Reflects.TryGetValue(o.Id, out var reflects)
            && reflects == op.Id);
    }

    private static bool ReflectionDisplayedOperatorRecently(Snapshot snapshot, IReadOnlyList<Snapshot> history)
    {
        var world = snapshot.World;
        var op = OperatorOf(world);
        if (op is null) return false;
        var displayedReflections = new HashSet<string>(StringComparer.Ordinal);
        var parent = ParentOf(snapshot, history);
        var sources = new List<Snapshot> { snapshot };
        if (parent != null) sources.Add(parent);
        foreach (var source in sources)
        {
            var sourceOperator = OperatorOf(source.World);
            var operatorId = sourceOperator?.Id ?? op.Id;
            foreach (var step in source.Trace)
            {
                foreach (var fire in step.Fires)
                {
                    if (fire.Outcome == "accepted"
                        && fire.Action == "Display"
                        && fire.Binding.TryGetValue("self", out var selfId)
                        && selfId is not null
                        && fire.TargetIds != null
                        && fire.TargetIds.Contains(operatorId))
                    {
                        displayedReflections.Add(selfId);
                    }
                }
            }
        }
        if (displayedReflections.Count == 0) return false;
        return ExistingObjects(world).Any(o =>
            o.Type == "Reflection"
            && o.Identities.Contains("Guest")
            && IsSeated(world, o.Id)
            && world.Relations.Reflects.TryGetValue(o.Id, out var reflects)
            && reflects == op.Id
            && displayedReflections.Contains(o.Id));
    }

    private static bool BellSelfRangWhileSeatedGuest(Snapshot snapshot, IReadOnlyList<Snapshot> history)
    {
        var world = snapshot.World;
        var parent = ParentOf(snapshot, history);
        var diffs = snapshot.Trace.SelectMany(step => step.Diff).ToList();
        return ExistingObjects(world).Any(bell =>
        {
            if (bell.Type != "Bell" || !bell.Identities.Contains("Guest") || !IsSeated(world, bell.Id)) return false;
            if ((bell.RoundRingCount ?? 0) < 2) return false;
            var ruleDrivenBellRung = snapshot.EventLog.Any(entry =>
                entry.Type == "BellRung"
                && entry.SourceRuleId != "system.ringInput"
                && (entry.SubjectId == bell.Id || entry.TargetId == bell.Id));
            if (!ruleDrivenBellRung) return false;
            WorldObject? parentBell = null;
            if (parent != null) parent.World.Objects.TryGetValue(bell.Id, out parentBell);
            var guestBefore = parentBell != null && parentBell.Exists && parentBell.Identities.Contains("Guest");
            var seatedBefore = parent != null && parent.World.Relations.SeatedAt.ContainsKey(bell.Id);
            var guestAddedNow = diffs.Contains($"identity:+{bell.Id}:Guest");
            var seatedAddedNow = diffs.Any(line => line.StartsWith($"seat:{bell.Id}@", StringComparison.Ordinal));
            return (guestBefore || guestAddedNow) && (seatedBefore || seatedAddedNow);
        });
    }

    private static bool BellSeatedWithExtraRingState(Snapshot snapshot)
    {
        return ExistingObjects(snapshot.World).Any(o =>
            o.Type == "Bell"
            && o.Identities.Contains("Guest")
            && IsSeated(snapshot.World, o.Id)
            && (o.TotalRingCount ?? 0) > snapshot.Round);
    }

    private static bool AnySnapshot(IReadOnlyList<Snapshot> history, Func<Snapshot, bool> predicate) => history.Any(predicate);

    private static bool AnyBadge(IReadOnlyList<Snapshot> history, Func<WorldObject, Snapshot, bool> predicate)
    {
        return history.Any(snapshot => Badges(snapshot.World).Any(badge => predicate(badge, snapshot)));
    }

    private static bool AnyReflection(IReadOnlyList<Snapshot> history, Func<WorldObject, Snapshot, bool> predicate)
    {
        return history.Any(snapshot => ExistingObjects(snapshot.World).Any(obj => obj.Type == "Reflection" && predicate(obj, snapshot)));
    }

    private static bool AnyBell(IReadOnlyList<Snapshot> history, Func<WorldObject, Snapshot, bool> predicate)
    {
        return history.Any(snapshot => ExistingObjects(snapshot.World).Any(obj => obj.Type == "Bell" && predicate(obj, snapshot)));
    }

    private sealed class EndingFacts
    {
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
            if (snapshot.Goal.SeatStatus.TryGetValue(rec.SeatId, out var seat) && seat.Resolved && seat.Via == "LegalLeave")
            {
                legalSafeLeave = true;
                break;
            }
        }
        var completionSix = snapshot.Goal.Completion == 6;
        return new EndingFacts
        {
            IsEnding = proofOwner && operatorNonexistent && operatorNotSeated && grayL && grayN && legalSafeLeave && completionSix,
        };
    }

    /// <summary>单快照/单分支前缀的十条路线事实判定（便于测试在任意快照/合成事实上调用）。</summary>
    public static Dictionary<string, bool> DetectDiscoveryFacts(Snapshot snapshot, IReadOnlyList<Snapshot>? history = null)
    {
        var hist = history ?? new[] { snapshot };
        var outMap = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var spec in Specs) outMap[spec.Id] = spec.Detect(snapshot, hist);
        return outMap;
    }

    public static DiscoveryState Derive(RuleEngine engine, Snapshot? snapshot = null)
    {
        var target = snapshot ?? engine.GetCurrent();
        return DeriveFromHistory(engine.GetHistory(target));
    }

    public static DiscoveryState DeriveFromHistory(IReadOnlyList<Snapshot> history)
    {
        if (history.Count == 0) throw new ArgumentException("DeriveFromHistory 需要至少一个快照", nameof(history));
        var firstSeen = new Dictionary<string, Snapshot>(StringComparer.Ordinal);
        for (var index = 0; index < history.Count; index += 1)
        {
            var prefix = history.Take(index + 1).ToList();
            var snapshot = history[index];
            foreach (var spec in Specs)
            {
                if (firstSeen.ContainsKey(spec.Id)) continue;
                if (spec.Detect(snapshot, prefix)) firstSeen[spec.Id] = snapshot;
            }
        }
        var current = history[^1];
        var maxRound = history.Max(s => s.Round);
        var discoveredCount = firstSeen.Count;
        var explorationLevel = maxRound == 0 ? 0 : (discoveredCount > 0 || maxRound >= 2 ? 2 : 1);
        var entries = new List<DiscoveryEntry>();
        for (var index = 0; index < Specs.Length; index += 1)
        {
            var spec = Specs[index];
            firstSeen.TryGetValue(spec.Id, out var first);
            var discovered = first != null;
            var warmedUp = spec.Warmup(history);
            var hintsUnlocked = warmedUp ? (explorationLevel >= 2 ? 3 : 2) : 1;
            var active = discovered && (spec.Active != null ? spec.Active(current) : spec.Detect(current, history));
            entries.Add(new DiscoveryEntry
            {
                Id = spec.Id,
                Order = index,
                Category = discovered ? spec.Category : null,
                CategoryLabel = discovered ? spec.CategoryLabel : null,
                Title = discovered ? spec.Title : null,
                Hint1 = spec.Hint1,
                Hint2 = hintsUnlocked >= 2 ? spec.Hint2 : null,
                Hint3 = hintsUnlocked >= 3 ? spec.Hint3 : null,
                HintsUnlocked = hintsUnlocked,
                Observed = discovered ? spec.Observed : null,
                Meaning = discovered ? spec.Meaning : null,
                Discovered = discovered,
                FirstSnapshotId = first?.SnapshotId,
                FirstRound = first?.Round,
                ActiveInCurrent = active,
            });
        }
        var endingFacts = history.Select(EvaluateEndingFacts).ToList();
        return new DiscoveryState
        {
            Total = Specs.Length,
            DiscoveredCount = discoveredCount,
            Entries = entries,
            CurrentCompletion = current.Goal.Completion,
            CurrentSix = current.Goal.Completion == 6,
            SafeEscapeCurrent = endingFacts[^1].IsEnding,
            SafeEscapeAchieved = endingFacts.Any(e => e.IsEnding),
        };
    }
}

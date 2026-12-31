using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mixiang.Rules;

public sealed class ValidationIssue
{
    public required string Code { get; init; }
    public required string Message { get; init; }
    public string? RuleId { get; init; }
    public string? Path { get; init; }

    public JsonObject ToJson()
    {
        var o = new JsonObject
        {
            ["code"] = Code,
            ["message"] = Message,
        };
        if (RuleId is not null) o["ruleId"] = RuleId;
        if (Path is not null) o["path"] = Path;
        return o;
    }
}

public sealed class RuleValidationException : Exception
{
    public IReadOnlyList<ValidationIssue> Issues { get; }
    public RuleValidationException(IReadOnlyList<ValidationIssue> issues)
        : base("规则草稿校验未通过：" + string.Join("; ", issues.Select(i => $"{i.Code}@{i.Path ?? i.RuleId ?? "rule"}")))
    {
        Issues = issues;
    }
}

/// <summary>
/// 草稿白名单/类型/权限校验（rules.ts 的 validateRule/validateDraft 的 C# 对照）。
/// 在提交 ring/silentOpen 前对四槽规则做与 TS 同层的静态门禁：未知词表、保护目标、身份能力、
/// 合法性签发权限、条件/例外上限、重复规则 ID 等；校验失败不写快照/时间线。
/// </summary>
public static class DraftValidator
{
    private static readonly string[] ObjectTypes =
        ["Guest", "Seat", "Cup", "Bell", "Badge", "Reflection", "Operator", "Banquet"];
    private static readonly string[] ActionKinds =
        ["Belong", "SeatAt", "Follow", "Face", "Display", "Ring", "Raise", "Become"];
    private static readonly string[] ConditionKinds =
        ["Event", "Existence", "Property", "Count", "Relation", "Streak"];
    private static readonly string[] RelationKinds =
        ["BelongsTo", "SeatedAt", "CorrespondsTo", "NearestTo", "Observes", "Reflects"];
    private static readonly string[] EventKinds =
        ["RoundStarted", "BellRung", "ObserveStarted", "RaiseSucceeded", "AllSeatedRaised", "Leave"];
    private static readonly string[] IdentityTokens =
        ["Guest", "MissingWarden", "Autonomous", "Operator", "Nonexistent"];
    private static readonly string[] TextTokens = ["Blank", "OperatorName"];
    private static readonly string[] PropertyNames =
        ["identity", "roundRingCount", "totalRingCount", "raised", "exists", "retainedEvidenceType", "isRetainedCupOwner", "ownerless"];
    private static readonly string[] CompareOps = ["=", "≠", ">", "≥", "<", "≤", "contains", "notContains"];
    private static readonly string[] ExprKinds =
        ["self", "binding", "event", "const", "ofType", "corresponding", "ownerOf", "ownedBy", "seatOf", "occupantOf", "followTarget", "reflectTarget", "focusTarget", "nearestGuests"];

    private static bool IsIn(string? value, string[] list) => value is not null && list.Contains(value, StringComparer.Ordinal);
    private static bool IsObjectType(string? value) => IsIn(value, ObjectTypes);
    private static bool IsActionKind(string? value) => IsIn(value, ActionKinds);
    private static bool IsRelationKind(string? value) => IsIn(value, RelationKinds);
    private static bool IsEventKind(string? value) => IsIn(value, EventKinds);
    private static bool IsIdentityToken(string? value) => IsIn(value, IdentityTokens);
    private static bool IsTextToken(string? value) => IsIn(value, TextTokens);

    private static bool IsRecord(JsonNode? node) => node is JsonObject;

    private static string NodeText(JsonNode? node)
    {
        if (node is null) return "undefined";
        var str = StringValue(node);
        if (str is not null) return str;
        var kind = node.GetValueKind();
        if (kind == System.Text.Json.JsonValueKind.Null) return "null";
        if (kind == System.Text.Json.JsonValueKind.True) return "true";
        if (kind == System.Text.Json.JsonValueKind.False) return "false";
        return node.ToJsonString();
    }

    private static bool TryGetProperty(JsonObject obj, string key, out JsonNode? node)
    {
        return obj.TryGetPropertyValue(key, out node);
    }

    private static string? StringValue(JsonNode? node)
    {
        if (node is JsonValue v && v.GetValueKind() == JsonValueKind.String) return v.GetValue<string>();
        return null;
    }

    private static bool IsStringNode(JsonNode? node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.String;
    private static bool IsBoolNode(JsonNode? node) => node is JsonValue v && (v.GetValueKind() == JsonValueKind.True || v.GetValueKind() == JsonValueKind.False);
    private static bool IsNumberNode(JsonNode? node) => node is JsonValue v && v.GetValueKind() == JsonValueKind.Number;

    private static bool IsNonNegativeIntegerNode(JsonNode? node)
    {
        if (!IsNumberNode(node)) return false;
        var d = node!.GetValue<double>();
        return double.IsFinite(d) && Math.Floor(d) == d && d >= 0;
    }

    private static bool IsScalarValueNode(JsonNode? node)
    {
        if (node is null) return false;
        if (node is JsonValue v)
        {
            var kind = v.GetValueKind();
            return kind == JsonValueKind.String || kind == JsonValueKind.Number || kind == JsonValueKind.True || kind == JsonValueKind.False;
        }
        return false;
    }

    private static ValidationIssue Issue(string code, string message, string? path = null, string? ruleId = null)
    {
        return new ValidationIssue { Code = code, Message = message, Path = path, RuleId = ruleId };
    }

    public static List<ValidationIssue> ValidateDraft(
        JsonNode? draft,
        WorldState world,
        IReadOnlyCollection<string>? unlocks = null,
        bool requirePlayerOwner = true,
        int maxConditions = 2)
    {
        var issues = new List<ValidationIssue>();
        if (draft is not JsonArray array)
        {
            issues.Add(Issue("INVALID_RULE", "规则槽必须是数组（最多 4 条）", "rules"));
            return issues;
        }
        if (array.Count > 4)
        {
            issues.Add(Issue("SLOT_LIMIT", "玩家规则槽最多 4 条，第 5 条被阻止，旧规则未被覆盖", "rules"));
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < array.Count; index++)
        {
            var rule = array[index];
            if (rule is null) continue;
            var before = issues.Count;
            issues.AddRange(ValidateRule(rule, world, unlocks ?? [], requirePlayerOwner, maxConditions));
            for (var i = before; i < issues.Count; i++)
            {
                var issue = issues[i];
                if (issue.Path is null)
                {
                    issues[i] = new ValidationIssue { Code = issue.Code, Message = issue.Message, RuleId = issue.RuleId, Path = $"rules[{index}]" };
                }
                if (rule is JsonObject ro)
                {
                    var rid = StringValue(ro["id"]);
                    if (rid is not null && issues[i].RuleId is null)
                    {
                        issues[i] = new ValidationIssue { Code = issues[i].Code, Message = issues[i].Message, RuleId = rid, Path = issues[i].Path };
                    }
                }
            }
            if (rule is JsonObject ruleObj && IsStringNode(ruleObj.TryGetPropertyValue("id", out var idNode) ? idNode : null))
            {
                var rid = StringValue(ruleObj["id"])!;
                if (!seen.Add(rid))
                {
                    issues.Add(Issue("DUPLICATE_RULE_ID", $"规则 ID 重复：{rid}", $"rules[{index}]", rid));
                }
            }
        }
        return issues;
    }

    public static List<ValidationIssue> ValidateRule(
        JsonNode? ruleNode,
        WorldState world,
        IReadOnlyCollection<string> unlocks,
        bool requirePlayerOwner = true,
        int maxConditions = 2)
    {
        var issues = new List<ValidationIssue>();
        if (ruleNode is not JsonObject rule)
        {
            return [Issue("INVALID_RULE", "规则必须是结构化对象")];
        }
        var ruleId = StringValue(rule["id"]);
        string? ridForIssue = string.IsNullOrEmpty(ruleId) ? null : ruleId;
        void Add(string code, string message, string? path = null)
        {
            issues.Add(Issue(code, message, path, ridForIssue));
        }
        if (string.IsNullOrEmpty(ruleId))
        {
            Add("INVALID_RULE", "规则缺少稳定 ID");
        }
        var ownerKind = StringValue(rule["ownerKind"]);
        if (ownerKind is not ("player" or "gray"))
        {
            Add("INVALID_RULE", "规则必须声明 ownerKind=player|gray");
        }
        else if (requirePlayerOwner && ownerKind == "gray")
        {
            Add("GRAY_RULE_NOT_EDITABLE", "灰色规则不占玩家槽，不可编辑/删除/复制");
        }

        JsonObject? trigger = null;
        var hasTrigger = rule.TryGetPropertyValue("trigger", out var triggerNode);
        if (hasTrigger)
        {
            if (triggerNode is not JsonObject to)
            {
                Add("INVALID_RULE", "事件触发器必须是对象", "trigger");
            }
            else
            {
                trigger = to;
                var eventName = StringValue(to["event"]);
                if (!IsEventKind(eventName))
                {
                    Add("INVALID_VOCABULARY", $"未知事件：{NodeText(to.TryGetPropertyValue("event", out var evn) ? evn : null)}", "trigger.event");
                }
            }
        }

        // 主体
        var subjectNode = rule.TryGetPropertyValue("subject", out var sn) ? sn : null;
        JsonObject? subject = subjectNode as JsonObject;
        if (subject is null || StringValue(subject["kind"]) is null)
        {
            Add("INVALID_RULE", "规则缺少主体筛选", "subject");
        }
        else
        {
            var kind = StringValue(subject["kind"])!;
            if (kind == "type")
            {
                var hasTypeProp = subject.TryGetPropertyValue("type", out var tn);
                var typeStr = StringValue(tn);
                if (hasTypeProp && (typeStr is null || !IsObjectType(typeStr)))
                {
                    Add("INVALID_VOCABULARY", $"未知对象类型：{NodeText(tn)}", "subject.type");
                }
                foreach (var key in new[] { "identity", "alsoIdentity", "excludeIdentity" })
                {
                    if (subject.TryGetPropertyValue(key, out var vn))
                    {
                        var v = StringValue(vn);
                        if (v is null || !IsIdentityToken(v))
                        {
                            Add("INVALID_VOCABULARY", $"未知身份令牌：{NodeText(vn)}", $"subject.{key}");
                        }
                    }
                }
                if (subject.TryGetPropertyValue("seated", out var seatNode))
                {
                    var seated = StringValue(seatNode);
                    if (seated is not ("seated" or "unseated"))
                    {
                        Add("INVALID_RULE", "seated 过滤只能是 seated/unseated", "subject.seated");
                    }
                }
                if (typeStr == "Banquet")
                {
                    Add("TARGET_PROTECTED", "宴会/完成度是受保护目标，不能作为玩家规则主体", "subject");
                }
                var hasScope = StringValue(subject.TryGetPropertyValue("type", out var tpn) ? tpn : null) is not null
                    || StringValue(subject.TryGetPropertyValue("identity", out var idn) ? idn : null) is not null
                    || StringValue(subject.TryGetPropertyValue("alsoIdentity", out var an) ? an : null) is not null;
                if (!hasScope)
                {
                    Add("SUBJECT_SCOPE_REQUIRED", "主体必须有明确对象类型或身份筛选，不能是“全部对象”通配；请选择具体对象或筛选", "subject");
                }
            }
            else if (kind == "id")
            {
                var id = StringValue(subject.TryGetPropertyValue("id", out var idn) ? idn : null);
                if (string.IsNullOrEmpty(id) || !world.Objects.ContainsKey(id))
                {
                    Add("UNKNOWN_OBJECT", $"主体对象不存在：{NodeText(subject.TryGetPropertyValue("id", out var sidn) ? sidn : null)}", "subject.id");
                }
                else if (id == RootIds.Banquet)
                {
                    Add("TARGET_PROTECTED", "宴会/完成度是受保护目标，不能作为玩家规则主体", "subject");
                }
            }
            else if (kind == "eventSubject")
            {
                if (trigger is null)
                {
                    Add("INVALID_RULE", "eventSubject 主体只能用于事件规则", "subject");
                }
            }
            else if (kind == "provenMaster")
            {
                if (ownerKind != "gray")
                {
                    Add("PERMISSION_DENIED", "“已证明的主人”是灰色规则专用主体", "subject");
                }
            }
            else
            {
                Add("INVALID_VOCABULARY", $"未知主体筛选：{kind}", "subject");
            }
        }

        // 条件与例外
        var conditionsNode = rule.TryGetPropertyValue("conditions", out var cn) ? cn : null;
        if (conditionsNode is not JsonArray conditions)
        {
            Add("INVALID_RULE", "conditions 必须是数组（不支持或/条件组）", "conditions");
        }
        else
        {
            if ((trigger is not null ? 1 : 0) + conditions.Count > maxConditions)
            {
                var limitMessage = trigger is not null
                    ? $"首关每条规则最多 {maxConditions} 个“且”条件；事件触发时最多可再加 {Math.Max(0, maxConditions - 1)} 个条件（当前 {conditions.Count} 个条件），可把触发改为“持续生效（无事件）”；不支持或/条件组嵌套"
                    : $"首关每条规则最多 {maxConditions} 个“且”条件（当前 {conditions.Count} 个条件）；不支持或/条件组嵌套";
                Add("CONDITION_LIMIT", limitMessage, "conditions");
            }
            for (var idx = 0; idx < conditions.Count; idx++)
            {
                var before = issues.Count;
                ValidateCondition(conditions[idx], world, issues, $"conditions[{idx}]", false, ridForIssue);
                _ = before;
            }
        }
        var hasException = rule.TryGetPropertyValue("exception", out var exceptionNode);
        if (hasException && exceptionNode is not null)
        {
            if (exceptionNode is JsonArray)
            {
                Add("EXCEPTION_LIMIT", "首关每条规则最多一个例外条件", "exception");
            }
            else
            {
                ValidateCondition(exceptionNode, world, issues, "exception", true, ridForIssue);
            }
        }
        else if (rule.ContainsKey("exceptions"))
        {
            Add("EXCEPTION_LIMIT", "首关每条规则最多一个例外条件", "exceptions");
        }

        // 动作
        var actionNode = rule.TryGetPropertyValue("action", out var an2) ? an2 : null;
        if (actionNode is not JsonObject act)
        {
            Add("INVALID_VOCABULARY", $"未知动作：{(actionNode is null ? "undefined" : actionNode.ToJsonString())}", "action");
            return issues;
        }
        var actKindValue = StringValue(act["kind"]);
        if (!IsActionKind(actKindValue))
        {
            Add("INVALID_VOCABULARY", $"未知动作：{(actKindValue ?? "undefined")}", "action");
            return issues;
        }
        var actKind = actKindValue!;
        var hasPolarity = act.TryGetPropertyValue("polarity", out var pn);
        var polarity = !hasPolarity || pn is null ? "add" : (StringValue(pn) ?? pn.ToJsonString());
        if (polarity is not ("add" or "remove"))
        {
            Add("INVALID_POLARITY", "polarity 只能是 add/remove", "action.polarity");
        }
        if (polarity == "remove" && actKind is not ("Belong" or "SeatAt" or "Follow" or "Become"))
        {
            Add("INVALID_POLARITY", $"“{actKind}”不支持反转/移除", "action.polarity");
        }
        var signLegalLeaveNode = act.TryGetPropertyValue("signLegalLeave", out var sln) ? sln : null;
        var signLegalLeave = IsTruthy(signLegalLeaveNode);
        if (signLegalLeave)
        {
            if (ownerKind != "gray")
            {
                Add("PERMISSION_DENIED", "只有灰色规则可签发合法离席记录", "action.signLegalLeave");
            }
            if (actKind != "SeatAt" || polarity != "remove")
            {
                Add("INVALID_RULE", "合法离席签发只能用于 SeatAt remove", "action.signLegalLeave");
            }
        }

        var subjType = SelectorStructuralType(subject, world);
        var actAllowToken = actKind == "Display" && subjType == "Badge";
        var hasTarget = act.TryGetPropertyValue("target", out var targetNode);
        if (hasTarget || actKind is "Belong" or "SeatAt" or "Follow" or "Face" or "Display" or "Raise")
        {
            if (actKind == "Display" && subjType == "Reflection")
            {
                ValidateTargetExpr(targetNode, actKind, world, issues, "action.target", false, ridForIssue);
            }
            else if (hasTarget)
            {
                ValidateTargetExpr(targetNode, actKind, world, issues, "action.target", actAllowToken, ridForIssue);
            }
        }

        var resolvedRule = rule;
        switch (actKind)
        {
            case "Ring":
                if (!SelectorGuaranteesType(subject, "Bell", world))
                {
                    Add("ACTION_SUBJECT_MISMATCH", "只有钟能执行响起", "action");
                }
                if (hasTarget || act.TryGetPropertyValue("identity", out _))
                {
                    Add("INVALID_ACTION_ARGS", "响起不接受目标或身份参数", "action");
                }
                break;
            case "Raise":
                if (!hasTarget || targetNode is null || (targetNode is JsonObject targetObj && StringValue(targetObj["kind"]) == "token"))
                {
                    Add("INVALID_ACTION_TARGET_TYPE", "举起必须指定单杯目标", "action.target");
                }
                if (!SelectorGuaranteesIdentity(resolvedRule, "Guest", world))
                {
                    Add("MISSING_GUEST_CAPABILITY", "主体需具有宾客身份才能举杯", "action");
                }
                break;
            case "SeatAt":
                if (!(ownerKind == "gray" && signLegalLeave) && !SelectorGuaranteesIdentity(resolvedRule, "Guest", world))
                {
                    Add("MISSING_GUEST_CAPABILITY", "主体需具有宾客身份才能入席/离开；可先让其“成为宾客”", "action");
                }
                if (!hasTarget || targetNode is null)
                {
                    Add("INVALID_ACTION_TARGET_TYPE", "入席/离开必须指定席位", "action.target");
                }
                break;
            case "Belong":
                if (subjType is null || subjType is not ("Cup" or "Badge" or "Reflection"))
                {
                    Add("INVALID_ACTION_SUBJECT_TYPE", "“属于”的主体仅支持杯子、工牌、倒影", "subject");
                }
                if (!hasTarget || targetNode is null)
                {
                    Add("INVALID_ACTION_TARGET_TYPE", "“属于”的目标必须是对象", "action.target");
                }
                break;
            case "Follow":
                if (!hasTarget || targetNode is null || (targetNode is JsonObject followTarget && StringValue(followTarget["kind"]) == "token"))
                {
                    Add("INVALID_ACTION_TARGET_TYPE", "“跟随”目标必须是可见对象", "action.target");
                }
                break;
            case "Face":
                var faceTypeOk = subjType is not null && subjType is "Cup" or "Seat" or "Reflection";
                var faceGuestOk = SelectorGuaranteesIdentity(resolvedRule, "Guest", world);
                if (!faceTypeOk && !faceGuestOk)
                {
                    Add("INVALID_ACTION_SUBJECT_TYPE", "“朝向”的主体仅支持杯子、席位、宾客、倒影", "subject");
                }
                if (!hasTarget || targetNode is null || (targetNode is JsonObject faceTarget && StringValue(faceTarget["kind"]) == "token"))
                {
                    Add("INVALID_ACTION_TARGET_TYPE", "“朝向”目标必须是可见对象", "action.target");
                }
                break;
            case "Display":
                if (subjType is not ("Reflection" or "Badge"))
                {
                    Add("INVALID_ACTION_SUBJECT_TYPE", "“显示”仅支持倒影（显示对象）与工牌（名字令牌）；席位的显示/公开标记在首关无已定义可写属性", "subject");
                }
                if (subjType == "Badge")
                {
                    if (targetNode is not JsonObject badgeTarget || StringValue(badgeTarget["kind"]) != "token")
                    {
                        Add("INVALID_ACTION_TARGET_TYPE", "工牌只接受名字令牌", "action.target");
                    }
                }
                else if (subjType == "Reflection")
                {
                    if (targetNode is JsonObject reflTarget && StringValue(reflTarget["kind"]) == "token")
                    {
                        Add("INVALID_ACTION_TARGET_TYPE", "倒影显示对象同步更新映照，不接受文字令牌", "action.target");
                    }
                }
                break;
            case "Become":
                var identity = StringValue(act.TryGetPropertyValue("identity", out var idNode) ? idNode : null);
                if (!IsIdentityToken(identity))
                {
                    var code = identity == "6/6" || subjType == "Banquet" ? "TARGET_PROTECTED" : "INVALID_VOCABULARY";
                    Add(code, $"不能把主体变成该身份/目标：{identity ?? "undefined"}", "action.identity");
                    break;
                }
                if (identity is "MissingWarden" or "Operator")
                {
                    Add("PROTECTED_IDENTITY", "出生身份与编辑权限不可改（失踪守界员/操作者身份受保护）", "action.identity");
                }
                if (identity == "Nonexistent" && ownerKind == "player" && !unlocks.Contains("become:Nonexistent"))
                {
                    Add("PERMISSION_DENIED", "“不存在者”身份令牌尚未在剧情中开放（请在“诊断”页勾选“实验解锁：不存在者”）", "action.identity");
                }
                if (subjType == "Banquet")
                {
                    Add("TARGET_PROTECTED", "不能直接改写宴会/完成度", "action");
                }
                break;
        }
        return issues;
    }

    private static bool IsTruthy(JsonNode? node)
    {
        if (node is null) return false;
        if (node is not JsonValue v) return true;
        return v.GetValueKind() switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => false,
            JsonValueKind.String => v.GetValue<string>().Length > 0,
            JsonValueKind.Number => v.GetValue<double>() != 0 && !double.IsNaN(v.GetValue<double>()),
            _ => true,
        };
    }

    private static string? SelectorStructuralType(JsonObject? subject, WorldState world)
    {
        if (subject is null) return null;
        var kind = StringValue(subject["kind"]);
        if (kind == "type") return StringValue(subject.TryGetPropertyValue("type", out var tn) ? tn : null);
        if (kind == "id")
        {
            var id = StringValue(subject.TryGetPropertyValue("id", out var idn) ? idn : null);
            if (id is not null && world.Objects.TryGetValue(id, out var obj)) return obj.Type;
        }
        return null;
    }

    private static bool SelectorGuaranteesType(JsonObject? subject, string type, WorldState world)
    {
        if (subject is null) return false;
        var kind = StringValue(subject.TryGetPropertyValue("kind", out var kindNode) ? kindNode : null);
        if (kind == "id")
        {
            var id = StringValue(subject.TryGetPropertyValue("id", out var idn) ? idn : null);
            return id is not null && world.Objects.TryGetValue(id, out var obj) && obj.Type == type;
        }
        if (kind == "type")
        {
            return StringValue(subject.TryGetPropertyValue("type", out var tn) ? tn : null) == type;
        }
        return false;
    }

    private static bool SelectorGuaranteesIdentity(JsonObject rule, string identity, WorldState world)
    {
        JsonObject? subject = rule.TryGetPropertyValue("subject", out var sn) ? sn as JsonObject : null;
        if (subject is not null)
        {
            var kind = StringValue(subject["kind"]);
            if (kind == "type")
            {
                if (StringValue(subject.TryGetPropertyValue("excludeIdentity", out var ex) ? ex : null) == identity) return false;
                if (StringValue(subject.TryGetPropertyValue("identity", out var idv) ? idv : null) == identity) return true;
                if (StringValue(subject.TryGetPropertyValue("alsoIdentity", out var also) ? also : null) == identity) return true;
                if (identity == "Guest" && StringValue(subject.TryGetPropertyValue("type", out var typeN) ? typeN : null) == "Guest") return true;
            }
            else if (kind == "id")
            {
                var id = StringValue(subject.TryGetPropertyValue("id", out var idn) ? idn : null);
                if (id is not null && world.Objects.TryGetValue(id, out var obj) && obj.Identities.Contains(identity)) return true;
            }
        }
        if (rule.TryGetPropertyValue("conditions", out var cn) && cn is JsonArray conditions)
        {
            foreach (var c in conditions)
            {
                if (c is not JsonObject co) continue;
                if (StringValue(co["kind"]) != "Property") continue;
                if (StringValue(co["property"]) != "identity") continue;
                if (StringValue(co["op"]) != "contains") continue;
                if (StringValue(co["value"]) != identity) continue;
                if (co["target"] is JsonObject to && StringValue(to["kind"]) == "self") return true;
            }
        }
        return false;
    }

    private static void ValidateBindingFilters(bool present, JsonNode? filtersNode, WorldState world, List<ValidationIssue> issues, string path, string? ruleId)
    {
        if (!present) return;
        if (filtersNode is not JsonArray filters)
        {
            issues.Add(Issue("INVALID_FILTER", "绑定过滤必须是数组", path, ruleId));
            return;
        }
        foreach (var f in filters)
        {
            if (f is not JsonObject fo || StringValue(fo["kind"]) is null)
            {
                issues.Add(Issue("INVALID_FILTER", "无法识别的绑定过滤", path, ruleId));
                continue;
            }
            var kind = StringValue(fo["kind"])!;
            if (kind is "HasIdentity" or "NotIdentity")
            {
                var identity = StringValue(fo.TryGetPropertyValue("identity", out var idn) ? idn : null);
                if (!IsIdentityToken(identity))
                {
                    issues.Add(Issue("INVALID_VOCABULARY", $"未知身份令牌：{(identity ?? "undefined")}", path, ruleId));
                }
            }
            else if (kind is not ("EmptySeat" or "Seated" or "Unseated"))
            {
                issues.Add(Issue("INVALID_FILTER", $"未知绑定过滤：{kind}", path, ruleId));
            }
        }
    }

    private static void ValidateExpr(JsonNode? exprNode, WorldState world, List<ValidationIssue> issues, string path, string? ruleId)
    {
        if (exprNode is not JsonObject expr || StringValue(expr["kind"]) is null || !ExprKinds.Contains(StringValue(expr["kind"])!, StringComparer.Ordinal))
        {
            issues.Add(Issue("INVALID_VOCABULARY", "无法识别的对象引用表达式", path, ruleId));
            return;
        }
        var kind = StringValue(expr["kind"])!;
        if (kind == "binding")
        {
            var name = StringValue(expr.TryGetPropertyValue("name", out var nn) ? nn : null);
            if (string.IsNullOrEmpty(name))
            {
                issues.Add(Issue("INVALID_RULE", "绑定变量缺少名字", path, ruleId));
            }
            if (expr.TryGetPropertyValue("targetType", out var ttn))
            {
                var tt = StringValue(ttn);
                if (tt is null || !IsObjectType(tt))
                {
                    issues.Add(Issue("INVALID_VOCABULARY", $"未知对象类型：{NodeText(ttn)}", path, ruleId));
                }
            }
            var hasFilters = expr.TryGetPropertyValue("filters", out var fn);
            ValidateBindingFilters(hasFilters, fn, world, issues, path, ruleId);
            return;
        }
        if (kind == "const")
        {
            var id = StringValue(expr.TryGetPropertyValue("id", out var idn) ? idn : null);
            if (string.IsNullOrEmpty(id) || !world.Objects.ContainsKey(id))
            {
                issues.Add(Issue("UNKNOWN_OBJECT", $"目标必须是存在对象：{id ?? "undefined"}", path, ruleId));
            }
            return;
        }
        if (kind == "ofType")
        {
            var type = StringValue(expr.TryGetPropertyValue("type", out var tn) ? tn : null);
            if (type is null || !IsObjectType(type))
            {
                issues.Add(Issue("INVALID_VOCABULARY", $"未知对象类型：{type ?? "undefined"}", path, ruleId));
            }
            return;
        }
        if (kind == "event")
        {
            var field = StringValue(expr.TryGetPropertyValue("field", out var fn) ? fn : null);
            var fields = new[] { "subjectId", "targetId", "observerId", "seatId", "cupId", "guestId" };
            if (field is null || !fields.Contains(field, StringComparer.Ordinal))
            {
                issues.Add(Issue("INVALID_RULE", $"未知事件字段：{field ?? "undefined"}", path, ruleId));
            }
            return;
        }
        if (kind == "corresponding")
        {
            var tt = StringValue(expr.TryGetPropertyValue("targetType", out var ttn) ? ttn : null);
            if (tt is null || !IsObjectType(tt))
            {
                issues.Add(Issue("INVALID_VOCABULARY", $"未知对象类型：{tt ?? "undefined"}", path, ruleId));
            }
            ValidateExpr(expr.TryGetPropertyValue("of", out var ofn) ? ofn : null, world, issues, $"{path}.of", ruleId);
            return;
        }
        if (kind is "ownerOf" or "ownedBy" or "seatOf" or "occupantOf" or "followTarget" or "reflectTarget" or "focusTarget" or "nearestGuests")
        {
            ValidateExpr(expr.TryGetPropertyValue("of", out var ofn) ? ofn : null, world, issues, $"{path}.of", ruleId);
        }
    }

    private static void ValidateTargetExpr(
        JsonNode? targetNode,
        string actionKind,
        WorldState world,
        List<ValidationIssue> issues,
        string path,
        bool allowToken,
        string? ruleId)
    {
        if (targetNode is JsonObject to && StringValue(to["kind"]) == "token")
        {
            if (!allowToken)
            {
                issues.Add(Issue("INVALID_ACTION_TARGET_TYPE", $"“{actionKind}”的目标必须是对象引用", path, ruleId));
            }
            else
            {
                var value = StringValue(to.TryGetPropertyValue("value", out var vn) ? vn : null);
                if (!IsTextToken(value))
                {
                    issues.Add(Issue("INVALID_VOCABULARY", $"未知文字令牌：{value ?? "undefined"}", path, ruleId));
                }
            }
            return;
        }
        ValidateExpr(targetNode, world, issues, path, ruleId);
        if (targetNode is JsonObject target)
        {
            var isProtected =
                (StringValue(target["kind"]) == "const" && StringValue(target.TryGetPropertyValue("id", out var idn) ? idn : null) == RootIds.Banquet)
                || (StringValue(target["kind"]) == "ofType" && StringValue(target.TryGetPropertyValue("type", out var tn) ? tn : null) == "Banquet")
                || (StringValue(target["kind"]) == "corresponding" && StringValue(target.TryGetPropertyValue("targetType", out var ttn) ? ttn : null) == "Banquet");
            if (isProtected)
            {
                issues.Add(Issue("TARGET_PROTECTED", "宴会/目标判定器受保护，不能被普通动作直接改写", path, ruleId));
            }
        }
    }

    private static void ValidateCondition(
        JsonNode? condNode,
        WorldState world,
        List<ValidationIssue> issues,
        string path,
        bool isException,
        string? ruleId)
    {
        if (condNode is not JsonObject cond)
        {
            issues.Add(Issue("INVALID_RULE", "条件必须是对象", path, ruleId));
            return;
        }
        if (isException && (cond.ContainsKey("exception") || cond.ContainsKey("exceptions")))
        {
            issues.Add(Issue("NESTED_EXCEPTION", "首关只支持一层例外，例外中不能嵌套例外", path, ruleId));
            return;
        }
        var kind = StringValue(cond.TryGetPropertyValue("kind", out var kn) ? kn : null);
        if (kind is null)
        {
            issues.Add(Issue("INVALID_RULE", "条件缺少 kind", path, ruleId));
            return;
        }
        if (!ConditionKinds.Contains(kind, StringComparer.Ordinal))
        {
            issues.Add(Issue(kind is "Or" or "And" or "Group" ? "UNSUPPORTED_LOGIC" : "INVALID_VOCABULARY", $"首关不支持该条件类型：{kind}", path, ruleId));
            return;
        }
        if (kind == "Event")
        {
            issues.Add(Issue("EVENT_MUST_BE_TRIGGER", "事件条件应作为规则触发器，而不是并列条件", path, ruleId));
            return;
        }
        if (kind == "Existence")
        {
            ValidateExpr(cond.TryGetPropertyValue("target", out var tn) ? tn : null, world, issues, $"{path}.target", ruleId);
            if (cond.TryGetPropertyValue("exists", out var en) && !IsBoolNode(en))
            {
                issues.Add(Issue("INVALID_RULE", "存在条件缺少布尔 exists", path, ruleId));
            }
            else if (!cond.TryGetPropertyValue("exists", out _))
            {
                issues.Add(Issue("INVALID_RULE", "存在条件缺少布尔 exists", path, ruleId));
            }
            return;
        }
        if (kind == "Property")
        {
            ValidateExpr(cond.TryGetPropertyValue("target", out var tn) ? tn : null, world, issues, $"{path}.target", ruleId);
            var property = StringValue(cond.TryGetPropertyValue("property", out var pn) ? pn : null);
            if (property is null || !PropertyNames.Contains(property, StringComparer.Ordinal))
            {
                issues.Add(Issue("INVALID_VOCABULARY", $"未知属性：{property ?? "undefined"}", path, ruleId));
            }
            var op = StringValue(cond.TryGetPropertyValue("op", out var opn) ? opn : null);
            if (op is null || !CompareOps.Contains(op, StringComparer.Ordinal))
            {
                issues.Add(Issue("INVALID_VOCABULARY", $"未知比较运算符：{op ?? "undefined"}", path, ruleId));
            }
            var valueNode = cond.TryGetPropertyValue("value", out var vn) ? vn : null;
            if (property == "identity")
            {
                if (op is not ("contains" or "notContains" or "=" or "≠"))
                {
                    issues.Add(Issue("INVALID_VALUE", "身份属性只支持 拥有(contains)/不拥有(notContains)/集合 =(=)/≠", path, ruleId));
                }
                else if (op is "contains" or "notContains")
                {
                    if (!IsIdentityToken(StringValue(valueNode)))
                    {
                        issues.Add(Issue("INVALID_VALUE", "身份“拥有/不拥有”比较值必须是单个受控身份令牌", path, ruleId));
                    }
                }
                else if (valueNode is JsonArray arr)
                {
                    if (arr.Any(item => !IsIdentityToken(StringValue(item))))
                    {
                        issues.Add(Issue("INVALID_VOCABULARY", "身份集合中的每一项必须是受控身份令牌", path, ruleId));
                    }
                }
                else if (!IsIdentityToken(StringValue(valueNode)))
                {
                    issues.Add(Issue("INVALID_VALUE", "身份集合 =/≠ 的值必须是身份令牌或身份令牌数组（旧草稿单令牌按单元素集合兼容）", path, ruleId));
                }
            }
            else if (!IsScalarValueNode(valueNode))
            {
                issues.Add(Issue("INVALID_VALUE", "属性比较值必须是受控标量", path, ruleId));
            }
            return;
        }
        if (kind == "Count")
        {
            ValidateExpr(cond.TryGetPropertyValue("set", out var sn) ? sn : null, world, issues, $"{path}.set", ruleId);
            var op = StringValue(cond.TryGetPropertyValue("op", out var opn) ? opn : null);
            if (op is null || !CompareOps.Contains(op, StringComparer.Ordinal))
            {
                issues.Add(Issue("INVALID_VOCABULARY", $"未知比较运算符：{op ?? "undefined"}", path, ruleId));
            }
            if (!IsNonNegativeIntegerNode(cond.TryGetPropertyValue("value", out var vn) ? vn : null))
            {
                issues.Add(Issue("INVALID_VALUE", "数量比较值必须是非负整数", path, ruleId));
            }
            return;
        }
        if (kind == "Relation")
        {
            var relation = StringValue(cond.TryGetPropertyValue("relation", out var rn) ? rn : null);
            if (!IsRelationKind(relation))
            {
                issues.Add(Issue("INVALID_VOCABULARY", $"未知关系：{relation ?? "undefined"}", path, ruleId));
            }
            ValidateExpr(cond.TryGetPropertyValue("left", out var ln) ? ln : null, world, issues, $"{path}.left", ruleId);
            ValidateExpr(cond.TryGetPropertyValue("right", out var rrn) ? rrn : null, world, issues, $"{path}.right", ruleId);
            return;
        }
        if (kind == "Streak")
        {
            var eventName = StringValue(cond.TryGetPropertyValue("event", out var en) ? en : null);
            if (!IsEventKind(eventName))
            {
                issues.Add(Issue("INVALID_VOCABULARY", $"未知事件：{eventName ?? "undefined"}", path, ruleId));
            }
            var mode = StringValue(cond.TryGetPropertyValue("mode", out var mn) ? mn : null);
            if (mode is not ("consecutive" or "cumulative"))
            {
                issues.Add(Issue("INVALID_VALUE", "连续/累计模式非法", path, ruleId));
            }
            var op = StringValue(cond.TryGetPropertyValue("op", out var opn) ? opn : null);
            if (op is null || !CompareOps.Contains(op, StringComparer.Ordinal))
            {
                issues.Add(Issue("INVALID_VOCABULARY", $"未知比较运算符：{op ?? "undefined"}", path, ruleId));
            }
            if (!IsNonNegativeIntegerNode(cond.TryGetPropertyValue("value", out var vn) ? vn : null))
            {
                issues.Add(Issue("INVALID_VALUE", "连续/累计比较值必须是非负整数", path, ruleId));
            }
        }
    }
}

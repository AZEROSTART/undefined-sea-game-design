using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Mixiang.Rules;

namespace MixiangUnity
{
    public sealed class ChapterStep
    {
        public int Index;
        public string Label;
        public string State; // done / current / upcoming
    }

    /// <summary>章节状态的只读视图：判定来自真实 Mixiang.Rules.Chapter.Derive；标题/叙事/目标/三层提示与 chapter.ts 对齐。</summary>
    public sealed class ChapterView
    {
        public string StageId;
        public int StageIndex;
        public int StepsTotal;
        public string Title;
        public string Narrative;
        public string GoalText;
        public string[] Hints = new string[3];
        public List<ChapterStep> Steps = new List<ChapterStep>();
        public bool HasRound;
        public bool EverFiveResolved;
        public bool EvidenceRetained;
        public bool Tie;
        public bool Follow;
        public bool Reflection;
        public bool Proof;
        public bool OperatorGuest;
        public bool OperatorSeated;
        public bool OperatorNonexistent;
        public bool GrayG;
        public bool GrayL;
        public bool GrayN;
        public bool LegalSafeLeave;
        public bool SandboxComplete;
        public bool StoryEnding;
        public bool EndingAchieved;
        public bool DangerousCompletion;
        public string[] Warnings = Array.Empty<string>();
        public string[] EndingText = Array.Empty<string>();
        public string Phase;
        public string PhaseLabel;
        public int Mist;
        public int Cloud;
        public int Overlap;
        public string[] Reasons = Array.Empty<string>();
        public string EvidenceCupId;
        public string ProofOwnerId;

        public string StepsSummary => string.Join(" › ", Steps.Select(s => s.State == "done" ? "✓" + s.Label : s.State == "current" ? "●" + s.Label : "○" + s.Label));
        public string CompletionBadge
        {
            get
            {
                if (StoryEnding) return "安全脱身";
                if (DangerousCompletion) return "危险 6/6";
                if (SandboxComplete) return "沙盒 6/6";
                return "进行中";
            }
        }
    }

    /// <summary>chapter.ts 的阶段标题、叙事、目标与三层提示（只由真实章节状态选择，不含可执行判定）。</summary>
    public static class StoryContent
    {
        private sealed class StageText
        {
            public string Title;
            public string Narrative;
            public string Goal;
            public string[] Hints;
        }

        private static readonly Dictionary<string, StageText> StageTexts = new Dictionary<string, StageText>(StringComparer.Ordinal)
        {
            ["prologue"] = new StageText
            {
                Title = "空白工牌与第六席",
                Narrative = "云海之上，五位戴断光面罩的守界员已经入席，胸前的工牌却是空白。第六把椅子空着，一只杯子没有主人，第六张空白工牌被递向桌外——像在等一位还没到场的人。",
                Goal = "先敲一次钟，看看这场五人宴会会走到哪一步。",
                Hints = new[]
                {
                    "钟声是这场宴会的节拍器。先听听它。",
                    "槽 1 已经放好教程举杯句，可以直接使用；以后每个词块都能替换。",
                    "点上方“敲钟运行”。留意完成度，以及第六席为什么没有解决。",
                },
            },
            ["bell"] = new StageText
            {
                Title = "让宴会先走到 5/6",
                Narrative = "钟声响过，但六席还没有得到五个明确答案。调整举杯词块，让已入席的五位宾客先完成自己的杯子。",
                Goal = "让前五席完成履约，达到 5/6。",
                Hints = new[]
                {
                    "每条规则都要主体、动作和目标。先让已入席的人举起自己席位对应的杯子。",
                    "在槽 1 写：每当钟响，已入席宾客 举起 与其席位对应且属于自己的杯子。",
                    "检查主体是否限定了“已入席宾客”，动作目标是“与其席位对应的杯子”且必须属于自己，然后敲钟。",
                },
            },
            ["retain"] = new StageText
            {
                Title = "悬空的第六杯",
                Narrative = "五位守界员都已举杯，完成度停在 5/6。第六席没有人，第六杯没有主人，空着的位置像一句没说出口的话。",
                Goal = "把“第六杯没有主人”这件事保留下来，留作之后的证据。",
                Hints = new[]
                {
                    "第六杯悬空不是失败，而是一条可以带走的线索。诊断页有“异常保留槽”。",
                    "打开“诊断”页，在第 6 杯无主（悬空）时点“保留第六杯异常 (R)”。",
                    "在诊断页的“异常证据（保留槽）”里保留第 6 杯，再回到这里继续。",
                },
            },
            ["nearest"] = new StageText
            {
                Title = "实验一 · 最近的宾客",
                Narrative = "先别急着找答案。让杯子试着认一认：谁离它最近？六只杯子、五位宾客，第六只杯子会怎么选？",
                Goal = "写一条让“任一杯子 属于 最近的宾客”的规则，运行后观察第六杯。",
                Hints = new[]
                {
                    "“最近”不是按编号挑一个，而是按桌面距离。",
                    "在空槽添加规则：主体选“任一杯子”，触发改成“持续生效（无事件）”，动作选“属于 最近的宾客”。",
                    "槽 2 写：任一杯子 → 属于 最近的宾客；敲钟后留意第六杯有两个等距的最近候选。",
                },
            },
            ["seatMaster"] = new StageText
            {
                Title = "实验二 · 席位与席主",
                Narrative = "空椅子不等于没有归属。先让无主的杯子在结构上归到自己的席位，再让它跟随席主；如果席主缺席，就跟随桌外的输入源。",
                Goal = "补齐三条关系：无主杯归对应席位；杯随席主；空席时杯跟随输入源。",
                Hints = new[]
                {
                    "把“属于席位”和“跟随人”分开写，可以占多个槽。",
                    "三条规则：无主杯属于对应席位；杯子跟随对应席位的席主；若对应席为空，杯子跟随输入源。",
                    "槽 2：若杯子无主，杯子属于对应席位；槽 3：杯子跟随其对应席位的入席者；槽 4：若对应席没有入席者，杯子跟随输入源。",
                },
            },
            ["reflection"] = new StageText
            {
                Title = "实验三 · 倒影的预演",
                Narrative = "水面下的倒影总比现实慢半拍，却会提前泄露结果。让没有席主的杯子的倒影，映出它正在跟随的对象。",
                Goal = "写一条显示规则：主体“任一倒影”使用“持续生效（无事件）”触发，让对应席为空的杯子的倒影显示该杯的跟随目标。",
                Hints = new[]
                {
                    "倒影可以“显示”另一个对象，不改变逻辑身份。",
                    "主体选“任一倒影”；触发改成“持续生效（无事件）”；条件选“主体与某杯对应（绑定 cup）”和“所绑定杯的对应席为空”；动作选“显示 所绑定杯的跟随目标”。",
                    "槽 2 写：任一倒影 + 持续生效（无事件）+ 绑定 cup + 所绑定杯的对应席为空 → 显示 所绑定杯的跟随目标。默认“每当钟响起”会占 1 个条件额度（事件触发时最多可再加 1 个条件）；也可改用单条件“倒影对应杯的席位为空”保留钟响触发。运行后看第六个倒影映出谁。",
                },
            },
            ["proof"] = new StageText
            {
                Title = "三份日志齐了",
                Narrative = "并列、跟随、映照——三条线索都指向同一个桌外的人。现在用保留的异常，把第六杯的主人指认出来。",
                Goal = "用“保留证据类型 = 无主”的杯子，让它属于其倒影所映照的对象。",
                Hints = new[]
                {
                    "你保留的异常现在可以当条件读取了。",
                    "规则：若杯子.保留证据类型 = 无主，该杯属于其倒影映照的对象。",
                    "槽 2 主体选“杯子”；条件选属性：保留证据类型 = 无主（Ownerless）；动作“属于”，目标选该杯倒影的映照对象。运行后看主人是谁。",
                },
            },
            ["registration"] = new StageText
            {
                Title = "世界看见了你",
                Narrative = "第六杯的主人、倒影映照的人、改规则的人，指向同一个名字。证明成立后，灰色规则 G 会把你登记为宾客——你还坐在桌外，但第六席已经记住了你。",
                Goal = "再敲一次钟开始新一轮：让回合开始的灰色规则生效。留意第六席与空白工牌。",
                Hints = new[]
                {
                    "证明已经成立，灰色规则 G 已启用。开轮时它会行动。",
                    "保留槽 1 的举杯句，敲钟或静默开轮都可以。",
                    "直接点“敲钟运行”；此时仍是 5/6，但操作者已获得宾客身份且尚未入席。",
                },
            },
            ["danger"] = new StageText
            {
                Title = "危险的邀请",
                Narrative = "系统已经把你当作第六位宾客。写一条规则，让拥有第六杯的宾客坐上第六席——世界会认真地为你安排座位。",
                Goal = "若操作者具有宾客身份，让操作者入席其拥有杯子对应的席位，然后敲钟。",
                Hints = new[]
                {
                    "想把主动权拿回来，得先看清系统会怎么把你请上桌。",
                    "规则：若操作者具有宾客身份，操作者入席其拥有杯子对应的席位。",
                    "在空槽写：主体“操作者”，条件“身份拥有宾客”，动作“入席”，目标“其拥有杯子对应的席位”。先敲一次钟会入席但仍是 5/6，再敲一次会变成危险的 6/6。",
                },
            },
            ["ruling"] = new StageText
            {
                Title = "最终裁定 · 合法离席",
                Narrative = "不存在者否定的是赴宴资格，不是存在本身；被保留的证据、编辑权限与你的存在都还在。让灰规 L 解除争议席占座并签发离席记录，再由灰规 N 确认。",
                Goal = "完成安全裁定：操作者为不存在者、未入席，争议席以灰色规则签发的合法离席记录解决。",
                Hints = new[]
                {
                    "如果操作者还没成为不存在者或还未入席，先补齐前面的危险入席与裁定规则。",
                    "需要：证明成立、在诊断页勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”、已入席的保留杯主人成为不存在者，并让 L 签发本轮离席记录。",
                    "先在诊断页同时勾选“裁定开放：灰规 L/N”和“实验解锁：不存在者”，再在槽 2 写“若已入席宾客是保留杯主人，该宾客成为不存在者”，敲钟。L 离席后不要急着再开一轮，安全结局在当前轮成立。",
                },
            },
            ["ending"] = new StageText
            {
                Title = "安全结局 · 第六席空着，你自由了",
                Narrative = "第六席以合法的离席记录解决，第六杯仍属于你，但“操作者”是未被登记入席的存在。两条灰色规则留在桌上：不存在的人可以离开宴会；已经离开宴会的人不再存在。五张空白工牌晃了晃，你的名字从第六张牌上褪去。",
                Goal = "安全结局已达成，6/6。你可以继续留在这里实验，或回溯查看别的分支。",
                Hints = new[]
                {
                    "结局不是终点：试试组合 A–D、冲突、循环，或回溯到任意快照重写规则。",
                    "自由实验里没有唯一答案；预演不会推进剧情，只有运行才写入快照。",
                    "点“继续探索”保持当前结局记录，再用四槽编辑器写任何合法组合。",
                },
            },
        };

        private static StageText BuildDangerSeated(bool sandboxComplete)
        {
            return new StageText
            {
                Title = sandboxComplete ? "危险已完成 6/6" : "危险的邀请 · 已入席",
                Narrative = sandboxComplete
                    ? "你确实让六席都解决了，但第六席坐着的是被登记的操作者。这是沙盒的 6/6，不是安全脱身。别接受这个座位——利用“席位不等于赴宴者”的缝隙。"
                    : "第六席已经坐上了操作者。再敲一次钟，六席都会举杯——那会是危险的 6/6；然后准备最终裁定。",
                Goal = sandboxComplete
                    ? "构造能运行的最终裁定：已入席且是保留杯主人的宾客成为“不存在者”，再让灰规 L 签发合法离席记录。"
                    : "再敲一次钟完成危险 6/6，然后准备最终裁定。",
                Hints = new[]
                {
                    "危险答案也能完成 6/6，但剧情目标另有一条：操作者没有被登记入席、争议席合法离席。",
                    "写一条规则：若已入席宾客是保留杯主人，该宾客成为不存在者；并在诊断页勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”。",
                    sandboxComplete
                        ? "槽 2 写：若已入席宾客是保留杯主人，该宾客成为不存在者。在诊断页勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”，敲钟。灰规 L 会让不存在者离席并签发合法离席记录，灰规 N 确认不存在。"
                        : "再点一次“敲钟运行”即可把危险 6/6 走完；随后把槽 2 换成“已入席的保留杯主人成为不存在者”，在诊断页勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”再敲钟。",
                },
            };
        }

        private static StageText BuildFree(int completion)
        {
            return new StageText
            {
                Title = "安全结局已达成 · 继续实验",
                Narrative = "你已经用一条可运行的裁定走出宴会。现在仍在同一条分支上，可以继续自由试验；新快照可能不再满足安全结局的当前条件，但你已完成的结局记录仍留在这条分支里。",
                Goal = $"自由实验：当前完成度 {completion}/6。可以继续写规则、回溯或点“重新开始”。",
                Hints = new[]
                {
                    "这条分支已经达成过安全结局，不必担心实验把“已完成”抹掉；若回溯到结局之前的快照，章节进度会随该快照回退。",
                    "可以试试组合 A–D、冲突、循环，或把四槽清空重新拼。",
                    "所有规则仍由真实引擎判定；想看结果为何变化，打开“预演”查看字段差异。",
                },
            };
        }

        private static StageText TextFor(string stageId, bool sandboxComplete, int completion)
        {
            if (stageId == "dangerSeated") return BuildDangerSeated(sandboxComplete);
            if (stageId == "free") return BuildFree(completion);
            return StageTexts.TryGetValue(stageId, out var text) ? text : StageTexts["prologue"];
        }

        private static string Str(JsonNode node, string key, string fallback = "")
        {
            return node is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : fallback;
        }

        private static bool Bool(JsonNode node, string key)
        {
            return node is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonValue jv && jv.TryGetValue<bool>(out var b) && b;
        }

        private static int Int(JsonNode node, string key)
        {
            return node is JsonObject o && o.TryGetPropertyValue(key, out var v) && v is JsonValue jv && jv.TryGetValue<int>(out var n) ? n : 0;
        }

        private static string[] StrArray(JsonNode node, string key)
        {
            if (node is not JsonObject o || !o.TryGetPropertyValue(key, out var v) || v is not JsonArray arr) return Array.Empty<string>();
            return arr.OfType<JsonValue>().Select(jv => jv.TryGetValue<string>(out var s) ? s : "").Where(s => s.Length > 0).ToArray();
        }

        /// <summary>用真实 Chapter.Derive 计算里程碑/阶段/相位，再配上与 chapter.ts 对齐的叙事文本。</summary>
        public static ChapterView Build(RuleEngine engine, Snapshot snapshot, EvidenceSlot evidence)
        {
            var raw = Chapter.Derive(engine, snapshot, evidence);
            var stageId = Str(raw, "stageId", "prologue");
            var sandboxComplete = Bool(raw, "sandboxComplete");
            var text = TextFor(stageId, sandboxComplete, snapshot.Goal.Completion);
            var view = new ChapterView
            {
                StageId = stageId,
                StageIndex = Int(raw, "stageIndex"),
                StepsTotal = Int(raw, "stepsTotal"),
                Title = text.Title,
                Narrative = text.Narrative,
                GoalText = text.Goal,
                Hints = text.Hints,
                SandboxComplete = sandboxComplete,
                StoryEnding = Bool(raw, "storyEnding"),
                EndingAchieved = Bool(raw, "endingAchieved"),
                DangerousCompletion = Bool(raw, "dangerousCompletion"),
                Warnings = StrArray(raw, "warnings"),
                EndingText = StrArray(raw, "endingText"),
                EvidenceCupId = raw["evidenceCupId"] is JsonValue ec && ec.TryGetValue<string>(out var ecs) ? ecs : null,
                ProofOwnerId = raw["proofOwnerId"] is JsonValue po && po.TryGetValue<string>(out var pos) ? pos : null,
            };
            if (raw["steps"] is JsonArray steps)
            {
                foreach (var s in steps.OfType<JsonObject>())
                {
                    view.Steps.Add(new ChapterStep
                    {
                        Index = Int(s, "index"),
                        Label = Str(s, "label"),
                        State = Str(s, "state"),
                    });
                }
            }
            if (raw["milestones"] is JsonObject m)
            {
                view.HasRound = Bool(m, "hasRound");
                view.EverFiveResolved = Bool(m, "everFiveResolved");
                view.EvidenceRetained = Bool(m, "evidenceRetained");
                view.Tie = Bool(m, "tie");
                view.Follow = Bool(m, "follow");
                view.Reflection = Bool(m, "reflection");
                view.Proof = Bool(m, "proof");
                view.OperatorGuest = Bool(m, "operatorGuest");
                view.OperatorSeated = Bool(m, "operatorSeated");
                view.OperatorNonexistent = Bool(m, "operatorNonexistent");
                view.GrayG = Bool(m, "grayG");
                view.GrayL = Bool(m, "grayL");
                view.GrayN = Bool(m, "grayN");
                view.LegalSafeLeave = Bool(m, "legalSafeLeave");
                view.SandboxComplete = Bool(m, "sandboxComplete");
                view.StoryEnding = Bool(m, "storyEnding");
                view.EndingAchieved = Bool(m, "endingAchieved");
                view.DangerousCompletion = Bool(m, "dangerousCompletion");
            }
            if (raw["presentation"] is JsonObject p)
            {
                view.Phase = Str(p, "phase", "mist");
                view.PhaseLabel = Str(p, "phaseLabel", "黑雾");
                view.Mist = Int(p, "mist");
                view.Cloud = Int(p, "cloud");
                view.Overlap = Int(p, "overlap");
                view.Reasons = StrArray(p, "reasons");
            }
            return view;
        }
    }
}

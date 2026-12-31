using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>
    /// 试玩/真实系统输入时的只读状态探针：仅当启动参数含 -mixiang-state-probe &lt;path&gt; 时挂载，
    /// 每 0.15s 把当前真实快照、章节、手记、规则草稿与可见控件逻辑矩形写成 JSON，供外部试玩脚本读取坐标并核对结果。
    /// 不改变任何玩法状态，不参与自动判定。
    /// </summary>
    public sealed class StateProbe : MonoBehaviour
    {
        private Bootstrap _boot;
        private string _path;
        private float _nextWrite;
        private string _lastText = "";

        public void Init(Bootstrap boot, string path)
        {
            _boot = boot;
            _path = path;
            _nextWrite = 0f;
        }

        private static string Esc(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 32) sb.Append(' ');
                        else sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        private static string Num(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        private void Update()
        {
            if (_boot == null || string.IsNullOrEmpty(_path)) return;
            if (Time.unscaledTime < _nextWrite) return;
            _nextWrite = Time.unscaledTime + 0.12f;
            try
            {
                var json = BuildJson();
                if (json == _lastText) return;
                _lastText = json;
                var tmp = _path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(_path)) File.Delete(_path);
                File.Move(tmp, _path);
            }
            catch (Exception)
            {
                // 探针写入失败不影响试玩。
            }
        }

        private string BuildJson()
        {
            var c = _boot.Controller;
            var ui = _boot.Ui;
            var view = _boot.View;
            if (c == null || ui == null || view == null) return "{}";
            var cur = c.Current;
            var ch = c.Chapter;
            var d = c.Discoveries;
            var sb = new StringBuilder();
            sb.Append("{");
            sb.Append("\"screenW\":").Append(Screen.width).Append(",\"screenH\":").Append(Screen.height);
            sb.Append(",\"logicalW\":").Append(Num(ui.LogicalWidth)).Append(",\"logicalH\":").Append(Num(ui.LogicalHeight)).Append(",\"scale\":").Append(Num(ui.CurrentScale));
            sb.Append(",\"snapshotId\":\"").Append(Esc(cur.SnapshotId)).Append("\",\"round\":").Append(cur.Round).Append(",\"completion\":").Append(cur.Goal.Completion);
            sb.Append(",\"stageId\":\"").Append(Esc(ch.StageId)).Append("\",\"stageTitle\":\"").Append(Esc(ch.Title)).Append("\"");
            sb.Append(",\"storyEnding\":").Append(ch.StoryEnding ? "true" : "false").Append(",\"endingAchieved\":").Append(ch.EndingAchieved ? "true" : "false");
            sb.Append(",\"dangerousCompletion\":").Append(ch.DangerousCompletion ? "true" : "false").Append(",\"sandboxComplete\":").Append(ch.SandboxComplete ? "true" : "false");
            sb.Append(",\"safeEscapeCurrent\":").Append(d.SafeEscapeCurrent ? "true" : "false").Append(",\"safeEscapeAchieved\":").Append(d.SafeEscapeAchieved ? "true" : "false");
            sb.Append(",\"discovered\":\"").Append(Esc(string.Join(",", d.Entries.Where(e => e.Discovered).Select(e => e.Id).OrderBy(x => x, StringComparer.Ordinal)))).Append("\"");
            sb.Append(",\"discoveredCount\":").Append(d.DiscoveredCount);
            sb.Append(",\"freshDiscoveries\":\"").Append(Esc(string.Join(",", c.FreshDiscoveryIds.OrderBy(x => x, StringComparer.Ordinal)))).Append("\"");
            sb.Append(",\"freshHints\":\"").Append(Esc(string.Join(",", c.FreshHintIds.OrderBy(x => x, StringComparer.Ordinal)))).Append("\"");
            sb.Append(",\"evidence\":");
            var ev = c.GetEvidence();
            if (ev == null) sb.Append("null"); else sb.Append("\"").Append(Esc(ev.ObjectId)).Append("\"");
            sb.Append(",\"hints\":{");
            for (var i = 0; i < d.Entries.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("\"").Append(d.Entries[i].Id).Append("\":").Append(d.Entries[i].HintsUnlocked);
            }
            sb.Append("}");
            sb.Append(",\"grayLN\":").Append(c.GrayLNActive ? "true" : "false").Append(",\"unlock\":").Append(c.NonexistentUnlocked ? "true" : "false");
            sb.Append(",\"activeGray\":\"").Append(Esc(string.Join(",", cur.ActiveGrayRules))).Append("\",\"unlocks\":\"").Append(Esc(string.Join(",", cur.Unlocks))).Append("\"");
            sb.Append(",\"rulesExpanded\":").Append(ui.RulesExpanded ? "true" : "false").Append(",\"leftPanelExpanded\":").Append(ui.LeftPanelExpanded ? "true" : "false");
            sb.Append(",\"leftTab\":\"").Append(Esc(ui.LeftTab)).Append("\",\"notebookExpanded\":").Append(ui.NotebookExpanded ? "true" : "false").Append(",\"storyExpanded\":").Append(ui.StoryExpanded ? "true" : "false");
            sb.Append(",\"rightOverflow\":").Append(ui.RightPanelOverflowed ? "true" : "false");
            sb.Append(",\"leftContentHeight\":").Append(Num(ui.LeftContentHeight)).Append(",\"leftScrollY\":").Append(Num(ui.LeftScrollY)).Append(",\"leftMaxScrollY\":").Append(Num(ui.LeftMaxScrollY));
            sb.Append(",\"lastUiAction\":\"").Append(Esc(ui.LastUiAction)).Append("\",\"lastError\":\"").Append(Esc(c.LastError)).Append("\",\"lastMessage\":\"").Append(Esc(HudUI.CleanDisplayText(c.LastMessage))).Append("\"");
            sb.Append(",\"bellAccepted\":").Append(ui.RingClickAccepted).Append(",\"bellRejected\":").Append(ui.RingClickRejected);
            sb.Append(",\"lastHintText\":\"").Append(Esc(ui.LastHintText)).Append("\"");
            sb.Append(",\"timelineCount\":").Append(c.Engine.Timeline.Count).Append(",\"branch\":\"").Append(Esc(c.BranchSummary())).Append("\"");
            sb.Append(",\"audio\":");
            var audio = _boot.Audio;
            if (audio == null)
            {
                sb.Append("null");
            }
            else
            {
                var tap = audio.Tap;
                sb.Append("{\"bound\":").Append(audio.IsBound ? "true" : "false")
                    .Append(",\"muted\":").Append(audio.Muted ? "true" : "false")
                    .Append(",\"volume\":").Append(audio.Volume.ToString("0.###", CultureInfo.InvariantCulture))
                    .Append(",\"effectiveGain\":").Append(audio.EffectiveGain.ToString("0.###", CultureInfo.InvariantCulture))
                    .Append(",\"accepted\":").Append(audio.AcceptedVoiceCount)
                    .Append(",\"ignoredPreview\":").Append(audio.IgnoredPreviewCueCount)
                    .Append(",\"bellAccepted\":").Append(audio.BellAcceptedCount)
                    .Append(",\"raiseAccepted\":").Append(audio.RaiseAcceptedCount)
                    .Append(",\"toastAccepted\":").Append(audio.ToastAcceptedCount)
                    .Append(",\"endingAccepted\":").Append(audio.EndingAcceptedCount)
                    .Append(",\"ending\":\"").Append(Esc(audio.EndingActive ?? "")).Append("\"")
                    .Append(",\"anomaly\":").Append(audio.AnomalyActive ? "true" : "false")
                    .Append(",\"anomalyGain\":").Append(audio.AnomalyLayerGain.ToString("0.##", CultureInfo.InvariantCulture))
                    .Append(",\"stoppedUndo\":").Append(audio.StoppedVoicesByUndoCount)
                    .Append(",\"stoppedJump\":").Append(audio.StoppedVoicesByJumpCount)
                    .Append(",\"stoppedRestart\":").Append(audio.StoppedVoicesByRestartCount)
                    .Append(",\"errors\":").Append(audio.AudioErrorCount)
                    .Append(",\"unknown\":").Append(audio.UnknownCueCount)
                    .Append(",\"callbacks\":").Append(tap != null ? tap.CallbackCount : 0)
                    .Append(",\"frames\":").Append(tap != null ? tap.TotalFramesSeen : 0)
                    .Append(",\"streaming\":").Append(tap != null && tap.StreamActive ? "true" : "false")
                    .Append(",\"streamFrames\":").Append(tap != null ? tap.StreamFrames : 0)
                    .Append(",\"lastControl\":\"").Append(Esc(audio.LastControlMessage)).Append("\"}");
            }
            sb.Append(",\"uiEnabled\":").Append(ui.enabled ? "true" : "false");
            sb.Append(",\"cinematic\":");
            var film = _boot.GetComponent<StoryCinematics>();
            if (film == null)
            {
                sb.Append("null");
            }
            else
            {
                sb.Append("{\"playing\":\"").Append(Esc(film.Playing.ToString())).Append("\",\"elapsed\":").Append(Num(film.Elapsed))
                    .Append(",\"duration\":").Append(Num(film.Duration)).Append("}");
            }
            sb.Append(",\"hintLocked\":[");
            var locked = new List<string>();
            foreach (var id in Mixiang.Rules.Discoveries.RouteIds) if (ui.HintLockNoted(id)) locked.Add("\"" + id + "\"");
            sb.Append(string.Join(",", locked)).Append("]");
            sb.Append(",\"preview\":");
            var p = c.LastPreview;
            if (p == null) sb.Append("null");
            else sb.Append("{\"ok\":").Append(p.Ok ? "true" : "false").Append(",\"baseSnapshotId\":\"").Append(Esc(p.BaseSnapshotId)).Append("\",\"baseCompletion\":").Append(p.BaseCompletion)
                .Append(",\"previewCompletion\":").Append(p.PreviewCompletion).Append(",\"wouldBeEnding\":").Append(p.WouldBeEnding ? "true" : "false")
                .Append(",\"wouldBeDangerous\":").Append(p.WouldBeDangerous ? "true" : "false").Append(",\"wouldBeSix\":").Append(p.WouldBeSix ? "true" : "false")
                .Append(",\"silentOpen\":").Append(p.SilentOpen ? "true" : "false").Append(",\"stageId\":\"").Append(Esc(p.WouldStageId)).Append("\"}");
            sb.Append(",\"slots\":[");
            for (var i = 0; i < RuleCatalog.SlotCount; i++)
            {
                if (i > 0) sb.Append(",");
                var s = c.Slots[i];
                if (s == null)
                {
                    sb.Append("{\"present\":false}");
                }
                else
                {
                    sb.Append("{\"present\":true,\"subject\":").Append(s.Subject).Append(",\"trigger\":").Append(s.Trigger).Append(",\"cond1\":").Append(s.Cond1).Append(",\"cond2\":").Append(s.Cond2)
                        .Append(",\"exception\":").Append(s.Exception).Append(",\"action\":").Append(s.Action).Append(",\"label\":\"").Append(Esc(RuleCatalog.BuildLabel(s))).Append("\"}");
                }
            }
            sb.Append("],\"bell\":");
            if (view.TryGetEngineIdScreenCenter("bell.01", out var sp))
            {
                var lx = sp.x / ui.CurrentScale;
                var ly = (Screen.height - sp.y) / ui.CurrentScale;
                sb.Append("{\"x\":").Append(Num(lx)).Append(",\"y\":").Append(Num(ly)).Append("}");
            }
            else
            {
                sb.Append("null");
            }
            sb.Append(",\"controls\":{");
            var first = true;
            foreach (var kv in ui.ControlRects.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var r = kv.Value;
                if (r.width <= 0f || r.height <= 0f) continue;
                if (!first) sb.Append(",");
                first = false;
                sb.Append("\"").Append(Esc(kv.Key)).Append("\":[").Append(Num(r.x)).Append(",").Append(Num(r.y)).Append(",").Append(Num(r.width)).Append(",").Append(Num(r.height)).Append("]");
            }
            sb.Append("}}");
            return sb.ToString();
        }
    }
}

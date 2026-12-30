using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MixiangUnity.EditorTools
{
    /// <summary>
    /// 供官方 Unity CLI + Pipeline 的 script eval 调用的只读控制探针与场景准备入口（不改玩法状态）。
    /// - StateJson: 读取真实 RuleEngine 快照、四槽、杯/席状态与 UI 输入计数，交叉验证真实输入后的结果。
    /// - PointerTargetsJson: 读取 Game 视图像素坐标（原点左下）中的杯子/玻璃钟中心与当前可见 UI 按钮矩形，
    ///   供 runtime.simulate_pointer 使用；坐标口径与 capture.game_view 的 gameViewWidth/Height 一致。
    /// - OpenBaselineScene: 在 Edit Mode 明确打开 Assets/Scenes/SixthSeat.unity，避免重启后 Play 空场景。
    /// </summary>
    public static class MixiangControlTools
    {
        public const string ScenePath = "Assets/Scenes/SixthSeat.unity";

        [Serializable]
        public class SlotInfo
        {
            public int slot;
            public bool present;
            public string label;
            public bool dirty;
            public int subject;
            public int trigger;
            public int cond1;
            public int cond2;
            public int action;
        }

        [Serializable]
        public class CupInfo
        {
            public string id;
            public bool raised;
            public string owner;
            public string ownerLabel;
            public string seatId;
            public string occupant;
            public bool anomaly;
            public string phase;
            public bool exists;
            public float lift;
            public float localX;
            public float localY;
            public float localZ;
            public float restY;
        }

        [Serializable]
        public class SeatInfo
        {
            public string id;
            public bool resolved;
            public string via;
            public string reason;
            public string occupant;
            public string identities;
        }

        [Serializable]
        public class UiRectInfo
        {
            public float x;
            public float y;
            public float width;
            public float height;
        }

        [Serializable]
        public class UiHitResult
        {
            public bool ok;
            public string error;
            public float logicalX;
            public float logicalY;
            public bool overUi;
            public bool rulesExpanded;
            public bool diagnosticsExpanded;
            public float logicalWidth;
            public float logicalHeight;
            public float scale;
        }

        private static UiRectInfo ToRectInfo(UnityEngine.Rect r)
        {
            return new UiRectInfo { x = r.x, y = r.y, width = r.width, height = r.height };
        }

        [Serializable]
        public class ControlState
        {
            public bool ok;
            public string error;
            public string capturedAtUtc;
            public string unityVersion;
            public string playMode;
            public bool isPlaying;
            public string sceneName;
            public string scenePath;
            public bool sceneDirty;
            public string snapshotId;
            public string parentId;
            public int round;
            public string branchId;
            public int completion;
            public string resultHash;
            public string focusId;
            public string selectedId;
            public string lastMessage;
            public string lastError;
            public int timelineCount;
            public int ringCount;
            public int focusSubmitCount;
            public int undoCount;
            public int restartCount;
            public SlotInfo[] slots;
            public bool draftValid;
            public int draftIssueCount;
            public string[] eventLog;
            public CupInfo[] cups;
            public SeatInfo[] seats;
            public string[] raiseEvents;
            public int raiseRecords;
            public string evidenceObjectId;
            public string evidencePhenomenon;
            public string evidenceSourceSnapshotId;
            public bool anomalyOn;
            public string activeCamera;
            public int pickCallCount;
            public string uiLastAction;
            public int uiButtonClicks;
            public int uiFieldClicks;
            public int uiRingAccepted;
            public int uiRingRejected;
            public string lastPickStatus;
            public string lastPickTarget;
            public string lastPickAction;
            public bool lastPickCycle;
            public int lastPickTotal;
            public string lastPickNotice;
            public string[] lastPickCandidates;
            public bool rulesExpanded;
            public bool diagnosticsExpanded;
            public bool leftPanelVisible;
            public bool rightPanelVisible;
            public float uiScale;
            public float logicalWidth;
            public float logicalHeight;
            public UiRectInfo leftPanelHit;
            public UiRectInfo rightPanelHit;
            public UiRectInfo dockHit;
            public UiRectInfo topBarHit;
            public UiRectInfo bottomBarHit;
            public string[] visibleUiControls;
            public string uiHintText;
            public string uiGoalSummary;
        }

        [Serializable]
        public class EngineTarget
        {
            public string id;
            public bool visible;
            public float x;
            public float y;
            public float z;
        }

        [Serializable]
        public class UiButtonTarget
        {
            public string id;
            public float x;
            public float y;
            public float width;
            public float height;
        }

        [Serializable]
        public class PointerTargets
        {
            public bool ok;
            public string error;
            public string capturedAtUtc;
            public bool isPlaying;
            public string sceneName;
            public int screenWidth;
            public int screenHeight;
            public string activeCamera;
            public EngineTarget[] engineTargets;
            public UiButtonTarget[] uiButtons;
        }

        private static Bootstrap FindBootstrap()
        {
            return UnityEngine.Object.FindAnyObjectByType<Bootstrap>();
        }

        public static string StateJson()
        {
            var boot = FindBootstrap();
            if (boot == null || boot.Controller == null || boot.View == null || boot.Ui == null)
            {
                return JsonUtility.ToJson(new ControlState
                {
                    ok = false,
                    error = "Bootstrap/GameController/WorldView/HudUI not found in the loaded scene.",
                    capturedAtUtc = DateTime.UtcNow.ToString("o"),
                    unityVersion = Application.unityVersion,
                    isPlaying = EditorApplication.isPlaying,
                    playMode = EditorApplication.isPlaying ? "playing" : "stopped",
                    sceneName = SceneManager.GetActiveScene().name,
                    scenePath = SceneManager.GetActiveScene().path,
                });
            }

            var controller = boot.Controller;
            var view = boot.View;
            var ui = boot.Ui;
            var snap = controller.Current;
            var scene = SceneManager.GetActiveScene();
            var dto = new ControlState
            {
                ok = true,
                capturedAtUtc = DateTime.UtcNow.ToString("o"),
                unityVersion = Application.unityVersion,
                playMode = EditorApplication.isPlaying ? "playing" : "stopped",
                isPlaying = EditorApplication.isPlaying,
                sceneName = scene.name,
                scenePath = scene.path,
                sceneDirty = scene.isDirty,
                snapshotId = snap.SnapshotId,
                parentId = snap.ParentId,
                round = snap.Round,
                branchId = snap.BranchId,
                completion = snap.Goal.Completion,
                resultHash = snap.ResultHash,
                focusId = snap.World.FocusId,
                selectedId = controller.SelectedId,
                lastMessage = controller.LastMessage,
                lastError = controller.LastError,
                timelineCount = controller.Engine.Timeline.Count,
                ringCount = controller.RingCount,
                focusSubmitCount = controller.FocusSubmitCount,
                undoCount = controller.UndoCount,
                restartCount = controller.RestartCount,
                eventLog = controller.EventLog.ToArray(),
                raiseEvents = PoseMath.RaiseEventCupOrder(snap.Trace).ToArray(),
                raiseRecords = snap.World.RoundStats.RaiseRecords.Count,
                anomalyOn = view.AnomalyOn,
                activeCamera = view.ActiveCameraName,
                pickCallCount = view.PickCallCount,
                uiLastAction = ui.LastUiAction,
                uiButtonClicks = ui.UiButtonClicks,
                uiFieldClicks = ui.UiFieldClicks,
                uiRingAccepted = ui.RingClickAccepted,
                uiRingRejected = ui.RingClickRejected,
                lastPickNotice = ui.LastPickNotice,
                rulesExpanded = ui.RulesExpanded,
                diagnosticsExpanded = ui.DiagnosticsExpanded,
                leftPanelVisible = ui.LeftPanelHitRect.width > 1f && ui.LeftPanelHitRect.height > 1f,
                rightPanelVisible = ui.RightPanelHitRect.width > 1f && ui.RightPanelHitRect.height > 1f,
                uiScale = ui.CurrentScale,
                logicalWidth = ui.LogicalWidth,
                logicalHeight = ui.LogicalHeight,
                leftPanelHit = ToRectInfo(ui.LeftPanelHitRect),
                rightPanelHit = ToRectInfo(ui.RightPanelHitRect),
                dockHit = ToRectInfo(ui.DockHitRect),
                topBarHit = ToRectInfo(ui.TopBarHitRect),
                bottomBarHit = ToRectInfo(ui.BottomBarHitRect),
                visibleUiControls = ui.GetVisibleControlIds(),
                uiHintText = ui.LastHintText,
                uiGoalSummary = ui.LastGoalSummary,
            };

            var evidence = controller.GetEvidence();
            if (evidence != null)
            {
                dto.evidenceObjectId = evidence.ObjectId;
                dto.evidencePhenomenon = evidence.VisiblePhenomenon;
                dto.evidenceSourceSnapshotId = evidence.SourceSnapshotId;
            }

            var slots = new List<SlotInfo>();
            for (var i = 0; i < RuleCatalog.SlotCount; i++)
            {
                var draft = controller.Slots[i];
                var info = new SlotInfo
                {
                    slot = i + 1,
                    present = draft != null,
                    dirty = controller.IsDraftDirty(i),
                    subject = -1,
                    trigger = -1,
                    cond1 = -1,
                    cond2 = -1,
                    action = -1,
                };
                if (draft != null)
                {
                    info.label = RuleCatalog.BuildLabel(draft);
                    info.subject = draft.Subject;
                    info.trigger = draft.Trigger;
                    info.cond1 = draft.Cond1;
                    info.cond2 = draft.Cond2;
                    info.action = draft.Action;
                }
                slots.Add(info);
            }
            dto.slots = slots.ToArray();
            var draftIssues = controller.ValidateDraftNow();
            dto.draftIssueCount = draftIssues.Count;
            dto.draftValid = draftIssues.Count == 0;

            var cups = new List<CupInfo>();
            foreach (var cupId in PoseMath.CupIds)
            {
                var desc = PoseMath.DescribeWorldCup(snap.World, snap.Round, cupId);
                var info = new CupInfo
                {
                    id = cupId,
                    exists = desc.Exists,
                    raised = desc.Raised,
                    owner = desc.Owner,
                    ownerLabel = desc.OwnerLabel,
                    seatId = desc.SeatId,
                    occupant = desc.Occupant,
                    anomaly = desc.Anomaly,
                    phase = PoseMath.CupPhaseLabel(desc),
                    lift = 0f,
                };
                if (view.Loaded && view.Glb != null && view.Glb.ObjectsByEngineId.TryGetValue(cupId, out var node)
                    && view.Manifest != null && view.Manifest.ById.TryGetValue(cupId, out var manifestNode))
                {
                    var restY = GltfToUnity.Position(manifestNode.Rest).y;
                    var p = node.transform.localPosition;
                    info.localX = p.x;
                    info.localY = p.y;
                    info.localZ = p.z;
                    info.restY = restY;
                    info.lift = p.y - restY;
                }
                cups.Add(info);
            }
            dto.cups = cups.ToArray();

            var seats = new List<SeatInfo>();
            for (var i = 1; i <= 6; i++)
            {
                var seatId = "seat.0" + i;
                var info = new SeatInfo { id = seatId };
                if (snap.Goal.SeatStatus.TryGetValue(seatId, out var st))
                {
                    info.resolved = st.Resolved;
                    info.via = st.Via;
                    info.reason = st.Reason;
                }
                if (snap.World.Relations.SeatedAt.TryGetValue(seatId, out var occ)) info.occupant = occ;
                if (snap.World.Objects.TryGetValue(seatId, out var seatObj) && seatObj.Identities != null)
                {
                    info.identities = string.Join(",", seatObj.Identities.OrderBy(x => x, StringComparer.Ordinal));
                }
                seats.Add(info);
            }
            dto.seats = seats.ToArray();

            var pick = ui.LastHandledPick;
            if (pick != null)
            {
                dto.lastPickStatus = pick.Status;
                dto.lastPickTarget = pick.Target?.EngineId;
                dto.lastPickAction = pick.Action;
                dto.lastPickCycle = pick.Cycle;
                dto.lastPickTotal = pick.Total;
                if (pick.Candidates != null) dto.lastPickCandidates = pick.Candidates.Select(c => c.EngineId).ToArray();
            }
            return JsonUtility.ToJson(dto);
        }

        /// <summary>只读命中探针：用逻辑坐标检查当前可见顶栏/底栏/操作坞/展开面板是否拦截点击，用于验证透明区域不吞点击。</summary>
        public static string UiHitTestJson(float logicalX, float logicalY)
        {
            var boot = FindBootstrap();
            if (boot == null || boot.Ui == null)
            {
                return JsonUtility.ToJson(new UiHitResult { ok = false, error = "Bootstrap/HudUI not found in the loaded scene." });
            }
            var ui = boot.Ui;
            return JsonUtility.ToJson(new UiHitResult
            {
                ok = true,
                logicalX = logicalX,
                logicalY = logicalY,
                overUi = ui.IsLogicalPointOverUi(logicalX, logicalY),
                rulesExpanded = ui.RulesExpanded,
                diagnosticsExpanded = ui.DiagnosticsExpanded,
                logicalWidth = ui.LogicalWidth,
                logicalHeight = ui.LogicalHeight,
                scale = ui.CurrentScale,
            });
        }

        public static string PointerTargetsJson()
        {
            var boot = FindBootstrap();
            if (boot == null || boot.View == null || boot.Ui == null)
            {
                return JsonUtility.ToJson(new PointerTargets
                {
                    ok = false,
                    error = "Bootstrap/WorldView/HudUI not found in the loaded scene.",
                    capturedAtUtc = DateTime.UtcNow.ToString("o"),
                    isPlaying = EditorApplication.isPlaying,
                    sceneName = SceneManager.GetActiveScene().name,
                });
            }
            var view = boot.View;
            var ui = boot.Ui;
            var dto = new PointerTargets
            {
                ok = true,
                capturedAtUtc = DateTime.UtcNow.ToString("o"),
                isPlaying = EditorApplication.isPlaying,
                sceneName = SceneManager.GetActiveScene().name,
                // 以活动相机/Game 视图渲染目标为准；Editor 脚本里的 Screen 可能返回 Editor 主窗口尺寸。
                screenWidth = view.ActiveCamera != null ? view.ActiveCamera.pixelWidth : Screen.width,
                screenHeight = view.ActiveCamera != null ? view.ActiveCamera.pixelHeight : Screen.height,
                activeCamera = view.ActiveCameraName,
            };
            var engineTargets = new List<EngineTarget>();
            var ids = PoseMath.CupIds.Concat(new[] { "bell.01" });
            foreach (var id in ids)
            {
                var target = new EngineTarget { id = id };
                if (view.TryGetEngineIdScreenCenter(id, out var sp))
                {
                    target.visible = sp.z > 0f;
                    target.x = sp.x;
                    target.y = sp.y;
                    target.z = sp.z;
                }
                engineTargets.Add(target);
            }
            dto.engineTargets = engineTargets.ToArray();

            var buttons = new List<UiButtonTarget>();
            foreach (var buttonId in ui.GetVisibleControlIds())
            {
                if (ui.TryGetControlScreenRect(buttonId, out var r))
                {
                    buttons.Add(new UiButtonTarget
                    {
                        id = buttonId,
                        x = r.x,
                        y = r.y,
                        width = r.width,
                        height = r.height,
                    });
                }
            }
            dto.uiButtons = buttons.ToArray();
            return JsonUtility.ToJson(dto);
        }

        [Serializable]
        public class ControlViewResult
        {
            public bool ok;
            public int requestedWidth;
            public int requestedHeight;
            public float gameViewWidth;
            public float gameViewHeight;
            public float windowX;
            public float windowY;
            public float windowWidth;
            public float windowHeight;
        }

        /// <summary>
        /// Edit Mode 下端到端准备可复现的 Game 视图尺寸（默认 1500x900，与播放器默认窗口/验证截图一致）。
        /// batchmode 默认 GameView 窗口很小（本机为 321x552 逻辑点），HudUI 按 Screen 高度缩放会挤压面板；
        /// 这里打开 GameView 并把其窗口调整到目标渲染像素尺寸，再用 Handles.GetMainGameViewSize 校验后才返回成功。
        /// </summary>
        public static System.Threading.Tasks.Task<string> PrepareControlViewAsync()
        {
            return PrepareControlViewSizeAsync(1500, 900);
        }

        /// <summary>按指定渲染像素尺寸准备 Game 视图（用于三尺寸回归：1500x900、1280x800、1024x768）；仅 Edit Mode 可用。</summary>
        public static async System.Threading.Tasks.Task<string> PrepareControlViewSizeAsync(int targetWidth, int targetHeight)
        {
            var targetW = Mathf.Clamp(targetWidth, 640, 3840);
            var targetH = Mathf.Clamp(targetHeight, 480, 2160);
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("PrepareControlView refused: editor is playing or changing play mode.");
            var gvType = Type.GetType("UnityEditor.GameView,UnityEditor");
            if (gvType == null) throw new InvalidOperationException("UnityEditor.GameView type not found.");
            var gv = EditorWindow.GetWindow(gvType);
            gv.Show();
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var targetSizeProp = gvType.GetProperty("targetSize", flags);
            for (var attempt = 0; attempt < 6; attempt++)
            {
                var cur = Handles.GetMainGameViewSize();
                if (Math.Abs(cur.x - targetW) < 0.5f && Math.Abs(cur.y - targetH) < 0.5f) break;
                var pos = gv.position;
                var scaleX = pos.width > 1f ? cur.x / pos.width : 2f;
                var scaleY = pos.height > 1f ? cur.y / pos.height : 2f;
                if (scaleX <= 0f) scaleX = 2f;
                if (scaleY <= 0f) scaleY = 2f;
                var w = pos.width + (targetW - cur.x) / scaleX;
                var h = pos.height + (targetH - cur.y) / scaleY;
                if (attempt == 0)
                {
                    // 初始尺寸可能离谱（工具栏高度不同），先给一个接近目标的窗口尺寸再微调。
                    w = Math.Max(pos.width, targetW / 2f);
                    h = Math.Max(pos.height, targetH / 2f + 24f);
                }
                gv.position = new Rect(pos.x, pos.y, Mathf.Max(200f, w), Mathf.Max(150f, h));
                if (attempt == 2 && targetSizeProp != null && targetSizeProp.CanWrite)
                {
                    try { targetSizeProp.SetValue(gv, new Vector2(targetW, targetH)); } catch (Exception) { }
                }
                EditorApplication.QueuePlayerLoopUpdate();
                await System.Threading.Tasks.Task.Delay(120);
            }
            var finalSize = Handles.GetMainGameViewSize();
            var rect = gv.position;
            return JsonUtility.ToJson(new ControlViewResult
            {
                ok = Math.Abs(finalSize.x - targetW) < 0.5f && Math.Abs(finalSize.y - targetH) < 0.5f,
                requestedWidth = targetW,
                requestedHeight = targetH,
                gameViewWidth = finalSize.x,
                gameViewHeight = finalSize.y,
                windowX = rect.x,
                windowY = rect.y,
                windowWidth = rect.width,
                windowHeight = rect.height,
            });
        }

        /// <summary>Edit Mode 下打开基线场景；若正在 Play/切换 Play 则拒绝并返回错误。</summary>
        public static string OpenBaselineScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("OpenBaselineScene refused: editor is playing or changing play mode.");
            if (!File.Exists(ScenePath)) throw new FileNotFoundException("Baseline scene not found", ScenePath);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var roots = scene.GetRootGameObjects();
            var hasBootstrap = roots.Any(root => root.GetComponentInChildren<Bootstrap>(true) != null);
            return JsonUtility.ToJson(new SceneOpenResult
            {
                ok = hasBootstrap,
                scenePath = scene.path,
                sceneName = scene.name,
                rootCount = roots.Length,
                hasBootstrap = hasBootstrap,
                bootstrapNames = roots.Where(root => root.GetComponentInChildren<Bootstrap>(true) != null).Select(root => root.name).ToArray(),
            });
        }

        [Serializable]
        public class SceneOpenResult
        {
            public bool ok;
            public string scenePath;
            public string sceneName;
            public int rootCount;
            public bool hasBootstrap;
            public string[] bootstrapNames;
        }
    }
}

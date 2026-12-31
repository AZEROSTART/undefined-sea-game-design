using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mixiang.Rules;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MixiangUnity
{
    /// <summary>
    /// IMGUI 沉浸式功能界面与输入层：顶栏只显示章节/目标进度/机位，底部操作坞常驻核心入口；
    /// 左侧按需展开“故事 / 手记 / 预演 / 时间线 / 诊断”五个只读面板，右侧按需展开四槽结构化规则编辑器。
    /// 所有按钮、键盘、巡检与真实输入都只调用 GameController 的同一组公开方法与 Perform* 入口；
    /// 3D 画布点击走 WorldView.PickAtScreen 的真实射线拾取路径。
    /// </summary>
    public sealed class HudUI : MonoBehaviour
    {
        private GameController _controller;
        private WorldView _view;
        private readonly BellTriggerGate _gate = new BellTriggerGate();

        public bool InputEnabled = true;
        public PickResult LastHandledPick { get; private set; }
        public string LastPickNotice = "";
        public int RingClickAccepted { get; private set; }
        public int RingClickRejected { get; private set; }
        public int UiButtonClicks { get; private set; }
        public int UiFieldClicks { get; private set; }
        public string LastUiAction = "";
        /// <summary>规则四槽面板是否展开（默认收起）。</summary>
        public bool RulesExpanded { get; private set; }
        /// <summary>左侧面板是否展开（默认收起）；展开时显示 LeftTab 对应的只读面板。</summary>
        public bool LeftPanelExpanded => _leftExpanded;
        /// <summary>左侧当前页签：story / notebook / preview / timeline / diagnostics。</summary>
        public string LeftTab => _leftTab;
        /// <summary>旧探针兼容：左侧展开且停留在“诊断”页签时为真。</summary>
        public bool DiagnosticsExpanded => _leftExpanded && _leftTab == "diagnostics";
        public bool NotebookExpanded => _leftExpanded && _leftTab == "notebook";
        public bool StoryExpanded => _leftExpanded && _leftTab == "story";
        public bool PreviewExpanded => _leftExpanded && _leftTab == "preview";
        public bool TimelineExpanded => _leftExpanded && _leftTab == "timeline";
        /// <summary>最近一次 OnGUI Repaint 时实际展开面板的可见矩形（逻辑坐标）；收起时宽高为 0。</summary>
        public Rect LeftPanelHitRect { get; private set; }
        public Rect RightPanelHitRect { get; private set; }
        /// <summary>右侧四槽面板内容是否超过面板可用高度（布局回归探针）。</summary>
        public bool RightPanelOverflowed { get; private set; }
        public bool HintLockNoted(string routeId) => _hintLockNote.Contains(routeId);
        public int HintRevealed(string routeId) => _hintRevealed.TryGetValue(routeId, out var n) ? n : 0;
        public Rect TopBarHitRect => _topRect;
        public Rect BottomBarHitRect => _bottomRect;
        public Rect DockHitRect => _dockRect;
        /// <summary>当前屏幕上实际显示的中文提示（已去除英文调试信息），供探针核对。</summary>
        public string LastHintText { get; private set; } = "";
        /// <summary>顶栏简洁中文目标进度文字，供探针核对。</summary>
        public string LastGoalSummary { get; private set; } = "";
        public float CurrentScale => _scale;
        public float LogicalWidth => _logicalW;
        public float LogicalHeight => _logicalH;
        public bool LastCanvasPointerBlockedByUi { get; private set; }
        public int CanvasPointerCount { get; private set; }
        public int UiActionCount { get; private set; }
        /// <summary>最近一次 Repaint 记录的可见控件矩形（逻辑坐标），供 Editor 控制探针读取。</summary>
        public readonly Dictionary<string, Rect> ControlRects = new Dictionary<string, Rect>(StringComparer.Ordinal);
        private readonly List<string> _visiblePointerControls = new List<string>();
        private float _lastScreenHeight = 900f;

        // 左侧/右侧面板与滚动位置
        private bool _leftExpanded;
        private string _leftTab = "story";
        private Vector2 _leftScroll;
        // 叙事/手记的渐进提示状态
        private int _storyHintLevel = 1;
        private string _lastStoryStage;
        private readonly Dictionary<string, int> _hintRevealed = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _hintLockNote = new HashSet<string>(StringComparer.Ordinal);
        private float _leftContentWidth = 250f;
        private bool _inLeftScroll;
        private Rect _leftViewport;
        private readonly Dictionary<string, float> _leftTabHeights = new Dictionary<string, float>(StringComparer.Ordinal);
        private float _leftContentHeight;
        private float _leftMaxScroll;
        private const float RightErrorAreaHeight = 56f;
        /// <summary>左侧当前页签的实测内容高度（逻辑像素），供滚动/布局回归探针核对。</summary>
        public float LeftContentHeight => _leftContentHeight;
        /// <summary>左侧当前滚动位置与最大可滚动距离（逻辑像素），供“过滚不发白”回归核对。</summary>
        public float LeftScrollY => _leftScroll.y;
        public float LeftMaxScrollY => _leftMaxScroll;

        private Font _font;
        private bool _stylesReady;
        private Texture2D _white;
        private GUIStyle _panel, _slot, _topBar, _dockBar, _bottomBar, _bottomText, _bottomError, _title, _h2, _h2small, _label, _small,
            _tiny, _big, _value, _caption, _button, _buttonActive, _smallButton, _smallActive, _arrow, _score, _scoreDone, _badge,
            _tag, _preview, _log, _okText, _warnText, _errorWrap, _errorBox, _slotTitle, _goalLabel, _dockText, _dockTextGold,
            _wrapBig, _wrapText, _wrapSmall, _wrapGold, _wrapError, _wrapGreen, _chip, _chipGold, _chipGreen, _chipRed;

        private float _scale = 1f;
        private float _logicalW = 1500f;
        private float _logicalH = 900f;
        private Rect _leftRect, _rightRect, _topRect, _bottomRect, _dockRect;

        private static readonly Color ColText = new Color(0.902f, 0.945f, 1f, 1f);
        private static readonly Color ColDim = new Color(0.62f, 0.72f, 0.82f, 1f);
        private static readonly Color ColGold = new Color(1f, 0.82f, 0.4f, 1f);
        private static readonly Color ColCyan = new Color(0.435f, 0.91f, 0.824f, 1f);
        private static readonly Color ColOrange = new Color(1f, 0.65f, 0.302f, 1f);
        private static readonly Color ColGreen = new Color(0.58f, 0.9f, 0.62f, 1f);
        private static readonly Color ColRed = new Color(1f, 0.56f, 0.5f, 1f);

        private const float TopBarHeight = 56f;
        private const float BottomBarHeight = 30f;
        private const float DockHeight = 44f;

        public void Bind(GameController controller, WorldView view)
        {
            _controller = controller;
            _view = view;
            _controller.OnTransition += t => { if (!t.Animate) _gate.Cancel(); };
            _controller.OnRestart += _ => _gate.Cancel();
            RefreshMetrics();
        }

        private void RefreshMetrics()
        {
            _lastScreenHeight = Screen.height;
            _scale = Mathf.Max(0.5f, Screen.height / 900f);
            _logicalW = Screen.width / _scale;
            _logicalH = Screen.height / _scale;
            var leftWidth = Mathf.Clamp(_logicalW * 0.24f, 276f, 320f);
            var rightWidth = Mathf.Clamp(_logicalW * 0.28f, 360f, 420f);
            var dockW = Mathf.Min(1110f, _logicalW - 16f);
            _dockRect = new Rect(Mathf.Round((_logicalW - dockW) * 0.5f), _logicalH - BottomBarHeight - 6f - DockHeight, dockW, DockHeight);
            // 左右面板底边停在操作坞上方，避免展开面板/滚动内容被操作坞遮挡。
            var panelTop = TopBarHeight + 10f;
            var panelHeight = Mathf.Max(200f, _dockRect.y - 8f - panelTop);
            _leftRect = new Rect(10f, panelTop, leftWidth, panelHeight);
            _rightRect = new Rect(_logicalW - rightWidth - 10f, panelTop, rightWidth, panelHeight);
            _topRect = new Rect(0f, 0f, _logicalW, TopBarHeight);
            _bottomRect = new Rect(0f, _logicalH - BottomBarHeight, _logicalW, BottomBarHeight);
        }

        private static Rect ToLogicalPanelRect(Rect measured, Rect area)
        {
            if (measured.x < area.x - 1f || measured.y < area.y - 1f)
                return new Rect(area.x + measured.x, area.y + measured.y, measured.width, measured.height);
            return measured;
        }

        /// <summary>仅当指针落在实际绘制的可见顶栏/底栏/操作坞/展开面板内才视为 UI 命中；透明区域一律放行给 3D 画布。</summary>
        public bool IsPointerOverUi(Vector2 screenPos)
        {
            if (_scale <= 0f) RefreshMetrics();
            var lx = screenPos.x / _scale;
            var ly = (Screen.height - screenPos.y) / _scale;
            return IsLogicalPointOverUi(lx, ly);
        }

        /// <summary>逻辑坐标版本的可见 UI 命中判断（与 IsPointerOverUi 共用同一组矩形，供探针直接核对）。</summary>
        public bool IsLogicalPointOverUi(float lx, float ly)
        {
            var p = new Vector2(lx, ly);
            return _topRect.Contains(p) || _bottomRect.Contains(p) || _dockRect.Contains(p)
                || LeftPanelHitRect.Contains(p) || RightPanelHitRect.Contains(p);
        }

        /* ----------------------------- 真实输入/自动巡检共用的动作入口 ----------------------------- */

        private void SyncStoryUi()
        {
            if (_controller == null) return;
            if (_lastStoryStage != _controller.Chapter.StageId)
            {
                var previousStage = _lastStoryStage;
                _lastStoryStage = _controller.Chapter.StageId;
                if (previousStage != null) _storyHintLevel = 1;
                if (_controller.Chapter.StageId == "ending" && previousStage != null && previousStage != "ending")
                {
                    _leftExpanded = true;
                    _leftTab = "story";
                }
            }
            if (_controller.ConsumeNotebookAutoOpen())
            {
                _leftExpanded = true;
                _leftTab = "notebook";
                _leftScroll = Vector2.zero;
            }
        }

        public void PerformSetCamera(string name)
        {
            _view.SetCamera(name);
            UiActionCount += 1;
            LastUiAction = "camera:" + name;
        }

        public void PerformFocusSelected()
        {
            _controller.FocusSelected();
            UiActionCount += 1;
            LastUiAction = "focus";
            SyncStoryUi();
        }

        public void PerformClearFocus()
        {
            _controller.ClearFocus();
            UiActionCount += 1;
            LastUiAction = "clearFocus";
            SyncStoryUi();
        }

        public void PerformRetainAnomaly()
        {
            _controller.RetainSixthCupAnomaly();
            UiActionCount += 1;
            LastUiAction = "retain";
            SyncStoryUi();
        }

        public void PerformRetainAnomalyReplace()
        {
            _controller.RetainCupEvidence("cup.06", true);
            UiActionCount += 1;
            LastUiAction = "replaceEvidence";
            SyncStoryUi();
        }

        public void PerformRetainCup(string cupId, bool replace)
        {
            _controller.RetainCupEvidence(cupId, replace);
            UiActionCount += 1;
            LastUiAction = "retainCup:" + cupId;
            SyncStoryUi();
        }

        public void PerformClearEvidence()
        {
            _controller.ClearEvidence();
            UiActionCount += 1;
            LastUiAction = "clearEvidence";
            SyncStoryUi();
        }

        public void PerformSelect(string cupId)
        {
            _controller.SetSelected(cupId);
            UiActionCount += 1;
            LastUiAction = "select:" + cupId;
        }

        public void PerformUndo()
        {
            _controller.Undo();
            UiActionCount += 1;
            LastUiAction = "undo";
            SyncStoryUi();
        }

        public void PerformRestart()
        {
            _controller.Restart();
            _hintRevealed.Clear();
            _hintLockNote.Clear();
            _storyHintLevel = 1;
            _lastStoryStage = null;
            _leftScroll = Vector2.zero;
            UiActionCount += 1;
            LastUiAction = "restart";
            SyncStoryUi();
        }

        public void PerformAddBaselineSlot(int slotIndex)
        {
            _controller.AddBaselineSlot(slotIndex);
            UiActionCount += 1;
            LastUiAction = "addSlot:" + (slotIndex + 1);
        }

        public void PerformClearSlot(int slotIndex)
        {
            _controller.ClearSlot(slotIndex);
            UiActionCount += 1;
            LastUiAction = "clearSlot:" + (slotIndex + 1);
        }

        public void PerformCycleSlotField(int slotIndex, SlotField field, int delta)
        {
            _controller.CycleSlotField(slotIndex, field, delta);
            UiActionCount += 1;
            LastUiAction = $"slot{slotIndex + 1}:{field}:{(delta >= 0 ? "+" : "-")}";
        }

        public void PerformToggleRules()
        {
            RulesExpanded = !RulesExpanded;
            UiActionCount += 1;
            LastUiAction = "toggle:rules";
        }

        public void PerformSetRulesExpanded(bool expanded)
        {
            if (RulesExpanded == expanded) return;
            RulesExpanded = expanded;
            UiActionCount += 1;
            LastUiAction = "toggle:rules";
        }

        public void PerformToggleDiagnostics()
        {
            if (DiagnosticsExpanded)
            {
                _leftExpanded = false;
            }
            else
            {
                _leftExpanded = true;
                _leftTab = "diagnostics";
                _leftScroll = Vector2.zero;
            }
            UiActionCount += 1;
            LastUiAction = "toggle:diagnostics";
        }

        public void PerformSetDiagnosticsExpanded(bool expanded)
        {
            if (expanded)
            {
                if (!DiagnosticsExpanded || !_leftExpanded)
                {
                    _leftExpanded = true;
                    _leftTab = "diagnostics";
                    UiActionCount += 1;
                    LastUiAction = "toggle:diagnostics";
                }
            }
            else if (_leftExpanded)
            {
                _leftExpanded = false;
                UiActionCount += 1;
                LastUiAction = "toggle:diagnostics";
            }
        }

        /// <summary>底部操作坞/页签入口：打开左侧面板并切到指定页签；再次点击已激活的坞按钮则收起。</summary>
        public void PerformToggleLeftTab(string tab)
        {
            if (_leftExpanded && _leftTab == tab)
            {
                _leftExpanded = false;
            }
            else
            {
                var opening = !_leftExpanded || _leftTab != tab;
                _leftExpanded = true;
                _leftTab = tab;
                if (opening) _leftScroll = Vector2.zero;
            }
            UiActionCount += 1;
            LastUiAction = "toggle:" + tab;
        }

        public void PerformSetLeftTab(string tab)
        {
            if (!_leftExpanded || _leftTab != tab) _leftScroll = Vector2.zero;
            _leftExpanded = true;
            _leftTab = tab;
            UiActionCount += 1;
            LastUiAction = "tab:" + tab;
        }

        public void PerformCloseLeftPanel()
        {
            _leftExpanded = false;
            UiActionCount += 1;
            LastUiAction = "close:left";
        }

        /// <summary>把左侧滚动位置设到指定逻辑像素（越界值应由每帧 clamp 收回有效范围；验收模拟拖动过滚）。</summary>
        public void PerformScrollLeftTo(float y)
        {
            _leftScroll.x = 0f;
            _leftScroll.y = y;
            UiActionCount += 1;
            LastUiAction = "scroll:left:" + Mathf.RoundToInt(y);
        }

        public void PerformStoryHintNext()
        {
            if (_storyHintLevel < 3)
            {
                _storyHintLevel += 1;
                UiActionCount += 1;
                LastUiAction = "story:hint";
            }
        }

        public void PerformRevealHint(string routeId)
        {
            var entry = _controller.Discoveries.Entries.FirstOrDefault(e => e.Id == routeId);
            if (entry == null || entry.Discovered) return;
            var unlocked = Mathf.Clamp(entry.HintsUnlocked, 1, 3);
            var revealed = _hintRevealed.TryGetValue(routeId, out var r) ? r : 0;
            if (revealed < unlocked - 1)
            {
                _hintRevealed[routeId] = revealed + 1;
                _controller.FreshHintIds.Remove(routeId);
                _hintLockNote.Remove(routeId);
            }
            else
            {
                _hintLockNote.Add(routeId);
            }
            UiActionCount += 1;
            LastUiAction = "hint:" + routeId;
        }

        public void PerformPreview(bool silentOpen)
        {
            _controller.Preview(silentOpen);
            UiActionCount += 1;
            LastUiAction = silentOpen ? "preview:silent" : "preview:ring";
        }

        public void PerformJump(string snapshotId)
        {
            _controller.JumpToSnapshot(snapshotId);
            UiActionCount += 1;
            LastUiAction = "jump:" + snapshotId;
            SyncStoryUi();
        }

        public void PerformToggleGrayLN()
        {
            _controller.SetGrayLN(!_controller.GrayLNActive);
            UiActionCount += 1;
            LastUiAction = "toggle:grayLN";
        }

        public void PerformToggleNonexistentUnlock()
        {
            _controller.SetNonexistentUnlock(!_controller.NonexistentUnlocked);
            UiActionCount += 1;
            LastUiAction = "toggle:nonexistent";
        }

        public void PerformSubmitSilent()
        {
            _controller.SubmitRing(true);
            UiActionCount += 1;
            LastUiAction = "silentOpen";
            SyncStoryUi();
        }

        public void PerformContinueExploring()
        {
            _controller.ContinueExploring();
            PerformSetRulesExpanded(true);
            UiActionCount += 1;
            LastUiAction = "continue";
        }

        public void PerformGoToStoryTab()
        {
            _leftExpanded = true;
            _leftTab = "story";
            UiActionCount += 1;
            LastUiAction = "tab:story";
        }

        /// <summary>
        /// 画布左键点击的唯一入口（真实鼠标与自动巡检共用）：
        /// 1) 先经过 IsPointerOverUi 的可见面板命中区；2) 命中顶栏/底栏/操作坞/展开面板则拦截（由 IMGUI 处理控件）；
        /// 3) 透明区域放行给 WorldView.PickAtScreen 的真实射线多命中解析，再走 HandlePick。
        /// </summary>
        public PickResult ProcessCanvasPointer(Vector2 screenPos)
        {
            CanvasPointerCount += 1;
            LastCanvasPointerBlockedByUi = false;
            if (IsPointerOverUi(screenPos))
            {
                LastCanvasPointerBlockedByUi = true;
                return null;
            }
            var res = _view.PickAtScreen(screenPos);
            HandlePick(res);
            LastUiAction = "canvas:" + (res?.Target?.EngineId ?? res?.Status ?? "none");
            return res;
        }

        private void RememberControl(string key, Rect area)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            var measured = GUILayoutUtility.GetLastRect();
            if (_inLeftScroll)
            {
                // 左侧内容在 GUI.BeginScrollView + GUILayout.BeginArea 内布局，GetLastRect 是内容局部坐标：
                // 换算到逻辑屏幕坐标 = 滚动视口原点 + 内容局部坐标 − 当前滚动偏移。
                ControlRects[key] = new Rect(_leftViewport.x + measured.x - _leftScroll.x, _leftViewport.y + measured.y - _leftScroll.y, measured.width, measured.height);
            }
            else
            {
                ControlRects[key] = ToLogicalPanelRect(measured, area);
            }
            if (!_visiblePointerControls.Contains(key)) _visiblePointerControls.Add(key);
        }

        private void RegisterFixedControl(string key, Rect logicalRect)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            ControlRects[key] = logicalRect;
            if (!_visiblePointerControls.Contains(key)) _visiblePointerControls.Add(key);
        }

        private void PruneControlRects()
        {
            if (ControlRects.Count == _visiblePointerControls.Count) return;
            var hidden = ControlRects.Keys.Where(k => !_visiblePointerControls.Contains(k)).ToList();
            for (var i = 0; i < hidden.Count; i++) ControlRects.Remove(hidden[i]);
        }

        public string[] GetVisibleControlIds()
        {
            return _visiblePointerControls.ToArray();
        }

        /// <summary>把逻辑坐标控件矩形换算为 Game 视图屏幕像素（原点左下），供 Pipeline simulate_pointer 命中。</summary>
        public bool TryGetControlScreenRect(string key, out Rect screenRect)
        {
            if (!ControlRects.TryGetValue(key, out var r))
            {
                screenRect = default;
                return false;
            }
            var h = _lastScreenHeight > 0f ? _lastScreenHeight : Screen.height;
            var s = _scale > 0f ? _scale : Mathf.Max(0.5f, h / 900f);
            screenRect = new Rect(r.x * s, h - (r.y + r.height) * s, r.width * s, r.height * s);
            return true;
        }

        public string DumpControlCenters(string prefix = null)
        {
            var sb = new StringBuilder();
            foreach (var kv in ControlRects.Where(kv => prefix == null || kv.Key.StartsWith(prefix, StringComparison.Ordinal)).OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(kv.Key).Append('=').Append(Mathf.RoundToInt(kv.Value.center.x)).Append(',').Append(Mathf.RoundToInt(kv.Value.center.y));
            }
            return sb.ToString();
        }

        /* ----------------------------- 中文显示清洗（界面不出现英文调试字段） ----------------------------- */

        private static readonly Regex RxSnapTail = new Regex(@"\s*·\s*快照\s+snap\.\d+", RegexOptions.Compiled);
        private static readonly Regex RxHashTail = new Regex(@"\s*·\s*哈希\s+[0-9a-fA-F]+", RegexOptions.Compiled);
        private static readonly Regex RxBranchTail = new Regex(@"\s*·\s*(?:分支|branch)\s+\S+", RegexOptions.Compiled);
        private static readonly Regex RxEvidenceSource = new Regex(@"（来源\s+snap\.\d+）", RegexOptions.Compiled);
        private static readonly Regex RxUndoSnap = new Regex(@"已撤销到\s+snap\.\d+", RegexOptions.Compiled);
        private static readonly Regex RxInitialSnap = new Regex(@"(?:在)?最初(?:快照)?\s*snap\.\d+", RegexOptions.Compiled);
        private static readonly Regex RxBellPick = new Regex(@"命中玻璃钟\s*bell\.01", RegexOptions.Compiled);
        private static readonly Regex RxBell = new Regex(@"\bbell\.01\b", RegexOptions.Compiled);
        private static readonly Regex RxCup = new Regex(@"\bcup\.0?(\d+)\b", RegexOptions.Compiled);
        private static readonly Regex RxSeat = new Regex(@"\bseat\.0?(\d+)\b", RegexOptions.Compiled);
        private static readonly Regex RxGuest = new Regex(@"\bguest\.0?(\d+)\b", RegexOptions.Compiled);
        private static readonly Regex RxOperator = new Regex(@"\boperator\.player\b", RegexOptions.Compiled);
        private static readonly Regex RxRaiseList = new Regex(@"举杯事件\s*(\d+)\s*只（[^）]*）", RegexOptions.Compiled);
        private static readonly Regex RxDebugCode = new Regex(@"\b[A-Z][A-Z0-9_]{2,}\b\s*", RegexOptions.Compiled);
        private static readonly Regex RxExceptionName = new Regex(@"\b[A-Z][a-z]+(?:[A-Z][a-z]+)+Exception\b\s*", RegexOptions.Compiled);
        private static readonly Regex RxSpaces = new Regex(@"[ \t]{2,}", RegexOptions.Compiled);

        public static string CleanDisplayText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var s = raw;
            s = RxSnapTail.Replace(s, "");
            s = RxHashTail.Replace(s, "");
            s = RxBranchTail.Replace(s, "");
            s = RxEvidenceSource.Replace(s, "");
            s = RxUndoSnap.Replace(s, "已撤销");
            s = RxInitialSnap.Replace(s, "已在最初状态");
            s = RxBellPick.Replace(s, "敲响玻璃钟");
            s = RxRaiseList.Replace(s, "举杯 $1 只 ");
            s = RxOperator.Replace(s, "你");
            s = RxBell.Replace(s, "玻璃钟");
            s = RxCup.Replace(s, "第 $1 杯");
            s = RxSeat.Replace(s, "第 $1 席");
            s = RxGuest.Replace(s, "宾客 $1");
            s = RxExceptionName.Replace(s, "");
            s = RxDebugCode.Replace(s, "");
            s = s.Replace("已选 第", "已选第");
            s = RxSpaces.Replace(s, " ");
            return s.Trim(' ', '·', '，', '：', ';', '；');
        }

        private static string HumanizeId(string id)
        {
            if (string.IsNullOrEmpty(id)) return "无";
            var s = CleanDisplayText(id);
            return string.IsNullOrEmpty(s) ? "未知对象" : s;
        }

        private static string ChineseSeatReason(string reason)
        {
            switch (reason)
            {
                case "EmptySeatNoLegalLeave": return "尚无入席者";
                case "NoRaiseRecord": return "尚未举杯";
                case "Fulfillment": return "已举杯";
                default: return "尚未达成";
            }
        }

        private string ComposeHintText()
        {
            if (!string.IsNullOrEmpty(_controller.LastError)) return "[!] " + CleanDisplayText(_controller.LastError);
            var msg = CleanDisplayText(_controller.LastMessage);
            if (string.IsNullOrEmpty(msg)) msg = "点击杯子选中，点击玻璃钟或按空格敲钟；故事、手记、预演、时间线与规则编辑可按需展开。";
            return "提示：" + msg;
        }

        private string ComposeDockStatus(out bool highlighted)
        {
            var focus = _controller.Current.World.FocusId;
            if (!string.IsNullOrEmpty(focus))
            {
                highlighted = true;
                return "注视：" + HumanizeId(focus);
            }
            highlighted = false;
            var sel = _controller.SelectedId;
            if (string.IsNullOrEmpty(sel)) return "点击杯子/席位";
            return "已选：" + HumanizeId(sel);
        }

        /* ----------------------------- 样式与绘制 ----------------------------- */

        private static Texture2D SolidTexture(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, c);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        private Texture2D _whiteTex;

        private GUIStyle MakeStyle(int fontSize, Color textColor, Texture2D bg, TextAnchor anchor = TextAnchor.MiddleLeft,
            bool wordWrap = false, FontStyle fontStyle = FontStyle.Normal, RectOffset padding = null)
        {
            var s = new GUIStyle
            {
                font = _font,
                fontSize = fontSize,
                fontStyle = fontStyle,
                alignment = anchor,
                wordWrap = wordWrap,
                richText = false,
                clipping = TextClipping.Clip,
                normal = { textColor = textColor, background = bg },
                hover = { textColor = textColor, background = bg },
                active = { textColor = textColor, background = bg },
                focused = { textColor = textColor, background = bg },
                border = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 3, 3),
                padding = padding ?? new RectOffset(4, 4, 2, 2),
            };
            if (bg != null) s.border = new RectOffset(1, 1, 1, 1);
            return s;
        }

        private GUIStyle MakeButton(Color normal, Color hover, Color active, Color text, int fontSize = 13, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var n = SolidTexture(normal);
            var h = SolidTexture(hover);
            var a = SolidTexture(active);
            return new GUIStyle
            {
                font = _font,
                fontSize = fontSize,
                alignment = anchor,
                wordWrap = false,
                clipping = TextClipping.Clip,
                richText = false,
                border = new RectOffset(2, 2, 2, 2),
                margin = new RectOffset(1, 1, 1, 1),
                padding = new RectOffset(5, 5, 2, 2),
                normal = { background = n, textColor = text },
                hover = { background = h, textColor = text },
                active = { background = a, textColor = text },
                focused = { background = n, textColor = text },
                onNormal = { background = a, textColor = text },
                onHover = { background = a, textColor = text },
                onActive = { background = a, textColor = text },
            };
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _whiteTex = SolidTexture(Color.white);
            try
            {
                _font = Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Hiragino Sans GB", "Heiti SC", "Microsoft YaHei", "Noto Sans CJK SC", "Arial Unicode MS" }, 16);
            }
            catch (Exception)
            {
                _font = null;
            }
            if (_font == null) _font = GUI.skin.font;

            var panelTex = SolidTexture(new Color(0.024f, 0.067f, 0.122f, 0.92f));
            var slotTex = SolidTexture(new Color(0.055f, 0.118f, 0.19f, 0.94f));
            var topTex = SolidTexture(new Color(0.024f, 0.067f, 0.122f, 0.93f));
            var dockTex = SolidTexture(new Color(0.03f, 0.078f, 0.138f, 0.93f));
            var bottomTex = SolidTexture(new Color(0.02f, 0.05f, 0.09f, 0.94f));
            var tagTex = SolidTexture(new Color(0.32f, 0.16f, 0.03f, 0.94f));

            _panel = MakeStyle(13, ColText, panelTex, TextAnchor.UpperLeft, false, FontStyle.Normal, new RectOffset(8, 8, 6, 6));
            _slot = MakeStyle(12, ColText, slotTex, TextAnchor.UpperLeft, false, FontStyle.Normal, new RectOffset(6, 6, 2, 2));
            _slot.margin = new RectOffset(0, 0, 2, 2);
            _topBar = MakeStyle(14, ColText, topTex, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(0, 0, 0, 0));
            _dockBar = MakeStyle(12, ColText, dockTex, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(8, 8, 4, 4));
            _bottomBar = MakeStyle(13, ColText, bottomTex, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(14, 14, 0, 0));
            _title = MakeStyle(21, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _h2 = MakeStyle(15, ColText, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _h2small = MakeStyle(12, ColCyan, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _label = MakeStyle(13, ColText, null);
            _small = MakeStyle(12, ColDim, null, TextAnchor.MiddleLeft, true);
            _tiny = MakeStyle(11, ColDim, null, TextAnchor.UpperLeft, true);
            _log = MakeStyle(11, new Color(0.78f, 0.85f, 0.92f, 1f), null, TextAnchor.UpperLeft, true);
            _big = MakeStyle(17, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            _value = MakeStyle(12, ColText, null);
            _value.fixedHeight = 18f;
            _value.margin = new RectOffset(0, 0, 0, 0);
            _caption = MakeStyle(11, ColDim, null, TextAnchor.MiddleRight);
            _caption.fixedHeight = 18f;
            _caption.margin = new RectOffset(0, 0, 0, 0);
            _score = MakeStyle(19, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _scoreDone = MakeStyle(19, ColGreen, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _badge = MakeStyle(12, ColCyan, null, TextAnchor.MiddleCenter, false, FontStyle.Bold);
            _preview = MakeStyle(11, new Color(0.82f, 0.88f, 0.95f, 1f), null, TextAnchor.UpperLeft, true);
            _slotTitle = MakeStyle(13, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            _slotTitle.fixedHeight = 18f;
            _slotTitle.margin = new RectOffset(0, 0, 0, 0);
            _okText = MakeStyle(12, ColGreen, null);
            _okText.fixedHeight = 18f;
            _okText.margin = new RectOffset(2, 2, 0, 0);
            _warnText = MakeStyle(12, ColGold, null);
            _warnText.fixedHeight = 18f;
            _warnText.margin = new RectOffset(2, 2, 0, 0);
            _bottomText = MakeStyle(13, ColText, null, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(14, 14, 0, 0));
            _bottomError = MakeStyle(13, ColRed, null, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(14, 14, 0, 0));
            _errorWrap = MakeStyle(12, ColRed, null, TextAnchor.UpperLeft, true);
            _errorBox = MakeStyle(11, ColRed, null, TextAnchor.UpperLeft, true, FontStyle.Normal, new RectOffset(2, 2, 1, 1));
            _errorBox.margin = new RectOffset(0, 0, 0, 0);
            _tag = MakeStyle(13, ColOrange, tagTex, TextAnchor.MiddleCenter, false, FontStyle.Bold, new RectOffset(8, 8, 2, 2));
            _tag.alignment = TextAnchor.MiddleCenter;
            _goalLabel = MakeStyle(12, ColText, null, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(0, 0, 0, 0));
            _dockText = MakeStyle(12, ColText, null, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(2, 2, 0, 0));
            _dockTextGold = MakeStyle(12, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(2, 2, 0, 0));

            _wrapBig = MakeStyle(16, ColGold, null, TextAnchor.UpperLeft, true, FontStyle.Bold, new RectOffset(0, 0, 2, 2));
            _wrapBig.margin = new RectOffset(0, 0, 2, 2);
            _wrapText = MakeStyle(13, ColText, null, TextAnchor.UpperLeft, true, FontStyle.Normal, new RectOffset(0, 0, 1, 1));
            _wrapSmall = MakeStyle(12, ColDim, null, TextAnchor.UpperLeft, true, FontStyle.Normal, new RectOffset(0, 0, 1, 1));
            _wrapGold = MakeStyle(12, ColGold, null, TextAnchor.UpperLeft, true, FontStyle.Normal, new RectOffset(0, 0, 1, 1));
            _wrapError = MakeStyle(12, ColRed, null, TextAnchor.UpperLeft, true, FontStyle.Normal, new RectOffset(0, 0, 1, 1));
            _wrapGreen = MakeStyle(12, ColGreen, null, TextAnchor.UpperLeft, true, FontStyle.Normal, new RectOffset(0, 0, 1, 1));
            _chip = MakeStyle(11, ColCyan, null, TextAnchor.MiddleCenter, false, FontStyle.Bold, new RectOffset(4, 4, 0, 0));
            _chipGold = MakeStyle(11, ColGold, null, TextAnchor.MiddleCenter, false, FontStyle.Bold, new RectOffset(4, 4, 0, 0));
            _chipGreen = MakeStyle(11, ColGreen, null, TextAnchor.MiddleCenter, false, FontStyle.Bold, new RectOffset(4, 4, 0, 0));
            _chipRed = MakeStyle(11, ColRed, null, TextAnchor.MiddleCenter, false, FontStyle.Bold, new RectOffset(4, 4, 0, 0));

            _button = MakeButton(new Color(0.09f, 0.2f, 0.32f, 0.95f), new Color(0.14f, 0.3f, 0.46f, 0.98f), new Color(0.06f, 0.14f, 0.24f, 1f), ColText, 13);
            _buttonActive = MakeButton(new Color(0.32f, 0.25f, 0.08f, 0.98f), new Color(0.42f, 0.33f, 0.11f, 1f), new Color(0.28f, 0.21f, 0.06f, 1f), ColGold, 13);
            _smallButton = MakeButton(new Color(0.09f, 0.2f, 0.32f, 0.95f), new Color(0.14f, 0.3f, 0.46f, 0.98f), new Color(0.06f, 0.14f, 0.24f, 1f), ColText, 12);
            _smallActive = MakeButton(new Color(0.32f, 0.25f, 0.08f, 0.98f), new Color(0.42f, 0.33f, 0.11f, 1f), new Color(0.28f, 0.21f, 0.06f, 1f), ColGold, 12);
            _arrow = MakeButton(new Color(0.11f, 0.24f, 0.38f, 0.95f), new Color(0.18f, 0.36f, 0.54f, 1f), new Color(0.07f, 0.16f, 0.27f, 1f), ColText, 12);
            _arrow.fixedHeight = 18f;
            _arrow.margin = new RectOffset(1, 1, 0, 0);
            _stylesReady = true;
        }

        private void OnGUI()
        {
            if (_controller == null || _view == null) return;
            EnsureStyles();
            RefreshMetrics();
            var isRepaint = Event.current != null && Event.current.type == EventType.Repaint;
            if (isRepaint)
            {
                _visiblePointerControls.Clear();
                LeftPanelHitRect = default;
                RightPanelHitRect = default;
            }
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
            DrawTopBar();
            if (_leftExpanded) DrawLeftPanel();
            if (RulesExpanded) DrawRightPanel();
            DrawDock();
            DrawBottomBar();
            DrawAnomalyTag();
            GUI.matrix = old;
            if (isRepaint) PruneControlRects();
        }

        private void DrawTopBar()
        {
            GUI.Box(_topRect, GUIContent.none, _topBar);
            var cur = _controller.Current;
            var chapter = _controller.Chapter;
            var badge = chapter.CompletionBadge;
            GUI.Label(new Rect(14f, 4f, 148f, 48f), "谜向 · 第六席", _title);
            GUI.Label(new Rect(164f, 4f, Mathf.Max(200f, _logicalW - 420f), 22f), $"第 {Mathf.Min(chapter.StageIndex + 1, chapter.StepsTotal)}/{chapter.StepsTotal} 步 · {chapter.Title}", _goalLabel);

            const float segW = 18f;
            const float segH = 9f;
            const float segGap = 3f;
            var barX = 166f;
            var barY = 35f;
            for (var i = 0; i < 6; i++)
            {
                var seatId = "seat.0" + (i + 1);
                var resolved = cur.Goal.SeatStatus.TryGetValue(seatId, out var st) && st.Resolved;
                var legal = resolved && st.Via == "LegalLeave";
                GUI.color = legal ? ColCyan : resolved ? ColGreen : new Color(1f, 1f, 1f, 0.16f);
                GUI.DrawTexture(new Rect(barX + i * (segW + segGap), barY, segW, segH), _whiteTex);
                GUI.color = Color.white;
            }
            var scoreX = barX + 6f * (segW + segGap) + 8f;
            GUI.Label(new Rect(scoreX, 14f, 64f, 32f), cur.Goal.Completion + "/6", chapter.SandboxComplete ? _scoreDone : _score);
            var badgeX = scoreX + 64f;
            var badgeStyle = chapter.StoryEnding ? _chipGreen : chapter.DangerousCompletion ? _chipRed : chapter.SandboxComplete ? _chipGold : _chip;
            GUI.Label(new Rect(badgeX, 19f, 86f, 22f), badge, badgeStyle);
            if (!string.IsNullOrEmpty(cur.World.FocusId))
            {
                GUI.Label(new Rect(badgeX + 92f, 19f, 150f, 22f), "注视：" + HumanizeId(cur.World.FocusId), _chip);
            }
            LastGoalSummary = $"{chapter.Title} · 进度 {cur.Goal.Completion}/6 · {badge}";

            var topArea = new Rect(_logicalW - 232f, 8f, 218f, 40f);
            GUILayout.BeginArea(topArea);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("主视角 (1)", _view.ActiveCameraName == "Hero" ? _buttonActive : _button, GUILayout.Width(100f), GUILayout.Height(30f)))
            {
                PerformSetCamera("Hero");
                UiButtonClicks += 1;
            }
            RememberControl("camera.Hero", topArea);
            if (GUILayout.Button("环视机位 (2)", _view.ActiveCameraName == "Survey" ? _buttonActive : _button, GUILayout.Width(110f), GUILayout.Height(30f)))
            {
                PerformSetCamera("Survey");
                UiButtonClicks += 1;
            }
            RememberControl("camera.Survey", topArea);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawDock()
        {
            GUI.Box(_dockRect, GUIContent.none, _dockBar);
            var inner = new Rect(_dockRect.x + 6f, _dockRect.y + 7f, _dockRect.width - 12f, 30f);
            GUILayout.BeginArea(inner);
            GUILayout.BeginHorizontal();
            var status = ComposeDockStatus(out var highlighted);
            GUILayout.Label(status, highlighted ? _dockTextGold : _dockText, GUILayout.Width(102f), GUILayout.Height(28f));

            if (GUILayout.Button("注视选中 (F)", _button, GUILayout.Width(92f), GUILayout.Height(28f))) { PerformFocusSelected(); UiButtonClicks += 1; }
            RememberControl("focus", _dockRect);
            if (GUILayout.Button("移开视线 (C)", _button, GUILayout.Width(88f), GUILayout.Height(28f))) { PerformClearFocus(); UiButtonClicks += 1; }
            RememberControl("clearFocus", _dockRect);
            GUILayout.Space(3f);
            if (GUILayout.Button("撤销 (Z)", _button, GUILayout.Width(70f), GUILayout.Height(28f))) { PerformUndo(); UiButtonClicks += 1; }
            RememberControl("undo", _dockRect);
            if (GUILayout.Button("重开 (退格)", _button, GUILayout.Width(82f), GUILayout.Height(28f))) { PerformRestart(); UiButtonClicks += 1; }
            RememberControl("restart", _dockRect);
            GUILayout.Space(3f);
            if (GUILayout.Button(StoryExpanded ? "故事 ▴" : "故事", StoryExpanded ? _buttonActive : _button, GUILayout.Width(56f), GUILayout.Height(28f))) { PerformToggleLeftTab("story"); UiButtonClicks += 1; }
            RememberControl("toggle.story", _dockRect);
            var notebookBadge = _controller.FreshDiscoveryIds.Count > 0 || _controller.FreshHintIds.Count > 0 || _controller.NotebookUnread;
            if (GUILayout.Button((notebookBadge ? "手记 ●" : "手记") + (NotebookExpanded ? " ▴" : ""), NotebookExpanded ? _buttonActive : notebookBadge ? _smallActive : _button, GUILayout.Width(68f), GUILayout.Height(28f))) { PerformToggleLeftTab("notebook"); UiButtonClicks += 1; }
            RememberControl("toggle.notebook", _dockRect);
            if (GUILayout.Button(PreviewExpanded ? "预演 ▴" : "预演", PreviewExpanded ? _buttonActive : _button, GUILayout.Width(56f), GUILayout.Height(28f))) { PerformToggleLeftTab("preview"); UiButtonClicks += 1; }
            RememberControl("toggle.preview", _dockRect);
            if (GUILayout.Button(TimelineExpanded ? "时间线 ▴" : "时间线", TimelineExpanded ? _buttonActive : _button, GUILayout.Width(64f), GUILayout.Height(28f))) { PerformToggleLeftTab("timeline"); UiButtonClicks += 1; }
            RememberControl("toggle.timeline", _dockRect);
            GUILayout.Space(3f);
            if (GUILayout.Button(RulesExpanded ? "规则编辑 ▴" : "规则编辑 ▾", RulesExpanded ? _buttonActive : _button, GUILayout.Width(90f), GUILayout.Height(28f)))
            {
                PerformToggleRules();
                UiButtonClicks += 1;
            }
            RememberControl("toggle.rules", _dockRect);
            if (GUILayout.Button(DiagnosticsExpanded ? "诊断 ▴" : "诊断 ▾", DiagnosticsExpanded ? _buttonActive : _button, GUILayout.Width(64f), GUILayout.Height(28f)))
            {
                PerformToggleDiagnostics();
                UiButtonClicks += 1;
            }
            RememberControl("toggle.diagnostics", _dockRect);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        /* ----------------------------- 左侧面板（五页签） ----------------------------- */

        private void DrawLeftPanel()
        {
            GUI.Box(_leftRect, GUIContent.none, _panel);
            var header = _leftTab == "story" ? "故事 · 章节与叙事"
                : _leftTab == "notebook" ? $"桌面手记 · 已发现 {_controller.Discoveries.DiscoveredCount}/{_controller.Discoveries.Total}"
                : _leftTab == "preview" ? "预演 · 无副作用推演"
                : _leftTab == "timeline" ? "时间线 · 回溯与分叉"
                : "观察与诊断";
            GUI.Label(new Rect(_leftRect.x + 10f, _leftRect.y + 6f, _leftRect.width - 78f, 26f), header, _h2);
            var closeRect = new Rect(_leftRect.xMax - 68f, _leftRect.y + 8f, 58f, 22f);
            if (GUI.Button(closeRect, "收起 ▴", _smallButton))
            {
                PerformCloseLeftPanel();
                UiButtonClicks += 1;
            }
            RegisterFixedControl("diagnostics.close", closeRect);

            var tabs = new[] { "story", "notebook", "preview", "timeline", "diagnostics" };
            var tabLabels = new[] { "故事", "手记", "预演", "时间线", "诊断" };
            var gap = 3f;
            var innerX = _leftRect.x + 10f;
            var innerW = _leftRect.width - 20f;
            var btnW = (innerW - gap * (tabs.Length - 1)) / tabs.Length;
            var tabY = _leftRect.y + 34f;
            for (var i = 0; i < tabs.Length; i++)
            {
                var r = new Rect(innerX + i * (btnW + gap), tabY, btnW, 22f);
                if (GUI.Button(r, tabLabels[i], _leftTab == tabs[i] ? _smallActive : _smallButton))
                {
                    PerformSetLeftTab(tabs[i]);
                    UiButtonClicks += 1;
                }
                RegisterFixedControl("tab." + tabs[i], r);
            }

            _leftViewport = new Rect(_leftRect.x + 8f, _leftRect.y + 62f, _leftRect.width - 16f, _leftRect.height - 68f);
            var scrollContentWidth = Mathf.Max(120f, _leftViewport.width - 20f);
            _leftContentWidth = scrollContentWidth;
            // 按当前页签的实测内容高度设置滚动内容区，不再固定 2200f；每帧把滚动位置夹回有效范围，避免拖过头后内容滚出视区发白。
            if (!_leftTabHeights.TryGetValue(_leftTab, out var cachedHeight) || cachedHeight <= 0f) cachedHeight = 2200f;
            var contentHeight = Mathf.Max(_leftViewport.height, cachedHeight);
            _leftScroll.x = 0f;
            _leftScroll.y = Mathf.Clamp(_leftScroll.y, 0f, Mathf.Max(0f, contentHeight - _leftViewport.height));
            _inLeftScroll = true;
            _leftScroll = GUI.BeginScrollView(_leftViewport, _leftScroll, new Rect(0f, 0f, scrollContentWidth + 20f, contentHeight), false, true);
            GUILayout.BeginArea(new Rect(0f, 0f, scrollContentWidth, contentHeight));
            GUILayout.BeginVertical();
            switch (_leftTab)
            {
                case "story": DrawStoryContent(); break;
                case "notebook": DrawNotebookContent(); break;
                case "preview": DrawPreviewContent(); break;
                case "timeline": DrawTimelineContent(); break;
                default: DrawDiagnosticsContent(); break;
            }
            GUILayout.EndVertical();
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                var measured = GUILayoutUtility.GetLastRect();
                if (measured.height > 1f)
                {
                    var actualHeight = Mathf.Max(_leftViewport.height, measured.height + 10f);
                    _leftTabHeights[_leftTab] = actualHeight;
                    _leftContentHeight = actualHeight;
                    _leftMaxScroll = Mathf.Max(0f, actualHeight - _leftViewport.height);
                }
            }
            GUILayout.EndArea();
            GUI.EndScrollView();
            _inLeftScroll = false;
            _leftScroll.x = 0f;
            _leftScroll.y = Mathf.Clamp(_leftScroll.y, 0f, _leftMaxScroll);

            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                LeftPanelHitRect = _leftRect;
            }
        }

        private void WL(string text, GUIStyle style)
        {
            GUILayout.Label(text, style, GUILayout.Width(_leftContentWidth));
        }

        private void DrawTabButton(string tab, string label)
        {
            if (GUILayout.Button(label, _leftTab == tab ? _smallActive : _smallButton, GUILayout.Height(22f)))
            {
                PerformSetLeftTab(tab);
                UiButtonClicks += 1;
            }
            RememberControl("tab." + tab, _leftRect);
        }

        private void DrawStoryContent()
        {
            var ch = _controller.Chapter;
            var cur = _controller.Current;
            WL(ch.Title, _wrapBig);
            WL($"第 {Mathf.Min(ch.StageIndex + 1, ch.StepsTotal)}/{ch.StepsTotal} 步 · {ch.CompletionBadge} · 完成度 {cur.Goal.Completion}/6", _wrapSmall);
            WL("步骤：" + ch.StepsSummary, _wrapSmall);
            GUILayout.Space(3f);
            WL(ch.Narrative, _wrapText);
            GUILayout.Space(3f);
            GUILayout.Label("当前目标", _h2small);
            WL(ch.GoalText, _wrapGold);
            if (ch.Warnings.Length > 0)
            {
                GUILayout.Space(3f);
                foreach (var w in ch.Warnings) WL("注意：" + w, _wrapGold);
            }
            if (ch.StoryEnding || ch.EndingAchieved)
            {
                GUILayout.Space(4f);
                WL(ch.StoryEnding ? "安全结局已达成（当前快照满足全部脱身条件）" : "本分支曾达成安全结局 · 当前可继续实验", ch.StoryEnding ? _wrapBig : _wrapGold);
                foreach (var line in ch.EndingText) WL("◆ " + line, _wrapGreen);
                if (GUILayout.Button("继续探索", _button, GUILayout.Height(26f)))
                {
                    PerformContinueExploring();
                    UiButtonClicks += 1;
                }
                RememberControl("story.continue", _leftRect);
            }

            GUILayout.Space(4f);
            GUILayout.Label("异常证据与证明链", _h2small);
            var ev = _controller.GetEvidence();
            WL(ev == null ? "保留槽：空" : $"保留槽：{HumanizeId(ev.ObjectId)} · {ev.VisiblePhenomenon}（跨回溯保留）", ev == null ? _wrapSmall : _wrapGold);
            WL($"留证 {(ch.EvidenceRetained ? "✓" : "○")} · 并列 {(ch.Tie ? "✓" : "○")} · 跟随 {(ch.Follow ? "✓" : "○")} · 映照 {(ch.Reflection ? "✓" : "○")} · 证明 {(ch.Proof ? "✓" : "○")}", _wrapSmall);
            WL($"灰规 G {(ch.GrayG ? "已启用" : "未启用")} · L {(ch.GrayL ? "已启用" : "未启用")} · N {(ch.GrayN ? "已启用" : "未启用")}", _wrapSmall);
            WL($"操作者：宾客 {(ch.OperatorGuest ? "✓" : "○")} · 已入席 {(ch.OperatorSeated ? "✓" : "○")} · 不存在者 {(ch.OperatorNonexistent ? "✓" : "○")} · 灰规合法离席 {(ch.LegalSafeLeave ? "✓" : "○")}", _wrapSmall);

            GUILayout.Space(4f);
            GUILayout.Label("相位：" + ch.PhaseLabel + $"（黑雾 {ch.Mist}% · 云海 {ch.Cloud}% · 交叠 {ch.Overlap}%）", _h2small);
            foreach (var reason in ch.Reasons) WL("· " + reason, _wrapSmall);

            GUILayout.Space(5f);
            GUILayout.Label("分层提示（点到为止）", _h2small);
            WL("提示一：" + ch.Hints[0], _wrapText);
            if (_storyHintLevel >= 2) WL("提示二：" + ch.Hints[1], _wrapText);
            if (_storyHintLevel >= 3) WL("提示三：" + ch.Hints[2], _wrapText);
            if (_storyHintLevel < 3)
            {
                if (GUILayout.Button("再看一点（提示 " + (_storyHintLevel + 1) + "/3）", _smallButton, GUILayout.Height(24f)))
                {
                    PerformStoryHintNext();
                    UiButtonClicks += 1;
                }
                RememberControl("story.hint", _leftRect);
            }
            GUILayout.Space(6f);
        }

        private void DrawNotebookContent()
        {
            var d = _controller.Discoveries;
            var ch = _controller.Chapter;
            WL($"已发现 {d.DiscoveredCount}/{d.Total} 条路线 · 发现 ≠ 6/6 ≠ 安全脱身", _wrapSmall);
            var sixLabel = d.CurrentSix
                ? (ch.DangerousCompletion ? "当前 6/6（危险完成，非安全脱身）" : "当前 6/6（沙盒完成，非安全脱身）")
                : $"当前完成度 {d.CurrentCompletion}/6";
            var safeLabel = d.SafeEscapeCurrent ? "安全脱身：当前已达成" : d.SafeEscapeAchieved ? "安全脱身：本分支曾达成" : "安全脱身：未达成";
            WL(sixLabel + " · " + safeLabel, _wrapSmall);
            if (!string.IsNullOrEmpty(_controller.NewDiscoveryNotice))
            {
                WL("★ " + _controller.NewDiscoveryNotice, _wrapGold);
            }
            WL("未发现的条目只给轻提示；追加线索随真实探索逐层解锁，任何一层都不直接给出配方。", _wrapSmall);
            GUILayout.Space(3f);
            foreach (var e in d.Entries)
            {
                var fresh = _controller.FreshDiscoveryIds.Contains(e.Id);
                GUILayout.BeginVertical(_slot);
                if (e.Discovered)
                {
                    WL($"◆ {e.Title}" + (fresh ? "　【新发现】" : ""), _wrapGold);
                    WL($"类别：{e.CategoryLabel} · 首次第 {e.FirstRound} 轮 · {(e.ActiveInCurrent ? "当前快照仍可见" : "仅留在这条分支的记录里")}", _wrapSmall);
                    WL("看到了：" + e.Observed, _wrapText);
                    WL("意味着：" + e.Meaning, _wrapSmall);
                }
                else
                {
                    var unlocked = Mathf.Clamp(e.HintsUnlocked, 1, 3);
                    var revealed = Mathf.Clamp(_hintRevealed.TryGetValue(e.Id, out var r) ? r : 0, 0, unlocked - 1);
                    var freshHint = _controller.FreshHintIds.Contains(e.Id) && revealed < unlocked - 1;
                    GUILayout.Label($"◇ ？？？ · 未发现　路线 {e.Id}" + (freshHint ? "　【新线索已解锁】" : ""), _h2small);
                    WL("轻提示：" + e.Hint1, _wrapText);
                    if (revealed >= 1 && e.Hint2 != null) WL("再看一点：" + e.Hint2, _wrapText);
                    if (revealed >= 2 && e.Hint3 != null) WL("再细一点：" + e.Hint3, _wrapText);
                    var allRevealed = revealed >= 2 || (revealed >= unlocked - 1 && unlocked >= 3);
                    if (!allRevealed)
                    {
                        if (GUILayout.Button("再看一点", _smallButton, GUILayout.Height(22f)))
                        {
                            PerformRevealHint(e.Id);
                            UiButtonClicks += 1;
                        }
                        RememberControl("notebook.hint." + e.Id, _leftRect);
                    }
                    if (_hintLockNote.Contains(e.Id) && !allRevealed)
                    {
                        WL("线索还没到：先亲手运行世界，或尝试与它相关的规则；探索越深，再多一点方向。", _wrapSmall);
                    }
                }
                GUILayout.EndVertical();
            }
            GUILayout.Space(6f);
        }

        private void DrawPreviewContent()
        {
            var p = _controller.LastPreview;
            WL("预演与运行共用同一草稿校验与真实模拟器，但不写时间线、不移动当前快照、不改保留槽/灰规/解锁，也不记入手记与线索。", _wrapSmall);
            GUILayout.Space(2f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("预演敲钟", _button, GUILayout.Height(26f)))
            {
                PerformPreview(false);
                UiButtonClicks += 1;
            }
            RememberControl("preview.ring", _leftRect);
            if (GUILayout.Button("预演静默开轮", _button, GUILayout.Height(26f)))
            {
                PerformPreview(true);
                UiButtonClicks += 1;
            }
            RememberControl("preview.silent", _leftRect);
            GUILayout.EndHorizontal();
            GUILayout.Space(3f);
            var cur = _controller.Current;
            WL($"当前真实状态：{cur.SnapshotId} · 第 {cur.Round} 轮 · 完成度 {cur.Goal.Completion}/6", _wrapSmall);
            if (p == null)
            {
                WL("尚未预演。点上面的按钮查看“如果运行会发生什么”，不会改变任何真实状态。", _wrapText);
                return;
            }
            if (p.BaseSnapshotId != cur.SnapshotId || p.BaseResultHash != cur.ResultHash)
            {
                WL("状态已变化：这份预演结果已失效，请重新预演。", _wrapGold);
                return;
            }
            WL(p.SilentOpen ? "方式：静默开轮（不产生输入钟响）" : "方式：敲钟运行", _wrapSmall);
            WL(p.Headline, p.Ok ? _wrapBig : _wrapError);
            if (!p.Ok)
            {
                WL(p.Error, _wrapError);
                WL("时间线、手记与线索没有变化。", _wrapSmall);
                return;
            }
            WL("预演是假设，不是已发生：手记不会记录预演结果。", _wrapGold);
            WL($"若运行后的章节阶段：{p.WouldStageTitle}", _wrapText);
            if (p.WouldBeEnding) WL("若运行：将达成安全结局（6/6，操作者未入席且争议席合法离席）。", _wrapGreen);
            else if (p.WouldBeDangerous) WL("若运行：将达成危险 6/6（操作者被登记入席，不是安全结局）。", _wrapGold);
            else if (p.WouldBeSix) WL("若运行：将达成沙盒 6/6（不是安全脱身）。", _wrapGold);
            if (p.WouldBeEnding || p.WouldBeDangerous || p.WouldBeSix)
            {
                // 预演结果不影响手记；这里只是把“若运行”的后果提前说清。
            }
            GUILayout.Space(2f);
            GUILayout.Label("字段差异（当前 → 预演）", _h2small);
            foreach (var line in p.DiffLines) WL("· " + line, _wrapText);
            GUILayout.Space(6f);
        }

        private static string CommandLabel(string command)
        {
            switch (command)
            {
                case "initial": return "初态";
                case "ring": return "敲钟";
                case "silentOpen": return "静默开轮";
                case "focus": return "注视";
                case "manualLeave": return "手动离席";
                default: return command;
            }
        }

        private void DrawTimelineContent()
        {
            var cur = _controller.Current;
            WL($"当前：{cur.SnapshotId} · 第 {cur.Round} 轮 · 完成度 {cur.Goal.Completion}/6 · {_controller.BranchSummary()}", _wrapGold);
            WL("回溯只移动当前指针、不删除旧分支；从已有子节点的快照继续运行会自动生成新分叉。保留槽跨回溯保留，手记/章节随当前分支历史重算。", _wrapSmall);
            GUILayout.Space(3f);
            var items = _controller.GetTimeline();
            foreach (var item in items)
            {
                var mark = item.Current ? "▶ " : item.OnCurrentBranch ? "● " : "○ ";
                var branch = item.BranchId == "main" ? "主线" : "分叉";
                var label = $"{mark}{item.SnapshotId} · 第 {item.Round} 轮 · {item.Completion}/6 · {CommandLabel(item.Command)} · {branch}";
                if (GUILayout.Button(label, item.Current ? _smallActive : _smallButton, GUILayout.Height(24f)))
                {
                    if (!item.Current) PerformJump(item.SnapshotId);
                    UiButtonClicks += 1;
                }
                RememberControl("timeline." + item.SnapshotId, _leftRect);
            }
            GUILayout.Space(4f);
            WL("说明：同一条时间线快照可被反复回溯与重放；新输入若从已有子节点的快照出发，会保留旧分支并生成“分叉”分支。", _wrapSmall);
            GUILayout.Space(6f);
        }

        private void DrawDiagnosticsContent()
        {
            var cur = _controller.Current;
            var sel = _controller.SelectedId;
            GUILayout.Label(string.IsNullOrEmpty(sel) ? "未选中（点击杯子、席位或钟）" : "已选：" + HumanizeId(sel), _big);
            if (!string.IsNullOrEmpty(sel))
            {
                if (sel.StartsWith("cup.", StringComparison.Ordinal))
                {
                    var desc = PoseMath.DescribeWorldCup(cur.World, cur.Round, sel);
                    GUILayout.Label($"{PoseMath.CupPhaseLabel(desc)} · 杯主 {HumanizeId(desc.OwnerLabel)}", _small);
                    GUILayout.Label(desc.Occupant != null ? $"对应席位 {HumanizeId(desc.SeatId)} · 入席 {HumanizeId(desc.Occupant)}" : $"对应席位 {HumanizeId(desc.SeatId)}", _small);
                }
                else if (sel == "bell.01")
                {
                    GUILayout.Label("玻璃钟 · 点击钟体或按空格敲钟提交四槽", _small);
                }
                else if (sel.StartsWith("seat.", StringComparison.Ordinal))
                {
                    GUILayout.Label("席位 · 选中后按“注视选中 (F)”提交真实注视输入（例如注视空席）", _small);
                }
            }
            var focus = cur.World.FocusId;
            GUILayout.Label(focus == null ? "当前注视：无" : $"当前注视：{HumanizeId(focus)}", focus == null ? _small : _okText);

            GUILayout.Space(3f);
            GUILayout.Label("异常证据（保留槽）", _h2small);
            var ev = _controller.GetEvidence();
            GUILayout.Label(ev == null ? "保留槽：空" : $"保留槽：{HumanizeId(ev.ObjectId)} · {ev.VisiblePhenomenon}（来源 {HumanizeId(ev.SourceSnapshotId)}）",
                ev == null ? _small : _warnText);
            var ownerless = _controller.RetainableOwnerlessCups();
            GUILayout.Label(ownerless.Count == 0 ? "当前没有无主杯。" : "当前无主杯：" + string.Join("、", ownerless.Select(HumanizeId)), _small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("保留第六杯异常 (R)", _button, GUILayout.Height(26f))) { PerformRetainAnomaly(); UiButtonClicks += 1; }
            RememberControl("retain", _leftRect);
            if (GUILayout.Button("清空保留槽 (Del)", _button, GUILayout.Height(26f))) { PerformClearEvidence(); UiButtonClicks += 1; }
            RememberControl("clearEvidence", _leftRect);
            GUILayout.EndHorizontal();
            if (ev != null)
            {
                if (GUILayout.Button("替换为当前第六杯异常", _smallButton, GUILayout.Height(24f))) { PerformRetainAnomalyReplace(); UiButtonClicks += 1; }
                RememberControl("replaceEvidence", _leftRect);
            }
            foreach (var extraCup in ownerless.Where(id => id != "cup.06"))
            {
                if (GUILayout.Button($"保留 {HumanizeId(extraCup)} 为证据（无主）", _smallButton, GUILayout.Height(24f))) { PerformRetainCup(extraCup, ev != null); UiButtonClicks += 1; }
                RememberControl("retainCup." + extraCup, _leftRect);
            }

            GUILayout.Space(4f);
            GUILayout.Label("实验开关与只读灰规", _h2small);
            if (GUILayout.Button((_controller.GrayLNActive ? "✓ " : "□ ") + "裁定开放：灰规 L/N（激活后不可关闭）", _controller.GrayLNActive ? _smallActive : _smallButton, GUILayout.Height(25f)))
            {
                PerformToggleGrayLN();
                UiButtonClicks += 1;
            }
            RememberControl("toggle.grayLN", _leftRect);
            if (GUILayout.Button((_controller.NonexistentUnlocked ? "✓ " : "□ ") + "实验解锁：不存在者", _controller.NonexistentUnlocked ? _smallActive : _smallButton, GUILayout.Height(25f)))
            {
                PerformToggleNonexistentUnlock();
                UiButtonClicks += 1;
            }
            RememberControl("toggle.nonexistent", _leftRect);
            GUILayout.Label($"灰规（只读）：G {(cur.ActiveGrayRules.Contains("gray.G") ? "已启用" : "未启用")} · L {(cur.ActiveGrayRules.Contains("gray.L") ? "已启用" : "未启用")} · N {(cur.ActiveGrayRules.Contains("gray.N") ? "已启用" : "未启用")}", _small);
            GUILayout.Label("G：证明成立后回合开始登记证明主人为宾客；L：已入席的不存在者合法离席；N：合法离席者成为不存在者。", _tiny);

            GUILayout.Space(4f);
            GUILayout.Label("六杯选取（点击选中，再注视）", _h2small);
            for (var i = 0; i < PoseMath.CupIds.Length; i++)
            {
                var cupId = PoseMath.CupIds[i];
                var desc = PoseMath.DescribeWorldCup(cur.World, cur.Round, cupId);
                var text = $"第 {i + 1} 杯 · {PoseMath.CupPhaseLabel(desc)}" + (desc.Owner != null ? $" · {HumanizeId(desc.OwnerLabel)}" : "");
                if (GUILayout.Button(text, sel == cupId ? _buttonActive : _button, GUILayout.Height(25f))) { PerformSelect(cupId); UiButtonClicks += 1; }
                RememberControl("cup." + cupId.Substring(4), _leftRect);
            }

            GUILayout.Space(4f);
            GUILayout.Label("席位进度与注视目标（六席全部举杯即完成；点席位选中后可注视）", _h2small);
            for (var i = 1; i <= 6; i++)
            {
                var seatId = "seat.0" + i;
                cur.Goal.SeatStatus.TryGetValue(seatId, out var st);
                var occupant = cur.World.Relations.SeatedAt.Where(kv => kv.Value == seatId).Select(kv => kv.Key).FirstOrDefault();
                var statusText = st == null ? "尚未达成" : GameController.SeatStatusLabel(st);
                var text = st != null && st.Resolved
                    ? $"✓ 第 {i} 席 · {statusText}" + (occupant != null ? $"（{HumanizeId(occupant)}）" : "")
                    : $"○ 第 {i} 席 · {statusText}" + (occupant != null ? $"（{HumanizeId(occupant)}）" : "");
                if (GUILayout.Button(text, sel == seatId ? _buttonActive : _smallButton, GUILayout.Height(24f))) { PerformSelect(seatId); UiButtonClicks += 1; }
                RememberControl(seatId, _leftRect);
            }

            GUILayout.Space(3f);
            GUILayout.Label("最近动态", _h2small);
            var logs = _controller.EventLog;
            if (logs.Count == 0)
            {
                GUILayout.Label("暂无记录。", _small);
            }
            else
            {
                var start = Math.Max(0, logs.Count - 4);
                for (var i = logs.Count - 1; i >= start; i--) GUILayout.Label(CleanDisplayText(logs[i]), _log);
            }
            GUILayout.Space(6f);
        }

        /* ----------------------------- 右侧规则面板 ----------------------------- */

        private void DrawRightPanel()
        {
            GUILayout.BeginArea(_rightRect);
            GUILayout.BeginVertical(_panel);
            GUILayout.BeginHorizontal();
            GUILayout.Label("规则四槽 · 结构化组合", _h2, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("收起 ▴", _smallButton, GUILayout.Width(56f)))
            {
                PerformSetRulesExpanded(false);
                UiButtonClicks += 1;
            }
            RememberControl("rules.close", _rightRect);
            GUILayout.EndHorizontal();
            GUILayout.Label("点 ◀ ▶ 换词块；改了草稿不会自动运行，点玻璃钟/空格生效。", _tiny);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("静默开轮", _smallButton, GUILayout.Width(76f), GUILayout.Height(21f)))
            {
                PerformSubmitSilent();
                UiButtonClicks += 1;
            }
            RememberControl("rules.silentOpen", _rightRect);
            GUILayout.Label("不产生输入钟响，只触发回合开始与规则连锁", _tiny, GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();
            // 固定高度的错误提示区：无论是否报错都占同样高度，避免错误出现/消失导致下方四槽按钮整体位移误点。
            var errorRect = GUILayoutUtility.GetRect(0f, RightErrorAreaHeight, GUILayout.ExpandWidth(true));
            if (!string.IsNullOrEmpty(_controller.LastError))
            {
                GUI.Label(errorRect, "[!] " + CleanDisplayText(_controller.LastError), _errorBox);
            }
            for (var i = 0; i < RuleCatalog.SlotCount; i++) DrawSlotCard(i);
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
            {
                var measured = ToLogicalPanelRect(GUILayoutUtility.GetLastRect(), _rightRect);
                RightPanelOverflowed = measured.height > _rightRect.height + 1f;
                measured.height = Mathf.Min(measured.height, _rightRect.height);
                measured.width = Mathf.Min(measured.width, _rightRect.width);
                RightPanelHitRect = measured;
            }
            GUILayout.EndArea();
        }

        private void DrawSlotCard(int slotIndex)
        {
            var draft = _controller.Slots[slotIndex];
            GUILayout.BeginVertical(_slot);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"槽 {slotIndex + 1}", _slotTitle, GUILayout.Width(42f));
            if (draft == null)
            {
                GUILayout.Label("空槽（不生效）", _small, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("添加规则", _smallButton, GUILayout.Width(76f), GUILayout.Height(18f)))
                {
                    PerformAddBaselineSlot(slotIndex);
                    UiButtonClicks += 1;
                }
                RememberControl($"slot{slotIndex + 1}.add", _rightRect);
            }
            else
            {
                var dirty = _controller.IsDraftDirty(slotIndex);
                GUILayout.Label(dirty ? "草稿已改 · 运行后生效" : "与当前生效规则一致", dirty ? _warnText : _okText, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("清空", _smallButton, GUILayout.Width(48f), GUILayout.Height(18f)))
                {
                    PerformClearSlot(slotIndex);
                    UiButtonClicks += 1;
                }
                RememberControl($"slot{slotIndex + 1}.clear", _rightRect);
            }
            GUILayout.EndHorizontal();
            if (draft != null)
            {
                DrawFieldRow(slotIndex, "主体", SlotField.Subject);
                DrawFieldRow(slotIndex, "触发", SlotField.Trigger);
                DrawFieldRow(slotIndex, "条件1", SlotField.Cond1);
                DrawFieldRow(slotIndex, "条件2", SlotField.Cond2);
                DrawFieldRow(slotIndex, "例外", SlotField.Exception);
                DrawFieldRow(slotIndex, "动作", SlotField.Action);
            }
            GUILayout.EndVertical();
        }

        private void DrawFieldRow(int slotIndex, string caption, SlotField field)
        {
            var draft = _controller.Slots[slotIndex];
            if (draft == null) return;
            var options = RuleCatalog.OptionsFor(field);
            var current = RuleCatalog.GetField(draft, field);
            GUILayout.BeginHorizontal();
            GUILayout.Label(caption, _caption, GUILayout.Width(38f));
            if (GUILayout.Button("◀", _arrow, GUILayout.Width(24f), GUILayout.Height(18f)))
            {
                PerformCycleSlotField(slotIndex, field, -1);
                UiFieldClicks += 1;
            }
            RememberControl($"slot{slotIndex + 1}.{field}.left", _rightRect);
            GUILayout.Label(options[current].Label, _value, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("▶", _arrow, GUILayout.Width(24f), GUILayout.Height(18f)))
            {
                PerformCycleSlotField(slotIndex, field, 1);
                UiFieldClicks += 1;
            }
            RememberControl($"slot{slotIndex + 1}.{field}.right", _rightRect);
            GUILayout.EndHorizontal();
        }

        private void DrawBottomBar()
        {
            GUI.Box(_bottomRect, GUIContent.none, _bottomBar);
            var hasError = !string.IsNullOrEmpty(_controller.LastError);
            var text = ComposeHintText();
            LastHintText = text;
            GUI.Label(new Rect(_bottomRect.x, _bottomRect.y, _bottomRect.width, _bottomRect.height), text, hasError ? _bottomError : _bottomText);
        }

        private void DrawAnomalyTag()
        {
            if (!_view.TryGetAnomalyTagScreenPosition(out var sp)) return;
            var lx = sp.x / Screen.width * _logicalW;
            var ly = (1f - sp.y / Screen.height) * _logicalH;
            var rect = new Rect(lx - 122f, Mathf.Clamp(ly - 28f, 62f, _logicalH - 122f), 244f, 26f);
            GUI.Box(rect, "第六杯 · 悬空异常（无主）", _tag);
        }

        private static bool KeyPressed(KeyCode legacyKey, Key inputSystemKey)
        {
            var keyboard = Keyboard.current;
            if (keyboard != null) return keyboard[inputSystemKey].wasPressedThisFrame;
            return Input.GetKeyDown(legacyKey);
        }

        private static bool IsLeftPanelKey(string key)
        {
            return key == "diagnostics.close" || key == "retain" || key == "clearEvidence" || key == "replaceEvidence"
                || key == "toggle.grayLN" || key == "toggle.nonexistent" || key == "story.continue" || key == "story.hint"
                || key.StartsWith("tab.", StringComparison.Ordinal) || key.StartsWith("cup.", StringComparison.Ordinal)
                || key.StartsWith("seat.", StringComparison.Ordinal) || key.StartsWith("notebook.", StringComparison.Ordinal)
                || key.StartsWith("preview.", StringComparison.Ordinal) || key.StartsWith("timeline.", StringComparison.Ordinal)
                || key.StartsWith("retainCup.", StringComparison.Ordinal);
        }

        private bool KeyAllowedAt(string key, Vector2 logical)
        {
            if (key.StartsWith("slot", StringComparison.Ordinal) || key.StartsWith("rules.", StringComparison.Ordinal))
                return RightPanelHitRect.Contains(logical);
            if (IsLeftPanelKey(key))
            {
                if (!LeftPanelHitRect.Contains(logical)) return false;
                if (key == "diagnostics.close" || key.StartsWith("tab.", StringComparison.Ordinal)) return true;
                return _leftViewport.Contains(logical);
            }
            return true;
        }

        private bool TryInvokePointerControl(Vector2 screenPos)
        {
            if (_scale <= 0f) RefreshMetrics();
            var h = _lastScreenHeight > 0f ? _lastScreenHeight : Screen.height;
            var logical = new Vector2(screenPos.x / _scale, (h - screenPos.y) / _scale);
            string bestKey = null;
            var bestArea = float.MaxValue;
            for (var i = 0; i < _visiblePointerControls.Count; i++)
            {
                var key = _visiblePointerControls[i];
                if (!ControlRects.TryGetValue(key, out var r) || !r.Contains(logical)) continue;
                if (!KeyAllowedAt(key, logical)) continue;
                var area = r.width * r.height;
                if (area < bestArea) { bestArea = area; bestKey = key; }
            }
            if (bestKey == null) return false;
            return TryInvokeControlKey(bestKey);
        }

        private bool TryInvokeControlKey(string key)
        {
            if (key == "camera.Hero") { PerformSetCamera("Hero"); UiButtonClicks += 1; return true; }
            if (key == "camera.Survey") { PerformSetCamera("Survey"); UiButtonClicks += 1; return true; }
            if (key == "focus") { PerformFocusSelected(); UiButtonClicks += 1; return true; }
            if (key == "clearFocus") { PerformClearFocus(); UiButtonClicks += 1; return true; }
            if (key == "retain") { PerformRetainAnomaly(); UiButtonClicks += 1; return true; }
            if (key == "replaceEvidence") { PerformRetainAnomalyReplace(); UiButtonClicks += 1; return true; }
            if (key.StartsWith("retainCup.", StringComparison.Ordinal)) { PerformRetainCup(key.Substring("retainCup.".Length), _controller.GetEvidence() != null); UiButtonClicks += 1; return true; }
            if (key == "clearEvidence") { PerformClearEvidence(); UiButtonClicks += 1; return true; }
            if (key == "undo") { PerformUndo(); UiButtonClicks += 1; return true; }
            if (key == "restart") { PerformRestart(); UiButtonClicks += 1; return true; }
            if (key == "toggle.rules") { PerformToggleRules(); UiButtonClicks += 1; return true; }
            if (key == "toggle.diagnostics") { PerformToggleDiagnostics(); UiButtonClicks += 1; return true; }
            if (key == "toggle.story") { PerformToggleLeftTab("story"); UiButtonClicks += 1; return true; }
            if (key == "toggle.notebook") { PerformToggleLeftTab("notebook"); UiButtonClicks += 1; return true; }
            if (key == "toggle.preview") { PerformToggleLeftTab("preview"); UiButtonClicks += 1; return true; }
            if (key == "toggle.timeline") { PerformToggleLeftTab("timeline"); UiButtonClicks += 1; return true; }
            if (key == "rules.close") { PerformSetRulesExpanded(false); UiButtonClicks += 1; return true; }
            if (key == "diagnostics.close") { PerformCloseLeftPanel(); UiButtonClicks += 1; return true; }
            if (key == "toggle.grayLN") { PerformToggleGrayLN(); UiButtonClicks += 1; return true; }
            if (key == "toggle.nonexistent") { PerformToggleNonexistentUnlock(); UiButtonClicks += 1; return true; }
            if (key == "story.continue") { PerformContinueExploring(); UiButtonClicks += 1; return true; }
            if (key == "story.hint") { PerformStoryHintNext(); UiButtonClicks += 1; return true; }
            if (key == "rules.silentOpen") { PerformSubmitSilent(); UiButtonClicks += 1; return true; }
            if (key == "preview.ring") { PerformPreview(false); UiButtonClicks += 1; return true; }
            if (key == "preview.silent") { PerformPreview(true); UiButtonClicks += 1; return true; }
            if (key.StartsWith("tab.", StringComparison.Ordinal)) { PerformSetLeftTab(key.Substring(4)); UiButtonClicks += 1; return true; }
            if (key.StartsWith("notebook.hint.", StringComparison.Ordinal)) { PerformRevealHint(key.Substring("notebook.hint.".Length)); UiButtonClicks += 1; return true; }
            if (key.StartsWith("timeline.", StringComparison.Ordinal)) { PerformJump(key.Substring("timeline.".Length)); UiButtonClicks += 1; return true; }
            if (key.StartsWith("cup.", StringComparison.Ordinal) || key.StartsWith("seat.", StringComparison.Ordinal))
            {
                PerformSelect(key);
                UiButtonClicks += 1;
                return true;
            }
            if (key.StartsWith("slot", StringComparison.Ordinal))
            {
                var dot = key.IndexOf('.');
                if (dot <= 4 || !int.TryParse(key.Substring(4, dot - 4), out var slotNo)) return false;
                if (slotNo < 1 || slotNo > RuleCatalog.SlotCount) return false;
                var slotIndex = slotNo - 1;
                var rest = key.Substring(dot + 1);
                if (rest == "add") { PerformAddBaselineSlot(slotIndex); UiButtonClicks += 1; return true; }
                if (rest == "clear") { PerformClearSlot(slotIndex); UiButtonClicks += 1; return true; }
                var parts = rest.Split('.');
                if (parts.Length == 2 && (parts[1] == "left" || parts[1] == "right") && Enum.TryParse<SlotField>(parts[0], true, out var field))
                {
                    PerformCycleSlotField(slotIndex, field, parts[1] == "left" ? -1 : 1);
                    UiFieldClicks += 1;
                    return true;
                }
            }
            return false;
        }

        private void Update()
        {
            if (_controller == null || _view == null) return;
            SyncStoryUi();
            if (!InputEnabled) return;
            if (KeyPressed(KeyCode.Alpha1, Key.Digit1)) { PerformSetCamera("Hero"); LastUiAction = "key:Hero"; }
            if (KeyPressed(KeyCode.Alpha2, Key.Digit2)) { PerformSetCamera("Survey"); LastUiAction = "key:Survey"; }
            if (KeyPressed(KeyCode.F, Key.F)) { PerformFocusSelected(); LastUiAction = "key:focus"; }
            if (KeyPressed(KeyCode.C, Key.C)) { PerformClearFocus(); LastUiAction = "key:clearFocus"; }
            if (KeyPressed(KeyCode.Z, Key.Z)) { PerformUndo(); LastUiAction = "key:undo"; }
            if (KeyPressed(KeyCode.Backspace, Key.Backspace)) { PerformRestart(); LastUiAction = "key:restart"; }
            if (KeyPressed(KeyCode.Space, Key.Space)) { HandleRingRequest(); LastUiAction = "key:ring"; }
            if (KeyPressed(KeyCode.R, Key.R)) { PerformRetainAnomaly(); LastUiAction = "key:retain"; }
            if (KeyPressed(KeyCode.Delete, Key.Delete)) { PerformClearEvidence(); LastUiAction = "key:clearEvidence"; }

            if (Input.GetMouseButtonDown(0))
            {
                var mp = Input.mousePosition;
                ProcessCanvasPointer(new Vector2(mp.x, mp.y));
            }
            else
            {
                var mouse = Mouse.current;
                if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                {
                    var pointerPos = mouse.position.ReadValue();
                    if (IsPointerOverUi(pointerPos)) TryInvokePointerControl(pointerPos);
                    else ProcessCanvasPointer(pointerPos);
                }
            }
        }

        /// <summary>把一次真实拾取结果落到玩法流程：命中玻璃钟=走敲钟提交；命中杯子=选中；其它=被遮挡提示。</summary>
        public void HandlePick(PickResult res)
        {
            LastHandledPick = res;
            if (res == null) return;
            if (res.Status != "pick" || res.Target == null)
            {
                LastPickNotice = res.Status == "blocked" && res.Blocker != null
                    ? $"被{res.Blocker.Label}遮挡，未命中可交互对象。"
                    : "未命中可交互对象。";
                _controller.Notice(LastPickNotice);
                return;
            }
            if (res.Action == "ring")
            {
                _controller.SetSelected("bell.01");
                LastPickNotice = res.Cycle ? "命中切换：玻璃钟 · 提交四槽并敲钟" : "命中玻璃钟 · 提交四槽并敲钟";
                HandleRingRequest();
                return;
            }
            _controller.SetSelected(res.Target.EngineId);
            LastPickNotice = res.Total > 1
                ? $"同一射线命中 {res.Total} 个可交互对象，当前 {res.Index + 1}/{res.Total}：{HumanizeId(res.Target.EngineId)}（再次点击可切换）"
                : $"已选 {HumanizeId(res.Target.EngineId)} · 按“注视选中 (F)”提交注视";
            _controller.Notice(LastPickNotice);
        }

        /// <summary>玻璃钟点击节流 + 真实敲钟提交（与点击钟体/空格共用）。</summary>
        public bool HandleRingRequest()
        {
            var gate = _gate.Begin(Time.unscaledTimeAsDouble * 1000.0);
            if (!gate.Accept)
            {
                RingClickRejected += 1;
                _controller.Notice(gate.Reason == "in-flight"
                    ? "上一次敲钟请求仍在处理中，已忽略重复点击。"
                    : "双击已合并：快速连点玻璃钟只开一轮；稍后再点可继续敲钟。");
                return false;
            }
            _controller.SetSelected("bell.01");
            var ok = _controller.SubmitRing();
            _gate.Finish(ok, Time.unscaledTimeAsDouble * 1000.0, gate.Token);
            if (ok) RingClickAccepted += 1;
            SyncStoryUi();
            return ok;
        }
    }
}

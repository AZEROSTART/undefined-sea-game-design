using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Mixiang.Rules;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MixiangUnity
{
    /// <summary>
    /// IMGUI 功能界面与输入层：四槽结构化编辑器、选中/注视/保留异常、撤销/重开、机位切换、计分与事件日志。
    /// 所有按钮只调用 GameController 的同一组公开方法；3D 画布点击走 WorldView.PickAtScreen 的真实射线拾取路径。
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
        /// <summary>最近一次 OnGUI Repaint 测得的可见面板矩形（逻辑坐标，随内容/槽位数量/窗口尺寸变化）。</summary>
        public Rect LeftPanelHitRect { get; private set; }
        public Rect RightPanelHitRect { get; private set; }
        public Rect TopBarHitRect => _topRect;
        public Rect BottomBarHitRect => _bottomRect;
        public bool LastCanvasPointerBlockedByUi { get; private set; }
        public int CanvasPointerCount { get; private set; }
        public int UiActionCount { get; private set; }
        /// <summary>最近一次 Repaint 记录的可见控件矩形（逻辑坐标），供真实系统级输入回归脚本定位按钮中心。</summary>
        public readonly Dictionary<string, Rect> ControlRects = new Dictionary<string, Rect>(StringComparer.Ordinal);
        // 仅记录当前 Repaint 仍然可见的控件键，避免 ControlRects 中已隐藏控件的旧矩形被 Input System 指针误命中。
        private readonly List<string> _visiblePointerControls = new List<string>();
        private float _lastScreenHeight = 900f;

        private Font _font;
        private bool _stylesReady;
        private Texture2D _white;
        private GUIStyle _panel, _slot, _topBar, _bottomBar, _bottomText, _bottomError, _title, _h2, _h2small, _label, _small,
            _tiny, _big, _value, _caption, _button, _buttonActive, _smallButton, _arrow, _score, _scoreDone, _badge,
            _tag, _preview, _log, _okText, _warnText, _errorWrap, _slotTitle;

        private float _scale = 1f;
        private float _logicalW = 1500f;
        private float _logicalH = 900f;
        private Rect _leftRect, _rightRect, _topRect, _bottomRect;

        private static readonly Color ColText = new Color(0.902f, 0.945f, 1f, 1f);
        private static readonly Color ColDim = new Color(0.62f, 0.72f, 0.82f, 1f);
        private static readonly Color ColGold = new Color(1f, 0.82f, 0.4f, 1f);
        private static readonly Color ColCyan = new Color(0.435f, 0.91f, 0.824f, 1f);
        private static readonly Color ColOrange = new Color(1f, 0.65f, 0.302f, 1f);
        private static readonly Color ColGreen = new Color(0.58f, 0.9f, 0.62f, 1f);
        private static readonly Color ColRed = new Color(1f, 0.56f, 0.5f, 1f);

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
            // 左栏按窄窗略收窄；右栏按窗口宽度响应式收窄（上限 420），使 16:10 及以上窗口在四槽填满时也不会盖住 Hero 右前杯/ Survey 右杯。
            var leftWidth = Mathf.Clamp(_logicalW * 0.24f, 276f, 304f);
            var rightWidth = Mathf.Clamp(_logicalW * 0.28f, 360f, 420f);
            _leftRect = new Rect(12f, 62f, leftWidth, _logicalH - 100f);
            _rightRect = new Rect(_logicalW - rightWidth - 12f, 62f, rightWidth, _logicalH - 100f);
            _topRect = new Rect(0f, 0f, _logicalW, 52f);
            _bottomRect = new Rect(0f, _logicalH - 34f, _logicalW, 34f);
            if (LeftPanelHitRect.width <= 0f) LeftPanelHitRect = new Rect(_leftRect.x, _leftRect.y, 0f, 0f);
            if (RightPanelHitRect.width <= 0f) RightPanelHitRect = new Rect(_rightRect.x, _rightRect.y, 0f, 0f);
        }

        /// <summary>把 BeginArea 内 GUILayout 测得的矩形统一换算为逻辑屏幕坐标（兼容返回区域局部/绝对坐标两种实现）。</summary>
        private static Rect ToLogicalPanelRect(Rect measured, Rect area)
        {
            if (measured.x < area.x - 1f || measured.y < area.y - 1f)
                return new Rect(area.x + measured.x, area.y + measured.y, measured.width, measured.height);
            return measured;
        }

        /// <summary>仅当指针落在实际绘制的可见面板/顶栏/底栏内才视为 UI 命中；面板下方的透明区域放行给 3D 画布。</summary>
        public bool IsPointerOverUi(Vector2 screenPos)
        {
            if (_scale <= 0f) RefreshMetrics();
            var lx = screenPos.x / _scale;
            var ly = (Screen.height - screenPos.y) / _scale;
            var p = new Vector2(lx, ly);
            return _topRect.Contains(p) || _bottomRect.Contains(p) || LeftPanelHitRect.Contains(p) || RightPanelHitRect.Contains(p);
        }

        /* ----------------------------- 真实输入/自动巡检共用的动作入口 ----------------------------- */
        // 按钮、键盘与自动巡检都只调用下面这些方法，避免巡检绕开 IsPointerOverUi 或复制另一套状态变更逻辑。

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
        }

        public void PerformClearFocus()
        {
            _controller.ClearFocus();
            UiActionCount += 1;
            LastUiAction = "clearFocus";
        }

        public void PerformRetainAnomaly()
        {
            _controller.RetainSixthCupAnomaly();
            UiActionCount += 1;
            LastUiAction = "retain";
        }

        public void PerformClearEvidence()
        {
            _controller.ClearEvidence();
            UiActionCount += 1;
            LastUiAction = "clearEvidence";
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
        }

        public void PerformRestart()
        {
            _controller.Restart();
            UiActionCount += 1;
            LastUiAction = "restart";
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

        /// <summary>
        /// 画布左键点击的唯一入口（真实鼠标与自动巡检共用）：
        /// 1) 先经过 IsPointerOverUi 的可见面板命中区；2) 命中面板/控件区则拦截（由 IMGUI 处理控件）；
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
            ControlRects[key] = ToLogicalPanelRect(GUILayoutUtility.GetLastRect(), area);
            if (!_visiblePointerControls.Contains(key)) _visiblePointerControls.Add(key);
        }

        /// <summary>供 Editor 控制探针读取当前 Repaint 可见控件键（与 ControlRects 同步）。</summary>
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

        private GUIStyle MakeButton(Color normal, Color hover, Color active, Color text, int fontSize = 14, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var n = SolidTexture(normal);
            var h = SolidTexture(hover);
            var a = SolidTexture(active);
            var s = new GUIStyle
            {
                font = _font,
                fontSize = fontSize,
                alignment = anchor,
                wordWrap = false,
                clipping = TextClipping.Clip,
                richText = false,
                border = new RectOffset(2, 2, 2, 2),
                margin = new RectOffset(2, 2, 2, 2),
                padding = new RectOffset(6, 6, 3, 3),
                normal = { background = n, textColor = text },
                hover = { background = h, textColor = text },
                active = { background = a, textColor = text },
                focused = { background = n, textColor = text },
                onNormal = { background = a, textColor = text },
                onHover = { background = a, textColor = text },
                onActive = { background = a, textColor = text },
            };
            return s;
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

            var panelTex = SolidTexture(new Color(0.024f, 0.067f, 0.122f, 0.88f));
            var slotTex = SolidTexture(new Color(0.055f, 0.118f, 0.19f, 0.92f));
            var topTex = SolidTexture(new Color(0.024f, 0.067f, 0.122f, 0.93f));
            var bottomTex = SolidTexture(new Color(0.02f, 0.05f, 0.09f, 0.94f));
            var tagTex = SolidTexture(new Color(0.32f, 0.16f, 0.03f, 0.94f));

            _panel = MakeStyle(14, ColText, panelTex, TextAnchor.UpperLeft, false, FontStyle.Normal, new RectOffset(12, 12, 10, 10));
            _panel.padding = new RectOffset(12, 12, 10, 10);
            _slot = MakeStyle(13, ColText, slotTex, TextAnchor.UpperLeft, false, FontStyle.Normal, new RectOffset(8, 8, 6, 6));
            _topBar = MakeStyle(14, ColText, topTex, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(0, 0, 0, 0));
            _bottomBar = MakeStyle(13, ColText, bottomTex, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(14, 14, 0, 0));
            _title = MakeStyle(22, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _h2 = MakeStyle(16, ColText, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _h2small = MakeStyle(13, ColCyan, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _label = MakeStyle(14, ColText, null);
            _small = MakeStyle(12, ColDim, null, TextAnchor.MiddleLeft, true);
            _tiny = MakeStyle(11, ColDim, null, TextAnchor.UpperLeft, true);
            _log = MakeStyle(11, new Color(0.78f, 0.85f, 0.92f, 1f), null, TextAnchor.UpperLeft, true);
            _big = MakeStyle(18, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            _value = MakeStyle(13, ColText, null);
            _caption = MakeStyle(12, ColDim, null, TextAnchor.MiddleRight);
            _score = MakeStyle(20, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _scoreDone = MakeStyle(20, ColGreen, null, TextAnchor.MiddleLeft, false, FontStyle.Bold, new RectOffset(0, 0, 0, 0));
            _badge = MakeStyle(12, ColCyan, null, TextAnchor.MiddleCenter, false, FontStyle.Bold);
            _preview = MakeStyle(11, new Color(0.82f, 0.88f, 0.95f, 1f), null, TextAnchor.UpperLeft, true);
            _slotTitle = MakeStyle(15, ColGold, null, TextAnchor.MiddleLeft, false, FontStyle.Bold);
            _okText = MakeStyle(12, ColGreen, null);
            _warnText = MakeStyle(12, ColGold, null);
            _bottomText = MakeStyle(13, ColText, null, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(14, 14, 0, 0));
            _bottomError = MakeStyle(13, ColRed, null, TextAnchor.MiddleLeft, false, FontStyle.Normal, new RectOffset(14, 14, 0, 0));
            _errorWrap = MakeStyle(12, ColRed, null, TextAnchor.UpperLeft, true);
            _tag = MakeStyle(13, ColOrange, tagTex, TextAnchor.MiddleCenter, false, FontStyle.Bold, new RectOffset(8, 8, 2, 2));
            _tag.alignment = TextAnchor.MiddleCenter;

            _button = MakeButton(new Color(0.09f, 0.2f, 0.32f, 0.95f), new Color(0.14f, 0.3f, 0.46f, 0.98f), new Color(0.06f, 0.14f, 0.24f, 1f), ColText);
            _buttonActive = MakeButton(new Color(0.32f, 0.25f, 0.08f, 0.98f), new Color(0.42f, 0.33f, 0.11f, 1f), new Color(0.28f, 0.21f, 0.06f, 1f), ColGold);
            _smallButton = MakeButton(new Color(0.09f, 0.2f, 0.32f, 0.95f), new Color(0.14f, 0.3f, 0.46f, 0.98f), new Color(0.06f, 0.14f, 0.24f, 1f), ColText, 12);
            _arrow = MakeButton(new Color(0.11f, 0.24f, 0.38f, 0.95f), new Color(0.18f, 0.36f, 0.54f, 1f), new Color(0.07f, 0.16f, 0.27f, 1f), ColText, 12);
            _stylesReady = true;
        }

        private void OnGUI()
        {
            if (_controller == null || _view == null) return;
            EnsureStyles();
            RefreshMetrics();
            var isRepaint = Event.current != null && Event.current.type == EventType.Repaint;
            if (isRepaint) _visiblePointerControls.Clear();
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
            DrawTopBar();
            DrawLeftPanel();
            DrawRightPanel();
            DrawBottomBar();
            DrawAnomalyTag();
            GUI.matrix = old;
        }

        private void DrawTopBar()
        {
            GUI.Box(_topRect, GUIContent.none, _topBar);
            GUILayout.BeginArea(new Rect(14f, 5f, _logicalW - 28f, 42f));
            GUILayout.BeginHorizontal();
            GUILayout.Label("谜向 · 第六席", _title, GUILayout.Width(188f));
            var cur = _controller.Current;
            GUILayout.Label($"完成度 {cur.Goal.Completion}/6", cur.Goal.Completion >= 6 ? _scoreDone : _score, GUILayout.Width(146f));
            GUILayout.Label($"第 {cur.Round} 轮 · {cur.SnapshotId} · {cur.BranchId}", _small, GUILayout.Width(230f));
            var hashShort = cur.ResultHash.Length > 12 ? cur.ResultHash.Substring(0, 12) + "…" : cur.ResultHash;
            GUILayout.Label("结果哈希 " + hashShort, _small, GUILayout.ExpandWidth(true));
            GUILayout.Label("URP", _badge, GUILayout.Width(42f));
            GUILayout.Space(6f);
            var topArea = new Rect(14f, 5f, _logicalW - 28f, 42f);
            if (GUILayout.Button("Hero (1)", _view.ActiveCameraName == "Hero" ? _buttonActive : _button, GUILayout.Width(76f)))
            {
                PerformSetCamera("Hero");
                UiButtonClicks += 1;
            }
            RememberControl("camera.Hero", topArea);
            if (GUILayout.Button("Survey (2)", _view.ActiveCameraName == "Survey" ? _buttonActive : _button, GUILayout.Width(90f)))
            {
                PerformSetCamera("Survey");
                UiButtonClicks += 1;
            }
            RememberControl("camera.Survey", topArea);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawLeftPanel()
        {
            GUILayout.BeginArea(_leftRect);
            GUILayout.BeginVertical(_panel);
            var cur = _controller.Current;

            GUILayout.Label("选中与注视", _h2);
            var sel = _controller.SelectedId;
            GUILayout.Label(string.IsNullOrEmpty(sel) ? "未选中（点击杯子或列表）" : sel, _big);
            if (!string.IsNullOrEmpty(sel))
            {
                if (sel.StartsWith("cup.", StringComparison.Ordinal))
                {
                    var desc = PoseMath.DescribeWorldCup(cur.World, cur.Round, sel);
                    var nodeName = _view.Manifest.ById.TryGetValue(sel, out var mn) ? mn.NodeName : "?";
                    GUILayout.Label($"节点 {nodeName} · 杯主 {desc.OwnerLabel}", _small);
                    GUILayout.Label($"对应席位 {desc.SeatId ?? "—"}{(desc.Occupant != null ? "（入席 " + desc.Occupant + "）" : "")} · {PoseMath.CupPhaseLabel(desc)}", _small);
                }
                else if (sel == "bell.01")
                {
                    GUILayout.Label("玻璃钟 bell.01 · 点击钟体或按空格敲钟提交四槽", _small);
                }
            }
            var focus = cur.World.FocusId;
            GUILayout.Label(focus == null ? "当前注视：无" : $"当前注视：{focus}（ObserveStarted）", focus == null ? _small : _okText);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("注视选中 (F)", _button)) { PerformFocusSelected(); UiButtonClicks += 1; }
            RememberControl("focus", _leftRect);
            if (GUILayout.Button("移开视线 (C)", _button)) { PerformClearFocus(); UiButtonClicks += 1; }
            RememberControl("clearFocus", _leftRect);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            var ev = _controller.GetEvidence();
            GUILayout.Label(ev == null ? "保留槽：空" : $"保留槽：{ev.ObjectId} · {ev.VisiblePhenomenon}（来源 {ev.SourceSnapshotId}）",
                ev == null ? _small : _warnText);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("保留第六杯异常 (R)", _button)) { PerformRetainAnomaly(); UiButtonClicks += 1; }
            RememberControl("retain", _leftRect);
            if (GUILayout.Button("清空保留槽 (Del)", _button)) { PerformClearEvidence(); UiButtonClicks += 1; }
            RememberControl("clearEvidence", _leftRect);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.Label("六杯选取（点击选中，再注视）", _h2small);
            for (var i = 0; i < PoseMath.CupIds.Length; i++)
            {
                var cupId = PoseMath.CupIds[i];
                var desc = PoseMath.DescribeWorldCup(cur.World, cur.Round, cupId);
                var text = $"{cupId} · {PoseMath.CupPhaseLabel(desc)}" + (desc.Owner != null ? $" · 杯主 {desc.Owner}" : "");
                if (GUILayout.Button(text, sel == cupId ? _buttonActive : _button)) { PerformSelect(cupId); UiButtonClicks += 1; }
                RememberControl("cup." + cupId.Substring(4), _leftRect);
            }

            GUILayout.Space(4f);
            GUILayout.Label("时间线", _h2small);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("撤销 (Z)", _button)) { PerformUndo(); UiButtonClicks += 1; }
            RememberControl("undo", _leftRect);
            if (GUILayout.Button("重开 (Backspace)", _button)) { PerformRestart(); UiButtonClicks += 1; }
            RememberControl("restart", _leftRect);
            GUILayout.EndHorizontal();
            GUILayout.Label($"快照 {cur.SnapshotId} · 父 {(cur.ParentId ?? "—")} · 历史 {_controller.Engine.Timeline.Count} 节点", _small);

            GUILayout.Space(2f);
            GUILayout.Label("席位完成度（引擎 Goal）", _h2small);
            for (var i = 1; i <= 6; i++)
            {
                var seatId = "seat.0" + i;
                if (cur.Goal.SeatStatus.TryGetValue(seatId, out var st))
                {
                    GUILayout.Label(st.Resolved ? $"✓ {seatId} · {st.Via}" : $"✗ {seatId} · {st.Reason}",
                        st.Resolved ? _okText : _warnText);
                }
            }

            GUILayout.Space(2f);
            GUILayout.Label("事件日志（最近）", _h2small);
            var logs = _controller.EventLog;
            var start = Math.Max(0, logs.Count - 2);
            for (var i = logs.Count - 1; i >= start; i--) GUILayout.Label(logs[i], _log);
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
            {
                LeftPanelHitRect = ToLogicalPanelRect(GUILayoutUtility.GetLastRect(), _leftRect);
            }
            GUILayout.EndArea();
        }

        private void DrawRightPanel()
        {
            GUILayout.BeginArea(_rightRect);
            GUILayout.BeginVertical(_panel);
            GUILayout.BeginHorizontal();
            GUILayout.Label("规则四槽 · 结构化组合", _h2, GUILayout.ExpandWidth(true));
            if (_logicalW >= 1360f) GUILayout.Label("点 ◀ ▶ 换词块，改完点玻璃钟", _small, GUILayout.Width(180f));
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_controller.LastError))
            {
                GUILayout.Label("[!] " + _controller.LastError, _errorWrap);
            }
            for (var i = 0; i < RuleCatalog.SlotCount; i++) DrawSlotCard(i);
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
            {
                RightPanelHitRect = ToLogicalPanelRect(GUILayoutUtility.GetLastRect(), _rightRect);
            }
            GUILayout.EndArea();
        }

        private void DrawSlotCard(int slotIndex)
        {
            var draft = _controller.Slots[slotIndex];
            GUILayout.BeginVertical(_slot);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"槽 {slotIndex + 1}", _slotTitle, GUILayout.Width(44f));
            if (draft == null)
            {
                GUILayout.Label("空槽（不生效）", _small, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("添加规则", _smallButton, GUILayout.Width(80f)))
                {
                    PerformAddBaselineSlot(slotIndex);
                    UiButtonClicks += 1;
                }
                RememberControl($"slot{slotIndex + 1}.add", _rightRect);
            }
            else
            {
                var dirty = _controller.IsDraftDirty(slotIndex);
                GUILayout.Label(dirty ? "草稿已修改 · 敲钟后生效" : "与当前快照生效规则一致", dirty ? _warnText : _okText, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("清空", _smallButton, GUILayout.Width(52f)))
                {
                    PerformClearSlot(slotIndex);
                    UiButtonClicks += 1;
                }
                RememberControl($"slot{slotIndex + 1}.clear", _rightRect);
            }
            GUILayout.EndHorizontal();
            if (draft != null)
            {
                // 五排词块本身即完整规则；不画会随文案换行的整句预览，保证改词块时卡片/箭头位置稳定、四槽填满时各尺寸都不溢出。
                DrawFieldRow(slotIndex, "主体", SlotField.Subject);
                DrawFieldRow(slotIndex, "触发", SlotField.Trigger);
                DrawFieldRow(slotIndex, "条件1", SlotField.Cond1);
                DrawFieldRow(slotIndex, "条件2", SlotField.Cond2);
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
            GUILayout.Label(caption, _caption, GUILayout.Width(42f));
            if (GUILayout.Button("◀", _arrow, GUILayout.Width(26f)))
            {
                PerformCycleSlotField(slotIndex, field, -1);
                UiFieldClicks += 1;
            }
            RememberControl($"slot{slotIndex + 1}.{field}.left", _rightRect);
            GUILayout.Label(options[current].Label, _value, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("▶", _arrow, GUILayout.Width(26f)))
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
            var text = hasError ? "[!] " + _controller.LastError : "提示：" + _controller.LastMessage;
            GUI.Label(new Rect(_bottomRect.x, _bottomRect.y, _bottomRect.width, _bottomRect.height), text, hasError ? _bottomError : _bottomText);
        }

        private void DrawAnomalyTag()
        {
            if (!_view.TryGetAnomalyTagScreenPosition(out var sp)) return;
            var lx = sp.x / Screen.width * _logicalW;
            var ly = (1f - sp.y / Screen.height) * _logicalH;
            var rect = new Rect(lx - 122f, Mathf.Clamp(ly - 28f, 56f, _logicalH - 70f), 244f, 26f);
            GUI.Box(rect, "第六杯 · 悬空异常（无主）", _tag);
        }

        private static bool KeyPressed(KeyCode legacyKey, Key inputSystemKey)
        {
            var keyboard = Keyboard.current;
            if (keyboard != null) return keyboard[inputSystemKey].wasPressedThisFrame;
            return Input.GetKeyDown(legacyKey);
        }

        /// <summary>
        /// Input System 指针（Pipeline simulate_pointer 或 Input System-only 设备）命中可见控件时路由到与按钮相同的 Perform* 动作。
        /// 物理鼠标在 Both 模式下由旧 IMGUI 事件处理（Update 的 legacyMouseDown 分支），不在此重复触发。
        /// </summary>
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
            if (key == "clearEvidence") { PerformClearEvidence(); UiButtonClicks += 1; return true; }
            if (key == "undo") { PerformUndo(); UiButtonClicks += 1; return true; }
            if (key == "restart") { PerformRestart(); UiButtonClicks += 1; return true; }
            if (key.StartsWith("cup.", StringComparison.Ordinal))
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
            if (!InputEnabled || _controller == null || _view == null) return;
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
                // 物理鼠标（旧输入事件仍由 IMGUI 处理按钮）：路径与发布基线一致，避免与 Input System 双触发。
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
                LastPickNotice = res.Cycle ? "命中切换：bell.01（玻璃钟）· 提交四槽并敲钟" : "命中玻璃钟 bell.01 · 提交四槽并敲钟";
                HandleRingRequest();
                return;
            }
            _controller.SetSelected(res.Target.EngineId);
            LastPickNotice = res.Total > 1
                ? $"同一射线命中 {res.Total} 个可交互对象，当前 {res.Index + 1}/{res.Total}：{res.Target.EngineId}（再次点击可切换）"
                : $"已选 {res.Target.EngineId} · 按“注视选中 (F)”提交注视";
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
            return ok;
        }
    }
}

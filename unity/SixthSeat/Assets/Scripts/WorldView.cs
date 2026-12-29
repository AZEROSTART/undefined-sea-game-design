using System;
using System.Collections.Generic;
using System.Linq;
using Mixiang.Rules;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MixiangUnity
{
    /// <summary>
    /// 第六席场景表现层：加载既有 sixth.glb 与 nodes.json，建立两台既有相机（Hero / Survey）、
    /// 复用 runtime README 已定的基础灯光与背景，按真实引擎快照/事件驱动杯姿态、敲钟脉冲与异常指示，
    /// 并提供基于三角网格的 CPU 射线多命中拾取（不改模型文件，不调用 Physics 包）。
    /// 选中/注视/异常指示环沿用既有 three3d.js 的尺寸、颜色与摆放参数，仅作功能反馈，不新增美术资产。
    /// </summary>
    public sealed class WorldView : MonoBehaviour
    {
        public GlbLoadResult Glb { get; private set; }
        public ManifestData Manifest { get; private set; }
        public GameController Controller { get; private set; }
        public CupViewAnimator Animator { get; private set; }
        public string ActiveCameraName { get; private set; } = "Hero";
        public Camera ActiveCamera { get; private set; }
        public readonly Dictionary<string, Camera> Cameras = new Dictionary<string, Camera>(StringComparer.Ordinal);
        public bool AnomalyOn { get; private set; }
        public bool Loaded { get; private set; }
        public Vector3 Cup06RestWorld { get; private set; }
        public int PickCallCount { get; private set; }

        private Transform _root;
        private GameObject _selectionRing;
        private GameObject _focusRing;
        private GameObject _anomalyRing;
        private GameObject _anomalyBeam;
        private Material _selectionMat, _focusMat, _anomalyRingMat, _anomalyBeamMat;
        private Vector3 _bellBasePos;
        private Quaternion _bellBaseRot = Quaternion.identity;
        private float _bellBaseScale = 1f;
        private List<double> _bellPulses = new List<double>();
        private double? _activeBellStart;

        private readonly List<PickHit> _lastHitStack = new List<PickHit>();
        private LastPick _lastPick;
        public PickResult LastPickResult { get; private set; }

        public void Load(ManifestData manifest, GameController controller)
        {
            Manifest = manifest;
            Controller = controller;
            _root = new GameObject("SixthSeatGLB").transform;
            _root.SetParent(transform, false);
            Glb = GlbRuntimeLoader.Load(PathCombine(Application.streamingAssetsPath, "Mixiang", "sixth.glb"), _root);

            BuildCameras();
            BuildLightRig();
            BuildIndicators();

            if (Glb.ObjectsByEngineId.TryGetValue("bell.01", out var bell))
            {
                _bellBasePos = bell.transform.localPosition;
                _bellBaseRot = bell.transform.localRotation;
                _bellBaseScale = bell.transform.localScale.x;
            }
            Animator = new CupViewAnimator(manifest);
            Cup06RestWorld = GltfToUnity.Position(manifest.ById["cup.06"].Rest);
            Loaded = true;
        }

        public static string PathCombine(params string[] parts)
        {
            return string.Join(System.IO.Path.DirectorySeparatorChar.ToString(), parts);
        }

        private void BuildCameras()
        {
            foreach (var camInfo in Glb.Cameras)
            {
                var node = Glb.Nodes.FirstOrDefault(n => n.CameraIndex >= 0 && Glb.Cameras[n.CameraIndex] == camInfo);
                if (node == null) continue;
                var go = new GameObject("Camera_" + camInfo.Name);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = node.Position;
                go.transform.localRotation = node.Rotation;
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = camInfo.YfovRadians * Mathf.Rad2Deg;
                cam.nearClipPlane = camInfo.Znear;
                cam.farClipPlane = camInfo.Zfar;
                cam.clearFlags = CameraClearFlags.SolidColor;
                // 复用既有 three3d.js 的深蓝背景 0x06111f。
                cam.backgroundColor = new Color(6f / 255f, 17f / 255f, 31f / 255f, 1f);
                cam.allowHDR = true;
                cam.allowMSAA = true;
                cam.depth = -1;
                cam.enabled = false;
                var urpData = go.AddComponent<UniversalAdditionalCameraData>();
                urpData.renderPostProcessing = false;
                urpData.antialiasing = AntialiasingMode.None;
                Cameras[camInfo.Name] = cam;
            }
            if (!Cameras.ContainsKey("Hero") || !Cameras.ContainsKey("Survey"))
                throw new InvalidOperationException("GLB 缺少 Hero/Survey 相机，实际：" + string.Join(",", Cameras.Keys));
            SetCamera("Hero");
        }

        /// <summary>复用 art/first-level/runtime/README.md 与 three3d.js 已记录的灯光与背景；镜像 z 轴以匹配 Unity 相机。</summary>
        private void BuildLightRig()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            var sky = ColorFromHex(0x9bcaff) * 1.2f;
            var ground = ColorFromHex(0x081422) * 1.2f;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.ambientEquatorColor = (sky + ground) * 0.5f;
            AddDirectional("KeyLight", 0xe6f1ff, 2.5f, new Vector3(-5.5f, 8.5f, 5.5f));
            AddDirectional("BackLight", 0x6da8ff, 1.5f, new Vector3(4.5f, 6.5f, -6.5f));
            AddDirectional("WarmFillLight", 0xffb27a, 1.15f, new Vector3(3.0f, 2.4f, 6.5f));
        }

        private static Color ColorFromHex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, 1f);
        }

        private void AddDirectional(string name, int rgb, float intensity, Vector3 threePos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            // three.js 灯光位置镜像到 Unity 左手坐标（z 取反），方向指向原点。
            var pos = new Vector3(threePos.x, threePos.y, -threePos.z);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.LookRotation(-pos.normalized, Vector3.up);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = ColorFromHex(rgb);
            light.intensity = intensity;
            light.shadows = LightShadows.None;
        }

        private void BuildIndicators()
        {
            var ringMesh = CreateRingMesh(0.86f, 1.0f, 64);
            var beamMesh = CreateOpenCylinderMesh(0.34f, 0.5f, 0.46f, 24);
            _selectionRing = CreateIndicator("SelectionRing", ringMesh, new Color(1f, 0.82f, 0.4f, 0.9f), out _selectionMat);
            _focusRing = CreateIndicator("FocusRing", ringMesh, new Color(0.435f, 0.91f, 0.824f, 0.75f), out _focusMat);
            _anomalyRing = CreateIndicator("AnomalyRing", ringMesh, new Color(1f, 0.651f, 0.302f, 0.8f), out _anomalyRingMat);
            _anomalyBeam = CreateIndicator("AnomalyBeam", beamMesh, new Color(1f, 0.651f, 0.302f, 0.13f), out _anomalyBeamMat);
            _selectionRing.SetActive(false);
            _focusRing.SetActive(false);
            _anomalyRing.SetActive(false);
            _anomalyBeam.SetActive(false);
        }

        private GameObject CreateIndicator(string name, Mesh mesh, Color color, out Material mat)
        {
            var template = Resources.Load<Material>("MixiangIndicator");
            mat = template != null ? new Material(template) : new Material(Shader.Find("Sprites/Default"));
            mat.name = name + "_Runtime";
            mat.SetColor("_Color", color);
            mat.renderQueue = 3600;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        /// <summary>XZ 平面细环（单位外半径），用于选中/注视/异常指示。</summary>
        public static Mesh CreateRingMesh(float inner, float outer, int segments)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (var i = 0; i <= segments; i++)
            {
                var a = i / (float)segments * Mathf.PI * 2f;
                var c = Mathf.Cos(a);
                var s = Mathf.Sin(a);
                verts.Add(new Vector3(c * inner, 0f, s * inner));
                verts.Add(new Vector3(c * outer, 0f, s * outer));
            }
            for (var i = 0; i < segments; i++)
            {
                var b = i * 2;
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b + 1); tris.Add(b + 3); tris.Add(b + 2);
            }
            var mesh = new Mesh { name = "IndicatorRing" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>开口圆柱侧面（双面），用于第六杯悬空异常指示，尺寸沿用 three3d.js 的 0.34/0.5/0.46。</summary>
        public static Mesh CreateOpenCylinderMesh(float topRadius, float bottomRadius, float height, int segments)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var half = height * 0.5f;
            for (var i = 0; i <= segments; i++)
            {
                var a = i / (float)segments * Mathf.PI * 2f;
                var c = Mathf.Cos(a);
                var s = Mathf.Sin(a);
                verts.Add(new Vector3(c * topRadius, half, s * topRadius));
                verts.Add(new Vector3(c * bottomRadius, -half, s * bottomRadius));
            }
            for (var i = 0; i < segments; i++)
            {
                var b = i * 2;
                tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
                tris.Add(b + 1); tris.Add(b + 3); tris.Add(b + 2);
                // 反向绕序使内外两面都可见（不依赖材质的 Cull Off）。
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
            }
            var mesh = new Mesh { name = "IndicatorBeam" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /* ----------------------------- 相机与状态同步 ----------------------------- */

        public void SetCamera(string name)
        {
            if (!Cameras.TryGetValue(name, out var target)) return;
            foreach (var kv in Cameras) kv.Value.enabled = kv.Key == name;
            ActiveCamera = target;
            ActiveCameraName = name;
            _lastHitStack.Clear();
            _lastPick = null;
            LastPickResult = null;
        }

        public void HandleTransition(TransitionInfo t)
        {
            if (!Loaded) return;
            var now = Time.timeAsDouble;
            if (t.Animate && t.Next != null)
            {
                Animator.ApplySubmit(t.Prev, t.Next, t.Trace, now);
                _bellPulses = PoseMath.BellEventTimes(t.Trace, now + 0.04);
                _activeBellStart = null;
            }
            else
            {
                Animator.ResetFromWorld(t.Next, now);
                _bellPulses.Clear();
                _activeBellStart = null;
                ResetBellPose();
            }
        }

        public void HandleRestart(Snapshot snapshot)
        {
            if (!Loaded) return;
            Animator.ResetFromWorld(snapshot, Time.timeAsDouble);
            _bellPulses.Clear();
            _activeBellStart = null;
            ResetBellPose();
            _lastHitStack.Clear();
            _lastPick = null;
            LastPickResult = null;
        }

        private void ResetBellPose()
        {
            if (Glb == null || !Glb.ObjectsByEngineId.TryGetValue("bell.01", out var bell)) return;
            bell.transform.localPosition = _bellBasePos;
            bell.transform.localRotation = _bellBaseRot;
            bell.transform.localScale = Vector3.one * _bellBaseScale;
        }

        /* ----------------------------- 每帧表现 ----------------------------- */

        private void Update()
        {
            if (!Loaded || Animator == null) return;
            Tick(Time.timeAsDouble);
        }

        /// <summary>编辑器离线渲染校验用：在不进入 Play 模式时推进到指定时刻并更新全部杯/钟/指示表现。</summary>
        public void EditorTick(double now)
        {
            if (!Loaded || Animator == null) return;
            Tick(now);
        }

        /// <summary>
        /// 编辑器离线渲染：用 URP 的 RenderPipeline.SubmitRenderRequest 把当前启用相机同步渲染到 RenderTexture 并读回。
        /// 仅用于 Editor 验证入口（无窗口的批处理编辑器也能实际出图），不参与播放器运行时。
        /// </summary>
        public Texture2D RenderSingleFrameToTexture(int width, int height)
        {
            if (ActiveCamera == null) return null;
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1, name = "MixiangEditorCapture" };
            rt.Create();
            var previousAspect = ActiveCamera.aspect;
            ActiveCamera.aspect = (float)width / height;
            var request = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(ActiveCamera, request))
            {
                RenderPipeline.SubmitRenderRequest(ActiveCamera, request);
            }
            var previousActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = previousActive;
            ActiveCamera.aspect = previousAspect;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            return tex;
        }

        private void Tick(double now)
        {
            var sample = Animator.Sample(now);

            foreach (var id in PoseMath.CupIds)
            {
                if (!sample.TryGetValue(id, out var st)) continue;
                if (!Glb.ObjectsByEngineId.TryGetValue(id, out var node)) continue;
                node.transform.localPosition = GltfToUnity.Position(st.Position);
                node.transform.localRotation = GltfToUnity.Quaternion(st.Quaternion);
            }

            UpdateBell(now);
            UpdateIndicators(now, sample);
        }

        private void UpdateBell(double now)
        {
            if (!Glb.ObjectsByEngineId.TryGetValue("bell.01", out var bell)) return;
            if (_activeBellStart == null && _bellPulses.Count > 0 && _bellPulses[0] <= now)
            {
                _activeBellStart = _bellPulses[0];
                _bellPulses.RemoveAt(0);
            }
            if (_activeBellStart == null) return;
            var t = now - _activeBellStart.Value;
            if (t >= 0 && t < 1.0)
            {
                var decay = Math.Exp(-4.2 * t);
                // 沿用 three3d.js 的真实 BellRung 脉冲：绕 Y 摆动 + 轻微缩放；镜像后角度取反。
                var yawDeg = -(float)(0.085 * Math.Sin(t * 22) * decay) * Mathf.Rad2Deg;
                bell.transform.localPosition = _bellBasePos;
                bell.transform.localRotation = _bellBaseRot * Quaternion.AngleAxis(yawDeg, Vector3.up);
                var s = _bellBaseScale * (1f + (float)(0.045 * Math.Sin(t * 26) * decay));
                bell.transform.localScale = Vector3.one * s;
            }
            else
            {
                _activeBellStart = null;
                ResetBellPose();
            }
        }

        private void UpdateIndicators(double now, Dictionary<string, CupSample> sample)
        {
            var selectedId = Controller?.SelectedId;
            if (!string.IsNullOrEmpty(selectedId) && Glb.ObjectsByEngineId.TryGetValue(selectedId, out var selNode))
            {
                _selectionRing.SetActive(true);
                var radius = selectedId == "bell.01" ? 0.42f : 0.34f;
                // 功能指示环：杯环绕在杯身外、碟沿上方（y+0.16），避免被碟/杯几何遮挡；钟环放在钟口下方。
                var yOffset = selectedId == "bell.01" ? -0.17f : 0.16f;
                var p = selNode.transform.position + Vector3.up * yOffset;
                _selectionRing.transform.position = p;
                var pulse = 1f + 0.03f * Mathf.Sin((float)now * 5.2f);
                _selectionRing.transform.localScale = Vector3.one * (radius * pulse);
                SetAlpha(_selectionMat, 0.74f + 0.22f * Mathf.Sin((float)now * 5.2f));
            }
            else
            {
                _selectionRing.SetActive(false);
            }

            var focusId = Controller?.Current.World.FocusId;
            if (!string.IsNullOrEmpty(focusId) && Glb.ObjectsByEngineId.TryGetValue(focusId, out var focusNode))
            {
                _focusRing.SetActive(true);
                var radius = 0.43f;
                if (Manifest.ById.TryGetValue(focusId, out var spec) && spec.Min != null && spec.Max != null)
                {
                    var dx = spec.Max[0] - spec.Min[0];
                    var dz = spec.Max[2] - spec.Min[2];
                    radius = Mathf.Clamp((float)Math.Max(dx, dz) * 0.65f, 0.34f, 0.95f);
                }
                if (focusId == "bell.01") radius = 0.52f;
                var focusYOffset = focusId == "bell.01" ? -0.19f : 0.17f;
                _focusRing.transform.position = focusNode.transform.position + Vector3.up * focusYOffset;
                _focusRing.transform.localScale = Vector3.one * radius;
                _focusRing.transform.localRotation = Quaternion.AngleAxis(-(float)now * 0.8f * Mathf.Rad2Deg, Vector3.up);
                SetAlpha(_focusMat, 0.55f + 0.22f * Mathf.Sin((float)now * 3.4f + 1f));
            }
            else
            {
                _focusRing.SetActive(false);
            }

            sample.TryGetValue("cup.06", out var c6);
            AnomalyOn = c6 != null && c6.Anomaly && c6.HoverWeight > 0.04;
            if (AnomalyOn)
            {
                var c6World = GltfToUnity.Position(c6.Position);
                _anomalyRing.SetActive(true);
                _anomalyRing.transform.position = c6World + Vector3.up * 0.02f;
                _anomalyRing.transform.localScale = Vector3.one * (1f + 0.05f * Mathf.Sin((float)now * 4.2f));
                SetAlpha(_anomalyRingMat, 0.38f + 0.42f * (float)c6.HoverWeight + 0.14f * Mathf.Sin((float)now * 4.2f));
                _anomalyBeam.SetActive(true);
                _anomalyBeam.transform.position = Cup06RestWorld + Vector3.up * 0.22f;
                _anomalyBeam.transform.localScale = Vector3.one;
                SetAlpha(_anomalyBeamMat, (0.08f + 0.08f * Mathf.Sin((float)now * 3.1f)) * (float)c6.HoverWeight);
            }
            else
            {
                _anomalyRing.SetActive(false);
                _anomalyBeam.SetActive(false);
            }
        }

        private static void SetAlpha(Material mat, float alpha)
        {
            if (mat == null) return;
            var c = mat.GetColor("_Color");
            c.a = Mathf.Clamp01(alpha);
            mat.SetColor("_Color", c);
        }

        public bool TryGetAnomalyTagScreenPosition(out Vector3 screenPos)
        {
            screenPos = Vector3.zero;
            if (!AnomalyOn || ActiveCamera == null) return false;
            if (!Glb.ObjectsByEngineId.TryGetValue("cup.06", out var node)) return false;
            var world = node.transform.position + Vector3.up * 0.56f;
            screenPos = ActiveCamera.WorldToScreenPoint(world);
            return screenPos.z > 0f && screenPos.x >= 0 && screenPos.x <= Screen.width && screenPos.y >= 0 && screenPos.y <= Screen.height;
        }

        /* ----------------------------- CPU 射线拾取 ----------------------------- */

        public List<PickHit> HitStackFromScreen(Vector2 screenPos)
        {
            PickCallCount += 1;
            var hits = new List<PickHit>();
            if (ActiveCamera == null || Glb == null) return hits;
            var ray = ActiveCamera.ScreenPointToRay(new Vector3(screenPos.x, screenPos.y, 0f));
            foreach (var meshNode in Glb.MeshNodes)
            {
                var tf = meshNode.GameObject.transform;
                var origin = tf.InverseTransformPoint(ray.origin);
                var dir = tf.InverseTransformDirection(ray.direction);
                if (dir.sqrMagnitude < 1e-12f) continue;
                dir.Normalize();
                // 局部包围球快速剔除
                var center = meshNode.LocalBounds.center;
                var radius = meshNode.LocalBounds.extents.magnitude;
                var oc = origin - center;
                var b = Vector3.Dot(oc, dir);
                var c = Vector3.Dot(oc, oc) - radius * radius;
                if (c > 0f && b > 0f) continue;
                var disc = b * b - c;
                if (disc < 0f) continue;

                var best = double.PositiveInfinity;
                var verts = meshNode.Vertices;
                var idx = meshNode.Indices;
                for (var i = 0; i + 2 < idx.Length; i += 3)
                {
                    var t = RayTriangle(origin, dir, verts[idx[i]], verts[idx[i + 1]], verts[idx[i + 2]]);
                    if (t.HasValue && t.Value > 1e-5 && t.Value < best) best = t.Value;
                }
                if (double.IsInfinity(best)) continue;
                var localHit = origin + dir * (float)best;
                var worldHit = tf.TransformPoint(localHit);
                hits.Add(new PickHit
                {
                    EngineId = meshNode.EngineId,
                    Name = meshNode.NodeName,
                    Distance = Vector3.Distance(ray.origin, worldHit),
                });
            }
            hits.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            return hits;
        }

        /// <summary>Möller–Trumbore 射线-三角形求交（不剔除背面；GLB 全部 doubleSided）。</summary>
        public static double? RayTriangle(Vector3 origin, Vector3 dir, Vector3 a, Vector3 b, Vector3 c)
        {
            const double eps = 1e-8;
            var e1x = b.x - a.x; var e1y = b.y - a.y; var e1z = b.z - a.z;
            var e2x = c.x - a.x; var e2y = c.y - a.y; var e2z = c.z - a.z;
            var px = dir.y * e2z - dir.z * e2y;
            var py = dir.z * e2x - dir.x * e2z;
            var pz = dir.x * e2y - dir.y * e2x;
            var det = e1x * px + e1y * py + e1z * pz;
            if (Math.Abs(det) < eps) return null;
            var inv = 1.0 / det;
            var tx = origin.x - a.x; var ty = origin.y - a.y; var tz = origin.z - a.z;
            var u = (tx * px + ty * py + tz * pz) * inv;
            if (u < -1e-6 || u > 1 + 1e-6) return null;
            var qx = ty * e1z - tz * e1y;
            var qy = tz * e1x - tx * e1z;
            var qz = tx * e1y - ty * e1x;
            var v = (dir.x * qx + dir.y * qy + dir.z * qz) * inv;
            if (v < -1e-6 || u + v > 1 + 1e-6) return null;
            var t = (e2x * qx + e2y * qy + e2z * qz) * inv;
            return t;
        }

        /// <summary>对屏幕坐标执行一次真实拾取（与鼠标点击共用同一路径）；连续点击会按既有规则在钟/杯多候选间切换。</summary>
        public PickResult PickAtScreen(Vector2 screenPos)
        {
            var stack = HitStackFromScreen(screenPos);
            _lastHitStack.Clear();
            _lastHitStack.AddRange(stack);
            var res = PickLogic.PickFromHits(stack, _lastPick);
            _lastPick = res.Status == "pick" ? new LastPick { Signature = res.Signature, Index = res.Index } : null;
            LastPickResult = res;
            return res;
        }

        /// <summary>在最近一次命中的多候选之间切换（切换命中目标按钮）。</summary>
        public PickResult CyclePick()
        {
            if (_lastHitStack.Count == 0) return null;
            var res = PickLogic.PickFromHits(_lastHitStack, _lastPick ?? new LastPick { Signature = LastPickResult?.Signature, Index = LastPickResult?.Index ?? 0 });
            _lastPick = res.Status == "pick" ? new LastPick { Signature = res.Signature, Index = res.Index } : null;
            LastPickResult = res;
            return res;
        }

        public bool TryGetEngineIdScreenCenter(string engineId, out Vector3 screenPos)
        {
            screenPos = Vector3.zero;
            if (ActiveCamera == null || !Glb.MeshByEngineId.TryGetValue(engineId, out var meshNode)) return false;
            var world = meshNode.GameObject.transform.TransformPoint(meshNode.LocalCenter);
            screenPos = ActiveCamera.WorldToScreenPoint(world);
            return screenPos.z > 0f;
        }

    }
}

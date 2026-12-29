using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace MixiangUnity.EditorTools
{
    /// <summary>
    /// 工程建立、构建与验证入口（批处理/命令行 -executeMethod 调用）：
    /// - MixiangUnity.EditorTools.MixiangEditors.SetupProject：生成运行时材质模板与场景，写入 Build Settings。
    /// - MixiangUnity.EditorTools.MixiangEditors.RunSelfTest：编辑器进程内跑规则核心/加载/控制/动画/拾取自检（无画面）。
    /// - MixiangUnity.EditorTools.MixiangEditors.BuildPlayer：构建 macOS arm64 独立播放器（Mono）。
    /// - MixiangUnity.EditorTools.MixiangEditors.RunEditorPlaythrough：在有画面的编辑器中进入 Play 运行自动巡检并截图。
    /// </summary>
    public static class MixiangEditors
    {
        public const string ScenePath = "Assets/Scenes/SixthSeat.unity";
        public const string ResourcesDir = "Assets/Resources";

        [MenuItem("Mixiang/Setup Project (materials, scene, build settings)")]
        public static void SetupProject()
        {
            Directory.CreateDirectory(ResourcesDir);
            Directory.CreateDirectory("Assets/Scenes");
            EnsureMaterial("Assets/Resources/MixiangLit.mat", "Universal Render Pipeline/Lit");
            EnsureMaterial("Assets/Resources/MixiangIndicator.mat", "Mixiang/Indicator");

            var pc = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            if (pc == null) throw new Exception("缺少 URP 管线资产 Assets/Settings/PC_RPAsset.asset");
            if (GraphicsSettings.defaultRenderPipeline == null) GraphicsSettings.defaultRenderPipeline = pc;
            if (QualitySettings.renderPipeline == null) QualitySettings.renderPipeline = pc;

            CreateSceneIfMissing();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.productName = "Mixiang Sixth Seat";
            PlayerSettings.companyName = "Mixiang";
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.SetArchitecture(NamedBuildTarget.Standalone, 1); // macOS arm64
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1500;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "local.mixiang.sixthseat");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("MIXIANG_SETUP_OK pipeline=" + (GraphicsSettings.currentRenderPipeline == null ? "<null>" : GraphicsSettings.currentRenderPipeline.name)
                + " scene=" + ScenePath + " backend=" + PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone));
        }

        private static void EnsureMaterial(string path, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new Exception("找不到 Shader：" + shaderName);
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null && existing.shader == shader) return;
            if (existing != null) AssetDatabase.DeleteAsset(path);
            var mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            if (shaderName == "Mixiang/Indicator")
            {
                mat.SetColor("_Color", Color.white);
            }
            else
            {
                mat.SetColor("_BaseColor", Color.white);
            }
            AssetDatabase.CreateAsset(mat, path);
        }

        private static void CreateSceneIfMissing()
        {
            if (File.Exists(ScenePath)) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("MixiangSixthSeat");
            go.AddComponent<Bootstrap>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Mixiang/Run Self Test (batchmode)")]
        public static void RunSelfTest()
        {
            var reportPath = Environment.GetEnvironmentVariable("MIXIANG_REPORT");
            if (string.IsNullOrEmpty(reportPath)) reportPath = Path.GetFullPath("editor-selftest-report.txt");
            CheckReport report;
            try
            {
                report = MixiangSelfTest.Run(Path.Combine(Application.streamingAssetsPath, "Mixiang"));
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                File.WriteAllText(reportPath, "MIXIANG_UNITY_EDITOR_SELFTEST_RESULT FAIL exception=" + ex.Message + "\n");
                EditorApplication.Exit(2);
                return;
            }
            var sb = new StringBuilder();
            sb.AppendLine("=== MIXIANG_UNITY_EDITOR_SELFTEST_BEGIN ===");
            sb.AppendLine("unityVersion=" + Application.unityVersion + " platform=" + Application.platform + " batchmode=" + Application.isBatchMode + " project=unity/SixthSeat dataPath=Assets");
            sb.AppendLine("streamingAssetsPath=Assets/StreamingAssets");
            sb.AppendLine("pipeline=" + (GraphicsSettings.currentRenderPipeline == null ? "<null>" : GraphicsSettings.currentRenderPipeline.GetType().FullName + " " + GraphicsSettings.currentRenderPipeline.name));
            foreach (var line in report.Lines) sb.AppendLine(line);
            sb.AppendLine("MIXIANG_UNITY_EDITOR_SELFTEST_RESULT " + (report.Failed == 0 ? "PASS" : "FAIL") + " passed=" + report.Passed + " failed=" + report.Failed);
            sb.AppendLine("=== MIXIANG_UNITY_EDITOR_SELFTEST_END ===");
            var text = sb.ToString();
            Debug.Log(text);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
            File.WriteAllText(reportPath, text, Encoding.UTF8);
            EditorApplication.Exit(report.Failed == 0 ? 0 : 1);
        }

        [MenuItem("Mixiang/Build macOS Player")]
        public static void BuildPlayer()
        {
            try
            {
                SetupProject();
                var location = Environment.GetEnvironmentVariable("MIXIANG_BUILD_PATH");
                if (string.IsNullOrEmpty(location)) location = Path.GetFullPath("Builds/SixthSeat.app");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(location)));
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
                PlayerSettings.SetArchitecture(NamedBuildTarget.Standalone, 1);
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = location,
                    target = BuildTarget.StandaloneOSX,
                    options = BuildOptions.None,
                };
                var buildReport = BuildPipeline.BuildPlayer(options);
                var summary = buildReport.summary;
                Debug.Log("MIXIANG_BUILD_RESULT result=" + summary.result + " output=" + summary.outputPath + " totalSize=" + summary.totalSize
                    + " totalErrors=" + summary.totalErrors + " totalWarnings=" + summary.totalWarnings + " duration=" + summary.totalTime);
                EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(2);
            }
        }

        private static void ConfigureComboA(GameController c)
        {
            c.AddBaselineSlot(1);
            c.EnsureSlotField(1, SlotField.Subject, RuleCatalog.SubjAnySeat);
            c.EnsureSlotField(1, SlotField.Trigger, RuleCatalog.TrigContinuous);
            c.EnsureSlotField(1, SlotField.Cond1, RuleCatalog.CondSeatEmpty);
            c.EnsureSlotField(1, SlotField.Action, RuleCatalog.ActBecomeGuest);
            c.AddBaselineSlot(2);
            c.EnsureSlotField(2, SlotField.Subject, RuleCatalog.SubjGuestUnseatedSeat);
            c.EnsureSlotField(2, SlotField.Trigger, RuleCatalog.TrigContinuous);
            c.EnsureSlotField(2, SlotField.Action, RuleCatalog.ActSeatAtSelf);
            c.AddBaselineSlot(3);
            c.EnsureSlotField(3, SlotField.Subject, RuleCatalog.SubjAnyCup);
            c.EnsureSlotField(3, SlotField.Trigger, RuleCatalog.TrigContinuous);
            c.EnsureSlotField(3, SlotField.Cond1, RuleCatalog.CondCupCorrespondsSeat);
            c.EnsureSlotField(3, SlotField.Action, RuleCatalog.ActBelongSeatedGuest);
        }

        private static string ArgOrEnv(string[] args, string argName, string envName, string fallback)
        {
            var value = Environment.GetEnvironmentVariable(envName);
            for (var i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == argName) value = args[i + 1];
            }
            return string.IsNullOrEmpty(value) ? fallback : value;
        }

        /// <summary>
        /// 编辑器带图形渲染验证入口（可在 -batchmode 的无窗口环境运行）：
        /// 在 Editor 进程内加载同一份 sixth.glb / nodes.json / 规则核心，用 URP 的 RenderPipeline.SubmitRenderRequest
        /// 把真实 WorldView 相机同步渲染到 1500x900 RenderTexture，切到 S0、5/6 异常、组合 A 5/6 与 6/6、Survey 机位分别出图，
        /// 并检查 3D 画布区域非背景像素比例、引擎状态与杯姿态。输出报告 MIXIANG_REPORT 与截图目录 MIXIANG_SHOTS。
        /// </summary>
        [MenuItem("Mixiang/Run Editor Render Verify (URP offscreen)")]
        public static void RunEditorRenderVerify()
        {
            var args = Environment.GetCommandLineArgs();
            var reportPath = ArgOrEnv(args, "-mixiang-report", "MIXIANG_REPORT", Path.GetFullPath("editor-render-report.txt"));
            var shotsDir = ArgOrEnv(args, "-mixiang-shots", "MIXIANG_SHOTS", Path.GetFullPath("docs/screenshots"));
            Directory.CreateDirectory(shotsDir);
            var report = new CheckReport();
            GameObject root = null;
            try
            {
                var assets = GameAssets.Load(Path.Combine(Application.streamingAssetsPath, "Mixiang"));
                root = new GameObject("MixiangEditorRenderVerify");
                var view = root.AddComponent<WorldView>();
                var ui = root.AddComponent<HudUI>();
                var controller = new GameController(assets.InitialWorld, assets.EngineConfig);
                view.Load(assets.Manifest, controller);
                controller.OnTransition += view.HandleTransition;
                controller.OnRestart += view.HandleRestart;
                ui.Bind(controller, view);

                var pipeline = GraphicsSettings.currentRenderPipeline;
                report.Info("unityVersion=" + Application.unityVersion + " platform=" + Application.platform + " batchmode=" + Application.isBatchMode
                    + " graphicsDevice=" + SystemInfo.graphicsDeviceName + " (" + SystemInfo.graphicsDeviceType + ")");
                report.Info("renderPipeline=" + (pipeline == null ? "<null>" : pipeline.GetType().FullName + " " + pipeline.name));
                report.Info("screenshotsDir=<shots>");
                report.Check("editor-urp-active", pipeline != null && pipeline.GetType().FullName.Contains("Universal"), pipeline == null ? "null" : pipeline.GetType().Name);
                report.Check("editor-glb-loaded", view.Loaded && view.Glb.MeshNodes.Count == 31 && view.Glb.Cameras.Count == 2 && view.Glb.Materials.Count == 42,
                    $"meshes={view.Glb.MeshNodes.Count} cameras={view.Glb.Cameras.Count} materials={view.Glb.Materials.Count} triangles={view.Glb.TotalTriangles}");

                float Lift(string cupId)
                {
                    var node = view.Glb.ObjectsByEngineId[cupId];
                    var rest = GltfToUnity.Position(assets.Manifest.ById[cupId].Rest);
                    return node.transform.localPosition.y - rest.y;
                }

                void RenderShot(string fileName, string checkName, string label)
                {
                    view.EditorTick(1.0);
                    var tex = view.RenderSingleFrameToTexture(1500, 900);
                    if (tex == null)
                    {
                        report.Check(checkName, false, label + "：RenderPipeline.SubmitRenderRequest 未返回纹理");
                        return;
                    }
                    var png = tex.EncodeToPNG();
                    var path = Path.Combine(shotsDir, fileName);
                    File.WriteAllBytes(path, png);
                    var px = tex.GetPixels32();
                    var sampled = 0;
                    var nonBg = 0;
                    for (var y = 42; y < 836; y += 6)
                    {
                        for (var x = 330; x < 988; x += 6)
                        {
                            sampled += 1;
                            var p = px[y * tex.width + x];
                            if (Math.Abs(p.r - 6) + Math.Abs(p.g - 17) + Math.Abs(p.b - 31) > 45 || p.r > 70 || p.g > 70 || p.b > 70) nonBg += 1;
                        }
                    }
                    report.Check(checkName, sampled > 500 && nonBg > sampled * 0.06f && png.Length > 2000,
                        $"{label}：{nonBg}/{sampled} 画布采样像素非背景（1500x900 离屏 URP 渲染，无 IMGUI 叠层） → <shots>/{fileName} ({png.Length} bytes)");
                    UnityEngine.Object.DestroyImmediate(tex);
                }

                // 1) S0 初态：第六杯落碟
                view.HandleRestart(controller.Current);
                view.EditorTick(1.0);
                report.Check("editor-s0-state", controller.Current.Round == 0 && controller.Current.Goal.Completion == 0 && Math.Abs(Lift("cup.06")) < 1e-4f,
                    $"snapshot={controller.Current.SnapshotId} completion={controller.Current.Goal.Completion} cup06Lift={Lift("cup.06"):F4}");
                RenderShot("editor-01-s0-0of6.png", "editor-render-s0", "S0 初态 0/6");

                // 2) 基线敲钟 → 5/6，前五杯举起、第六杯悬空异常
                controller.SubmitRing();
                view.HandleRestart(controller.Current);
                view.EditorTick(1.0);
                report.Check("editor-first-ring-5of6", controller.Current.Round == 1 && controller.Current.Goal.Completion == 5
                    && Math.Abs(Lift("cup.01") - 0.385f) < 1e-3f && Lift("cup.06") > 0.28f && Lift("cup.06") < 0.40f && view.AnomalyOn,
                    $"completion={controller.Current.Goal.Completion} cup01Lift={Lift("cup.01"):F4} cup06Lift={Lift("cup.06"):F4} anomalyOn={view.AnomalyOn}");
                RenderShot("editor-02-5of6-anomaly.png", "editor-render-5of6-anomaly", "首响 5/6 第六杯悬空");

                // 3) 四槽组合 A 首响 → 5/6；再响 → 6/6
                controller.Restart();
                ConfigureComboA(controller);
                var draftIssues = controller.ValidateDraftNow();
                report.Check("editor-combo-a-draft-valid", controller.Slots.All(s => s != null) && draftIssues.Count == 0, "issues=" + draftIssues.Count);
                controller.SubmitRing();
                view.HandleRestart(controller.Current);
                view.EditorTick(1.0);
                report.Check("editor-combo-a-first-5of6", controller.Current.Round == 1 && controller.Current.Goal.Completion == 5 && Math.Abs(Lift("cup.06")) < 1e-4f,
                    $"completion={controller.Current.Goal.Completion} cup06Lift={Lift("cup.06"):F4}");
                RenderShot("editor-03-combo-a-first-5of6.png", "editor-render-combo-a-first", "组合 A 首响 5/6");

                controller.SubmitRing();
                view.HandleRestart(controller.Current);
                view.EditorTick(1.0);
                report.Check("editor-combo-a-second-6of6", controller.Current.Round == 2 && controller.Current.Goal.Completion == 6 && Math.Abs(Lift("cup.06") - 0.385f) < 1e-3f,
                    $"completion={controller.Current.Goal.Completion} cup06Lift={Lift("cup.06"):F4} hash={controller.Current.ResultHash.Substring(0, 12)}");
                RenderShot("editor-04-combo-a-second-6of6.png", "editor-render-combo-a-second", "组合 A 再响 6/6");

                // 4) Survey 机位 6/6
                view.SetCamera("Survey");
                RenderShot("editor-05-survey-6of6.png", "editor-render-survey", "Survey 机位 6/6");
                report.Check("editor-camera-survey-active", view.ActiveCameraName == "Survey" && view.Cameras["Survey"].enabled && !view.Cameras["Hero"].enabled);
            }
            catch (Exception ex)
            {
                report.Check("editor-render-verify-exception", false, ex.GetType().Name + " " + ex.Message);
                Debug.LogException(ex);
            }
            finally
            {
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== MIXIANG_UNITY_EDITOR_RENDER_BEGIN ===");
            foreach (var line in report.Lines) sb.AppendLine(line);
            sb.AppendLine("MIXIANG_UNITY_EDITOR_RENDER_RESULT " + (report.Failed == 0 ? "PASS" : "FAIL") + " passed=" + report.Passed + " failed=" + report.Failed);
            sb.AppendLine("=== MIXIANG_UNITY_EDITOR_RENDER_END ===");
            var text = sb.ToString();
            Debug.Log(text);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
            File.WriteAllText(reportPath, text, Encoding.UTF8);
            EditorApplication.Exit(report.Failed == 0 ? 0 : 1);
        }

        private static string _playReportPath;
        private static double _playStartTime;
        private static double _playTimeout = 240;

        /// <summary>
        /// 在带图形界面的 Unity Editor 中打开场景并进入 Play，运行与播放器相同的自动巡检。
        /// 通过环境变量 MIXIANG_REPORT 指定报告路径、MIXIANG_SHOTS 指定截图目录、MIXIANG_SHOT_PREFIX 指定截图前缀。
        /// 自动巡检写完报告后本回调读取结果并退出 Editor（0 通过 / 1 失败 / 3 超时）。
        /// </summary>
        [MenuItem("Mixiang/Run Editor Playthrough (graphical)")]
        public static void RunEditorPlaythrough()
        {
            var cliArgs = Environment.GetCommandLineArgs();
            _playReportPath = Environment.GetEnvironmentVariable("MIXIANG_REPORT");
            for (var i = 0; i + 1 < cliArgs.Length; i++)
            {
                if (cliArgs[i] == "-mixiang-report") _playReportPath = cliArgs[i + 1];
            }
            if (string.IsNullOrEmpty(_playReportPath)) _playReportPath = Path.GetFullPath("editor-play-report.txt");
            if (File.Exists(_playReportPath)) File.Delete(_playReportPath);
            var timeoutText = Environment.GetEnvironmentVariable("MIXIANG_TIMEOUT");
            for (var i = 0; i + 1 < cliArgs.Length; i++)
            {
                if (cliArgs[i] == "-mixiang-timeout") timeoutText = cliArgs[i + 1];
            }
            double.TryParse(timeoutText ?? "240", out _playTimeout);
            if (_playTimeout <= 1) _playTimeout = 240;
            if (!File.Exists(ScenePath)) SetupProject();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            _playStartTime = EditorApplication.timeSinceStartup;
            EditorApplication.update -= PollPlaythrough;
            EditorApplication.update += PollPlaythrough;
            EditorApplication.isPlaying = true;
            Debug.Log("MIXIANG_EDITOR_PLAY_START report=" + _playReportPath);
        }

        private static void PollPlaythrough()
        {
            if (_playReportPath != null && File.Exists(_playReportPath))
            {
                string text;
                try { text = File.ReadAllText(_playReportPath); }
                catch (IOException) { return; }
                if (!text.Contains("MIXIANG_UNITY_AUTOPLAY_RESULT")) return;
                EditorApplication.update -= PollPlaythrough;
                var code = text.Contains("MIXIANG_UNITY_AUTOPLAY_RESULT PASS") ? 0 : 1;
                Debug.Log("MIXIANG_EDITOR_PLAY_DONE code=" + code);
                EditorApplication.isPlaying = false;
                EditorApplication.Exit(code);
                return;
            }
            if (EditorApplication.timeSinceStartup - _playStartTime > _playTimeout)
            {
                EditorApplication.update -= PollPlaythrough;
                Debug.LogError("MIXIANG_EDITOR_PLAY_TIMEOUT after " + _playTimeout + "s");
                EditorApplication.isPlaying = false;
                EditorApplication.Exit(3);
            }
        }
    }
}

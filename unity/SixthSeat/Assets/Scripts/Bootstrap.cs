using System;
using System.IO;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>
    /// 场景唯一入口：从 StreamingAssets/Mixiang 读取既有 sixth.glb、nodes.json 与冻结夹具 initialWorld，
    /// 建立真实规则引擎、3D 视图与功能界面。带 -mixiang-autoplay 参数时运行自动巡检并写报告/截图；否则为可交互游玩模式。
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        public GameController Controller { get; private set; }
        public WorldView View { get; private set; }
        public HudUI Ui { get; private set; }
        public bool AutopilotFinished { get; set; }

        private void Start()
        {
            var args = Environment.GetCommandLineArgs();
            var storyAcceptance = AutopilotRunner.HasFlag(args, "-mixiang-story-acceptance");
            var keeperAcceptance = !storyAcceptance && AutopilotRunner.HasFlag(args, "-mixiang-keeper-acceptance");
            var autoplay = !storyAcceptance && !keeperAcceptance && AutopilotRunner.HasFlag(args, "-mixiang-autoplay");
            var reportPath = AutopilotRunner.ArgValue(args, "-mixiang-report");
            var shotsDir = AutopilotRunner.ArgValue(args, "-mixiang-shots");
            var shotPrefix = AutopilotRunner.ArgValue(args, "-mixiang-shot-prefix", "");
            var framesDir = AutopilotRunner.ArgValue(args, "-mixiang-frames");
            try
            {
                var dir = Path.Combine(Application.streamingAssetsPath, "Mixiang");
                var assets = GameAssets.Load(dir);
                View = gameObject.AddComponent<WorldView>();
                Ui = gameObject.AddComponent<HudUI>();
                Controller = new GameController(assets.InitialWorld, assets.EngineConfig);
                View.Load(assets.Manifest, Controller);
                Controller.OnTransition += View.HandleTransition;
                Controller.OnRestart += View.HandleRestart;
                Ui.Bind(Controller, View);
                View.HandleRestart(Controller.Current);

                if (storyAcceptance)
                {
                    Ui.InputEnabled = false;
                    Application.targetFrameRate = 60;
                    QualitySettings.vSyncCount = 1;
                    StartCoroutine(StoryAcceptanceRunner.Run(this, assets, args, reportPath, shotsDir, shotPrefix));
                }
                else if (keeperAcceptance)
                {
                    Ui.InputEnabled = false;
                    Application.targetFrameRate = 60;
                    QualitySettings.vSyncCount = 1;
                    StartCoroutine(KeeperAcceptanceRunner.Run(this, assets, args, reportPath, shotsDir, framesDir));
                }
                else if (autoplay)
                {
                    // 窗口尺寸由启动参数 -screen-width/-screen-height 决定（不再在脚本内固定 1500x900），便于多尺寸巡检。
                    Ui.InputEnabled = false;
                    Application.targetFrameRate = 60;
                    QualitySettings.vSyncCount = 1;
                    StartCoroutine(AutopilotRunner.Run(this, assets, args, reportPath, shotsDir, shotPrefix));
                }
                else
                {
                    Application.targetFrameRate = 60;
                    QualitySettings.vSyncCount = 1;
                    gameObject.AddComponent<StoryCinematics>().Bind(this);
                    var capture = AutopilotRunner.ArgValue(args, "-mixiang-cinematic-check");
                    if (!Application.isEditor && !string.IsNullOrEmpty(capture))
                        StartCoroutine(CinematicAcceptance.Run(this, capture, AutopilotRunner.HasFlag(args, "-mixiang-contact") ? 5 : 30));
                    var probePath = AutopilotRunner.ArgValue(args, "-mixiang-state-probe");
                    if (!string.IsNullOrEmpty(probePath))
                    {
                        var probe = gameObject.AddComponent<StateProbe>();
                        probe.Init(this, probePath);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                if (!string.IsNullOrEmpty(reportPath))
                {
                    try
                    {
                        var tag = storyAcceptance ? "STORY_ACCEPTANCE" : keeperAcceptance ? "KEEPER_ACCEPTANCE" : "AUTOPLAY";
                        var text = "=== MIXIANG_UNITY_" + tag + "_BEGIN ===\nFAIL  bootstrap  [" + ex.GetType().Name + ": " + ex.Message + "]\n"
                            + "MIXIANG_UNITY_" + tag + "_RESULT FAIL passed=0 failed=1\n=== MIXIANG_UNITY_" + tag + "_END ===\n";
                        File.WriteAllText(reportPath, text);
                    }
                    catch (Exception)
                    {
                        // 忽略报告写入失败，下面仍退出。
                    }
                }
                AutopilotFinished = true;
                if (!Application.isEditor) Application.Quit(2);
            }
        }
    }
}

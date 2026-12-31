using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MixiangUnity.EditorTools
{
    /// <summary>For a fresh Play session only. Runs the baseline through real controller transitions.</summary>
    public static class KeeperMotionReview
    {
        public static string Start()
        {
            var app = Object.FindAnyObjectByType<Bootstrap>();
            if (!Application.isPlaying || app == null || app.View == null || !app.View.Loaded ||
                app.Controller.Current.Round != 0 || app.Controller.FocusSubmitCount != 0)
                throw new InvalidOperationException("Start a fresh SixthSeat Play session first.");
            string dir = Path.GetFullPath("Logs/motion/take-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(dir);
            app.StartCoroutine(Record(app, dir));
            return Path.GetFileName(dir);
        }

        private static IEnumerator Record(Bootstrap app, string dir)
        {
            var game = app.Controller;
            var view = app.View;
            var ids = PoseMath.CupIds.Append("bell.01").ToArray();
            var checks = new CheckReport();
            var originalRate = Time.captureDeltaTime;
            var originalCamera = view.ActiveCameraName;
            var target = new RenderTexture(1500, 900, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(1500, 900, TextureFormat.RGB24, false);
            target.Create();
            float Lift(string id) => view.Glb.ObjectsByEngineId[id].transform.localPosition.y -
                (float)view.Manifest.ById[id].Rest[1];
            var card = view.Glb.ObjectsByEngineId["badge.06"].transform;
            var anchor = card.localToWorldMatrix;
            try
            {
                Time.captureFramerate = 24;
                foreach (var camera in new[]{"Hero", "Survey"})
                {
                    game.Restart();
                    view.SetCamera(camera);
                    var cam = view.ActiveCamera;
                    var previous = cam.targetTexture;
                    cam.targetTexture = target;
                    try
                    {
                        for (int frame = -12; frame <= 240; ++frame)
                        {
                            if (frame == 22) game.SetSelected("cup.02");
                            if (frame == 39) checks.Check(camera + "-focus", game.FocusSelected());
                            if (frame == 70)
                            {
                                checks.Check(camera + "-clear", game.ClearFocus());
                                game.SetSelected("cup.06");
                            }
                            if (frame == 90) game.SetSelected(null);
                            if (frame == 96)
                            {
                                checks.Check(camera + "-ring", game.SubmitRing() &&
                                    game.Current.World.RoundStats.RaiseRecords.Count == 5);
                            }
                            // Read the previous, fully rendered frame, including actual post processing.
                            yield return null;
                            if (frame < 0) continue;
                            var active = RenderTexture.active;
                            RenderTexture.active = target;
                            tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                            RenderTexture.active = active;
                            tex.Apply();
                            File.WriteAllBytes(Path.Combine(dir, $"{camera}-{frame:D3}.jpg"), tex.EncodeToJPG(96));
                            foreach (var id in ids)
                            {
                                checks.Check($"{camera}-{frame}-{id}", view.TryGetEngineIdScreenCenter(id, out var p)
                                    && view.PickAtScreen(p).Candidates.Any(c => c.EngineId == id));
                            }
                            checks.Check($"{camera}-{frame}-card", card.localToWorldMatrix == anchor);
                            if (frame == 112)
                                checks.Check(camera + "-stagger", Lift(ids[0]) > .005f && Lift(ids[4]) < .0001f);
                            if (frame == 135)
                                checks.Check(camera + "-grip", ids.Take(5).All(id => Mathf.Abs(Lift(id)-.385f)<.001f)
                                    && view.AnomalyOn && Lift(ids[5]) > .28f);
                            if (frame == 240)
                                checks.Check(camera + "-land", ids.Take(5).All(id => Mathf.Abs(Lift(id))<.001f)
                                    && view.AnomalyOn && game.Current.World.RoundStats.RaiseRecords.Count == 5);
                        }
                    }
                    finally { cam.targetTexture = previous; }
                }
                // Real no-raise round, even though the previous round set the persistent Raised flag.
                game.ClearSlot(0);
                checks.Check("no-record", game.SubmitRing() && game.Current.World.RoundStats.RaiseRecords.Count == 0);
                for (int i = 0; i < 48; ++i)
                {
                    yield return null;
                    checks.Check($"refuse-{i}", ids.Take(5).All(id => Mathf.Abs(Lift(id))<.001f));
                }
                checks.Check("undo", game.Undo());
                yield return null;
                checks.Check("restored-grip", ids.Take(5).All(id => Mathf.Abs(Lift(id)-.385f)<.001f));
                game.Restart();
                yield return null;
                checks.Check("reset", ids.Take(6).All(id => Mathf.Abs(Lift(id))<.001f));
                File.WriteAllLines(Path.Combine(dir, "review.txt"),
                    new[]{$"passed={checks.Passed} failed={checks.Failed}"}.Concat(checks.Lines.Where(s => s.StartsWith("FAIL"))));
            }
            finally
            {
                Time.captureDeltaTime = originalRate;
                view.SetCamera(originalCamera);
                target.Release();
                Object.Destroy(target);
                Object.Destroy(tex);
            }
        }
    }
}

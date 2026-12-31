using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MixiangUnity
{
    /// <summary>Presentation only. The chapter has already been derived when the ending cue arrives.</summary>
    public sealed class StoryCinematics : MonoBehaviour
    {
        public enum Sequence { None, Opening, Danger, Escape }
        public Sequence Playing { get; private set; }
        public float Elapsed { get; private set; }
        public float Duration => Playing switch
        {
            Sequence.Opening => 5.6f, Sequence.Danger => 5f, Sequence.Escape => 6f, _ => 0
        };

        private Bootstrap _boot;
        private Sequence _pending, _previous;
        private Camera _camera, _prior;
        private Volume _volume;
        private VolumeProfile _profile;
        private DepthOfField _focus;
        private ColorAdjustments _grade;
        private Vignette _iris;
        private InvitationLight _invitation;
        private bool _hudEnabled, _ownedAttention;
        private int _startFrame;
        private GUIStyle _skip;
        private readonly System.Collections.Generic.List<Renderer> _indicators = new();

        internal void Bind(Bootstrap boot)
        {
            _boot = boot;
            _boot.Controller.Cues.OnCue += OnCue;
            if (boot.Controller.Chapter.StageId == "prologue" && !boot.Controller.Chapter.HasRound)
                _pending = Sequence.Opening;
        }

        private static Sequence ReadEnding(ChapterView ch) =>
            ch.StoryEnding ? Sequence.Escape : ch.DangerousCompletion ? Sequence.Danger : Sequence.None;

        private void OnCue(PresentationCue cue)
        {
            var c = _boot.Controller;
            switch (cue.Kind)
            {
                case CueKinds.RoundCommitted:
                    // RoundCommitted precedes RefreshStory. Avoid replaying on retained outcomes (e.g. focus).
                    _previous = ReadEnding(c.Chapter);
                    Cancel();
                    break;
                case CueKinds.DangerousCompleted:
                case CueKinds.SafeEndingAchieved:
                    var next = ReadEnding(c.Chapter);
                    if (next != _previous && cue.Round == c.Current.Round && cue.Completion == 6 &&
                        (next == Sequence.Danger && cue.Kind == CueKinds.DangerousCompleted ||
                         next == Sequence.Escape && cue.Kind == CueKinds.SafeEndingAchieved))
                        _pending = next;
                    break;
                case CueKinds.ContinueExploring:
                case CueKinds.Undo:
                case CueKinds.Jump:
                case CueKinds.Restart:
                case CueKinds.SandboxCompleted:
                    Cancel();
                    break;
            }
        }

        private void PrepareLens()
        {
            var lens = new GameObject("Invitation • lens");
            lens.transform.SetParent(transform, false);
            _camera = lens.AddComponent<Camera>();
            _camera.CopyFrom(_boot.View.ActiveCamera);
            _camera.nearClipPlane = .04f;
            var data = _camera.GetUniversalAdditionalCameraData();
            data.requiresDepthTexture = true;
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            _volume = lens.AddComponent<Volume>();
            _volume.priority = 20;
            _volume.isGlobal = true;
            // Reference the active profile at build time as well, so URP retains the Gaussian shader.
            _volume.sharedProfile = Resources.Load<VolumeProfile>("InvitationLens");
            _profile = _volume.profile;
            _profile.TryGet(out _focus);
            _grade = _profile.Add<ColorAdjustments>();
            _grade.contrast.Override(12);
            _iris = _profile.Add<Vignette>();
            _iris.smoothness.Override(.77f);
            _invitation = new InvitationLight(_boot.View.Glb, transform);
            foreach (var renderer in _boot.View.GetComponentsInChildren<MeshRenderer>(true))
                if (renderer.sharedMaterial && renderer.sharedMaterial.shader.name == "Mixiang/Indicator")
                    _indicators.Add(renderer);
        }

        private void Begin()
        {
            if (!_camera) PrepareLens();
            _prior = _boot.View.ActiveCamera;
            _prior.enabled = false;
            // Keep game pick feedback out of close-ups, even when a cup was selected before submission.
            foreach (var indicator in _indicators) indicator.forceRenderingOff = true;
            _camera.enabled = _volume.enabled = true;
            _hudEnabled = _boot.Ui.enabled;
            _boot.Ui.enabled = false;
            _ownedAttention = !_boot.View.Keepers.ExternalAttentionActive;
            Playing = _pending;
            _pending = Sequence.None;
            _startFrame = Time.frameCount;
            Elapsed = 0;
            _invitation.Show();
            InputSystem.onAfterUpdate += RestoreBeforeTimelineInput;
        }

        // Re-enable the normal keyboard handler before Update. Only HudUI can perform game commands.
        private void RestoreBeforeTimelineInput()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.zKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame))
                Cancel();
        }

        public void Cancel()
        {
            _pending = Sequence.None;
            if (Playing == Sequence.None) return;
            InputSystem.onAfterUpdate -= RestoreBeforeTimelineInput;
            Playing = Sequence.None;
            _camera.enabled = _volume.enabled = false;
            _invitation.Hide();
            foreach (var indicator in _indicators) if (indicator) indicator.forceRenderingOff = false;
            if (_prior && _boot.View.ActiveCamera == _prior) _prior.enabled = true;
            if (_boot.Ui) _boot.Ui.enabled = _hudEnabled;
            if (_ownedAttention) _boot.View.Keepers.FollowController();
        }

        private void LateUpdate()
        {
            // Wait until the submitting frame's Update/IMGUI has finished. Never consume the triggering Space.
            if (_pending != Sequence.None) Begin();
            if (Playing == Sequence.None) return;
            if (Time.frameCount != _startFrame)
            {
                Elapsed += Time.deltaTime;
                var kb = Keyboard.current;
                bool skip = kb == null ? Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Space)
                    : kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
                if (skip || Elapsed >= Duration - .0001f || _prior != _boot.View.ActiveCamera)
                {
                    Cancel();
                    return;
                }
            }
            Direct(Elapsed);
        }

        private static float Ease(float t, float start, float end) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, end, t));

        private void Frame(Vector3 eye, Vector3 aim, float fov, float sharp, float roll = 0)
        {
            _camera.transform.SetPositionAndRotation(eye,
                Quaternion.LookRotation(aim - eye) * Quaternion.AngleAxis(roll, Vector3.forward));
            float scale = Mathf.Max(1, 1.61f / _camera.aspect);
            _camera.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * scale);
            _focus.gaussianStart.Override(sharp);
            _focus.gaussianEnd.Override(sharp + 1.15f);
        }

        private void Direct(float t)
        {
            var badge = _invitation.Origin;
            float mark = 0, heat = 0, mist = .18f, swing = 0;
            string gaze = null;
            switch (Playing)
            {
                case Sequence.Opening:
                    if (t < 2.1f)
                    {
                        float a = Ease(t, -.5f, 2.9f);
                        Frame(new Vector3(-.84f + a, 2.12f + a * 1.4f, -9.8f + a * 1.9f),
                            new Vector3(0, 2.24f, 0), 36, 12.8f);
                        mist += .6f * (1 - a);
                    }
                    else if (t < 3.9f)
                    {
                        float a = Ease(t, 1.6f, 4.6f);
                        Frame(new Vector3(1.08f + .87f*a, 2.7f, -3.35f),
                            new Vector3(2.61f, 2.57f, -1.52f), 26 - 5*a, 2.38f);
                        gaze = "guest.05";
                    }
                    else
                    {
                        float a = Ease(t, 3.5f, 5.7f);
                        Frame(badge + new Vector3(-.33f + .23f*a, .15f, -1.22f + .46f*a),
                            badge + new Vector3(-.13f * (1-a), .068f, 0), 33, 1.3f - .46f*a);
                        swing = .8f;
                    }
                    break;
                case Sequence.Danger:
                    heat = Ease(t, .55f, 3.8f);
                    gaze = "seat.06";
                    if (t < 1.65f)
                    {
                        // Cross the back of the chair. The sixth cup rises at the camera's own place.
                        float a = Ease(t, -.25f, 2.06f);
                        Frame(new Vector3(-.12f + .12f*a, 2.58f - .22f*a, -3.88f + .87f*a),
                            new Vector3(0, 2.17f, -1.8f), 40, 3.8f);
                    }
                    else if (t < 3.15f)
                    {
                        float a = Ease(t, 1.28f, 3.51f);
                        Frame(new Vector3(.36f * (1-a), 2.66f, .38f + 1.39f*a),
                            new Vector3(0, 2.82f, 2.85f), 21 - 5*a, 2.75f - 1.4f*a, 3*a);
                    }
                    else
                    {
                        float a = Ease(t, 3f, 5.4f);
                        Inscription(a);
                        mark = Ease(t, 3.34f, 4.31f);
                    }
                    break;
                case Sequence.Escape:
                    heat = 1 - Ease(t, 0, 1.65f);
                    mark = 1 - Ease(t, .4f, 1.94f);
                    mist += .47f * Ease(t, 1.1f, 5.72f);
                    swing = Ease(t, 1.2f, 2.8f) * (1 - Ease(t, 3.1f, 5.7f));
                    if (t < 2.25f) Inscription(1 - Ease(t, 0, 2.45f));
                    else if (t < 3.7f)
                    {
                        float a = Ease(t, 2.1f, 4.08f);
                        Frame(new Vector3(.7f + .74f*a, 2.47f, -3.14f - a*.8f),
                            new Vector3(2.57f, 2.28f, -1.61f), 33, 2.9f);
                    }
                    else
                    {
                        float a = Ease(t, 3.18f, 6.42f);
                        Frame(new Vector3(.52f * (1-a), 2.07f + a*3.13f, -6.55f - 7.6f*a),
                            new Vector3(0, 1.61f, -2.75f + a*2.75f), 32, 6 + 10*a);
                    }
                    break;
            }
            if (_ownedAttention) _boot.View.Keepers.SetAttention(null, gaze);
            _grade.postExposure.Override(-.27f - .72f*heat + .31f*mist);
            _iris.intensity.Override(.32f + heat*.18f);
            _invitation.Sample(t, mark, heat, mist, swing);
        }

        private void Inscription(float push)
        {
            var b = _invitation.Origin;
            Frame(b + new Vector3(-.21f + .13f*push, .13f - .05f*push, -.85f + .25f*push),
                b + Vector3.up*.023f, 32, 3.3f);
        }

        private void OnGUI()
        {
            if (Playing == Sequence.None || Event.current.type != EventType.Repaint) return;
            var old = GUI.color;
            float h = Screen.height, w = Screen.width, bar = Mathf.Max(h*.067f, (h - w/2.07f)*.5f);
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, w, bar), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(0, h-bar, w, bar), Texture2D.whiteTexture);
            float fade = Mathf.Max(1 - Ease(Elapsed, 0, .34f), Ease(Elapsed, Duration-.4f, Duration));
            GUI.color = new Color(0, 0, 0, fade);
            GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
            GUI.color = new Color(.78f, .85f, .9f, .72f);
            _skip ??= new GUIStyle(GUI.skin.label) { font = _invitation.Typeface, alignment = TextAnchor.MiddleRight };
            _skip.fontSize = Mathf.Clamp(Mathf.RoundToInt(h * .017f), 12, 23);
            GUI.Label(new Rect(w-190, h-bar, 165, bar), "Esc   跳过", _skip);
            GUI.color = old;
        }

        private void OnEnable()
        {
            if (_boot) _boot.Controller.Cues.OnCue += OnCue;
        }

        private void OnDisable()
        {
            if (_boot != null) _boot.Controller.Cues.OnCue -= OnCue;
            Cancel();
        }

        private void OnDestroy()
        {
            _invitation?.Dispose();
            if (_profile == null) return;
            foreach (var component in _profile.components) CoreUtils.Destroy(component);
            CoreUtils.Destroy(_profile);
            if (_camera) Destroy(_camera.gameObject);
        }
    }
}

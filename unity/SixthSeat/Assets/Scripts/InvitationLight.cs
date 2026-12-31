using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MixiangUnity
{
    /// <summary>Transient light, engraving and pendulum motion. The original GLB materials stay untouched.</summary>
    internal sealed class InvitationLight : IDisposable
    {
        private readonly Transform[] _passes = new Transform[6];
        private readonly Quaternion[] _rest = new Quaternion[6];
        private readonly Renderer[] _faces = new Renderer[5];
        private readonly int[] _seams = new int[5];
        private readonly MaterialPropertyBlock _shine = new MaterialPropertyBlock();
        private readonly GameObject _ink, _haze;
        private readonly Material _letters, _veil;
        private readonly Mesh _triangle;
        internal readonly Font Typeface;
        private readonly Transform _pass;
        public Vector3 Origin => _pass.position;

        public InvitationLight(GlbLoadResult glb, Transform parent)
        {
            for (int i = 0; i < 6; i++)
            {
                string suffix = (i+1).ToString("00");
                _passes[i] = glb.ObjectsByEngineId["badge." + suffix].transform;
                if (i == 5) break;
                var face = glb.ObjectsByEngineId["guest." + suffix].GetComponent<Renderer>();
                _faces[i] = face;
                _seams[i] = Array.FindIndex(face.sharedMaterials, m => m.name == "Fracture");
            }

            // The card is already tilted in the mesh. Use its front face, not the axis of the GLB node.
            _pass = _passes[5];
            var vertices = glb.MeshByEngineId["badge.06"].Vertices;
            var right = (vertices[2] - vertices[6]).normalized;
            var up = (vertices[3] - vertices[2]).normalized;
            var front = Vector3.Cross(up, right);
            _ink = new GameObject("Inscription");
            _ink.transform.SetParent(_pass, false);
            _ink.transform.localPosition = front*.019f;
            _ink.transform.localRotation = Quaternion.LookRotation(-front, up);
            Typeface = Font.CreateDynamicFontFromOSFont(new[] { "Songti SC", "PingFang SC", "Microsoft YaHei", "Noto Sans CJK SC" }, 96);
            var label = _ink.AddComponent<TextMesh>();
            label.font = Typeface;
            label.anchor = TextAnchor.MiddleCenter;
            label.characterSize = .0076f;
            label.fontSize = 96;
            label.text = "操作者";
            _letters = new Material(Resources.Load<Shader>("InvitationInk"));
            _letters.mainTexture = Typeface.material.mainTexture;
            _ink.GetComponent<Renderer>().sharedMaterial = _letters;

            _haze = new GameObject("Cloud break");
            _haze.transform.SetParent(parent, false);
            _triangle = new Mesh
            {
                vertices = new[] { new Vector3(-1,-1), new Vector3(3,-1), new Vector3(-1,3) },
                triangles = new[] { 0,1,2 },
                bounds = new Bounds(Vector3.zero, Vector3.one * 40)
            };
            _haze.AddComponent<MeshFilter>().sharedMesh = _triangle;
            _veil = new Material(Resources.Load<Shader>("InvitationHaze"));
            var veil = _haze.AddComponent<MeshRenderer>();
            veil.sharedMaterial = _veil;
            veil.shadowCastingMode = ShadowCastingMode.Off;
            veil.receiveShadows = false;
        }

        public void Show()
        {
            for (int i = 0; i < 6; i++) _rest[i] = _passes[i].localRotation;
            _haze.SetActive(true);
        }

        public void Sample(float t, float mark, float heat, float mist, float swing)
        {
            _ink.SetActive(mark > 0);
            _letters.mainTexture = Typeface.material.mainTexture;
            _letters.SetFloat("_Written", mark);
            _veil.SetVector("_Weather", new Vector4(t, heat, mist, 0));
            for (int i = 0; i < 6; i++)
            {
                float tilt = swing * Mathf.Sin(t * (6.9f + .22f*i) - i*1.3f) * (i == 5 ? 1.5f : 3.6f);
                _passes[i].localRotation = Quaternion.AngleAxis(tilt, _passes[i].localPosition.normalized) * _rest[i];
                if (i == 5 || _seams[i] < 0) continue;
                float trace = Mathf.Exp(-Mathf.Pow((t - 1.65f - i*.17f) * 3.1f, 2));
                var tint = Color.Lerp(new Color(.32f, 1.29f, 1.65f), new Color(3.9f, .56f, .19f), heat);
                _shine.SetColor("_EmissionColor", tint * (.71f + trace * 2.4f));
                _faces[i].SetPropertyBlock(_shine, _seams[i]);
            }
        }

        public void Hide()
        {
            if (_ink) _ink.SetActive(false);
            if (_haze) _haze.SetActive(false);
            for (int i = 0; i < 6; i++)
            {
                if (_passes[i]) _passes[i].localRotation = _rest[i];
                if (i < 5 && _faces[i] && _seams[i] >= 0) _faces[i].SetPropertyBlock(null, _seams[i]);
            }
        }

        public void Dispose()
        {
            Object.Destroy(_ink);
            Object.Destroy(_haze);
            Object.Destroy(_triangle);
            Object.Destroy(_letters);
            Object.Destroy(_veil);
            Object.Destroy(Typeface);
        }
    }
}

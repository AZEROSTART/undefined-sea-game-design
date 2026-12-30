using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MixiangUnity
{
    /// <summary>第六席的运行时布光。仅处理本次载入的材质、渲染器和相机，保留原网格与拾取数据。</summary>
    internal sealed class NocturneLighting : MonoBehaviour
    {
        private Mesh _triangle;
        private Material _mist;
        private VolumeProfile _profile;

        public void Install(GlbLoadResult glb, IEnumerable<Camera> cameras)
        {
            foreach (var camera in cameras)
            {
                var data = camera.GetUniversalAdditionalCameraData();
                data.requiresDepthTexture = true;
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.TemporalAntiAliasing;
                data.taaSettings.baseBlendFactor = .83f;
                data.taaSettings.contrastAdaptiveSharpening = .16f;
            }

            // Resources 中保留两套关键字组合，避免 Player 裁剪运行时才启用的发光、透明变体。
            var crystal = Resources.Load<Material>("NocturneCrystal");
            var emission = Resources.Load<Material>("NocturneEmission");
            for (int i = 0; i < glb.Materials.Count; i++)
                Finish(glb.Materials[i], glb.UnityMaterials[i], crystal, emission);

            foreach (var node in glb.MeshNodes)
            {
                var renderer = node.GameObject.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color32(78, 93, 120, 255);
            RenderSettings.ambientEquatorColor = new Color32(31, 39, 54, 255);
            RenderSettings.ambientGroundColor = new Color32(11, 10, 19, 255);
            RenderSettings.reflectionIntensity = .14f;
            Sun("Pearl key", new Vector3(-7, 7, -3), new Color32(237, 240, 255, 255), .98f, true);
            Sun("Silver rim", new Vector3(2, 1.2f, 7), new Color32(171, 201, 241, 255), 2.7f, false);
            Sun("Reflected fill", new Vector3(4, 1, -5), new Color32(248, 231, 220, 255), .34f, false);

            // 灯在液面上方，跟随杯子离碟。极短的衰减半径避免把整桌染橙。
            foreach (var id in PoseMath.CupIds)
            {
                var lamp = Child("Amber bounce", glb.ObjectsByEngineId[id].transform).AddComponent<Light>();
                lamp.transform.localPosition = Vector3.up * .39f;
                lamp.type = LightType.Point;
                lamp.range = .91f;
                lamp.color = new Color32(255, 170, 92, 255);
                lamp.intensity = .21f;
                lamp.shadows = LightShadows.None;
            }

            var volume = Child("Halation", transform).AddComponent<Volume>();
            volume.isGlobal = true;
            _profile = volume.profile;
            var bloom = _profile.Add<Bloom>();
            bloom.threshold.Override(.8f);
            bloom.intensity.Override(.44f);
            bloom.scatter.Override(.68f);
            AddMist();
        }

        private static GameObject Child(string label, Transform parent)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            return go;
        }

        private void Sun(string label, Vector3 from, Color tint, float strength, bool key)
        {
            var sun = Child(label, transform).AddComponent<Light>();
            sun.transform.localRotation = Quaternion.LookRotation(-from);
            sun.type = LightType.Directional;
            sun.color = tint;
            sun.intensity = strength;
            sun.shadows = key ? LightShadows.Soft : LightShadows.None;
            sun.shadowStrength = .65f;
        }

        private static void Finish(GlbMaterialInfo source, Material mat, Material crystal, Material emission)
        {
            // glTF 的因子为线性 RGB。URP Lit 的 BaseColor 是 sRGB 属性，HDR EmissionColor 是线性值。
            var pigment = new Color(source.R, source.G, source.B, source.A);
            var light = new Color(source.EmissiveR, source.EmissiveG, source.EmissiveB);
            float metal = source.Metallic;
            float gloss = Mathf.Min(1 - source.Roughness, .48f);
            switch (source.Name)
            {
                case "Crystal":
                case "Smoked quartz":
                    // GLB 镜像后用 Cull Front 保留朝外的一层，防止背面再次混色遮住钟舌。
                    mat.CopyPropertiesFromMaterial(crystal);
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.SetShaderPassEnabled("ShadowCaster", false);
                    mat.SetShaderPassEnabled("DepthOnly", false);
                    bool quartz = source.Name == "Smoked quartz";
                    mat.SetColor("_BaseColor", quartz ? pigment.gamma : crystal.GetColor("_BaseColor"));
                    mat.SetFloat("_Smoothness", quartz ? .42f : crystal.GetFloat("_Smoothness"));
                    mat.renderQueue = quartz ? 3000 : 3010;
                    return;
                case "Bone china":
                    pigment = new Color(.72f, .59f, .465f);
                    light = new Color(.047f, .025f, .011f);
                    metal = .015f;
                    gloss = .48f;
                    break;
                case "Amber":
                    pigment = new Color(.37f, .17f, .05f);
                    light = new Color(2.1f, .79f, .22f);
                    gloss = .34f;
                    break;
                case "Filament":
                    pigment = new Color(.53f, .39f, .27f);
                    light = new Color(1.19f, .61f, .275f);
                    break;
                case "Moon gold":
                case "Old champagne":
                    pigment = new Color(.4f, .29f, .205f);
                    gloss = .29f;
                    break;
                case "Opal":
                    pigment = new Color(.13f, .144f, .184f);
                    gloss = .31f;
                    break;
                case "Nacre":
                    pigment = new Color(.21f, .217f, .25f);
                    gloss = .10f;
                    break;
                case "Smoked enamel":
                    pigment = new Color(.022f, .029f, .045f);
                    gloss = .10f;
                    break;
                case "Keratin 3": case "Keratin 4": case "Overtone 4":
                case "Roots 3": case "Roots 4":
                    pigment *= .5f;
                    pigment.a = 1;
                    gloss = .26f;
                    break;
                case "Fracture": case "Signal":
                    light = new Color(.36f, 1.05f, 1.34f);
                    break;
            }

            if (light.maxColorComponent > 0)
                mat.CopyPropertiesFromMaterial(emission);
            mat.SetColor("_BaseColor", pigment.gamma);
            mat.SetFloat("_Metallic", metal);
            mat.SetFloat("_Smoothness", gloss);
            mat.SetColor("_EmissionColor", light);
            mat.SetShaderPassEnabled("MotionVectors", true);
        }

        private void AddMist()
        {
            // 一个覆盖全屏的三角形，着色器以相机深度重建雾的高度。它不进入 GLB 或拾取列表。
            var go = Child("Sea mist", transform);
            _triangle = new Mesh
            {
                name = "Mist screen triangle",
                vertices = new[] { new Vector3(-1, -1), new Vector3(3, -1), new Vector3(-1, 3) },
                triangles = new[] { 0, 1, 2 },
                bounds = new Bounds(Vector3.zero, Vector3.one * 40)
            };
            go.AddComponent<MeshFilter>().sharedMesh = _triangle;
            var renderer = go.AddComponent<MeshRenderer>();
            _mist = new Material(Resources.Load<Shader>("NocturneMist"));
            renderer.sharedMaterial = _mist;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void OnDestroy()
        {
            if (_profile != null)
            {
                foreach (var component in _profile.components) CoreUtils.Destroy(component);
                CoreUtils.Destroy(_profile);
            }
            CoreUtils.Destroy(_mist);
            CoreUtils.Destroy(_triangle);
        }
    }
}

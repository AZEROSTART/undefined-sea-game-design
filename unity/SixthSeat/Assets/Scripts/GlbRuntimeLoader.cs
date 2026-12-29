using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using UnityEngine;

namespace MixiangUnity
{
    /// <summary>GLB 中一个带网格的节点（供 CPU 射线拾取与场景构建共用）。</summary>
    public sealed class GlbMeshNode
    {
        public string NodeName;
        public string EngineId;
        public GameObject GameObject;
        public Mesh UnityMesh;
        public Vector3[] Vertices;
        public int[] Indices;
        public Bounds LocalBounds;
        public Vector3 LocalCenter;
        public int TriangleCount;
    }

    public sealed class GlbNodeInfo
    {
        public string Name;
        public string EngineId;
        public int MeshIndex = -1;
        public int CameraIndex = -1;
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
    }

    public sealed class GlbCameraInfo
    {
        public string Name;
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
        public float YfovRadians = 0.7f;
        public float Znear = 0.1f;
        public float Zfar = 1000f;
    }

    public sealed class GlbMaterialInfo
    {
        public string Name;
        public float R = 1f, G = 1f, B = 1f, A = 1f;
        public float Metallic;
        public float Roughness = 0.5f;
        public float EmissiveR, EmissiveG, EmissiveB;
        public string AlphaMode = "OPAQUE";
        public bool DoubleSided = true;
    }

    public sealed class GlbLoadResult
    {
        public readonly List<GlbNodeInfo> Nodes = new List<GlbNodeInfo>();
        public readonly List<GlbCameraInfo> Cameras = new List<GlbCameraInfo>();
        public readonly List<GlbMaterialInfo> Materials = new List<GlbMaterialInfo>();
        public readonly List<GlbMeshNode> MeshNodes = new List<GlbMeshNode>();
        public readonly List<Material> UnityMaterials = new List<Material>();
        public readonly Dictionary<string, GameObject> ObjectsByEngineId = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        public readonly Dictionary<string, GlbMeshNode> MeshByEngineId = new Dictionary<string, GlbMeshNode>(StringComparer.Ordinal);
        public readonly Dictionary<string, GlbMeshNode> MeshByNodeName = new Dictionary<string, GlbMeshNode>(StringComparer.Ordinal);
        public int TotalTriangles;
        public int TotalVertices;
    }

    /// <summary>
    /// 只读的最小 glTF 2.0 二进制（.glb）加载器，面向第六席现有的 sixth.glb：
    /// 仅使用 POSITION / NORMAL / uint16 索引、PBR 因子材质和透视相机，不处理贴图、蒙皮、动画或扩展。
    /// 把 glTF 右手坐标镜像到 Unity 左手坐标（x,y,-z；四元数 -x,-y,z,w），并反转三角形绕序。
    /// 不使用任何第三方 glTF 包，因此工程可离线重建。
    /// </summary>
    public static class GlbRuntimeLoader
    {
        private const uint GlbMagic = 0x46546C67;
        private const uint ChunkJson = 0x4E4F534A;
        private const uint ChunkBin = 0x004E4942;

        public static GlbLoadResult Load(string glbPath, Transform parent)
        {
            var bytes = File.ReadAllBytes(glbPath);
            if (bytes.Length < 20) throw new FormatException("GLB 文件过短：" + glbPath);
            if (BitConverter.ToUInt32(bytes, 0) != GlbMagic) throw new FormatException("GLB magic 不正确");
            var version = BitConverter.ToUInt32(bytes, 4);
            if (version != 2) throw new FormatException("仅支持 glTF 2.0 GLB，实际版本 " + version);
            var total = BitConverter.ToUInt32(bytes, 8);
            var offset = 12;
            byte[] jsonBytes = null;
            byte[] bin = null;
            while (offset + 8 <= total)
            {
                var chunkLen = BitConverter.ToUInt32(bytes, offset);
                var chunkType = BitConverter.ToUInt32(bytes, offset + 4);
                var start = offset + 8;
                if (start + chunkLen > bytes.Length) throw new FormatException("GLB chunk 越界");
                if (chunkType == ChunkJson) jsonBytes = Slice(bytes, start, (int)chunkLen);
                else if (chunkType == ChunkBin) bin = Slice(bytes, start, (int)chunkLen);
                offset = start + (int)chunkLen;
            }
            if (jsonBytes == null) throw new FormatException("GLB 缺少 JSON chunk");
            if (bin == null) throw new FormatException("GLB 缺少 BIN chunk");

            using var doc = JsonDocument.Parse(jsonBytes);
            var root = doc.RootElement;
            var result = new GlbLoadResult();

            // materials
            if (root.TryGetProperty("materials", out var mats))
            {
                foreach (var m in mats.EnumerateArray())
                {
                    var info = new GlbMaterialInfo
                    {
                        Name = GetString(m, "name", "material"),
                        AlphaMode = GetString(m, "alphaMode", "OPAQUE"),
                        DoubleSided = m.TryGetProperty("doubleSided", out var ds) && ds.GetBoolean(),
                    };
                    if (m.TryGetProperty("pbrMetallicRoughness", out var pbr))
                    {
                        if (pbr.TryGetProperty("baseColorFactor", out var bc) && bc.GetArrayLength() >= 3)
                        {
                            info.R = bc[0].GetSingle(); info.G = bc[1].GetSingle(); info.B = bc[2].GetSingle();
                            info.A = bc.GetArrayLength() > 3 ? bc[3].GetSingle() : 1f;
                        }
                        if (pbr.TryGetProperty("metallicFactor", out var mf)) info.Metallic = mf.GetSingle();
                        if (pbr.TryGetProperty("roughnessFactor", out var rf)) info.Roughness = rf.GetSingle();
                    }
                    if (m.TryGetProperty("emissiveFactor", out var em) && em.GetArrayLength() >= 3)
                    {
                        info.EmissiveR = em[0].GetSingle(); info.EmissiveG = em[1].GetSingle(); info.EmissiveB = em[2].GetSingle();
                    }
                    result.Materials.Add(info);
                    result.UnityMaterials.Add(CreateUnityMaterial(info));
                }
            }

            // cameras
            if (root.TryGetProperty("cameras", out var cams))
            {
                foreach (var c in cams.EnumerateArray())
                {
                    var info = new GlbCameraInfo { Name = GetString(c, "name", "camera") };
                    if (c.TryGetProperty("perspective", out var p))
                    {
                        if (p.TryGetProperty("yfov", out var yf)) info.YfovRadians = yf.GetSingle();
                        if (p.TryGetProperty("znear", out var zn)) info.Znear = zn.GetSingle();
                        if (p.TryGetProperty("zfar", out var zf)) info.Zfar = zf.GetSingle();
                    }
                    result.Cameras.Add(info);
                }
            }

            var nodes = root.TryGetProperty("nodes", out var nodesEl) ? nodesEl : default;
            var meshes = root.TryGetProperty("meshes", out var meshesEl) ? meshesEl : default;
            var accessors = root.GetProperty("accessors");
            var views = root.GetProperty("bufferViews");

            var nodeIndex = 0;
            if (nodes.ValueKind == JsonValueKind.Array)
            {
                foreach (var n in nodes.EnumerateArray())
                {
                    var info = new GlbNodeInfo { Name = GetString(n, "name", "node_" + nodeIndex) };
                    if (n.TryGetProperty("extras", out var extras) && extras.ValueKind == JsonValueKind.Object
                        && extras.TryGetProperty("engineId", out var eid) && eid.ValueKind == JsonValueKind.String)
                    {
                        info.EngineId = eid.GetString();
                    }
                    if (n.TryGetProperty("mesh", out var meshEl)) info.MeshIndex = meshEl.GetInt32();
                    if (n.TryGetProperty("camera", out var camEl)) info.CameraIndex = camEl.GetInt32();
                    if (n.TryGetProperty("translation", out var tr) && tr.GetArrayLength() >= 3)
                    {
                        info.Position = GltfToUnity.Position(tr[0].GetDouble(), tr[1].GetDouble(), tr[2].GetDouble());
                    }
                    if (n.TryGetProperty("rotation", out var ro) && ro.GetArrayLength() >= 4)
                    {
                        info.Rotation = GltfToUnity.Quaternion(ro[0].GetDouble(), ro[1].GetDouble(), ro[2].GetDouble(), ro[3].GetDouble());
                    }
                    result.Nodes.Add(info);

                    if (info.MeshIndex >= 0 && meshes.ValueKind == JsonValueKind.Array)
                    {
                        var meshNode = BuildMeshNode(result, info, meshes[info.MeshIndex], root, accessors, views, bin, parent);
                        result.MeshNodes.Add(meshNode);
                        result.TotalTriangles += meshNode.TriangleCount;
                        result.TotalVertices += meshNode.Vertices.Length;
                        if (!string.IsNullOrEmpty(meshNode.NodeName)) result.MeshByNodeName[meshNode.NodeName] = meshNode;
                        if (!string.IsNullOrEmpty(info.EngineId))
                        {
                            result.ObjectsByEngineId[info.EngineId] = meshNode.GameObject;
                            result.MeshByEngineId[info.EngineId] = meshNode;
                        }
                    }
                    nodeIndex += 1;
                }
            }
            return result;
        }

        private static GlbMeshNode BuildMeshNode(GlbLoadResult result, GlbNodeInfo nodeInfo, JsonElement meshEl, JsonElement root,
            JsonElement accessors, JsonElement views, byte[] bin, Transform parent)
        {
            var go = new GameObject(nodeInfo.Name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = nodeInfo.Position;
            go.transform.localRotation = nodeInfo.Rotation;
            go.transform.localScale = Vector3.one;
            if (!string.IsNullOrEmpty(nodeInfo.EngineId)) go.AddComponent<GlbEngineIdTag>().EngineId = nodeInfo.EngineId;

            var allVerts = new List<Vector3>();
            var allNormals = new List<Vector3>();
            var allIndices = new List<int>();
            var subMeshes = new List<List<int>>();
            var materials = new List<Material>();
            var unit = new List<Vector3>();
            var unitN = new List<Vector3>();

            if (meshEl.TryGetProperty("primitives", out var prims))
            {
                foreach (var prim in prims.EnumerateArray())
                {
                    var attrs = prim.GetProperty("attributes");
                    var posAcc = accessors[attrs.GetProperty("POSITION").GetInt32()];
                    var posArr = ReadVec3(posAcc, views, bin);
                    var normArr = attrs.TryGetProperty("NORMAL", out var normIdx) ? ReadVec3(accessors[normIdx.GetInt32()], views, bin) : null;
                    int[] idx;
                    if (prim.TryGetProperty("indices", out var idxEl)) idx = ReadIndices(accessors[idxEl.GetInt32()], views, bin);
                    else { idx = new int[posArr.Length]; for (var i = 0; i < idx.Length; i++) idx[i] = i; }

                    var baseVertex = allVerts.Count;
                    var sub = new List<int>(idx.Length);
                    for (var i = 0; i < posArr.Length; i++)
                    {
                        allVerts.Add(GltfToUnity.Position(posArr[i].x, posArr[i].y, posArr[i].z));
                        allNormals.Add(normArr != null && i < normArr.Length
                            ? GltfToUnity.Direction(normArr[i].x, normArr[i].y, normArr[i].z)
                            : Vector3.up);
                    }
                    // glTF 右手 CCW 正面在镜像到 Unity 左手坐标后，按原索引顺序恰好是 Unity 的 CW 正面；
                    // 不能反转 i1/i2，否则所有正面都会被背面剔除（只保留原顺序）。
                    for (var i = 0; i + 2 < idx.Length; i += 3)
                    {
                        sub.Add(baseVertex + idx[i]);
                        sub.Add(baseVertex + idx[i + 1]);
                        sub.Add(baseVertex + idx[i + 2]);
                    }
                    subMeshes.Add(sub);
                    var matIndex = prim.TryGetProperty("material", out var mi) ? mi.GetInt32() : -1;
                    materials.Add(matIndex >= 0 && matIndex < result.UnityMaterials.Count ? result.UnityMaterials[matIndex] : null);
                }
            }

            // 合并后的索引供 CPU 射线拾取使用（与 submesh 绕序一致，射线命中不区分正反面）。
            foreach (var sub in subMeshes) allIndices.AddRange(sub);

            var mesh = new Mesh { name = nodeInfo.Name + "_mesh" };
            if (allVerts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(allVerts);
            mesh.SetNormals(allNormals);
            mesh.subMeshCount = Math.Max(1, subMeshes.Count);
            for (var s = 0; s < subMeshes.Count; s++) mesh.SetTriangles(subMeshes[s], s, false);
            mesh.RecalculateBounds();

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = materials.ToArray();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var local = new Bounds(mesh.bounds.center, mesh.bounds.size);
            return new GlbMeshNode
            {
                NodeName = nodeInfo.Name,
                EngineId = nodeInfo.EngineId,
                GameObject = go,
                UnityMesh = mesh,
                Vertices = allVerts.ToArray(),
                Indices = allIndices.ToArray(),
                LocalBounds = local,
                LocalCenter = local.center,
                TriangleCount = allIndices.Count / 3,
            };
        }

        private static Vector3[] ReadVec3(JsonElement acc, JsonElement views, byte[] bin)
        {
            var count = acc.GetProperty("count").GetInt32();
            var componentType = acc.GetProperty("componentType").GetInt32();
            if (componentType != 5126) throw new FormatException("仅支持 float32 VEC3 accessor");
            var view = views[acc.GetProperty("bufferView").GetInt32()];
            var baseOffset = view.GetProperty("byteOffset").GetInt32() + (acc.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
            var stride = view.TryGetProperty("byteStride", out var bs) ? bs.GetInt32() : 12;
            var outArr = new Vector3[count];
            for (var i = 0; i < count; i++)
            {
                var o = baseOffset + i * stride;
                outArr[i] = new Vector3(
                    BitConverter.ToSingle(bin, o),
                    BitConverter.ToSingle(bin, o + 4),
                    BitConverter.ToSingle(bin, o + 8));
            }
            return outArr;
        }

        private static int[] ReadIndices(JsonElement acc, JsonElement views, byte[] bin)
        {
            var count = acc.GetProperty("count").GetInt32();
            var componentType = acc.GetProperty("componentType").GetInt32();
            var view = views[acc.GetProperty("bufferView").GetInt32()];
            var baseOffset = view.GetProperty("byteOffset").GetInt32() + (acc.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0);
            var elementSize = componentType == 5125 ? 4 : (componentType == 5123 ? 2 : 1);
            // 索引 bufferView 通常不带 byteStride，此时元素紧密排列；stride=0 会把所有索引读成同一个值导致退化三角形。
            var stride = view.TryGetProperty("byteStride", out var bs) && bs.GetInt32() > 0 ? bs.GetInt32() : elementSize;
            var outArr = new int[count];
            for (var i = 0; i < count; i++)
            {
                var o = baseOffset + i * stride;
                outArr[i] = componentType switch
                {
                    5123 => BitConverter.ToUInt16(bin, o),
                    5125 => (int)BitConverter.ToUInt32(bin, o),
                    5121 => bin[o],
                    _ => throw new FormatException("不支持的索引分量类型：" + componentType),
                };
            }
            return outArr;
        }

        private static Material CreateUnityMaterial(GlbMaterialInfo info)
        {
            var template = Resources.Load<Material>("MixiangLit");
            Material mat;
            if (template != null)
            {
                mat = new Material(template);
            }
            else
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
                mat = new Material(shader);
            }
            mat.name = info.Name;
            var baseColor = new Color(info.R, info.G, info.B, info.A);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_Color", baseColor);
            mat.SetFloat("_Metallic", info.Metallic);
            mat.SetFloat("_Smoothness", Mathf.Clamp01(1f - info.Roughness));
            var emissive = new Color(info.EmissiveR, info.EmissiveG, info.EmissiveB, 1f);
            var hasEmissive = info.EmissiveR > 0.0001f || info.EmissiveG > 0.0001f || info.EmissiveB > 0.0001f;
            mat.SetColor("_EmissionColor", hasEmissive ? emissive : Color.black);
            if (hasEmissive) mat.EnableKeyword("_EMISSION");
            else mat.DisableKeyword("_EMISSION");
            // 现有资产所有材质均为 doubleSided；保持正反面可见，避免镜像绕序造成缺面。
            mat.SetFloat("_Cull", info.DoubleSided ? 0f : 2f);
            if (info.AlphaMode == "BLEND")
            {
                // 对应现有 three3d.js 对 Crystal 透明材质的处理：透明、关闭深度写入、正反面可见。
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetFloat("_Cull", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
                mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
                mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = -1;
            }
            mat.enableInstancing = false;
            return mat;
        }

        private static string GetString(JsonElement el, string name, string fallback)
        {
            return el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : fallback;
        }

        private static byte[] Slice(byte[] src, int start, int len)
        {
            var dst = new byte[len];
            Buffer.BlockCopy(src, start, dst, 0, len);
            return dst;
        }
    }

    /// <summary>glTF（右手，Y 向上，相机看 -Z）到 Unity（左手，Y 向上，相机看 +Z）的镜像换算。</summary>
    public static class GltfToUnity
    {
        public static Vector3 Position(double x, double y, double z) => new Vector3((float)x, (float)y, (float)-z);

        /// <summary>方向/法线只做 z 取反，不做平移。</summary>
        public static Vector3 Direction(double x, double y, double z) => new Vector3((float)x, (float)y, (float)-z);

        /// <summary>镜像共轭 M·R(q)·M 对应四元数 (-x,-y,z,w)。</summary>
        public static Quaternion Quaternion(double x, double y, double z, double w) => new Quaternion((float)-x, (float)-y, (float)z, (float)w);

        public static Vector3 Position(double[] p) => Position(p[0], p[1], p[2]);
        public static Quaternion Quaternion(double[] q) => Quaternion(q[0], q[1], q[2], q[3]);
    }

    public sealed class GlbEngineIdTag : MonoBehaviour
    {
        public string EngineId;
    }
}

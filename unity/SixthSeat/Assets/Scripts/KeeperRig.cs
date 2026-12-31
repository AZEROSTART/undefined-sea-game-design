using System.IO;
using UnityEngine;

namespace MixiangUnity
{
    // The original GLB is one combined mesh per person. Keep the draw calls,
    // material slots and CPU picking triangles by posing that mesh in place.
    internal sealed class KeeperRig
    {
        private const int Keys = 10; // bind, eight reach samples, raised
        private readonly GlbMeshNode _node;
        private readonly Vector3 _neck;
        private readonly Vector3[] _rest, _restNormals, _normals;
        private readonly byte[] _groups;
        private readonly float[] _chest, _shoulder;
        private readonly Vector3[] _positions, _directions;

        public KeeperRig(BinaryReader input, GlbMeshNode node)
        {
            _node = node;
            var mesh = node.UnityMesh;
            var count = input.ReadInt32();
            if (count != node.Vertices.Length)
                throw new InvalidDataException("Keeper rig and mesh differ: " + node.NodeName);
            _neck = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
            _rest = mesh.vertices;
            _restNormals = mesh.normals;
            _normals = mesh.normals;
            _groups = input.ReadBytes(count);
            _chest = new float[count];
            int armCount = 0;
            for (int i = 0; i < count; ++i)
            {
                if (_groups[i] >= 3) ++armCount;
                _chest[i] = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.33f, 2.07f, _rest[i].y));
            }
            _shoulder = new float[armCount];
            _positions = new Vector3[armCount * Keys];
            _directions = new Vector3[armCount * Keys];
            int arm = 0;
            for (int i = 0; i < count; ++i)
            {
                if (_groups[i] < 3) continue;
                int start = arm * Keys;
                _shoulder[arm++] = input.ReadByte() / 255f;
                _positions[start] = _rest[i];
                _directions[start] = _restNormals[i];
                for (int k = 1; k < Keys; ++k)
                {
                    var p = new Vector3(input.ReadInt16(), input.ReadInt16(), input.ReadInt16());
                    var n = new Vector3(input.ReadInt16(), input.ReadInt16(), input.ReadInt16());
                    _positions[start+k] = p * .0001f;
                    _directions[start+k] = n / 32767f;
                    // Rigid wrist-to-handle lock, including sub-millimetre bake rounding.
                    if (k == Keys-1 && _groups[i] >= 4)
                    {
                        _positions[start+k] = _positions[start+k-1] + Vector3.up * (float)PoseMath.RaiseLift;
                        _directions[start+k] = _directions[start+k-1];
                    }
                }
            }
            mesh.MarkDynamic();
        }

        public void Pose(Vector3 chest, Quaternion head, float reach, float lift)
        {
            float phase = reach * 8 + lift;
            int key = Mathf.Min(8, (int)phase);
            float blend = phase - key;
            int arm = 0;
            var vertices = _node.Vertices;
            var neck = _neck + chest;
            for (int i = 0; i < vertices.Length; ++i)
            {
                switch (_groups[i])
                {
                    case 0: // lower garment and invitation hand
                        break;
                    case 1:
                        vertices[i] = _rest[i] + chest * _chest[i];
                        break;
                    case 2:
                        vertices[i] = neck + head * (_rest[i] - _neck);
                        _normals[i] = head * _restNormals[i];
                        break;
                    default:
                        int j = arm * Keys + key;
                        vertices[i] = Vector3.LerpUnclamped(_positions[j], _positions[j+1], blend)
                                      + chest * _shoulder[arm++];
                        _normals[i] = Vector3.LerpUnclamped(_directions[j], _directions[j+1], blend);
                        break;
                }
            }
            var mesh = _node.UnityMesh;
            mesh.SetVertices(vertices);
            mesh.SetNormals(_normals);
            _node.LocalBounds = mesh.bounds;
            _node.LocalCenter = mesh.bounds.center;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using Mixiang.Rules;

namespace MixiangUnity
{
    public sealed class ManifestNode
    {
        public string NodeName;
        public string Id;
        public double[] Position;
        public double[] RotationXYZW;
        public double[] Rest;
        public double[] Min;
        public double[] Max;
        public string[] Parts;
    }

    /// <summary>只读加载 nodes.json：节点名 → 引擎 id、初始位置、旋转、rest 与局部包围盒。</summary>
    public sealed class ManifestData
    {
        public readonly Dictionary<string, ManifestNode> ByNodeName = new Dictionary<string, ManifestNode>(StringComparer.Ordinal);
        public readonly Dictionary<string, ManifestNode> ById = new Dictionary<string, ManifestNode>(StringComparer.Ordinal);

        public static ManifestData Load(string nodesJsonPath)
        {
            var root = JsonNode.Parse(File.ReadAllText(nodesJsonPath)) as JsonObject
                ?? throw new FormatException("nodes.json 顶层不是对象");
            var nodes = root["nodes"] as JsonObject ?? throw new FormatException("nodes.json 缺少 nodes");
            var data = new ManifestData();
            foreach (var kv in nodes)
            {
                if (kv.Value is not JsonObject spec) continue;
                var id = spec["id"]?.GetValue<string>();
                var node = new ManifestNode
                {
                    NodeName = kv.Key,
                    Id = id ?? string.Empty,
                    Position = ReadArray(spec["position"]),
                    RotationXYZW = ReadArray(spec["rotationXYZW"]),
                    Rest = spec["rest"] != null ? ReadArray(spec["rest"]) : ReadArray(spec["position"]),
                    Min = spec["min"] != null ? ReadArray(spec["min"]) : null,
                    Max = spec["max"] != null ? ReadArray(spec["max"]) : null,
                    Parts = spec["parts"] is JsonArray parts ? ReadStrings(parts) : Array.Empty<string>(),
                };
                data.ByNodeName[kv.Key] = node;
                if (!string.IsNullOrEmpty(id)) data.ById[id] = node;
            }
            return data;
        }

        private static double[] ReadArray(JsonNode node)
        {
            if (node is not JsonArray arr) return Array.Empty<double>();
            var result = new double[arr.Count];
            for (var i = 0; i < arr.Count; i++) result[i] = arr[i]!.GetValue<double>();
            return result;
        }

        private static string[] ReadStrings(JsonArray arr)
        {
            var result = new string[arr.Count];
            for (var i = 0; i < arr.Count; i++) result[i] = arr[i]!.GetValue<string>();
            return result;
        }
    }

    public sealed class GameAssets
    {
        public string Dir;
        public string GlbPath;
        public string NodesPath;
        public string FixturePath;
        public ManifestData Manifest;
        public JsonObject Fixture;
        public WorldState InitialWorld;
        public EngineConfig EngineConfig;
        public int FixtureVersion;
        public int FixtureSeed;

        public static GameAssets Load(string streamingMixiangDir, string overrideDir = null)
        {
            var dir = string.IsNullOrEmpty(overrideDir) ? streamingMixiangDir : overrideDir;
            var assets = new GameAssets
            {
                Dir = dir,
                GlbPath = Path.Combine(dir, "sixth.glb"),
                NodesPath = Path.Combine(dir, "nodes.json"),
                FixturePath = Path.Combine(dir, "replay-suite.json"),
            };
            foreach (var p in new[] { assets.GlbPath, assets.NodesPath, assets.FixturePath })
            {
                if (!File.Exists(p)) throw new FileNotFoundException("缺少运行时资源：" + p, p);
            }
            assets.Manifest = ManifestData.Load(assets.NodesPath);
            assets.Fixture = JsonNode.Parse(File.ReadAllText(assets.FixturePath)) as JsonObject
                ?? throw new FormatException("replay-suite.json 顶层不是对象");
            var initial = assets.Fixture["initialWorld"] as JsonObject
                ?? throw new FormatException("夹具缺少 initialWorld");
            assets.InitialWorld = WorldState.FromJson(initial);

            // 读取夹具声明的版本/种子/上限，并用真实引擎配置核对（默认值一致时直接使用真实 EngineConfig）。
            var cfgNode = assets.Fixture["engineConfig"] as JsonObject;
            assets.FixtureVersion = cfgNode?["version"]?.GetValue<int>() ?? 1;
            assets.FixtureSeed = cfgNode?["seed"]?.GetValue<int>() ?? 20261229;
            var cfg = new EngineConfig();
            var limits = cfgNode?["limits"] as JsonObject;
            if (cfg.Version != assets.FixtureVersion || cfg.Seed != assets.FixtureSeed
                || (limits != null && (limits["maxSteps"]?.GetValue<int>() ?? 64) != cfg.Limits.MaxSteps
                    || (limits["maxBindingsPerRule"]?.GetValue<int>() ?? 32) != cfg.Limits.MaxBindingsPerRule
                    || (limits["maxQueue"]?.GetValue<int>() ?? 128) != cfg.Limits.MaxQueue))
            {
                throw new FormatException("夹具 engineConfig 与 Mixiang.Rules 默认 EngineConfig 不一致，请同步配置桥接");
            }
            assets.EngineConfig = cfg;
            return assets;
        }
    }
}

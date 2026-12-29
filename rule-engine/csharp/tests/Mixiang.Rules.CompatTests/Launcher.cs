using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;

namespace Mixiang.Rules.Compat;

internal static class Launcher
{
    private static readonly string[] ClosureAssemblies =
    {
        "Mixiang.Rules",
        "Microsoft.Bcl.AsyncInterfaces",
        "System.Runtime.CompilerServices.Unsafe",
        "System.Text.Encodings.Web",
        "System.Text.Json",
    };

    private static readonly string[] FrameworkProvidedAssemblies =
    {
        "netstandard",
        "System.Buffers",
        "System.Memory",
        "System.Numerics.Vectors",
        "System.Threading.Tasks.Extensions",
    };

    private static string FindClosureDir()
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 10 && dir is not null; i++)
        {
            foreach (var configuration in new[] { "Release", "Debug" })
            {
                var candidate = Path.Combine(dir, "src", "Mixiang.Rules", "bin", configuration, "netstandard2.1");
                if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "Mixiang.Rules.dll"))) return candidate;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new DirectoryNotFoundException("找不到 src/Mixiang.Rules/bin/<Configuration>/netstandard2.1 兼容产物目录");
    }

    private static int Main(string[] args)
    {
        var closureDir = FindClosureDir();
        var passThrough = args;
        if (args.Length >= 2 && args[0] == "--closure")
        {
            closureDir = Path.GetFullPath(args[1]);
            passThrough = args[2..];
        }

        var actualDlls = Directory.GetFiles(closureDir, "*.dll")
            .Select(Path.GetFileName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var expectedDlls = ClosureAssemblies
            .Select(name => name + ".dll")
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        if (!actualDlls.SequenceEqual(expectedDlls, StringComparer.Ordinal))
        {
            Console.Error.WriteLine($"闭包目录 DLL 集合不符：actual=[{string.Join(", ", actualDlls)}] expected=[{string.Join(", ", expectedDlls)}]");
            return 2;
        }

        var closure = ClosureAssemblies.ToDictionary(
            name => name,
            name => Path.Combine(closureDir, name + ".dll"),
            StringComparer.Ordinal);
        var alc = new ClosureLoadContext(closure);
        var self = typeof(Launcher).Assembly.Location;
        var testAssembly = alc.LoadFromAssemblyPath(self);
        var program = testAssembly.GetType("Mixiang.Rules.Tests.Program", throwOnError: true)!;
        var main = program.GetMethod("Main", BindingFlags.Static | BindingFlags.NonPublic)!;
        var exit = (int)main.Invoke(null, new object[] { passThrough })!;

        Console.WriteLine();
        Console.WriteLine($"compat-closure-dir: {closureDir}");
        Console.WriteLine("compat-load (custom AssemblyLoadContext; only closure --System.Text.Json from netstandard2.0 asset):");
        foreach (var asm in alc.Assemblies.OrderBy(a => a.GetName().Name, StringComparer.Ordinal))
        {
            var name = asm.GetName().Name ?? "?";
            if (name == "Mixiang.Rules.CompatTests") continue;
            Console.WriteLine($"  {Describe(asm)}");
        }

        var jsonAsm = alc.Assemblies.Single(a => a.GetName().Name == "System.Text.Json");
        var defaultJson = AssemblyLoadContext.Default.Assemblies
            .Where(a => a.GetName().Name == "System.Text.Json")
            .Select(Describe)
            .ToArray();
        Console.WriteLine($"  default-context System.Text.Json count={defaultJson.Length} [{string.Join("; ", defaultJson)}]");

        foreach (var name in FrameworkProvidedAssemblies)
        {
            var found = AssemblyLoadContext.Default.Assemblies
                .Where(a => a.GetName().Name == name)
                .Select(Describe)
                .ToArray();
            Console.WriteLine($"  framework-provided {name}: count={found.Length} [{string.Join("; ", found)}]");
        }

        var rulesAsm = alc.Assemblies.Single(a => a.GetName().Name == "Mixiang.Rules");
        var rulesTfm = rulesAsm.GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>()?.FrameworkName;
        var checks = new (string Name, bool Ok)[]
        {
            ("closure-dll-set-exact", actualDlls.SequenceEqual(expectedDlls, StringComparer.Ordinal)),
            ("rules-loaded-from-closure", rulesAsm.Location == closure["Mixiang.Rules"]),
            ("rules-targets-netstandard2.1", rulesTfm == ".NETStandard,Version=v2.1"),
            ("json-loaded-from-closure", jsonAsm.Location == closure["System.Text.Json"]),
            ("json-assembly-version-8.0.0.0", jsonAsm.GetName().Version?.ToString() == "8.0.0.0"),
            ("default-context-json-not-loaded", defaultJson.Length == 0),
        };
        var ok = exit == 0;
        Console.WriteLine("compat-checks:");
        foreach (var check in checks)
        {
            Console.WriteLine($"  {(check.Ok ? "PASS" : "FAIL")} {check.Name}");
            ok &= check.Ok;
        }
        Console.WriteLine($"  compat-load-ok={ok} tests-exit={exit}");
        return ok ? 0 : 1;
    }

    private static string Describe(Assembly asm)
    {
        var name = asm.GetName().Name ?? "?";
        var location = asm.Location;
        var tfm = asm.GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>()?.FrameworkName ?? "-";
        var version = asm.GetName().Version?.ToString() ?? "-";
        var fileVersion = location.Length > 0 && File.Exists(location)
            ? FileVersionInfo.GetVersionInfo(location).FileVersion ?? "-"
            : "-";
        var hash = location.Length > 0 && File.Exists(location)
            ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(location))).ToLowerInvariant()
            : "-";
        return $"{name} asmVersion={version} fileVersion={fileVersion} tfm={tfm} path={location} sha256={hash}";
    }

    private sealed class ClosureLoadContext : AssemblyLoadContext
    {
        private readonly Dictionary<string, string> _map;

        public ClosureLoadContext(Dictionary<string, string> map) : base("MixiangCompat", isCollectible: false)
        {
            _map = map;
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is not null && _map.TryGetValue(assemblyName.Name, out var path))
            {
                return LoadFromAssemblyPath(path);
            }
            return null;
        }
    }
}

using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace Mixiang.Rules.Compat;

internal static class Launcher
{
    private const string CoreFileName = "Mixiang.Rules.dll";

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

    private static readonly ExpectedPackage[] ExpectedPackages =
    {
        new("System.Text.Json", "lib/netstandard2.0/System.Text.Json.dll", ".NETStandard,Version=v2.0"),
        new("System.Text.Encodings.Web", "lib/netstandard2.0/System.Text.Encodings.Web.dll", ".NETStandard,Version=v2.0"),
        new("Microsoft.Bcl.AsyncInterfaces", "lib/netstandard2.1/Microsoft.Bcl.AsyncInterfaces.dll", ".NETStandard,Version=v2.1"),
        new("System.Runtime.CompilerServices.Unsafe", "lib/netstandard2.0/System.Runtime.CompilerServices.Unsafe.dll", null),
    };

    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var closureOverride = (string?)null;
        var validateOnly = false;
        var passThrough = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--closure" && i + 1 < args.Length)
            {
                closureOverride = Path.GetFullPath(args[++i]);
            }
            else if (args[i] == "--validate-only")
            {
                validateOnly = true;
            }
            else
            {
                passThrough.Add(args[i]);
            }
        }

        string csharpRoot;
        try
        {
            csharpRoot = FindCSharpRoot();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"compat-setup-error: {ex.Message}");
            return 2;
        }
        var closureDir = closureOverride ?? FindClosureDir(csharpRoot);

        var preflight = new List<Check>();
        List<ResolvedPackage>? packages = null;
        try
        {
            packages = ResolveExpectedPackages(csharpRoot, preflight);
        }
        catch (Exception ex)
        {
            preflight.Add(new Check("lock-assets-graph", false, $"无法读取锁文件/还原资产/包缓存: {ex.Message}"));
        }

        var actualDlls = Directory.Exists(closureDir)
            ? Directory.GetFiles(closureDir, "*.dll").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray()
            : Array.Empty<string?>();
        var expectedClosureDlls = new[] { CoreFileName }
            .Concat(ExpectedPackages.Select(p => Path.GetFileName(p.AssetRelativePath)))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        var closureSetOk = actualDlls.SequenceEqual(expectedClosureDlls, StringComparer.Ordinal);
        var frameworkExtras = actualDlls
            .Where(n => n is not null && FrameworkProvidedAssemblies.Contains(Path.GetFileNameWithoutExtension(n), StringComparer.Ordinal))
            .ToArray();
        var closureSetDetail = $"expected=[{string.Join(", ", expectedClosureDlls)}] actual=[{string.Join(", ", actualDlls)}]";
        if (frameworkExtras.Length > 0)
        {
            closureSetDetail += $" 夹带框架提供项=[{string.Join(", ", frameworkExtras)}]";
        }
        preflight.Add(new Check("closure-dll-set-exact", closureSetOk, closureSetDetail));

        if (packages is not null)
        {
            CheckClosureAssets(closureDir, packages, preflight);
        }

        PrintChecks("compat-preflight", preflight);
        var preflightOk = preflight.All(c => c.Ok);
        Console.WriteLine($"compat-preflight-ok={preflightOk}");
        if (!preflightOk)
        {
            return closureSetOk ? 1 : 2;
        }
        if (validateOnly)
        {
            return 0;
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
        var exit = (int)main.Invoke(null, new object[] { passThrough.ToArray() })!;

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

        var post = new List<Check>();
        var rulesAsm = alc.Assemblies.Single(a => a.GetName().Name == "Mixiang.Rules");
        var rulesTfm = rulesAsm.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
        post.Add(new Check("rules-loaded-from-closure", rulesAsm.Location == closure["Mixiang.Rules"], $"actual={rulesAsm.Location}"));
        post.Add(new Check("rules-targets-netstandard2.1", rulesTfm == ".NETStandard,Version=v2.1", $"actual={rulesTfm ?? "<none>"}"));
        post.Add(new Check("json-loaded-from-closure", jsonAsm.Location == closure["System.Text.Json"], $"actual={jsonAsm.Location}"));
        post.Add(new Check("json-assembly-version-8.0.0.0", jsonAsm.GetName().Version?.ToString() == "8.0.0.0", $"actual={jsonAsm.GetName().Version}"));
        post.Add(new Check("default-context-json-not-loaded", defaultJson.Length == 0, $"count={defaultJson.Length}"));

        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        var hostMajor = typeof(object).Assembly.GetName().Version?.Major ?? 10;
        var expectedHostTfm = $".NETCoreApp,Version=v{hostMajor}.0";
        foreach (var name in FrameworkProvidedAssemblies)
        {
            var found = AssemblyLoadContext.Default.Assemblies.Where(a => a.GetName().Name == name).ToArray();
            var asm = found.Length == 1 ? found[0] : null;
            var expectedVersion = name == "netstandard" ? new Version(2, 1, 0, 0) : new Version(hostMajor, 0, 0, 0);
            var version = asm?.GetName().Version;
            var tfm = asm?.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName;
            var path = asm?.Location ?? "-";
            var inRuntimeDir = asm is not null && string.Equals(Path.GetDirectoryName(asm.Location), runtimeDir, StringComparison.Ordinal);
            var inCustomAlc = alc.Assemblies.Any(a => a.GetName().Name == name);
            var frameworkOk = found.Length == 1 && inRuntimeDir && version == expectedVersion && tfm == expectedHostTfm && !inCustomAlc;
            post.Add(new Check(
                $"framework-provided:{name}",
                frameworkOk,
                $"count={found.Length} path={path} runtimeDir={runtimeDir} version={version?.ToString() ?? "<none>"} expectedVersion={expectedVersion} tfm={tfm ?? "<none>"} expectedTfm={expectedHostTfm} customAlcCopies={inCustomAlc}"));
            Console.WriteLine($"  framework-provided {name}: count={found.Length} [{string.Join("; ", found.Select(Describe))}]");
        }

        var expectedAlcNames = ClosureAssemblies
            .Append(testAssembly.GetName().Name ?? string.Empty)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        var actualAlcNames = alc.Assemblies.Select(a => a.GetName().Name ?? "?").OrderBy(n => n, StringComparer.Ordinal).ToArray();
        post.Add(new Check(
            "custom-context-load-set-exact",
            actualAlcNames.SequenceEqual(expectedAlcNames, StringComparer.Ordinal),
            $"expected=[{string.Join(", ", expectedAlcNames)}] actual=[{string.Join(", ", actualAlcNames)}]"));

        PrintChecks("compat-checks", post);
        var ok = exit == 0 && post.All(c => c.Ok);

        var negative = RunNegativeChecks(closureDir, packages!, runtimeDir);
        PrintChecks("compat-negative-checks", negative);
        ok &= negative.All(c => c.Ok);

        Console.WriteLine($"  compat-load-ok={ok} tests-exit={exit}");
        return ok ? 0 : 1;
    }

    private static string FindCSharpRoot()
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 12 && dir is not null; i++)
        {
            if (File.Exists(Path.Combine(dir, "src", "Mixiang.Rules", "Mixiang.Rules.csproj"))) return dir;
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new DirectoryNotFoundException("找不到 rule-engine/csharp 根目录（应包含 src/Mixiang.Rules/Mixiang.Rules.csproj）");
    }

    private static string FindClosureDir(string csharpRoot)
    {
        var baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var configuration = Path.GetFileName(Directory.GetParent(baseDir)?.FullName ?? string.Empty);
        if (string.IsNullOrEmpty(configuration) || configuration == "bin") configuration = "Release";
        var preferred = Path.Combine(csharpRoot, "src", "Mixiang.Rules", "bin", configuration, "netstandard2.1");
        if (Directory.Exists(preferred) && File.Exists(Path.Combine(preferred, CoreFileName))) return preferred;
        foreach (var fallback in new[] { "Release", "Debug" })
        {
            var candidate = Path.Combine(csharpRoot, "src", "Mixiang.Rules", "bin", fallback, "netstandard2.1");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, CoreFileName))) return candidate;
        }
        throw new DirectoryNotFoundException($"找不到 src/Mixiang.Rules/bin/{(configuration)}/netstandard2.1 兼容产物目录");
    }

    private static List<ResolvedPackage> ResolveExpectedPackages(string csharpRoot, List<Check> checks)
    {
        var rulesProjectDir = Path.Combine(csharpRoot, "src", "Mixiang.Rules");
        var lockPath = Path.Combine(rulesProjectDir, "packages.lock.json");
        var assetsPath = Path.Combine(rulesProjectDir, "obj", "project.assets.json");
        if (!File.Exists(lockPath)) throw new FileNotFoundException($"找不到锁文件: {lockPath}");
        if (!File.Exists(assetsPath)) throw new FileNotFoundException($"找不到 project.assets.json（先执行 restore/build）: {assetsPath}");

        var lockRoot = MiniJson.ParseObjectFile(lockPath);
        var assets = MiniJson.ParseObjectFile(assetsPath);
        var lockDependencies = AsObject(lockRoot["dependencies"], "packages.lock.json dependencies");
        var lockNs = AsObject(lockDependencies[".NETStandard,Version=v2.1"], "lock .NETStandard,Version=v2.1");
        var lockNet10 = AsObject(lockDependencies["net10.0"], "lock net10.0");
        var targets = AsObject(assets["targets"], "project.assets.json targets");
        var ns21 = AsObject(targets["netstandard2.1"], "assets targets.netstandard2.1");
        var net10 = AsObject(targets["net10.0"], "assets targets.net10.0");
        var libraries = AsObject(assets["libraries"], "project.assets.json libraries");
        var packageFolders = AsObject(assets["packageFolders"], "project.assets.json packageFolders");

        var expectedIds = ExpectedPackages.Select(p => p.Id).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var ns21Keys = ns21.Keys.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var lockNsKeys = lockNs.Keys.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var lockNet10Keys = lockNet10.Keys.OrderBy(n => n, StringComparer.Ordinal).ToArray();
        var assetsNet10Keys = net10.Keys.OrderBy(n => n, StringComparer.Ordinal).ToArray();

        var graphErrors = new List<string>();
        if (!lockNsKeys.SequenceEqual(expectedIds, StringComparer.Ordinal))
            graphErrors.Add($"lock netstandard2.1 packages=[{string.Join(", ", lockNsKeys)}] expected=[{string.Join(", ", expectedIds)}]");
        if (lockNet10Keys.Length != 0) graphErrors.Add($"lock net10.0 not empty=[{string.Join(", ", lockNet10Keys)}]");
        if (assetsNet10Keys.Length != 0) graphErrors.Add($"assets net10.0 target not empty=[{string.Join(", ", assetsNet10Keys)}]");

        var resolved = new List<ResolvedPackage>();
        foreach (var spec in ExpectedPackages)
        {
            var key = ns21Keys.SingleOrDefault(k => k.StartsWith(spec.Id + "/", StringComparison.Ordinal));
            if (key is null)
            {
                graphErrors.Add($"assets 缺少包 {spec.Id}");
                continue;
            }
            var version = key[(spec.Id.Length + 1)..];
            var lib = AsObject(libraries[key], $"libraries[{key}]");
            var libPath = AsString(lib["path"], $"libraries[{key}].path");
            var libSha512 = AsString(lib["sha512"], $"libraries[{key}].sha512");
            var lockEntry = AsObject(lockNs[spec.Id], $"lock[{spec.Id}]");
            var lockResolved = AsString(lockEntry["resolved"], $"lock[{spec.Id}].resolved");
            var lockHash = AsString(lockEntry["contentHash"], $"lock[{spec.Id}].contentHash");
            if (lockResolved != version) graphErrors.Add($"lock {spec.Id} resolved={lockResolved} assets={version}");
            if (lockHash != libSha512) graphErrors.Add($"lock {spec.Id} contentHash 与 assets sha512 不一致");
            var pkg = AsObject(ns21[key], $"assets targets[{key}]");
            var runtime = AsObject(pkg["runtime"], $"assets targets[{key}].runtime");
            var runtimeKeys = runtime.Keys.OrderBy(n => n, StringComparer.Ordinal).ToArray();
            var expectedRuntimeKeys = new[] { spec.AssetRelativePath };
            if (!runtimeKeys.SequenceEqual(expectedRuntimeKeys, StringComparer.Ordinal))
                graphErrors.Add($"assets {spec.Id} runtime assets=[{string.Join(", ", runtimeKeys)}] expected=[{spec.AssetRelativePath}]");
            resolved.Add(new ResolvedPackage(spec, version, libPath, lockHash));
        }
        var extraNs21 = ns21Keys.Where(k => !ExpectedPackages.Any(p => k.StartsWith(p.Id + "/", StringComparison.Ordinal))).ToArray();
        if (extraNs21.Length > 0) graphErrors.Add($"assets netstandard2.1 包含多余包=[{string.Join(", ", extraNs21)}]");
        var frameworkPackages = ns21Keys
            .Select(k => k[..k.IndexOf('/')])
            .Where(id => FrameworkProvidedAssemblies.Contains(id, StringComparer.Ordinal))
            .ToArray();
        if (frameworkPackages.Length > 0) graphErrors.Add($"assets netstandard2.1 误夹带框架提供包=[{string.Join(", ", frameworkPackages)}]");
        checks.Add(new Check(
            "lock-matches-assets",
            graphErrors.Count == 0,
            graphErrors.Count == 0
                ? $"lock netstandard2.1 = 4 packages ({string.Join(", ", resolved.Select(r => $"{r.Spec.Id} {r.Version}"))}); net10.0 与 assets net10.0 均为空"
                : string.Join("; ", graphErrors)));

        if (resolved.Count != ExpectedPackages.Length) return resolved;

        var assetErrors = new List<string>();
        var packageRoot = ResolvePackageRoot(packageFolders, resolved);
        if (packageRoot is null)
        {
            assetErrors.Add("找不到同时包含 4 个 NuGet 运行时资产的包缓存目录（检查 NUGET_PACKAGES / packageFolders）");
        }
        else
        {
            for (var i = 0; i < resolved.Count; i++)
            {
                var pkg = resolved[i];
                var cachePath = Path.GetFullPath(Path.Combine(packageRoot, pkg.LibraryPath, pkg.Spec.AssetRelativePath.Replace('/', Path.DirectorySeparatorChar)));
                if (!File.Exists(cachePath))
                {
                    assetErrors.Add($"{pkg.Spec.Id} 缓存资产不存在: {cachePath}");
                    continue;
                }
                resolved[i] = pkg with { CacheAssetPath = cachePath };
            }
        }
        checks.Add(new Check(
            "assets-runtime-asset-paths",
            assetErrors.Count == 0,
            assetErrors.Count == 0
                ? string.Join("; ", resolved.Select(r => $"{r.Spec.Id} {r.Version} -> {r.Spec.AssetRelativePath}"))
                : string.Join("; ", assetErrors)));
        return resolved;
    }

    private static string? ResolvePackageRoot(Dictionary<string, object?> packageFolders, List<ResolvedPackage> packages)
    {
        var candidates = new List<string>();
        var envNuget = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (!string.IsNullOrWhiteSpace(envNuget)) candidates.Add(envNuget);
        candidates.AddRange(packageFolders.Keys);
        foreach (var root in candidates.Where(Directory.Exists).Distinct(StringComparer.Ordinal))
        {
            if (packages.All(p => File.Exists(Path.Combine(root, p.LibraryPath, p.Spec.AssetRelativePath.Replace('/', Path.DirectorySeparatorChar)))))
            {
                return Path.GetFullPath(root);
            }
        }
        return null;
    }

    private static void CheckClosureAssets(string closureDir, List<ResolvedPackage> packages, List<Check> checks)
    {
        var corePath = Path.Combine(closureDir, CoreFileName);
        var coreTfm = File.Exists(corePath) ? ReadTargetFramework(corePath) : null;
        var coreDetail = $"expected=.NETStandard,Version=v2.1 actual={(coreTfm ?? "<missing-or-none>")} path={corePath}";
        checks.Add(new Check("closure-tfm:Mixiang.Rules", File.Exists(corePath) && coreTfm == ".NETStandard,Version=v2.1", coreDetail));

        foreach (var pkg in packages)
        {
            var fileName = Path.GetFileName(pkg.Spec.AssetRelativePath);
            var assemblyName = Path.GetFileNameWithoutExtension(fileName);
            var closurePath = Path.Combine(closureDir, fileName);
            var cachePath = pkg.CacheAssetPath;
            if (!File.Exists(closurePath))
            {
                checks.Add(new Check($"closure-sha256:{pkg.Spec.Id}", false, $"闭包缺少文件: {closurePath}"));
            }
            else if (!File.Exists(cachePath))
            {
                checks.Add(new Check($"closure-sha256:{pkg.Spec.Id}", false, $"NuGet 缓存资产不存在: {cachePath}"));
            }
            else
            {
                var expectedHash = Sha256File(cachePath);
                var actualHash = Sha256File(closurePath);
                checks.Add(new Check(
                    $"closure-sha256:{pkg.Spec.Id}",
                    actualHash == expectedHash,
                    $"expected(cache)={expectedHash} actual(closure)={actualHash} cacheAsset={cachePath}"));
            }

            var actualTfm = File.Exists(closurePath) ? ReadTargetFramework(closurePath) : null;
            var expectedTfmText = pkg.Spec.ExpectedTfm ?? "<none>";
            var actualTfmText = actualTfm ?? "<none>";
            checks.Add(new Check(
                $"closure-tfm:{pkg.Spec.Id}",
                File.Exists(closurePath) && actualTfm == pkg.Spec.ExpectedTfm,
                $"expected={expectedTfmText} actual={actualTfmText} path={closurePath}"));
        }
    }

    private static List<Check> RunNegativeChecks(string closureDir, List<ResolvedPackage> packages, string runtimeDir)
    {
        var checks = new List<Check>();
        foreach (var target in new[] { "System.Text.Json", "System.Text.Encodings.Web" })
        {
            var pkg = packages.Single(p => p.Spec.Id == target);
            var fileName = Path.GetFileName(pkg.Spec.AssetRelativePath);
            // cachePath = <root>/<id>/<version>/lib/netstandard2.0/<file>
            var packageDir = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(pkg.CacheAssetPath)))!;
            var net8Asset = Path.Combine(packageDir, "lib", "net8.0", fileName);
            string? tempDir = null;
            try
            {
                if (!File.Exists(net8Asset))
                {
                    checks.Add(new Check($"negative-net8-asset:{target}", false, $"NuGet 包内缺少同版本 net8.0 资产: {net8Asset}"));
                    continue;
                }
                var baselineVersion = AssemblyName.GetAssemblyName(pkg.CacheAssetPath).Version;
                var net8Version = AssemblyName.GetAssemblyName(net8Asset).Version;
                var baselineHash = Sha256File(pkg.CacheAssetPath);
                var net8Hash = Sha256File(net8Asset);
                var net8Tfm = ReadTargetFramework(net8Asset) ?? "<none>";
                if (baselineVersion != net8Version || baselineHash == net8Hash)
                {
                    checks.Add(new Check(
                        $"negative-net8-asset:{target}",
                        false,
                        $"net8 资产不是同版本不同目标: baselineVersion={baselineVersion} net8Version={net8Version} baselineHash={baselineHash} net8Hash={net8Hash}"));
                    continue;
                }
                tempDir = Directory.CreateTempSubdirectory("mixiang-compat-neg-").FullName;
                foreach (var src in Directory.GetFiles(closureDir, "*.dll"))
                {
                    File.Copy(src, Path.Combine(tempDir, Path.GetFileName(src)), overwrite: true);
                }
                File.Copy(net8Asset, Path.Combine(tempDir, fileName), overwrite: true);
                var child = RunChildValidation(tempDir);
                var expectedTfm = pkg.Spec.ExpectedTfm!;
                var ok = child.ExitCode != 0
                    && child.Output.Contains($"FAIL closure-tfm:{target}", StringComparison.Ordinal)
                    && child.Output.Contains($"expected={expectedTfm}", StringComparison.Ordinal)
                    && child.Output.Contains($"actual={net8Tfm}", StringComparison.Ordinal)
                    && child.Output.Contains($"FAIL closure-sha256:{target}", StringComparison.Ordinal)
                    && child.Output.Contains("compat-preflight-ok=False", StringComparison.Ordinal)
                    && !child.Output.Contains("compat-load-ok=True", StringComparison.Ordinal);
                checks.Add(new Check(
                    $"negative-net8-asset:{target}",
                    ok,
                    $"child-exit={child.ExitCode} failed=[closure-tfm:{target}, closure-sha256:{target}] assemblyVersion={net8Version} expectedTfm={expectedTfm} actualTfm={net8Tfm} asset=lib/net8.0/{fileName}"));
            }
            catch (Exception ex)
            {
                checks.Add(new Check($"negative-net8-asset:{target}", false, $"负例执行失败: {ex.GetType().Name}: {ex.Message}"));
            }
            finally
            {
                if (tempDir is not null && Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
            }
        }

        string? extraDir = null;
        try
        {
            var frameworkMemory = Path.Combine(runtimeDir, "System.Memory.dll");
            if (!File.Exists(frameworkMemory))
            {
                checks.Add(new Check("negative-framework-provided-extra:System.Memory", false, $"共享框架缺少 System.Memory.dll: {frameworkMemory}"));
            }
            else
            {
                extraDir = Directory.CreateTempSubdirectory("mixiang-compat-neg-fw-").FullName;
                foreach (var src in Directory.GetFiles(closureDir, "*.dll"))
                {
                    File.Copy(src, Path.Combine(extraDir, Path.GetFileName(src)), overwrite: true);
                }
                File.Copy(frameworkMemory, Path.Combine(extraDir, "System.Memory.dll"), overwrite: true);
                var child = RunChildValidation(extraDir);
                var ok = child.ExitCode != 0
                    && child.Output.Contains("FAIL closure-dll-set-exact", StringComparison.Ordinal)
                    && child.Output.Contains("System.Memory.dll", StringComparison.Ordinal)
                    && child.Output.Contains("夹带框架提供项", StringComparison.Ordinal)
                    && child.Output.Contains("compat-preflight-ok=False", StringComparison.Ordinal);
                checks.Add(new Check(
                    "negative-framework-provided-extra:System.Memory",
                    ok,
                    $"child-exit={child.ExitCode} failed=[closure-dll-set-exact: 夹带框架提供项 System.Memory.dll]"));
            }
        }
        catch (Exception ex)
        {
            checks.Add(new Check("negative-framework-provided-extra:System.Memory", false, $"负例执行失败: {ex.GetType().Name}: {ex.Message}"));
        }
        finally
        {
            if (extraDir is not null && Directory.Exists(extraDir)) Directory.Delete(extraDir, recursive: true);
        }
        return checks;
    }

    private static (int ExitCode, string Output) RunChildValidation(string closureDir)
    {
        var assemblyPath = typeof(Launcher).Assembly.Location;
        var processPath = Environment.ProcessPath ?? "dotnet";
        var isDotnetHost = Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase);
        var psi = new ProcessStartInfo
        {
            FileName = processPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        if (isDotnetHost) psi.ArgumentList.Add(assemblyPath);
        psi.ArgumentList.Add("--closure");
        psi.ArgumentList.Add(closureDir);
        psi.ArgumentList.Add("--validate-only");
        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"无法启动负例子进程: {processPath}");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
    }

    private static string? ReadTargetFramework(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        foreach (var handle in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attribute = md.GetCustomAttribute(handle);
            string? attrNamespace = null;
            string? attrName = null;
            if (attribute.Constructor.Kind == HandleKind.MemberReference)
            {
                var member = md.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                if (member.Parent.Kind == HandleKind.TypeReference)
                {
                    var type = md.GetTypeReference((TypeReferenceHandle)member.Parent);
                    attrNamespace = md.GetString(type.Namespace);
                    attrName = md.GetString(type.Name);
                }
            }
            else if (attribute.Constructor.Kind == HandleKind.MethodDefinition)
            {
                var method = md.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor);
                var type = md.GetTypeDefinition(method.GetDeclaringType());
                attrNamespace = md.GetString(type.Namespace);
                attrName = md.GetString(type.Name);
            }
            if (attrNamespace != "System.Runtime.Versioning" || attrName != "TargetFrameworkAttribute") continue;
            var blob = md.GetBlobReader(attribute.Value);
            if (blob.ReadUInt16() != 1) continue;
            return blob.ReadSerializedString();
        }
        return null;
    }

    private static void PrintChecks(string title, List<Check> checks)
    {
        Console.WriteLine($"{title}:");
        foreach (var check in checks)
        {
            Console.WriteLine($"  {(check.Ok ? "PASS" : "FAIL")} {check.Name}" + (string.IsNullOrEmpty(check.Detail) ? string.Empty : $" {check.Detail}"));
        }
    }

    private static string Sha256File(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static Dictionary<string, object?> AsObject(object? value, string what) =>
        value as Dictionary<string, object?> ?? throw new FormatException($"{what} 不是对象");

    private static string AsString(object? value, string what) =>
        value as string ?? throw new FormatException($"{what} 不是字符串");

    private static string Describe(Assembly asm)
    {
        var name = asm.GetName().Name ?? "?";
        var location = asm.Location;
        var tfm = asm.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName ?? "-";
        var version = asm.GetName().Version?.ToString() ?? "-";
        var fileVersion = location.Length > 0 && File.Exists(location)
            ? FileVersionInfo.GetVersionInfo(location).FileVersion ?? "-"
            : "-";
        var hash = location.Length > 0 && File.Exists(location)
            ? Sha256File(location)
            : "-";
        return $"{name} asmVersion={version} fileVersion={fileVersion} tfm={tfm} path={location} sha256={hash}";
    }

    private sealed record ExpectedPackage(string Id, string AssetRelativePath, string? ExpectedTfm);

    private sealed record ResolvedPackage(ExpectedPackage Spec, string Version, string LibraryPath, string LockContentHash)
    {
        public string CacheAssetPath { get; init; } = string.Empty;
    }

    private sealed record Check(string Name, bool Ok, string Detail);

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

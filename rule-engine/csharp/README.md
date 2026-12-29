# 《谜向》独立 C# 规则验证（六案例 / 27 操作：回溯分叉、保留证据、证明链、灰规与危险/安全结局）

本目录是独立于 TypeScript 引擎的纯 C# 规则核心与验证程序，用于回答“同一份冻结夹具，能否由 C# 从输入独立推演出同样的状态、计分、事件顺序、杯位姿与 ResultHash”。它只读冻结 JSON（`../test/fixtures/cross-engine/v1/replay-suite.json` 与 `../editor/public/runtime/nodes.json`），不包含任何预期代算或按案例写死；所有预期仅用于最后的字段级比对，C# 运行时不调用 Node/TS，也不读取预期来驱动推演。

> **运行边界**：这里是 **.NET 10 控制台程序** 与 **.NET Standard 2.1 类库的独立编译/加载验证** 实测结果，**不是 Unity 运行结果**。本机没有安装 Unity，未启动 Unity Editor、未运行 EditMode/PlayMode 测试，也未验证 Unity 的 `JsonUtility`/Newtonsoft/坐标手性差异或 IL2CPP/AOT；不宣称 Windows/Linux/移动端/Unity/IL2CPP/AOT 全平台等价。第四阶段浏览器 3D 视图为此前在 Orca 内置浏览器桌面视口单独验证的既有记录（见 [`rule-engine/README.md`](../README.md)），本轮文档核查未重跑浏览器 3D。Unity 6 接入前兼容性验证细节见 §1.3。

## 1. 可复现环境与命令

### 1.1 本机实测环境

- macOS 26.6.2（arm64）；**本轮实测代码版本 `c3ad7df`**（在 `1c4efca` 等历史本地提交之上，仅本地提交、未推送）；**冻结基准** 仍是 v1 夹具与 `nodes.json`（SHA-256 见 §6，本次未修改）。复用已核验便携 .NET SDK，不安装软件。
- SDK：便携 .NET SDK（SDK 10.0.405 / `Microsoft.NETCore.App 10.0.16` / osx-arm64）；下文以 `dotnet` 代指该便携 SDK 的可执行文件（若未加入 PATH，用其实际路径替换命令中的 `dotnet`）。
- 已核验 SHA-512（区分实际执行二进制与解压归档 `sdk.tar.gz`，二者哈希不同）：
  - 实际执行的 `dotnet` 二进制：
    `1db34f3f6d3fe608807796e7baa4aa92f28745942976e52182705687ee37e63a178ef11bc84898b1888ef80da9dedad610f21a2bce34d5e5834dc0957732e4ae`
  - 便携 SDK 归档 `sdk.tar.gz`：
    `4930fde3d05c805ea811953d18fdad639dc5b06d865a24a5cbfa19552ec136b5cd30795d73c9cac5df4ec7e3f8c9236df154d2edb3ee3adbee0156f674cf4543`
- 禁用遥测且不写系统：`DOTNET_CLI_TELEMETRY_OPTOUT=1`、`DOTNET_NOLOGO=1`、`DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1`、`DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false`、`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`、`DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1`；使用隔离的 `DOTNET_CLI_HOME` / `NUGET_PACKAGES`；未安装/sudo/改 shell 配置。`net10.0` 目标仍零 NuGet 依赖；仅 `netstandard2.1` 目标条件引用 `System.Text.Json 8.0.6`（见 §1.3，需首次还原到隔离包缓存）。

### 1.2 实跑命令

在仓库根目录执行；将 `<便携 SDK 根目录>` / `<隔离 CLI 目录>` / `<隔离包缓存目录>` 替换为本机解压与隔离目录，不写入系统或用户全局目录：

```sh
export DOTNET_ROOT="<便携 SDK 根目录>"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=1
export DOTNET_CLI_HOME="<隔离 CLI 目录>"
export NUGET_PACKAGES="<隔离包缓存目录>"

cd rule-engine/csharp
dotnet run --project tests/Mixiang.Rules.Tests/Mixiang.Rules.Tests.csproj -c Release

# 原 TS 回归（只读，不生成/覆盖夹具）：
cd ..   # rule-engine
node --version          # v26.13.0
npm test                # 92 passed, 0 failed（c3ad7df 前为 86 项；新增 6 项 phase5 回归）
npm run replay:verify   # 初态 1 项 + 6 案例 / 27 操作，24774 项字段级比对，0 差异
```

- 测试程序支持可选参数 `--fixture <path> --manifest <path>`；默认从当前目录/程序目录向上查找仓库内的冻结夹具与 `nodes.json`。
- 退出码：全部测试通过返回 0，任一失败返回 1；每条差异打印精确 JSON 路径、expected、actual。
- `bin/`、`obj/` 已在 `.gitignore` 排除；校验器只读，不写夹具与 `nodes.json`。
- 新增 netstandard2.1 成品加载验证入口（见 §1.3）：
  `dotnet run --project tests/Mixiang.Rules.CompatTests/Mixiang.Rules.CompatTests.csproj -c Release`
  （也可加 `-- --fixture <path> --manifest <path>` 覆盖夹具/清单路径；`--closure <dir>` 指定待测产物目录）。

### 1.3 Unity 6 接入前规则核心编译兼容性验证（netstandard2.1 多目标；Unity 实跑仍待测）

> 本节是 **独立编译 + net10 测试宿主加载 netstandard2.1 产物** 的验证，不是 Unity Editor/IL2CPP 运行证据。未安装 Unity，未跑 EditMode/PlayMode，Unity/IL2CPP 运行与包内 DLL 冲突处理仍待 Unity 工程实测。

#### 1.3.1 Unity 6 官方文档核对（访问日期 2026-12-29，Unity 6.0 LTS 手册）

- **API 兼容级别与托管插件目标**：<https://docs.unity.com/en-us/engine/6000.0/manual/programming-environment/overview-of-dot-net-in-unity/dotnet-profile-support>
  - Unity 6 默认 API 兼容级别为 **.NET Standard 2.1**；也可选 .NET Framework 4.8 + 部分 .NET Standard 2.1 API。
  - 托管插件编译目标支持表：`.NET Standard (any version)` 在两种级别下均 **Supported**；`.NET Framework (any version)` 在 .NET Standard 2.1 下仅 Limited support；`.NET Core (any version)` **Not Supported**。
  - 官方明确提醒：第三方 .NET 库需在广泛 Unity 配置/平台上测试；IL2CPP AOT 不支持运行时动态代码生成，需考虑第三方库的兼容性/体积/性能差异。
- **托管插件（Managed plug-ins）**：<https://docs.unity.com/en-us/engine/6000.0/manual/programming-environment/plug-ins/managed>
  - 托管插件是在 Unity 外部编译成 DLL 的 .NET 程序集，可直接放入 Unity 工程使用；不含 Unity API 的 DLL 不需要引用 UnityEngine/UnityEditor；构建所用编译器需先小规模验证与 Unity 兼容。
- **C# 编译器版本**：<https://docs.unity.com/en-us/engine/6000.0/manual/programming-environment/overview-of-dot-net-in-unity/csharp-compiler>
  - Unity 6 使用 **C# 9.0**；`init`/record 所需的 `System.Runtime.CompilerServices.IsExternalInit` 在 Unity 所用 profile 中不提供，官方建议用户自行声明该类型；不支持模块初始化器、协变返回等部分 C# 9 特性。
- 对本项目的直接含义：核心以 **netstandard2.1 预编译 DLL**（而非把当前 C# 10+ 源码直接放进 Assets 让 Unity C# 9 编译）作为托管插件目标，编译目标与 Unity 支持表一致；但源码使用 `required`/`init`/集合表达式/文件范围命名空间等新语法，netstandard2.1 目标通过内部 polyfill 属性编译，**不能假定源码可直接作为 Unity 脚本编译**。
- 兼容性实测编译证据（临时副本，基线 `a624ecf`，便携 SDK 10.0.405）：仅把库改成 `netstandard2.1` 时出现 454 个 `CS0518`（`IsExternalInit`）、132 个 `CS0656`（`RequiredMemberAttribute`/`CompilerFeatureRequiredAttribute`）、178 个 `CS0246`（`JsonNode`/`JsonObject`/`JsonArray`/`JsonValue` 等）、32 个 `CS0234`（`System.Text.Json` 命名空间）、`GeneratedRegex` 相关 `CS0246`/`CS8795`，另探针确认 `SHA256.HashData` 与 `Convert.ToHexString` 不在 netstandard2.1（`CS0117`）。小范围修改后编译通过、0 警告。

#### 1.3.2 实际小范围改动与命令

- `src/Mixiang.Rules/Mixiang.Rules.csproj`：`TargetFrameworks=net10.0;netstandard2.1`；仅 `netstandard2.1` 条件引用 `System.Text.Json 8.0.6`（`PrivateAssets` 默认 → 运行时随该目标输出，但不会流入 `net10.0` 目标）；`netstandard2.1` 开启 `CopyLocalLockFileAssemblies` 以便加载验证获得明确闭包；启用 `packages.lock.json` 锁定还原图。
- `src/Mixiang.Rules/NetStandard21Polyfills.cs`：仅 `#if NETSTANDARD2_1` 定义内部 `IsExternalInit`/`RequiredMemberAttribute`/`CompilerFeatureRequiredAttribute`/`SetsRequiredMembersAttribute`，避免与 .NET 10 BCL 或 Unity/其他插件中的同名类型冲突。
- `src/Mixiang.Rules/Compare.cs`：`[GeneratedRegex]` 源生成器改为等价的 `static readonly Regex`（`RegexOptions.CultureInvariant`，模式不变），两端目标共用。
- `src/Mixiang.Rules/CanonicalJson.cs`：仅 `NETSTANDARD2_1` 分支用 `SHA256.Create()/ComputeHash` + 小写 hex；`net10.0` 保留原 `SHA256.HashData`/`Convert.ToHexString`。
- `tests/Mixiang.Rules.Tests/Program.cs`：新增 `MakeArray(params JsonNode?[] items)` 小助手并把 6 处带参数的 `new JsonArray(...)` 改为 `MakeArray(...)`（参数为空的 `new JsonArray()` 不变）；因为 net10 宿主编译时面向 STJ 10 会选 `JsonArray(ReadOnlySpan<JsonNode>)` 新构造器，在强制加载 STJ 8.0.6 时该调用会 `MissingMethodException`。`MakeArray` 仅使用 STJ 8/10 都有的无参构造 + `Add`，断言与测试语义不变。
- `tests/Mixiang.Rules.CompatTests/`：可重复的 netstandard2.1 成品加载验证入口（`Launcher.cs` + `MiniJson.cs`；`MiniJson` 仅用于读取锁文件/assets/包缓存元数据，避免启动器自身把 .NET 10 共享框架 `System.Text.Json` 载入默认 ALC）。`BuildNetStandard21Rules` 以 `RestoreLockedMode=true` 锁定还原，并按当前 `$(Configuration)` 解析待测闭包目录（避免 Debug 运行误读旧 Release 输出）。验证分三层：
  1. **预检（加载前，失败即非零退出并打印具体 FAIL 项）**：读取 `src/Mixiang.Rules/packages.lock.json`、SDK 生成的 `obj/project.assets.json` 与其中 `packageFolders`/`NUGET_PACKAGES` 指向的实际 NuGet 包缓存，断言 `netstandard2.1` 运行时包精确为 4 个、`net10.0` 依赖组/target 为空、lock 的 `resolved`/`contentHash` 与 assets 的版本/`sha512` 一致、4 个 runtime 资产路径精确为 `lib/netstandard2.0|2.1/...`；**预期哈希/TFM 来自锁文件 + assets 解析出的 NuGet 包资产（待测目录之外），不从待测目录自身推导**；闭包 DLL 集合必须精确等于 `Mixiang.Rules.dll` + 4 个包资产（夹带 `System.Memory` 等框架提供项直接失败）；逐项断言 4 个依赖的 SHA-256 与 NuGet 缓存资产一致、TFM 分别为 `.NETStandard,Version=v2.0`（STJ/Encodings.Web）、`.NETStandard,Version=v2.1`（Bcl.AsyncInterfaces）、无 TFM 属性（Unsafe，按哈希/版本核对），核心 `Mixiang.Rules` 为 `.NETStandard,Version=v2.1`。
  2. **加载后断言**：自定义 `AssemblyLoadContext` 仅从待测闭包加载 5 DLL + 测试程序集，调用同一份 `Program.cs` 的 37 项测试（含六案例回放/24774 项比对）；断言 `System.Text.Json` 从闭包加载且 asmVersion 8.0.0.0、默认 ALC `System.Text.Json count=0`、自定义 ALC 精确加载集合无框架提供项副本；对 5 个框架提供项（`netstandard`/`System.Buffers`/`System.Memory`/`System.Numerics.Vectors`/`System.Threading.Tasks.Extensions`）逐一断言默认上下文 count=1、路径位于当前共享框架目录、版本为 `2.1.0.0` 或 `{hostMajor}.0.0.0`、TFM 为 `.NETCoreApp,Version=v{hostMajor}.0`，且自定义 ALC 无副本。
  3. **可重复负例（默认随入口运行，也可单独 `--validate-only` 复现）**：在临时目录复制闭包后分别替换为同版本 `lib/net8.0/` 的 `System.Text.Json.dll` 与 `System.Text.Encodings.Web.dll`（同包、asmVersion 均为 8.0.0.0），以及额外夹带共享框架 `System.Memory.dll`；以子进程运行 `--closure <temp> --validate-only`，断言非零退出且输出明确指出 `FAIL closure-tfm:<name>`（expected `.NETStandard,Version=v2.0` actual `.NETCoreApp,Version=v8.0`）、`FAIL closure-sha256:<name>` 与 `FAIL closure-dll-set-exact ... 夹带框架提供项`。
- 实跑命令（隔离环境同上；首次还原需访问 NuGet 或已预热的隔离 `NUGET_PACKAGES`，本次使用隔离临时缓存，未写系统/用户全局目录）：

```sh
cd rule-engine/csharp
dotnet restore src/Mixiang.Rules/Mixiang.Rules.csproj --locked-mode
dotnet run --project tests/Mixiang.Rules.Tests/Mixiang.Rules.Tests.csproj -c Release
dotnet run --project tests/Mixiang.Rules.CompatTests/Mixiang.Rules.CompatTests.csproj -c Release
# 仅做闭包/锁文件/资产预检（不跑 37 项测试；可用于替换模拟）：
dotnet run --project tests/Mixiang.Rules.CompatTests/Mixiang.Rules.CompatTests.csproj -c Release -- \
  --closure <待测闭包目录> --validate-only
# 可选显式夹具/清单：
dotnet run --project tests/Mixiang.Rules.CompatTests/Mixiang.Rules.CompatTests.csproj -c Release -- \
  --fixture ../test/fixtures/cross-engine/v1/replay-suite.json \
  --manifest ../editor/public/runtime/nodes.json
# NuGet 已知漏洞审计（隔离环境）：
dotnet list src/Mixiang.Rules/Mixiang.Rules.csproj package --vulnerable --include-transitive
```

#### 1.3.3 依赖与闭包逐项核对（按实际 assets / 程序集引用，不把 NuGet 表当 Unity 复制清单）

- **NuGet 还原图（`netstandard2.1` 目标，`obj/project.assets.json` 与 `packages.lock.json` 一致）**：直接包 1 个 `System.Text.Json 8.0.6`；传递包 3 个 `Microsoft.Bcl.AsyncInterfaces 8.0.0`、`System.Text.Encodings.Web 8.0.0`、`System.Runtime.CompilerServices.Unsafe 6.0.0`。构建期目标包 `NETStandard.Library.Ref 2.1.0` 只用于编译，不是运行资产。`net10.0` 目标 `projectFileDependencyGroups` 为空、lock 文件中 `"net10.0": {}`，依赖按目标隔离。
- **实际运行资产（5 个 DLL，闭包目录精确集合）**：

| 资产 | 包/版本 | 资产路径 | asmVersion / fileVersion | SHA-256（实跑输出） |
| --- | --- | --- | --- | --- |
| `Mixiang.Rules.dll` | 本项目 | 构建输出 `netstandard2.1` | 1.0.0.0 / 1.0.0.0；TFM `.NETStandard,Version=v2.1` | `a76146aa6ec47a8e078354c30a4e2d37595d48aff4cefdade0226087a8861cbe` |
| `System.Text.Json.dll` | System.Text.Json 8.0.6 | `lib/netstandard2.0/System.Text.Json.dll` | 8.0.0.0 / 8.0.1825.31117；TFM `.NETStandard,Version=v2.0` | `f80c939be592939ca3bbbc9ddf61bb137ce201ec38d70005915cb70acf2d4cc3` |
| `System.Text.Encodings.Web.dll` | System.Text.Encodings.Web 8.0.0 | `lib/netstandard2.0/System.Text.Encodings.Web.dll` | 8.0.0.0 / 8.0.23.53103；TFM `.NETStandard,Version=v2.0` | `5ad1f348223f281c34b9b857445a1c3412a430026ef049aeac641c53a92408be` |
| `Microsoft.Bcl.AsyncInterfaces.dll` | Microsoft.Bcl.AsyncInterfaces 8.0.0 | `lib/netstandard2.1/Microsoft.Bcl.AsyncInterfaces.dll` | 8.0.0.0 / 8.0.23.53103；TFM `.NETStandard,Version=v2.1` | `136d5965cf4768e8420b547a8bddea882921f426c371833d558a858a2f0c235a` |
| `System.Runtime.CompilerServices.Unsafe.dll` | System.Runtime.CompilerServices.Unsafe 6.0.0 | `lib/netstandard2.0/System.Runtime.CompilerServices.Unsafe.dll` | 6.0.0.0 / 6.0.21.52210 | `01748200f2400c742aa689f1f5101bd6298efdfd92c00c18f4fa473847235ba9` |

（4 个 NuGet 依赖的 SHA-256 由预检从当前包缓存的实际 `lib/netstandard2.0|2.1` 资产重算并逐字节比对；核心 `Mixiang.Rules.dll` 的 SHA-256 会随源码与构建目录（PE debug 目录含 PDB 路径）变化，故表中核心哈希仅为本机某次构建值，以每次运行预检/`compat-load` 实打输出为准；预检不把该哈希当跨机器常量。）

- **程序集引用闭包**：`Mixiang.Rules` 仅引用 `netstandard 2.1.0.0` 与 `System.Text.Json 8.0.0.0`。`System.Text.Json` 的 netstandard2.0 资产引用 `netstandard 2.0.0.0`、`System.Memory 4.0.1.2`、`System.Text.Encodings.Web 8.0.0.0`、`System.Numerics.Vectors 4.1.3.0`、`System.Threading.Tasks.Extensions 4.2.0.1`、`Microsoft.Bcl.AsyncInterfaces 8.0.0.0`、`System.Buffers 4.0.2.0`、`System.Runtime.CompilerServices.Unsafe 6.0.0.0`；`System.Text.Encodings.Web` 引用 `System.Memory`、`Unsafe`、`System.Buffers`；`Microsoft.Bcl.AsyncInterfaces` 仅引用 `netstandard 2.1.0.0`；`Unsafe` 仅引用 `netstandard 2.0.0.0`。
- **框架已提供项（不是 NuGet 运行时闭包的一部分，勿从旧 NuGet 包复制覆盖）**：`System.Text.Json` 的 nuspec 声明 `System.Buffers 4.5.1`、`System.Memory 4.5.5`、`System.Numerics.Vectors 4.4.0`、`System.Threading.Tasks.Extensions 4.5.4`，但 `NETStandard.Library.Ref 2.1.0` 的 `ref/netstandard2.1` 已包含 `System.Buffers.dll`、`System.Memory.dll`、`System.Numerics.Vectors.dll`、`System.Threading.Tasks.Extensions.dll` 等程序集；SDK 10 多目标包裁剪因此把 4 个包从 `netstandard2.1` 运行时图移出（`project.assets.json` 实际运行时列表只有上表 4 个 NuGet 包）。在本次 net10 测试宿主中，这 4 个程序集与 `netstandard` 由共享框架 `dotnet/shared/Microsoft.NETCore.App/10.0.16/` 实际加载提供：`netstandard 2.1.0.0`、`System.Buffers 10.0.0.0`、`System.Memory 10.0.0.0`、`System.Numerics.Vectors 10.0.0.0`、`System.Threading.Tasks.Extensions 10.0.0.0`（均 `tfm=.NETCoreApp,Version=v10.0`，`fileVersion=10.0.1626.57010`）。Unity 侧必须由 Unity 的 .NET Standard 2.1 profile 提供这些类型；**是否与 Unity 6 自带 profile 完全匹配尚未在 Unity 验证**。
- **Unity 插件打包提示**：不要把整个 NuGet 依赖表或旧单目标还原出的 8 个包 DLL 全量复制进 Unity（尤其 `System.Memory`/`System.Buffers`/`System.Numerics.Vectors`/`System.Threading.Tasks.Extensions` 的旧 netstandard2.0 包 DLL 可能与 Unity 自带程序集冲突）。本项目可交付的 netstandard2.1 编译产物目录只有上表 5 个 DLL；实际接入 Unity 时先检查工程/其他包是否已提供兼容版本，避免重复 DLL 造成类型冲突，必要时应使用 asmdef/版本约束/程序集别名等 Unity 工程方案。**以上只是编译与宿主加载证据，不构成 Unity/IL2CPP 可直接运行的保证。**

#### 1.3.4 测试宿主实际加载路径与版本（验证是否被 net10 自带 JSON 顶替）

- **结论：普通 net10 宿主默认加载路径会用 .NET 10 自带的 `System.Text.Json 10.0.16` 顶替 8.0.6**（`dotnet/shared/Microsoft.NETCore.App/10.0.16/System.Text.Json.dll`，程序集 10.0.0.0）；临时副本中直接以默认 ALC 运行 net10 宿主加载 netstandard2.1 产物时，实测因测试程序对新 STJ 构造器的调用与 8.0.6 不匹配而 4 项失败，故不能把那种运行当作 8.0.6 验证。现 `CompatTests` 在默认 ALC 之外建立自定义 `AssemblyLoadContext("MixiangCompat")`，显式从产物目录加载 `Mixiang.Rules.dll` + 4 个闭包 DLL，并在运行后断言/打印：
  - `Mixiang.Rules`：asmVersion 1.0.0.0，TFM `.NETStandard,Version=v2.1`，路径 `src/Mixiang.Rules/bin/Release/netstandard2.1/Mixiang.Rules.dll`；
  - `System.Text.Json`：asmVersion 8.0.0.0，fileVersion 8.0.1825.31117，TFM `.NETStandard,Version=v2.0`，路径 `src/Mixiang.Rules/bin/Release/netstandard2.1/System.Text.Json.dll`；
  - `default-context System.Text.Json count=0`；另一侧 `System.Text.Encodings.Web 8.0.0.0`、`Microsoft.Bcl.AsyncInterfaces 8.0.0.0`、`System.Runtime.CompilerServices.Unsafe 6.0.0.0` 均从产物目录加载；
  - 加载前 `compat-preflight` 12 项 PASS（锁文件/assets 图、4 个 runtime 资产路径、闭包 DLL 集合、核心 TFM、4 个依赖各自的 SHA-256 与 TFM）；加载后 `compat-checks` 11 项 PASS（路径/目标/版本/默认 ALC 未加载 JSON、5 个框架提供项断言、自定义 ALC 加载集合精确）；`compat-negative-checks` 3 项 PASS（两条 net8.0 同版本错误资产替换与一条夹带 `System.Memory.dll` 均使子进程非零退出并指出对应 FAIL 项）。
- 原有 net10 测试仍用原命令、走 net10 目标（`tests/Mixiang.Rules.Tests` 引用多目标库时选 `net10.0` 目标；输出目录无 JSON DLL，使用共享框架 STJ 10.0.16），`37 passed, 0 failed` 且六案例 `24774` 项 0 差异；`CompatTests` 强制加载 netstandard2.1 产物与 STJ 8.0.6，同样 `37 passed, 0 failed`、`24774` 项 0 差异。两个宿主验证的是同一套源码/同一份冻结夹具；测试程序在 net10 编译、在自定义 ALC 运行时绑定 8.0.6，因此已改用 STJ 8 也存在的构造 API，避免把 STJ 10 新 API 混入验证。TS 侧 `npm test` 92/92、`npm run replay:verify` 24774 项 0 差异，夹具与 `nodes.json` 未改。
- **NuGet 审计**：2026-12-29 对 `Mixiang.Rules.csproj`（含传递依赖）执行 `dotnet list ... package --vulnerable --include-transitive`，源 `https://api.nuget.org/v3/index.json`，结果“没有易受攻击的包”。限制：审计仅反映执行时 NuGet 源已知漏洞公告对直接/传递 NuGet 包的匹配，不等同完整安全审计，不覆盖 Unity/IL2CPP/BCL 运行问题、未公开漏洞、许可证、体积或性能；离线或源不同会得到不同结果；本次使用 `System.Text.Json` 8.0.6（8.0 线最新补丁），锁定文件记录此图。
- **仍待 Unity 实测的风险**：Unity 6 Editor/Player（Mono 与 IL2CPP/AOT）加载 5 DLL 闭包、Unity .NET Standard 2.1 profile 对 `System.Memory`/`Buffers`/`Numerics.Vectors`/`Tasks.Extensions` 的提供与版本、`System.Text.Json` 在 IL2CPP/AOT 裁剪/stripping 下的反射与运行时行为、与 Unity 自带或其他插件 `System.*` DLL 的冲突、C# 9 脚本消费 `init`/`required` 元数据与内部 polyfill 属性是否正常；Unity 官方对第三方库/AOT 有明确警告，本机无 Unity 未安装，未做实机验证。回退方案：撤销本次多目标与 CompatTests 改动即可回到纯 `net10.0` 零 NuGet 核心（规则核心/夹具未改）。

#### 1.3.5 复审缺口修复（独立复验报告 `REPORT.md`；基线 `435b24d`）

- **修复前缺口（复验实测）**：`435b24d` 的 `CompatTests` 只断言核心 TFM 与 `System.Text.Json` 的程序集版本 8.0.0.0，未断言 4 个依赖的 TFM/资产来源/文件哈希，框架提供项只打印不断言；把闭包中 `System.Text.Json.dll` 或 `System.Text.Encodings.Web.dll` 替换为同包同版本 8.0.0.0 的 `lib/net8.0/` 资产（TFM `.NETCoreApp,Version=v8.0`）时，复验入口仍退出 0、37/37 与 compat 检查全 PASS（假阴性）。修复后：预检在运行测试前失败并返回非零，错误行同时指出 `FAIL closure-tfm:<name>`（`expected=.NETStandard,Version=v2.0 actual=.NETCoreApp,Version=v8.0`）与 `FAIL closure-sha256:<name>`（缓存资产哈希 vs 替换文件哈希）。
- **修复后本机实测（临时副本替换模拟，均只改临时目录，原仓库零写入）**：
  - 替换 `System.Text.Json.dll` 为 `lib/net8.0/` 同版本资产：退出码 1；`FAIL closure-sha256:System.Text.Json expected(cache)=f80c939b… actual(closure)=34d351d2370926d0867812457d4b548b90b55d8513ce4ee1e0e3d42f6113eab8`、`FAIL closure-tfm:System.Text.Json expected=.NETStandard,Version=v2.0 actual=.NETCoreApp,Version=v8.0`、`compat-preflight-ok=False`（未进入 37 项测试）。
  - 替换 `System.Text.Encodings.Web.dll` 为 `lib/net8.0/` 同版本资产：退出码 1；`FAIL closure-sha256:System.Text.Encodings.Web expected(cache)=5ad1f348… actual(closure)=b39ed102d8e348241638ab73ff8789667e9a207882b0c482c313c3196a0bfeb5`、`FAIL closure-tfm:System.Text.Encodings.Web expected=.NETStandard,Version=v2.0 actual=.NETCoreApp,Version=v8.0`、`compat-preflight-ok=False`。
  - 额外夹带共享框架 `System.Memory.dll`：退出码 2；`FAIL closure-dll-set-exact ... 夹带框架提供项=[System.Memory.dll]`。
  - 正常锁定重建（`RestoreLockedMode=true`）后：`Mixiang.Rules.Tests` 37/37、24774 项 0 差异；`CompatTests` 预检 12 项 + 加载后 11 项 + 负例 3 项全部 PASS，37/37、24774 项 0 差异；TS `npm test` 92/92、`npm run replay:verify` 24774 项 0 差异。
- **跨机器与局限**：启动器只使用相对自身位置的仓库根目录、`project.assets.json` 的 `packageFolders` 与 `NUGET_PACKAGES`，无硬编码用户/临时绝对路径；负例依赖包缓存中存在同包 `lib/net8.0/` 资产（`System.Text.Json 8.0.6` 与 `System.Text.Encodings.Web 8.0.0` 包均自带），需要正常还原后的缓存；若未来升级包不再带 net8.0 资产，负例会明确 FAIL 而非静默跳过。核心 `Mixiang.Rules.dll` 哈希随源码/构建路径变化，不作为跨机器常量；框架提供项在 net10 宿主的版本/路径不代表 Unity profile；Unity Editor/IL2CPP 实跑、Unity profile 匹配与程序集冲突仍待 Unity 工程实测；NuGet 漏洞审计仍仅代表执行时 `nuget.org` 已知公告匹配（不覆盖运行时/AOT/未公开问题）。

## 2. 本轮实测结果（代码版本 `c3ad7df`；便携 .NET SDK 10.0.405；Unity 未实跑）

以下为 `c3ad7df` 在 macOS arm64 + 便携 .NET SDK 10.0.405 的实跑输出（TS 与 C# 均从同一冻结夹具 v1 重放，夹具与 `nodes.json` 运行前后 SHA-256 不变）：

```text
PASS  canonical_json_matches_js_stringify_escaping
PASS  fixture_is_frozen_and_verifier_does_not_write
PASS  verify_s0_bell_and_combo_a_full_field_match
PASS  verify_all_cases_structure_and_covered_behavior_layers
PASS  s0_hash_goal_pose_and_chapter
PASS  bell_first_ring_state_scoring_events_poses_hash
PASS  combo_a_two_rings_state_scoring_events_poses_hash
PASS  combo_a_input_variants_recompute_independently
PASS  residual_seat_conflict_anomaly_scoring_chapter_and_recovery
PASS  mixed_case_rule_id_locale_order_and_identity_conflict_variants
PASS  draft_validation_rejects_invalid_supported_actions_atomically
PASS  combo_c_three_rings_and_silent_controls_field_aligned
PASS  combo_c_valid_variants_slot_order_and_label
PASS  combo_c_remove_exception_step_limit_atomic_rollback
PASS  covered_all_six_cases_behavior_gate_and_tamper_localization
PASS  backtrack_recovery_branch_isolation_and_evidence_lifecycle
PASS  danger_6of6_vs_safe_ending_proof_chain_gray_and_manual_leave
PASS  changed_inputs_and_expectations_new_cases_recomputed_independently
PASS  badge_display_name_token_runtime_and_validation
PASS  focus_combo_b_look_away_refocus_backtrack
PASS  gray_override_priority_name_owner_identity_and_multi_conflict
PASS  initial_world_full_tree_self_consistency_rejects_unknown_fields
PASS  draft_validation_ring_non_object_subject_and_empty_id_regressions
PASS  legal_variants_tolerance_note_tighter_and_metadata
PASS  negative_tampered_expected_goal_fails_with_path
PASS  negative_tampered_event_order_fails_with_path
PASS  negative_tampered_hash_and_seat_reason_fails_with_path
PASS  negative_tampered_pose_and_tolerance_boundary
PASS  negative_relaxed_tolerance_rejected_by_independent_spec
PASS  negative_input_rule_change_localizes_differences
PASS  negative_chinese_label_change_changes_result_hash
PASS  negative_schema_version_and_s0_tamper_rejected
PASS  negative_structure_gate_rejects_missing_duplicate_reorder_truncate_append_replace
PASS  negative_config_drift_vocabulary_grayrules_extra_tolerance_and_note
PASS  negative_combo_a_behavior_tamper_and_rule_change
PASS  negative_boolean_diff_reports_value_not_type
PASS  uncovered_cases_and_operations_are_explicit

tests: 37 passed, 0 failed, 37 total
verify: ok=True checked=24774 (config=102, structure=39, initialWorld=292, initial=291, bell-5of6=542, combo-a-6of6=1843, combo-c-three-rings=1310, combo-c-silent-controls=7804, backtrack-recovery=5561, danger-and-safe-ending=6990) diffs=0 tolerances=(1E-06, 1E-06)
note: 验证分层：全部 6 个必测案例执行独立 v1 结构校验（顺序/步数/步序/操作签名/快照/分支）；行为重放与字段比对覆盖全部 6 个案例 bell-5of6、combo-a-6of6、combo-c-three-rings、combo-c-silent-controls、backtrack-recovery、danger-and-safe-ending，共 27 个操作。
note: C# 行为重放覆盖回溯分叉/证据保留/跨分支隔离、证明链与灰规 G/L/N、危险 6/6 与安全 LegalLeave 结局，以及 initialWorld 全树自洽校验（含未知字段检测）；Unity 运行仍未覆盖。
```

字段计数口径为比较器实际计入的标量叶节点数（数组/对象容器本身不计；缺失/多余键另计 1）：

| 分项 | 计数 | 说明 |
| --- | ---: | --- |
| config | 102 | `engineConfig`（version/seed/limits/eventPriority/vocabulary/grayRules）、`poseConstants`、`tolerances` 独立可信规格核对 |
| structure | 39 | 6 案例槽位 + 6 个 steps 数组检查 + 27 个步骤记录（1+2+1+7+6+10） |
| initialWorld | 292 | `initialWorld` 全树自洽校验：夹具原始 JSON 与引擎重建世界逐叶比对（objects 208 + relations 45 + frozenSeatPositions 32 + ringOrder 6 + focusId 1），0 差异；未知/缺失字段按精确路径报错 |
| initial | 291 | S0 `initialState` 全字段（`Projector.ProjectState`）比对，0 差异 |
| bell-5of6 | 542 | 1 步完整投影，0 差异 |
| combo-a-6of6 | 1843 | 首响 887 + 再响 956，0 差异 |
| combo-c-three-rings | 1310 | 1 步完整投影（三响/15 举杯/3 全员举杯/5 条持续锁），0 差异 |
| combo-c-silent-controls | 7804 | 7 步（首响 + 3 次回溯 + 3 次静默开轮）完整投影，0 差异 |
| backtrack-recovery | 5561 | 6 步（首响、保留证据、再响、回溯、新分支再响、回溯旧分支）完整投影，0 差异 |
| danger-and-safe-ending | 6990 | 10 步（基线、保留证据、最近并列、席主跟随、倒影映照、证明、登记、危险两响、裁定）完整投影，0 差异 |
| **合计** | **24774** | 102+39+292+291+542+1843+1310+7804+5561+6990=24774，与 TS 的 24774 项完全同口径、同计数，0 差异 |

> **292 项差异的准确说明（修订上轮口径）**：上一版 C# README 曾把 24482 与 TS 24774 的 292 项差写成“初始世界全树比较与字段形状口径差异”，实测它**完全且仅**来自 TS 校验器额外执行的 `addCompare(fixture.initialWorld, rootEngine.getCurrent().world, '$.initialWorld')`（`replay/verify.ts`），C# 当时未做这一步；其余分项计数（config 102、structure 39、initialState 291、27 步行为 24050）原本就逐项相等。本轮 C# 已补上 `initialWorld` 全树自洽比较（292 项），因此两端总数现在都是 24774。注意两者语义：TS 那一步是原始 `initialWorld` 与 `RuleEngine` 构造时 `cloneJson(initialWorld)` 的往返自洽；C# 用同一份 292 项逐叶比较夹具原始 `initialWorld` 与引擎模型重建世界，因此还会把 C# 模型不认识的字段（如 `objects.guest.01.zzz`、顶层 `zzz`、`relations.zzz`、`proofTags.cup.06.zzz`）按精确路径报为缺失，关闭“未知字段被静默裁剪”的边界。合法形状内的已知值篡改（例如把 `guest.01.visible` 改为 `false`）在两边自洽比较中都会同时出现在输入和重建世界侧而不产生 `initialWorld` 差异，但会由独立的 `initialState` 投影、S0 哈希与 27 步重放差异捕获。

## 3. 本轮新增与修复（第四阶段：回溯恢复 + 危险/安全结局）

### 3.1 回溯分叉、证据槽与分支隔离

- `RuleEngine.Backtrack` 只移动当前快照指针，不删除旧快照/旧子节点、不新增快照；从已有子节点的快照分叉时新快照 `branchId=branch:<snapId>`，线性延伸保持原 `branchId`。
- `RuleEngine.RetainEvidence` / `ClearEvidence` / `GetEvidence` 实现异常保留槽：
  - `retainEvidence` 记录 `sourceSnapshotId`（默认当前快照）、`objectId`、`conflictType`（默认 `Ownerless`）、`visiblePhenomenon`（默认 `悬空`）、`version`、`retainedAtRound=source.round`；不新增快照。
  - 已有证据未确认替换返回 `EVIDENCE_REPLACE_CONFIRM`；来源快照不存在返回 `EVIDENCE_SOURCE_MISSING`；对象不存在/不存在实体返回 `EVIDENCE_OBJECT_MISSING`，失败不破坏原槽。
  - 回溯不恢复/清空证据槽；清空槽不篡改旧快照保存的 `evidenceAtInput` 与历史 ResultHash。每个快照在生成时记录输入时证据槽并参与 ResultHash；模拟时仅当版本一致、来源快照仍在时间线、证据对象仍存在时把证据传入规则上下文。
- `backtrack-recovery` 独立推演结果：`snap.0001 main 5/6`（hash `ca0424ff…`）→ 证据槽 `cup.06`；再响 `snap.0002 main 6/6`（hash `a235a417…`）；回溯 `snap.0001` 恢复 5/6 且证据仍保留；再响生成 `snap.0003 branch:snap.0003 6/6`（同哈希）；回溯回旧分支 `snap.0002 main 6/6`，旧分支不被覆盖。
- 回归（`backtrack_recovery_branch_isolation_and_evidence_lifecycle`）显式核对：`snap.0001.Children=[snap.0002,snap.0003]`、旧分支 `snap.0002` 的 `main/Parent/World/ProofTags/EvidenceAtInput/ResultHash` 不被新分支修改、新旧分支世界独立但事实等价、清空证据后新输入哈希改变而旧快照记录不变、证据失败路径与来源/对象校验。

### 3.2 身份关系、证明链、最近并列与灰规 G/L/N

- `Engine` 加入灰规加载/激活与 `activateGray`/`grantUnlocks` 校验（未知灰规 `UNKNOWN_GRAY_RULE`、未知解锁 `UNKNOWN_UNLOCK`）；已激活灰规参与规则执行与锁名空间（与玩家规则同 ID+内容保锁）；开轮时重查移除来源已变更/移除的非 `ResidualSeat` 冲突。
- 证明链：`PlanAction` 对目标并列返回 `ambiguous` 并记录 `TargetAmbiguous` 异常（`blocking=false`，键 `ambiguous:<ruleId>:<subjectId>:<candidates>`，不按 ID 偷选）；`containsNearest` 时给主体对象写入 `tie` 证明标签。`Follow` 成功写入 `follow` 标签；`Display` 更新 `Reflects` 时按对应杯写入 `reflection` 标签。证明成立条件：有效证据 + 保留杯三项标签齐全 + 保留杯主人 = 对应倒影映照对象，写入 `proofLedger`；结束后若 `proofLedger` 非空则 `autoActivateOnProof` 自动启用 `gray.G`（在快照冻结前）。
- 运行时动作扩展：`Follow`/`Face`/`Display`（Reflection 显示对象）/`Belong`/`SeatAt`/`Raise`/`Ring`/`Become`；`Become remove` 与 `SeatAt remove`（灰色 L 签发合法离席）；单值属性（Owner/Follow/Face/Reflects）支持灰色优先 `GrayOverride`（保留被拒来源/异常），同轮异值互斥保留旧锚点；身份同轮增删异值互斥，灰色优先覆盖时同样保留被拒来源。
- `danger-and-safe-ending` 独立推演结果：
  - 基线 5/6 `snap.0001`（`740341b3…`）保留 `cup.06` 证据；最近步 `snap.0002`（`2009d735…`）：`cup.06` 与 `guest.01`/`guest.05` 等距并列 → 1 条 `TargetAmbiguous` 异常、`tie` 标签、不改主人；
  - 席主步 `snap.0003`（`3e51d09e…`）：`cup.06` 先归 `seat.06`、再跟随输入源 `operator.player`，六个杯留下 `follow` 标签；倒影步 `snap.0004`（`a4c70ab2…`）：`reflection.06` 映照 `operator.player`，`cup.06` 三项标签齐；
  - 证明步 `snap.0005`（`003ca2fa…`）：`cup.06` 归 `operator.player`、`proofLedger=[operator.player]`、自动启用 `gray.G`，章节 `registration`；
  - 登记步 `snap.0006`（`9962a4d6…`）：`gray.G` 使操作者成为宾客（`Guest,Operator`）但未入席，章节 `danger`；
  - 危险首响 `snap.0007`（`ec199b95…`）：`F.danger` 入席 `seat.06`，5/6，`seat.06=NoRaiseRecord`，章节 `dangerSeated`；危险再响 `snap.0008`（`4c8aae27…`）：六杯全举 **危险 6/6**（`Fulfillment`），`dangerousCompletion=true`、`storyEnding=false`、`endingAchieved=false`、警告明确“危险完成，不是剧情安全结局”，`legalLeaves=0`；
  - 裁定步 `snap.0009`（`b87beb34…`）：灰规 G/L/N 均激活，`F.ruling` 使操作者成为 `Nonexistent`（保留 `Guest,Operator`），`gray.L` 签发合法离席 `Leave(legal=true, signerRuleId=gray.L)` 并写 `legalLeaves=[{seat.06,operator.player,gray.L}]`，`gray.N` 确认；最终 `seat.06` 以 **LegalLeave** 解决 **安全 6/6**，`storyEnding=true`、`endingAchieved=true`、`dangerousCompletion=false`、章节 `ending`。
- 回归（`danger_6of6_vs_safe_ending_proof_chain_gray_and_manual_leave`）逐项断言上述状态、哈希、章节、事件、灰规、证明标签/ledger 与危险/安全结局差异。

### 3.3 手动离席判定与绕过保护

- `RuleEngine.ManualLeave` 实现手动离席输入：校验缺失字段 `INVALID_LEAVE`、未入席 `NOT_SEATED`，失败不写时间线/不消耗快照序号；成功时移除占座边与举杯记录、派发 `Leave(legal=false, sourceRuleId=system.manualLeave, sourceKind=input)`、保持轮次不变。
- 手动离席**不写 `legalLeaves`**、不触发 `gray.N`（其触发器要求 `Leave legal=true`）、不使空席变成 `LegalLeave`。回归验证：
  - 在 G/L/N 已激活、操作者已入席且证明成立的危险 6/6 快照上手动离席 `operator.player@seat.06`：`legalLeaves=0`、`seat.06=EmptySeatNoLegalLeave`、完成度降为 5/6、操作者不成为 `Nonexistent`、不出现 ending；
  - 基线 5/6 手动移走 `guest.01`：不写合法离席、`seat.01=EmptySeatNoLegalLeave`、降为 4/6；
  - 绕过证明链回归：跳过倒影步使 `cup.06` 只有 `tie/follow`、`F.proof` 不能认主、`gray.G` 不自动激活、操作者不被登记为宾客、后续危险入席与安全结局均不成立。

### 3.4 草稿校验边界修复（上轮复审报告两项）

- **Ring 配非对象主体**：`DraftValidator` 的 `SelectorGuaranteesType` 改为可空安全；`Ring` 动作配数字/字符串/数组/布尔/null 主体与 TS 一致返回 `INVALID_RULE@subject` + `ACTION_SUBJECT_MISMATCH@action`，不再抛 `NullReferenceException`；合法 `Bell` 主体仍通过。
- **重复空字符串 ID**：空字符串 `id` 仍视为“字符串 ID”参与重复检测，产生 `DUPLICATE_RULE_ID`（`ruleId=""`），且草稿层所有问题 JSON 保留空 `ruleId` 字段；与 TS 诊断顺序/字段一致。回归（`draft_validation_ring_non_object_subject_and_empty_id_regressions`）覆盖非对象主体各类型、空 ID 单条/重复/混合及 JSON 形状。

### 3.5 改变输入/预期与负例

- 回归（`changed_inputs_and_expectations_new_cases_recomputed_independently`）：
  - 篡改 `backtrack-recovery` 的回溯步哈希/完成度/新分支 `branchId`、篡改 `danger-and-safe-ending` 的危险 6/6 哈希/最终 LegalLeave/灰规列表/证明 ledger：校验失败并逐字段定位；差异中的 actual 仍为 C# 独立推演值（如回溯 `ca0424ff…`、危险 `4c8aae27…`）；
  - 改变输入：证据对象由 `cup.06` 改 `cup.05` → 证据字段与后续证明步哈希重算差异；移除证明轮 `F.proof` → ledger/章节/安全结局实算为不成立；回溯案例第 5 步删除 `A.R4` → 新分支实算 0/6、第 3 步与回溯旧分支第 6 步不受影响（跨分支隔离）；替换为 `clearEvidence` → 结构与行为层拒绝。
- 既有负例（预期篡改路径、事件顺序、杯位姿容差、独立规格容差上限、配置漂移、结构闸门、ResidualSeat、组合 A/C 变体、超限原子回滚）全部保持通过。

### 3.6 第五阶段：Badge Display 文字令牌、focus/组合 B、灰规优先与 initialWorld 全树校验

- **Badge Display 文字令牌运行时**：`Engine` 将工牌 `Display` 令牌提案收入 `collector.Names`，按单值属性 `name`（冲突类型 `Name`、属性名 `Name`）应用，与 TS 一样支持灰色优先 `GrayOverride`、同轮异值互斥与同值合并；`OperatorName`/`Blank` 都只写入 `Badge.name`，不写 `seat.06`/`cup.06` 等非工牌对象。回归 `badge_display_name_token_runtime_and_validation` 覆盖：`badge.06` 显示 `OperatorName`（`snap.0001` 哈希 `af3427ca…`）、重复同值（`snap.0002` `64ad5e82…`）、回写 `Blank`（`snap.0003` `12e6ba42…`）、按 `type=Badge` 批量显示（`snap.0004` `0c8a608a…`）；以及席位/杯子令牌、工牌对象目标、未知文字令牌 4 类校验负例均不写时间线。
- **focus 注视/移开/再次聚焦与组合 B**：`RuleEngine.Focus(targetId, targetProvided)` 实现 TS 同语义校验：缺失 `targetId`、不存在对象、`banquet.01` 均抛 `RuleValidationException(INVALID_FOCUS_TARGET)` 且不改时间线/焦点；`targetId=null` 清除 `relations.observes["operator.player"]` 与 `focusId` 且不派发 `ObserveStarted`；合法目标设置 `observes.operator.player=target`、`focusId=target`，派发 `ObserveStarted(subjectId=targetId=target, sourceRuleId=system.focusInput, sourceKind=input)` 并进入 review；`focus` 不推进 `round`，沿用当前规则/灰规/解锁/证据槽与触发锁；同一目标直接返回当前快照（不新增快照/不追加 trace）。组合 B 回归 `focus_combo_b_look_away_refocus_backtrack` 逐项断言：看已占席 `snap.0002`（`5d71f98e…`）不登记宾客；重复看 `unchanged` 不新建快照；看空席 `snap.0003`（`e5bf68e8…`）B.R1/B.R2/B.R3 生效、操作者成为 `Guest,Operator`、入席 `seat.06`、`cup.06` 归操作者且仍 5/6；再响 `snap.0004`（`03abb58f…`）6/6、6 条举杯记录含 `operator.player@seat.06/cup.06`；移开 `snap.0005`（`ae91b2b9…`）清焦点但保留入席事实、仅 1 条 review trace；随后看 `seat.01`→`seat.06`→移开→再看 `seat.06` 的哈希与 TS 一致；回溯到注视前 `snap.0001` 撤销操作者登记且旧分支快照不变；从 `snap.0001` 重新注视生成 `snap.0010 branch:snap.0010`（`1a78a686…`），`snap.0001.children=[snap.0002,snap.0010]`，新分支再响 `snap.0011`（`03abb58f…`）与旧分支 `snap.0002`/`snap.0005` 世界、`focusId`、哈希互不覆盖。`Verifier` 行为重放已支持 `focus` 操作；`uncovered_cases_and_operations_are_explicit` 改为验证未知操作 `teleport` 仍报“未覆盖”，并断言篡改 `focus` 不再报未覆盖而产生真实字段差异。
- **灰规优先（单值属性 + 身份）**：回归 `gray_override_priority_name_owner_identity_and_multi_conflict` 用自定义灰规独立锁定 TS 语义：
  - 单灰值组（Name）：`gray.Xname` 显示 `OperatorName` 对普通 `P.Xname` 显示 `Blank` → 灰规胜出（`snap.0001` `95be573f…`），`GrayOverride` 异常键 `gray.override:name:badge.06`，`details={property:Name, oldValue:Blank, winner:OperatorName, winnerSources:[gray.Xname], rejectedSources:[P.Xname]}`，无互斥冲突；回溯换 `gray.Xblank` 对 `P.Xb` → 新分支 `snap.0003` `8937d275…`，赢家 `Blank`；
  - 单灰值组（Owner）：`gray.Xowner` 把 `cup.06` 属于 `seat.06` 覆盖 `P.Xowner` 属于 `guest.01`（`snap.0001` `4f282c8e…`）；
  - 身份增删：`gray.XremGuest` 在 `ObserveStarted` 移除 `Guest` 覆盖 `B.R1` 添加 → `gray.override:identity:operator.player:Guest`、赢家 `remove`、`rejectedSources=[B.R1]`，阻断 B.R2/B.R3 入席与归杯（`snap.0002` `8476cd40…`），移开/再聚焦/再响仍 5/6 且操作者不是宾客（后续哈希 `690453c6…`/`8ea578f0…`/`cb026555…`）；
  - 多灰规异值：`gray.Xname` 与 `gray.Xblank` 同时激活且普通提案同轮出现时，`grayGroups.length=2` 不进入单灰优先，而是 `mutual.exclusion:name:badge.06:"Blank"|"OperatorName"`（`MutualExclusion`、`blocking=true`）并保留旧锚点 `Blank`（`snap.0001` `352dded6…`），不产生 `GrayOverride`。
- **initialWorld 全树自洽校验与未知字段**：`WorldState.ToWorldJson()` 输出模型完整 JSON 形状；`ReplayVerifier.VerifyFixture` 在引擎重建后执行 `JsonComparer.Compare(root["initialWorld"], engine.GetCurrent().World.ToWorldJson(), "$.initialWorld", 0, 0)`，计入 `InitialWorldChecked=292` 与总 `Checked=24774`。回归 `initial_world_full_tree_self_consistency_rejects_unknown_fields` 断言基线 `InitialWorldChecked=292`、`InitialChecked=291`、`Checked=24774`，并验证 `objects.guest.01.zzz`、`objects.badge.01.extra`、顶层 `zzz`、`relations.zzz`、`proofTags.cup.06.zzz`、删除已知 `objects.guest.01.raised` 都产生精确路径差异；已知值篡改 `objects.guest.01.visible=false` 通过自洽层但由 `$.initialState.resultHash` 捕获；缺失 `relations` / `objects` 为数组等畸形 `initialWorld` 返回可读 `$.initialWorld` 差异而不抛异常。
- **TS 草稿校验空值修复**：`src/rules.ts` 的 `selectorGuaranteesType` / `selectorGuaranteesIdentity` / `selectorStructuralType` 改为可空安全并容忍畸形对象；`subject` 为 `null`、缺失、数字、字符串、数组、布尔、`{}`、`{kind:null}` 时，8 种动作不再抛 `TypeError`，`Ring` 返回 `[INVALID_RULE@subject, ACTION_SUBJECT_MISMATCH@action]`，与 C# `DraftValidator` 诊断序列一致。TS 新增 `test/phase5-focus-badge-validation.test.ts` 6 项回归（P5.1–P5.6）。
- **独立差分实测（本地临时 harness，不写入仓库）**：用同一份 `scenarios.json` 分别驱动 TS `RuleEngine` + `replay/projection.ts` 与 C# `RuleEngine` + `Projector.ProjectState`，对 **8 个场景 / 50 个步骤**的完整 `ProjectState` 投影、归一化世界树及全部时间线快照元数据（snapshotId/parentId/branchId/children/round/hash/规则槽/灰规/锁/解锁/evidenceAtInput/world）做深度比较，并对 **73 个草稿变体**（8 动作 × 9 种缺失/畸形 subject + 重复 ID）比较 `validateDraft` 输出：**逐字段 0 差异（场景 50/50 步一致，草稿 73/73 一致）**。场景覆盖：`badge_display_operator`、`badge_display_validation_negatives`、`combo_b_focus_backtrack`（15 步）、`focus_basic_and_invalid`（14 步）、`gray_override_name`、`gray_override_owner`、`gray_override_identity_blocks_combo_b`、`gray_multi_conflict_keeps_anchor`。

## 4. 实现内容（纯 C# 可复用逻辑）

| 文件 | 职责 |
| --- | --- |
| `src/Mixiang.Rules/CanonicalJson.cs` | 对齐 JS `JSON.stringify`/`stableStringify` 的规范 JSON 与 SHA-256：对象键 Ordinal 递归排序、数组保序、仅转义 `"`/`\`/控制字符、非 ASCII 中文与 `≥≠≤` 字面 UTF-8。 |
| `src/Mixiang.Rules/Collation.cs` | `JsCollation`：Node `localeCompare` 的 ASCII 主/三级权重确定性对照（标点/数字/字母分档、字母忽略大小写共享主权重、小写先于大写）。 |
| `src/Mixiang.Rules/DraftValidator.cs` | 草稿校验（TS `validateDraft`/`validateRule` 对照）、`ValidationIssue`/`RuleValidationException`；含 Ring 非对象主体与空 ID 重复修复。 |
| `src/Mixiang.Rules/WorldState.cs` | 世界状态、关系、轮次统计、异常/冲突、证明标签/`proofLedger`、规范化与 `ToHashJson`；`ToWorldJson` 用于 `initialWorld` 全树自洽校验（未知字段不被静默裁剪）。 |
| `src/Mixiang.Rules/Rules.cs` | 规则 AST 解析、实体解析、条件求值（`Existence`/`Property`/`Count`/`Relation` 含未绑定变量通用展开/`Streak`）、绑定过滤器、保留证据属性（`retainedEvidenceType`/`isRetainedCupOwner`）。 |
| `src/Mixiang.Rules/Core.cs` | 事件、trace、快照、`EvidenceSlot`、`computeGoal`（履约/合法离席/阻断原因）、`IsEligibleGuest`、最近宾客/冻结位置/锚点。 |
| `src/Mixiang.Rules/Engine.cs` | 引擎与事件循环：`Ring`/`SilentOpen`/`Focus`/`ManualLeave`/`Backtrack`、证据槽 `RetainEvidence`/`ClearEvidence`/`GetEvidence`、灰规激活与 `autoActivateOnProof`、动作 `Ring`/`Raise`/`Become`/`SeatAt`/`Belong`/`Follow`/`Face`/`Display`（Reflection 对象与 Badge 名字令牌）、`TargetAmbiguous`、证明标签与 ledger、灰色优先/互斥、合法离席签发、`ResidualSeat`、永久锁、上限与精确循环保护、ResultHash。 |
| `src/Mixiang.Rules/Poses.cs` | 只读加载 `nodes.json` 的 `rest`/`rotationXYZW`；杯基准位姿（举起 `y+0.385`、`cup.06` 未举起去倾斜单位四元数、无主悬空只在开轮后成立）。 |
| `src/Mixiang.Rules/Chapter.cs` | 章节里程碑/阶段/提示权重/表现相位/警告/原因派生（由真实快照事实与分支历史推导，覆盖 danger/dangerSeated/ruling/ending/free 与危险/安全区分）。 |
| `src/Mixiang.Rules/Projection.cs` | 把快照投影为夹具 `ExpectedState` 形状（只读观察，不含预期常量）。 |
| `src/Mixiang.Rules/Compare.cs` | 字段级深度比对器：数组顺序、对象键集合、字符串/布尔/null/整数精确比对；仅 `cupPoses.cup.NN.basePosition/baseQuaternion[N]` 使用 `\|expected-actual\| <= 1e-6`；布尔差异按值比较并输出 JSON 路径。 |
| `src/Mixiang.Rules/Verifier.cs` | 独立 v1 规格（`REQUIRED_CASES`、`TRUSTED_VOCABULARY`、`TRUSTED_GRAY_RULES`、配置常量与容差上限）、配置/容差漂移校验、全案例结构校验、`initialWorld` 全树自洽校验（含畸形结构可读报错）、行为层支持 `ring/silentOpen/focus/backtrack/retainEvidence/clearEvidence/manualLeave` 并覆盖全部 6 个案例。 |
| `tests/Mixiang.Rules.Tests/Program.cs` | 零依赖控制台测试套件（37 项，含六案例/27 操作校验、回溯分叉与证据隔离、危险/安全结局、手动离席/绕过证明链负例、Badge Display 正反例、focus/组合 B/回溯、灰规优先正反例、initialWorld 全树/未知字段/畸形结构负例、草稿校验边界、既有组合 A/C/ResidualSeat/排序/回滚负例）；`MakeArray` 助手使构造 API 兼容 STJ 8/10。 |
| `src/Mixiang.Rules/NetStandard21Polyfills.cs` | 仅 netstandard2.1 编译的内部编译器属性 polyfill（`IsExternalInit`/`RequiredMemberAttribute`/`CompilerFeatureRequiredAttribute`/`SetsRequiredMembersAttribute`）。 |
| `src/Mixiang.Rules/packages.lock.json` | `netstandard2.1` 目标 NuGet 还原锁定图（`System.Text.Json 8.0.6` + 3 个传递包；`net10.0` 为空）。 |
| `tests/Mixiang.Rules.CompatTests/` | net10 测试宿主 + 自定义 `AssemblyLoadContext`：按 `packages.lock.json`/`project.assets.json`/NuGet 缓存预检 4 个依赖的 TFM、来源与 SHA-256，精确断言 5 DLL 闭包（排除框架提供项），复用同一份 37 项测试，并含 net8.0 同版本资产替换与夹带框架 DLL 的可重复负例。`MiniJson.cs` 为不引入 System.Text.Json 的元数据 JSON 读取器。 |

确定性要点：所有字典使用 `StringComparer.Ordinal`；仅 TS 使用 `localeCompare` 的排序位点改用 `JsCollation`（其余 TS 默认 `.sort()` 保持码元序）；事件 `serial` 单次输入内单调递增；同批事件按 `RoundStarted=0/ObserveStarted=0/BellRung=1/RaiseSucceeded=2/AllSeatedRaised=3/Leave=4` 排序并稳定排序；`sum/round` 用 JS 风格 `floor(x+0.5)`；不使用时间、随机数、环境 locale 或哈希集合迭代顺序；引擎不读取夹具 `expect`。

## 5. 未覆盖项与已知边界

1. **操作与输入边界**：`focus` 已纳入运行时与 `Verifier` 行为覆盖（注视/移开/再次聚焦/非法目标/组合 B/回溯分叉）；`Display` 已覆盖 `Reflection` 显示对象与 `Badge` 文字令牌 `OperatorName`/`Blank` 运行时（不含任意文本；席位/杯子令牌与工牌对象目标明确拒绝）；`Raise` 的 `remove` 极性仍由校验拒绝；`manualLeave`/`retainEvidence`/`clearEvidence`/`focus` 行为已实现并有回归，但冻结夹具 27 操作本身不包含这些操作（在测试/临时差分 harness 中额外验证）；未覆盖 Unity/3D UI 侧注视动画与工牌叠印表现。
2. **灰规与动作覆盖**：灰规 G/L/N 的常规路径（自动激活、登记、签发合法离席、确认）已覆盖；`GrayOverride` 单值属性已用自定义灰规独立验证 `Name`/`Owner` 及身份 `Guest` 增删（灰规优先、赢家来源、被拒来源、异常键与哈希均与 TS 一致）；`Follow`/`Face`/`Reflects` 走同一单值属性实现但未各自单独构造灰规回归；多灰规异值已验证保留旧锚点与 `MutualExclusion`，但三组及以上灰规/跨属性组合优先级未穷举。目标并列目前仅覆盖 `nearestGuests`（`TargetAmbiguous` + `tie`）；其他表达式并列按同一 `ambiguous` 路径实现但未由夹具单独实测。
3. **条件覆盖**：`Relation` 绑定展开已由 `combo-a-6of6` 的 `A.R3` 与 `F.reflection` 实际验证；`Existence`/`Property`/`Count`/`Streak` 由六案例及变体覆盖；旧草稿字符串 identity 值兼容分支未单独测试。
4. **排序边界**：`JsCollation` 为 ASCII 标识符的 ICU 默认主/三级权重对照，已用 Node v26.13.0/en-US 向量及混合大小写变体全字段验证；未实现完整 ICU 多语言/locale 变体、变音符二级权重或非 ASCII CJK 排序，非 ASCII 仅按码点确定性回退。若未来夹具使用非 ASCII ID 或不同宿主 locale，应以固定规则/升级规格方式另行核对。
5. **哈希浮点边界**：当前 ResultHash 载荷只含整数/布尔/字符串/null；`StableJson` 对非哈希浮点字段只做调试用最短往返近似，不作为已验证的 JS 浮点格式实现。
6. **章节与表现**：`Chapter.cs` 按 `chapter.ts` 公式实现阶段/权重/提示；本机字段验证已覆盖 `prologue`、`bell`、`retain`、`nearest`、`seatMaster`、`reflection`、`proof`、`registration`、`danger`、`dangerSeated`、`ruling`、`ending` 与组合 A 沙盒 6/6；`free` 分支（达成安全结局后继续实验）与更复杂多分支历史路径未在 C# 夹具实测。
7. **跨分支重复/并发**：C# 单引擎顺序提交与回溯已验证；多引擎并发或同一快照并行提交的线程安全未设计/未测。
8. **平台与 Unity**：仅在 macOS arm64 + 便携 .NET SDK 10.0.405（.NET 10 控制台）实测；已额外完成 netstandard2.1 多目标独立编译与 net10 宿主强制加载 STJ 8.0.6 的 37/37 验证（§1.3），但未在 Unity EditMode/PlayMode、Windows、Linux、移动端或 IL2CPP/AOT 下运行；未验证 Unity 侧 JSON 库、`Quaternion` 符号/手性/坐标转换或动画插值；未测性能/内存与多线程；不宣称全平台等价。浏览器 3D 视图为此前在 Orca 内置浏览器桌面视口单独验证的既有记录（见 [`rule-engine/README.md`](../README.md)），不是本轮 C# 复验，也不代表 Unity 运行结果。
9. **校验边界**：TS `validateDraft` 已修复 `subject` 为 `null`/缺失/畸形时的 `TypeError`，本次差分覆盖 8 动作 × 9 种畸形 subject（73 个草稿变体输出完全一致）；更早复审报告提到的 9 处其他畸形值诊断消息文本差异（如 `null` vs `undefined` 文案）未在本轮统一。C# 对 `initialWorld` 顶层未知字段更严格（TS 自洽比较会忽略顶层额外键而 C# 全树比较报错），这是为落实“未知字段不被静默丢弃”而有意收紧；`initialWorld` 自洽层本身不替代独立 S0 规格/生成器重建，合法形状的已知值篡改由独立 `initialState`/哈希/案例重放层捕获；畸形 `initialWorld` 目前以 `$.initialWorld` 聚合差异报告而非逐字段路径。
10. **写入边界**：C# 侧只读冻结夹具与 `nodes.json`，不提供重新生成/覆盖夹具命令；TS 仅最小修复 `src/rules.ts` 空值保护并新增测试，未改冻结夹具、玩法设计、美术或编辑器；本次兼容性验证仅改 C# 库/测试/文档并新增 CompatTests 与 lock 文件，不改规则玩法、夹具、`nodes.json` 或二进制产物；所有改动仅本地提交，未推送远端。

## 6. TS 回归复跑（当前 `c3ad7df`：92/92；冻结夹具/玩法/美术/系统配置未改）

```sh
cd rule-engine   # 从仓库根目录
node --version          # v26.13.0
npm test                # 92 passed, 0 failed（c3ad7df 前为 86 项；新增 P5.1–P5.6 共 6 项）
npm run replay:verify   # 初态 1 项 + 6 案例 / 27 操作，24774 项，0 差异
```

- 冻结夹具（v1）SHA-256 仍为 `63ed9cebdba87c9ecff34b899aa8b845df5f733b276657c7bfcf9c72c6e03844`，`nodes.json` SHA-256 仍为 `93b4fb1a3a11927b75728036de3913586028b0b169e023cd140b09c81a76e26a`（运行前后一致）。
- 当前实测代码版本 `c3ad7df` 的代码改动位于 `rule-engine/csharp/`（`Engine.cs`/`Verifier.cs`/`WorldState.cs`、`tests/.../Program.cs`）以及 TS 最小空值修复 `rule-engine/src/rules.ts` 与新增测试 `rule-engine/test/phase5-focus-badge-validation.test.ts`；本次仅修订 `rule-engine/README.md`、`rule-engine/replay/README.md`、`rule-engine/csharp/README.md` 三份文档，未改代码、冻结基准、玩法设计、美术或 `art/`，未安装软件，仅本地提交，未推送远端。

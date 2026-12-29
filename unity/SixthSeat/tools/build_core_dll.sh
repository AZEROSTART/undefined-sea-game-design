#!/bin/sh
# 从仓库内真实 C# 规则核心源码重建 netstandard2.1 产物并复制到 Unity 工程。
# 需要 .NET SDK 10（dotnet 在 PATH，或用 DOTNET 指定可执行文件）；首次还原 netstandard2.1 目标需 NuGet 可用。
#
# 可重复构建（与检出目录无关、DLL 内无本机路径）：
#   - DebugType=none：不把 PDB 路径写入 PE 调试目录；
#   - PathMap=<仓库根>/=/src/：把源码路径映射为与机器无关的 /src/...；
#   - Deterministic=true、ContinuousIntegrationBuild=true、IncludeSourceRevisionInInformationalVersion=false：
#     不写入构建时间/git 哈希，相同源码与工具链在不同路径产出逐字节相同的 DLL；
#   - 输出到独立临时目录：不依赖 bin/obj 旧残留。
# Unity 6000.7.1f1 自带 System.Text.Json 10，会把对 System.Text.Json 8 的引用统一到内置 10；
# 因此工程只放 Mixiang.Rules.dll，不复制 STJ/Encodings.Web/Bcl/Unsafe 等 NuGet 依赖 DLL。
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
PROJECT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
REPO_ROOT=$(CDPATH= cd -- "$PROJECT_DIR/../.." && pwd -P)
DOTNET_BIN=${DOTNET:-dotnet}
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
export DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_CLI_HOME=${DOTNET_CLI_HOME:-${TMPDIR:-/tmp}/mixiang-dotnet-home}
export NUGET_PACKAGES=${NUGET_PACKAGES:-${TMPDIR:-/tmp}/mixiang-nuget}

OUT_DIR=$(mktemp -d "${TMPDIR:-/tmp}/mixiang-core-build.XXXXXX")
cleanup() { rm -rf "$OUT_DIR"; }
trap cleanup EXIT INT TERM

cd "$REPO_ROOT/rule-engine/csharp"
"$DOTNET_BIN" build src/Mixiang.Rules/Mixiang.Rules.csproj -c Release -f netstandard2.1 -o "$OUT_DIR" \
  -p:DebugType=none \
  -p:Deterministic=true \
  -p:ContinuousIntegrationBuild=true \
  -p:IncludeSourceRevisionInInformationalVersion=false \
  -p:PathMap="$REPO_ROOT/=/src/"

DLL="$OUT_DIR/Mixiang.Rules.dll"
# 确保二进制内没有本机用户目录等私人绝对路径。
if strings -a "$DLL" | grep -q "$HOME"; then
  echo "构建产物仍包含本机绝对路径（$HOME），拒绝复制" >&2
  exit 1
fi
mkdir -p "$PROJECT_DIR/Assets/Plugins/Mixiang"
cp "$DLL" "$PROJECT_DIR/Assets/Plugins/Mixiang/Mixiang.Rules.dll"
echo "copied Mixiang.Rules.dll sha256=$(shasum -a 256 "$PROJECT_DIR/Assets/Plugins/Mixiang/Mixiang.Rules.dll" | awk '{print $1}')"
echo "消费的 Unity 内置 System.Text.Json：Unity 6000.7.1f1 安装目录 Scripting/BCLExtensions/runtime/netstandard2.1/System.Text.Json.dll (10.0.0.0)"

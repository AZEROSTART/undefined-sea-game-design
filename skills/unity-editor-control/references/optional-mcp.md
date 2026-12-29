# 可选：Unity CLI 的 MCP 模式

Unity CLI 自带 `unity mcp`，可把同一套 Pipeline 命令以 MCP stdio server 暴露给 MCP 客户端。**能跑 shell 时优先用 `unity command`**（更直接、返回完整结果、便于显式锁定 `--project-path`）；只有客户端只能接 MCP 时才需要本节。

## 约束

- 始终带 `--project-path <Unity 项目目录>` 锁定目标实例；不要让它自动猜实例。
- **不要运行 `unity mcp configure <client>`** 修改 Claude/Codex/Cursor/VS Code 等客户端配置，除非用户明确要求且知道会写哪些文件；该命令会写用户级/项目级配置，属于需要授权的副作用。只读查看可用 `unity mcp configure --list --format json`。
- 不要把本机端口、路径、令牌写入仓库；MCP 只是本地 stdio 桥接，不需要在仓库保存配置。
- MCP 工具和 CLI 共享 Editor 状态：Play、编译错误、对话框、Safe Mode、域重载的限制完全相同。

## 启动与工具过滤

```bash
# 默认 stdio MCP 服务器（供 MCP 客户端启动）
unity mcp --project-path "$P"

# 只暴露需要的工具，降低上下文与误操作面
unity mcp --project-path "$P" --tools editor_status,editor,scene,gameobject
# --tool-groups 每组一个工具；--exclude-annotations destructive 可隐藏破坏性工具
```

工具名不带组前缀时会按工具名精确匹配（例如传 `--tools editor_status,editor,scene,gameobject` 只暴露 `editor_status`；组名不等于工具名）；要按组暴露用 `--tool-groups`。先用 `unity command --project-path "$P" <group>` 找到命令名，再决定暴露哪些工具。

## 只读探测（推荐先做）

通用脚本内置只读取证探测，不写任何配置：

```bash
python3 scripts/unity_editor_ctl.py --project-path "$P" mcp-probe --tools editor_status --call editor_status
```

它等价于以下 JSON-RPC 流程（stdio，一行一个 JSON）：

1. `initialize`：`protocolVersion: "2024-11-05"`，读取 `serverInfo`、`capabilities`；
2. 发送 `notifications/initialized`；
3. `tools/list`：统计工具数量与名称；
4. `tools/call`，例如 `{"name":"editor_status","arguments":{}}`：结果在 `result.content[0].text`（通常是 JSON 字符串）。

预期：`serverInfo.name == "unity-mcp"`，`editor_status` 返回 `status: ready` 等实例状态。探查结束终止自己启动的 `unity mcp` 子进程。

## 与 CLI 的分工

| 场景 | 建议 |
| --- | --- |
| 终端 / 自动化脚本 / CI | `unity command --project-path ...`；安全封装用 `scripts/unity_editor_ctl.py` |
| MCP 客户端内只读查看状态、层级、截图 | `unity mcp` + 工具过滤；先做只读调用 |
| 写操作/构建/Play/输入模拟 | 明确目标与权限后再调用；同样要读回状态验证并失败安全退出 |

不要通过 MCP 绕过项目、条款、Safe Mode 或未保存场景的保护；也不要为了测试 MCP 去改用户客户端配置。

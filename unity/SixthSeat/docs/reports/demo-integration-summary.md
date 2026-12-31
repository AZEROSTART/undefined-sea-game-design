# 《谜向》首关 Demo 整合验收摘要（`feat/sixth-seat-demo`）

- 独立工作树：仓库外独立同级工作树 `sea-story-demo`（分支 `feat/sixth-seat-demo`；未改其他工作树、`main` 以外的远端分支或 bot 目录）；独立 Unity `Library/`、日志与中间输出均固定在本工作树 `Logs/`，未与其它工作树共享 Unity 实例。
- 基线：`sea-sixth-seat-story` 的提示修订 `1982c1b`（父提交 `4f485e5`）；以其新建分支 `feat/sixth-seat-demo`。
- 同步时点核对：`origin/art/story-cinematics` 已正式推送为 `8f4854c`（协调者确认三尺寸各 38 项自测通过，本分支再次实测三尺寸各 50 项通过），因此按原任务继续完成第二步整合。
- 最终组成（全部确认整合）：
  1. 提示/界面修订与撤销回 S0 恢复基线：`1982c1b`；
  2. 独立程序合成音频模块：`5619e31`（合并提交 `f460906`）；
  3. 三段实机演出（开场 `Opening`、危险入席 `Danger`、安全脱身 `Escape`）：`8f4854c`（合并提交 `2775f3a`，资源原样合并自 `art/story-cinematics`）；
  4. 整合测试工程增量（仅测试/录屏支持，不改玩法、美术、材质、Shader、场景或规则核心）：`MixiangAudioTap` 可选流式 WAV 采集（`-mixiang-audio-record` / `-mixiang-audio-record-go`）、`Bootstrap` 仅在显式传参时启用、`StateProbe` 追加只读音频/演出遥测、`CinematicAcceptance` 追加 12 项音频同步断言（38 → 50 项）、`real_input_story.swift` 追加真实键盘 `[`/`]`/`M`、三次预演/结局音/演出的同步与自身 PID 窗口定位、`tools/record_real_demo.sh` 录屏脚本。

## 1. 验收矩阵（最终整合构建，macOS 26.6.2 arm64 / Apple M5 Metal / Unity 6000.7.1f1）

| 验收 | 入口 / 范围 | 结果 | 证据 |
| --- | --- | --- | --- |
| 构建 | `tools` 构建 macOS arm64 Player（Mono2x） | `result=Succeeded totalErrors=0 totalWarnings=0` | 本机保留 `unity/SixthSeat/Builds/SixthSeat.app` |
| 编辑器进程内自检 | `RunSelfTest`（`-batchmode`） | **PASS 62 / 0** | `docs/reports/editor-selftest-report.txt` |
| 剧情全量 + 十条路线 + 提示/预演/撤销回归 | 播放器 `-mixiang-story-acceptance -mixiang-story-scope all`，1500×900 | **PASS 130 / 0**（主线 10 快照、A–D/H1–H3/X1–X2/W 十条路线、12 项反例、预演无副作用、撤销/回溯/分叉、新提示/报错/撤销回 S0/空规则/过滚 13 项） | `docs/reports/player-story-acceptance-1500x900.txt` |
| 三尺寸主线验收 | 播放器 `-mixiang-story-scope mainline`，1280×800 与 1024×768 | 各 **PASS 49 / 0**（四槽不溢出、52 控件在面板内、固定错误区无位移） | `docs/reports/player-story-acceptance-1280x800.txt`、`-1024x768.txt` |
| 音频 / 音量 / 预演静默 / 撤销 | `tools/verify_audio.sh` → `-mixiang-audio-acceptance`（1280×800） | **PASS 47 / 0**（静音与 Volume 0 最终输出全零、Volume 0.4 相对 0.8 RMS≈0.5、预演无新声部/无污染、撤销与回溯与重开立即停瞬态并同步悬空层、危险/安全结局真实波形区分） | `docs/reports/player-audio-acceptance.txt`、`docs/reports/audio-ffmpeg-analysis.txt` |
| 三段演出 + 跳过 + 回溯 + 声音同步（三尺寸） | `tools/verify_cinematics.sh`（1500×900 30fps 全量）+ 1280×800 / 1024×768 `-mixiang-contact` 5fps | 三尺寸各 **PASS 50 / 0**：Opening 5.6s / Danger 5s / Escape 6s 完整播放并恢复相机/HUD/拾取；Esc/空格跳过不多响一次钟；Z/退格中途取消并执行撤销/重开；Jump 回溯不重播演出与结局音；继续探索取消；沙盒 6/6 不触发演出且只播沙盒音；追加 12 项音频同步断言（开场仅环境声、危险/安全结局音与演出同帧起播、跳过保留结局音、撤销/重开立即停结局音、空格不多响钟声） | `docs/reports/cinematic-acceptance-1500x900.txt`、`-1280x800.txt`、`-1024x768.txt` |
| 真实系统级输入（真实 CGEvent，整合构建普通游玩） | `tools/record_real_demo.sh` → `real_input_story.swift`（1500×900，真实鼠标/键盘 + 只读探针） | **PASS 67 / 0**：3D 钟/底坞/滚动面板按钮/52 槽位控件真实点击；真实键盘 `[`/`]` 音量 0.8→0.7→0.8、`M` 静音后有效增益 0 再恢复、`Backspace/Space/Z`；开场 5.6s 仅环境声（无钟/无结局音）；危险 6/6 演出与 danger 结局音同时开始并完整恢复 HUD；安全 6/6 演出与 safe 结局音同时开始并完整恢复 HUD；两次预演均 `ignoredPreview+1` 且 `acceptedDelta=0`；撤销停 10 个瞬态并关悬空层；全程音频错误 0 | `docs/reports/real-input-story-evidence.json`、`docs/reports/real-input-story.log`、`docs/screenshots/real-story-*.png`（13 张） |
| 带声音实机录屏 | 同一局真实输入：窗口 `screencapture -v -l` + Player `AudioListener.OnAudioFilterRead` 最终混合输出连续 WAV → ffmpeg | **82.50s / 13.55 MB**，H.264 1724×1188 + AAC 160k 48kHz 立体声；Integrated ≈ **-27.1 LUFS**，True peak ≈ **-7.3 dBFS**，无削波；音画由起点信号对齐（开场 5.6s 仅环境声，首声玻璃钟起音约 6.65s，画面 5/6 切换落在相邻 0.5s 采样帧之间） | `docs/audio/mixiang-demo-real-input.mp4`、`docs/audio/mixiang-demo-real-input-poster.png`、`docs/reports/demo-recording-ffmpeg-analysis.txt`、`docs/reports/demo-recording-summary.txt` |

## 2. 关键结论

- **新提示不影响玩法**：整合构建 1500×900 全量 130/0 与另两尺寸各 49/0 全部通过，十条路线、反例、预演、撤销回 S0 恢复基线、空规则实验、固定错误区与滚动修订与 `1982c1b` 行为一致；真实输入同样走完主线并得到相同快照序列与结局判定。
- **实机音频正常且与演出同步**：普通游玩挂载音频与三段演出后，真实输入 67/0 与三尺寸演出验收各 50/0 均通过；开场期间无钟声/结局音，危险与安全结局音在提交帧即进入 `EndingActive=danger/safe`，与 `StoryCinematics.Playing` 同帧开始；跳过不改变结局音，撤销/重开立即停掉结局与瞬态，回溯不重播结局音；预演仍完全静默且不产生任何声部。
- **跳过与回溯**：Esc/空格跳过不产生额外钟声（`BellAcceptedCount` 不变、快照不变）；Z 中途撤销、Backspace 中途重开、Jump 回溯、继续探索、沙盒 6/6 行为全部符合 `art/story-cinematics` 契约，同时音频状态同步复位。
- **音量控制**：真实键盘 `[`/`]` 每次 ±0.1 与 `M` 静音切换在实机普通游玩中生效，探针记录 `muted/volume/effectiveGain`，音频验收独立验证静音/0 输出为数字零、0.4 相对 0.8 减半；录屏音轨包含这些真实按键后的声音变化。

## 3. 交付物

- **本机可玩程序**：`unity/SixthSeat/Builds/SixthSeat.app`（macOS arm64，按 `.gitignore` 不入库，保留在工作树内）。
  - 启动：`open -na "unity/SixthSeat/Builds/SixthSeat.app" --args -screen-fullscreen 0 -screen-width 1500 -screen-height 900`，或 `sh unity/SixthSeat/tools/play_story.sh`。
- **带声音实机录屏**：`docs/audio/mixiang-demo-real-input.mp4`（82.50s）；封面 `docs/audio/mixiang-demo-real-input-poster.png`；短试听 `docs/audio/mixiang-audio-preview.m4a`（25.16s）。
- **复现命令**（工程目录 `unity/SixthSeat`）：
  ```sh
  MIXIANG_SKIP_REAL_INPUT=1 sh tools/verify_story.sh
  sh tools/verify_audio.sh
  sh tools/verify_cinematics.sh          # 1500x900 全量；1280x800/1024x768 用 -mixiang-cinematic-check <dir> -mixiang-contact
  MIXIANG_SKIP_BUILD=1 sh tools/record_real_demo.sh
  ```

## 4. 如实说明的边界

- 仅构建并实测 macOS arm64 Mono2x Metal 本机 Player；Windows/Linux、IL2CPP、WebGL、移动端与手柄未验证。
- 真实输入由 Swift `CGEvent(.cghidEventTap)` 注入，非人手物理操作；截图/录屏来自真实窗口（`screencapture -l` / `-v -l`，按本脚本启动的 Player PID 精确选窗）。
- 录屏音轨是 Player 最终混合输出（`AudioListener.OnAudioFilterRead` 只读抽头、送往音频设备前），不是麦克风声学录音；未测量房间/设备频响。录屏画面含 macOS 窗口标题栏；`M`/`[`/`]` 无屏上提示，其效果由只读探针与音轨验证。
- 本轮未重跑前序分支的 `-mixiang-autoplay` 三尺寸、`-mixiang-keeper-acceptance`、`tools/verify_editor_control.py`、图形 Editor Play 与 `RunEditorRenderVerify`；对应报告与截图保留为前序分支历史证据。未用 CGEvent 逐尺寸逐路线重跑十条路线（十条路线由 1500×900 播放器全量验收入口覆盖，真实 CGEvent 覆盖主线）。
- 远端 `main` 仍为基于 `169196b` 的线性前驱；在获得本次“完整验收后合并并推送 main”的授权后，按普通快进推送并核对远端 SHA（详见交付消息）。

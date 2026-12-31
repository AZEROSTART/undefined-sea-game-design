# 《谜向》第六席 · 音频短试听与带声音实机录屏（`feat/sixth-seat-demo` 整合 `feat/story-audio`）

本目录音频均取自真实 Player 的最终混合输出（`AudioListener.OnAudioFilterRead` 只读抽头，48kHz 立体声，默认音量 0.8）：

| 文件 | 说明 |
| --- | --- |
| `mixiang-demo-real-input.mp4` | **带声音实机录屏**（82.50s，H.264 1724×1188 + AAC 160k 48kHz 立体声，约 13.5 MB）：Swift `CGEvent` 真实鼠标/键盘在整合构建的 macOS Player 上走完主线（开场演出 5.6s → S0 → 敲钟 5/6 → 保留异常 → 预演静默 → 实验一/二/三/证认 → 危险 6/6 演出 5s → 安全结局 6/6 演出 6s → 继续探索 → 重开/撤销），并包含 `[`/`]` 音量与 `M` 静音真实按键。画面为窗口实拍（`screencapture -v -l`），声音为同一局 Player 最终混合输出连续写出（`-mixiang-audio-record`），由 ffmpeg 以同一起点信号对齐合成。真实输入 67/0；详见 `docs/reports/demo-recording-summary.txt`、`demo-recording-ffmpeg-analysis.txt`、`real-input-story-evidence.json` |
| `mixiang-demo-real-input-poster.png` | 上述录屏 5s 处的封面帧（开场演出末段） |
| `mixiang-audio-preview.m4a` | 25.16s 短试听，AAC 160k / 48kHz 立体声（推荐直接播放） |
| `mixiang-audio-preview.wav` | 同一内容的无损 PCM s16le 母本，约 4.8 MB |
| `mixiang-audio-preview-waveform.png` | ffmpeg `showwavespic` 生成的 1400×360 双声道波形图 |

试听顺序（片段间留约 0.28s 静音）：

| 时间（约） | 内容 | 听点 |
| --- | --- | --- |
| 0.00–2.60s | S0 基础环境声 | 12s 无缝暗色长音，能量集中在 140–600Hz，克制不轰炸 |
| 2.88–6.28s | 真实敲钟 5/6 | 单声玻璃钟 + 五杯 0.09s 错峰轻碰 + `all.seated.raised` 碰杯；随后第六杯悬空层淡入 |
| 6.56–8.86s | 第六杯悬空（`cup.06` 无主） | 小二度微颤循环，叠在环境声之上仍保留暗色底噪 |
| 9.14–10.44s | 时间线回溯 `timeline.jump` | 两音下行玻璃提示音，悬空层按目标快照对齐 |
| 10.72–12.12s | 从 5/6 撤销回 S0 | 下行玻璃回卷音；悬空层淡出，回到 S0 基础环境声 |
| 12.40–17.30s | 危险 6/6 结局 | 单声部低音簇（D–Eb–Ab）+ 小二度玻璃裂响；250Hz 以下能量占约 83% |
| 17.58–23.08s | 安全结局 6/6 | D 大三和弦 + 上行玻璃风铃；质心约 320Hz，明显比危险结局暖而亮 |
| 23.36–25.16s | 重开回 S0 | 低闷响 + 下行两音，2s 内尾部收干净，只剩环境声 |

完整校验数据见 `docs/reports/player-audio-acceptance.txt` 与 `docs/reports/audio-ffmpeg-analysis.txt`；复现：`sh unity/SixthSeat/tools/verify_audio.sh`。

带声音实机录屏复现：`sh unity/SixthSeat/tools/record_real_demo.sh`（重建/复用本工作树 Player → `tools/real_input_story.sh` 真实系统级输入主线 → 窗口录屏 `screencapture -v -l` + Player 最终混合输出连续 WAV 抽头 → ffmpeg 合成 `mixiang-demo-real-input.mp4` 并更新真实输入证据、10 张 `real-story-*.png` 与 ffmpeg 分析）。录屏声音是 Player 真实最终混合 PCM（引擎送往音频设备前），不是麦克风对扬声器的声学录音；`M`/`[`/`]` 无屏上提示，声音变化可在录屏音轨中听出，状态由只读探针记录在 `real-input-story-evidence.json`。

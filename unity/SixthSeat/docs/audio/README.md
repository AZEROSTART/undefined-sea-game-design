# 《谜向》第六席 · 音频模块短试听（`feat/story-audio`）

本目录文件全部由真实 Player 的最终混合输出采集而来（`AudioListener.OnAudioFilterRead`，48kHz 立体声，默认音量 0.8）：

| 文件 | 说明 |
| --- | --- |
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

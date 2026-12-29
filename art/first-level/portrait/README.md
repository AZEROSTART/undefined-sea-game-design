# 第六席 · 递牌者审图样板

左旧右新见 Comparison.png。Head、Hand 为临时相机，Table 使用原 Hero。审图来自 Blender 源场景。运行时沿用现有导出器的简化与透明策略，材质高光可能不同。静态分件可编辑，未绑定骨骼。握持依靠造型接触，未做物理约束。

在本目录运行以下命令。使用 Blender 5.3.1、Python Pillow 与 zstd。先运行构建，再打包一次。打包移除 PNG 中的本机文件记录。

```sh
blender --factory-startup -b ../source-release/v2/sixth.blend --python-exit-code 1 -P build.py
blender --factory-startup -b ../source-release/v2/sixth.blend --python-exit-code 1 -P views.py -- Old
blender --factory-startup -b sixth.blend --python-exit-code 1 -P views.py -- Table New Head Hand
python3 package.py
blender --factory-startup -b sixth.blend --python-exit-code 1 -P export.py
```

候选 runtime/sixth.glb 共 146,944 三角面，比原版多 13,008。导出后回读校验 31 个网格节点、双机位、六杯独立移动及双机位杯、牌、人物采样点首个射线命中。与原 manifest 对照，只有 RT_Guest_05 的组成与包围盒变化。射线采样不覆盖整块轮廓或引擎透明排序。

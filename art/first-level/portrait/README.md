# 第六席 · 五位守界员

Comparison.png 左旧右新，TableComparison.png 上旧下新。Head、Hand 是临时审图相机，Table 和 Survey 使用原有双机位。图片来自 Blender 源场景。运行时沿用现有导出器的简化与透明策略，材质高光可能不同。

在本目录使用 Blender 5.3.1、Python Pillow 与 zstd 复建。打包步骤压缩源文件并清除预览中的本机文件记录。

```sh
blender --factory-startup -b ../source-release/v2/sixth.blend --python-exit-code 1 -P build.py
blender --factory-startup -b ../source-release/v2/sixth.blend --python-exit-code 1 -P views.py -- Old
blender --factory-startup -b sixth.blend --python-exit-code 1 -P views.py -- New Hand Head
blender --factory-startup -b sixth.blend --python-exit-code 1 -P views.py -- Table Survey
blender --factory-startup -b sixth.blend --python-exit-code 1 -P export.py
python3 package.py
blender --factory-startup -b sixth.blend --python-exit-code 1 -P contact.py
```

候选 runtime/sixth.glb 共 170,616 三角面，比原版多 36,680。请配套使用同目录 nodes.json。RT_Badge_06 保留 badge.06 和牌面中心原点，位置与朝向随递牌动作更新。五人均保持原节点 ID 与原点。其余节点、镜头、玩法未改。

导出后回读校验 31 个网格节点、双机位、六杯独立移动及杯、牌、人物共 34 个采样点首个射线命中。contact.py 对细分后的手指和金属环做三角面相交检查。静态分件可编辑，未绑定骨骼，指腹与环有轻微相交。射线采样不覆盖整个轮廓或引擎透明排序。

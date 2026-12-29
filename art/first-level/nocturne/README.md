# 谜向 · 第六席｜暗黑未来版守界员

基于 `c434c02` 的独立美术版本。直接打开 [sixth.blend](sixth.blend) 可在五个 `Warden_0*` 层级下分别编辑脸、发、面罩、衣装和手。运行时请成对使用 [sixth.glb](runtime/sixth.glb) 和 [nodes.json](runtime/nodes.json)。本目录没有切换游戏默认资产。

[同机位对比，上为原版、下为本版](Comparison.png) · [Hero](Hero.png) · [Survey](Survey.png) · [第五席递牌](Reach.png) · [指环接触](Hand.png) · [GLB 回读主视图](runtime/Hero.png) · [GLB 回读俯视图](runtime/Survey.png)

![第一至第五席](Five.png)

| 近景 | 造型与动作 |
| --- | --- |
| [一](Seat1.png) | 黑色高领，分节式机械义手抬至肩侧，头转向空席 |
| [二](Seat2.png) | 深灰长袍叠领，手撑太阳穴，半透烟晶面罩下垂眼 |
| [三](Seat3.png) | 白发、冠饰、金属颈环与黑礼服，肩部挺直 |
| [四](Seat4.png) | 银白长发越过深紫披肩，低头抚住胸前吊坠 |
| [五](Seat5.png) | 黑制服，镜片缺口和裂纹截断光带，低头捏环递出空牌 |

保留定界局的断光面罩、空白工牌、席位和原桌面。第二、四席的柔软长褶与第一、三、五席的分层肩甲采用同一组领口和翻领结构。面部、参考模型和底稿的来源见 [SOURCES.md](SOURCES.md)。

## 验收与限制

- GLB 共 5,179,860 字节、284,352 个三角形、42 种材质、141 个绘制批次。原版 170,616 个三角形。Khronos glTF Validator 2.0.0-dev.3.10 报告 0 错误、0 警告。未测目标设备帧率。
- 31 个网格节点、引擎 ID、位置、旋转和两台相机均兼容原版。26 个非人物网格复用了上一版坐标、法线与索引，材质和上述数据逐项一致。人物更新了部件清单和范围。六只杯子在回读场景里分别抬起、检查并复位。
- 回读后两机位分别检查六杯、六牌、五人的首个命中，34/34 通过。每张牌另做 3×3 采样，含中心共 108/108 通过。源场景也检查了 108 个牌面点。首轮第一席袖口遮牌，已外移手腕、回收衣襟和调整发束。以上为静态射线抽样，未覆盖全部像素、动态移动或引擎透明排序。
- 第五席沿用底稿的递牌姿态。源文件的拇指和食指与环有轻微相交，回读后手部接触金属环，未穿过牌面或亮边。六号牌仍可单独移动。
- 静态分件，无骨骼和布料模拟。发束为几何造型。运行时简化发束、曲线和面部细分，省略细发丝、程序微纹、雨雾和场景灯。运行时图是 Blender 回读后加测试灯渲染，未在 Unity 内验收。

## 复建

使用 Blender 5.3.1、Python 3、Pillow 和 zstd，在本目录依次运行。导出脚本复用仓库中的原导出器和接触检查，`preserve.py` 按节点重组缓冲区，避免同一索引缓冲被多把椅子共用时互相覆盖。

```sh
blender --factory-startup -b ../portrait/sixth.blend --python-exit-code 1 -P build.py
blender --factory-startup -b sixth.blend --python-exit-code 1 -P check.py
blender --factory-startup -b ../portrait/sixth.blend --python-exit-code 1 -P views.py -- Old
blender --factory-startup -b sixth.blend --python-exit-code 1 -P views.py -- Hero Survey Seat1 Seat2 Seat3 Seat4 Seat5 Hand Reach
blender --factory-startup -b sixth.blend --python-exit-code 1 -P export.py -- --render
python3 package.py
```

`package.py` 核对非人物网格、去除 PNG 元数据、制作对比和五人合图、压缩源文件、检查路径与常见密钥标记。复建会覆盖本目录同名输出，手工编辑的版本请另存。

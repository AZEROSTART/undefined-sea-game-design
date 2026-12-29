# 素材来源与授权

核验日期为 2026-12-30。下列三项均通过 Sketchfab 公开模型元数据核对。其 `isDownloadable` 均为 true，许可字段均指向 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)，允许按署名等条件使用和改编。三项官方 `/v3/models/{uid}/download` 接口在未认证状态均返回 HTTP 401。没有绕过登录，没有获取模型文件，也没有在本版中使用或修改这些模型的网格、贴图、骨骼或动画。表中面数来自元数据的 `faceCount`。

| 参考页 | 作者 | 公开信息 | 面数 |
| --- | --- | --- | ---: |
| [Cyberpunk character](https://sketchfab.com/3d-models/cyberpunk-character-019f4b3fd3c74ed0bc6c8dbe9cd50d51) | [4d_Bob](https://sketchfab.com/3d_Bob) | [CC BY 4.0](https://api.sketchfab.com/v3/models/019f4b3fd3c74ed0bc6c8dbe9cd50d51) | 24,500 |
| [Faceless Vampire Lord in Black Gothic Armor](https://sketchfab.com/3d-models/faceless-vampire-lord-in-black-gothic-armor-45a0c56a3d9b45cbaa87b29318ffdeda) | [Pigcraft](https://sketchfab.com/s8819296) | [CC BY 4.0](https://api.sketchfab.com/v3/models/45a0c56a3d9b45cbaa87b29318ffdeda) | 1,922,010 |
| [Vampire Lady of the Shadows](https://sketchfab.com/3d-models/vampire-lady-of-the-shadows-aef7fdf7f2c4421d9f43e51c8961ed23) | [Ar3Designer](https://sketchfab.com/Ar3Designer) | [CC BY 4.0](https://api.sketchfab.com/v3/models/aef7fdf7f2c4421d9f43e51c8961ed23) | 314,898 |

## 实际使用

- 项目底稿来自本仓库 `c434c02` 的 [portrait/sixth.blend](../portrait/sixth.blend) 与 [portrait/runtime/sixth.glb](../portrait/runtime/sixth.glb)。保留双机位、座位、桌面、杯、工牌、钟、氛围、坐姿下摆和第五席递牌手臂等。调整上衣和袖口，重建五人的头部造型、发束、断光面罩、肩领、饰件，重做前四席的手臂和手势。场景及渲染沿用本项目权利范围。
- 面部底网及形变数据选用本机 MPFB 20261010 随附的 MakeHuman HM08 核心美术资产。基础网格文件头列名 Data Collection AB、Joel Palmius、Jonas Hauquier，2020 年 9 月以 [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) 发布。见 [MakeHuman 授权说明](https://static.makehumancommunity.org/about/license.html) 和 [MPFB 核心资产说明](https://static.makehumancommunity.org/mpfb/faq/can_i_sell_models.html)。
- `heads.py` 只读取核心 `3dobjs/base.obj` 及 `targets` 数据，截取头颈拓扑，按席位调整成年年龄、颌骨、鼻型、颧骨、眼睑、嘴角与唇部开合，标记唇面并统一比例、轴向和眼高。生成的 `faces.json.gz` 已随附，直接打开 Blender 和常规复建均不依赖插件。若需要重做形变，可运行 `python3 heads.py "$MPFB_DATA"`，变量指向上述核心数据目录。未打包插件代码或其他第三方素材包。

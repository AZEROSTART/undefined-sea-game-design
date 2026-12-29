# 谜向 · 第六席 | OpenCode 接入

本地用 GLTFLoader 载入 sixth.glb，无外部贴图、专用解码器或灯光。添加冷色半球光、左上主光、背光和暖色前补光，背景深蓝。Hero.png 和 Survey.png 是回读后加灯的 Cycles 参考图，实时透明排序和高光会因渲染器而异。相机按名称选取，画幅 5∶3，建议等比留边。已去除体积、雨尘、余烬、吊绳、椅背细线和闪点，简化球体、曲线和金属材质，保留 Crystal 透明混合。

## 坐标与拾取

nodes.json 按节点名记录引擎 id、组成、初始 position、rotationXYZW 和节点局部包围盒 min/max。均为 glTF 米制，Y 向上，Hero 朝 −Z 看，所有对象同级。编号 NN 用两位数字，依据 rule-engine/src/world.ts 的 createInitialWorld。

|节点|ID|原点|
|---|---|---|
|RT_Cup_NN|cup.01 至 06|杯底中心，杯柄、液面、杯沿和杯身同动|
|RT_Saucer_NN|无|碟底中心，含金边|
|RT_Seat_NN|seat.01 至 06|坐垫中心|
|RT_Guest_NN|guest.01 至 05|地面投影，手指随人物|
|RT_Badge_NN|badge.01 至 06|牌面中心，前五枚在胸前，第六枚在第五人手中|
|RT_Bell|bell.01|钟口中心，含钟舌与吊环|
|RT_Table|banquet.01 的视觉代理|桌面中心，Y 为 1.56|

operator.player 和 reflection.01 至 06 无实体网格。空席没有 guest.06。若人物移动，先用 guest.attach(badge) 保持世界位姿，交牌时再用 scene.attach(badge) 解挂。材质共享，单独高亮需先克隆。

按 userData.engineId 建索引，递归射线命中材质子网格后向上找带 ID 的父节点。碟子不派发事件。桌面与人物应参与深度判断，桌沿吊饰不宜用整桌包围盒阻挡。坐席被身体遮住时可用椅背或独立屏幕标记。俯视时工牌近乎侧立，建议放大触区或切回 Hero。透明钟罩可能挡住后方物体，保留多重命中并支持切换目标，透明材质可关闭 depthWrite。

## 复位与举杯

GLB 默认保留原图悬浮的第六杯。规则 S0 全杯 raised 为 false，先将第六杯落碟并清除倾斜。其余杯保留各自朝向。以下假设 gltf 与 manifest 已分别加载。
 
```js
const byId = new Map()
gltf.scene.traverse(o => {
  if (o.userData.engineId) byId.set(o.userData.engineId, o)
})
function setRaised(id, raised) {
  const cup = byId.get(id)
  const spec = manifest.nodes[cup.name]
  cup.position.fromArray(spec.rest)
  cup.quaternion.fromArray(spec.rotationXYZW)
  if (id === 'cup.06' && !raised) cup.quaternion.identity()
  if (raised) cup.position.y += 0.385
}
setRaised('cup.06', false)
```

## 重建与验证

在此目录运行 `blender -b ../v2/sixth.blend --python-exit-code 1 -P export.py`。Blender 5.3.1 实测 2,074,920 字节，133,936 三角面，31 个网格节点与两台透视相机。脚本从空场景回读，每杯单独升高 0.4 米并检查其余节点世界矩阵不变，复位后渲染两图。没有在沙盒中运行。

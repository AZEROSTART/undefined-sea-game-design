import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, statSync } from 'node:fs';
import { spawn, type ChildProcess } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import {
  RuleEngine,
  baselineRaiseRule,
  comboARules,
  comboCRules,
  formatCompletion,
  run,
  slotRules,
} from '../src/index.ts';
import type { Snapshot } from '../src/index.ts';
// @ts-expect-error - 浏览器无构建纯 JS 模块，与 Node 同步测试共用同一份实现
import * as core from '../editor/public/three3d-core.js';
import { STATIC_ROUTES, resolveStaticRoute } from '../editor/static-routes.ts';

const HERE = dirname(fileURLToPath(import.meta.url));
const ROOT = resolve(HERE, '..');
const MANIFEST = JSON.parse(readFileSync(resolve(ROOT, 'editor/public/runtime/nodes.json'), 'utf8'));

function must<T>(v: T | null | undefined, message = 'unexpected null'): T {
  if (v === null || v === undefined) throw new Error(message);
  return v;
}

test('3D 位姿规范：按 nodes.json rest/rotationXYZW，cup.06 初态落碟去倾斜，举起 +0.385', () => {
  const idx = core.indexManifest(MANIFEST);
  assert.equal(Object.keys(idx).length, 25);
  assert.equal(idx['cup.06'].rest[1], 1.605);
  assert.ok(Math.abs(idx['cup.06'].position[1] - 1.99) < 1e-6);

  const rest06 = core.computeBasePose(idx, 'cup.06', false);
  assert.deepEqual(rest06.position, [0, 1.605, 2.0199999809265137]);
  assert.deepEqual(rest06.quaternion, [0, 0, 0, 1]);

  const raised06 = core.computeBasePose(idx, 'cup.06', true);
  assert.equal(raised06.position[1], 1.605 + 0.385);
  assert.deepEqual(raised06.quaternion, idx['cup.06'].rotationXYZW);

  const rest01 = core.computeBasePose(idx, 'cup.01', false);
  assert.deepEqual(rest01.position, idx['cup.01'].rest);
  assert.deepEqual(rest01.quaternion, idx['cup.01'].rotationXYZW, '其余杯保留各自朝向');
  const raised01 = core.computeBasePose(idx, 'cup.01', true);
  assert.equal(raised01.position[1], 1.605 + 0.385);
  assert.deepEqual(raised01.quaternion, idx['cup.01'].rotationXYZW);
});

test('S0 初态与真实基线提交：动画器复位落碟；首响按 trace 举 5 杯并让无主 cup.06 悬空', () => {
  const engine = new RuleEngine();
  const before = engine.getCurrent();
  const animator = new core.CupViewAnimator(MANIFEST);
  const gen0 = animator.resetFromWorld(before, 0);
  const initial = animator.sample(0);
  for (const id of core.CUP_IDS) {
    assert.equal(initial[id].raised, false);
    assert.equal(initial[id].anomaly, false);
    assert.equal(initial[id].position[1], 1.605);
  }
  assert.deepEqual(initial['cup.06'].quaternion, [0, 0, 0, 1]);
  assert.equal(core.describeWorldCup(before.world, before.round, 'cup.06').anomaly, false);
  assert.equal(core.cupPhaseLabel(core.describeWorldCup(before.world, before.round, 'cup.06')), '初态落碟');

  const baseRule = baselineRaiseRule('R.base');
  const out = run(engine, { kind: 'ring', rules: slotRules(baseRule) }, '基线首响');
  assert.equal(formatCompletion(out.snapshot.goal), '5/6');
  assert.equal(out.snapshot.round, 1);
  assert.equal(out.snapshot.world.objects['cup.06'].raised, false);

  const plan = core.planTransition(before, out.snapshot, out.trace);
  assert.deepEqual(plan.raiseOrder, ['cup.01', 'cup.02', 'cup.03', 'cup.04', 'cup.05']);
  for (const id of ['cup.01', 'cup.02', 'cup.03', 'cup.04', 'cup.05']) assert.equal(plan.cups[id].action, 'raise');
  assert.equal(plan.cups['cup.06'].action, 'anomalize');
  assert.equal(core.bellEventTimes(out.trace, 100).length, 1, '一次真实 BellRung -> 一次钟响脉冲');

  const gen1 = animator.applySubmit(before, out.snapshot, out.trace, 10);
  assert.ok(gen1 > gen0);
  const early = animator.sample(10.2);
  assert.equal(early['cup.01'].raised, true);
  assert.equal(early['cup.01'].animating, true);
  assert.ok(early['cup.06'].animating);
  assert.equal(early['cup.06'].anomaly, true);
  assert.ok(early['cup.06'].position[1] > 1.605, '异常悬浮开始离开碟面');

  const settled = animator.sample(12);
  for (const id of ['cup.01', 'cup.02', 'cup.03', 'cup.04', 'cup.05']) {
    assert.equal(settled[id].animating, false);
    assert.equal(settled[id].raised, true);
    assert.ok(Math.abs(settled[id].basePosition[1] - 1.99) < 1e-9);
    assert.deepEqual(settled[id].baseQuaternion, idxQuat(id));
  }
  assert.equal(settled['cup.06'].animating, false);
  assert.equal(settled['cup.06'].raised, false);
  assert.equal(settled['cup.06'].anomaly, true);
  assert.equal(settled['cup.06'].hoverWeight, 1);
  assert.ok(Math.abs(settled['cup.06'].basePosition[1] - 1.605) < 1e-9, '悬空是在基准落碟位姿上叠加');
  const y6 = settled['cup.06'].position[1];
  assert.ok(y6 > 1.605 + core.ANOMALY_LIFT - core.ANOMALY_BOB - 1e-6 && y6 < 1.605 + core.ANOMALY_LIFT + core.ANOMALY_BOB + 1e-6);
  assert.notDeepEqual(settled['cup.06'].quaternion, [0, 0, 0, 1]);
  assert.equal(animator.isAnimating(), false);
  const desc6 = core.describeWorldCup(out.snapshot.world, out.snapshot.round, 'cup.06');
  assert.equal(desc6.anomaly, true);
  assert.equal(desc6.owner, null);
  assert.equal(core.cupPhaseLabel(desc6), '悬空异常（无主）');
});

function idxQuat(id: string): number[] {
  return core.indexManifest(MANIFEST)[id].rotationXYZW;
}

test('撤销/跳转/重开与连续操作：丢弃旧动画，直接从目标快照复位（杯落碟、倾斜清除）', () => {
  const engine = new RuleEngine();
  const before = engine.getCurrent();
  const animator = new core.CupViewAnimator(MANIFEST);
  animator.resetFromWorld(before, 0);
  const out = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule('R.base')) }, '基线首响');

  // 连续操作：先启动一次举杯动画，未完成时立刻回溯复位
  animator.applySubmit(before, out.snapshot, out.trace, 20);
  const mid = animator.sample(20.16);
  assert.ok(mid['cup.01'].animating, '中途确实有旧动画');
  const genBefore = animator.generation;
  const genAfter = animator.resetFromWorld(before, 20.2);
  assert.equal(genAfter, genBefore + 1);
  assert.equal(animator.isAnimating(), false);
  assert.equal(animator.getActiveAnimations().length, 0);
  const reset = animator.sample(20.2);
  for (const id of core.CUP_IDS) {
    assert.equal(reset[id].raised, false);
    assert.equal(reset[id].anomaly, false);
    assert.equal(reset[id].animating, false);
    assert.equal(reset[id].position[1], 1.605);
  }
  assert.deepEqual(reset['cup.06'].quaternion, [0, 0, 0, 1]);
  // 旧动画即使时间继续流逝也不能再改写复位结果
  const muchLater = animator.sample(30);
  assert.equal(muchLater['cup.01'].position[1], 1.605);
  assert.equal(muchLater['cup.06'].hoverWeight, 0);
  assert.equal(muchLater['cup.06'].position[1], 1.605);

  // 真实引擎回溯到 S0 后同样直接复位
  assert.equal(engine.backtrack(before.snapshotId).ok, true);
  animator.resetFromWorld(engine.getCurrent(), 40);
  assert.equal(animator.sample(40)['cup.06'].position[1], 1.605);

  // 连续两次提交：第一次举杯动画尚未完成（部分杯还在排队/中途），第二次提交的新快照全部落杯；
  // 必须取消第一次的过期举杯动画并从第二次快照复位，后续时间流逝不能再把杯子举起。
  animator.resetFromWorld(before, 50);
  const genA = animator.applySubmit(before, out.snapshot, out.trace, 50);
  assert.ok(animator.sample(50.06)['cup.04'].animating, '第一次提交的 cup.04 仍在等待/进行举杯动画');
  const settledWorld = JSON.parse(JSON.stringify(out.snapshot.world));
  for (const id of core.CUP_IDS) settledWorld.objects[id].raised = false;
  settledWorld.relations.belongs['cup.06'] = 'seat.06';
  const secondSnap = { ...out.snapshot, round: 2, world: settledWorld } as Snapshot;
  const genB = animator.applySubmit(out.snapshot, secondSnap, [], 50.06);
  assert.equal(genB, genA + 1);
  const afterB = animator.sample(53);
  for (const id of core.CUP_IDS) {
    assert.equal(afterB[id].raised, false, `${id} 不应被过期动画举起`);
    assert.equal(afterB[id].position[1], 1.605);
  }
  assert.equal(afterB['cup.06'].anomaly, false);
  assert.equal(afterB['cup.06'].hoverWeight, 0);
  assert.deepEqual(afterB['cup.06'].quaternion, [0, 0, 0, 1]);
});

test('组合 A 首响 5/6 第六杯落碟（有主不悬空），再响 6/6 由真实 RaiseSucceeded 举起 cup.06', () => {
  const engine = new RuleEngine();
  const s0 = engine.getCurrent();
  const rules = comboARules();
  const first = run(engine, { kind: 'ring', rules }, 'A 首响');
  assert.equal(formatCompletion(first.snapshot.goal), '5/6');
  const d1 = core.describeWorldCup(first.snapshot.world, first.snapshot.round, 'cup.06');
  assert.equal(d1.owner, 'seat.06');
  assert.equal(d1.raised, false);
  assert.equal(d1.anomaly, false, '有主后不再异常悬浮');
  assert.equal(core.cupPhaseLabel(d1), '已落碟');

  const animator = new core.CupViewAnimator(MANIFEST);
  animator.resetFromWorld(s0, 0);
  animator.applySubmit(s0, first.snapshot, first.trace, 10);
  const landed = animator.sample(12);
  assert.equal(landed['cup.06'].anomaly, false);
  assert.equal(landed['cup.06'].hoverWeight, 0);
  assert.equal(landed['cup.06'].position[1], 1.605);
  assert.deepEqual(landed['cup.06'].quaternion, [0, 0, 0, 1]);

  const second = run(engine, { kind: 'ring', rules }, 'A 再响');
  assert.equal(formatCompletion(second.snapshot.goal), '6/6');
  assert.equal(second.snapshot.world.objects['cup.06'].raised, true);
  const plan2 = core.planTransition(first.snapshot, second.snapshot, second.trace);
  assert.ok(plan2.raiseOrder.includes('cup.06'));
  assert.equal(plan2.cups['cup.06'].action, 'raise');

  animator.applySubmit(first.snapshot, second.snapshot, second.trace, 20);
  const d2 = core.describeWorldCup(second.snapshot.world, second.snapshot.round, 'cup.06');
  assert.equal(d2.raised, true);
  assert.equal(d2.anomaly, false);
  assert.equal(core.cupPhaseLabel(d2), '已举杯');
  const settled = animator.sample(23);
  assert.equal(settled['cup.06'].raised, true);
  assert.equal(settled['cup.06'].animating, false);
  assert.ok(Math.abs(settled['cup.06'].basePosition[1] - 1.99) < 1e-9);
  assert.deepEqual(settled['cup.06'].baseQuaternion, idxQuat('cup.06'));
});

test('落杯动画：快照中杯子由 raised 变回未举起时按快照落回碟面', () => {
  const engine = new RuleEngine();
  const s0 = engine.getCurrent();
  const raisedSnap = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule('R.base')) }, '基线首响').snapshot;
  const loweredWorld = JSON.parse(JSON.stringify(raisedSnap.world));
  loweredWorld.objects['cup.03'].raised = false;
  const loweredSnap = { ...raisedSnap, round: 2, world: loweredWorld } as Snapshot;
  const animator = new core.CupViewAnimator(MANIFEST);
  animator.resetFromWorld(s0, 0);
  animator.applySubmit(s0, raisedSnap, [], 10);
  animator.sample(11);
  const plan = core.planTransition(raisedSnap, loweredSnap, []);
  assert.equal(plan.cups['cup.03'].action, 'lower');
  animator.applySubmit(raisedSnap, loweredSnap, [], 12);
  const mid = animator.sample(12.15);
  assert.equal(mid['cup.03'].raised, false);
  assert.equal(mid['cup.03'].animating, true);
  const settled = animator.sample(13);
  assert.equal(settled['cup.03'].animating, false);
  assert.equal(settled['cup.03'].basePosition[1], 1.605);
});

test('预演不污染 3D 表现状态：engine.preview 不移动当前快照，也不驱动动画器', () => {
  const engine = new RuleEngine();
  const before = engine.getCurrent();
  const animator = new core.CupViewAnimator(MANIFEST);
  const gen = animator.resetFromWorld(before, 0);
  const preview = engine.preview({ kind: 'ring', rules: slotRules(baselineRaiseRule('R.base')) });
  assert.equal(preview.ok, true);
  assert.equal(engine.currentId, 'snap.0000', '预演不移动当前快照');
  assert.equal(engine.timeline.size, 1, '预演不写入时间线');
  assert.equal(animator.generation, gen, '预演不触碰动画器 generation');
  const state = animator.sample(5);
  assert.equal(state['cup.01'].position[1], 1.605);
  assert.equal(state['cup.06'].anomaly, false);
  assert.equal(state['cup.06'].hoverWeight, 0);
});

test('射线多命中解析：碟子忽略、桌面/人物遮挡、透明钟罩后保留杯子并可切换目标', () => {
  // 碟子忽略，且不阻挡杯子
  const saucerOnly = core.resolveHitStack([
    { name: 'RT_Saucer_02', engineId: null, distance: 1 },
    { name: 'RT_Cup_02', engineId: 'cup.02', distance: 2 },
    { name: 'RT_Table', engineId: 'banquet.01', distance: 5 },
  ]);
  assert.equal(saucerOnly.blocked, false);
  assert.deepEqual(saucerOnly.candidates.map((c: { engineId: string }) => c.engineId), ['cup.02']);

  // 同一节点的多个材质子网格去重，只保留最近一次
  const dedup = core.resolveHitStack([
    { name: 'RT_Cup_01', engineId: 'cup.01', distance: 3.2 },
    { name: 'RT_Cup_01', engineId: 'cup.01', distance: 2.1 },
    { name: 'RT_Cup_01', engineId: 'cup.01', distance: 2.8 },
    { name: 'RT_Bell', engineId: 'bell.01', distance: 4.0 },
  ]);
  assert.deepEqual(dedup.candidates.map((c: { engineId: string }) => c.engineId), ['cup.01', 'bell.01']);
  assert.equal(dedup.candidates[0].distance, 2.1);

  // 人物在杯前：人物参与深度，阻挡更远的杯子
  const blocked = core.pickFromHits([
    { name: 'RT_Guest_02', engineId: 'guest.02', distance: 1.5 },
    { name: 'RT_Saucer_02', engineId: null, distance: 2.0 },
    { name: 'RT_Cup_02', engineId: 'cup.02', distance: 2.4 },
  ]);
  assert.equal(blocked.status, 'blocked');
  assert.equal(blocked.action, 'none');
  assert.equal(blocked.blocker.kind, 'guest');
  assert.equal(blocked.candidates.length, 0);

  // 桌面在钟前：阻挡玻璃钟
  const tableBlock = core.pickFromHits([
    { name: 'RT_Table', engineId: 'banquet.01', distance: 1.0 },
    { name: 'RT_Bell', engineId: 'bell.01', distance: 2.0 },
  ]);
  assert.equal(tableBlock.status, 'blocked');
  assert.equal(tableBlock.blocker.label, '桌面');

  // 钟罩透明：钟与后方杯子同为候选；首击敲钟（现有流程），同签名再次点击切换选杯
  const stack = [
    { name: 'RT_Saucer_04', engineId: null, distance: 4.2 },
    { name: 'RT_Cup_04', engineId: 'cup.04', distance: 4.0 },
    { name: 'RT_Bell', engineId: 'bell.01', distance: 2.0 },
    { name: 'RT_Bell', engineId: 'bell.01', distance: 2.1 },
  ];
  const first = core.pickFromHits(stack, null);
  assert.equal(first.status, 'pick');
  assert.equal(first.action, 'ring');
  assert.equal(first.target.engineId, 'bell.01');
  assert.equal(first.total, 2);
  assert.equal(first.cycle, false);
  const second = core.pickFromHits(stack, { signature: first.signature, index: first.index });
  assert.equal(second.action, 'select');
  assert.equal(second.target.engineId, 'cup.04');
  assert.equal(second.index, 1);
  assert.equal(second.cycle, true);
  const third = core.pickFromHits(stack, { signature: second.signature, index: second.index });
  assert.equal(third.action, 'ring');
  assert.equal(third.target.engineId, 'bell.01');
  assert.equal(third.index, 0);

  // 单击玻璃钟：单候选，每次都是一次新的敲钟
  const bellOnly = [{ name: 'RT_Bell', engineId: 'bell.01', distance: 2 }];
  const b1 = core.pickFromHits(bellOnly, null);
  const b2 = core.pickFromHits(bellOnly, { signature: b1.signature, index: b1.index });
  assert.equal(b1.action, 'ring');
  assert.equal(b2.action, 'ring');
  assert.equal(b2.cycle, false);

  // 空点击
  const none = core.pickFromHits([], null);
  assert.equal(none.status, 'none');
});

test('玻璃钟点击节流门：请求极快返回后的快速双击只接受一次，稍后主动再敲可再次提交', () => {
  assert.equal(core.BELL_RING_COOLDOWN_MS, 450);
  const gate = core.createBellTriggerGate({ cooldownMs: 450 });
  // 第一击被接受，请求 5ms 极快返回成功
  const first = gate.begin(1000);
  assert.equal(first.accept, true);
  gate.finish(true, 1005, first.token);
  // 紧随其后的第二击（即使请求早已返回）在冷却期内被合并为一次双击
  const second = gate.begin(1080);
  assert.equal(second.accept, false);
  assert.equal(second.reason, 'double-click');
  const stillCooling = gate.begin(1449);
  assert.equal(stillCooling.accept, false);
  assert.equal(stillCooling.reason, 'double-click');
  // 稍后主动再敲（超过双击冷却窗口）必须放行 → 组合 A 才能从 5/6 进入 6/6
  const later = gate.begin(1450);
  assert.equal(later.accept, true);
  gate.finish(true, 1454, later.token);
  // 再一个稍后点击仍可继续
  const third = gate.begin(2000);
  assert.equal(third.accept, true);
  gate.finish(true, 2003, third.token);
});

test('玻璃钟点击节流门：请求仍在途时忽略重复点击；慢响应超过冷却后仍可继续敲钟', () => {
  const gate = core.createBellTriggerGate({ cooldownMs: 450 });
  const first = gate.begin(0);
  assert.equal(first.accept, true);
  const during = gate.begin(120);
  assert.equal(during.accept, false);
  assert.equal(during.reason, 'in-flight');
  // 请求 600ms 后才返回：期间的第二击被拒绝且不改变冷却基准
  gate.finish(true, 600, first.token);
  assert.equal(gate.snapshot(610).busy, false);
  const deliberate = gate.begin(650);
  assert.equal(deliberate.accept, true);
  gate.finish(true, 652, deliberate.token);
  const quickAgain = gate.begin(700);
  assert.equal(quickAgain.accept, false);
  assert.equal(quickAgain.reason, 'double-click');
});

test('玻璃钟点击节流门：异常后立即可重试；撤销/复位 cancel 后旧请求收尾不影响新点击', () => {
  const gate = core.createBellTriggerGate({ cooldownMs: 450 });
  const failed = gate.begin(100);
  assert.equal(failed.accept, true);
  gate.finish(false, 105, failed.token); // 网络失败/校验失败/推演中止
  const retry = gate.begin(110);
  assert.equal(retry.accept, true, '异常后可立即重试');
  // 点击后在途时撤销/复位：cancel 清空 busy 与冷却，旧请求的 finish 因 token 过期被忽略
  gate.cancel();
  const afterUndo = gate.begin(120);
  assert.equal(afterUndo.accept, true, '撤销后可立即重新敲钟');
  gate.finish(true, 125, retry.token); // 旧请求迟到收尾
  assert.equal(gate.snapshot(130).busy, true, '过期 finish 不得清掉新点击');
  gate.finish(true, 140, afterUndo.token);
  assert.equal(gate.snapshot(150).busy, false);
  const doubleAfter = gate.begin(180);
  assert.equal(doubleAfter.accept, false);
  assert.equal(doubleAfter.reason, 'double-click');
});

test('规则自身连锁钟声不被玻璃钟点击门拦截：组合 C 单次输入仍产生真实三响脉冲', () => {
  const engine = new RuleEngine();
  const out = run(engine, { kind: 'ring', rules: comboCRules() }, 'C 首轮');
  assert.equal(formatCompletion(out.snapshot.goal), '5/6');
  const bellEvents = out.trace.filter((st: { event: { type: string } | null }) => st.event && st.event.type === 'BellRung');
  assert.equal(bellEvents.length, 3, '组合 C 单次输入内部真实连锁 3 次钟响');
  const times = core.bellEventTimes(out.trace, 1000, 0.26);
  assert.deepEqual(times, [1000, 1000.26, 1000.52], '真实 trace 的三次 BellRung 均进入钟响脉冲队列，不经过点击门且按 serial 去重');
});

test('静态资源白名单只开放所需文件，拒绝目录/美术源文件/穿越路径', () => {
  for (const path of ['/', '/app.js', '/three3d.js', '/three3d-core.js', '/runtime/sixth.glb', '/runtime/nodes.json', '/vendor/three.module.js', '/vendor/loaders/GLTFLoader.js', '/vendor/utils/BufferGeometryUtils.js', '/vendor/utils/SkeletonUtils.js']) {
    assert.ok(resolveStaticRoute(path), `应开放 ${path}`);
  }
  for (const path of ['/art/first-level/runtime/sixth.glb', '/art/first-level/runtime/nodes.json', '/vendor/../server.ts', '/runtime/../index.html', '/editor/server.ts', '/package.json', '/vendor/', '/runtime/']) {
    assert.equal(resolveStaticRoute(path), null, `不应开放 ${path}`);
  }
  assert.equal(STATIC_ROUTES['/runtime/sixth.glb'].contentType, 'model/gltf-binary');
  assert.equal(STATIC_ROUTES['/runtime/nodes.json'].contentType, 'application/json; charset=utf-8');
  // 提交的运行时资产与美术 runtime 原文件字节一致
  const shippedGlb = statSync(resolve(ROOT, 'editor/public/runtime/sixth.glb')).size;
  const shippedNodes = statSync(resolve(ROOT, 'editor/public/runtime/nodes.json')).size;
  assert.equal(shippedGlb, 2074920);
  assert.equal(shippedNodes, 19085);
  assert.equal(MANIFEST.bytes, shippedGlb);
});

test('编辑器 HTTP 集成：白名单静态服务、预演不污染、真实 /api/run 返回真实 trace', async () => {
  const port = 43000 + Math.floor(Math.random() * 1500);
  const child: ChildProcess = spawn(process.execPath, ['editor/server.ts', '--port', String(port)], {
    cwd: ROOT,
    stdio: 'ignore',
  });
  const base = `http://127.0.0.1:${port}`;
  try {
    let up = false;
    for (let i = 0; i < 50 && !up; i += 1) {
      try {
        const r = await fetch(`${base}/api/health`);
        up = r.ok;
      } catch {
        await new Promise((r) => setTimeout(r, 100));
      }
    }
    assert.equal(up, true, '编辑器服务应能启动');

    const glb = await fetch(`${base}/runtime/sixth.glb`);
    assert.equal(glb.status, 200);
    assert.equal(glb.headers.get('content-type'), 'model/gltf-binary');
    assert.equal((await glb.arrayBuffer()).byteLength, 2074920);
    const nodes = await fetch(`${base}/runtime/nodes.json`);
    assert.equal(nodes.status, 200);
    assert.equal((await nodes.json()).nodes.RT_Cup_06.rest[1], 1.605);
    const three = await fetch(`${base}/vendor/three.module.js`);
    assert.equal(three.status, 200);
    assert.match(three.headers.get('content-type') || '', /javascript/);
    assert.equal((await fetch(`${base}/art/first-level/runtime/sixth.glb`)).status, 404);
    assert.equal((await fetch(`${base}/editor/server.ts`)).status, 404);
    assert.equal((await fetch(`${base}/runtime/`)).status, 404);

    const initial = await (await fetch(`${base}/api/state`)).json();
    assert.equal(initial.state.current.snapshotId, 'snap.0000');
    assert.equal(initial.state.timeline.length, 1);

    // 无副作用预演：服务端当前快照/时间线不变，响应不含提交状态
    const previewResp = await fetch(`${base}/api/preview`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        kind: 'ring',
        rules: [baselineRaiseRule('R.ui'), null, null, null],
      }),
    });
    const preview = await previewResp.json();
    assert.equal(preview.ok, true);
    assert.equal(preview.core.goal.completion, 5);
    const afterPreview = await (await fetch(`${base}/api/state`)).json();
    assert.equal(afterPreview.state.current.snapshotId, 'snap.0000');
    assert.equal(afterPreview.state.timeline.length, 1);

    // 真实提交：响应附带真实 trace/eventLog，状态推进到 5/6
    const runResp = await fetch(`${base}/api/run`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        kind: 'ring',
        rules: [baselineRaiseRule('R.ui'), null, null, null],
      }),
    });
    const runBody = await runResp.json();
    assert.equal(runBody.ok, true);
    assert.equal(runBody.state.current.goal.completion, 5);
    assert.equal(runBody.state.current.snapshotId, 'snap.0001');
    assert.ok(Array.isArray(runBody.trace));
    const raiseEvents = runBody.trace
      .filter((st: { event: { type: string } | null }) => st.event && st.event.type === 'RaiseSucceeded')
      .map((st: { event: { cupId: string } }) => st.event.cupId);
    assert.deepEqual(raiseEvents, ['cup.01', 'cup.02', 'cup.03', 'cup.04', 'cup.05']);
    assert.ok(runBody.trace.some((st: { event: { type: string } | null }) => st.event && st.event.type === 'BellRung'));
    assert.ok(Array.isArray(runBody.eventLog) && runBody.eventLog.length > 0);
  } finally {
    child.kill('SIGTERM');
  }
});

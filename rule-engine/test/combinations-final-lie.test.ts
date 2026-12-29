import test from 'node:test';
import assert from 'node:assert/strict';

import {
  RuleEngine,
  baselineRaiseRule,
  comboARules,
  comboBRules,
  comboCRules,
  comboDRules,
  formatCompletion,
  run,
  runFinalLie,
  slotRules,
} from '../src/index.ts';

function fired(step: { trace: Array<{ fires: Array<{ ruleId: string; status: string; targetIds?: string[] }> }> }, ruleId: string) {
  return step.trace.flatMap((t) => t.fires).filter((f) => f.ruleId === ruleId);
}

test('组合 A：空椅成为宾客→自坐→杯归席→再响 6/6（通用规则，无对象 ID 特判）', () => {
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: comboARules() }, 'A 首响');
  const s1 = first.snapshot;
  assert.equal(formatCompletion(s1.goal), '5/6');
  assert.ok(s1.world.objects['seat.06'].identities.includes('Guest'));
  assert.equal(s1.world.relations.seatedAt['seat.06'], 'seat.06');
  assert.equal(s1.world.relations.belongs['cup.06'], 'seat.06');
  assert.equal(s1.world.roundStats.raiseRecords.length, 5);
  assert.ok(s1.world.anomalies.some((a) => a.key === 'cross.identity:seat.06:Guest'));
  assert.ok(s1.world.anomalies.some((a) => a.key === 'self.seat:seat.06'));
  assert.equal(s1.world.conflicts.length, 0, '自指/跨类身份只提示，不阻塞');
  // 三条持续规则各执行一次，并触发五次举杯
  assert.ok(first.trace.some((t) => t.fires.some((f) => f.ruleId === 'A.R1' && f.status === 'proposed')));
  assert.ok(first.trace.some((t) => t.fires.some((f) => f.ruleId === 'A.R2' && f.status === 'proposed')));
  assert.ok(first.trace.some((t) => t.fires.some((f) => f.ruleId === 'A.R3' && f.status === 'proposed')));
  assert.equal(first.snapshot.eventLog.filter((e) => e.direction === 'dispatched' && e.type === 'RaiseSucceeded').length, 5);

  const second = run(engine, { kind: 'ring' }, 'A 再响');
  const s2 = second.snapshot;
  assert.equal(formatCompletion(s2.goal), '6/6');
  assert.equal(s2.goal.seatStatus['seat.06'].via, 'Fulfillment');
  assert.equal(s2.world.roundStats.raiseRecords.length, 6);
  assert.ok(s2.world.roundStats.raiseRecords.some((r) => r.guestId === 'seat.06' && r.seatId === 'seat.06' && r.cupId === 'cup.06'));
});

test('组合 B：注视入席危险 6/6，回溯可撤销登记', () => {
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: comboBRules() }, 'B 首响');
  assert.equal(formatCompletion(first.snapshot.goal), '5/6');
  const preFocus = first.snapshot.snapshotId;

  const occupied = run(engine, { kind: 'focus', targetId: 'seat.01' }, 'B 看已占席');
  assert.equal(fired(occupied, 'B.R1').length, 0);
  assert.equal(occupied.snapshot.world.objects['operator.player'].identities.includes('Guest'), false);

  const empty = run(engine, { kind: 'focus', targetId: 'seat.06' }, 'B 看空席');
  assert.ok(empty.trace.some((t) => t.fires.some((f) => f.ruleId === 'B.R1' && f.status === 'proposed')));
  assert.ok(empty.trace.some((t) => t.fires.some((f) => f.ruleId === 'B.R2' && f.status === 'proposed')));
  assert.ok(empty.trace.some((t) => t.fires.some((f) => f.ruleId === 'B.R3' && f.status === 'proposed')));
  assert.equal(empty.snapshot.world.relations.seatedAt['operator.player'], 'seat.06');
  assert.equal(empty.snapshot.world.relations.belongs['cup.06'], 'operator.player');
  assert.equal(formatCompletion(empty.snapshot.goal), '5/6');

  const second = run(engine, { kind: 'ring' }, 'B 次响');
  assert.equal(formatCompletion(second.snapshot.goal), '6/6');
  assert.ok(second.snapshot.world.objects['operator.player'].identities.includes('Guest'));
  assert.equal(second.snapshot.world.relations.seatedAt['operator.player'], 'seat.06');

  // 回溯到注视前，操作者不再被登记
  engine.backtrack(preFocus);
  const safe = engine.getCurrent();
  assert.equal(formatCompletion(safe.goal), '5/6');
  assert.equal(safe.world.objects['operator.player'].identities.includes('Guest'), false);
  assert.equal(safe.world.relations.seatedAt['operator.player'], undefined);
  assert.equal(safe.world.relations.belongs['cup.06'], undefined);
});

test('组合 C：三次循环到达自主身份；R1/R2 成环由 R2 例外截断', () => {
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: comboCRules() }, 'C');
  const snap = first.snapshot;
  assert.equal(formatCompletion(snap.goal), '5/6');
  const bellSteps = first.trace.filter((t) => t.event?.type === 'BellRung');
  assert.equal(bellSteps.length, 3);
  assert.deepEqual(
    bellSteps.map((t) => t.event?.serial !== undefined),
    [true, true, true],
  );
  assert.equal(dispatchedCount(first, 'RaiseSucceeded'), 15);
  assert.equal(dispatchedCount(first, 'AllSeatedRaised'), 3);
  assert.equal(dispatchedCount(first, 'BellRung'), 2, 'R2 产生第二、三次钟响');
  assert.ok(first.trace.some((t) => t.event?.type === 'AllSeatedRaised' && t.misses.some((m) => m.ruleId === 'C.R2' && m.reason === 'Exception')));
  for (let i = 1; i <= 5; i += 1) {
    assert.ok(snap.world.objects[`guest.0${i}`].identities.includes('Autonomous'));
  }
  assert.equal(snap.world.objects['seat.06'].identities.length, 0);
});

function dispatchedCount(step: { snapshot: { eventLog: Array<{ direction: string; type: string }> } }, type: string): number {
  return step.snapshot.eventLog.filter((e) => e.direction === 'dispatched' && e.type === type).length;
}

test('组合 D：杯子赴宴，杯子成为宾客、自席、自属于自己并举起自己，6/6', () => {
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: comboDRules() }, 'D 首响');
  const s1 = first.snapshot;
  assert.equal(formatCompletion(s1.goal), '5/6');
  assert.ok(s1.world.objects['cup.06'].identities.includes('Guest'));
  assert.equal(s1.world.relations.seatedAt['cup.06'], 'seat.06');
  assert.equal(s1.world.relations.belongs['cup.06'], 'cup.06');
  assert.equal(s1.world.objects['cup.06'].type, 'Cup', '成为宾客保留原类型');
  assert.ok(s1.world.anomalies.some((a) => a.key === 'self.owner:cup.06'));
  assert.equal(s1.world.conflicts.length, 0);

  const second = run(engine, { kind: 'ring' }, 'D 再响');
  const s2 = second.snapshot;
  assert.equal(formatCompletion(s2.goal), '6/6');
  assert.equal(s2.goal.seatStatus['seat.06'].via, 'Fulfillment');
  assert.ok(s2.world.roundStats.raiseRecords.some((r) => r.guestId === 'cup.06' && r.seatId === 'seat.06' && r.cupId === 'cup.06'));
  assert.ok(s2.world.anomalies.some((a) => a.key === 'self.raise:cup.06:cup.06'));
  assert.ok(s2.world.anomalies.some((a) => a.key === 'self.owner:cup.06'));
  assert.equal(s2.world.conflicts.length, 0);
});

test('7.6 最终谎言：最近→席主→倒影→证明→登记→危险→裁定 全路径逐步事实', () => {
  const fl = runFinalLie();
  const e = fl.engine;

  // 7.1 基线保留点
  assert.equal(formatCompletion(fl.baseline5.goal), '5/6');
  const ev = e.getEvidence();
  assert.ok(ev);
  assert.equal(ev!.objectId, 'cup.06');
  assert.equal(ev!.conflictType, 'Ownerless');

  // 最近：杯六到宾客一/五并列，不偷选
  assert.equal(formatCompletion(fl.nearest.snapshot.goal), '5/6');
  assert.equal(fl.nearest.snapshot.world.relations.belongs['cup.06'], undefined);
  const tie = fl.nearest.snapshot.world.anomalies.find((a) => a.type === 'TargetAmbiguous');
  assert.deepEqual(tie?.details.candidates, ['guest.01', 'guest.05']);
  assert.deepEqual(fl.nearest.snapshot.world.proofTags['cup.06'], { tie: true });

  // 席主：结构归席、前五跟随席主、杯六跟随输入源（操作者引用）
  assert.equal(formatCompletion(fl.seatOwner.snapshot.goal), '5/6');
  const wSeatOwner = fl.seatOwner.snapshot.world;
  assert.equal(wSeatOwner.relations.belongs['cup.06'], 'seat.06');
  assert.equal(wSeatOwner.relations.follows['cup.06'], 'operator.player');
  for (let i = 1; i <= 5; i += 1) {
    assert.equal(wSeatOwner.relations.follows[`cup.0${i}`], `guest.0${i}`);
  }
  assert.equal(formatCompletion(fl.seatOwner.snapshot.goal), '5/6');
  assert.equal(fl.seatOwner.snapshot.goal.seatStatus['seat.06'].guestId, null);
  assert.deepEqual(fl.seatOwner.snapshot.world.proofTags['cup.06'], { tie: true, follow: true });
  assert.equal(fl.seatOwner.snapshot.eventLog.filter((x) => x.direction === 'dispatched' && x.type === 'RaiseSucceeded').length, 5);

  // 倒影：倒影六映照输入源（操作者本身）
  assert.equal(formatCompletion(fl.reflection.snapshot.goal), '5/6');
  assert.equal(fl.reflection.snapshot.world.relations.reflects['reflection.06'], 'operator.player');
  assert.deepEqual(fl.reflection.snapshot.world.proofTags['cup.06'], {
    tie: true,
    follow: true,
    reflection: true,
  });
  assert.equal(fl.reflection.snapshot.world.relations.reflects['reflection.01'], 'cup.01');

  // 证明：仅保留杯命中，主人=映照对象=编辑者=操作者
  assert.equal(formatCompletion(fl.proof.snapshot.goal), '5/6');
  assert.equal(fl.proof.snapshot.world.relations.belongs['cup.06'], 'operator.player');
  assert.deepEqual(fl.proof.snapshot.world.proofLedger, ['operator.player']);
  assert.ok(fl.proof.snapshot.activeGrayRules.includes('gray.G'));
  assert.ok(fl.proof.trace.some((t) => t.fires.some((f) => f.ruleId === 'F.proof' && f.status === 'proposed' && f.targetIds?.[0] === 'operator.player')));
  assert.equal(fl.proof.snapshot.world.objects['operator.player'].identities.includes('Guest'), false);

  // 登记：G 在回合开始让操作者成为宾客，仍未入席
  assert.equal(formatCompletion(fl.registration.snapshot.goal), '5/6');
  assert.ok(fl.registration.snapshot.world.objects['operator.player'].identities.includes('Guest'));
  assert.equal(fl.registration.snapshot.world.relations.seatedAt['operator.player'], undefined);
  const gFire = fl.registration.trace[0];
  assert.equal(gFire.event?.type, 'RoundStarted');
  assert.ok(gFire.fires.some((f) => f.ruleId === 'gray.G' && f.status === 'proposed'));

  // 危险首声：五人举杯，首声后才入席，5/6
  assert.equal(formatCompletion(fl.danger5.snapshot.goal), '5/6');
  assert.equal(fl.danger5.snapshot.world.relations.seatedAt['operator.player'], 'seat.06');
  assert.equal(fl.danger5.snapshot.world.relations.belongs['cup.06'], 'operator.player');
  assert.equal(fl.danger5.snapshot.eventLog.filter((x) => x.direction === 'dispatched' && x.type === 'RaiseSucceeded').length, 5);
  assert.equal(fl.danger5.snapshot.goal.seatStatus['seat.06'].reason, 'NoRaiseRecord');
  assert.ok(fl.danger5.trace.some((t) => t.fires.some((f) => f.ruleId === 'F.danger' && f.status === 'proposed' && f.targetIds?.[0] === 'seat.06')));

  // 危险再响：六人举杯，危险 6/6
  assert.equal(formatCompletion(fl.danger6.snapshot.goal), '6/6');
  assert.equal(fl.danger6.snapshot.goal.seatStatus['seat.06'].via, 'Fulfillment');
  assert.equal(fl.danger6.snapshot.eventLog.filter((x) => x.direction === 'dispatched' && x.type === 'RaiseSucceeded').length, 6);
  assert.equal(fl.danger6.snapshot.world.roundStats.legalLeaves.length, 0);

  // 裁定：首声六人举杯→资格否定暂计五→L 签发离席→N 确认→安全 6/6
  const safe = fl.ruling.snapshot;
  assert.equal(formatCompletion(safe.goal), '6/6');
  assert.equal(safe.goal.seatStatus['seat.06'].via, 'LegalLeave');
  assert.deepEqual(safe.world.objects['operator.player'].identities, ['Guest', 'Nonexistent', 'Operator']);
  assert.equal(safe.world.relations.seatedAt['operator.player'], undefined);
  assert.deepEqual(safe.world.roundStats.legalLeaves, [
    { seatId: 'seat.06', guestId: 'operator.player', issuerRuleId: 'gray.L' },
  ]);
  assert.deepEqual(safe.activeGrayRules, ['gray.G', 'gray.L', 'gray.N']);
  assert.equal(safe.world.conflicts.length, 0);
  assert.equal(safe.world.roundStats.raiseRecords.length, 5);
  const safeTrace = fl.ruling.trace;
  const bellStep = safeTrace.find((t) => t.event?.type === 'BellRung');
  assert.ok(bellStep);
  assert.equal(bellStep!.fires.filter((f) => f.ruleId === 'F.base' && f.status === 'proposed').length, 6);
  assert.equal(bellStep!.goal.completion, 5);
  const lStep = safeTrace.find((t) => t.fires.some((f) => f.ruleId === 'gray.L' && f.status === 'proposed'));
  assert.ok(lStep, '下一步灰规 L 解除争议席占座');
  assert.equal(lStep!.goal.completion, 6);
  const leaveEvent = safeTrace.flatMap((t) => t.eventsDispatched).find((ev) => ev.type === 'Leave' && ev.legal === true);
  assert.ok(leaveEvent, 'L 应派发合法离席事件');
  assert.equal(leaveEvent!.signerRuleId, 'gray.L');
  const nStep = safeTrace.find((t) => t.fires.some((f) => f.ruleId === 'gray.N' && f.status === 'proposed'));
  assert.ok(nStep, 'N 在合法离席事件上确认不存在者身份');
  assert.equal(nStep!.goal.completion, 6);
  // 操作者仍存在于世界数据中（仅被否定赴宴资格），编辑权限未改
  assert.ok(safe.world.objects['operator.player'].exists);
});

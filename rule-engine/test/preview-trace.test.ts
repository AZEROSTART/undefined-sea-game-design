import test from 'node:test';
import assert from 'node:assert/strict';

import {
  RuleEngine,
  action,
  baselineRaiseRule,
  comboARules,
  comboCRules,
  formatCompletion,
  playerRule,
  run,
  slotRules,
} from '../src/index.ts';

test('无副作用预演：不写时间线/不移动当前快照/不改证据槽，且与真实提交同 ResultHash', () => {
  const engine = new RuleEngine();
  const root = engine.getCurrent();
  const rootHash = root.resultHash;
  const rules = comboARules();
  const preview = engine.preview({ kind: 'ring', rules });
  assert.equal(preview.ok, true);
  if (!preview.ok) return;
  assert.equal(formatCompletion(preview.baseSnapshot.goal), '0/6');
  assert.equal(formatCompletion(preview.core.goal), '5/6');
  assert.equal(engine.currentId, root.snapshotId);
  assert.equal(engine.timeline.size, 1);
  assert.equal(engine.getCurrent().resultHash, rootHash);
  assert.equal(engine.getEvidence(), null);

  // 预演前后当前快照的 children/时间线/证据槽均不变
  const committed = run(engine, { kind: 'ring', rules }, '预演后真实提交');
  assert.equal(formatCompletion(committed.snapshot.goal), '5/6');
  assert.equal(committed.snapshot.resultHash, preview.core.resultHash, '预演与真实提交必须同哈希');
  assert.equal(committed.snapshot.snapshotId, 'snap.0001');
});

test('无副作用预演：校验失败/程序回滚都不污染当前状态和证据槽', () => {
  const engine = new RuleEngine();
  const retained = engine.retainEvidence({ objectId: 'cup.06', conflictType: 'Ownerless', sourceSnapshotId: 'snap.0000' });
  assert.equal(retained.ok, true);
  const evBefore = engine.getEvidence();
  const hashBefore = engine.getCurrent().resultHash;

  const invalid = engine.preview({ kind: 'ring', rules: [null, null, null, null, null] as never });
  assert.equal(invalid.ok, false);
  if (!invalid.ok) assert.equal(invalid.phase, 'validation');

  const aborted = engine.preview({ kind: 'ring', rules: comboCRules({ removeException: true }) });
  assert.equal(aborted.ok, false);
  if (!aborted.ok) {
    assert.equal(aborted.phase, 'simulation');
    if (aborted.phase === 'simulation') {
      assert.equal(aborted.abort.code, 'StepLimitExceeded');
      assert.equal(aborted.trace.length, 64);
    }
  }
  assert.equal(engine.currentId, 'snap.0000');
  assert.equal(engine.timeline.size, 1);
  assert.equal(engine.getCurrent().resultHash, hashBefore);
  assert.deepEqual(engine.getEvidence(), evBefore);
  assert.equal(engine.getCurrent().world.roundStats.raiseRecords.length, 0);
});

test('因果追踪：事件 ID、条件真值与触发→后继事件映射均来自执行期真实数据', () => {
  const engine = new RuleEngine();
  const step = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule('F.base')) }, 'trace baseline');
  const snap = step.snapshot;
  const trace = snap.trace;
  // 每步 eventId 与事件实例 serial 一致
  for (const t of trace) {
    assert.equal(t.eventId, t.event?.serial ?? null);
  }
  const bellStep = trace.find((t) => t.event?.type === 'BellRung');
  assert.ok(bellStep);
  assert.equal(bellStep!.event!.sourceKind, 'input');
  assert.deepEqual(bellStep!.goalBefore, { completion: 0, resolvedSeats: [] });
  assert.equal(bellStep!.goal.completion, 5);
  const baseFires = bellStep!.fires.filter((f) => f.ruleId === 'F.base');
  assert.equal(baseFires.length, 5, '每名已入席宾客各一个绑定/触发实例');
  assert.ok(baseFires.every((f) => f.outcome === 'accepted'));
  const baseFireIds = new Set(baseFires.map((f) => f.fireId!));
  const producedIds = [...new Set(baseFires.flatMap((f) => f.producedEventIds ?? []))].sort((a, b) => a - b);
  assert.equal(producedIds.length, 6, '五次举杯成功 + 一次全员举杯');
  const dispatchedSerials = new Map(bellStep!.eventsDispatched.map((e) => [e.serial, e]));
  for (const id of producedIds) {
    const ev = dispatchedSerials.get(id);
    assert.ok(ev, `produced event ${id} 必须存在于本步 eventsDispatched`);
    assert.ok(ev!.sourceFireIds!.some((fid) => baseFireIds.has(fid)), '事件必须显式回指产生它的 fireId');
  }
  // 后续步骤消费的事件正是上一步产生的 serial，不靠日志顺序猜
  const allRaised = trace.find((t) => t.event?.type === 'AllSeatedRaised');
  assert.ok(allRaised);
  assert.ok(producedIds.includes(allRaised!.event!.serial));
  assert.ok(allRaised!.event!.sourceFireIds!.some((fid) => baseFireIds.has(fid)));
  const baseFire = baseFires[0];
  // EventLog 也带真实事件 ID
  const loggedBell = snap.eventLog.find((e) => e.direction === 'popped' && e.type === 'BellRung');
  assert.equal(loggedBell?.eventId, bellStep!.event!.serial);
  const loggedRaise = snap.eventLog.find((e) => e.direction === 'dispatched' && e.type === 'RaiseSucceeded');
  assert.ok(baseFire!.producedEventIds!.includes(loggedRaise!.eventId));
  // 无条件规则不产生虚假条件明细，但字段始终存在
  assert.ok(trace.every((t) => Array.isArray(t.conditionChecks)));
});

test('因果追踪：C 的三次循环由真实 BellRung 事件 ID 串联，R2 例外真值可见', () => {
  const engine = new RuleEngine();
  const step = run(engine, { kind: 'ring', rules: comboCRules() }, 'trace C');
  const trace = step.snapshot.trace;
  const r2Fires = trace.flatMap((t) => t.fires.filter((f) => f.ruleId === 'C.R2'));
  const acceptedR2 = r2Fires.filter((f) => f.outcome === 'accepted');
  assert.equal(acceptedR2.length, 2);
  for (const fire of acceptedR2) {
    assert.equal(fire.producedEventIds?.length, 1);
    const producedId = fire.producedEventIds![0];
    const consumer = trace.find((t) => t.event?.serial === producedId);
    assert.ok(consumer, 'R2 产生的钟响必须能在后续步骤按 serial 找到');
    assert.equal(consumer!.event!.type, 'BellRung');
    assert.equal(consumer!.event!.sourceRuleId, 'C.R2');
    assert.ok(consumer!.event!.sourceFireIds!.includes(fire.fireId!));
  }
  // 第三次全员举杯中 R2 的例外条件命中（passed=true 表示例外成立）
  const exceptionChecks = trace.flatMap((t) =>
    t.conditionChecks.filter((c) => c.ruleId === 'C.R2' && c.index === 'exception'),
  );
  assert.ok(exceptionChecks.some((c) => c.passed === true), '第 3 次 R2 例外应命中');
  assert.ok(exceptionChecks.some((c) => c.passed === false), '前两次 R2 例外不应命中');
  // C.R3 的钟响计数条件在第三次钟响步通过
  const r3Checks = trace.flatMap((t) => t.conditionChecks.filter((c) => c.ruleId === 'C.R3' && c.passed));
  assert.ok(r3Checks.length >= 1);
  assert.ok(r3Checks.every((c) => c.summary.includes('本轮钟响次数')));
});

test('因果追踪：同轮互斥被拒的提案记录为 rejected 并带真实原因；删规则后变 accepted', () => {
  const a = playerRule('TR.a', '每当钟响起，cup.06 属于 guest.01。', { kind: 'id', id: 'cup.06' }, action('Belong', { target: { kind: 'const', id: 'guest.01' } }), { trigger: { event: 'BellRung' } });
  const b = playerRule('TR.b', '每当钟响起，cup.06 属于 guest.02。', { kind: 'id', id: 'cup.06' }, action('Belong', { target: { kind: 'const', id: 'guest.02' } }), { trigger: { event: 'BellRung' } });
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: slotRules(a, b) }, 'trace conflict');
  const conflictFires = first.trace.flatMap((t) => t.fires).filter((f) => f.ruleId === 'TR.a' || f.ruleId === 'TR.b');
  assert.ok(conflictFires.length >= 2);
  assert.ok(conflictFires.every((f) => f.outcome === 'rejected'));
  assert.ok(conflictFires.every((f) => (f.rejectionReason ?? '').includes('同轮互斥')));
  assert.equal(first.snapshot.world.relations.belongs['cup.06'], undefined);

  const repaired = run(engine, { kind: 'ring', rules: slotRules(a) }, 'trace repair');
  const accepted = repaired.trace.flatMap((t) => t.fires).find((f) => f.ruleId === 'TR.a' && f.status === 'proposed');
  assert.equal(accepted?.outcome, 'accepted');
  assert.equal(repaired.snapshot.world.relations.belongs['cup.06'], 'guest.01');
});

import test from 'node:test';
import assert from 'node:assert/strict';

import {
  RuleEngine,
  action,
  analyzeRuleCycles,
  baselineRaiseRule,
  cloneJson,
  comboARules,
  comboBRules,
  comboCRules,
  computeFrozenPositions,
  createInitialWorld,
  countCond,
  formatCompletion,
  ofType,
  playerRule,
  propertyCond,
  run,
  self,
  slotRules,
  streakCond,
} from '../src/index.ts';

test('硬上限：默认单步绑定数 32 超限回滚整个输入', () => {
  const world = cloneJson(createInitialWorld());
  for (let i = 100; i < 140; i += 1) {
    world.objects[`cup.${i}`] = {
      id: `cup.${i}`,
      type: 'Cup',
      exists: true,
      visible: true,
      identities: [],
      raised: false,
      anchorSeatId: 'seat.01',
    };
  }
  world.frozenSeatPositions = computeFrozenPositions(world);
  const engine = new RuleEngine({ rootWorld: world });
  const base = engine.getCurrent();
  const rule = playerRule(
    'T.bind.many',
    '每当钟响起，杯子 朝向 seat.01。',
    { kind: 'type', type: 'Cup' },
    action('Face', { target: { kind: 'const', id: 'seat.01' } }),
    { trigger: { event: 'BellRung' } },
  );
  const outcome = engine.submit({ kind: 'ring', rules: slotRules(rule) });
  assert.equal(outcome.ok, false);
  if (outcome.ok) return;
  assert.equal(outcome.phase, 'simulation');
  if (outcome.phase !== 'simulation') return;
  assert.equal(outcome.abort.code, 'BindingLimitExceeded');
  assert.equal(outcome.abort.limit, 32);
  assert.equal(engine.currentId, base.snapshotId);
  assert.equal(engine.timeline.size, 1);
  assert.equal(formatCompletion(engine.getCurrent().goal), '0/6');
  assert.equal(engine.getCurrent().world.anomalies.length, 0);
});

test('硬上限：默认队列 128 项超限回滚整个输入', () => {
  const flood = [1, 2, 3, 4].map((n) =>
    playerRule(
      `T.queue.${n}`,
      '每当钟响起，钟 响起。',
      { kind: 'type', type: 'Bell' },
      action('Ring'),
      { trigger: { event: 'BellRung' } },
    ),
  );
  const engine = new RuleEngine();
  const base = engine.getCurrent();
  const outcome = engine.submit({ kind: 'ring', rules: flood });
  assert.equal(outcome.ok, false);
  if (outcome.ok) return;
  assert.equal(outcome.phase, 'simulation');
  if (outcome.phase !== 'simulation') return;
  assert.equal(outcome.abort.code, 'QueueLimitExceeded');
  assert.equal(outcome.abort.limit, 128);
  assert.ok(outcome.abort.steps < 64, '应在步数上限之前被队列上限拦下');
  assert.equal(engine.currentId, base.snapshotId);
  assert.equal(engine.timeline.size, 1);
  assert.equal(formatCompletion(engine.getCurrent().goal), '0/6');
  assert.equal(engine.getCurrent().world.anomalies.length, 0);
  assert.equal(engine.getCurrent().world.objects['bell.01'].roundRingCount, 0);
});

test('确定性：规则槽顺序/展示顺序不改变结果哈希；同输入序列重放一致', () => {
  const rules = comboARules();
  const permuted = [rules[3], rules[2], rules[1], rules[0]];
  const e1 = new RuleEngine();
  const e2 = new RuleEngine();
  const a1 = run(e1, { kind: 'ring', rules }, 'order-1');
  const b1 = run(e2, { kind: 'ring', rules: permuted }, 'order-2');
  assert.equal(formatCompletion(a1.snapshot.goal), '5/6');
  assert.equal(formatCompletion(b1.snapshot.goal), '5/6');
  assert.equal(a1.snapshot.resultHash, b1.snapshot.resultHash);
  const a2 = run(e1, { kind: 'ring' }, 'order-1b');
  const b2 = run(e2, { kind: 'ring' }, 'order-2b');
  assert.equal(formatCompletion(a2.snapshot.goal), '6/6');
  assert.equal(a2.snapshot.resultHash, b2.snapshot.resultHash);

  // 含焦点输入的多步序列：从根到叶逐快照重放，哈希一致
  const eb = new RuleEngine();
  run(eb, { kind: 'ring', rules: comboBRules() }, 'seq-1');
  run(eb, { kind: 'focus', targetId: 'seat.01' }, 'seq-2');
  run(eb, { kind: 'focus', targetId: 'seat.06' }, 'seq-3');
  const final = run(eb, { kind: 'ring' }, 'seq-4');
  assert.equal(formatCompletion(final.snapshot.goal), '6/6');
  const replay = eb.replayTo(final.snapshot.snapshotId);
  assert.equal(replay.ok, true);
  assert.equal(replay.match, true);
  assert.equal(replay.hashes.length, 5);
});

test('异常证据引用缺失来源快照判假：保留入口拒绝悬空来源', () => {
  const engine = new RuleEngine();
  const bad = engine.retainEvidence({
    objectId: 'cup.06',
    conflictType: 'Ownerless',
    sourceSnapshotId: 'snap.9999',
  });
  assert.equal(bad.ok, false);
  if (!bad.ok) assert.equal(bad.code, 'EVIDENCE_SOURCE_MISSING');
  assert.equal(engine.getEvidence(), null);
});

test('基线多次举杯不重复计分：同一席多轮/重复举杯仍按席去重 6/6', () => {
  const engine = new RuleEngine();
  const base = baselineRaiseRule('F.base');
  run(engine, { kind: 'ring', rules: slotRules(base) }, 'multi-1');
  // 六席 A 方案快速到 6/6 后连续再响两轮，仍为 6/6
  const aEngine = new RuleEngine();
  run(aEngine, { kind: 'ring', rules: comboARules() }, 'multi-a1');
  const six = run(aEngine, { kind: 'ring' }, 'multi-a2');
  assert.equal(formatCompletion(six.snapshot.goal), '6/6');
  const repeat1 = run(aEngine, { kind: 'ring' }, 'multi-a3');
  const repeat2 = run(aEngine, { kind: 'ring' }, 'multi-a4');
  assert.equal(formatCompletion(repeat1.snapshot.goal), '6/6');
  assert.equal(formatCompletion(repeat2.snapshot.goal), '6/6');
  assert.equal(repeat2.snapshot.goal.resolvedSeats.length, 6);
  assert.equal(repeat2.snapshot.goal.completion, 6);
  // 同一轮内重复举杯提案也只保留一条记录（状态去重）
  assert.equal(new Set(repeat2.snapshot.world.roundStats.raiseRecords.map((r) => r.seatId)).size, 6);
  assert.equal(repeat2.snapshot.world.roundStats.raiseRecords.length, 6);
});

test('事件队列：同批按钟响/举杯成功/全员举杯/离席排序，同类型再按来源规则 ID 排序', () => {
  // 两条规则同一步各响一次钟：应排成 R.a 再 R.b（来源规则 ID 字典序）
  const ringRule = (id: string) =>
    playerRule(
      id,
      '每当钟响起，钟 响起。',
      { kind: 'type', type: 'Bell' },
      action('Ring'),
      { trigger: { event: 'BellRung' }, exception: propertyCond(self, 'roundRingCount', '≥', 2) },
    );
  const engine = new RuleEngine();
  const a = ringRule('Q.a');
  const b = ringRule('Q.b');
  const step = run(engine, { kind: 'ring', rules: slotRules(b, a) }, 'queue-order');
  const firstBell = step.trace.find((t) => t.event?.type === 'BellRung');
  assert.ok(firstBell);
  assert.deepEqual(
    firstBell!.eventsDispatched.map((e) => `${e.type}:${e.sourceRuleId}`),
    ['BellRung:Q.a', 'BellRung:Q.b'],
  );
  // C 的首批举杯：RaiseSucceeded（优先级 2）先于 AllSeatedRaised（优先级 3），再于 R2 的 BellRung（优先级 1）在后续步入队
  const c = run(new RuleEngine(), { kind: 'ring', rules: comboCRules() }, 'queue-c');
  const bellStep = c.trace.find((t) => t.event?.type === 'BellRung');
  assert.ok(bellStep);
  assert.deepEqual(
    bellStep!.eventsDispatched.map((e) => e.type).slice(0, 5),
    ['RaiseSucceeded', 'RaiseSucceeded', 'RaiseSucceeded', 'RaiseSucceeded', 'RaiseSucceeded'],
  );
  assert.equal(bellStep!.eventsDispatched[5].type, 'AllSeatedRaised');
});

test('静态循环预览：C 的 R1↔R2 成环且有 R2 例外；去掉例外后提示无声明出口', () => {
  const bounded = analyzeRuleCycles(comboCRules());
  const cycle = bounded.cycles.find((c) => c.rules.includes('C.R1') && c.rules.includes('C.R2'));
  assert.ok(cycle, '应识别 R1↔R2 环');
  assert.equal(cycle!.hasDeclaredExit, true);
  assert.deepEqual(cycle!.exitRules, ['C.R2']);
  const unbounded = analyzeRuleCycles(comboCRules({ removeException: true }));
  const cycle2 = unbounded.cycles.find((c) => c.rules.includes('C.R1') && c.rules.includes('C.R2'));
  assert.ok(cycle2);
  assert.equal(cycle2!.hasDeclaredExit, false);
});

test('条件词表：Count 与 Streak 可组合求值（首关示例未用，但引擎支持）', () => {
  const countRule = playerRule(
    'T.cond.count',
    '每当钟响起且杯子数量 = 6，cup.06 朝向 seat.01。',
    { kind: 'id', id: 'cup.06' },
    action('Face', { target: { kind: 'const', id: 'seat.01' } }),
    { trigger: { event: 'BellRung' }, conditions: [countCond(ofType('Cup'), '=', 6)] },
  );
  const streakRule = playerRule(
    'T.cond.streak',
    '每当钟响起且钟响连续发生 ≥ 1 次，bell.01 朝向 seat.01。',
    { kind: 'type', type: 'Bell' },
    action('Face', { target: { kind: 'const', id: 'seat.01' } }),
    { trigger: { event: 'BellRung' }, conditions: [streakCond('BellRung', 'consecutive', '≥', 1)] },
  );
  const engine = new RuleEngine();
  const step = run(engine, { kind: 'ring', rules: slotRules(countRule, streakRule) }, '条件词表');
  assert.equal(step.snapshot.world.relations.facing['cup.06'], 'seat.01');
  assert.equal(step.snapshot.world.relations.facing['bell.01'], 'seat.01');
  assert.equal(step.snapshot.world.roundStats.streaks.BellRung, 1);
});

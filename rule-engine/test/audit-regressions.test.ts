import test from 'node:test';
import assert from 'node:assert/strict';

import {
  RuleEngine,
  action,
  baselineRaiseRule,
  cloneJson,
  computeFrozenPositions,
  createInitialWorld,
  formatCompletion,
  illegalExampleIssues,
  playerRule,
  proofRule,
  run,
  runToReflection,
  slotRules,
} from '../src/index.ts';
import type { InputRecord, RuleDef, Snapshot } from '../src/index.ts';

function constRef(id: string) {
  return { kind: 'const' as const, id };
}

/* ---------------------- B1：持续规则锁与冲突 ---------------------- */

test('B1 持续规则互斥被拒不消耗锁；删除冲突规则后同一规则生效并稳定（Owner）', () => {
  const pa = playerRule(
    'B1.PA',
    'cup.06 属于 guest.01。',
    { kind: 'id', id: 'cup.06' },
    action('Belong', { target: constRef('guest.01') }),
  );
  const pb = playerRule(
    'B1.PB',
    'cup.06 属于 guest.02。',
    { kind: 'id', id: 'cup.06' },
    action('Belong', { target: constRef('guest.02') }),
  );
  const engine = new RuleEngine();

  const first = run(engine, { kind: 'ring', rules: slotRules(pa, pb) }, 'B1 首轮');
  const s1 = first.snapshot;
  assert.equal(s1.world.relations.belongs['cup.06'], undefined, '冲突保留旧值 null');
  assert.ok(s1.world.conflicts.some((c) => c.key === 'owner:cup.06'));
  assert.ok(s1.world.anomalies.some((a) => a.type === 'MutualExclusion'));
  assert.equal(
    s1.triggerLocks.some((k) => k.startsWith('B1.PA|') || k.startsWith('B1.PB|')),
    false,
    '被同级互斥拒绝的持续提案不得消耗成功触发锁',
  );

  // 稳定冲突重试不应死循环：同一规则再敲一轮，仍在步数上限内正常收敛
  const stableConflict = run(engine, { kind: 'ring', rules: slotRules(pa, pb) }, 'B1 稳定冲突');
  assert.ok(stableConflict.steps <= 6, `稳定冲突应收敛，不应重试死循环（steps=${stableConflict.steps}）`);
  assert.equal(stableConflict.snapshot.world.relations.belongs['cup.06'], undefined);
  assert.ok(stableConflict.snapshot.world.conflicts.some((c) => c.key === 'owner:cup.06'));

  // 删除 PB 后，只保留 PA：按“换规则重查”清理冲突，PA 立即生效
  const repaired = run(engine, { kind: 'ring', rules: slotRules(pa) }, 'B1 删除 PB 修复');
  const sr = repaired.snapshot;
  assert.equal(sr.world.relations.belongs['cup.06'], 'guest.01', '删除冲突规则后 PA 必须能写入');
  assert.equal(sr.world.conflicts.length, 0);
  assert.ok(sr.triggerLocks.some((k) => k.startsWith('B1.PA|')), '成功写入后才消耗锁');
  assert.ok(repaired.trace.some((t) => t.fires.some((f) => f.ruleId === 'B1.PA' && f.status === 'proposed')));

  // 后续轮 PA 仍保持已触发锁，不重复执行但结果稳定
  const again = run(engine, { kind: 'ring', rules: slotRules(pa) }, 'B1 再一轮');
  assert.equal(again.snapshot.world.relations.belongs['cup.06'], 'guest.01');
  assert.equal(again.snapshot.world.conflicts.length, 0);
  assert.ok(again.trace.flatMap((t) => t.misses).some((m) => m.ruleId === 'B1.PA' && m.reason === 'AlreadyTriggered'));
});

test('B1 持续规则席位争抢被拒不消耗锁；删除冲突规则后入席生效', () => {
  const world = cloneJson(createInitialWorld());
  // 令两名未入席者分别以不同结构类型可被两条规则单独选中
  delete world.relations.seatedAt['guest.04'];
  delete world.relations.seatedAt['guest.05'];
  world.objects['guest.05'].type = 'Operator';
  world.objects['guest.05'].identities = ['Guest', 'MissingWarden', 'Operator'];
  world.frozenSeatPositions = computeFrozenPositions(world);

  const sa = playerRule(
    'B1.SA',
    '若未入席宾客存在，该宾客 入席 seat.06（仅 guest.04）。',
    { kind: 'type', type: 'Guest', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: constRef('seat.06') }),
  );
  const sb = playerRule(
    'B1.SB',
    '若未入席的宾客操作者存在，该宾客 入席 seat.06（仅 guest.05）。',
    { kind: 'type', type: 'Operator', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: constRef('seat.06') }),
  );
  const engine = new RuleEngine({ rootWorld: world });
  const first = run(engine, { kind: 'ring', rules: slotRules(sa, sb) }, 'B1 席位冲突');
  assert.ok(first.snapshot.world.conflicts.some((c) => c.key === 'seat:seat.06'));
  assert.equal(first.snapshot.world.relations.seatedAt['guest.04'], undefined);
  assert.equal(first.snapshot.world.relations.seatedAt['guest.05'], undefined);
  assert.equal(
    first.snapshot.triggerLocks.some((k) => k.startsWith('B1.SA|') || k.startsWith('B1.SB|')),
    false,
  );
  // 同规则稳定冲突仍然收敛
  const conflictAgain = run(engine, { kind: 'ring', rules: slotRules(sa, sb) }, 'B1 席位稳定冲突');
  assert.ok(conflictAgain.steps <= 6);

  const repaired = run(engine, { kind: 'ring', rules: slotRules(sa) }, 'B1 席位删除 SB');
  assert.equal(repaired.snapshot.world.relations.seatedAt['guest.04'], 'seat.06');
  assert.equal(repaired.snapshot.world.conflicts.length, 0);
  assert.ok(repaired.trace.some((t) => t.triggerLocksAdded.some((k) => k.startsWith('B1.SA|'))));
  // 条件“尚未入席”转假后 SA 的锁随即解除
  assert.equal(repaired.snapshot.triggerLocks.some((k) => k.startsWith('B1.SA|')), false);
});

/* ---------------------- B2：branchId 与重放 ---------------------- */

test('B2 不同父节点分叉的 branchId 唯一；子节点继承分支；重放与重跑确定', () => {
  const base = baselineRaiseRule('F.base');
  const runForkScenario = (): {
    engine: RuleEngine;
    s1: Snapshot;
    s2: Snapshot;
    s3: Snapshot;
    forkS2: Snapshot;
    forkS1: Snapshot;
    forkS2Child: Snapshot;
  } => {
    const engine = new RuleEngine();
    const s1 = run(engine, { kind: 'ring', rules: slotRules(base) }, 'B2 s1').snapshot;
    const s2 = run(engine, { kind: 'ring', rules: slotRules(base) }, 'B2 s2').snapshot;
    const s3 = run(engine, { kind: 'ring', rules: slotRules(base) }, 'B2 s3').snapshot;
    engine.backtrack(s2.snapshotId);
    const forkS2 = run(engine, { kind: 'ring', rules: slotRules(base) }, 'B2 fork s2').snapshot;
    engine.backtrack(s1.snapshotId);
    const forkS1 = run(engine, { kind: 'ring', rules: slotRules(base) }, 'B2 fork s1').snapshot;
    engine.backtrack(forkS2.snapshotId);
    const forkS2Child = run(engine, { kind: 'ring', rules: slotRules(base) }, 'B2 child s2').snapshot;
    return { engine, s1, s2, s3, forkS2, forkS1, forkS2Child };
  };
  const a = runForkScenario();
  assert.notEqual(a.forkS2.parentId, a.forkS1.parentId);
  assert.notEqual(a.forkS2.branchId, a.forkS1.branchId, '跨父节点分叉不得共享 branchId');
  assert.notEqual(a.forkS2.branchId, 'main');
  assert.notEqual(a.forkS1.branchId, 'main');
  assert.equal(a.forkS2Child.branchId, a.forkS2.branchId, '线性子节点继承分支');
  assert.notEqual(a.forkS2Child.branchId, a.forkS1.branchId);
  assert.equal(new Set([a.s1.branchId, a.s2.branchId, a.s3.branchId]).size, 1);
  for (const leaf of [a.s3, a.forkS2Child, a.forkS1]) {
    const replay = a.engine.replayTo(leaf.snapshotId);
    assert.equal(replay.ok, true);
    assert.equal(replay.match, true);
  }
  // 同一命令序列重跑，branchId 分配确定
  const b = runForkScenario();
  assert.equal(a.forkS2.branchId, b.forkS2.branchId);
  assert.equal(a.forkS1.branchId, b.forkS1.branchId);
  assert.equal(a.forkS2Child.branchId, b.forkS2Child.branchId);
});

/* ---------------------- 回溯证据不串线 ---------------------- */

test('回溯证据不串线：分叉使用当前槽、历史重放使用快照记录的当时证据', () => {
  const setup = runToReflection();
  const engine = setup.engine;
  const base = baselineRaiseRule('F.base');
  const proofInput = slotRules(base, proofRule());
  const reflectionId = setup.reflection.snapshot.snapshotId;
  const seatOwnerId = setup.seatOwner.snapshot.snapshotId;
  const baselineId = setup.baseline5.snapshotId;

  // 分支 A：证据来源=基线保留点
  const evA = engine.replaceEvidence({
    objectId: 'cup.06',
    conflictType: 'Ownerless',
    visiblePhenomenon: '悬空',
    sourceSnapshotId: baselineId,
  });
  assert.equal(evA.ok, true);
  const proofA = run(engine, { kind: 'ring', rules: proofInput }, '证据分支 A');
  const snapA = proofA.snapshot;
  assert.equal(snapA.world.relations.belongs['cup.06'], 'operator.player');
  assert.deepEqual(snapA.world.proofLedger, ['operator.player']);
  assert.equal(snapA.evidenceAtInput?.sourceSnapshotId, baselineId);

  // 回溯到倒影快照，换成来自席主快照的证据，分叉 B
  assert.equal(engine.backtrack(reflectionId).ok, true);
  const evB = engine.replaceEvidence({
    objectId: 'cup.06',
    conflictType: 'Ownerless',
    visiblePhenomenon: '悬空',
    sourceSnapshotId: seatOwnerId,
  });
  assert.equal(evB.ok, true);
  const proofB = run(engine, { kind: 'ring', rules: proofInput }, '证据分支 B');
  const snapB = proofB.snapshot;
  assert.equal(snapB.world.relations.belongs['cup.06'], 'operator.player');
  assert.equal(snapB.evidenceAtInput?.sourceSnapshotId, seatOwnerId);
  assert.notEqual(snapA.resultHash, snapB.resultHash, '证据来源不同 -> 快照哈希不同，不串线');
  assert.notEqual(snapA.branchId, snapB.branchId);

  // 清空当前槽后，两条历史分支各自重放仍使用各自当时证据并匹配
  engine.clearEvidence();
  for (const [leaf, originalHash] of [
    [snapA, snapA.resultHash],
    [snapB, snapB.resultHash],
  ] as const) {
    const replay = engine.replayTo(leaf.snapshotId);
    assert.equal(replay.ok, true);
    assert.equal(replay.match, true);
    assert.equal(replay.hashes.at(-1), originalHash);
  }

  // 回溯后清槽再分叉：新分叉用当前槽（空）判假，不带入旧分支证据
  assert.equal(engine.backtrack(reflectionId).ok, true);
  const proofNoEvidence = run(engine, { kind: 'ring', rules: proofInput }, '证据清槽新分叉');
  const snapNoEvidence = proofNoEvidence.snapshot;
  assert.equal(snapNoEvidence.world.relations.belongs['cup.06'], 'seat.06');
  assert.deepEqual(snapNoEvidence.world.proofLedger, []);
  assert.equal(snapNoEvidence.activeGrayRules.includes('gray.G'), false);
  assert.equal(snapNoEvidence.evidenceAtInput, null);
  // 旧分支 A/B 仍可重放且未被新分叉污染
  assert.equal(engine.replayTo(snapA.snapshotId).match, true);
  assert.equal(engine.replayTo(snapB.snapshotId).match, true);
  const replayCleared = engine.replayTo(snapNoEvidence.snapshotId);
  assert.equal(replayCleared.ok, true);
  assert.equal(replayCleared.match, true);
});

test('证据读取判假：版本不兼容或来源快照缺失均不命中证明', () => {
  const setup = runToReflection();
  const engine = setup.engine;
  const reflectionId = setup.reflection.snapshot.snapshotId;
  const baselineId = setup.baseline5.snapshotId;
  const input: InputRecord = {
    command: 'ring',
    rules: slotRules(baselineRaiseRule('F.base'), proofRule()),
    activateGray: [],
    grantUnlocks: [],
  };
  const goodEvidence = {
    sourceSnapshotId: baselineId,
    objectId: 'cup.06',
    conflictType: 'Ownerless' as const,
    visiblePhenomenon: '悬空',
    version: 1,
    retainedAtRound: 1,
  };
  const good = engine.simulateFrom(reflectionId, input, goodEvidence);
  assert.equal(good.ok, true);
  if (good.ok) {
    assert.equal(good.core.world.relations.belongs['cup.06'], 'operator.player');
    assert.deepEqual(good.core.world.proofLedger, ['operator.player']);
  }
  const wrongVersion = engine.simulateFrom(reflectionId, input, { ...goodEvidence, version: 2 });
  assert.equal(wrongVersion.ok, true);
  if (wrongVersion.ok) {
    assert.equal(wrongVersion.core.world.relations.belongs['cup.06'], 'seat.06');
    assert.deepEqual(wrongVersion.core.world.proofLedger, []);
    assert.equal(wrongVersion.core.activeGrayRules.includes('gray.G'), false);
  }
  const missingSource = engine.simulateFrom(reflectionId, input, {
    ...goodEvidence,
    sourceSnapshotId: 'snap.9999',
  });
  assert.equal(missingSource.ok, true);
  if (missingSource.ok) {
    assert.equal(missingSource.core.world.relations.belongs['cup.06'], 'seat.06');
    assert.deepEqual(missingSource.core.world.proofLedger, []);
  }
});

/* ---------------------- B3：校验/执行/词表契约 ---------------------- */

test('B3.1 合法 id 主体不被误拒：bell.01 响起、guest.01 举杯/入席', () => {
  const engine = new RuleEngine();
  const idRing = playerRule(
    'B3.id.ring',
    '每当钟响起，bell.01 响起。',
    { kind: 'id', id: 'bell.01' },
    action('Ring'),
    { trigger: { event: 'BellRung' } },
  );
  const idRaise = playerRule(
    'B3.id.raise',
    '每当钟响起，guest.01 举起 cup.01。',
    { kind: 'id', id: 'guest.01' },
    action('Raise', { target: constRef('cup.01') }),
    { trigger: { event: 'BellRung' } },
  );
  const idSeat = playerRule(
    'B3.id.seat',
    'guest.01 入席 seat.06。',
    { kind: 'id', id: 'guest.01' },
    action('SeatAt', { target: constRef('seat.06') }),
  );
  assert.deepEqual(engine.validateRuleForCurrent(idRing), []);
  assert.deepEqual(engine.validateRuleForCurrent(idRaise), []);
  assert.deepEqual(engine.validateRuleForCurrent(idSeat), []);

  const step = run(engine, { kind: 'ring', rules: slotRules(idRaise) }, 'B3 id 举杯');
  assert.equal(formatCompletion(step.snapshot.goal), '1/6');
  assert.ok(
    step.snapshot.world.roundStats.raiseRecords.some(
      (r) => r.guestId === 'guest.01' && r.seatId === 'seat.01' && r.cupId === 'cup.01',
    ),
  );
});

test('B3.2 无界通配主体被拒绝（不得靠 Or 条件掩盖），不产生全对象身份改写', () => {
  const engine = new RuleEngine();
  const wildcard = {
    id: 'B3.wildcard',
    ownerKind: 'player',
    subject: { kind: 'type' },
    conditions: [],
    action: { kind: 'Become', polarity: 'add', identity: 'Guest' },
  };
  const issues = engine.validateRuleForCurrent(wildcard);
  assert.ok(issues.some((i) => i.code === 'SUBJECT_SCOPE_REQUIRED'), `应要求主体范围：${JSON.stringify(issues)}`);
  const outcome = engine.submit({ kind: 'ring', rules: [wildcard as unknown as RuleDef, null, null, null] });
  assert.equal(outcome.ok, false);
  if (!outcome.ok) assert.equal(outcome.phase, 'validation');
  assert.equal(engine.currentId, 'snap.0000');
  assert.equal(engine.getCurrent().world.objects['bell.01'].identities.length, 0);
  assert.equal(engine.getCurrent().world.objects['cup.01'].identities.length, 0);

  // §5.3 “全部成为全部”即使没有 Or 条件，也应因主体无解析范围被拒
  const illegal = illegalExampleIssues(engine.getCurrent().world, []);
  assert.ok(illegal['当不存在时，全部成为全部。'].some((i) => i.code === 'SUBJECT_SCOPE_REQUIRED'));
});

test('B3.3 Belong 通过 id 主体不能绕过类型白名单；运行时防御一致', () => {
  const engine = new RuleEngine();
  const bad = {
    id: 'B3.belong.guest',
    ownerKind: 'player',
    subject: { kind: 'id', id: 'guest.01' },
    conditions: [],
    action: { kind: 'Belong', polarity: 'add', target: { kind: 'const', id: 'guest.02' } },
  };
  const issues = engine.validateRuleForCurrent(bad);
  assert.ok(issues.some((i) => i.code === 'INVALID_ACTION_SUBJECT_TYPE'), JSON.stringify(issues));
  const outcome = engine.submit({ kind: 'ring', rules: [bad as unknown as RuleDef, null, null, null] });
  assert.equal(outcome.ok, false);
  assert.equal(engine.getCurrent().world.relations.belongs['guest.01'], undefined);
  // 合法 id 主体：cup.06 仍可用于 Belong
  const good = playerRule(
    'B3.belong.cup',
    'cup.06 属于 seat.06。',
    { kind: 'id', id: 'cup.06' },
    action('Belong', { target: constRef('seat.06') }),
  );
  assert.deepEqual(engine.validateRuleForCurrent(good), []);
});

test('B3.4 Display Seat 校验与执行一致；Badge 名字令牌正常，不写未定义字段', () => {
  const engine = new RuleEngine();
  const seatObject = {
    id: 'B3.display.seat.object',
    ownerKind: 'player',
    subject: { kind: 'id', id: 'seat.06' },
    conditions: [],
    action: { kind: 'Display', target: { kind: 'const', id: 'cup.06' } },
  };
  const seatToken = {
    id: 'B3.display.seat.token',
    ownerKind: 'player',
    subject: { kind: 'type', type: 'Seat' },
    conditions: [],
    action: { kind: 'Display', target: { kind: 'token', value: 'OperatorName' } },
  };
  for (const bad of [seatObject, seatToken]) {
    const issues = engine.validateRuleForCurrent(bad);
    assert.ok(issues.some((i) => i.code === 'INVALID_ACTION_SUBJECT_TYPE'), JSON.stringify(issues));
    const outcome = engine.submit({ kind: 'ring', rules: [bad as unknown as RuleDef, null, null, null] });
    assert.equal(outcome.ok, false);
  }
  // 合法 Badge 名字令牌（id 主体）
  const badgeToken = playerRule(
    'B3.display.badge',
    '每当钟响起，badge.06 显示 OperatorName。',
    { kind: 'id', id: 'badge.06' },
    action('Display', { target: { kind: 'token', value: 'OperatorName' } }),
    { trigger: { event: 'BellRung' } },
  );
  assert.deepEqual(engine.validateRuleForCurrent(badgeToken), []);
  const step = run(engine, { kind: 'ring', rules: slotRules(badgeToken) }, 'B3 badge token');
  assert.equal(step.snapshot.world.objects['badge.06'].name, 'OperatorName');
  assert.equal(step.snapshot.world.objects['seat.06'].name, undefined);
});

test('B3.5 submit({rules:null}) 返回校验失败而非 TypeError；四槽/目标诊断不重复', () => {
  const engine = new RuleEngine();
  let outcome: ReturnType<RuleEngine['submit']> | undefined;
  assert.doesNotThrow(() => {
    outcome = engine.submit({ kind: 'ring', rules: null as unknown as (RuleDef | null)[] });
  });
  assert.ok(outcome);
  assert.equal(outcome!.ok, false);
  if (!outcome!.ok) assert.equal(outcome!.phase, 'validation');
  assert.equal(engine.currentId, 'snap.0000');

  // 5 条规则只报一次 SLOT_LIMIT
  const five = [...slotRules(1, 2, 3, 4).map(() => null)];
  const rules5 = [1, 2, 3, 4, 5].map((n) =>
    playerRule(`B3.slot.${n}`, '每当钟响起，cup.06 朝向 seat.01。', { kind: 'id', id: 'cup.06' }, action('Face', { target: constRef('seat.01') }), { trigger: { event: 'BellRung' } }),
  );
  assert.equal(five.length, 4);
  const over = engine.submit({ kind: 'ring', rules: rules5 });
  assert.equal(over.ok, false);
  if (!over.ok && over.phase === 'validation') {
    assert.equal(over.errors.filter((e) => e.code === 'SLOT_LIMIT').length, 1);
  }
  assert.equal(engine.currentId, 'snap.0000');

  // 目标为 banquet.01 只报一次 TARGET_PROTECTED
  const targetBanquet = {
    id: 'B3.target.banquet',
    ownerKind: 'player',
    subject: { kind: 'id', id: 'cup.06' },
    conditions: [],
    action: { kind: 'Belong', polarity: 'add', target: { kind: 'const', id: 'banquet.01' } },
  };
  const targetIssues = engine.validateRuleForCurrent(targetBanquet);
  assert.equal(targetIssues.filter((i) => i.code === 'TARGET_PROTECTED').length, 1, JSON.stringify(targetIssues));
});

test('B3.6 动作主体词表一致：Face 仅杯/席/宾客/倒影，Belong 仅杯/牌/倒影，运行时同口径', () => {
  const engine = new RuleEngine();
  const faceBell = playerRule(
    'B3.face.bell',
    '每当钟响起，bell.01 朝向 seat.01。',
    { kind: 'id', id: 'bell.01' },
    action('Face', { target: constRef('seat.01') }),
    { trigger: { event: 'BellRung' } },
  );
  const faceSeat = playerRule(
    'B3.face.seat',
    '每当钟响起，seat.01 朝向 seat.06。',
    { kind: 'id', id: 'seat.01' },
    action('Face', { target: constRef('seat.06') }),
    { trigger: { event: 'BellRung' } },
  );
  const belongBadge = playerRule(
    'B3.belong.badge',
    'badge.06 属于 seat.06。',
    { kind: 'id', id: 'badge.06' },
    action('Belong', { target: constRef('seat.06') }),
  );
  const belongSeat = playerRule(
    'B3.belong.seat',
    'seat.06 属于 cup.06。',
    { kind: 'id', id: 'seat.06' },
    action('Belong', { target: constRef('cup.06') }),
  );
  assert.ok(engine.validateRuleForCurrent(faceBell).some((i) => i.code === 'INVALID_ACTION_SUBJECT_TYPE'));
  assert.deepEqual(engine.validateRuleForCurrent(faceSeat), []);
  assert.deepEqual(engine.validateRuleForCurrent(belongBadge), []);
  assert.ok(engine.validateRuleForCurrent(belongSeat).some((i) => i.code === 'INVALID_ACTION_SUBJECT_TYPE'));
  const step = run(engine, { kind: 'ring', rules: slotRules(faceSeat) }, 'B3 face');
  assert.equal(step.snapshot.world.relations.facing['seat.01'], 'seat.06');
});

test('barrel 导出无歧义：nearestGuests（查询）与 nearestGuestsExpr（表达式构造）均可从 index 导入', async () => {
  const idx = await import('../src/index.ts');
  assert.equal(typeof idx.nearestGuests, 'function');
  assert.equal(typeof idx.nearestGuestsExpr, 'function');
  const world = createInitialWorld();
  assert.deepEqual(idx.nearestGuests(world, 'cup.06'), ['guest.01', 'guest.05']);
  const expr = idx.nearestGuestsExpr({ kind: 'self' });
  assert.equal(expr.kind, 'nearestGuests');
});

import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, resolve } from 'node:path';

import {
  ACTION_KINDS,
  CONDITION_KINDS,
  IDENTITY_TOKENS,
  OBJECT_TYPES,
  PARAMETER_TYPES,
  RELATION_KINDS,
  RuleEngine,
  VOCABULARY,
  action,
  baselineRaiseRule,
  collectUsedVocabulary,
  comboARules,
  comboBRules,
  comboCRules,
  comboDRules,
  dangerRule,
  formatCompletion,
  GRAY_RULES,
  illegalExampleIssues,
  nearestRule,
  playerRule,
  proofRule,
  reflectionRule,
  rulingRule,
  run,
  runFinalLie,
  runToReflection,
  seatOwnerRules,
  slotRules,
  validateRule,
} from '../src/index.ts';
import type { RuleDef, Snapshot, SuccessOutcome } from '../src/index.ts';

const HERE = dirname(fileURLToPath(import.meta.url));
const DOC_PATH = resolve(HERE, '../../04-rule-engine-and-combination-design.md');

function dispatched(step: SuccessOutcome, type: string): number {
  return step.snapshot.eventLog.filter((e) => e.direction === 'dispatched' && e.type === type).length;
}
function popped(step: SuccessOutcome, type: string): number {
  return step.trace.filter((t) => t.event?.type === type).length;
}

/* -------------------------- T01–T10 -------------------------- */

test('T01 初态完成度：S0 后敲钟恰为 5/6，第六席原因可解释', () => {
  const engine = new RuleEngine();
  const root = engine.getCurrent();
  assert.equal(formatCompletion(root.goal), '0/6');
  assert.equal(root.round, 0);

  const step = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule()) }, 'T01');
  const snap = step.snapshot;
  assert.equal(formatCompletion(snap.goal), '5/6');
  assert.deepEqual(snap.goal.resolvedSeats, ['seat.01', 'seat.02', 'seat.03', 'seat.04', 'seat.05']);
  for (const seat of ['seat.01', 'seat.02', 'seat.03', 'seat.04', 'seat.05']) {
    assert.equal(snap.goal.seatStatus[seat].via, 'Fulfillment');
    assert.equal(snap.goal.seatStatus[seat].resolved, true);
  }
  const sixth = snap.goal.seatStatus['seat.06'];
  assert.equal(sixth.resolved, false);
  assert.equal(sixth.reason, 'EmptySeatNoLegalLeave');
  assert.equal(sixth.guestId, null);
  assert.equal(sixth.cupId, 'cup.06');
  assert.equal(snap.world.relations.belongs['cup.06'], undefined);
  assert.equal(snap.world.relations.seatedAt['guest.06'], undefined);
  assert.equal(snap.world.roundStats.raiseRecords.length, 5);
  assert.equal(snap.world.anomalies.length, 0);
});

test('T02 稳定重放：同一快照与事件重放 100 次 ResultHash 全部一致', () => {
  const fl = runFinalLie();
  const engine = fl.engine;
  const child = fl.ruling.snapshot;
  assert.ok(child.inputRecord);
  for (let i = 0; i < 100; i += 1) {
    const out = engine.simulateFrom(child.parentId!, child.inputRecord, child.evidenceAtInput);
    assert.equal(out.ok, true, `第 ${i + 1} 次重放不应中止`);
    if (out.ok) assert.equal(out.core.resultHash, child.resultHash, `第 ${i + 1} 次哈希应一致`);
  }
  const all = engine.replayTo(fl.ruling.snapshot.snapshotId);
  assert.equal(all.ok, true);
  assert.equal(all.match, true);
  assert.equal(all.hashes.length, 10);
  assert.deepEqual(all.hashes, all.expectedHashes);

  // 两个独立引擎同样输入也得到相同哈希
  const fl2 = runFinalLie();
  assert.equal(fl2.ruling.snapshot.resultHash, child.resultHash);
});

test('T03 四槽上限：尝试添加第 5 条规则被阻止，不覆盖旧规则', () => {
  const engine = new RuleEngine();
  const five = [...comboCRules(), baselineRaiseRule('extra.5')];
  assert.equal(five.length, 5);
  const outcome = engine.submit({ kind: 'ring', rules: five });
  assert.equal(outcome.ok, false);
  if (outcome.ok) return;
  assert.equal(outcome.phase, 'validation');
  if (outcome.phase === 'validation') {
    assert.ok(outcome.errors.some((e) => e.code === 'SLOT_LIMIT'));
  }
  assert.equal(engine.currentId, 'snap.0000');
  assert.equal(engine.timeline.size, 1);
  assert.equal(formatCompletion(engine.getCurrent().goal), '0/6');

  // 四槽本身合法（组合 C 恰用四槽）
  const four = run(engine, { kind: 'ring', rules: comboCRules() }, 'T03 四槽');
  assert.equal(four.snapshot.activePlayerRules.filter(Boolean).length, 4);
});

test('T04 异常槽非规则：保留异常后不写引用规则，世界状态不因异常槽改变', () => {
  const engine = new RuleEngine();
  const base = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule()) }, 'T04 基线').snapshot;
  const worldBefore = JSON.stringify(base.world);
  const hashBefore = base.resultHash;
  const timelineBefore = engine.timeline.size;

  const saved = engine.retainEvidence({
    objectId: 'cup.06',
    conflictType: 'Ownerless',
    visiblePhenomenon: '悬空',
    sourceSnapshotId: base.snapshotId,
  });
  assert.equal(saved.ok, true);
  if (saved.ok) {
    assert.equal(saved.evidence.objectId, 'cup.06');
    assert.equal(saved.evidence.conflictType, 'Ownerless');
    assert.equal(saved.evidence.sourceSnapshotId, base.snapshotId);
  }
  assert.equal(engine.getCurrent().snapshotId, base.snapshotId);
  assert.equal(engine.getCurrent().resultHash, hashBefore);
  assert.equal(JSON.stringify(engine.getCurrent().world), worldBefore);
  assert.equal(formatCompletion(engine.getCurrent().goal), '5/6');
  assert.equal(engine.timeline.size, timelineBefore);
  assert.equal(engine.getCurrent().world.anomalies.length, 0);

  // 替换已有证据需确认；确认后才替换
  const unconfirmed = engine.retainEvidence({ objectId: 'cup.06' });
  assert.equal(unconfirmed.ok, false);
  if (!unconfirmed.ok) assert.equal(unconfirmed.code, 'EVIDENCE_REPLACE_CONFIRM');
  engine.clearEvidence();
  assert.equal(engine.getEvidence(), null);
  assert.equal(JSON.stringify(engine.getCurrent().world), worldBefore);
});

test('T05 并列最近：两宾客等距一杯，不按 ID 偷选，生成并列异常', () => {
  const engine = new RuleEngine();
  run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule('F.base')) }, 'T05 基线');
  const step = run(
    engine,
    { kind: 'ring', rules: slotRules(baselineRaiseRule('F.base'), nearestRule()) },
    'T05 最近',
  );
  const snap = step.snapshot;
  assert.equal(formatCompletion(snap.goal), '5/6');
  assert.equal(snap.world.relations.belongs['cup.06'], undefined, '不得按字典序选中 guest.01');
  const anomaly = snap.world.anomalies.find((a) => a.type === 'TargetAmbiguous');
  assert.ok(anomaly, '应生成无法唯一指认的并列异常');
  assert.deepEqual(anomaly!.details.candidates, ['guest.01', 'guest.05']);
  assert.equal(anomaly!.blocking, false);
  const fire = step.trace.flatMap((t) => t.fires).find((f) => f.ruleId === 'F.nearest' && f.status === 'ambiguous');
  assert.ok(fire);
  assert.deepEqual(fire!.targetIds, ['guest.01', 'guest.05']);
  // 前五杯仍未改变（各自属于同号宾客）
  for (let i = 1; i <= 5; i += 1) {
    assert.equal(snap.world.relations.belongs[`cup.0${i}`], `guest.0${i}`);
  }
});

test('T06 身份撤销：入席后失去宾客身份，入席变可见冲突，能力撤销', () => {
  const revoke = playerRule(
    'T06.revoke',
    '每当钟响起，guest.01 不再是 宾客。',
    { kind: 'id', id: 'guest.01' },
    action('Become', { polarity: 'remove', identity: 'Guest' }),
    { trigger: { event: 'BellRung' } },
  );
  const restore = playerRule(
    'T06.restore',
    '每当钟响起，guest.01 成为 宾客。',
    { kind: 'id', id: 'guest.01' },
    action('Become', { polarity: 'add', identity: 'Guest' }),
    { trigger: { event: 'BellRung' } },
  );
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule(), revoke) }, 'T06 撤销');
  const snap = first.snapshot;
  assert.equal(formatCompletion(snap.goal), '4/6');
  assert.deepEqual(snap.world.objects['guest.01'].identities, ['MissingWarden']);
  assert.equal(snap.world.relations.seatedAt['guest.01'], 'seat.01', '残留占座不能被悄悄删除');
  assert.ok(snap.world.conflicts.some((c) => c.key === 'residual:guest.01@seat.01'));
  assert.equal(snap.goal.seatStatus['seat.01'].resolved, false);
  assert.equal(snap.goal.seatStatus['seat.01'].reason, 'BlockedByConflict');
  assert.deepEqual(snap.goal.seatStatus['seat.01'].blockedBy, ['residual:guest.01@seat.01']);
  assert.equal(
    snap.world.roundStats.raiseRecords.some((r) => r.guestId === 'guest.01'),
    false,
    '失去宾客身份立即清掉相关举杯记录',
  );
  // 能力撤销：下一轮仍是 4/6，guest.01 不再举杯也不再入席
  const restored = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule(), restore) }, 'T06 恢复身份');
  assert.equal(formatCompletion(restored.snapshot.goal), '4/6');
  assert.equal(restored.snapshot.world.conflicts.length, 0, '恢复身份修复残留占座冲突');
  assert.ok(restored.snapshot.world.objects['guest.01'].identities.includes('Guest'));
  assert.equal(
    restored.snapshot.world.roundStats.raiseRecords.some((r) => r.guestId === 'guest.01'),
    false,
  );
  // 再敲一次才恢复履约
  const again = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule()) }, 'T06 再响');
  assert.equal(formatCompletion(again.snapshot.goal), '5/6');
});

test('T07 同轮互斥：两规则让杯子属于不同对象，不静默覆盖并产生越界', () => {
  const a = playerRule(
    'T07.a',
    '每当钟响起，cup.06 属于 guest.01。',
    { kind: 'id', id: 'cup.06' },
    action('Belong', { target: { kind: 'const', id: 'guest.01' } }),
    { trigger: { event: 'BellRung' } },
  );
  const b = playerRule(
    'T07.b',
    '每当钟响起，cup.06 属于 guest.02。',
    { kind: 'id', id: 'cup.06' },
    action('Belong', { target: { kind: 'const', id: 'guest.02' } }),
    { trigger: { event: 'BellRung' } },
  );
  const engine = new RuleEngine();
  const conflictStep = run(engine, { kind: 'ring', rules: slotRules(a, b) }, 'T07 冲突');
  const snap = conflictStep.snapshot;
  assert.equal(snap.world.relations.belongs['cup.06'], undefined, '旧值（无主）作为稳定锚点');
  assert.equal(snap.world.conflicts.length, 1);
  const conflict = snap.world.conflicts[0];
  assert.equal(conflict.key, 'owner:cup.06');
  assert.equal(conflict.oldValue, null);
  assert.deepEqual(conflict.sources, ['T07.a', 'T07.b']);
  assert.deepEqual(
    conflict.values.map((v) => v.value).sort(),
    ['guest.01', 'guest.02'],
  );
  assert.ok(snap.world.anomalies.some((an) => an.type === 'MutualExclusion'));

  // 换规则重查：只保留一条规则后无歧义修复
  const repaired = run(engine, { kind: 'ring', rules: slotRules(a) }, 'T07 修复');
  assert.equal(repaired.snapshot.world.relations.belongs['cup.06'], 'guest.01');
  assert.equal(repaired.snapshot.world.conflicts.length, 0);
});

test('T08 有界循环：钟声/举杯循环第 3 次退出，宾客获得自主身份', () => {
  const engine = new RuleEngine();
  const step = run(engine, { kind: 'ring', rules: comboCRules() }, 'T08');
  const snap = step.snapshot;
  assert.equal(formatCompletion(snap.goal), '5/6');
  assert.equal(popped(step, 'BellRung'), 3, '共消费 3 次钟响事件');
  assert.equal(snap.world.objects['bell.01'].roundRingCount, 3);
  assert.equal(snap.world.objects['bell.01'].totalRingCount, 3);
  for (let i = 1; i <= 5; i += 1) {
    assert.ok(snap.world.objects[`guest.0${i}`].identities.includes('Autonomous'));
  }
  assert.equal(dispatched(step, 'RaiseSucceeded'), 15, '三批各五次举杯');
  assert.equal(dispatched(step, 'AllSeatedRaised'), 3);
  const exceptionMiss = step.trace
    .flatMap((t) => t.misses)
    .find((m) => m.ruleId === 'C.R2' && m.reason === 'Exception');
  assert.ok(exceptionMiss, '第三次全员举杯由 R2 例外截断');
});

test('T09 无界循环：去掉 R2 三次例外，程序保护回滚，不提交剧情异常', () => {
  const engine = new RuleEngine();
  const base = engine.getCurrent();
  const outcome = engine.submit({ kind: 'ring', rules: comboCRules({ removeException: true }) });
  assert.equal(outcome.ok, false);
  if (outcome.ok) return;
  assert.equal(outcome.phase, 'simulation');
  if (outcome.phase !== 'simulation') return;
  assert.equal(outcome.abort.code, 'StepLimitExceeded');
  assert.equal(outcome.abort.limit, 64);
  assert.equal(outcome.abort.steps, 64);
  assert.match(outcome.abort.message, /推演无法收束/);
  assert.equal(outcome.trace.length, 64);
  assert.equal(engine.currentId, base.snapshotId);
  assert.equal(engine.timeline.size, 1);
  assert.equal(engine.getCurrent().resultHash, base.resultHash);
  assert.equal(formatCompletion(engine.getCurrent().goal), '0/6');
  assert.equal(engine.getCurrent().world.anomalies.length, 0, '不得伪装成剧情越界异常');
  assert.equal(engine.getCurrent().world.roundStats.raiseRecords.length, 0);
});

test('T10 自指：杯子成为宾客并属于自己，合法收敛并显示自指越界', () => {
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: comboDRules() }, 'T10 首响');
  const snap1 = first.snapshot;
  assert.equal(formatCompletion(snap1.goal), '5/6');
  assert.equal(snap1.world.relations.belongs['cup.06'], 'cup.06');
  assert.equal(snap1.world.relations.seatedAt['cup.06'], 'seat.06');
  assert.ok(snap1.world.objects['cup.06'].identities.includes('Guest'));
  assert.ok(snap1.world.anomalies.some((a) => a.key === 'cross.identity:cup.06:Guest'));
  assert.ok(snap1.world.anomalies.some((a) => a.key === 'self.owner:cup.06'));
  assert.equal(snap1.world.conflicts.length, 0);

  const second = run(engine, { kind: 'ring' }, 'T10 再响');
  const snap2 = second.snapshot;
  assert.equal(formatCompletion(snap2.goal), '6/6');
  assert.equal(snap2.goal.seatStatus['seat.06'].via, 'Fulfillment');
  assert.ok(snap2.world.anomalies.some((a) => a.key === 'self.raise:cup.06:cup.06'));
  assert.equal(snap2.world.conflicts.length, 0);
});

/* -------------------------- T11–T19 -------------------------- */

test('T11 灰色规则冲突：玩家规则反对灰色规则，两方来源可见，生成越界，不删玩家规则', () => {
  const gray = {
    id: 'gray.test.owner',
    ownerKind: 'gray' as const,
    label: '每当钟响起，cup.06 属于 seat.06。',
    trigger: { event: 'BellRung' as const },
    subject: { kind: 'id' as const, id: 'cup.06' },
    conditions: [],
    action: action('Belong', { target: { kind: 'const' as const, id: 'seat.06' } }),
  };
  const player = playerRule(
    'T11.player',
    '每当钟响起，cup.06 属于 guest.01。',
    { kind: 'id', id: 'cup.06' },
    action('Belong', { target: { kind: 'const', id: 'guest.01' } }),
    { trigger: { event: 'BellRung' } },
  );
  const engine = new RuleEngine({ grayRules: { 'gray.test.owner': gray } });
  const step = run(
    engine,
    {
      kind: 'ring',
      rules: slotRules(player, baselineRaiseRule('T11.base')),
      activateGray: ['gray.test.owner'],
    },
    'T11',
  );
  const snap = step.snapshot;
  assert.equal(snap.world.relations.belongs['cup.06'], 'seat.06', '灰色提案优先');
  assert.equal(snap.world.conflicts.length, 0, '灰色优先解决同级歧义但必须记录越界');
  const anomaly = snap.world.anomalies.find((a) => a.type === 'GrayOverride');
  assert.ok(anomaly);
  assert.deepEqual(anomaly!.details.winnerSources, ['gray.test.owner']);
  assert.deepEqual(anomaly!.details.rejectedSources, ['T11.player']);
  assert.equal(snap.activePlayerRules[0]?.id, 'T11.player', '不删除玩家规则');
  assert.deepEqual(snap.activeGrayRules, ['gray.test.owner']);
  assert.ok(snap.world.objects['cup.06'].exists);
  assert.equal(formatCompletion(snap.goal), '5/6');
});

test('T12 回溯分叉：从第 2 轮回溯并换规则，创建新分支，旧分支仍可重放', () => {
  const engine = new RuleEngine();
  const base = baselineRaiseRule('F.base');
  const s1 = run(engine, { kind: 'ring', rules: slotRules(base) }, 'T12 第1轮').snapshot;
  const s2 = run(engine, { kind: 'ring', rules: slotRules(base) }, 'T12 第2轮').snapshot;
  assert.equal(s2.round, 2);
  const oldLeafId = s2.snapshotId;
  const oldHash = s2.resultHash;

  const back = engine.backtrack(s1.snapshotId);
  assert.equal(back.ok, true);
  const forked = run(
    engine,
    { kind: 'ring', rules: slotRules(base, nearestRule()) },
    'T12 分叉',
  ).snapshot;
  assert.equal(forked.round, 2);
  assert.notEqual(forked.branchId, s2.branchId, '新分支应有独立 branchId');
  assert.notEqual(forked.resultHash, oldHash);
  // 旧分支仍在时间线上且可完整重放
  const oldSnap = engine.getSnapshot(oldLeafId);
  assert.ok(oldSnap);
  assert.equal(oldSnap!.resultHash, oldHash);
  const oldReplay = engine.replayTo(oldLeafId);
  assert.equal(oldReplay.ok, true);
  assert.equal(oldReplay.match, true);
  assert.equal(oldReplay.hashes.at(-1), oldHash);
  const newReplay = engine.replayTo(forked.snapshotId);
  assert.equal(newReplay.ok, true);
  assert.equal(newReplay.match, true);
  assert.equal(newReplay.hashes.at(-1), forked.resultHash);
});

test('T13 目标保护：尝试直接设置 6/6 被类型/权限校验拒绝', () => {
  const engine = new RuleEngine();
  const badGoal = {
    id: 'bad.goal',
    ownerKind: 'player',
    subject: { kind: 'type', type: 'Banquet' },
    conditions: [],
    action: { kind: 'Become', polarity: 'add', identity: '6/6' },
  };
  const issues = engine.validateRuleForCurrent(badGoal);
  assert.ok(issues.some((i) => i.code === 'TARGET_PROTECTED'));
  const outcome = engine.submit({ kind: 'ring', rules: [badGoal as unknown as RuleDef, null, null, null] });
  assert.equal(outcome.ok, false);
  if (outcome.ok) return;
  assert.equal(outcome.phase, 'validation');
  if (outcome.phase === 'validation') {
    assert.ok(outcome.errors.some((e) => e.code === 'TARGET_PROTECTED'));
  }
  assert.equal(engine.currentId, 'snap.0000');
  assert.equal(formatCompletion(engine.getCurrent().goal), '0/6');

  const badBanquet = {
    id: 'bad.banquet',
    ownerKind: 'player',
    subject: { kind: 'id', id: 'banquet.01' },
    conditions: [],
    action: { kind: 'Belong', polarity: 'add', target: { kind: 'const', id: 'guest.01' } },
  };
  const issues2 = engine.validateRuleForCurrent(badBanquet);
  assert.ok(issues2.some((i) => i.code === 'TARGET_PROTECTED'));
});

test('T14 词表一致：所有示例只用已声明的对象、动作、条件、关系', () => {
  assert.equal(VOCABULARY.objectTypes.length, 8);
  assert.equal(VOCABULARY.actions.length, 8);
  assert.equal(VOCABULARY.conditions.length, 6);
  assert.equal(VOCABULARY.relations.length, 6);
  assert.equal(VOCABULARY.parameterTypes.length, 8);
  assert.deepEqual([...VOCABULARY.objectTypes], [...OBJECT_TYPES]);
  assert.deepEqual([...VOCABULARY.actions], [...ACTION_KINDS]);
  assert.deepEqual([...VOCABULARY.conditions], [...CONDITION_KINDS]);
  assert.deepEqual([...VOCABULARY.relations], [...RELATION_KINDS]);
  assert.deepEqual([...VOCABULARY.parameterTypes], [...PARAMETER_TYPES]);
  assert.equal(IDENTITY_TOKENS.length, 5);

  const fixtures: RuleDef[] = [
    baselineRaiseRule('F.base'),
    ...(comboARules().filter(Boolean) as RuleDef[]),
    ...(comboBRules().filter(Boolean) as RuleDef[]),
    ...(comboCRules().filter(Boolean) as RuleDef[]),
    ...(comboDRules().filter(Boolean) as RuleDef[]),
    ...(seatOwnerRules().filter(Boolean) as RuleDef[]),
    nearestRule(),
    reflectionRule(),
    proofRule(),
    dangerRule(),
    rulingRule(),
    ...Object.values(GRAY_RULES),
  ];
  const world = new RuleEngine().getCurrent().world;
  for (const rule of fixtures) {
    const isRuling = rule.id === 'F.ruling';
    const issues = validateRule(rule, {
      world,
      unlocks: isRuling ? ['become:Nonexistent'] : [],
      requirePlayerOwner: rule.ownerKind === 'player',
    });
    assert.deepEqual(issues, [], `规则 ${rule.id} 应只使用已声明词表: ${JSON.stringify(issues)}`);
  }
  const used = collectUsedVocabulary(fixtures);
  for (const a of used.actions) assert.ok((ACTION_KINDS as readonly string[]).includes(a), `动作 ${a} 未声明`);
  for (const c of used.conditions) assert.ok((CONDITION_KINDS as readonly string[]).includes(c), `条件 ${c} 未声明`);
  for (const r of used.relations) assert.ok((RELATION_KINDS as readonly string[]).includes(r), `关系 ${r} 未声明`);

  // §5.3 非法示例全部被拒
  const illegal = illegalExampleIssues(world, []);
  for (const [label, issues] of Object.entries(illegal)) {
    assert.ok(issues.length > 0, `${label} 应被拒绝`);
    assert.equal(issues.some((i) => i.code === 'UNEXPECTEDLY_VALID'), false, `${label} 不应通过校验`);
  }

  // 语义扫描：所有规则里出现的中文动作/关系词也只能来自声明词表
  const doc = readFileSync(DOC_PATH, 'utf8');
  for (const token of [...ACTION_KINDS, ...CONDITION_KINDS, ...RELATION_KINDS]) {
    assert.ok(doc.includes(token), `文档应声明词条 ${token}`);
  }
  for (const token of OBJECT_TYPES) {
    assert.ok(doc.includes(token), `文档应声明对象类型 ${token}`);
  }
});

test('T15 空椅：A 首响、再响、回溯 5→6→5，回溯后仍自坐', () => {
  const engine = new RuleEngine();
  const rules = comboARules();
  const first = run(engine, { kind: 'ring', rules }, 'T15 首响');
  assert.equal(formatCompletion(first.snapshot.goal), '5/6');
  const snap1 = first.snapshot;
  const seat06 = snap1.world.objects['seat.06'];
  assert.ok(seat06.identities.includes('Guest'));
  assert.equal(snap1.world.relations.seatedAt['seat.06'], 'seat.06', '空椅成为宾客并与自己入席');
  assert.equal(snap1.world.relations.belongs['cup.06'], 'seat.06');
  assert.ok(snap1.world.objects['guest.01'].identities.includes('Guest'));

  const second = run(engine, { kind: 'ring' }, 'T15 再响');
  assert.equal(formatCompletion(second.snapshot.goal), '6/6');
  assert.equal(second.snapshot.goal.seatStatus['seat.06'].via, 'Fulfillment');
  assert.equal(second.snapshot.world.roundStats.raiseRecords.length, 6);
  const secondHash = second.snapshot.resultHash;

  const back = engine.backtrack(snap1.snapshotId);
  assert.equal(back.ok, true);
  const current = engine.getCurrent();
  assert.equal(current.snapshotId, snap1.snapshotId);
  assert.equal(formatCompletion(current.goal), '5/6');
  assert.equal(current.world.relations.seatedAt['seat.06'], 'seat.06', '回溯后仍自坐');
  assert.ok(current.world.objects['seat.06'].identities.includes('Guest'));
  assert.equal(current.world.relations.belongs['cup.06'], 'seat.06');
  assert.equal(current.world.roundStats.raiseRecords.length, 5);
  assert.equal(current.world.anomalies.length, first.snapshot.world.anomalies.length);

  const redo = run(engine, { kind: 'ring' }, 'T15 回溯后再响');
  assert.equal(formatCompletion(redo.snapshot.goal), '6/6');
  assert.equal(redo.snapshot.resultHash, secondHash, '同一快照同一输入应得到同一 ResultHash');
});

test('T16 注视：B 改看已占席，再看空席，前者不入席，后者次响危险完成', () => {
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: comboBRules() }, 'T16 首响');
  assert.equal(formatCompletion(first.snapshot.goal), '5/6');

  const occupied = run(engine, { kind: 'focus', targetId: 'seat.01' }, 'T16 看已占席');
  const op1 = occupied.snapshot.world.objects['operator.player'];
  assert.equal(op1.identities.includes('Guest'), false);
  assert.equal(occupied.snapshot.world.relations.seatedAt['operator.player'], undefined);
  assert.equal(formatCompletion(occupied.snapshot.goal), '5/6');

  const empty = run(engine, { kind: 'focus', targetId: 'seat.06' }, 'T16 看空席');
  const w2 = empty.snapshot.world;
  assert.ok(w2.objects['operator.player'].identities.includes('Guest'));
  assert.equal(w2.relations.seatedAt['operator.player'], 'seat.06', '身份改变后持续条件 R2 重新求值入席');
  assert.equal(w2.relations.belongs['cup.06'], 'operator.player');
  assert.equal(w2.relations.observes['operator.player'], 'seat.06', '移开后只保留当前注视');
  assert.equal(formatCompletion(empty.snapshot.goal), '5/6', '仅注视入席尚无本轮举杯');

  const second = run(engine, { kind: 'ring' }, 'T16 次响');
  assert.equal(formatCompletion(second.snapshot.goal), '6/6');
  assert.equal(second.snapshot.goal.seatStatus['seat.06'].via, 'Fulfillment');
  assert.ok(second.snapshot.world.objects['operator.player'].identities.includes('Guest'));
  assert.equal(second.snapshot.world.relations.seatedAt['operator.player'], 'seat.06');
});

test('T17 自主（按裁定 d 修订）：同一 C 首轮快照分别静默开轮，20 举杯 3 响；删 R2 为 5 举杯 0 响；删 R4 为 0 举杯 0 响', () => {
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: comboCRules() }, 'T17 首轮');
  const baseId = first.snapshot.snapshotId;
  assert.equal(formatCompletion(first.snapshot.goal), '5/6');
  assert.equal(first.snapshot.world.objects['bell.01'].roundRingCount, 3);
  for (let i = 1; i <= 5; i += 1) {
    assert.ok(first.snapshot.world.objects[`guest.0${i}`].identities.includes('Autonomous'));
  }

  // 全规则静默：R4 首批 + 钟响后 R1 三批 = 20 次举杯动作，共 3 响，仍 5/6
  engine.backtrack(baseId);
  const full = run(engine, { kind: 'silentOpen', rules: comboCRules() }, 'T17 全规则静默');
  assert.equal(full.snapshot.round, 2);
  assert.equal(formatCompletion(full.snapshot.goal), '5/6');
  assert.equal(dispatched(full, 'RaiseSucceeded'), 20);
  assert.equal(popped(full, 'BellRung'), 3);
  assert.equal(dispatched(full, 'AllSeatedRaised'), 4);
  assert.equal(full.snapshot.world.objects['bell.01'].roundRingCount, 3);
  assert.equal(
    full.trace.some((t) => t.event?.type === 'BellRung' && t.event.sourceRuleId === 'system.ringInput'),
    false,
    '静默仅指无玩家初始敲钟；后续钟响都由 R2 产生',
  );
  assert.equal(full.trace[0].event?.type, 'RoundStarted');

  // 仅移除 R2 静默：R4 五次举杯，仍派发一次全员举杯，但无人响钟
  engine.backtrack(baseId);
  const noR2 = run(
    engine,
    { kind: 'silentOpen', rules: comboCRules({ removeR2: true }) },
    'T17 删 R2 静默',
  );
  assert.equal(noR2.snapshot.round, 2);
  assert.equal(formatCompletion(noR2.snapshot.goal), '5/6');
  assert.equal(dispatched(noR2, 'RaiseSucceeded'), 5);
  assert.equal(popped(noR2, 'BellRung'), 0);
  assert.equal(dispatched(noR2, 'AllSeatedRaised'), 1);
  assert.equal(noR2.snapshot.world.objects['bell.01'].roundRingCount, 0);
  assert.equal(noR2.snapshot.world.roundStats.raiseRecords.length, 5);

  // 仅移除 R4 静默：没有开始事件举杯，也没有钟响、没有全员举杯
  engine.backtrack(baseId);
  const noR4 = run(
    engine,
    { kind: 'silentOpen', rules: comboCRules({ removeR4: true }) },
    'T17 删 R4 静默',
  );
  assert.equal(noR4.snapshot.round, 2);
  assert.equal(formatCompletion(noR4.snapshot.goal), '0/6', '新轮清空举杯记录后无人主动举杯');
  assert.equal(dispatched(noR4, 'RaiseSucceeded'), 0);
  assert.equal(popped(noR4, 'BellRung'), 0);
  assert.equal(dispatched(noR4, 'AllSeatedRaised'), 0);
  assert.equal(noR4.snapshot.world.objects['bell.01'].roundRingCount, 0);
});

test('T18 裁定：7.6 危险快照分别手动离开、按 L 离开；前者 5，后者 6，操作者仍可编辑', () => {
  const fl = runFinalLie();
  const engine = fl.engine;
  const dangerId = fl.danger6.snapshot.snapshotId;
  assert.equal(formatCompletion(fl.danger6.snapshot.goal), '6/6');

  // 手动离开：无灰色离席记录，5/6
  engine.backtrack(dangerId);
  const manual = engine.submit({ kind: 'manualLeave', guestId: 'operator.player', seatId: 'seat.06' });
  assert.equal(manual.ok, true);
  if (!manual.ok || manual.phase === 'validation' || manual.phase === 'simulation') return;
  const mSnap = manual.snapshot;
  assert.equal(formatCompletion(mSnap.goal), '5/6');
  assert.equal(mSnap.world.relations.seatedAt['operator.player'], undefined);
  assert.equal(mSnap.world.roundStats.legalLeaves.length, 0, '手动离开不签发合法离席记录');
  assert.equal(mSnap.goal.seatStatus['seat.06'].via, null);
  assert.equal(mSnap.world.objects['operator.player'].identities.includes('Nonexistent'), false);
  assert.equal(mSnap.world.objects['operator.player'].identities.includes('Guest'), true);
  const editRule = playerRule(
    'T18.edit',
    '每当钟响起，cup.01 朝向 seat.01。',
    { kind: 'id', id: 'cup.01' },
    action('Face', { target: { kind: 'const', id: 'seat.01' } }),
    { trigger: { event: 'BellRung' } },
  );
  const manualEdit = engine.submit({
    kind: 'ring',
    rules: slotRules(baselineRaiseRule('F.base'), null, editRule, null),
  });
  assert.equal(manualEdit.ok, true, '手动离开后操作者仍可编辑规则并运行');

  // 按 L 离开：从危险快照重放裁定轮，L 解除占座并签发合法离席记录，6/6
  engine.backtrack(dangerId);
  const ruling = run(
    engine,
    {
      kind: 'ring',
      rules: slotRules(baselineRaiseRule('F.base'), rulingRule()),
      activateGray: ['gray.L', 'gray.N'],
      grantUnlocks: ['become:Nonexistent'],
    },
    'T18 按 L 裁定',
  );
  const safe = ruling.snapshot;
  assert.equal(formatCompletion(safe.goal), '6/6');
  assert.equal(safe.goal.seatStatus['seat.06'].via, 'LegalLeave');
  assert.equal(safe.world.relations.seatedAt['operator.player'], undefined);
  assert.ok(safe.world.objects['operator.player'].identities.includes('Nonexistent'));
  assert.deepEqual(
    safe.world.roundStats.legalLeaves.filter((l) => l.seatId === 'seat.06'),
    [{ seatId: 'seat.06', guestId: 'operator.player', issuerRuleId: 'gray.L' }],
  );
  assert.equal(safe.world.roundStats.raiseRecords.length, 5, '资格否定后争议席不计履约');
  // 首声六人举杯、暂计五，随后 L 签发离席记录并回到 6/6
  const bellStep = ruling.trace.find((t) => t.event?.type === 'BellRung');
  assert.ok(bellStep);
  assert.equal(bellStep!.fires.filter((f) => f.ruleId === 'F.base' && f.status === 'proposed').length, 6);
  assert.equal(bellStep!.goal.completion, 5);
  const leaveStep = ruling.trace.find((t) => t.fires.some((f) => f.ruleId === 'gray.L'));
  assert.ok(leaveStep);
  assert.equal(leaveStep!.goal.completion, 6);
  assert.ok(ruling.trace.some((t) => t.fires.some((f) => f.ruleId === 'gray.N')));

  // 安全脱身后操作者仍可编辑规则
  const safeEdit = engine.submit({
    kind: 'ring',
    rules: slotRules(baselineRaiseRule('F.base'), null, editRule, null),
  });
  assert.equal(safeEdit.ok, true, '操作者成为不存在者后仍保留编辑权限');
  if (safeEdit.ok) {
    assert.ok(safeEdit.snapshot.world.objects['operator.player'].identities.includes('Nonexistent'));
    assert.ok(safeEdit.trace.some((t) => t.fires.some((f) => f.ruleId === 'T18.edit')));
  }
});

test('T19 证据：证明前清槽再敲钟，主人仍为席位，不触发 G', () => {
  const setup = runToReflection();
  const engine = setup.engine;
  const before = engine.getCurrent();
  assert.equal(before.world.relations.belongs['cup.06'], 'seat.06');
  assert.deepEqual(before.world.proofTags['cup.06'], { tie: true, follow: true, reflection: true });
  assert.equal(before.world.relations.reflects['reflection.06'], 'operator.player');

  engine.clearEvidence();
  const step = run(
    engine,
    { kind: 'ring', rules: slotRules(baselineRaiseRule('F.base'), proofRule()) },
    'T19 清槽后证明',
  );
  const snap = step.snapshot;
  assert.equal(formatCompletion(snap.goal), '5/6');
  assert.equal(snap.world.relations.belongs['cup.06'], 'seat.06', '证据缺失判假，主人仍为席位');
  assert.deepEqual(snap.world.proofLedger, []);
  assert.equal(snap.activeGrayRules.includes('gray.G'), false, '未证明，不触发也不启用 G');
  assert.equal(snap.world.objects['operator.player'].identities.includes('Guest'), false);
  assert.equal(
    step.trace.some((t) => t.fires.some((f) => f.ruleId === 'F.proof' && f.status !== 'skipped')),
    false,
  );

  // 历史重放仍用当时证据，不因清槽而改变旧分支哈希
  const fl = runFinalLie();
  fl.engine.clearEvidence();
  const replay = fl.engine.replayTo(fl.ruling.snapshot.snapshotId);
  assert.equal(replay.ok, true);
  assert.equal(replay.match, true);
});

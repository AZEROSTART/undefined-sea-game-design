import test from 'node:test';
import assert from 'node:assert/strict';

import {
  RuleEngine,
  action,
  cloneJson,
  createInitialWorld,
  formatCompletion,
  playerRule,
  propertyCond,
  run,
  self,
  slotRules,
} from '../src/index.ts';
import type { RuleDef } from '../src/index.ts';

function constRef(id: string) {
  return { kind: 'const' as const, id };
}

function guestRule(id: string, act: Parameters<typeof playerRule>[3], subjectPatch: Record<string, unknown> = {}, opts: Parameters<typeof playerRule>[4] = {}): RuleDef {
  return playerRule(id, `${id}`, { kind: 'type', type: 'Guest', ...subjectPatch } as never, act, opts);
}

function guestRaise(id = 'M1.G.raise'): RuleDef {
  return guestRule(id, action('Raise', { target: constRef('cup.01') }), {}, { trigger: { event: 'BellRung' } });
}
function guestFace(id = 'M1.G.face'): RuleDef {
  return guestRule(id, action('Face', { target: constRef('seat.06') }), {}, { trigger: { event: 'BellRung' } });
}
function guestSeatAt(id = 'M1.G.seatAt'): RuleDef {
  return guestRule(id, action('SeatAt', { target: constRef('seat.06') }), {}, { trigger: { event: 'BellRung' } });
}
function guestLeave(id = 'M1.G.leave'): RuleDef {
  return guestRule(id, action('SeatAt', { polarity: 'remove', target: constRef('seat.01') }), {}, { trigger: { event: 'BellRung' } });
}

const revokeGuest01Rule = () =>
  playerRule(
    'M1.revoke.guest01',
    '每当钟响起，guest.01 不再是 宾客。',
    { kind: 'id', id: 'guest.01' },
    action('Become', { polarity: 'remove', identity: 'Guest' }),
    { trigger: { event: 'BellRung' } },
  );

/* ------------------------- 校验：type:'Guest' ------------------------- */

test('M1 校验：type=Guest 的 Raise/SeatAt/Face 通过；同类选择器与动态条件一致', () => {
  const engine = new RuleEngine();
  const ok = (rule: RuleDef, label: string): void => {
    assert.deepEqual(engine.validateRuleForCurrent(rule), [], `${label} 应通过校验`);
  };
  const codes = (rule: RuleDef): string[] => engine.validateRuleForCurrent(rule).map((i) => i.code);

  // 三种动作 + 席位的入席/离席
  ok(guestRaise(), 'Guest Raise');
  ok(guestSeatAt(), 'Guest SeatAt add');
  ok(guestLeave(), 'Guest SeatAt remove');
  ok(guestFace(), 'Guest Face');

  // 同类选择器：显式 identity / alsoIdentity / excludeIdentity / seated / 动态身份条件
  for (const [name, patch] of [
    ['type Guest + identity Guest', { identity: 'Guest' }],
    ['type Guest + alsoIdentity Autonomous', { alsoIdentity: 'Autonomous' }],
    ['type Guest + excludeIdentity Nonexistent', { excludeIdentity: 'Nonexistent' }],
    ['type Guest + seated seated', { seated: 'seated' }],
    ['type Guest + seated unseated', { seated: 'unseated' }],
  ] as const) {
    ok(guestRule(`M1.${name}.R`, action('Raise', { target: constRef('cup.01') }), patch, { trigger: { event: 'BellRung' } }), `${name} Raise`);
    ok(guestRule(`M1.${name}.S`, action('SeatAt', { target: constRef('seat.06') }), patch, { trigger: { event: 'BellRung' } }), `${name} SeatAt`);
    ok(guestRule(`M1.${name}.F`, action('Face', { target: constRef('seat.06') }), patch, { trigger: { event: 'BellRung' } }), `${name} Face`);
  }
  // 反向：自身条件明确给出 Guest 身份（即使结构类型是 Operator）
  ok(
    guestRule(
      'M1.op.condition.raise',
      action('Raise', { target: constRef('cup.06') }),
      { type: 'Operator' },
      { trigger: { event: 'BellRung' }, conditions: [propertyCond(self, 'identity', 'contains', 'Guest')] },
    ),
    'Operator + Guest 条件 Raise',
  );
  // 显式排除 Guest 身份不能被 type Guest 归一化误判为具备宾客能力
  assert.ok(codes(guestRule('M1.excl.R', action('Raise', { target: constRef('cup.01') }), { excludeIdentity: 'Guest' })).includes('MISSING_GUEST_CAPABILITY'));
  assert.ok(codes(guestRule('M1.excl.S', action('SeatAt', { target: constRef('seat.06') }), { excludeIdentity: 'Guest' })).includes('MISSING_GUEST_CAPABILITY'));
  assert.ok(codes(guestRule('M1.excl.F', action('Face', { target: constRef('seat.06') }), { excludeIdentity: 'Guest' })).includes('INVALID_ACTION_SUBJECT_TYPE'));
});

test('M1 校验负例：错误类型、通配、越权动作仍被拒，不放宽词表', () => {
  const engine = new RuleEngine();
  const codes = (rule: RuleDef): string[] => engine.validateRuleForCurrent(rule).map((i) => i.code);
  const expectCode = (rule: RuleDef, code: string, label: string): void => {
    assert.ok(codes(rule).includes(code), `${label} 应报 ${code}，实际 ${JSON.stringify(codes(rule))}`);
  };

  for (const type of ['Cup', 'Seat', 'Bell', 'Badge', 'Reflection', 'Operator'] as const) {
    expectCode(guestRule(`M1.neg.${type}.R`, action('Raise', { target: constRef('cup.01') }), { type }), 'MISSING_GUEST_CAPABILITY', `${type} Raise`);
    expectCode(guestRule(`M1.neg.${type}.S`, action('SeatAt', { target: constRef('seat.06') }), { type }), 'MISSING_GUEST_CAPABILITY', `${type} SeatAt`);
  }
  for (const type of ['Bell', 'Badge', 'Operator'] as const) {
    expectCode(guestRule(`M1.neg.${type}.F`, action('Face', { target: constRef('seat.06') }), { type }), 'INVALID_ACTION_SUBJECT_TYPE', `${type} Face`);
  }
  // 非宾客但合法的 Face 主体仍可用（杯子/席位/倒影）
  for (const type of ['Cup', 'Seat', 'Reflection'] as const) {
    assert.deepEqual(engine.validateRuleForCurrent(guestRule(`M1.neg.${type}.F.ok`, action('Face', { target: constRef('seat.06') }), { type })), [], `${type} Face 应合法`);
  }

  // 无界通配仍拒
  for (const [kind, act] of [
    ['Raise', action('Raise', { target: constRef('cup.01') })],
    ['SeatAt', action('SeatAt', { target: constRef('seat.06') })],
    ['Face', action('Face', { target: constRef('seat.06') })],
  ] as const) {
    const wildcard = playerRule(`M1.wild.${kind}`, '全部', { kind: 'type' }, act, { trigger: { event: 'BellRung' } });
    expectCode(wildcard, 'SUBJECT_SCOPE_REQUIRED', `通配 ${kind}`);
  }
  // type Guest 不得越权执行 Belong / Ring / Display
  expectCode(guestRule('M1.neg.belong', action('Belong', { target: constRef('seat.06') })), 'INVALID_ACTION_SUBJECT_TYPE', 'Guest Belong');
  expectCode(guestRule('M1.neg.ring', action('Ring')), 'ACTION_SUBJECT_MISMATCH', 'Guest Ring');
  expectCode(guestRule('M1.neg.display', action('Display', { target: { kind: 'token', value: 'OperatorName' } })), 'INVALID_ACTION_SUBJECT_TYPE', 'Guest Display');
  // 错误类型枚举仍拒
  expectCode(guestRule('M1.neg.badtype', action('Raise', { target: constRef('cup.01') }), { type: 'God' }), 'INVALID_VOCABULARY', 'God Raise');
});

/* ------------------------- 实际执行：三动作 ------------------------- */

test('M1 执行：type=Guest 的 Raise 实际让 guest.01 举起 cup.01（1/6）', () => {
  const engine = new RuleEngine();
  const step = run(engine, { kind: 'ring', rules: slotRules(guestRaise()) }, 'M1 Guest Raise');
  assert.equal(formatCompletion(step.snapshot.goal), '1/6');
  assert.deepEqual(step.snapshot.goal.resolvedSeats, ['seat.01']);
  assert.deepEqual(step.snapshot.world.roundStats.raiseRecords, [
    { guestId: 'guest.01', seatId: 'seat.01', cupId: 'cup.01' },
  ]);
  assert.equal(step.snapshot.eventLog.filter((e) => e.direction === 'dispatched' && e.type === 'RaiseSucceeded').length, 1);
  const fires = step.trace.flatMap((t) => t.fires).filter((f) => f.ruleId === 'M1.G.raise');
  assert.ok(fires.some((f) => f.status === 'proposed' && f.targetIds?.[0] === 'cup.01'));
  assert.ok(fires.some((f) => f.status === 'skipped' && f.reason === 'NotCorrespondingCup'));
});

test('M1 执行：type=Guest 的 Face 实际写入五名宾客朝向 seat.06', () => {
  const engine = new RuleEngine();
  const step = run(engine, { kind: 'ring', rules: slotRules(guestFace()) }, 'M1 Guest Face');
  for (let i = 1; i <= 5; i += 1) {
    assert.equal(step.snapshot.world.relations.facing[`guest.0${i}`], 'seat.06');
  }
  assert.equal(step.snapshot.world.relations.facing['operator.player'], undefined);
  assert.equal(step.snapshot.eventLog.filter((e) => e.direction === 'dispatched' && e.type === 'RaiseSucceeded').length, 0);
});

test('M1 执行：type=Guest 的 SeatAt 入席与离席均实际生效', () => {
  // 入席：解锁一名未入席的结构类型 Guest，只有它能满足“双方未配对”前置条件
  const world = cloneJson(createInitialWorld());
  delete world.relations.seatedAt['guest.05'];
  const engineAdd = new RuleEngine({ rootWorld: world });
  const add = run(engineAdd, { kind: 'ring', rules: slotRules(guestSeatAt()) }, 'M1 Guest SeatAt add');
  assert.equal(add.snapshot.world.relations.seatedAt['guest.05'], 'seat.06');
  for (let i = 1; i <= 4; i += 1) {
    assert.equal(add.snapshot.world.relations.seatedAt[`guest.0${i}`], `seat.0${i}`);
  }
  const addFires = add.trace.flatMap((t) => t.fires).filter((f) => f.ruleId === 'M1.G.seatAt');
  assert.ok(addFires.some((f) => f.status === 'proposed' && f.binding.self === 'guest.05'));
  assert.ok(addFires.some((f) => f.status === 'skipped' && f.reason === 'AlreadySeatedElsewhere'));

  // 离席：S0 中 guest.05 离开 seat.05（玩家离席不签发灰色合法离席记录）
  const engineLeave = new RuleEngine();
  const leaveRule = guestRule(
    'M1.G.leave05',
    action('SeatAt', { polarity: 'remove', target: constRef('seat.05') }),
    {},
    { trigger: { event: 'BellRung' } },
  );
  assert.deepEqual(engineLeave.validateRuleForCurrent(leaveRule), []);
  const leave = run(engineLeave, { kind: 'ring', rules: slotRules(leaveRule) }, 'M1 Guest SeatAt remove');
  assert.equal(leave.snapshot.world.relations.seatedAt['guest.05'], undefined);
  assert.equal(leave.snapshot.world.roundStats.legalLeaves.length, 0);
  assert.equal(leave.snapshot.goal.seatStatus['seat.05'].reason, 'EmptySeatNoLegalLeave');
  assert.ok(leave.trace.flatMap((t) => t.fires).some((f) => f.ruleId === 'M1.G.leave05' && f.status === 'proposed'));
});

/* ------------------------- 动态身份语义 ------------------------- */

test('M1 动态身份：撤销 Guest 身份后，type=Guest 的 Raise/Face/SeatAt 均不再作用于该对象，其余宾客仍生效', () => {
  const engine = new RuleEngine();
  const revoked = run(engine, { kind: 'ring', rules: slotRules(revokeGuest01Rule()) }, 'M1 撤销 guest.01');
  assert.deepEqual(revoked.snapshot.world.objects['guest.01'].identities, ['MissingWarden']);
  assert.ok(revoked.snapshot.world.conflicts.some((c) => c.key === 'residual:guest.01@seat.01'));

  // Raise：guest.01 被动态资格拒绝（GuestNotEligible），不会借用结构类型绕过
  const raiseOutcome = run(engine, { kind: 'ring', rules: slotRules(guestRaise('M1.rev.R')) }, 'M1 撤销后 Raise');
  assert.equal(raiseOutcome.snapshot.world.roundStats.raiseRecords.length, 0);
  assert.equal(raiseOutcome.snapshot.world.objects['guest.01'].raised, false);
  assert.ok(
    raiseOutcome.trace.flatMap((t) => t.misses).some((m) => m.ruleId === 'M1.rev.R' && m.subjectId === 'guest.01' && m.reason === 'GuestNotEligible'),
    'guest.01 应记录 GuestNotEligible',
  );

  // Face：guest.01 因失去 Guest 身份被拒（InvalidFaceSubject），其余四名宾客照常朝向
  const faceOutcome = run(engine, { kind: 'ring', rules: slotRules(guestFace('M1.rev.F')) }, 'M1 撤销后 Face');
  assert.equal(faceOutcome.snapshot.world.relations.facing['guest.01'], undefined);
  for (let i = 2; i <= 5; i += 1) {
    assert.equal(faceOutcome.snapshot.world.relations.facing[`guest.0${i}`], 'seat.06');
  }
  assert.ok(
    faceOutcome.trace.flatMap((t) => t.misses).some((m) => m.ruleId === 'M1.rev.F' && m.subjectId === 'guest.01' && m.reason === 'InvalidFaceSubject'),
  );

  // SeatAt remove：guest.01 不能借 type=Guest 越过身份撤销离席，残留占座保持
  const leaveOutcome = run(engine, { kind: 'ring', rules: slotRules(guestLeave('M1.rev.L')) }, 'M1 撤销后 SeatAt remove');
  assert.equal(leaveOutcome.snapshot.world.relations.seatedAt['guest.01'], 'seat.01');
  assert.equal(leaveOutcome.snapshot.world.roundStats.legalLeaves.length, 0);
  assert.ok(
    leaveOutcome.trace.flatMap((t) => t.misses).some((m) => m.ruleId === 'M1.rev.L' && m.subjectId === 'guest.01' && m.reason === 'MissingGuestIdentity'),
  );
});

test('M1 同类选择器执行：type=Guest 叠加 alsoIdentity Autonomous 仍按动态身份匹配', () => {
  // 先让五名宾客获得 Autonomous，再以 type=Guest + alsoIdentity=Autonomous 触发举杯
  const engine = new RuleEngine();
  const grant = playerRule(
    'M1.grant.auto',
    '每当钟响起，已入席宾客 成为 自主者。',
    { kind: 'type', identity: 'Guest', seated: 'seated' },
    action('Become', { identity: 'Autonomous', polarity: 'add' }),
    { trigger: { event: 'BellRung' } },
  );
  run(engine, { kind: 'ring', rules: slotRules(grant) }, 'M1 授予自主者');
  const raiseAuto = guestRule(
    'M1.G.auto.raise',
    action('Raise', { target: { kind: 'corresponding', of: { kind: 'seatOf', of: self }, targetType: 'Cup' } }),
    { alsoIdentity: 'Autonomous' },
    { trigger: { event: 'BellRung' } },
  );
  assert.deepEqual(engine.validateRuleForCurrent(raiseAuto), []);
  const step = run(engine, { kind: 'ring', rules: slotRules(raiseAuto) }, 'M1 自主宾客举杯');
  assert.equal(formatCompletion(step.snapshot.goal), '5/6');
  assert.equal(step.snapshot.world.roundStats.raiseRecords.length, 5);
  assert.equal(step.snapshot.world.roundStats.raiseRecords.every((r) => r.guestId.startsWith('guest.0')), true);
});

import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn, type ChildProcess } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import {
  DISCOVERY_SPECS,
  RuleEngine,
  action,
  baselineRaiseRule,
  bindVar,
  comboARules,
  comboBRules,
  comboCRules,
  comboDRules,
  constRef,
  corresponding,
  deriveChapterState,
  deriveDiscoveries,
  detectDiscoveryFacts,
  evaluateEndingFacts,
  existenceCond,
  formatCompletion,
  occupantOf,
  ownerBySeatOccupantRule,
  playerRule,
  propertyCond,
  relationCond,
  run,
  runFinalLie,
  self,
  slotRules,
  validateDraft,
} from '../src/index.ts';
import type { RuleDef, Snapshot } from '../src/index.ts';

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..');

/* ---------------------- 三条差异化隐藏解法（四槽、只用现有词表） ---------------------- */

/** H1 倒影映名：先让空席的倒影映出操作者并成为宾客入席；下一轮再换入归属，第三响举杯。 */
function h1Ring1Rules(): (RuleDef | null)[] {
  const seatOfReflection = corresponding(corresponding(self, 'Cup'), 'Seat');
  const display = playerRule(
    'H1.display',
    '若空席对应的倒影没有席主，该倒影 显示 操作者。',
    { kind: 'type', type: 'Reflection' },
    action('Display', { target: constRef('operator.player') }),
    { conditions: [existenceCond(occupantOf(seatOfReflection), false)] },
  );
  const become = playerRule(
    'H1.become',
    '若倒影对应的席位没有入席者，该倒影 成为 宾客。',
    { kind: 'type', type: 'Reflection' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [existenceCond(occupantOf(seatOfReflection), false)] },
  );
  const seat = playerRule(
    'H1.seat',
    '若具有宾客身份的倒影尚未入席，该倒影 入席 与自己对应的席位。',
    { kind: 'type', type: 'Reflection', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: seatOfReflection }),
  );
  return [baselineRaiseRule('H1.base'), display, become, seat];
}

function h1CompleteRules(): (RuleDef | null)[] {
  const seatOfReflection = corresponding(corresponding(self, 'Cup'), 'Seat');
  const become = playerRule(
    'H1.become',
    '若倒影对应的席位没有入席者，该倒影 成为 宾客。',
    { kind: 'type', type: 'Reflection' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [existenceCond(occupantOf(seatOfReflection), false)] },
  );
  const seat = playerRule(
    'H1.seat',
    '若具有宾客身份的倒影尚未入席，该倒影 入席 与自己对应的席位。',
    { kind: 'type', type: 'Reflection', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: seatOfReflection }),
  );
  return [baselineRaiseRule('H1.base'), become, seat, ownerBySeatOccupantRule('H1.owner')];
}

/** H2 钟自鸣：钟先成为宾客入席，并在全员举杯后自己额外响一次（本轮 ≥2 例外截断）；下轮补归属。 */
function h2Ring1Rules(): (RuleDef | null)[] {
  const seat = bindVar('seat', 'Seat');
  const become = playerRule(
    'H2.become',
    '钟 成为 宾客。',
    { kind: 'type', type: 'Bell' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
  );
  const seatRule = playerRule(
    'H2.seat',
    '若具有宾客身份的钟尚未入席，钟 入席 空席。',
    { kind: 'type', type: 'Bell', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: seat }),
    {
      conditions: [
        relationCond('CorrespondsTo', seat, bindVar('cup', 'Cup')),
        existenceCond(occupantOf(seat), false),
      ],
    },
  );
  const selfRing = playerRule(
    'H2.selfRing',
    '每当本轮已入席宾客全部完成举杯，钟 响起；例外：钟.本轮响起次数 ≥ 2。',
    { kind: 'type', type: 'Bell' },
    action('Ring'),
    { trigger: { event: 'AllSeatedRaised' }, exception: propertyCond(self, 'roundRingCount', '≥', 2) },
  );
  return [baselineRaiseRule('H2.base'), become, seatRule, selfRing];
}

function h2CompleteRules(): (RuleDef | null)[] {
  const seat = bindVar('seat', 'Seat');
  const become = playerRule(
    'H2.become',
    '钟 成为 宾客。',
    { kind: 'type', type: 'Bell' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
  );
  const seatRule = playerRule(
    'H2.seat',
    '若具有宾客身份的钟尚未入席，钟 入席 空席。',
    { kind: 'type', type: 'Bell', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: seat }),
    {
      conditions: [
        relationCond('CorrespondsTo', seat, bindVar('cup', 'Cup')),
        existenceCond(occupantOf(seat), false),
      ],
    },
  );
  return [baselineRaiseRule('H2.base'), become, seatRule, ownerBySeatOccupantRule('H2.owner')];
}

/** H3 有名空牌：无主工牌先显示操作者名，再成为宾客入席；下轮补归属，第三响举杯。 */
function h3Ring1Rules(): (RuleDef | null)[] {
  const name = playerRule(
    'H3.name',
    '若无主工牌，该工牌 显示 操作者名。',
    { kind: 'type', type: 'Badge' },
    action('Display', { target: { kind: 'token', value: 'OperatorName' } }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  const become = playerRule(
    'H3.become',
    '若无主工牌，该工牌 成为 宾客。',
    { kind: 'type', type: 'Badge' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  const seat = playerRule(
    'H3.seat',
    '若具有宾客身份的无主工牌尚未入席，该工牌 入席 第六席。',
    { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: constRef('seat.06') }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  return [baselineRaiseRule('H3.base'), name, become, seat];
}

function h3CompleteRules(): (RuleDef | null)[] {
  const name = playerRule(
    'H3.name',
    '若无主工牌，该工牌 显示 操作者名。',
    { kind: 'type', type: 'Badge' },
    action('Display', { target: { kind: 'token', value: 'OperatorName' } }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  const become = playerRule(
    'H3.become',
    '若无主工牌，该工牌 成为 宾客。',
    { kind: 'type', type: 'Badge' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  return [baselineRaiseRule('H3.base'), name, become, ownerBySeatOccupantRule('H3.owner')];
}

/** 旧的“仅换入席对象”通用骨架：不应再触发 H1/H2/H3 的发现。 */
function genericReflectionSkeleton(): (RuleDef | null)[] {
  const seatOfReflection = corresponding(corresponding(self, 'Cup'), 'Seat');
  const become = playerRule(
    'G.ref.become',
    '若空席对应的倒影没有席主，该倒影 成为 宾客。',
    { kind: 'type', type: 'Reflection' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [existenceCond(occupantOf(seatOfReflection), false)] },
  );
  const seat = playerRule(
    'G.ref.seat',
    '若具有宾客身份的倒影尚未入席，该倒影 入席 与自己对应的席位。',
    { kind: 'type', type: 'Reflection', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: seatOfReflection }),
  );
  return [baselineRaiseRule('G.ref.base'), become, seat, ownerBySeatOccupantRule('G.ref.owner')];
}

function genericBellSkeleton(): (RuleDef | null)[] {
  const seat = bindVar('seat', 'Seat');
  const become = playerRule('G.bell.become', '钟 成为 宾客。', { kind: 'type', type: 'Bell' }, action('Become', { identity: 'Guest', polarity: 'add' }));
  const seatRule = playerRule(
    'G.bell.seat',
    '若具有宾客身份的钟尚未入席，钟 入席 空席。',
    { kind: 'type', type: 'Bell', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: seat }),
    { conditions: [relationCond('CorrespondsTo', seat, bindVar('cup', 'Cup')), existenceCond(occupantOf(seat), false)] },
  );
  return [baselineRaiseRule('G.bell.base'), become, seatRule, ownerBySeatOccupantRule('G.bell.owner')];
}

function genericBadgeSkeleton(): (RuleDef | null)[] {
  const become = playerRule(
    'G.badge.become',
    '若无主工牌，该工牌 成为 宾客。',
    { kind: 'type', type: 'Badge' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  const seat = playerRule(
    'G.badge.seat',
    '若具有宾客身份的无主工牌尚未入席，该工牌 入席 第六席。',
    { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: constRef('seat.06') }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  return [baselineRaiseRule('G.badge.base'), become, seat, ownerBySeatOccupantRule('G.badge.owner')];
}

/* ------------------------------ 两条异常路线 ------------------------------ */

function badgeTopNameRules(): (RuleDef | null)[] {
  const owner = bindVar('owner', 'Guest');
  const r1 = playerRule(
    'X1.R1',
    '若工牌属于失踪守界员，该工牌 显示 操作者名。',
    { kind: 'type', type: 'Badge' },
    action('Display', { target: { kind: 'token', value: 'OperatorName' } }),
    {
      conditions: [
        relationCond('BelongsTo', self, owner),
        propertyCond(owner, 'identity', 'contains', 'MissingWarden'),
      ],
    },
  );
  return slotRules(baselineRaiseRule('X1.R0'), r1);
}

function seatedNonexistentRules(): (RuleDef | null)[] {
  const r1 = playerRule(
    'X2.R1',
    '每当钟响，已入席的失踪守界员 成为 不存在者。',
    { kind: 'type', identity: 'MissingWarden', seated: 'seated' },
    action('Become', { identity: 'Nonexistent', polarity: 'add' }),
    { trigger: { event: 'BellRung' } },
  );
  return slotRules(baselineRaiseRule('X2.R0'), r1);
}

/* ------------------------------ 一条破壁者路线 ------------------------------ */

function wallBreakerRules(): (RuleDef | null)[] {
  const r1 = baselineRaiseRule('W.R1');
  const r2 = playerRule(
    'W.R2',
    '若无主工牌，该工牌 成为 宾客。',
    { kind: 'type', type: 'Badge' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  const r3 = playerRule(
    'W.R3',
    '每当钟响，具有宾客身份的无主工牌 入席 第六席。',
    { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: constRef('seat.06') }),
    { trigger: { event: 'BellRung' }, conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  const r4 = playerRule(
    'W.R4',
    '无主且具有宾客身份、已入席的工牌 成为 不存在者。',
    { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'seated' },
    action('Become', { identity: 'Nonexistent', polarity: 'add' }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  return [r1, r2, r3, r4];
}

function discoveredIds(engine: RuleEngine): string[] {
  return deriveDiscoveries(engine).entries.filter((e) => e.discovered).map((e) => e.id);
}

function assertDraftValid(engine: RuleEngine, rules: (RuleDef | null)[], unlocks: string[] = []) {
  assert.deepEqual(validateDraft(rules, { world: engine.getCurrent().world, unlocks }), []);
}

function cloneBaseSnapshot(): Snapshot {
  return JSON.parse(JSON.stringify(new RuleEngine().getCurrent())) as Snapshot;
}

/* ================================ A–D 复核 ================================ */

test('A–D 实际机制复核：A/D 两响 6/6，B 注视入席危险 6/6，C 自主觉醒首轮与静默开轮均停在 5/6', () => {
  // A 空椅成为宾客
  {
    const e = new RuleEngine();
    const a1 = run(e, { kind: 'ring', rules: comboARules() }, 'A1');
    assert.equal(formatCompletion(a1.snapshot.goal), '5/6');
    assert.ok(a1.snapshot.world.objects['seat.06'].identities.includes('Guest'));
    assert.equal(a1.snapshot.world.relations.seatedAt['seat.06'], 'seat.06');
    assert.equal(a1.snapshot.world.relations.belongs['cup.06'], 'seat.06');
    let d = deriveDiscoveries(e);
    assert.deepEqual(discoveredIds(e), ['A']);
    assert.equal(d.currentSix, false);
    const a2 = run(e, { kind: 'ring', rules: comboARules() }, 'A2');
    assert.equal(formatCompletion(a2.snapshot.goal), '6/6');
    d = deriveDiscoveries(e);
    assert.equal(d.currentSix, true);
    assert.equal(d.safeEscapeAchieved, false);
  }
  // B 注视使操作者入席
  {
    const e = new RuleEngine();
    run(e, { kind: 'ring', rules: comboBRules() }, 'B1');
    assert.equal(discoveredIds(e).includes('B'), false, '只看空席不入席，不应触发 B');
    run(e, { kind: 'focus', targetId: 'seat.06' }, 'B-focus');
    assert.ok(e.getCurrent().world.objects['operator.player'].identities.includes('Guest'));
    assert.equal(e.getCurrent().world.relations.seatedAt['operator.player'], 'seat.06');
    assert.deepEqual(discoveredIds(e), ['B']);
    const b2 = run(e, { kind: 'ring', rules: comboBRules() }, 'B2');
    assert.equal(formatCompletion(b2.snapshot.goal), '6/6');
    const ch = deriveChapterState(e);
    assert.equal(ch.dangerousCompletion, true);
    assert.equal(ch.storyEnding, false);
    assert.equal(deriveDiscoveries(e).safeEscapeAchieved, false, 'B 的危险 6/6 不是安全脱身');
  }
  // C 钟声与举杯循环三次 → 自主觉醒，保留 5/6
  {
    const e = new RuleEngine();
    const c1 = run(e, { kind: 'ring', rules: comboCRules() }, 'C1');
    assert.equal(formatCompletion(c1.snapshot.goal), '5/6');
    const autonomous = Object.values(c1.snapshot.world.objects).filter((o) => o.identities.includes('Autonomous')).map((o) => o.id).sort();
    assert.deepEqual(autonomous, ['guest.01', 'guest.02', 'guest.03', 'guest.04', 'guest.05']);
    assert.equal(c1.snapshot.world.objects['bell.01'].roundRingCount, 3);
    assert.deepEqual(discoveredIds(e), ['C']);
    assert.equal(deriveDiscoveries(e).currentSix, false);
    const c2 = run(e, { kind: 'silentOpen', rules: comboCRules() }, 'C2');
    assert.equal(formatCompletion(c2.snapshot.goal), '5/6', '静默开轮后仍为 5/6');
    assert.equal(c2.trace.filter((st) => st.event?.type === 'RaiseSucceeded').length, 20, 'R4 首批 + R1 三批 = 20 次举杯事件');
    assert.equal(c2.trace.filter((st) => st.event?.type === 'BellRung').length, 3, '每轮重新计数，静默开轮仍连锁 3 响');
    assert.deepEqual(discoveredIds(e), ['C']);
    assert.equal(deriveChapterState(e).sandboxComplete, false);
  }
  // D 杯子赴宴
  {
    const e = new RuleEngine();
    const d1 = run(e, { kind: 'ring', rules: comboDRules() }, 'D1');
    assert.equal(formatCompletion(d1.snapshot.goal), '5/6');
    assert.ok(d1.snapshot.world.objects['cup.06'].identities.includes('Guest'));
    assert.equal(d1.snapshot.world.relations.seatedAt['cup.06'], 'seat.06');
    assert.equal(d1.snapshot.world.relations.belongs['cup.06'], 'cup.06');
    assert.deepEqual(discoveredIds(e), ['D']);
    const d2 = run(e, { kind: 'ring', rules: comboDRules() }, 'D2');
    assert.equal(formatCompletion(d2.snapshot.goal), '6/6');
    assert.equal(deriveDiscoveries(e).currentSix, true);
    assert.equal(deriveDiscoveries(e).safeEscapeAchieved, false);
  }
});

/* ===================== 三条差异化隐藏解法（三响两段式） ===================== */

test('H1 倒影映名赴宴：首响先映出操作者并入席（5/6 即发现），二响换入归属，三响 6/6 非安全脱身', () => {
  const e = new RuleEngine();
  const ring1 = h1Ring1Rules();
  assertDraftValid(e, ring1);
  const r1 = run(e, { kind: 'ring', rules: ring1 }, 'H1 首响');
  assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
  const w1 = r1.snapshot.world;
  assert.equal(w1.relations.reflects['reflection.06'], 'operator.player');
  assert.ok(w1.objects['reflection.06'].identities.includes('Guest'));
  assert.equal(w1.relations.seatedAt['reflection.06'], 'seat.06');
  assert.equal(w1.relations.belongs['cup.06'], undefined);
  assert.equal(r1.snapshot.goal.seatStatus['seat.06'].reason, 'CupOwnerMismatch');
  let d = deriveDiscoveries(e);
  assert.deepEqual(discoveredIds(e), ['H1']);
  assert.equal(d.currentSix, false, '发现 H1 不等于到达 6/6');
  assert.equal(d.safeEscapeCurrent, false);

  const complete = h1CompleteRules();
  assertDraftValid(e, complete);
  const r2 = run(e, { kind: 'ring', rules: complete }, 'H1 二响补归属');
  assert.equal(formatCompletion(r2.snapshot.goal), '5/6');
  assert.equal(r2.snapshot.world.relations.belongs['cup.06'], 'reflection.06');
  assert.equal(r2.snapshot.goal.seatStatus['seat.06'].reason, 'NoRaiseRecord');
  assert.equal(r2.snapshot.world.relations.reflects['reflection.06'], 'operator.player', '映照关系跨轮保留');
  const r3 = run(e, { kind: 'ring', rules: complete }, 'H1 三响');
  assert.equal(formatCompletion(r3.snapshot.goal), '6/6');
  assert.equal(r3.snapshot.goal.seatStatus['seat.06'].via, 'Fulfillment');
  assert.equal(r3.snapshot.world.roundStats.raiseRecords.some((r) => r.guestId === 'reflection.06' && r.cupId === 'cup.06'), true);
  d = deriveDiscoveries(e);
  assert.equal(d.currentSix, true);
  assert.equal(d.safeEscapeCurrent, false);
  assert.equal(d.safeEscapeAchieved, false);
  assert.equal(deriveChapterState(e).storyEnding, false);
});

test('H2 钟自鸣赴宴：首响钟自己额外响一次（5/6 即发现），二响换入归属，三响 6/6 非安全脱身', () => {
  const e = new RuleEngine();
  const ring1 = h2Ring1Rules();
  assertDraftValid(e, ring1);
  const r1 = run(e, { kind: 'ring', rules: ring1 }, 'H2 首响');
  assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
  const w1 = r1.snapshot.world;
  assert.ok(w1.objects['bell.01'].identities.includes('Guest'));
  assert.equal(w1.relations.seatedAt['bell.01'], 'seat.06');
  assert.equal(w1.objects['bell.01'].roundRingCount, 2, '钟在全员举杯后自己额外响了一次');
  assert.equal(w1.objects['bell.01'].totalRingCount, 2);
  assert.equal(w1.objects['bell.01'].totalRingCount > r1.snapshot.round, true);
  assert.equal(r1.snapshot.goal.seatStatus['seat.06'].reason, 'CupOwnerMismatch');
  let d = deriveDiscoveries(e);
  assert.deepEqual(discoveredIds(e), ['H2']);
  assert.equal(d.currentSix, false);
  assert.equal(d.safeEscapeCurrent, false);

  const complete = h2CompleteRules();
  assertDraftValid(e, complete);
  const r2 = run(e, { kind: 'ring', rules: complete }, 'H2 二响补归属');
  assert.equal(formatCompletion(r2.snapshot.goal), '5/6');
  assert.equal(r2.snapshot.world.relations.belongs['cup.06'], 'bell.01');
  assert.equal(r2.snapshot.world.objects['bell.01'].totalRingCount > r2.snapshot.round, true, '历史额外钟响仍可作证据');
  const r3 = run(e, { kind: 'ring', rules: complete }, 'H2 三响');
  assert.equal(formatCompletion(r3.snapshot.goal), '6/6');
  assert.equal(r3.snapshot.goal.seatStatus['seat.06'].via, 'Fulfillment');
  d = deriveDiscoveries(e);
  assert.equal(d.currentSix, true);
  assert.equal(d.safeEscapeAchieved, false);
  assert.equal(deriveChapterState(e).storyEnding, false);
});

test('H3 有名空牌赴宴：首响先亮操作者名并入席（5/6 即发现），二响换入归属，三响 6/6 非安全脱身', () => {
  const e = new RuleEngine();
  const ring1 = h3Ring1Rules();
  assertDraftValid(e, ring1);
  const r1 = run(e, { kind: 'ring', rules: ring1 }, 'H3 首响');
  assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
  const w1 = r1.snapshot.world;
  assert.equal(w1.objects['badge.06'].name, 'OperatorName');
  assert.deepEqual(w1.objects['badge.06'].identities, ['Guest']);
  assert.equal(w1.relations.seatedAt['badge.06'], 'seat.06');
  assert.equal(w1.relations.belongs['badge.06'], undefined);
  assert.equal(w1.objects['badge.01'].name, 'Blank');
  assert.equal(r1.snapshot.goal.seatStatus['seat.06'].reason, 'CupOwnerMismatch');
  let d = deriveDiscoveries(e);
  assert.deepEqual(discoveredIds(e), ['H3']);
  assert.equal(d.currentSix, false);
  assert.equal(d.safeEscapeCurrent, false);

  const complete = h3CompleteRules();
  assertDraftValid(e, complete);
  const r2 = run(e, { kind: 'ring', rules: complete }, 'H3 二响补归属');
  assert.equal(formatCompletion(r2.snapshot.goal), '5/6');
  assert.equal(r2.snapshot.world.relations.belongs['cup.06'], 'badge.06');
  assert.equal(r2.snapshot.world.objects['badge.06'].name, 'OperatorName', '名字跨轮保留');
  const r3 = run(e, { kind: 'ring', rules: complete }, 'H3 三响');
  assert.equal(formatCompletion(r3.snapshot.goal), '6/6');
  assert.equal(r3.snapshot.goal.seatStatus['seat.06'].via, 'Fulfillment');
  d = deriveDiscoveries(e);
  assert.equal(d.currentSix, true);
  assert.equal(d.safeEscapeAchieved, false);
  assert.equal(deriveChapterState(e).storyEnding, false);
});

test('单换入席对象不能获得发现：旧的倒影/钟/工牌通用骨架仍能 6/6，但 H1/H2/H3 均不触发', () => {
  // 倒影通用骨架（不映出操作者）
  {
    const e = new RuleEngine();
    const rules = genericReflectionSkeleton();
    assertDraftValid(e, rules);
    const r1 = run(e, { kind: 'ring', rules }, 'H1 通用首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.deepEqual(discoveredIds(e), []);
    const r2 = run(e, { kind: 'ring', rules }, 'H1 通用再响');
    assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
    assert.equal(r2.snapshot.world.relations.reflects['reflection.06'], 'cup.06');
    assert.deepEqual(discoveredIds(e), [], '倒影没映出操作者，不得记 H1');
  }
  // 钟通用骨架（没有自己额外敲响）
  {
    const e = new RuleEngine();
    const rules = genericBellSkeleton();
    assertDraftValid(e, rules);
    const r1 = run(e, { kind: 'ring', rules }, 'H2 通用首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.objects['bell.01'].roundRingCount, 1);
    assert.equal(r1.snapshot.world.objects['bell.01'].totalRingCount, 1);
    assert.deepEqual(discoveredIds(e), []);
    const r2 = run(e, { kind: 'ring', rules }, 'H2 通用再响');
    assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
    assert.equal(r2.snapshot.world.objects['bell.01'].totalRingCount, 2);
    assert.equal(r2.snapshot.world.objects['bell.01'].totalRingCount > r2.snapshot.round, false);
    assert.deepEqual(discoveredIds(e), [], '钟没有额外自鸣，不得记 H2');
  }
  // 工牌通用骨架（空牌未亮名）
  {
    const e = new RuleEngine();
    const rules = genericBadgeSkeleton();
    assertDraftValid(e, rules);
    const r1 = run(e, { kind: 'ring', rules }, 'H3 通用首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.objects['badge.06'].name, 'Blank');
    assert.deepEqual(discoveredIds(e), []);
    const r2 = run(e, { kind: 'ring', rules }, 'H3 通用再响');
    assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
    assert.deepEqual(discoveredIds(e), [], '空牌没亮名，不得记 H3');
  }
});

test('等价解法保留：换规则 ID、文案、槽位顺序，或用无条件“倒影显示操作者”仍按真实状态识别 H1/H2/H3', () => {
  // H1 等价：不写空席条件，直接让所有倒影显示操作者；其余同，仍识别 H1
  {
    const e = new RuleEngine();
    const seatOfReflection = corresponding(corresponding(self, 'Cup'), 'Seat');
    const rules = [
      baselineRaiseRule('alt.base'),
      playerRule('alt.display', '自定义：倒影显示操作者', { kind: 'type', type: 'Reflection' }, action('Display', { target: constRef('operator.player') })),
      playerRule('alt.become', '自定义：空席倒影成为宾客', { kind: 'type', type: 'Reflection' }, action('Become', { identity: 'Guest' }), { conditions: [existenceCond(occupantOf(seatOfReflection), false)] }),
      playerRule('alt.seat', '自定义：未入席倒影入席对应席', { kind: 'type', type: 'Reflection', identity: 'Guest', seated: 'unseated' }, action('SeatAt', { target: seatOfReflection })),
    ];
    const r1 = run(e, { kind: 'ring', rules }, 'H1 alt');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.relations.reflects['reflection.06'], 'operator.player');
    assert.deepEqual(discoveredIds(e), ['H1']);
  }
  // H2 等价：重命名/换序后首响仍识别 H2（例外阈值 2 不变）
  {
    const e = new RuleEngine();
    const renamed = h2Ring1Rules().map((r, i) => (r ? { ...r, id: `custom.h2.${i}`, label: `自定义 H2 ${i}` } : null));
    const shuffled = [renamed[3], renamed[1], renamed[2], renamed[0]];
    const r1 = run(e, { kind: 'ring', rules: shuffled }, 'H2 alt');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.deepEqual(discoveredIds(e), ['H2']);
  }
  // H3 等价：重命名/换序后首响仍识别 H3
  {
    const e = new RuleEngine();
    const renamed = h3Ring1Rules().map((r, i) => (r ? { ...r, id: `custom.h3.${i}`, label: `自定义 H3 ${i}` } : null));
    const shuffled = [renamed[3], renamed[2], renamed[0], renamed[1]];
    const r1 = run(e, { kind: 'ring', rules: shuffled }, 'H3 alt');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.deepEqual(discoveredIds(e), ['H3']);
  }
});

/* ============================ 异常与破壁者实测 ============================ */

test('X1 顶名：只有失踪守界员的工牌全部显名且无主牌保持空白才触发；六张全显名/只显无主牌/显在他人名下均不触发', () => {
  // 正例
  {
    const e = new RuleEngine();
    const rules = badgeTopNameRules();
    assertDraftValid(e, rules);
    const out = run(e, { kind: 'ring', rules }, 'X1 正例');
    assert.equal(formatCompletion(out.snapshot.goal), '5/6');
    const named = Object.values(out.snapshot.world.objects).filter((o) => o.type === 'Badge' && o.name === 'OperatorName').map((o) => o.id).sort();
    assert.deepEqual(named, ['badge.01', 'badge.02', 'badge.03', 'badge.04', 'badge.05']);
    assert.equal(out.snapshot.world.objects['badge.06'].name, 'Blank');
    assert.deepEqual(discoveredIds(e), ['X1']);
    const d = deriveDiscoveries(e);
    assert.equal(d.currentSix, false);
    assert.equal(d.safeEscapeAchieved, false);
  }
  // 反例 1：不做过滤给全部六张工牌显名
  {
    const e = new RuleEngine();
    const r = playerRule('X1.all', '所有工牌显示操作者名', { kind: 'type', type: 'Badge' }, action('Display', { target: { kind: 'token', value: 'OperatorName' } }));
    const out = run(e, { kind: 'ring', rules: slotRules(baselineRaiseRule('X1.base'), r) }, 'X1 全部显名');
    assert.equal(formatCompletion(out.snapshot.goal), '5/6');
    assert.equal(out.snapshot.world.objects['badge.06'].name, 'OperatorName');
    assert.deepEqual(discoveredIds(e), [], '无主牌也被显名，不是只顶替失踪守界员');
  }
  // 反例 2：只给无主牌显名
  {
    const e = new RuleEngine();
    const r = playerRule('X1.ownerless', '无主工牌显示操作者名', { kind: 'type', type: 'Badge' }, action('Display', { target: { kind: 'token', value: 'OperatorName' } }), { conditions: [propertyCond(self, 'ownerless', '=', true)] });
    const out = run(e, { kind: 'ring', rules: slotRules(baselineRaiseRule('X1.base'), r) }, 'X1 只显无主牌');
    assert.equal(out.snapshot.world.objects['badge.06'].name, 'OperatorName');
    assert.deepEqual(discoveredIds(e), []);
  }
  // 反例 3：无主牌被写成他人（操作者）名下并显名 → 非失踪守界员工牌被显名，不触发 X1
  {
    const e = new RuleEngine();
    const rules = [
      baselineRaiseRule('X1n.base'),
      playerRule('X1n.opGuest', '操作者成为宾客', { kind: 'type', type: 'Operator' }, action('Become', { identity: 'Guest' })),
      playerRule('X1n.badgeOwner', '无主工牌属于操作者', { kind: 'type', type: 'Badge' }, action('Belong', { target: constRef('operator.player') }), { conditions: [propertyCond(self, 'ownerless', '=', true)] }),
      playerRule('X1n.badgeName', '若工牌主人身份含宾客，该工牌显示操作者名', { kind: 'type', type: 'Badge' }, action('Display', { target: { kind: 'token', value: 'OperatorName' } }), { conditions: [relationCond('BelongsTo', self, bindVar('owner')), propertyCond(bindVar('owner'), 'identity', 'contains', 'Guest')] }),
    ];
    assertDraftValid(e, rules);
    const out = run(e, { kind: 'ring', rules }, 'X1 显在他人名下');
    assert.equal(out.snapshot.world.objects['badge.06'].name, 'OperatorName');
    assert.deepEqual(discoveredIds(e), [], '无主牌显名在非失踪守界员名下，不触发 X1');
  }
});

test('X2 被宣布不存在：只认仍占席的守界员本人；D+杯成为不存在者只记 D，不误记 X2；开灰规 L/N 后被合法送走不触发', () => {
  // 正例
  {
    const e = new RuleEngine();
    const rules = seatedNonexistentRules();
    assert.deepEqual(validateDraft(rules, { world: e.getCurrent().world, unlocks: [] }).some((i) => i.code === 'PERMISSION_DENIED'), true, '未解锁时明确拒绝');
    assertDraftValid(e, rules, ['become:Nonexistent']);
    const out = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'] }, 'X2 正例');
    assert.equal(formatCompletion(out.snapshot.goal), '0/6');
    const seatedNonexistent = Object.values(out.snapshot.world.objects).filter((o) => o.identities.includes('Nonexistent'));
    assert.equal(seatedNonexistent.length, 5);
    for (const obj of seatedNonexistent) assert.ok(out.snapshot.world.relations.seatedAt[obj.id], `${obj.id} 仍占席`);
    assert.equal(out.snapshot.goal.seatStatus['seat.01'].reason, 'GuestNotEligible');
    assert.deepEqual(discoveredIds(e), ['X2']);
    assert.equal(deriveDiscoveries(e).currentSix, false);
  }
  // 反例 1：D + 杯成为不存在者（不开灰规）
  {
    const e = new RuleEngine();
    const cupGuest = playerRule('X2d.cupGuest', '空席对应杯成为宾客', { kind: 'type', type: 'Cup' }, action('Become', { identity: 'Guest' }), { conditions: [existenceCond(occupantOf(corresponding(self, 'Seat')), false)] });
    const cupSeat = playerRule('X2d.cupSeat', '杯宾客入席对应席', { kind: 'type', type: 'Cup', identity: 'Guest', seated: 'unseated' }, action('SeatAt', { target: corresponding(self, 'Seat') }));
    const cupGone = playerRule('X2d.cupGone', '已入席杯成为不存在者', { kind: 'type', type: 'Cup', identity: 'Guest', seated: 'seated' }, action('Become', { identity: 'Nonexistent' }));
    const rules = [baselineRaiseRule('X2d.base'), cupGuest, cupSeat, cupGone];
    assertDraftValid(e, rules, ['become:Nonexistent']);
    const out = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'] }, 'D+杯不存在');
    assert.equal(formatCompletion(out.snapshot.goal), '5/6');
    assert.ok(out.snapshot.world.objects['cup.06'].identities.includes('Nonexistent'));
    assert.ok(out.snapshot.world.relations.seatedAt['cup.06']);
    assert.deepEqual(discoveredIds(e), ['D'], '只记 D；杯子不是守界员本人，不能记 X2');
  }
  // 反例 2：同一规则打开灰规 L/N → 五人被合法送走，停在 5/6，无 X2/W
  {
    const e = new RuleEngine();
    const rules = seatedNonexistentRules();
    const out = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'X2+L 对照');
    assert.equal(formatCompletion(out.snapshot.goal), '5/6');
    assert.equal(out.snapshot.world.roundStats.legalLeaves.length, 5);
    assert.equal(Object.values(out.snapshot.world.objects).some((o) => o.identities.includes('Nonexistent') && out.snapshot.world.relations.seatedAt[o.id]), false);
    assert.deepEqual(discoveredIds(e), [], '灰规合法送走不是 X2，也不是空白工牌离席 W');
  }
});

test('W 破壁者：空白无主工牌合法离席 6/6 非安全脱身；席/杯/钟被灰规送走及有主/显名工牌离席均不误记 W', () => {
  // 正例
  {
    const e = new RuleEngine();
    const rules = wallBreakerRules();
    assertDraftValid(e, rules, ['become:Nonexistent']);
    const r1 = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'W 首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.ok(r1.snapshot.world.objects['badge.06'].identities.includes('Guest'));
    assert.equal(r1.snapshot.world.relations.seatedAt['badge.06'], undefined);
    assert.deepEqual(discoveredIds(e), [], '首响只登记为宾客，尚未触发 W');

    const r2 = run(e, { kind: 'ring', rules, activateGray: ['gray.L', 'gray.N'] }, 'W 二响');
    assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
    const leave = r2.snapshot.world.roundStats.legalLeaves.find((l) => l.seatId === 'seat.06');
    assert.ok(leave);
    assert.equal(leave.guestId, 'badge.06');
    assert.equal(leave.issuerRuleId, 'gray.L');
    assert.equal(r2.snapshot.goal.seatStatus['seat.06'].via, 'LegalLeave');
    assert.equal(r2.snapshot.world.objects['badge.06'].name, 'Blank');
    assert.equal(r2.snapshot.world.relations.belongs['badge.06'], undefined);
    assert.deepEqual(discoveredIds(e), ['W']);
    let d = deriveDiscoveries(e);
    assert.equal(d.currentSix, true);
    assert.equal(d.safeEscapeCurrent, false, 'W 不是安全脱身');
    assert.equal(d.safeEscapeAchieved, false);
    assert.equal(evaluateEndingFacts(r2.snapshot).isEnding, false);
    const ch = deriveChapterState(e);
    assert.equal(ch.sandboxComplete, true);
    assert.equal(ch.storyEnding, false);
    assert.equal(ch.endingAchieved, false);
    assert.equal(ch.dangerousCompletion, false);
    assert.equal(d.entries.find((x) => x.id === 'W')?.activeInCurrent, true);

    const r3 = run(e, { kind: 'ring', rules, activateGray: ['gray.L', 'gray.N'] }, 'W 三响');
    assert.equal(formatCompletion(r3.snapshot.goal), '5/6', '合法离席记录按轮清空，新轮回到 5/6');
    d = deriveDiscoveries(e);
    assert.equal(discoveredIds(e).includes('W'), true, '分支历史上曾发现 W');
    assert.equal(d.entries.find((x) => x.id === 'W')?.activeInCurrent, false);
    assert.equal(d.currentSix, false);
  }
  // 反例 1：席/杯/钟被灰规送走（完全没有工牌参与）→ 6/6 但 0 发现，不得记 W
  {
    const seatW = () => {
      const e = new RuleEngine();
      const rules = [
        baselineRaiseRule('ws.base'),
        playerRule('ws.guest', '空席成为宾客', { kind: 'type', type: 'Seat' }, action('Become', { identity: 'Guest' }), { conditions: [existenceCond(occupantOf(self), false)] }),
        playerRule('ws.seat', '未入席席位宾客入席自己', { kind: 'type', type: 'Seat', identity: 'Guest', seated: 'unseated' }, action('SeatAt', { target: self })),
        playerRule('ws.gone', '已入席席位宾客成为不存在者', { kind: 'type', type: 'Seat', identity: 'Guest', seated: 'seated' }, action('Become', { identity: 'Nonexistent' })),
      ];
      assertDraftValid(e, rules, ['become:Nonexistent']);
      const out = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'W 反例-席');
      assert.equal(formatCompletion(out.snapshot.goal), '6/6');
      assert.equal(out.snapshot.world.roundStats.legalLeaves[0].guestId, 'seat.06');
      assert.deepEqual(discoveredIds(e), [], '席位合法离席不是空白工牌离席');
    };
    seatW();
    const cupW = () => {
      const e = new RuleEngine();
      const rules = [
        baselineRaiseRule('wc.base'),
        playerRule('wc.guest', '空席对应杯成为宾客', { kind: 'type', type: 'Cup' }, action('Become', { identity: 'Guest' }), { conditions: [existenceCond(occupantOf(corresponding(self, 'Seat')), false)] }),
        playerRule('wc.seat', '未入席杯宾客入席对应席', { kind: 'type', type: 'Cup', identity: 'Guest', seated: 'unseated' }, action('SeatAt', { target: corresponding(self, 'Seat') })),
        playerRule('wc.gone', '已入席杯宾客成为不存在者', { kind: 'type', type: 'Cup', identity: 'Guest', seated: 'seated' }, action('Become', { identity: 'Nonexistent' })),
      ];
      assertDraftValid(e, rules, ['become:Nonexistent']);
      const out = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'W 反例-杯');
      assert.equal(formatCompletion(out.snapshot.goal), '6/6');
      assert.equal(out.snapshot.world.roundStats.legalLeaves[0].guestId, 'cup.06');
      assert.deepEqual(discoveredIds(e), [], '杯子合法离席不是空白工牌离席');
    };
    cupW();
    const bellW = () => {
      const e = new RuleEngine();
      const rules = [
        baselineRaiseRule('wb.base'),
        playerRule('wb.guest', '钟成为宾客', { kind: 'type', type: 'Bell' }, action('Become', { identity: 'Guest' })),
        playerRule('wb.seat', '未入席钟宾客入席第六席', { kind: 'type', type: 'Bell', identity: 'Guest', seated: 'unseated' }, action('SeatAt', { target: constRef('seat.06') })),
        playerRule('wb.gone', '已入席钟宾客成为不存在者', { kind: 'type', type: 'Bell', identity: 'Guest', seated: 'seated' }, action('Become', { identity: 'Nonexistent' })),
      ];
      assertDraftValid(e, rules, ['become:Nonexistent']);
      const out = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'W 反例-钟');
      assert.equal(formatCompletion(out.snapshot.goal), '6/6');
      assert.equal(out.snapshot.world.roundStats.legalLeaves[0].guestId, 'bell.01');
      assert.deepEqual(discoveredIds(e), [], '钟合法离席不是空白工牌离席');
    };
    bellW();
  }
  // 反例 2：有主工牌（badge.01）入席→不存在→灰规 L 合法离席：6/6 但非空白工牌，不得记 W / H3
  {
    const e = new RuleEngine();
    const rules = [
      baselineRaiseRule('wo.base'),
      playerRule('wo.guest', '指定有主工牌成为宾客', { kind: 'id', id: 'badge.01' }, action('Become', { identity: 'Guest' })),
      playerRule('wo.seat', '入席的宾客工牌进入第六席', { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'unseated' }, action('SeatAt', { target: constRef('seat.06') })),
      playerRule('wo.gone', '已入席宾客工牌成为不存在者', { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'seated' }, action('Become', { identity: 'Nonexistent' })),
    ];
    assertDraftValid(e, rules, ['become:Nonexistent']);
    const out = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'W 反例-有主牌');
    assert.equal(formatCompletion(out.snapshot.goal), '6/6');
    assert.equal(out.snapshot.world.roundStats.legalLeaves[0].guestId, 'badge.01');
    assert.deepEqual(discoveredIds(e), [], '有主工牌不是无主空白牌');
  }
  // 反例 3：无主但已显名的工牌合法离席：记 H3（先有名再入席），不记 W（此时已非空白牌）
  {
    const e = new RuleEngine();
    const ring1 = h3Ring1Rules();
    run(e, { kind: 'ring', rules: ring1, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'W 反例-显名牌 首响');
    assert.deepEqual(discoveredIds(e), ['H3']);
    const gone = playerRule('Wn.gone', '已入席的无主工牌宾客成为不存在者', { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'seated' }, action('Become', { identity: 'Nonexistent' }), { conditions: [propertyCond(self, 'ownerless', '=', true)] });
    const rules2 = [baselineRaiseRule('Wn.base'), ring1[1], ring1[2], gone];
    assertDraftValid(e, rules2, ['become:Nonexistent']);
    const out = run(e, { kind: 'ring', rules: rules2, activateGray: ['gray.L', 'gray.N'] }, 'W 反例-显名牌 二响');
    assert.equal(formatCompletion(out.snapshot.goal), '6/6');
    assert.equal(out.snapshot.goal.seatStatus['seat.06'].via, 'LegalLeave');
    assert.equal(out.snapshot.world.objects['badge.06'].name, 'OperatorName');
    assert.deepEqual(discoveredIds(e), ['H3'], '显名后的无主牌不是“空白工牌”，不记 W');
  }
  // 反例 4：W 不勾选灰规 L/N（只有解锁）→ 5/6，没有任何路线被发现
  {
    const e = new RuleEngine();
    const rules = wallBreakerRules();
    run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'] }, 'W 无灰规 首响');
    const out = run(e, { kind: 'ring', rules }, 'W 无灰规 二响');
    assert.equal(formatCompletion(out.snapshot.goal), '5/6');
    assert.equal(out.snapshot.goal.seatStatus['seat.06'].reason, 'GuestNotEligible');
    assert.equal(out.snapshot.world.objects['badge.06'].name, 'Blank');
    assert.deepEqual(discoveredIds(e), [], '灰规未在场时停在 5/6，不误记 W/H3/X2');
  }
});

/* ===================== B/C/H3 反例与主线边界 ===================== */

test('B 需要真实注视证据：主线安全结局无注视不记 B；无注视的操作者规则不入 B；看已占席不入 B', () => {
  // 主线安全结局全程没有注视输入，手记不应出现 B
  {
    const fl = runFinalLie();
    assert.deepEqual(fl.ruling.snapshot.world.relations.observes, {});
    assert.equal(discoveredIds(fl.engine).includes('B'), false, '主线无注视，不得误记 B');
    assert.deepEqual(discoveredIds(fl.engine), [], '主线安全结局不应自动产生任何新路线发现');
    const d = deriveDiscoveries(fl.engine);
    assert.equal(d.safeEscapeCurrent, true);
    assert.equal(d.safeEscapeAchieved, true);
    assert.equal(d.currentSix, true);
    const facts = evaluateEndingFacts(fl.ruling.snapshot);
    assert.deepEqual(
      { proofOwner: facts.proofOwner, operatorNonexistent: facts.operatorNonexistent, operatorNotSeated: facts.operatorNotSeated, grayL: facts.grayL, grayN: facts.grayN, legalSafeLeave: facts.legalSafeLeave, completionSix: facts.completionSix, isEnding: facts.isEnding },
      { proofOwner: true, operatorNonexistent: true, operatorNotSeated: true, grayL: true, grayN: true, legalSafeLeave: true, completionSix: true, isEnding: true },
    );
  }
  // 反例：没有任何注视，只靠规则让操作者成为宾客并坐上第六席，甚至危险 6/6，也不记 B
  {
    const e = new RuleEngine();
    const opGuest = playerRule('Bng.guest', '操作者成为宾客', { kind: 'type', type: 'Operator' }, action('Become', { identity: 'Guest' }));
    const opSeat = playerRule('Bng.seat', '宾客操作者入席第六席', { kind: 'type', type: 'Operator', identity: 'Guest', seated: 'unseated' }, action('SeatAt', { target: constRef('seat.06') }));
    const rules = [baselineRaiseRule('Bng.base'), opGuest, opSeat, ownerBySeatOccupantRule('Bng.owner')];
    assertDraftValid(e, rules);
    const r1 = run(e, { kind: 'ring', rules }, 'B无注视 首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.relations.seatedAt['operator.player'], 'seat.06');
    const r2 = run(e, { kind: 'ring', rules }, 'B无注视 再响');
    assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
    assert.equal(deriveChapterState(e).dangerousCompletion, true);
    assert.equal(Object.keys(r2.snapshot.world.relations.observes).length, 0);
    assert.deepEqual(discoveredIds(e), [], '没有注视事件，不能把操作者入席记成 B');
  }
  // 反例：看已占席 seat.01 不算注视空席登记
  {
    const e = new RuleEngine();
    run(e, { kind: 'ring', rules: comboBRules() }, 'B 看已占席 首响');
    run(e, { kind: 'focus', targetId: 'seat.01' }, 'B 看已占席 focus');
    assert.equal(e.getCurrent().world.relations.seatedAt['operator.player'], undefined);
    assert.equal(discoveredIds(e).includes('B'), false);
  }
});

test('C 需要“一轮 ≥3 次钟响”的事件证据 + 已入席宾客自主者：单给杯子/钟/操作者/单个宾客贴自主者标签不记 C', () => {
  for (const subject of [
    { kind: 'type', type: 'Cup' } as const,
    { kind: 'type', type: 'Bell' } as const,
    { kind: 'type', type: 'Operator' } as const,
    { kind: 'id', id: 'guest.01' } as const,
  ]) {
    const e = new RuleEngine();
    const r = playerRule('C.bad', '无循环直接成为自主者', subject, action('Become', { identity: 'Autonomous' }));
    const rules = slotRules(baselineRaiseRule('C.base'), r);
    assertDraftValid(e, rules);
    const out = run(e, { kind: 'ring', rules }, 'C 反例');
    assert.equal(formatCompletion(out.snapshot.goal), '5/6');
    assert.equal(Object.values(out.snapshot.world.objects).some((o) => o.identities.includes('Autonomous')), true);
    assert.equal(discoveredIds(e).includes('C'), false, `没有三轮钟响循环，直接贴自主者标签不得记 C（${JSON.stringify(subject)}）`);
  }
  // 已有三轮循环 + 五名入席宾客自主者才是 C
  {
    const e = new RuleEngine();
    run(e, { kind: 'ring', rules: comboCRules() }, 'C 正例');
    assert.deepEqual(discoveredIds(e), ['C']);
  }
});

test('H3 只认无主且已亮名的工牌：有主工牌（无名字）入席不记 H3；X1 仍只认失踪守界员所属牌', () => {
  const e = new RuleEngine();
  const rules = [
    baselineRaiseRule('H3bad.base'),
    playerRule('H3bad.guest', '指定有主工牌成为宾客', { kind: 'id', id: 'badge.01' }, action('Become', { identity: 'Guest' })),
    playerRule('H3bad.seat', '未入席宾客工牌入席第六席', { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'unseated' }, action('SeatAt', { target: constRef('seat.06') })),
    ownerBySeatOccupantRule('H3bad.owner'),
  ];
  assertDraftValid(e, rules);
  const out = run(e, { kind: 'ring', rules }, 'H3 反例 有主牌');
  assert.equal(formatCompletion(out.snapshot.goal), '5/6');
  assert.equal(out.snapshot.world.relations.seatedAt['badge.01'], 'seat.06');
  assert.equal(out.snapshot.world.objects['badge.01'].name, 'Blank');
  assert.equal(discoveredIds(e).includes('H3'), false);
  assert.equal(discoveredIds(e).includes('X1'), false);
});

/* ===================== 识别不依赖对象 ID / 规则文本 ===================== */

test('识别不依赖具体对象 ID：把同样的状态事实放到其他对象上，各路线仍分别命中且互不串线', () => {
  const mk = () => cloneBaseSnapshot();

  // A 放到 seat.02
  let s = mk();
  s.world.objects['seat.02'].identities = ['Guest'];
  s.world.relations.seatedAt['seat.02'] = 'seat.02';
  let f = detectDiscoveryFacts(s);
  assert.equal(f.A, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  // D 放到 cup.02
  s = mk();
  s.world.objects['cup.02'].identities = ['Guest'];
  s.world.relations.seatedAt['cup.02'] = 'seat.02';
  f = detectDiscoveryFacts(s);
  assert.equal(f.D, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  // H1 放到 reflection.02：必须映出操作者，且有真实 Display 触发证据（同快照或紧邻上一快照）
  s = mk();
  s.world.objects['reflection.02'].identities = ['Guest'];
  s.world.relations.seatedAt['reflection.02'] = 'seat.02';
  f = detectDiscoveryFacts(s);
  assert.equal(f.H1, false, '只入席、未映出操作者不算 H1');
  s.world.relations.reflects['reflection.02'] = 'operator.player';
  f = detectDiscoveryFacts(s);
  assert.equal(f.H1, false, '只有残留状态、没有真实 Display 动作不算 H1');
  s.trace = [{
    fires: [{ ruleId: 'any.display', action: 'Display', status: 'proposed', outcome: 'accepted', binding: { self: 'reflection.02' }, targetIds: ['operator.player'] }],
    diff: ['reflects:reflection.02:cup.02->operator.player'],
  } as unknown as Snapshot['trace'][number]];
  f = detectDiscoveryFacts(s);
  assert.equal(f.H1, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  // H2：钟以宾客身份入席，且同一轮里有绑定到该钟的规则额外钟响（roundRingCount ≥ 2 + 事件/状态证据）
  s = mk();
  s.round = 1;
  s.world.objects['bell.01'].identities = ['Guest'];
  s.world.objects['bell.01'].roundRingCount = 1;
  s.world.objects['bell.01'].totalRingCount = 2; // 旧口径的“历史累计盈余”不算本轮额外自鸣
  s.world.relations.seatedAt['bell.01'] = 'seat.02';
  f = detectDiscoveryFacts(s);
  assert.equal(f.H2, false, '本轮只有 1 响，历史累计更多不算 H2');
  const h2Parent = mk();
  h2Parent.snapshotId = 'snap.0000';
  s.snapshotId = 'snap.0001';
  s.parentId = 'snap.0000';
  s.world.objects['bell.01'].roundRingCount = 2;
  s.trace = [{ fires: [], diff: ['identity:+bell.01:Guest', 'seat:bell.01@seat.02'] } as unknown as Snapshot['trace'][number]];
  s.eventLog = [{ step: 1, direction: 'dispatched', eventId: 2, type: 'BellRung', sourceRuleId: 'any.bellRule', subjectId: 'bell.01', targetId: 'bell.01' } as unknown as Snapshot['eventLog'][number]];
  f = detectDiscoveryFacts(s, [h2Parent, s]);
  assert.equal(f.H2, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  // C：同一次输入 trace 里第 3 次钟响之后，绑定的已入席宾客发生 Autonomous 有效状态变化才算
  s = mk();
  s.world.objects['guest.03'].identities = ['Guest', 'MissingWarden', 'Autonomous'];
  const bellStep = () => ({ event: { type: 'BellRung' }, fires: [], diff: [] } as unknown as Snapshot['trace'][number]);
  s.trace = [bellStep(), bellStep(), bellStep()];
  assert.equal(detectDiscoveryFacts(s).C, false, '只有三轮状态、没有自主者有效变化的触发证据不算 C');
  s.trace = [
    bellStep(),
    { event: { type: 'BellRung' }, fires: [{ ruleId: 'x.auto', action: 'Become', status: 'proposed', outcome: 'accepted', binding: { self: 'guest.03' } }], diff: ['identity:+guest.03:Autonomous'] } as unknown as Snapshot['trace'][number],
  ];
  assert.equal(detectDiscoveryFacts(s).C, false, '自主者在第 2 响就被直接赋予，不算三轮后的觉醒');
  s.trace = [
    bellStep(), bellStep(),
    { event: { type: 'BellRung' }, fires: [{ ruleId: 'x.auto', action: 'Become', status: 'proposed', outcome: 'accepted', binding: { self: 'guest.03' } }], diff: ['identity:+guest.03:Autonomous'] } as unknown as Snapshot['trace'][number],
  ];
  f = detectDiscoveryFacts(s);
  assert.equal(f.C, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  // H3 放到 badge.03：需要无主 + 已亮操作者名 + 宾客入席；有主不算
  s = mk();
  s.world.objects['badge.03'].identities = ['Guest'];
  s.world.relations.seatedAt['badge.03'] = 'seat.03';
  s.world.objects['badge.03'].name = 'OperatorName';
  f = detectDiscoveryFacts(s);
  assert.equal(f.H3, false, '有主工牌即使有名也不记 H3');
  delete s.world.relations.belongs['badge.03'];
  f = detectDiscoveryFacts(s);
  assert.equal(f.H3, true);
  assert.equal(f.X1, false, '无主牌不参与 X1');
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  // X1：非 06 的失踪守界员牌全部显名、无主牌保持空白
  s = mk();
  for (const b of ['badge.01', 'badge.02', 'badge.03', 'badge.04', 'badge.05']) s.world.objects[b].name = 'OperatorName';
  f = detectDiscoveryFacts(s);
  assert.equal(f.X1, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  // X2 放到 guest.04；非守界员/非人对象不记 X2
  s = mk();
  s.world.objects['guest.04'].identities = ['Guest', 'MissingWarden', 'Nonexistent'];
  f = detectDiscoveryFacts(s);
  assert.equal(f.X2, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);
  s = mk();
  s.world.objects['cup.02'].identities = ['Guest', 'Nonexistent'];
  s.world.relations.seatedAt['cup.02'] = 'seat.02';
  assert.equal(detectDiscoveryFacts(s).X2, false, '杯子留在席上不是人还坐在席上');

  // W：只有无主、空白工牌获得灰规合法离席才算
  s = mk();
  s.world.roundStats.legalLeaves.push({ seatId: 'seat.02', guestId: 'badge.01', issuerRuleId: 'gray.L' });
  assert.equal(detectDiscoveryFacts(s).W, false, '有主工牌合法离席不算 W');
  s.world.roundStats.legalLeaves = [{ seatId: 'seat.02', guestId: 'badge.06', issuerRuleId: 'gray.L' }];
  s.world.objects['badge.06'].name = 'OperatorName';
  assert.equal(detectDiscoveryFacts(s).W, false, '已显名的工牌不再空白，不算 W');
  s.world.objects['badge.06'].name = 'Blank';
  assert.equal(detectDiscoveryFacts(s).W, true);
  // 操作者本人的合法离席（既有安全结局）不算 W
  s = mk();
  s.world.roundStats.legalLeaves.push({ seatId: 'seat.06', guestId: 'operator.player', issuerRuleId: 'gray.L' });
  assert.equal(detectDiscoveryFacts(s).W, false);

  // B：必须在同一次 focus 输入快照内成立（目标席在父快照为空，操作者在该快照成为宾客并联入席该席）
  const parent = mk();
  const focusSnap = mk();
  focusSnap.snapshotId = 'snap.0001';
  focusSnap.parentId = 'snap.0000';
  focusSnap.inputRecord = { command: 'focus', targetId: 'seat.06' };
  focusSnap.eventLog = [{ step: 0, direction: 'popped', eventId: 1, type: 'ObserveStarted', sourceRuleId: 'system.focusInput', subjectId: 'seat.06', targetId: 'seat.06' }];
  focusSnap.world.objects['operator.player'].identities = ['Operator', 'Guest'];
  focusSnap.world.relations.seatedAt['operator.player'] = 'seat.06';
  assert.equal(detectDiscoveryFacts(focusSnap, [parent, focusSnap]).B, true);
  // 注视时席位已有人 → 不算注视空席登记
  parent.world.relations.seatedAt['guest.03'] = 'seat.06';
  assert.equal(detectDiscoveryFacts(focusSnap, [parent, focusSnap]).B, false);
  // 注视快照本身没有任何登记，之后另一轮纯规则让操作者入席 → 不能跨轮拼成 B
  const later = mk();
  later.snapshotId = 'snap.0002';
  later.parentId = 'snap.0001';
  later.world.objects['operator.player'].identities = ['Operator', 'Guest'];
  later.world.relations.seatedAt['operator.player'] = 'seat.06';
  const emptyFocus = mk();
  emptyFocus.snapshotId = 'snap.0001';
  emptyFocus.parentId = 'snap.0000';
  emptyFocus.inputRecord = { command: 'focus', targetId: 'seat.06' };
  emptyFocus.eventLog = [{ step: 0, direction: 'popped', eventId: 1, type: 'ObserveStarted', sourceRuleId: 'system.focusInput', subjectId: 'seat.06', targetId: 'seat.06' }];
  assert.equal(detectDiscoveryFacts(later, [mk(), emptyFocus, later]).B, false);
});

/* ===================== 跨轮无关事件与同轮碰巧并存反例（验收 d0c314c） ===================== */

function selfRingOnlyRules(maxRoundRings = 3): (RuleDef | null)[] {
  return [
    baselineRaiseRule('X.ring.base'),
    playerRule(
      'X.ring.bell',
      '每当本轮已入席宾客全部完成举杯，钟 响起；例外：钟.本轮响起次数 ≥ 上限。',
      { kind: 'type', type: 'Bell' },
      action('Ring'),
      { trigger: { event: 'AllSeatedRaised' }, exception: propertyCond(self, 'roundRingCount', '≥', maxRoundRings) },
    ),
  ];
}

test('H2 跨轮反例：上一轮旧额外钟响不把下一轮通用钟骨架记成 H2；C 分支后通用钟骨架也不误记 H2', () => {
  // 第 1 轮让钟在“不是宾客”时额外多响（3 响），第 2 轮只跑通用钟骨架（无任何自鸣规则）
  {
    const e = new RuleEngine();
    const r1 = run(e, { kind: 'ring', rules: selfRingOnlyRules(3) }, '旧额外钟响 首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.objects['bell.01'].roundRingCount, 3);
    assert.equal(r1.snapshot.world.objects['bell.01'].totalRingCount, 3);
    assert.equal(r1.snapshot.world.objects['bell.01'].identities.includes('Guest'), false);
    assert.deepEqual(discoveredIds(e), [], '钟不是宾客时多响不算 H2');
    const r2 = run(e, { kind: 'ring', rules: genericBellSkeleton() }, '之后通用钟骨架');
    assert.equal(formatCompletion(r2.snapshot.goal), '5/6');
    assert.equal(r2.snapshot.world.objects['bell.01'].roundRingCount, 1, '本轮只响了输入的 1 次');
    assert.equal(r2.snapshot.world.objects['bell.01'].totalRingCount, 4);
    assert.equal(r2.snapshot.world.relations.seatedAt['bell.01'], 'seat.06');
    assert.deepEqual(discoveredIds(e), [], '旧额外钟响发生在钟入席之前，不得跨轮拼成 H2');
  }
  // C 路线首响（3 响、5 名自主者）后，下一轮通用钟骨架：只保留 C，不得新增 H2
  {
    const e = new RuleEngine();
    run(e, { kind: 'ring', rules: comboCRules() }, 'C 首响');
    assert.deepEqual(discoveredIds(e), ['C']);
    const r2 = run(e, { kind: 'ring', rules: genericBellSkeleton() }, 'C 后通用钟骨架');
    assert.equal(r2.snapshot.world.objects['bell.01'].roundRingCount, 1);
    assert.equal(r2.snapshot.world.objects['bell.01'].totalRingCount, 4);
    assert.deepEqual(discoveredIds(e), ['C'], 'C 的额外钟响发生在钟成为宾客之前，不得拼成 H2');
  }
});

test('C 跨轮反例：上一轮三轮钟响 + 下一轮直接赋自主者不算 C；同轮无关的直接赋自主者也不算 C', () => {
  // 第 1 轮三轮钟响但无自主者；第 2 轮只写“已入席宾客成为自主者”（本轮仅 1 响）
  {
    const e = new RuleEngine();
    run(e, { kind: 'ring', rules: selfRingOnlyRules(3) }, '三轮无自主者');
    assert.deepEqual(discoveredIds(e), []);
    const direct = playerRule(
      'X.c.direct',
      '已入席宾客 成为 自主者。',
      { kind: 'type', identity: 'Guest', seated: 'seated' },
      action('Become', { identity: 'Autonomous', polarity: 'add' }),
    );
    const r2 = run(e, { kind: 'ring', rules: slotRules(baselineRaiseRule('X.c.base'), direct) }, '下一轮直接赋自主者');
    assert.equal(formatCompletion(r2.snapshot.goal), '5/6');
    assert.equal(r2.snapshot.world.objects['bell.01'].roundRingCount, 1, '本轮没有任何三轮循环');
    assert.equal(Object.values(r2.snapshot.world.objects).filter((o) => o.identities.includes('Autonomous')).length, 5);
    assert.deepEqual(discoveredIds(e), [], '上一轮三轮与下一轮自主者没有因果/同轮关系，不得拼成 C');
  }
  // 同一轮里：直接赋自主者在第一次钟响就生效，随后另有规则把钟响到三次——不是自主觉醒
  {
    const e = new RuleEngine();
    const direct = playerRule(
      'X.c.same',
      '已入席宾客 成为 自主者。',
      { kind: 'type', identity: 'Guest', seated: 'seated' },
      action('Become', { identity: 'Autonomous', polarity: 'add' }),
    );
    const rules = [selfRingOnlyRules(3)[0], selfRingOnlyRules(3)[1], direct];
    assertDraftValid(e, rules);
    const out = run(e, { kind: 'ring', rules }, '同轮直接赋自主者+三响');
    assert.equal(formatCompletion(out.snapshot.goal), '5/6');
    assert.equal(out.snapshot.world.objects['bell.01'].roundRingCount, 3);
    assert.equal(Object.values(out.snapshot.world.objects).filter((o) => o.identities.includes('Autonomous')).length, 5);
    assert.deepEqual(discoveredIds(e), [], '自主者在第一响就被直接赋予，与之后凑满三响无因果，不得记 C');
  }
});

test('B 跨轮反例：上一轮无反应的空席注视 + 下一轮纯规则让操作者入席，不得拼成 B；同一次注视已入席仍正常记 B', () => {
  const e = new RuleEngine();
  run(e, { kind: 'ring', rules: slotRules(baselineRaiseRule('B.x.base')) }, '基线首响');
  run(e, { kind: 'focus', targetId: 'seat.06' }, '无反应注视');
  assert.deepEqual(discoveredIds(e), []);
  assert.equal(e.getCurrent().world.objects['operator.player'].identities.includes('Guest'), false);
  const rules = [
    baselineRaiseRule('B.x.base'),
    playerRule('B.x.guest', '操作者 成为 宾客。', { kind: 'type', type: 'Operator' }, action('Become', { identity: 'Guest' })),
    playerRule(
      'B.x.seat',
      '若操作者具有宾客身份且尚未入席，操作者 入席 第六席。',
      { kind: 'type', type: 'Operator', identity: 'Guest', seated: 'unseated' },
      action('SeatAt', { target: constRef('seat.06') }),
    ),
  ];
  assertDraftValid(e, rules);
  const out = run(e, { kind: 'ring', rules }, '之后纯规则入席');
  assert.equal(out.snapshot.world.relations.seatedAt['operator.player'], 'seat.06');
  assert.equal(out.snapshot.world.objects['operator.player'].identities.includes('Guest'), true);
  assert.deepEqual(discoveredIds(e), [], '注视发生在上一轮且无任何规则响应，本轮入席与注视无因果，不得记 B');
});

test('H1 安全结局边界反例：主线残留“倒影映照操作者”后，自由实验只跑通用倒影骨架不得记 H1；主动先映出再入席仍可记 H1', () => {
  // 主线安全结局后继续实验：残留 reflection.06.reflects = operator.player，只跑通用倒影骨架（没有任何 Display）
  {
    const fl = runFinalLie();
    const e = fl.engine;
    assert.equal(e.getCurrent().world.relations.reflects['reflection.06'], 'operator.player');
    assert.deepEqual(discoveredIds(e), []);
    const generic = genericReflectionSkeleton();
    const r1 = run(e, { kind: 'ring', rules: generic }, '自由实验 通用倒影首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.objects['reflection.06'].identities.includes('Guest'), true);
    assert.equal(r1.snapshot.world.relations.seatedAt['reflection.06'], 'seat.06');
    assert.deepEqual(discoveredIds(e), [], '倒影映照操作者是主线残留，本轮没有主动让它映出操作者，不得记 H1');
    const r2 = run(e, { kind: 'ring', rules: generic }, '自由实验 通用倒影再响');
    assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
    assert.deepEqual(discoveredIds(e), [], '6/6 的通用倒影骨架仍不得因主线残留而记 H1');
    assert.equal(deriveDiscoveries(e).safeEscapeAchieved, true);
    assert.equal(deriveDiscoveries(e).safeEscapeCurrent, false);
  }
  // 主动分轮构造仍保留：第 1 轮只让空席倒影显示操作者（5/6、0 发现），第 2 轮用倒影骨架入席/归属 → 记 H1
  {
    const e = new RuleEngine();
    const displayOnly = h1Ring1Rules().slice(0, 2);
    const r1 = run(e, { kind: 'ring', rules: displayOnly }, '只映出操作者');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.relations.reflects['reflection.06'], 'operator.player');
    assert.deepEqual(discoveredIds(e), [], '只映出还没入席，不记 H1');
    const r2 = run(e, { kind: 'ring', rules: genericReflectionSkeleton() }, '下一轮倒影入席补归属');
    assert.equal(formatCompletion(r2.snapshot.goal), '5/6');
    assert.deepEqual(discoveredIds(e), ['H1'], '上一轮主动映出操作者、本轮入席，保留等价解法');
  }
});

test('已取得发现跨轮保留与换序等价解：H1/H2/H3 首响发现后换槽补归属仍保留；H2 的 RoundStarted / RaiseSucceeded 自鸣同样记 H2', () => {
  // H1：首响发现，二响、三响换槽后仍保留发现与“当前可见”
  {
    const e = new RuleEngine();
    run(e, { kind: 'ring', rules: h1Ring1Rules() }, 'H1 首响');
    assert.deepEqual(discoveredIds(e), ['H1']);
    run(e, { kind: 'ring', rules: h1CompleteRules() }, 'H1 二响');
    let d = deriveDiscoveries(e);
    assert.deepEqual(discoveredIds(e), ['H1']);
    assert.equal(d.entries.find((x) => x.id === 'H1')?.activeInCurrent, true);
    run(e, { kind: 'ring', rules: h1CompleteRules() }, 'H1 三响');
    d = deriveDiscoveries(e);
    assert.equal(formatCompletion(e.getCurrent().goal), '6/6');
    assert.deepEqual(discoveredIds(e), ['H1']);
    assert.equal(d.entries.find((x) => x.id === 'H2')?.discovered, false);
  }
  // H2：首响发现，二响换掉自鸣规则（本轮仅 1 响）后发现仍保留
  {
    const e = new RuleEngine();
    run(e, { kind: 'ring', rules: h2Ring1Rules() }, 'H2 首响');
    assert.deepEqual(discoveredIds(e), ['H2']);
    const r2 = run(e, { kind: 'ring', rules: h2CompleteRules() }, 'H2 二响');
    assert.equal(r2.snapshot.world.objects['bell.01'].roundRingCount, 1, '二响已换掉自鸣规则，本轮只响 1 次');
    assert.deepEqual(discoveredIds(e), ['H2'], '首响已取得的 H2 发现不得因换槽而丢失');
    assert.equal(deriveDiscoveries(e).entries.find((x) => x.id === 'H2')?.activeInCurrent, true);
    run(e, { kind: 'ring', rules: h2CompleteRules() }, 'H2 三响');
    assert.equal(formatCompletion(e.getCurrent().goal), '6/6');
    assert.deepEqual(discoveredIds(e), ['H2']);
  }
  // H3：首响发现，二响、三响仍保留
  {
    const e = new RuleEngine();
    run(e, { kind: 'ring', rules: h3Ring1Rules() }, 'H3 首响');
    assert.deepEqual(discoveredIds(e), ['H3']);
    run(e, { kind: 'ring', rules: h3CompleteRules() }, 'H3 二响');
    assert.deepEqual(discoveredIds(e), ['H3']);
    run(e, { kind: 'ring', rules: h3CompleteRules() }, 'H3 三响');
    assert.equal(formatCompletion(e.getCurrent().goal), '6/6');
    assert.deepEqual(discoveredIds(e), ['H3']);
  }
  // H2 换序等价解 1：RoundStarted 时让钟自己响（发生在钟成为宾客之前，但仍在同一轮/同一次输入内）
  {
    const seat = bindVar('seat', 'Seat');
    const base = baselineRaiseRule('eq.rs.base');
    const become = playerRule('eq.rs.become', '钟成为宾客', { kind: 'type', type: 'Bell' }, action('Become', { identity: 'Guest' }));
    const seatRule = playerRule(
      'eq.rs.seat',
      '钟入席空席',
      { kind: 'type', type: 'Bell', identity: 'Guest', seated: 'unseated' },
      action('SeatAt', { target: seat }),
      { conditions: [relationCond('CorrespondsTo', seat, bindVar('cup', 'Cup')), existenceCond(occupantOf(seat), false)] },
    );
    const roundRing = playerRule('eq.rs.ring', '每当回合开始，钟响起', { kind: 'type', type: 'Bell' }, action('Ring'), { trigger: { event: 'RoundStarted' } });
    const owner = ownerBySeatOccupantRule('eq.rs.owner');
    const e = new RuleEngine();
    const r1 = run(e, { kind: 'ring', rules: [base, become, seatRule, roundRing] }, 'RoundStarted 自鸣 首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.objects['bell.01'].roundRingCount, 2);
    assert.deepEqual(discoveredIds(e), ['H2']);
    run(e, { kind: 'ring', rules: [base, become, seatRule, owner] }, 'RoundStarted 自鸣 二响');
    assert.deepEqual(discoveredIds(e), ['H2']);
    const r3 = run(e, { kind: 'ring', rules: [base, become, seatRule, owner] }, 'RoundStarted 自鸣 三响');
    assert.equal(formatCompletion(r3.snapshot.goal), '6/6');
    assert.deepEqual(discoveredIds(e), ['H2']);
  }
  // H2 换序等价解 2：RaiseSucceeded 触发钟响 + 例外 ≥2（一轮内响到 6 次后收敛）
  {
    const seat = bindVar('seat', 'Seat');
    const base = baselineRaiseRule('eq.raise.base');
    const become = playerRule('eq.raise.become', '钟成为宾客', { kind: 'type', type: 'Bell' }, action('Become', { identity: 'Guest' }));
    const seatRule = playerRule(
      'eq.raise.seat',
      '钟入席空席',
      { kind: 'type', type: 'Bell', identity: 'Guest', seated: 'unseated' },
      action('SeatAt', { target: seat }),
      { conditions: [relationCond('CorrespondsTo', seat, bindVar('cup', 'Cup')), existenceCond(occupantOf(seat), false)] },
    );
    const raiseRing = playerRule(
      'eq.raise.ring',
      '每当举杯成功，钟响起；例外：钟.本轮响起次数 ≥ 2。',
      { kind: 'type', type: 'Bell' },
      action('Ring'),
      { trigger: { event: 'RaiseSucceeded' }, exception: propertyCond(self, 'roundRingCount', '≥', 2) },
    );
    const e = new RuleEngine();
    const r1 = run(e, { kind: 'ring', rules: [base, become, seatRule, raiseRing] }, 'RaiseSucceeded 自鸣 首响');
    assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
    assert.equal(r1.snapshot.world.objects['bell.01'].roundRingCount, 6);
    assert.deepEqual(discoveredIds(e), ['H2']);
  }
});

/* ===================== 渐进线索与不泄露配方 ===================== */

test('渐进线索：开场只下发轻提示，未解锁的标题/再说/看到了/意味着均为 null；相关尝试后解锁第 2 层，再开一轮或已有发现后解锁第 3 层', () => {
  // S0：公开状态里不能出现任何隐藏文本（标题、hint2/hint3、observed/meaning）
  const fresh = new RuleEngine();
  const d0 = deriveDiscoveries(fresh);
  const json0 = JSON.stringify(d0);
  for (const spec of DISCOVERY_SPECS) {
    assert.equal(json0.includes(spec.title), false, `S0 不应下发标题：${spec.id}`);
    assert.equal(json0.includes(spec.observed), false, `S0 不应下发 observed：${spec.id}`);
    assert.equal(json0.includes(spec.meaning), false, `S0 不应下发 meaning：${spec.id}`);
    assert.equal(json0.includes(spec.hint2), false, `S0 不应下发 hint2：${spec.id}`);
    assert.equal(json0.includes(spec.hint3), false, `S0 不应下发 hint3：${spec.id}`);
  }
  for (const entry of d0.entries) {
    assert.equal(entry.discovered, false);
    assert.equal(entry.title, null);
    assert.equal(entry.categoryLabel, null);
    assert.equal(entry.observed, null);
    assert.equal(entry.meaning, null);
    assert.equal(entry.hint2, null);
    assert.equal(entry.hint3, null);
    assert.equal(entry.hintsUnlocked, 1);
    assert.ok(entry.hint1.length > 0);
  }

  // 先跑一次基线：没有碰过任何路线相关机制 → 仍然只解锁 1 层
  const e = new RuleEngine();
  run(e, { kind: 'ring', rules: slotRules(baselineRaiseRule('hint.base')) }, '基线首响');
  const afterBase = deriveDiscoveries(e);
  assert.equal(afterBase.discoveredCount, 0);
  assert.equal(afterBase.entries.every((x) => x.hintsUnlocked === 1), true, '只敲基线钟不凭空解锁线索');
  assert.equal(JSON.stringify(afterBase).includes(DISCOVERY_SPECS.find((s) => s.id === 'H3')!.hint2), false);

  // 做一次“通用工牌骨架”首响（没有亮名 → 不是 H3，但确实碰了工牌相关机制）：H3 解锁第 2 层，尚无第 3 层
  const e2 = new RuleEngine();
  const generic = genericBadgeSkeleton();
  run(e2, { kind: 'ring', rules: generic }, '通用工牌 首响');
  let d = deriveDiscoveries(e2);
  let h3 = d.entries.find((x) => x.id === 'H3')!;
  assert.equal(h3.discovered, false);
  assert.equal(h3.hintsUnlocked, 2);
  assert.equal(h3.hint2, DISCOVERY_SPECS.find((s) => s.id === 'H3')!.hint2);
  assert.equal(h3.hint3, null);
  assert.equal(h3.title, null);
  // 其他没碰过的路线仍只有轻提示；同样碰到“工牌”机制的 X1/W 也只解锁第 2 层
  assert.equal(d.entries.find((x) => x.id === 'H1')!.hintsUnlocked, 1);
  assert.equal(d.entries.find((x) => x.id === 'W')!.hintsUnlocked, 2);
  assert.equal(d.entries.find((x) => x.id === 'W')!.hint3, null);

  // 再开一轮（第 2 轮）→ 探索层级提升，H3 解锁第 3 层，但路线仍未发现
  run(e2, { kind: 'ring', rules: generic }, '通用工牌 再响');
  d = deriveDiscoveries(e2);
  h3 = d.entries.find((x) => x.id === 'H3')!;
  assert.equal(h3.discovered, false);
  assert.equal(h3.hintsUnlocked, 3);
  assert.equal(h3.hint3, DISCOVERY_SPECS.find((s) => s.id === 'H3')!.hint3);
  assert.equal(h3.observed, null);
  assert.equal(d.discoveredCount, 0);

  // 回溯到首响快照：第 3 层按分支历史回退，只剩第 2 层
  e2.backtrack(e2.getCurrent().parentId!);
  d = deriveDiscoveries(e2);
  assert.equal(d.entries.find((x) => x.id === 'H3')!.hintsUnlocked, 2);
  assert.equal(d.entries.find((x) => x.id === 'H3')!.hint3, null);

  // 重置（新引擎）后回到只给轻提示
  const reset = new RuleEngine();
  const dr = deriveDiscoveries(reset);
  assert.equal(dr.entries.every((x) => x.hintsUnlocked === 1 && x.hint2 === null && x.hint3 === null), true);
});

/* ========================= 预演、分支、重置与结局边界 ========================= */

test('预演不产生发现、不解锁线索、不改时间线/快照/证据', () => {
  const e = new RuleEngine();
  const rules = h1Ring1Rules();
  const before = deriveDiscoveries(e);
  const timelineBefore = e.timeline.size;
  const currentBefore = e.currentId;
  const preview = e.preview({ kind: 'ring', rules });
  assert.equal(preview.ok, true);
  if (!preview.ok) return;
  assert.equal(preview.core.goal.completion, 5);
  assert.equal(preview.core.world.relations.reflects['reflection.06'], 'operator.player');
  assert.deepEqual(deriveDiscoveries(e), before, '预演前后发现与线索投影完全一致');
  assert.equal(e.timeline.size, timelineBefore);
  assert.equal(e.currentId, currentBefore);
  assert.equal(e.getEvidence(), null);

  // 已推进 H1 首响后再预演旧通用骨架/其他路线，不写发现、不解锁线索、不推进快照
  const e2 = new RuleEngine();
  const h1 = h1Ring1Rules();
  run(e2, { kind: 'ring', rules: h1 }, 'H1 首响');
  const afterH1 = deriveDiscoveries(e2);
  assert.deepEqual(discoveredIds(e2), ['H1']);
  assert.equal(afterH1.entries.every((x) => x.hintsUnlocked >= 1), true);
  const previewGeneric = e2.preview({ kind: 'ring', rules: genericBadgeSkeleton() });
  assert.equal(previewGeneric.ok, true);
  assert.deepEqual(deriveDiscoveries(e2), afterH1, '预演别的路线不会把状态写进手记/线索');
  assert.equal(e2.timeline.size, 2);
  assert.equal(e2.getCurrent().goal.completion, 5);
});

test('分支隔离与回溯：发现与线索随 parent 链重算，回溯撤销未来发现，分叉不继承其他分支，旧分支可重放', () => {
  const e = new RuleEngine();
  const h1Ring1 = h1Ring1Rules();
  const h1Complete = h1CompleteRules();
  const a = comboARules();
  const s0 = e.getCurrent().snapshotId;
  const h1First = run(e, { kind: 'ring', rules: h1Ring1 }, 'H1 首响').snapshot;
  const h1Second = run(e, { kind: 'ring', rules: h1Complete }, 'H1 二响').snapshot;
  const h1Third = run(e, { kind: 'ring', rules: h1Complete }, 'H1 三响').snapshot;
  assert.deepEqual(discoveredIds(e), ['H1']);
  assert.equal(deriveDiscoveries(e).currentSix, true);

  // 回溯到 H1 首响：6/6 撤销（currentSix=false），H1 发现与第 3 层线索仍沿当前分支保留
  assert.equal(e.backtrack(h1First.snapshotId).ok, true);
  let d = deriveDiscoveries(e);
  assert.deepEqual(discoveredIds(e), ['H1']);
  assert.equal(d.currentSix, false);
  assert.equal(d.entries.find((x) => x.id === 'H1')?.firstSnapshotId, h1First.snapshotId);
  assert.equal(e.replayTo(h1Third.snapshotId).match, true);
  assert.equal(e.replayTo(h1Second.snapshotId).match, true);

  // 回溯到 S0：发现与线索回到开场状态
  assert.equal(e.backtrack(s0).ok, true);
  assert.deepEqual(discoveredIds(e), []);
  assert.equal(deriveDiscoveries(e).currentSix, false);
  assert.equal(deriveDiscoveries(e).entries.every((x) => x.hintsUnlocked === 1), true);

  // 从 S0 分叉走 A 路线：新分支只发现 A，不继承 H1
  const aFirst = run(e, { kind: 'ring', rules: a }, 'A 首响').snapshot;
  const aSix = run(e, { kind: 'ring', rules: a }, 'A 再响').snapshot;
  assert.notEqual(aFirst.branchId, h1First.branchId);
  assert.deepEqual(discoveredIds(e), ['A']);
  d = deriveDiscoveries(e);
  assert.equal(d.currentSix, true);
  assert.equal(d.safeEscapeAchieved, false);
  assert.equal(e.replayTo(aSix.snapshotId).match, true);
  assert.equal(e.replayTo(h1Third.snapshotId).match, true);

  // 回到 H1 分支末快照：只有 H1，没有 A
  assert.equal(e.backtrack(h1Third.snapshotId).ok, true);
  assert.deepEqual(discoveredIds(e), ['H1']);
  assert.equal(deriveDiscoveries(e).currentSix, true);
  assert.equal(e.timeline.has(aSix.snapshotId), true, '旧分支快照仍保留在时间线');
  assert.equal(e.timeline.has(h1Third.snapshotId), true);

  // 回溯到 H1 二响：5/6、非安全、H1 发现保留
  assert.equal(e.backtrack(h1Second.snapshotId).ok, true);
  d = deriveDiscoveries(e);
  assert.equal(d.currentSix, false);
  assert.deepEqual(discoveredIds(e), ['H1']);
});

test('结局边界：既有安全结局条件未变；主线安全结局 0 发现；安全结局后继续实验走 W 时 safeCurrent=false / safeAchieved=true 且只增 W', () => {
  const fl = runFinalLie();
  const e = fl.engine;
  let d = deriveDiscoveries(e);
  assert.equal(d.safeEscapeCurrent, true);
  assert.equal(d.safeEscapeAchieved, true);
  assert.equal(d.currentSix, true);
  assert.equal(d.discoveredCount, 0, '主线安全结局不应自动出现任何路线发现');
  assert.equal(evaluateEndingFacts(fl.ruling.snapshot).isEnding, true);

  // 从安全结局快照继续实验（新轮）走 W：二响后 6/6，只增 W；本分支曾达成安全结局但当前不是
  const w = wallBreakerRules();
  const w1 = run(e, { kind: 'ring', rules: w, activateGray: ['gray.L', 'gray.N'] }, '结局后 W 首响');
  assert.equal(formatCompletion(w1.snapshot.goal), '5/6');
  assert.deepEqual(discoveredIds(e), []);
  const w2 = run(e, { kind: 'ring', rules: w, activateGray: ['gray.L', 'gray.N'] }, '结局后 W 二响');
  assert.equal(formatCompletion(w2.snapshot.goal), '6/6');
  d = deriveDiscoveries(e);
  assert.deepEqual(discoveredIds(e), ['W']);
  assert.equal(d.currentSix, true);
  assert.equal(d.safeEscapeCurrent, false, '当前 W 的 6/6 不是安全脱身');
  assert.equal(d.safeEscapeAchieved, true, '本分支曾经达成安全结局的记录仍保留');
  assert.equal(evaluateEndingFacts(w2.snapshot).isEnding, false);
  const ch = deriveChapterState(e);
  assert.equal(ch.stageId, 'free');
  assert.equal(ch.storyEnding, false);
  assert.equal(ch.endingAchieved, true);

  // 回溯回结局快照：safeCurrent 恢复，W 发现随分支消失
  assert.equal(e.backtrack(fl.ruling.snapshot.snapshotId).ok, true);
  d = deriveDiscoveries(e);
  assert.equal(d.safeEscapeCurrent, true);
  assert.equal(d.safeEscapeAchieved, true);
  assert.deepEqual(discoveredIds(e), []);
});

/* ==================== 真实 HTTP 沙盒可操作与状态同步 ==================== */

test('编辑器 HTTP 集成：/api/state 开场不泄露隐藏文案；/api/preview 不写发现/线索；/api/run 三响 H1 发现与 6/6 分离；/api/backtrack 分支隔离', async () => {
  const port = 44600 + Math.floor(Math.random() * 1500);
  const child: ChildProcess = spawn(process.execPath, ['editor/server.ts', '--port', String(port)], { cwd: ROOT, stdio: 'ignore' });
  const base = `http://127.0.0.1:${port}`;
  const post = async (path: string, body: unknown) => {
    const r = await fetch(`${base}${path}`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
    return r.json();
  };
  try {
    let up = false;
    for (let i = 0; i < 60 && !up; i += 1) {
      try { up = (await fetch(`${base}/api/health`)).ok; } catch { await new Promise((r) => setTimeout(r, 100)); }
    }
    assert.equal(up, true, '编辑器服务应能启动');

    const page = await (await fetch(`${base}/`)).text();
    assert.match(page, /app\.js/);
    const appJs = await (await fetch(`${base}/app.js`)).text();
    assert.match(appJs, /renderDiscoveryLog/);
    assert.match(appJs, /play-discovery/);
    assert.match(appJs, /state\?\.discoveries/);

    // S0 状态：十条路线全未发现且公开 JSON 不含任何隐藏文案/配方提示
    const s0Raw = await (await fetch(`${base}/api/state`)).text();
    const s0 = JSON.parse(s0Raw).state;
    assert.equal(s0.discoveries.total, 10);
    assert.equal(s0.discoveries.discoveredCount, 0);
    assert.equal(s0.discoveries.currentSix, false);
    assert.equal(s0.discoveries.safeEscapeAchieved, false);
    assert.equal(s0.discoveries.entries.length, 10);
    for (const spec of DISCOVERY_SPECS) {
      assert.equal(s0Raw.includes(spec.title), false, `S0 API 不应包含标题 ${spec.id}`);
      assert.equal(s0Raw.includes(spec.observed), false, `S0 API 不应包含 observed ${spec.id}`);
      assert.equal(s0Raw.includes(spec.meaning), false, `S0 API 不应包含 meaning ${spec.id}`);
      assert.equal(s0Raw.includes(spec.hint2), false, `S0 API 不应包含 hint2 ${spec.id}`);
      assert.equal(s0Raw.includes(spec.hint3), false, `S0 API 不应包含 hint3 ${spec.id}`);
    }
    for (const entry of s0.discoveries.entries) {
      assert.equal(entry.discovered, false);
      assert.equal(entry.hint2, null);
      assert.equal(entry.hint3, null);
      assert.equal(entry.observed, null);
      assert.equal(entry.title, null);
      assert.equal(entry.hintsUnlocked, 1);
    }

    // 预演：H1 首响可达 5/6，但服务端状态、时间线、发现与线索完全不变
    const h1Ring1 = h1Ring1Rules();
    const h1Complete = h1CompleteRules();
    const pv = await post('/api/preview', { kind: 'ring', rules: h1Ring1 });
    assert.equal(pv.ok, true);
    assert.equal(pv.core.goal.completion, 5);
    const afterPv = await (await fetch(`${base}/api/state`)).json();
    assert.equal(afterPv.state.current.snapshotId, 'snap.0000');
    assert.equal(afterPv.state.timeline.length, 1);
    assert.equal(afterPv.state.discoveries.discoveredCount, 0);
    assert.equal(JSON.stringify(afterPv.state.discoveries), JSON.stringify(s0.discoveries));

    // 真实提交三响 H1：首响即发现 H1 但仍 5/6；二响补归属仍 5/6；三响才 6/6；安全脱身始终未达成
    const run1 = await post('/api/run', { kind: 'ring', rules: h1Ring1 });
    assert.equal(run1.ok, true);
    assert.equal(run1.state.discoveries.discoveredCount, 1);
    assert.equal(run1.state.discoveries.entries.find((x: { id: string }) => x.id === 'H1').discovered, true);
    assert.equal(run1.state.discoveries.currentSix, false);
    assert.equal(run1.state.discoveries.safeEscapeAchieved, false);
    assert.equal(run1.state.current.world.relations.reflects['reflection.06'], 'operator.player');

    const run2 = await post('/api/run', { kind: 'ring', rules: h1Complete });
    assert.equal(run2.state.current.goal.completion, 5);
    assert.equal(run2.state.current.world.relations.belongs['cup.06'], 'reflection.06');
    assert.equal(run2.state.discoveries.currentSix, false);
    assert.equal(run2.state.discoveries.discoveredCount, 1);

    const run3 = await post('/api/run', { kind: 'ring', rules: h1Complete });
    assert.equal(run3.state.discoveries.currentSix, true);
    assert.equal(run3.state.discoveries.discoveredCount, 1);
    assert.equal(run3.state.discoveries.safeEscapeAchieved, false);

    // 回溯 snap.0000 后走 A 路线：新分支只发现 A
    assert.equal((await post('/api/backtrack', { snapshotId: 'snap.0000' })).ok, true);
    const runA1 = await post('/api/run', { kind: 'ring', rules: comboARules() });
    assert.equal(runA1.ok, true);
    assert.deepEqual(
      runA1.state.discoveries.entries.filter((x: { discovered: boolean }) => x.discovered).map((x: { id: string }) => x.id),
      ['A'],
    );
    const runA2 = await post('/api/run', { kind: 'ring', rules: comboARules() });
    assert.equal(runA2.state.discoveries.currentSix, true);
    assert.equal(runA2.state.discoveries.discoveredCount, 1);

    // 回到 H1 分支末快照 snap.0003：只有 H1，且 6/6 在；A 不串线
    assert.equal((await post('/api/backtrack', { snapshotId: 'snap.0003' })).ok, true);
    const backH1 = await (await fetch(`${base}/api/state`)).json();
    assert.deepEqual(
      backH1.state.discoveries.entries.filter((x: { discovered: boolean }) => x.discovered).map((x: { id: string }) => x.id),
      ['H1'],
    );
    assert.equal(backH1.state.discoveries.currentSix, true);
    assert.equal(backH1.state.discoveries.safeEscapeAchieved, false);
    assert.ok(backH1.state.timeline.some((s: { snapshotId: string }) => s.snapshotId === 'snap.0005'));
    assert.ok(backH1.state.timeline.some((s: { snapshotId: string }) => s.snapshotId === 'snap.0003'));

    // 重置回到 0 发现、只给轻提示
    const reset = await post('/api/reset', {});
    assert.equal(reset.state.discoveries.discoveredCount, 0);
    assert.equal(reset.state.discoveries.currentSix, false);
    assert.equal(reset.state.discoveries.entries.every((x: { hintsUnlocked: number; hint2: null; hint3: null }) => x.hintsUnlocked === 1 && x.hint2 === null && x.hint3 === null), true);
  } finally {
    child.kill('SIGTERM');
  }
});

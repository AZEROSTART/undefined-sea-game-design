import test from 'node:test';
import assert from 'node:assert/strict';
import { spawn, type ChildProcess } from 'node:child_process';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import {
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

/* ---------------------- 三条隐藏解法（四槽、可复用现有词表） ---------------------- */

/** H1 倒影赴宴：倒影 → 对应杯 → 对应席，全部由关系表达式取值，不写死对象 ID。 */
function hiddenReflectionRules(): (RuleDef | null)[] {
  const seatOfReflection = corresponding(corresponding(self, 'Cup'), 'Seat');
  const r1 = playerRule(
    'H1.R1',
    '若席位没有入席者，与该席位对应的倒影 成为 宾客。',
    { kind: 'type', type: 'Reflection' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [existenceCond(occupantOf(seatOfReflection), false)] },
  );
  const r2 = playerRule(
    'H1.R2',
    '若具有宾客身份的倒影尚未入席，该倒影 入席 与自己对应的席位。',
    { kind: 'type', type: 'Reflection', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: seatOfReflection }),
  );
  return [r1, r2, ownerBySeatOccupantRule('H1.R3'), baselineRaiseRule('H1.R4')];
}

/** H2 钟赴宴：钟成为宾客；用“对应（席-杯）+ 空席”绑定变量找到空位，不写死对象 ID。 */
function hiddenBellRules(): (RuleDef | null)[] {
  const seat = bindVar('seat', 'Seat');
  const r1 = playerRule(
    'H2.R1',
    '钟 成为 宾客。',
    { kind: 'type', type: 'Bell' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
  );
  const r2 = playerRule(
    'H2.R2',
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
  return [r1, r2, ownerBySeatOccupantRule('H2.R3'), baselineRaiseRule('H2.R4')];
}

/** H3 空牌赴宴：用“无主”属性筛出那张没有主人的空白工牌，再入席第六席。 */
function hiddenOwnerlessBadgeRules(): (RuleDef | null)[] {
  const r1 = playerRule(
    'H3.R1',
    '若无主工牌，该工牌 成为 宾客。',
    { kind: 'type', type: 'Badge' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  const r2 = playerRule(
    'H3.R2',
    '若具有宾客身份的无主工牌尚未入席，该工牌 入席 第六席。',
    { kind: 'type', type: 'Badge', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: constRef('seat.06') }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  return [r1, r2, ownerBySeatOccupantRule('H3.R3'), baselineRaiseRule('H3.R4')];
}

/* ------------------------------ 两条异常路线 ------------------------------ */

/** X1 顶名：属于失踪守界员的工牌显示操作者名（5/6，不产生 6/6）。 */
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

/** X2 被宣布不存在：已入席的失踪守界员成为不存在者（需实验解锁；不开灰规 L/N 时仍占席，0/6）。 */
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

/** W 破壁：无主工牌成为宾客并入席 → 成为不存在者 → 灰规 L 签发合法离席；6/6 但不是安全脱身。 */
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
    '若已入席的无主工牌具有宾客身份，该工牌 成为 不存在者。',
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
    const d = deriveDiscoveries(e);
    assert.equal(d.safeEscapeAchieved, false, 'B 的危险 6/6 不是安全脱身');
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
    const raiseEvents = c2.trace.filter((st) => st.event?.type === 'RaiseSucceeded').length;
    const bellEvents = c2.trace.filter((st) => st.event?.type === 'BellRung').length;
    assert.equal(raiseEvents, 20, 'R4 首批 + R1 三批 = 20 次举杯事件');
    assert.equal(bellEvents, 3, '每轮重新计数，静默开轮仍连锁 3 响');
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

/* ============================ 六条新路线实测 ============================ */

test('H1 倒影赴宴：首响 5/6 已发现、再响 6/6（非安全脱身），全部规则通过白名单校验', () => {
  const e = new RuleEngine();
  const rules = hiddenReflectionRules();
  assertDraftValid(e, rules);
  const r1 = run(e, { kind: 'ring', rules }, 'H1 首响');
  assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
  assert.ok(r1.snapshot.world.objects['reflection.06'].identities.includes('Guest'));
  assert.equal(r1.snapshot.world.relations.seatedAt['reflection.06'], 'seat.06');
  assert.equal(r1.snapshot.world.relations.belongs['cup.06'], 'reflection.06');
  assert.equal(r1.snapshot.goal.seatStatus['seat.06'].reason, 'NoRaiseRecord');
  let d = deriveDiscoveries(e);
  assert.deepEqual(discoveredIds(e), ['H1']);
  assert.equal(d.currentSix, false, '发现 H1 不等于到达 6/6');
  assert.equal(d.safeEscapeCurrent, false);
  const r2 = run(e, { kind: 'ring', rules }, 'H1 再响');
  assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
  assert.equal(r2.snapshot.world.roundStats.raiseRecords.some((r) => r.guestId === 'reflection.06' && r.cupId === 'cup.06'), true);
  d = deriveDiscoveries(e);
  assert.equal(d.currentSix, true);
  assert.equal(d.safeEscapeCurrent, false);
  assert.equal(d.safeEscapeAchieved, false);
  assert.equal(deriveChapterState(e).storyEnding, false);
});

test('H2 钟赴宴：钟成为宾客并用空席绑定入席，首响 5/6 → 再响 6/6', () => {
  const e = new RuleEngine();
  const rules = hiddenBellRules();
  assertDraftValid(e, rules);
  const r1 = run(e, { kind: 'ring', rules }, 'H2 首响');
  assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
  assert.ok(r1.snapshot.world.objects['bell.01'].identities.includes('Guest'));
  assert.equal(r1.snapshot.world.relations.seatedAt['bell.01'], 'seat.06');
  assert.equal(r1.snapshot.world.relations.belongs['cup.06'], 'bell.01');
  assert.deepEqual(discoveredIds(e), ['H2']);
  assert.equal(deriveDiscoveries(e).currentSix, false);
  const r2 = run(e, { kind: 'ring', rules }, 'H2 再响');
  assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
  assert.equal(r2.snapshot.world.roundStats.raiseRecords.some((r) => r.guestId === 'bell.01' && r.cupId === 'cup.06'), true);
  assert.equal(deriveDiscoveries(e).currentSix, true);
  assert.equal(deriveDiscoveries(e).safeEscapeAchieved, false);
});

test('H3 空牌赴宴：无主工牌成为宾客入席，首响 5/6 → 再响 6/6', () => {
  const e = new RuleEngine();
  const rules = hiddenOwnerlessBadgeRules();
  assertDraftValid(e, rules);
  const r1 = run(e, { kind: 'ring', rules }, 'H3 首响');
  assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
  assert.ok(r1.snapshot.world.objects['badge.06'].identities.includes('Guest'));
  assert.equal(r1.snapshot.world.relations.seatedAt['badge.06'], 'seat.06');
  assert.equal(r1.snapshot.world.relations.belongs['cup.06'], 'badge.06');
  assert.deepEqual(discoveredIds(e), ['H3']);
  assert.equal(deriveDiscoveries(e).currentSix, false);
  const r2 = run(e, { kind: 'ring', rules }, 'H3 再响');
  assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
  assert.equal(r2.snapshot.world.roundStats.raiseRecords.some((r) => r.guestId === 'badge.06' && r.cupId === 'cup.06'), true);
  assert.equal(deriveDiscoveries(e).currentSix, true);
  assert.equal(deriveDiscoveries(e).safeEscapeAchieved, false);
});

test('X1 顶名异常：失踪守界员的空白工牌亮起操作者名，仍是 5/6，与 6/6 / 安全脱身分开', () => {
  const e = new RuleEngine();
  const rules = badgeTopNameRules();
  assertDraftValid(e, rules);
  const out = run(e, { kind: 'ring', rules }, 'X1 顶名');
  assert.equal(formatCompletion(out.snapshot.goal), '5/6');
  const named = Object.values(out.snapshot.world.objects)
    .filter((o) => o.type === 'Badge' && o.name === 'OperatorName')
    .map((o) => o.id)
    .sort();
  assert.deepEqual(named, ['badge.01', 'badge.02', 'badge.03', 'badge.04', 'badge.05']);
  assert.equal(out.snapshot.world.objects['badge.06'].name, 'Blank');
  assert.deepEqual(discoveredIds(e), ['X1']);
  const d = deriveDiscoveries(e);
  assert.equal(d.currentSix, false);
  assert.equal(d.safeEscapeAchieved, false);
});

test('X2 被宣布不存在异常：守界员仍占席但资格无效 0/6；打开灰规 L/N 则被合法送走停在 5/6 且不触发 X2（失败对照）', () => {
  // 未开 L/N：仍占席
  {
    const e = new RuleEngine();
    const rules = seatedNonexistentRules();
    assert.deepEqual(validateDraft(rules, { world: e.getCurrent().world, unlocks: [] }).some((i) => i.code === 'PERMISSION_DENIED'), true, '未解锁时明确拒绝');
    assertDraftValid(e, rules, ['become:Nonexistent']);
    const out = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'] }, 'X2 首响');
    assert.equal(formatCompletion(out.snapshot.goal), '0/6');
    const seatedNonexistent = Object.values(out.snapshot.world.objects).filter((o) => o.identities.includes('Nonexistent'));
    assert.equal(seatedNonexistent.length, 5);
    for (const obj of seatedNonexistent) assert.ok(out.snapshot.world.relations.seatedAt[obj.id], `${obj.id} 仍占席`);
    assert.equal(out.snapshot.goal.seatStatus['seat.01'].reason, 'GuestNotEligible');
    assert.deepEqual(discoveredIds(e), ['X2']);
    const d = deriveDiscoveries(e);
    assert.equal(d.currentSix, false);
    assert.equal(d.safeEscapeAchieved, false);
  }
  // 打开 L/N：同一规则不再留下“仍占席的不存在者”，而是 5 份合法离席记录，5/6
  {
    const e = new RuleEngine();
    const rules = seatedNonexistentRules();
    const out = run(
      e,
      { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] },
      'X2+L 首响',
    );
    assert.equal(formatCompletion(out.snapshot.goal), '5/6');
    assert.equal(out.snapshot.world.roundStats.legalLeaves.length, 5);
    assert.equal(Object.values(out.snapshot.world.objects).some((o) => o.identities.includes('Nonexistent') && out.snapshot.world.relations.seatedAt[o.id]), false);
    assert.deepEqual(discoveredIds(e), [], '被灰规合法送走的对照分支不触发 X2 / W');
  }
});

test('W 破壁者路线：无主工牌入席→不存在→灰规 L 合法离席，6/6 但非安全脱身；再开一轮回到 5/6（发现保留在当前分支）', () => {
  const e = new RuleEngine();
  const rules = wallBreakerRules();
  assertDraftValid(e, rules, ['become:Nonexistent']);
  const r1 = run(e, { kind: 'ring', rules, grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'W 首响');
  assert.equal(formatCompletion(r1.snapshot.goal), '5/6');
  assert.ok(r1.snapshot.world.objects['badge.06'].identities.includes('Guest'));
  assert.equal(r1.snapshot.world.relations.seatedAt['badge.06'], undefined);
  assert.deepEqual(discoveredIds(e), [], '首响只登记为宾客，尚未触发 W / H3');

  const r2 = run(e, { kind: 'ring', rules, activateGray: ['gray.L', 'gray.N'] }, 'W 二响');
  assert.equal(formatCompletion(r2.snapshot.goal), '6/6');
  const seat6 = r2.snapshot.world.roundStats.legalLeaves.find((l) => l.seatId === 'seat.06');
  assert.ok(seat6);
  assert.equal(seat6.guestId, 'badge.06');
  assert.equal(seat6.issuerRuleId, 'gray.L');
  assert.equal(r2.snapshot.goal.seatStatus['seat.06'].via, 'LegalLeave');
  assert.equal(r2.snapshot.world.relations.seatedAt['badge.06'], undefined, '工牌离席后不在席上，因此不触发 H3');
  assert.deepEqual(discoveredIds(e), ['W']);
  let d = deriveDiscoveries(e);
  assert.equal(d.currentSix, true, 'W 到达 6/6');
  assert.equal(d.safeEscapeCurrent, false, 'W 不是安全脱身');
  assert.equal(d.safeEscapeAchieved, false);
  assert.equal(evaluateEndingFacts(r2.snapshot).isEnding, false);
  const ch = deriveChapterState(e);
  assert.equal(ch.sandboxComplete, true);
  assert.equal(ch.storyEnding, false);
  assert.equal(ch.endingAchieved, false);
  assert.equal(ch.dangerousCompletion, false);
  const wEntry = d.entries.find((x) => x.id === 'W');
  assert.equal(wEntry?.activeInCurrent, true);

  const r3 = run(e, { kind: 'ring', rules, activateGray: ['gray.L', 'gray.N'] }, 'W 三响');
  assert.equal(formatCompletion(r3.snapshot.goal), '5/6', '合法离席记录按轮清空，新轮回到 5/6');
  d = deriveDiscoveries(e);
  assert.equal(discoveredIds(e).includes('W'), true, '分支历史上曾发现 W');
  assert.equal(d.entries.find((x) => x.id === 'W')?.activeInCurrent, false, '当前快照已不见该后果');
  assert.equal(d.currentSix, false);
});

/* ====================== 不按配方或对象 ID 硬判 ====================== */

test('识别不依赖规则 ID/文案：替换全部规则 ID、标签与槽位排列后，同一可观察后果仍被识别', () => {
  const renamed = hiddenReflectionRules().map((r, i) => (r ? { ...r, id: `custom-${i}-x`, label: `自定义文案 ${i}` } : null));
  // 打乱槽位顺序（触发规则放槽 1，其余顺延），检验识别与槽位/配方文本无关
  const shuffled = [renamed[3], renamed[2], renamed[0], renamed[1]];
  const e = new RuleEngine();
  assertDraftValid(e, shuffled);
  const out = run(e, { kind: 'ring', rules: shuffled }, '重命名/换序 H1');
  assert.equal(formatCompletion(out.snapshot.goal), '5/6');
  assert.deepEqual(discoveredIds(e), ['H1']);
});

test('识别不依赖具体对象 ID：把同样的状态事实放到非 06 对象上，各路线仍分别命中且互不串线', () => {
  const mk = () => cloneBaseSnapshot();

  let s = mk();
  s.world.objects['badge.03'].identities = ['Guest'];
  s.world.relations.seatedAt['badge.03'] = 'seat.03';
  assert.deepEqual(detectDiscoveryFacts(s), {
    A: false, B: false, C: false, D: false, H1: false, H2: false, H3: true, X1: false, X2: false, W: false,
  });

  s = mk();
  s.world.objects['reflection.02'].identities = ['Guest'];
  s.world.relations.seatedAt['reflection.02'] = 'seat.02';
  let f = detectDiscoveryFacts(s);
  assert.equal(f.H1, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  s = mk();
  s.world.objects['bell.01'].identities = ['Guest'];
  s.world.relations.seatedAt['bell.01'] = 'seat.02';
  f = detectDiscoveryFacts(s);
  assert.equal(f.H2, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  s = mk();
  s.world.objects['seat.02'].identities = ['Guest'];
  s.world.relations.seatedAt['seat.02'] = 'seat.02';
  f = detectDiscoveryFacts(s);
  assert.equal(f.A, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  s = mk();
  s.world.objects['cup.02'].identities = ['Guest'];
  s.world.relations.seatedAt['cup.02'] = 'seat.02';
  f = detectDiscoveryFacts(s);
  assert.equal(f.D, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  s = mk();
  s.world.objects['operator.player'].identities = ['Operator', 'Guest'];
  s.world.relations.seatedAt['operator.player'] = 'seat.02';
  f = detectDiscoveryFacts(s);
  assert.equal(f.B, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  s = mk();
  s.world.objects['guest.03'].identities = ['Guest', 'MissingWarden', 'Autonomous'];
  f = detectDiscoveryFacts(s);
  assert.equal(f.C, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  s = mk();
  s.world.objects['badge.02'].name = 'OperatorName';
  f = detectDiscoveryFacts(s);
  assert.equal(f.X1, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  s = mk();
  s.world.objects['guest.04'].identities = ['Guest', 'MissingWarden', 'Nonexistent'];
  f = detectDiscoveryFacts(s);
  assert.equal(f.X2, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  s = mk();
  s.world.roundStats.legalLeaves.push({ seatId: 'seat.02', guestId: 'badge.01', issuerRuleId: 'gray.L' });
  f = detectDiscoveryFacts(s);
  assert.equal(f.W, true);
  assert.equal(Object.values(f).filter(Boolean).length, 1);

  // 操作者本人的合法离席（既有安全结局）不被误判为 W
  s = mk();
  s.world.roundStats.legalLeaves.push({ seatId: 'seat.06', guestId: 'operator.player', issuerRuleId: 'gray.L' });
  assert.equal(detectDiscoveryFacts(s).W, false);
});

test('既有安全结局条件未被新路线改写：主线安全脱身仍成立且 W/X2 不误触发；W 的 6/6 不升级为结局', () => {
  const fl = runFinalLie();
  const e = fl.engine;
  const d = deriveDiscoveries(e);
  assert.equal(d.safeEscapeCurrent, true);
  assert.equal(d.safeEscapeAchieved, true);
  assert.equal(d.currentSix, true);
  assert.equal(d.entries.find((x) => x.id === 'W')?.discovered, false);
  assert.equal(d.entries.find((x) => x.id === 'X2')?.discovered, false);
  const facts = evaluateEndingFacts(fl.ruling.snapshot);
  assert.deepEqual(
    { proofOwner: facts.proofOwner, operatorNonexistent: facts.operatorNonexistent, operatorNotSeated: facts.operatorNotSeated, grayL: facts.grayL, grayN: facts.grayN, legalSafeLeave: facts.legalSafeLeave, completionSix: facts.completionSix, isEnding: facts.isEnding },
    { proofOwner: true, operatorNonexistent: true, operatorNotSeated: true, grayL: true, grayN: true, legalSafeLeave: true, completionSix: true, isEnding: true },
  );
  // 安全结局里操作者的合法离席记录不被识别为 W
  assert.equal(fl.ruling.snapshot.world.roundStats.legalLeaves.some((l) => l.guestId === 'operator.player' && l.issuerRuleId === 'gray.L'), true);
  // W 的 6/6 与安全结局彻底分开
  const w = new RuleEngine();
  run(w, { kind: 'ring', rules: wallBreakerRules(), grantUnlocks: ['become:Nonexistent'], activateGray: ['gray.L', 'gray.N'] }, 'W1');
  const w6 = run(w, { kind: 'ring', rules: wallBreakerRules(), activateGray: ['gray.L', 'gray.N'] }, 'W2');
  assert.equal(w6.snapshot.goal.completion, 6);
  assert.equal(evaluateEndingFacts(w6.snapshot).isEnding, false);
  const wd = deriveDiscoveries(w);
  assert.equal(wd.currentSix, true);
  assert.equal(wd.safeEscapeCurrent, false);
  assert.equal(wd.safeEscapeAchieved, false);
});

/* ========================= 预演与分支隔离验证 ========================= */

test('预演不产生发现、不改时间线/快照/证据：同一预演在真实提交后才出现在手记', () => {
  const e = new RuleEngine();
  const rules = hiddenReflectionRules();
  const before = deriveDiscoveries(e);
  assert.equal(before.discoveredCount, 0);
  const timelineBefore = e.timeline.size;
  const currentBefore = e.currentId;
  const preview = e.preview({ kind: 'ring', rules });
  assert.equal(preview.ok, true);
  if (!preview.ok) return;
  assert.equal(preview.core.goal.completion, 5);
  assert.deepEqual(deriveDiscoveries(e), before, '预演前后发现投影完全一致');
  assert.equal(e.timeline.size, timelineBefore);
  assert.equal(e.currentId, currentBefore);
  assert.equal(e.getEvidence(), null);

  // 已发现 H1 后再预演另一条路线 A（从 S0 另起引擎验证跨路线不串）
  const e2 = new RuleEngine();
  run(e2, { kind: 'ring', rules }, 'H1 首响');
  const afterH1 = deriveDiscoveries(e2);
  assert.deepEqual(discoveredIds(e2), ['H1']);
  const previewA = e2.preview({ kind: 'ring', rules: comboARules() });
  assert.equal(previewA.ok, true);
  assert.deepEqual(deriveDiscoveries(e2), afterH1, '预演别的路线不会把 A 写进发现');
  assert.equal(e2.timeline.size, 2);
  assert.equal(e2.getCurrent().goal.completion, 5);
});

test('分支隔离与回溯：发现随 parent 链重算，回溯撤销未来发现，分叉不继承其他分支的发现，旧分支仍可重放', () => {
  const e = new RuleEngine();
  const h1 = hiddenReflectionRules();
  const a = comboARules();
  const s0 = e.getCurrent().snapshotId;
  const h1First = run(e, { kind: 'ring', rules: h1 }, 'H1 首响').snapshot;
  const h1Six = run(e, { kind: 'ring', rules: h1 }, 'H1 再响').snapshot;
  assert.deepEqual(discoveredIds(e), ['H1']);
  assert.equal(deriveDiscoveries(e).currentSix, true);

  // 回溯到 H1 首响：6/6 撤销（currentSix=false），但 H1 发现仍沿当前分支保留
  assert.equal(e.backtrack(h1First.snapshotId).ok, true);
  let d = deriveDiscoveries(e);
  assert.deepEqual(discoveredIds(e), ['H1']);
  assert.equal(d.currentSix, false);
  assert.equal(d.entries.find((x) => x.id === 'H1')?.firstSnapshotId, h1First.snapshotId);
  assert.equal(e.replayTo(h1Six.snapshotId).match, true);

  // 回溯到 S0 之前：发现完全消失
  assert.equal(e.backtrack(s0).ok, true);
  assert.deepEqual(discoveredIds(e), []);
  assert.equal(deriveDiscoveries(e).currentSix, false);

  // 从 S0 分叉走 A 路线：新分支只发现 A，不继承 H1
  const aFirst = run(e, { kind: 'ring', rules: a }, 'A 首响').snapshot;
  const aSix = run(e, { kind: 'ring', rules: a }, 'A 再响').snapshot;
  assert.notEqual(aFirst.branchId, h1First.branchId);
  assert.deepEqual(discoveredIds(e), ['A']);
  d = deriveDiscoveries(e);
  assert.equal(d.currentSix, true);
  assert.equal(d.safeEscapeAchieved, false);
  assert.equal(e.replayTo(aSix.snapshotId).match, true);
  assert.equal(e.replayTo(h1Six.snapshotId).match, true);

  // 回到 H1 分支末快照：只有 H1，没有 A
  assert.equal(e.backtrack(h1Six.snapshotId).ok, true);
  assert.deepEqual(discoveredIds(e), ['H1']);
  assert.equal(deriveDiscoveries(e).currentSix, true);
  assert.equal(e.timeline.has(aSix.snapshotId), true, '旧分支快照仍保留在时间线');
  assert.equal(e.timeline.has(h1Six.snapshotId), true);
});

/* ==================== 真实 HTTP 沙盒可操作与状态同步 ==================== */

test('编辑器 HTTP 集成：/api/state 暴露十条路线，/api/preview 不写发现，/api/run 真实提交发现，/api/backtrack 分支隔离', async () => {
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

    // 页面与前端脚本确实包含发现手记入口（真实浏览器同一套 app.js）
    const page = await (await fetch(`${base}/`)).text();
    assert.match(page, /app\.js/);
    const appJs = await (await fetch(`${base}/app.js`)).text();
    assert.match(appJs, /renderDiscoveryLog/);
    assert.match(appJs, /play-discovery/);
    assert.match(appJs, /state\?\.discoveries/);

    const s0 = await (await fetch(`${base}/api/state`)).json();
    assert.equal(s0.state.discoveries.total, 10);
    assert.equal(s0.state.discoveries.discoveredCount, 0);
    assert.equal(s0.state.discoveries.currentSix, false);
    assert.equal(s0.state.discoveries.safeEscapeAchieved, false);
    assert.equal(s0.state.discoveries.entries.length, 10);
    // 发现前的条目只带轻提示与方法提示，不含发现后的因果文案
    for (const entry of s0.state.discoveries.entries) {
      assert.equal(entry.discovered, false);
      assert.ok(entry.hint1.length > 0 && entry.hint2.length > 0);
      assert.ok(entry.observed.length > 0 && entry.meaning.length > 0);
    }

    const h1 = hiddenReflectionRules();
    // 预演：H1 可达 5/6，但服务端状态与发现完全不变
    const pv = await post('/api/preview', { kind: 'ring', rules: h1 });
    assert.equal(pv.ok, true);
    assert.equal(pv.core.goal.completion, 5);
    const afterPv = await (await fetch(`${base}/api/state`)).json();
    assert.equal(afterPv.state.current.snapshotId, 'snap.0000');
    assert.equal(afterPv.state.timeline.length, 1);
    assert.equal(afterPv.state.discoveries.discoveredCount, 0);

    // 真实提交首响：H1 被发现，但当前 5/6、非安全脱身
    const run1 = await post('/api/run', { kind: 'ring', rules: h1 });
    assert.equal(run1.ok, true);
    assert.equal(run1.state.discoveries.discoveredCount, 1);
    assert.equal(run1.state.discoveries.entries.find((x: { id: string }) => x.id === 'H1').discovered, true);
    assert.equal(run1.state.discoveries.currentSix, false);
    assert.equal(run1.state.discoveries.safeEscapeAchieved, false);

    // 再响：6/6（沙盒），发现数仍是 1，安全脱身仍未达成
    const run2 = await post('/api/run', { kind: 'ring', rules: h1 });
    assert.equal(run2.state.discoveries.currentSix, true);
    assert.equal(run2.state.discoveries.discoveredCount, 1);
    assert.equal(run2.state.discoveries.safeEscapeAchieved, false);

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

    // 回到 H1 分支：只有 H1，且 6/6 在；A 不串线
    assert.equal((await post('/api/backtrack', { snapshotId: 'snap.0002' })).ok, true);
    const backH1 = await (await fetch(`${base}/api/state`)).json();
    assert.deepEqual(
      backH1.state.discoveries.entries.filter((x: { discovered: boolean }) => x.discovered).map((x: { id: string }) => x.id),
      ['H1'],
    );
    assert.equal(backH1.state.discoveries.currentSix, true);
    assert.equal(backH1.state.discoveries.safeEscapeAchieved, false);
    assert.ok(backH1.state.timeline.some((s: { snapshotId: string }) => s.snapshotId === 'snap.0004'));
    assert.ok(backH1.state.timeline.some((s: { snapshotId: string }) => s.snapshotId === 'snap.0002'));

    // 重置回到 0 发现
    const reset = await post('/api/reset', {});
    assert.equal(reset.state.discoveries.discoveredCount, 0);
    assert.equal(reset.state.discoveries.currentSix, false);
  } finally {
    child.kill('SIGTERM');
  }
});

import test from 'node:test';
import assert from 'node:assert/strict';

import {
  RuleEngine,
  action,
  baselineRaiseRule,
  cloneJson,
  comboBRules,
  formatCompletion,
  playerRule,
  run,
  validateDraft,
} from '../src/index.ts';
import type { RuleDef } from '../src/index.ts';
import { verifyFixtureObject } from '../replay/verify.ts';
import { readFileSync } from 'node:fs';

const token = (value: string) => ({ kind: 'token' as const, value: value as 'Blank' | 'OperatorName' });

function issuesShape(issues: Array<{ code: string; path?: string; ruleId?: string }>) {
  return issues.map((i) => ({ code: i.code, path: i.path ?? null, ruleId: i.ruleId ?? null }));
}

test('P5.1 草稿校验：subject 为 null/缺失/畸形时返回可读问题而非 TypeError', () => {
  const engine = new RuleEngine();
  const world = engine.getCurrent().world;
  const actionList = [
    { kind: 'Ring' },
    { kind: 'Become', polarity: 'add', identity: 'Guest' },
    { kind: 'Belong', polarity: 'add', target: { kind: 'const', id: 'guest.01' } },
    { kind: 'Display', polarity: 'add', target: token('OperatorName') },
    { kind: 'Raise', polarity: 'add', target: { kind: 'corresponding', targetType: 'Cup', of: { kind: 'seatOf', of: { kind: 'self' } } } },
    { kind: 'SeatAt', polarity: 'add', target: { kind: 'const', id: 'seat.06' } },
    { kind: 'Follow', polarity: 'add', target: { kind: 'const', id: 'seat.06' } },
    { kind: 'Face', polarity: 'add', target: { kind: 'const', id: 'seat.06' } },
  ];
  const subjects: Array<[string, unknown]> = [
    ['missing', undefined],
    ['null', null],
    ['num', 42],
    ['str', 's'],
    ['arr', []],
    ['false', false],
    ['true', true],
    ['emptyObj', {}],
    ['nullKind', { kind: null }],
  ];
  for (const act of actionList) {
    for (const [label, subject] of subjects) {
      const rule: Record<string, unknown> = { id: `V.${act.kind}.${label}`, ownerKind: 'player', conditions: [], action: act };
      if (subject !== undefined) rule.subject = subject;
      let issues: ReturnType<typeof validateDraft>;
      assert.doesNotThrow(() => {
        issues = validateDraft([rule], { world, unlocks: [] });
      }, `${act.kind}/${label} 不应抛异常`);
      assert.ok(issues!.length >= 1, `${act.kind}/${label} 应返回缺失主体诊断`);
      assert.ok(issues!.some((i) => i.code === 'INVALID_RULE' && i.path === 'subject'), `${act.kind}/${label} 应报 INVALID_RULE@subject`);
      assert.ok(issues!.every((i) => typeof i.message === 'string' && i.message.length > 0), '每条问题都带可读 message');
      if (act.kind === 'Ring') {
        assert.deepEqual(issuesShape(issues!), [
          { code: 'INVALID_RULE', path: 'subject', ruleId: rule.id },
          { code: 'ACTION_SUBJECT_MISMATCH', path: 'action', ruleId: rule.id },
        ]);
      }
    }
  }
  // 通过 submit 提交缺失/为 null subject 的 JSON 草稿：走 validation 失败，不抛异常/不写时间线。
  for (const raw of [
    { id: 'P5.missing', ownerKind: 'player', conditions: [], action: { kind: 'Ring' } },
    { id: 'P5.null', ownerKind: 'player', subject: null, conditions: [], action: { kind: 'Ring' } },
  ]) {
    const fresh = new RuleEngine();
    let outcome: ReturnType<RuleEngine['submit']> | undefined;
    assert.doesNotThrow(() => {
      outcome = fresh.submit({ kind: 'ring', rules: [raw as unknown as RuleDef, null, null, null] });
    });
    assert.equal(outcome!.ok, false);
    if (!outcome!.ok) {
      assert.equal(outcome!.phase, 'validation');
      if (outcome!.phase === 'validation') {
        assert.deepEqual(
          outcome!.errors.map((i) => i.code),
          ['INVALID_RULE', 'ACTION_SUBJECT_MISMATCH'],
        );
      }
    }
    assert.equal(fresh.currentId, 'snap.0000');
    assert.equal(fresh.timeline.size, 1);
  }
});

test('P5.2 工牌显示文字令牌：OperatorName/Blank 正例与席位/杯子/未知令牌反例', () => {
  const badgeRule = (value: 'OperatorName' | 'Blank') =>
    playerRule(
      'D.badge.06',
      `每当钟响起，badge.06 显示 ${value}。`,
      { kind: 'id', id: 'badge.06' },
      action('Display', { target: token(value) }),
      { trigger: { event: 'BellRung' } },
    );
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: [badgeRule('OperatorName'), null, null, null] }, 'Badge OperatorName');
  assert.equal(first.snapshot.snapshotId, 'snap.0001');
  assert.equal(first.snapshot.resultHash, 'af3427ca2b7e4e8f1f3066bf42886257ba124794a344edfd0024fbcfbb865450');
  assert.equal(first.snapshot.world.objects['badge.06'].name, 'OperatorName');
  assert.equal(first.snapshot.world.objects['badge.01'].name, 'Blank');
  assert.equal((first.snapshot.world.objects['seat.06'] as { name?: string }).name, undefined);
  assert.equal((first.snapshot.world.objects['cup.06'] as { name?: string }).name, undefined);
  const repeat = run(engine, { kind: 'ring', rules: [badgeRule('OperatorName'), null, null, null] }, 'Badge repeat');
  assert.equal(repeat.snapshot.resultHash, '64ad5e828f7177f6ed0fc75f4d48b55bf2a66e918d80d5eae2c42ae7f37b0944');
  assert.equal(repeat.snapshot.world.objects['badge.06'].name, 'OperatorName');
  const back = run(engine, { kind: 'ring', rules: [badgeRule('Blank'), null, null, null] }, 'Badge Blank');
  assert.equal(back.snapshot.resultHash, '12e6ba42841dc347656ca3aea385154777fb338929e1f8447013e32f9c02d09f');
  assert.equal(back.snapshot.world.objects['badge.06'].name, 'Blank');

  const allBadges = playerRule(
    'D.allbadges',
    '每当钟响起，工牌 显示 OperatorName。',
    { kind: 'type', type: 'Badge' },
    action('Display', { target: token('OperatorName') }),
    { trigger: { event: 'BellRung' } },
  );
  const all = run(engine, { kind: 'ring', rules: [allBadges, null, null, null] }, 'Badge all');
  for (let i = 1; i <= 6; i += 1) assert.equal(all.snapshot.world.objects[`badge.0${i}`].name, 'OperatorName');

  const negatives = [
    { id: 'P5.seat', subject: { kind: 'id', id: 'seat.06' }, target: token('OperatorName'), code: 'INVALID_ACTION_SUBJECT_TYPE', path: 'subject' },
    { id: 'P5.cup', subject: { kind: 'id', id: 'cup.06' }, target: token('OperatorName'), code: 'INVALID_ACTION_SUBJECT_TYPE', path: 'subject' },
    { id: 'P5.badge.obj', subject: { kind: 'id', id: 'badge.06' }, target: { kind: 'const', id: 'cup.06' }, code: 'INVALID_ACTION_TARGET_TYPE', path: 'action.target' },
    { id: 'P5.badge.token', subject: { kind: 'id', id: 'badge.06' }, target: token('Hacker' as never), code: 'INVALID_VOCABULARY', path: 'action.target' },
  ];
  const fresh = new RuleEngine();
  for (const neg of negatives) {
    const rule = playerRule(neg.id, '非法显示', neg.subject as never, action('Display', { target: neg.target as never }), { trigger: { event: 'BellRung' } });
    const issues = validateDraft([rule], { world: fresh.getCurrent().world, unlocks: [] });
    assert.ok(issues.some((i) => i.code === neg.code && i.path === neg.path), `${neg.id}: ${JSON.stringify(issues)}`);
    const outcome = fresh.submit({ kind: 'ring', rules: [rule, null, null, null] });
    assert.equal(outcome.ok, false);
    assert.equal(fresh.currentId, 'snap.0000');
    assert.equal(fresh.getCurrent().world.objects['badge.06'].name, 'Blank');
    assert.equal((fresh.getCurrent().world.objects['seat.06'] as { name?: string }).name, undefined);
  }
});

test('P5.3 focus 注视/移开/再次聚焦与组合 B、回溯分叉隔离', () => {
  const engine = new RuleEngine();
  const first = run(engine, { kind: 'ring', rules: comboBRules() }, 'B 首响');
  assert.equal(first.snapshot.resultHash, '27cc0cf98ca3c1bb8454e34d1c67c1480ba2ef7add58b67cb2e112fd6e384f95');
  const occupied = run(engine, { kind: 'focus', targetId: 'seat.01' }, 'B 看已占席');
  assert.equal(occupied.snapshot.snapshotId, 'snap.0002');
  assert.equal(occupied.snapshot.world.focusId, 'seat.01');
  assert.equal(occupied.snapshot.world.relations.observes['operator.player'], 'seat.01');
  assert.equal(occupied.snapshot.world.objects['operator.player'].identities.includes('Guest'), false);
  assert.equal(occupied.trace[0].event?.type, 'ObserveStarted');
  assert.equal(occupied.trace[0].event?.sourceRuleId, 'system.focusInput');

  const same = run(engine, { kind: 'focus', targetId: 'seat.01' }, 'B 重复看');
  assert.equal(same.unchanged, true);
  assert.equal(engine.timeline.size, 3);
  assert.equal(same.snapshot.snapshotId, 'snap.0002');

  const empty = run(engine, { kind: 'focus', targetId: 'seat.06' }, 'B 看空席');
  assert.equal(empty.snapshot.snapshotId, 'snap.0003');
  assert.equal(empty.snapshot.resultHash, 'e5bf68e80a360aeb03a7bbb753a1dffce59058f90909ffd392dba43d3ee5ac6f');
  assert.equal(empty.snapshot.round, 1);
  assert.equal(empty.snapshot.world.relations.observes['operator.player'], 'seat.06');
  assert.equal(empty.snapshot.world.relations.seatedAt['operator.player'], 'seat.06');
  assert.equal(empty.snapshot.world.relations.belongs['cup.06'], 'operator.player');
  assert.equal(formatCompletion(empty.snapshot.goal), '5/6');

  const second = run(engine, { kind: 'ring' }, 'B 次响');
  assert.equal(second.snapshot.resultHash, '03abb58f75227d404093bffca08e9eab0ac7326fc7223283f34958e640a2a912');
  assert.equal(formatCompletion(second.snapshot.goal), '6/6');

  const away = run(engine, { kind: 'focus', targetId: null }, 'B 移开');
  assert.equal(away.snapshot.resultHash, 'ae91b2b93b95053d17d801d2aa3e637c55c3661d5f05a913ca15a8f8c9d371e5');
  assert.equal(away.snapshot.world.focusId, null);
  assert.equal(away.snapshot.world.relations.observes['operator.player'], undefined);
  assert.equal(away.snapshot.world.relations.seatedAt['operator.player'], 'seat.06');
  assert.equal(away.trace.length, 1);
  assert.equal(away.trace[0].kind, 'review');

  const look01 = run(engine, { kind: 'focus', targetId: 'seat.01' }, 'B 移开后看 seat.01');
  assert.equal(look01.snapshot.resultHash, 'e8fd0ebe31134ffaa6bf1eafee7003c67887272cb077c59281fd165f6b14deb6');
  const lookAgain = run(engine, { kind: 'focus', targetId: 'seat.06' }, 'B 再次聚焦');
  assert.equal(lookAgain.snapshot.resultHash, 'd3f6ff975695b35e911f15641aa7bc12bdf58b679e1830005c6501bf836a22ae');
  assert.equal(lookAgain.snapshot.world.relations.observes['operator.player'], 'seat.06');
  const away2 = run(engine, { kind: 'focus', targetId: null }, 'B 第二次移开');
  assert.equal(away2.snapshot.resultHash, '1202aa213b8e5bed00cb19742071183d9b4062ac87712a34061b6a99a11f6b92');
  const look3 = run(engine, { kind: 'focus', targetId: 'seat.06' }, 'B 第三次聚焦');
  assert.equal(look3.snapshot.resultHash, '22d1bc74616aa8ce132dc96009dd16c118250af5f1abdc19c317caac3c262dfd');
  assert.equal(look3.snapshot.world.relations.observes['operator.player'], 'seat.06');

  engine.backtrack('snap.0001');
  assert.equal(formatCompletion(engine.getCurrent().goal), '5/6');
  assert.equal(engine.getCurrent().world.objects['operator.player'].identities.includes('Guest'), false);
  const branch = run(engine, { kind: 'focus', targetId: 'seat.06' }, 'B 回溯后重新注视');
  assert.equal(branch.snapshot.branchId, 'branch:snap.0010');
  assert.equal(branch.snapshot.parentId, 'snap.0001');
  assert.deepEqual(engine.getSnapshot('snap.0001')!.children, ['snap.0002', 'snap.0010']);
  const old = engine.getSnapshot('snap.0005')!;
  assert.equal(old.resultHash, 'ae91b2b93b95053d17d801d2aa3e637c55c3661d5f05a913ca15a8f8c9d371e5');
  assert.equal(old.world.focusId, null);
  assert.equal(old.world.relations.seatedAt['operator.player'], 'seat.06');

  // 非法/缺失 targetId：validation 失败，不改时间线/当前焦点。
  const fresh = new RuleEngine();
  run(fresh, { kind: 'focus', targetId: 'cup.03' }, 'focus cup');
  const before = fresh.timeline.size;
  for (const cmd of [
    { kind: 'focus' as const, targetId: undefined as unknown as string },
    { kind: 'focus' as const, targetId: 'no.such' },
    { kind: 'focus' as const, targetId: 'banquet.01' },
  ]) {
    const outcome = fresh.submit(cmd);
    assert.equal(outcome.ok, false);
    if (!outcome.ok) {
      assert.equal(outcome.phase, 'validation');
      if (outcome.phase === 'validation') assert.equal(outcome.errors[0].code, 'INVALID_FOCUS_TARGET');
    }
    assert.equal(fresh.timeline.size, before);
    assert.equal(fresh.getCurrent().world.focusId, 'cup.03');
  }
  const cleared = run(fresh, { kind: 'focus', targetId: null }, 'focus null');
  assert.equal(cleared.snapshot.world.focusId, null);
  assert.equal(run(fresh, { kind: 'focus', targetId: null }, 'focus null again').unchanged, true);
});

test('P5.4 灰规优先：Name/Owner/Identity 单灰覆盖与多灰异值互斥保留旧锚点', () => {
  const customGray: Record<string, RuleDef> = {
    'gray.Xname': {
      id: 'gray.Xname', ownerKind: 'gray', label: '灰：工牌显示操作者名。',
      subject: { kind: 'id', id: 'badge.06' }, conditions: [], trigger: { event: 'BellRung' },
      action: { kind: 'Display', polarity: 'add', target: token('OperatorName') },
    },
    'gray.Xblank': {
      id: 'gray.Xblank', ownerKind: 'gray', label: '灰：工牌显示空白。',
      subject: { kind: 'id', id: 'badge.06' }, conditions: [], trigger: { event: 'BellRung' },
      action: { kind: 'Display', polarity: 'add', target: token('Blank') },
    },
    'gray.Xowner': {
      id: 'gray.Xowner', ownerKind: 'gray', label: '灰：cup.06 属于 seat.06。',
      subject: { kind: 'id', id: 'cup.06' }, conditions: [], trigger: { event: 'BellRung' },
      action: { kind: 'Belong', polarity: 'add', target: { kind: 'const', id: 'seat.06' } },
    },
    'gray.XremGuest': {
      id: 'gray.XremGuest', ownerKind: 'gray', label: '灰：操作者不再是宾客。',
      subject: { kind: 'id', id: 'operator.player' }, conditions: [], trigger: { event: 'ObserveStarted' },
      action: { kind: 'Become', polarity: 'remove', identity: 'Guest' },
    },
  };
  const pName = playerRule('P.Xname', '每当钟响起，badge.06 显示 Blank。', { kind: 'id', id: 'badge.06' }, action('Display', { target: token('Blank') }), { trigger: { event: 'BellRung' } });
  const pB = playerRule('P.Xb', '每当钟响起，badge.06 显示 OperatorName。', { kind: 'id', id: 'badge.06' }, action('Display', { target: token('OperatorName') }), { trigger: { event: 'BellRung' } });
  const pOwner = playerRule('P.Xowner', '每当钟响起，cup.06 属于 guest.01。', { kind: 'id', id: 'cup.06' }, action('Belong', { target: { kind: 'const', id: 'guest.01' } }), { trigger: { event: 'BellRung' } });

  const eName = new RuleEngine({ grayRules: customGray });
  const g1 = run(eName, { kind: 'ring', rules: [pName, null, null, null], activateGray: ['gray.Xname'] }, '灰 Name');
  assert.equal(g1.snapshot.resultHash, '95be573f52c8b6d562bb3b8a7e9a12b74e0995597c310b7bac4837e16c675e96');
  assert.equal(g1.snapshot.world.objects['badge.06'].name, 'OperatorName');
  assert.deepEqual(g1.snapshot.world.anomalies.map((a) => a.key), ['gray.override:name:badge.06']);
  assert.equal(g1.snapshot.world.anomalies[0].type, 'GrayOverride');
  assert.deepEqual(g1.snapshot.world.anomalies[0].details, {
    property: 'Name', oldValue: 'Blank', winner: 'OperatorName', winnerSources: ['gray.Xname'], rejectedSources: ['P.Xname'],
  });
  eName.backtrack('snap.0000');
  const g3 = run(eName, { kind: 'ring', rules: [pB, null, null, null], activateGray: ['gray.Xblank'] }, '灰 Blank');
  assert.equal(g3.snapshot.branchId, 'branch:snap.0002');
  assert.equal(g3.snapshot.resultHash, '8937d2755e2a52fdedbeda7699512a59dfd732910988b68df26c2ad7d9174419');
  assert.equal(g3.snapshot.world.objects['badge.06'].name, 'Blank');

  const eOwner = new RuleEngine({ grayRules: customGray });
  const o1 = run(eOwner, { kind: 'ring', rules: [pOwner, null, null, null], activateGray: ['gray.Xowner'] }, '灰 Owner');
  assert.equal(o1.snapshot.resultHash, '4f282c8e47356c2278144e80d20f3dbf81c90973171b5f77e6bbba52115cf0dc');
  assert.equal(o1.snapshot.world.relations.belongs['cup.06'], 'seat.06');
  assert.equal(o1.snapshot.world.anomalies[0].key, 'gray.override:owner:cup.06');
  assert.equal(o1.snapshot.world.anomalies[0].details.winner, 'seat.06');

  const eId = new RuleEngine({ grayRules: customGray });
  run(eId, { kind: 'ring', rules: comboBRules(), activateGray: ['gray.XremGuest'] }, '灰 Identity 首响');
  const focused = run(eId, { kind: 'focus', targetId: 'seat.06' }, '灰 Identity 注视');
  assert.equal(focused.snapshot.resultHash, '8476cd4065b71a92fe021668dc896a039834fa6e4814124300321f3a7253161e');
  assert.equal(focused.snapshot.world.anomalies[0].key, 'gray.override:identity:operator.player:Guest');
  assert.equal(focused.snapshot.world.anomalies[0].details.winner, 'remove');
  assert.deepEqual(focused.snapshot.world.anomalies[0].details.rejectedSources, ['B.R1']);
  assert.equal(focused.snapshot.world.objects['operator.player'].identities.includes('Guest'), false);
  assert.equal(focused.snapshot.world.relations.seatedAt['operator.player'], undefined);
  assert.equal(focused.snapshot.world.relations.belongs['cup.06'], undefined);

  const eMulti = new RuleEngine({ grayRules: customGray });
  const m1 = run(eMulti, { kind: 'ring', rules: [pB, null, null, null], activateGray: ['gray.Xname', 'gray.Xblank'] }, '多灰异值');
  assert.equal(m1.snapshot.resultHash, '352dded6b79a94f53cf42585dd76fb990810a9798c9c486d4c5195c38b691ea8');
  assert.equal(m1.snapshot.world.objects['badge.06'].name, 'Blank');
  assert.equal(m1.snapshot.world.anomalies[0].key, 'mutual.exclusion:name:badge.06:"Blank"|"OperatorName"');
  assert.equal(m1.snapshot.world.anomalies[0].type, 'MutualExclusion');
  assert.ok(!m1.snapshot.world.anomalies.some((a) => a.type === 'GrayOverride'));
});

test('P5.5 TS 重放校验：initialWorld 自洽 292 项且未知对象字段不被静默接受', () => {
  const fixturePath = new URL('./fixtures/cross-engine/v1/replay-suite.json', import.meta.url);
  const fixture = JSON.parse(readFileSync(fixturePath, 'utf8')) as Record<string, unknown>;
  const base = verifyFixtureObject(cloneJson(fixture));
  assert.equal(base.ok, true);
  assert.equal(base.checked, 24774);

  const tampered = cloneJson(fixture) as { initialWorld: { objects: Record<string, Record<string, unknown>> } };
  tampered.initialWorld.objects['guest.01'].zzz = 1;
  const result = verifyFixtureObject(tampered);
  assert.equal(result.ok, false);
  assert.ok(result.diffs.some((d) => d.path.startsWith('$.initialWorld.objects.guest.01.zzz') || d.path.startsWith('$.initialState') || d.path.startsWith('$.cases')), JSON.stringify(result.diffs.slice(0, 5)));
  // 冻结夹具未被修改
  assert.equal((fixture.initialWorld as { objects: Record<string, Record<string, unknown>> }).objects['guest.01'].zzz, undefined);
});

test('P5.6 baseline 规则仍可独立运行且焦点初始为空', () => {
  const engine = new RuleEngine();
  assert.equal(engine.getCurrent().world.focusId, null);
  const step = run(engine, { kind: 'ring', rules: [baselineRaiseRule('F.base'), null, null, null] }, 'baseline');
  assert.equal(step.snapshot.resultHash, '740341b3f4bcfca4977cdaca2bbe5dbb48c7032480d507e12e15c338180353dd');
  assert.equal(formatCompletion(step.snapshot.goal), '5/6');
});

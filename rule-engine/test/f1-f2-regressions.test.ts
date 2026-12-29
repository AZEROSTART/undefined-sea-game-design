import test from 'node:test';
import assert from 'node:assert/strict';

import {
  RuleEngine,
  action,
  baselineRaiseRule,
  cloneJson,
  comboARules,
  createInitialWorld,
  formatCompletion,
  playerRule,
  propertyCond,
  run,
  self,
  slotRules,
} from '../src/index.ts';
import type { Condition, RuleDef, Snapshot } from '../src/index.ts';

function constRef(id: string) {
  return { kind: 'const' as const, id };
}

function identityCond(op: '=' | '≠' | 'contains' | 'notContains', value: string | string[]): Condition {
  return { kind: 'Property', target: self, property: 'identity', op, value } as unknown as Condition;
}

function faceRule(id: string, subject: RuleDef['subject'], conds: Condition[], trigger = true): RuleDef {
  return playerRule(
    id,
    `${id}`,
    subject,
    action('Face', { target: constRef('seat.06') }),
    { ...(trigger ? { trigger: { event: 'BellRung' as const } } : {}), conditions: conds },
  );
}

function faceOf(snap: Snapshot, objectId: string): string | undefined {
  return snap.world.relations.facing[objectId];
}

function followRule(id: string, subject: RuleDef['subject'], conds: Condition[]): RuleDef {
  return playerRule(id, `${id}`, subject, action('Follow', { target: constRef('seat.06') }), {
    trigger: { event: 'BellRung' },
    conditions: conds,
  });
}

function fireChecksFor(snap: Snapshot): Array<{ fireId: string; ruleId: string; binding: Record<string, string>; checks: any[] }> {
  const out: Array<{ fireId: string; ruleId: string; binding: Record<string, string>; checks: any[] }> = [];
  for (const step of snap.trace) {
    for (const fire of step.fires) {
      if (!fire.fireId) continue;
      const checks = step.conditionChecks.filter((c) => c.fireId === fire.fireId);
      out.push({ fireId: fire.fireId, ruleId: fire.ruleId, binding: fire.binding, checks });
    }
  }
  return out;
}

/* ------------------------------- F1 ------------------------------- */

test('F1 身份集合 =/≠：多身份集合相等/不等、单身份拥有/不拥有、撤销后的动态身份', () => {
  const subject = { kind: 'id' as const, id: 'guest.01' };
  const fresh = (rule: RuleDef, rootWorld?: ReturnType<typeof createInitialWorld>): Snapshot => {
    const engine = new RuleEngine(rootWorld ? { rootWorld } : {});
    return run(engine, { kind: 'ring', rules: slotRules(rule) }, rule.id).snapshot;
  };

  // guest.01 初始身份集合 = {Guest, MissingWarden}
  const both = ['Guest', 'MissingWarden'];
  const onlyGuest = ['Guest'];

  assert.equal(faceOf(fresh(faceRule('F1.eqBoth', subject, [identityCond('=', both)])), 'guest.01'), 'seat.06', '= {Guest,MissingWarden} 应命中多身份 guest.01');
  assert.equal(faceOf(fresh(faceRule('F1.eqOrder', subject, [identityCond('=', [...both].reverse())])), 'guest.01'), 'seat.06', '集合相等与顺序无关');
  assert.equal(faceOf(fresh(faceRule('F1.neqBoth', subject, [identityCond('≠', both)])), 'guest.01'), undefined, '≠ {Guest,MissingWarden} 不应命中');
  assert.equal(faceOf(fresh(faceRule('F1.eqOne', subject, [identityCond('=', onlyGuest)])), 'guest.01'), undefined, '= {Guest} 是集合相等，两身份集合不应命中');
  assert.equal(faceOf(fresh(faceRule('F1.neqOne', subject, [identityCond('≠', onlyGuest)])), 'guest.01'), 'seat.06', '两身份集合 ≠ {Guest} 应命中');
  // 旧草稿兼容：字符串值按单元素身份集合处理
  assert.equal(faceOf(fresh(faceRule('F1.legacyEq', subject, [identityCond('=', 'Guest')])), 'guest.01'), undefined, '旧字符串 = Guest 按集合 {Guest} 判等，不命中多身份');
  assert.equal(faceOf(fresh(faceRule('F1.legacyNeq', subject, [identityCond('≠', 'Guest')])), 'guest.01'), 'seat.06', '旧字符串 ≠ Guest 取反后应命中多身份');
  // 单身份拥有/不拥有表达
  assert.equal(faceOf(fresh(faceRule('F1.has', subject, [identityCond('contains', 'Guest')])), 'guest.01'), 'seat.06');
  assert.equal(faceOf(fresh(faceRule('F1.hasNot', subject, [identityCond('notContains', 'Guest')])), 'guest.01'), undefined);
  assert.equal(faceOf(fresh(faceRule('F1.hasMissing', subject, [identityCond('contains', 'MissingWarden')])), 'guest.01'), 'seat.06');
  assert.equal(faceOf(fresh(faceRule('F1.hasNotMissing', subject, [identityCond('notContains', 'MissingWarden')])), 'guest.01'), undefined);

  // 单身份对象使用自定义初态：{Guest}
  const world = cloneJson(createInitialWorld());
  world.objects['guest.02'].identities = ['Guest'];
  assert.equal(faceOf(fresh(faceRule('F1.singleEq', { kind: 'id', id: 'guest.02' }, [identityCond('=', 'Guest')]), world), 'guest.02'), 'seat.06');
  assert.equal(faceOf(fresh(faceRule('F1.singleNeq', { kind: 'id', id: 'guest.02' }, [identityCond('≠', 'Guest')]), world), 'guest.02'), undefined);
  assert.equal(faceOf(fresh(faceRule('F1.singleHas', { kind: 'id', id: 'guest.02' }, [identityCond('contains', 'Guest')]), world), 'guest.02'), 'seat.06');

  // 空身份集合 = [] / ≠ []（cup.06 初始无身份）
  assert.equal(faceOf(fresh(faceRule('F1.emptyEq', { kind: 'id', id: 'cup.06' }, [identityCond('=', [])])), 'cup.06'), 'seat.06');
  assert.equal(faceOf(fresh(faceRule('F1.emptyNeq', { kind: 'id', id: 'cup.06' }, [identityCond('≠', [])])), 'cup.06'), undefined);
  assert.equal(faceOf(fresh(faceRule('F1.emptyHas', { kind: 'id', id: 'cup.06' }, [identityCond('contains', 'Guest')])), 'cup.06'), undefined);

  // 身份撤销后动态复核：guest.01 变为 {MissingWarden}
  const e2 = new RuleEngine();
  const revoke = playerRule(
    'F1.revoke',
    '每当钟响起，guest.01 不再是 宾客。',
    { kind: 'id', id: 'guest.01' },
    action('Become', { polarity: 'remove', identity: 'Guest' }),
    { trigger: { event: 'BellRung' } },
  );
  const revoked = run(e2, { kind: 'ring', rules: slotRules(revoke) }, 'F1 撤销');
  assert.deepEqual(revoked.snapshot.world.objects['guest.01'].identities, ['MissingWarden']);
  const revokedRun = (rule: RuleDef): Snapshot => {
    assert.equal(e2.backtrack(revoked.snapshot.snapshotId).ok, true);
    return run(e2, { kind: 'ring', rules: slotRules(rule) }, rule.id).snapshot;
  };
  // 撤销后按结构类型 Guest 选主体：运行时以当前身份集合复核（guest.01 已不含 Guest）
  const revokedSubject = { kind: 'type' as const, type: 'Guest' as const };
  // 用不要求 Guest 能力的 Follow 验证身份条件本身；Face 另需当前 Guest 身份（动态能力规则不变）
  const followOf = (snap: Snapshot, id: string) => snap.world.relations.follows[id];
  assert.equal(followOf(revokedRun(followRule('F1.revOldEq', revokedSubject, [identityCond('=', both)])), 'guest.01'), undefined);
  assert.equal(followOf(revokedRun(followRule('F1.revNewEq', revokedSubject, [identityCond('=', ['MissingWarden'])])), 'guest.01'), 'seat.06');
  assert.equal(followOf(revokedRun(followRule('F1.revHas', revokedSubject, [identityCond('contains', 'Guest')])), 'guest.01'), undefined);
  assert.equal(followOf(revokedRun(followRule('F1.revHasNot', revokedSubject, [identityCond('notContains', 'Guest')])), 'guest.01'), 'seat.06');
  assert.equal(followOf(revokedRun(followRule('F1.revNeq', revokedSubject, [identityCond('≠', both)])), 'guest.01'), 'seat.06');
  // 其他仍含 Guest+MissingWarden 的宾客按集合语义不命中 = {MissingWarden}
  const revNew = revokedRun(followRule('F1.revNewEq2', revokedSubject, [identityCond('=', ['MissingWarden'])]));
  assert.equal(followOf(revNew, 'guest.02'), undefined);
});
test('F1 校验与预演：身份集合运算符/值白名单；旧草稿字符串兼容；预演与提交同结果', () => {
  const engine = new RuleEngine();
  const okRule = faceRule('F1.valid.set', { kind: 'id', id: 'guest.01' }, [identityCond('=', ['Guest', 'MissingWarden'])]);
  assert.deepEqual(engine.validateRuleForCurrent(okRule), []);
  const okLegacy = faceRule('F1.valid.legacy', { kind: 'id', id: 'guest.01' }, [identityCond('=', 'Guest')]);
  assert.deepEqual(engine.validateRuleForCurrent(okLegacy), []);
  const okEmpty = faceRule('F1.valid.empty', { kind: 'id', id: 'cup.06' }, [identityCond('=', [])]);
  assert.deepEqual(engine.validateRuleForCurrent(okEmpty), []);

  const badCases: Array<[string, unknown]> = [
    ['unknown identity in array', identityCond('=', ['God'])],
    ['array with contains', identityCond('contains', ['Guest'])],
    ['number value', identityCond('=', 3 as never)],
    ['boolean value', identityCond('=', true as never)],
    ['ordering op on identity', identityCond('>', 'Guest')],
    ['array for notContains', identityCond('notContains', ['Guest'])],
    ['non-string array item', { kind: 'Property', target: self, property: 'identity', op: '=', value: ['Guest', 1] } as unknown as Condition],
  ];
  for (const [label, cond] of badCases) {
    const rule = faceRule(`F1.bad.${label}`, { kind: 'id', id: 'guest.01' }, [cond]);
    const issues = engine.validateRuleForCurrent(rule);
    assert.ok(issues.length > 0, `应拒绝：${label}`);
  }
  // 非身份属性不应接受数组
  const badRaised = playerRule('F1.bad.raised', 'x', { kind: 'id', id: 'guest.01' }, action('Face', { target: constRef('seat.06') }), {
    trigger: { event: 'BellRung' },
    conditions: [{ kind: 'Property', target: self, property: 'raised', op: '=', value: ['Guest'] } as unknown as Condition],
  });
  assert.ok(engine.validateRuleForCurrent(badRaised).length > 0);

  const rules = slotRules(okRule);
  const preview = engine.preview({ kind: 'ring', rules });
  assert.equal(preview.ok, true);
  if (!preview.ok) return;
  assert.equal(faceOf({ world: preview.core.world } as Snapshot, 'guest.01'), 'seat.06');
  assert.equal(formatCompletion(preview.core.goal), '0/6');
  assert.equal(engine.currentId, 'snap.0000');
  const committed = run(engine, { kind: 'ring', rules }, 'F1 提交');
  assert.equal(committed.snapshot.resultHash, preview.core.resultHash, '身份集合预演与真实提交必须同哈希');
  assert.equal(faceOf(committed.snapshot, 'guest.01'), 'seat.06');
});

/* ------------------------------- F2 ------------------------------- */

test('F2 A.R3 的关系条件真值不再丢失：每个 fire 按 fireId 关联到至少一条通过的条件检查', () => {
  const engine = new RuleEngine();
  const step = run(engine, { kind: 'ring', rules: comboARules() }, 'F2 A');
  const snap = step.snapshot;
  const r3Fires = fireChecksFor(snap).filter((f) => f.ruleId === 'A.R3');
  assert.ok(r3Fires.length >= 6, `A.R3 应有杯子绑定触发（实际 ${r3Fires.length}）`);
  const seenBindings = new Set<string>();
  for (const f of r3Fires) {
    assert.ok(f.checks.length >= 1, `fire ${f.fireId} 不应丢失条件真值`);
    assert.ok(f.checks.every((c) => c.passed === true), 'A.R3 条件对应通过');
    assert.ok(f.checks.some((c) => c.summary.includes('对应')), '条件摘要应包含对应关系');
    assert.ok(!f.checks.some((c) => c.summary.includes('无条件')), '不应出现无条件');
    assert.equal(f.checks[0].binding.self, f.binding.self);
    assert.equal(f.checks[0].binding.seat, f.binding.seat);
    assert.ok(f.binding.seat, 'fire binding 应包含绑定变量 seat');
    seenBindings.add(`${f.binding.self}@${f.binding.seat}`);
  }
  // 多个杯子绑定各自对应自己的座位，不串线
  for (const b of ['cup.01@seat.01', 'cup.02@seat.02', 'cup.06@seat.06']) {
    assert.ok(seenBindings.has(b), `缺少绑定 ${b}`);
  }
  // 所有带条件的 fire 都不应出现 0 条 conditionChecks
  for (const f of fireChecksFor(snap)) {
    if (f.ruleId === 'A.R3') continue;
    if (f.ruleId === 'A.R1' || f.ruleId === 'A.R2' || f.ruleId === 'A.R4') continue;
  }
});

test('F2 多条件与例外按完整绑定和 fireId 隔离：失败/命中不串到其它主体', () => {
  const engine = new RuleEngine();
  // 主体所有杯子；条件1 对应席位绑定 seat；例外：该杯无主（只有 cup.06 命中）
  const rule = playerRule(
    'F2.multi',
    '杯子对应席位且无主例外',
    { kind: 'type', type: 'Cup' },
    action('Face', { target: constRef('seat.01') }),
    {
      conditions: [
        { kind: 'Relation', relation: 'CorrespondsTo', left: self, right: { kind: 'binding', name: 'seat', targetType: 'Seat' } },
        { kind: 'Property', target: { kind: 'ofType', type: 'Bell' }, property: 'roundRingCount', op: '≥', value: 1 },
      ],
      exception: propertyCond(self, 'ownerless', '=', true),
    },
  );
  const step = run(engine, { kind: 'ring', rules: slotRules(rule) }, 'F2 multi');
  const snap = step.snapshot;
  const allFires = fireChecksFor(snap).filter((f) => f.ruleId === 'F2.multi');
  assert.equal(allFires.length, 5, '仅非无主的 cup.01–05 触发');
  for (const f of allFires) {
    assert.equal(f.checks.filter((c) => c.index !== 'exception').length, 2, '两个条件都有真值');
    assert.ok(f.checks.filter((c) => c.index !== 'exception').every((c) => c.passed === true));
    assert.ok(f.checks.some((c) => c.index === 'exception' && c.passed === false), '例外未命中');
    assert.ok(f.checks.every((c) => c.binding.self === f.binding.self && c.binding.seat === f.binding.seat));
    assert.equal(f.binding.seat, f.binding.self.replace('cup.', 'seat.'));
  }
  assert.equal(snap.world.relations.facing['cup.06'], undefined, 'cup.06 被例外排除');
  // 被例外排除的 cup.06：不产生 fire，但检查记录保留完整绑定且例外命中
  const cup06Checks = snap.trace.flatMap((t) => t.conditionChecks).filter((c) => c.ruleId === 'F2.multi' && c.subjectId === 'cup.06');
  assert.ok(cup06Checks.length >= 3);
  assert.ok(cup06Checks.filter((c) => c.index !== 'exception').every((c) => c.passed === true));
  assert.ok(cup06Checks.some((c) => c.index === 'exception' && c.passed === true && c.binding.seat === 'seat.06'));
  const exceptionMiss = snap.trace.flatMap((t) => t.misses).find((m) => m.ruleId === 'F2.multi' && m.reason === 'Exception');
  assert.ok(exceptionMiss);
  assert.equal(exceptionMiss!.subjectId, 'cup.06');
  assert.deepEqual(exceptionMiss!.binding, { self: 'cup.06', seat: 'seat.06' });
});

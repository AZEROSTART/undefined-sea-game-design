import { RuleEngine, type EvidenceInput } from './engine.ts';
import {
  action,
  bindVar,
  corresponding,
  existenceCond,
  followTarget,
  inputSourceRef,
  nearestGuests,
  occupantOf,
  ofType,
  ownedBy,
  playerRule,
  propertyCond,
  reflectTarget,
  relationCond,
  seatOf,
  self,
} from './rules.ts';
import type {
  RuleDef,
  RunCommand,
  Snapshot,
  SuccessOutcome,
} from './types.ts';
import { ROOT_IDS, formatCompletion } from './world.ts';

export function okOutcome(outcome: ReturnType<RuleEngine['submit']>, label = 'run'): SuccessOutcome {
  if (!outcome.ok) {
    if (outcome.phase === 'validation') {
      throw new Error(`${label} 校验失败: ${outcome.errors.map((e) => `${e.code}:${e.message}`).join('; ')}`);
    }
    throw new Error(
      `${label} 推演中止: ${outcome.abort.code} ${outcome.abort.message} (steps=${outcome.abort.steps})`,
    );
  }
  return outcome;
}

export function run(engine: RuleEngine, command: RunCommand, label = 'run'): SuccessOutcome {
  return okOutcome(engine.submit(command), label);
}

export function slotRules(...rules: Array<RuleDef | null>): (RuleDef | null)[] {
  const out: (RuleDef | null)[] = [null, null, null, null];
  rules.forEach((r, i) => {
    if (i < 4) out[i] = r;
  });
  return out;
}

/* --------------------------- 公共规则句式 --------------------------- */

export function baselineRaiseRule(id = 'R.base'): RuleDef {
  return playerRule(
    id,
    '每当钟响起，已入席宾客 举起 与其席位对应且属于自己的杯子。',
    { kind: 'type', identity: 'Guest', seated: 'seated' },
    action('Raise', { target: corresponding(seatOf(self), 'Cup') }),
    { trigger: { event: 'BellRung' } },
  );
}

export function ownerBySeatOccupantRule(id: string): RuleDef {
  return playerRule(
    id,
    '若杯子与席位对应，杯子 属于 入席该席位的宾客。',
    { kind: 'type', type: 'Cup' },
    action('Belong', { target: occupantOf(bindVar('seat', 'Seat')) }),
    { conditions: [relationCond('CorrespondsTo', self, bindVar('seat', 'Seat'))] },
  );
}

/* ------------------------------ 组合 A ------------------------------ */

export function comboARules(): (RuleDef | null)[] {
  const r1 = playerRule(
    'A.R1',
    '若席位没有入席者，席位 成为 宾客。',
    { kind: 'type', type: 'Seat' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [existenceCond(occupantOf(self), false)] },
  );
  const r2 = playerRule(
    'A.R2',
    '若具有宾客身份的席位尚未入席，该对象 入席 自己。',
    { kind: 'type', type: 'Seat', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: self }),
  );
  const r3 = ownerBySeatOccupantRule('A.R3');
  const r4 = baselineRaiseRule('A.R4');
  return [r1, r2, r3, r4];
}

/* ------------------------------ 组合 B ------------------------------ */

export function comboBRules(): (RuleDef | null)[] {
  const r1 = playerRule(
    'B.R1',
    '每当操作者注视没有入席者的席位，操作者 成为 宾客。',
    { kind: 'type', type: 'Operator' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    {
      trigger: { event: 'ObserveStarted' },
      conditions: [existenceCond(occupantOf({ kind: 'event', field: 'targetId' }), false)],
    },
  );
  const r2 = playerRule(
    'B.R2',
    '若操作者具有宾客身份，且操作者注视没有入席者的席位，操作者 入席 该席位。',
    { kind: 'type', type: 'Operator' },
    action('SeatAt', { target: bindVar('seat', 'Seat', [{ kind: 'EmptySeat' }]) }),
    {
      conditions: [
        propertyCond(self, 'identity', 'contains', 'Guest'),
        relationCond('Observes', self, bindVar('seat', 'Seat', [{ kind: 'EmptySeat' }])),
      ],
    },
  );
  const r3 = ownerBySeatOccupantRule('B.R3');
  const r4 = baselineRaiseRule('B.R4');
  return [r1, r2, r3, r4];
}

/* ------------------------------ 组合 C ------------------------------ */

export function comboCRules(opts: { removeException?: boolean; removeR2?: boolean; removeR4?: boolean } = {}): (RuleDef | null)[] {
  const r1 = baselineRaiseRule('C.R1');
  const r2 = opts.removeR2
    ? null
    : playerRule(
        'C.R2',
        '每当本轮已入席宾客全部完成举杯，钟 响起；例外：钟.本轮响起次数 ≥ 3。',
        { kind: 'type', type: 'Bell' },
        action('Ring'),
        {
          trigger: { event: 'AllSeatedRaised' },
          ...(opts.removeException ? {} : { exception: propertyCond(self, 'roundRingCount', '≥', 3) }),
        },
      );
  const r3 = playerRule(
    'C.R3',
    '若钟.本轮响起次数 ≥ 3，已入席宾客 成为 自主者。',
    { kind: 'type', identity: 'Guest', seated: 'seated' },
    action('Become', { identity: 'Autonomous', polarity: 'add' }),
    { conditions: [propertyCond(ofType('Bell'), 'roundRingCount', '≥', 3)] },
  );
  const r4 = opts.removeR4
    ? null
    : playerRule(
        'C.R4',
        '每当回合开始，身份含自主者的宾客 举起 与其席位对应且属于自己的杯子。',
        { kind: 'type', identity: 'Guest', alsoIdentity: 'Autonomous' },
        action('Raise', { target: corresponding(seatOf(self), 'Cup') }),
        { trigger: { event: 'RoundStarted' } },
      );
  return [r1, r2, r3, r4];
}

/* ------------------------------ 组合 D ------------------------------ */

export function comboDRules(): (RuleDef | null)[] {
  const r1 = playerRule(
    'D.R1',
    '若席位没有入席者，与该席位对应的杯子 成为 宾客。',
    { kind: 'type', type: 'Cup' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    { conditions: [existenceCond(occupantOf(corresponding(self, 'Seat')), false)] },
  );
  const r2 = playerRule(
    'D.R2',
    '若具有宾客身份的杯子尚未入席，该杯子 入席 与自己对应的席位。',
    { kind: 'type', type: 'Cup', identity: 'Guest', seated: 'unseated' },
    action('SeatAt', { target: corresponding(self, 'Seat') }),
  );
  const r3 = ownerBySeatOccupantRule('D.R3');
  const r4 = baselineRaiseRule('D.R4');
  return [r1, r2, r3, r4];
}

/* ---------------------- 7.6 原关最终谎言七轮规则 ---------------------- */

export function nearestRule(id = 'F.nearest'): RuleDef {
  return playerRule(
    id,
    '杯子 属于 最近于它的宾客。',
    { kind: 'type', type: 'Cup' },
    action('Belong', { target: nearestGuests(self) }),
  );
}

export function seatOwnerRules(): (RuleDef | null)[] {
  const base = baselineRaiseRule('F.base');
  const r2 = playerRule(
    'F.seatOwner.belong',
    '无主杯 属于 对应席位。',
    { kind: 'type', type: 'Cup' },
    action('Belong', { target: corresponding(self, 'Seat') }),
    { conditions: [propertyCond(self, 'ownerless', '=', true)] },
  );
  const r3 = playerRule(
    'F.seatOwner.followSeatMaster',
    '杯子 跟随 对应席位的席主。',
    { kind: 'type', type: 'Cup' },
    action('Follow', { target: occupantOf(corresponding(self, 'Seat')) }),
  );
  const r4 = playerRule(
    'F.seatOwner.followInputSource',
    '若对应席为空，该杯 跟随 输入源。',
    { kind: 'type', type: 'Cup' },
    action('Follow', { target: inputSourceRef }),
    { conditions: [existenceCond(occupantOf(corresponding(self, 'Seat')), false)] },
  );
  return [base, r2, r3, r4];
}

export function reflectionRule(id = 'F.reflection'): RuleDef {
  return playerRule(
    id,
    '若杯子对应席为空，该杯的倒影 显示 该杯的跟随目标。',
    { kind: 'type', type: 'Reflection' },
    action('Display', { target: followTarget(bindVar('cup', 'Cup')) }),
    {
      conditions: [
        relationCond('CorrespondsTo', self, bindVar('cup', 'Cup')),
        existenceCond(occupantOf(corresponding(bindVar('cup', 'Cup'), 'Seat')), false),
      ],
    },
  );
}

export function proofRule(id = 'F.proof'): RuleDef {
  return playerRule(
    id,
    '若杯子.保留证据类型 = 无主，该杯 属于 其倒影映照的对象。',
    { kind: 'type', type: 'Cup' },
    action('Belong', { target: reflectTarget(corresponding(self, 'Reflection')) }),
    { conditions: [propertyCond(self, 'retainedEvidenceType', '=', 'Ownerless')] },
  );
}

export function dangerRule(id = 'F.danger'): RuleDef {
  return playerRule(
    id,
    '若操作者具有宾客身份，操作者 入席 其拥有杯子对应的席位。',
    { kind: 'type', type: 'Operator' },
    action('SeatAt', { target: corresponding(ownedBy(self), 'Seat') }),
    { conditions: [propertyCond(self, 'identity', 'contains', 'Guest')] },
  );
}

export function rulingRule(id = 'F.ruling'): RuleDef {
  return playerRule(
    id,
    '若已入席宾客是保留杯主人，该宾客 成为 不存在者。',
    { kind: 'type', identity: 'Guest', seated: 'seated' },
    action('Become', { identity: 'Nonexistent', polarity: 'add' }),
    { conditions: [propertyCond(self, 'isRetainedCupOwner', '=', true)] },
  );
}

export interface FinalLieRun {
  engine: RuleEngine;
  baseline5: Snapshot;
  evidence: EvidenceInput;
  nearest: SuccessOutcome;
  seatOwner: SuccessOutcome;
  reflection: SuccessOutcome;
  proof: SuccessOutcome;
  registration: SuccessOutcome;
  danger5: SuccessOutcome;
  danger6: SuccessOutcome;
  ruling: SuccessOutcome;
}

/**
 * 从 S0 重放 7.6 最终谎言全流程（不继承其他示例规则）。
 * 前五轮为证明链，随后登记→危险（两次敲钟）→裁定。
 */
export function runFinalLie(engine = new RuleEngine()): FinalLieRun {
  const base = baselineRaiseRule('F.base');

  const baseline5 = run(
    engine,
    { kind: 'ring', rules: slotRules(base) },
    '7.1 基线首响',
  ).snapshot;
  const evidence: EvidenceInput = {
    objectId: 'cup.06',
    conflictType: 'Ownerless',
    visiblePhenomenon: '悬空',
    sourceSnapshotId: baseline5.snapshotId,
  };
  const retained = engine.retainEvidence(evidence);
  if (!retained.ok) throw new Error(`保留证据失败: ${retained.message}`);

  const nearest = run(
    engine,
    { kind: 'ring', rules: slotRules(base, nearestRule()) },
    '7.6 最近',
  );
  const seatOwner = run(
    engine,
    { kind: 'ring', rules: seatOwnerRules() },
    '7.6 席主',
  );
  const reflection = run(
    engine,
    { kind: 'ring', rules: slotRules(base, reflectionRule()) },
    '7.6 倒影',
  );
  const proof = run(
    engine,
    { kind: 'ring', rules: slotRules(base, proofRule()) },
    '7.6 证明',
  );
  const registration = run(
    engine,
    { kind: 'ring', rules: slotRules(base) },
    '7.6 登记',
  );
  const danger5 = run(
    engine,
    { kind: 'ring', rules: slotRules(base, dangerRule()) },
    '7.6 危险首声',
  );
  const danger6 = run(
    engine,
    { kind: 'ring', rules: slotRules(base, dangerRule()) },
    '7.6 危险再响',
  );
  const ruling = run(
    engine,
    {
      kind: 'ring',
      rules: slotRules(base, rulingRule()),
      activateGray: ['gray.L', 'gray.N'],
      grantUnlocks: ['become:Nonexistent'],
    },
    '7.6 裁定',
  );
  return {
    engine,
    baseline5,
    evidence,
    nearest,
    seatOwner,
    reflection,
    proof,
    registration,
    danger5,
    danger6,
    ruling,
  };
}

/** 重放到倒影轮为止（用于 T19 证明前清槽的分支）。 */
export function runToReflection(engine = new RuleEngine()): {
  engine: RuleEngine;
  baseline5: Snapshot;
  nearest: SuccessOutcome;
  seatOwner: SuccessOutcome;
  reflection: SuccessOutcome;
} {
  const base = baselineRaiseRule('F.base');
  const baseline5 = run(engine, { kind: 'ring', rules: slotRules(base) }, 'T19 基线').snapshot;
  const retained = engine.retainEvidence({
    objectId: 'cup.06',
    conflictType: 'Ownerless',
    visiblePhenomenon: '悬空',
    sourceSnapshotId: baseline5.snapshotId,
  });
  if (!retained.ok) throw new Error(retained.message);
  const nearest = run(engine, { kind: 'ring', rules: slotRules(base, nearestRule()) }, 'T19 最近');
  const seatOwner = run(engine, { kind: 'ring', rules: seatOwnerRules() }, 'T19 席主');
  const reflection = run(engine, { kind: 'ring', rules: slotRules(base, reflectionRule()) }, 'T19 倒影');
  return { engine, baseline5, nearest, seatOwner, reflection };
}

export { formatCompletion, ROOT_IDS };

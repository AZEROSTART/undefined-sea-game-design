/**
 * 跨引擎重放夹具的独立版本化验收规格（v1）。
 * 本文件不读取夹具 JSON：必测案例、步数、步序、操作标识、容差上限、位姿常量、
 * 事件优先级、词表、引擎限制与灰规基线均写死在可信规格里；校验器以它为准核对被测夹具，
 * 不允许被测夹具通过改宽 tolerance 或删改案例/配置来自定通过标准。
 */
import { cloneJson, GRAY_RULES } from '../src/index.ts';

export const REPLAY_SPEC_VERSION = 1;

/** 杯位姿分量绝对容差的独立可信上限；夹具只能声明 0..上限 之间的有限数值。 */
export const TRUSTED_TOLERANCE_MAX = {
  cupPosePosition: 1e-6,
  cupPoseQuaternion: 1e-6,
} as const;

export const TRUSTED_POSE_CONSTANTS = {
  raiseLift: 0.385,
  anomalyLift: 0.34,
  anomalyBob: 0.05,
  anomalySwayX: 0.03,
  anomalySwayZ: 0.025,
  cup06RestY: 1.605,
} as const;

export const TRUSTED_ENGINE = {
  version: 1,
  seed: 20261229,
} as const;

export const TRUSTED_LIMITS = {
  maxSteps: 64,
  maxBindingsPerRule: 32,
  maxQueue: 128,
} as const;

export const TRUSTED_EVENT_PRIORITY = {
  RoundStarted: 0,
  ObserveStarted: 0,
  BellRung: 1,
  RaiseSucceeded: 2,
  AllSeatedRaised: 3,
  Leave: 4,
} as const;

export const TRUSTED_VOCABULARY = {
  objectTypes: ['Guest', 'Seat', 'Cup', 'Bell', 'Badge', 'Reflection', 'Operator', 'Banquet'],
  actions: ['Belong', 'SeatAt', 'Follow', 'Face', 'Display', 'Ring', 'Raise', 'Become'],
  conditions: ['Event', 'Existence', 'Property', 'Count', 'Relation', 'Streak'],
  relations: ['BelongsTo', 'SeatedAt', 'CorrespondsTo', 'NearestTo', 'Observes', 'Reflects'],
  identities: ['Guest', 'MissingWarden', 'Autonomous', 'Operator', 'Nonexistent'],
  parameterTypes: ['Bool', 'BoundedInt', 'Enum', 'ObjectRef', 'ObjectSet', 'IdentitySet', 'TextToken', 'EventRef'],
  events: ['RoundStarted', 'BellRung', 'ObserveStarted', 'RaiseSucceeded', 'AllSeatedRaised', 'Leave'],
  textTokens: ['Blank', 'OperatorName'],
} as const;

/** 灰规 AST 以真实引擎源码为可信基线（含 G/L/N 的完整条件、例外与动作）。 */
export const TRUSTED_GRAY_RULES: Record<string, unknown> = cloneJson(GRAY_RULES) as unknown as Record<string, unknown>;

export interface RequiredCaseSpec {
  id: string;
  stepCount: number;
  /** 按步序固定的操作签名（含规则槽 ID、回溯目标、证据对象、灰规/解锁）。 */
  stepSignatures: string[];
  /** 按步序固定的快照/分支，防止截断、重排或替换操作后仍保留旧预期。 */
  expectedSnapshots: string[];
  expectedBranchIds: string[];
}

export const REQUIRED_CASES: RequiredCaseSpec[] = [
  {
    id: 'bell-5of6',
    stepCount: 1,
    stepSignatures: ['ring[F.base,null,null,null]'],
    expectedSnapshots: ['snap.0001'],
    expectedBranchIds: ['main'],
  },
  {
    id: 'combo-a-6of6',
    stepCount: 2,
    stepSignatures: [
      'ring[A.R1,A.R2,A.R3,A.R4]',
      'ring[A.R1,A.R2,A.R3,A.R4]',
    ],
    expectedSnapshots: ['snap.0001', 'snap.0002'],
    expectedBranchIds: ['main', 'main'],
  },
  {
    id: 'combo-c-three-rings',
    stepCount: 1,
    stepSignatures: ['ring[C.R1,C.R2,C.R3,C.R4]'],
    expectedSnapshots: ['snap.0001'],
    expectedBranchIds: ['main'],
  },
  {
    id: 'combo-c-silent-controls',
    stepCount: 7,
    stepSignatures: [
      'ring[C.R1,C.R2,C.R3,C.R4]',
      'backtrack[snap.0001]',
      'silentOpen[C.R1,C.R2,C.R3,C.R4]',
      'backtrack[snap.0001]',
      'silentOpen[C.R1,null,C.R3,C.R4]',
      'backtrack[snap.0001]',
      'silentOpen[C.R1,C.R2,C.R3,null]',
    ],
    expectedSnapshots: [
      'snap.0001', 'snap.0001', 'snap.0002', 'snap.0001', 'snap.0003', 'snap.0001', 'snap.0004',
    ],
    expectedBranchIds: [
      'main', 'main', 'main', 'main', 'branch:snap.0003', 'main', 'branch:snap.0004',
    ],
  },
  {
    id: 'backtrack-recovery',
    stepCount: 6,
    stepSignatures: [
      'ring[A.R1,A.R2,A.R3,A.R4]',
      'retainEvidence[cup.06]',
      'ring[A.R1,A.R2,A.R3,A.R4]',
      'backtrack[snap.0001]',
      'ring[A.R1,A.R2,A.R3,A.R4]',
      'backtrack[snap.0002]',
    ],
    expectedSnapshots: [
      'snap.0001', 'snap.0001', 'snap.0002', 'snap.0001', 'snap.0003', 'snap.0002',
    ],
    expectedBranchIds: [
      'main', 'main', 'main', 'main', 'branch:snap.0003', 'main',
    ],
  },
  {
    id: 'danger-and-safe-ending',
    stepCount: 10,
    stepSignatures: [
      'ring[F.base,null,null,null]',
      'retainEvidence[cup.06]',
      'ring[F.base,F.nearest,null,null]',
      'ring[F.base,F.seatOwner.belong,F.seatOwner.followSeatMaster,F.seatOwner.followInputSource]',
      'ring[F.base,F.reflection,null,null]',
      'ring[F.base,F.proof,null,null]',
      'ring[F.base,null,null,null]',
      'ring[F.base,F.danger,null,null]',
      'ring[F.base,F.danger,null,null]',
      'ring[F.base,F.ruling,null,null]+gray=gray.L,gray.N+unlock=become:Nonexistent',
    ],
    expectedSnapshots: [
      'snap.0001', 'snap.0001', 'snap.0002', 'snap.0003', 'snap.0004',
      'snap.0005', 'snap.0006', 'snap.0007', 'snap.0008', 'snap.0009',
    ],
    expectedBranchIds: ['main', 'main', 'main', 'main', 'main', 'main', 'main', 'main', 'main', 'main'],
  },
];

function ruleSlotsSignature(rules: unknown): string {
  if (!Array.isArray(rules)) return '<no-rules>';
  return rules
    .map((rule) => {
      if (rule === null) return 'null';
      if (rule && typeof rule === 'object' && typeof (rule as { id?: unknown }).id === 'string') {
        return (rule as { id: string }).id;
      }
      return '?';
    })
    .join(',');
}

/** 生成操作标识签名，供独立规格比对步序与操作内容（不依赖操作对象其余字段）。 */
export function operationSignature(raw: unknown): string {
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return '<invalid>';
  const op = raw as Record<string, unknown>;
  const kind = op.op;
  if (kind === 'ring' || kind === 'silentOpen') {
    let sig = `${kind}[${ruleSlotsSignature(op.rules)}]`;
    const gray = Array.isArray(op.activateGray) ? op.activateGray.map(String) : [];
    const unlocks = Array.isArray(op.grantUnlocks) ? op.grantUnlocks.map(String) : [];
    if (gray.length > 0) sig += `+gray=${gray.join(',')}`;
    if (unlocks.length > 0) sig += `+unlock=${unlocks.join(',')}`;
    return sig;
  }
  if (kind === 'backtrack') return `backtrack[${String(op.toSnapshot)}]`;
  if (kind === 'retainEvidence') {
    const ev = op.evidence as { objectId?: unknown } | undefined;
    return `retainEvidence[${String(ev?.objectId)}]`;
  }
  if (kind === 'focus') return `focus[${String(op.targetId)}]`;
  if (kind === 'manualLeave') return `manualLeave[${String(op.guestId)}@${String(op.seatId)}]`;
  if (kind === 'clearEvidence') return 'clearEvidence';
  return String(kind);
}

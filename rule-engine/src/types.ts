import type {
  ActionKind,
  EventKind,
  IdentityToken,
  ObjectType,
  RelationKind,
  TextToken,
} from './vocabulary.ts';

/* ------------------------------------------------------------------ */
/* 状态与快照                                                          */
/* ------------------------------------------------------------------ */

export interface WorldObject {
  id: string;
  type: ObjectType;
  exists: boolean;
  visible: boolean;
  /** 始终按字典序保存，便于确定性哈希。 */
  identities: IdentityToken[];
  raised: boolean;
  /** 工牌受控名字令牌。 */
  name?: TextToken;
  /** 钟的本轮/累计响起次数。 */
  roundRingCount?: number;
  totalRingCount?: number;
  /** 倒影视觉延迟节拍。 */
  delayTicks?: number;
  /** 同号席锚点（位置默认）。 */
  anchorSeatId?: string;
}

export interface Relations {
  /** objectId -> ownerId，每物至多一主。 */
  belongs: Record<string, string>;
  /** guestId -> seatId，席位与入席者一对一。 */
  seatedAt: Record<string, string>;
  /** objectId -> FollowTarget。 */
  follows: Record<string, string>;
  /** objectId -> Facing。 */
  facing: Record<string, string>;
  /** observerId -> targetId（当前仅 operator.player 的注视焦点）。 */
  observes: Record<string, string>;
  /** reflectionId -> 映照来源对象。 */
  reflects: Record<string, string>;
  /** 双向配对，每个 key 的值按字典序保存：seat<->cup、cup<->reflection。 */
  corresponds: Record<string, string[]>;
}

export interface RaiseRecord {
  guestId: string;
  seatId: string;
  cupId: string;
}

export interface LegalLeaveRecord {
  seatId: string;
  guestId: string;
  issuerRuleId: string;
}

export interface RoundStats {
  raiseRecords: RaiseRecord[];
  legalLeaves: LegalLeaveRecord[];
  eventCounts: Record<string, number>;
  /** 连续同种事件计数（开轮清零，遇其他事件归零）。 */
  streaks: Record<string, number>;
  /** 累计事件计数（开轮清零，只增不减）。 */
  cumulative: Record<string, number>;
}

export interface AnomalyRecord {
  key: string;
  type:
    | 'TargetAmbiguous'
    | 'MutualExclusion'
    | 'GrayOverride'
    | 'SeatContention'
    | 'ResidualSeat'
    | 'SelfReference'
    | 'CrossCategoryIdentity';
  message: string;
  subjectId?: string;
  seatId?: string;
  objectId?: string;
  blocking: boolean;
  details: Record<string, unknown>;
}

export interface ConflictValueSource {
  value: string | boolean | null;
  sources: string[];
  gray: boolean;
}

export interface ConflictRecord {
  key: string;
  type: 'Owner' | 'Follow' | 'Facing' | 'Reflects' | 'Name' | 'Identity' | 'Seat' | 'ResidualSeat';
  property: string;
  objectId: string;
  oldValue: string | boolean | null;
  values: ConflictValueSource[];
  sources: string[];
  message: string;
}

export interface ProofTags {
  tie?: true;
  follow?: true;
  reflection?: true;
}

export interface WorldState {
  objects: Record<string, WorldObject>;
  relations: Relations;
  roundStats: RoundStats;
  anomalies: AnomalyRecord[];
  conflicts: ConflictRecord[];
  /** 沿当前分支累计的三项证据日志（回溯时随快照恢复）。 */
  proofTags: Record<string, ProofTags>;
  /** 沿当前分支已成立证明的主人（回溯时随快照恢复）。 */
  proofLedger: string[];
  /** 本轮开始时冻结的位置锚点，轮内焦点/手动输入复用。 */
  frozenSeatPositions: Record<string, string | null>;
  /** 六边形桌面环序（座位锚点顺序）。 */
  ringOrder: string[];
  focusId: string | null;
}

export type SeatVia = 'Fulfillment' | 'LegalLeave' | null;

export interface SeatStatus {
  seatId: string;
  resolved: boolean;
  via: SeatVia;
  reason: string;
  blockedBy: string[];
  guestId: string | null;
  cupId: string | null;
}

export interface GoalState {
  completion: number;
  resolvedSeats: string[];
  seatStatus: Record<string, SeatStatus>;
}

export interface EvidenceSlot {
  sourceSnapshotId: string;
  objectId: string;
  conflictType: 'Ownerless';
  visiblePhenomenon: string;
  version: number;
  retainedAtRound: number;
}

/* ------------------------------------------------------------------ */
/* 规则 AST                                                            */
/* ------------------------------------------------------------------ */

export type BindingFilter =
  | { kind: 'EmptySeat' }
  | { kind: 'HasIdentity'; identity: IdentityToken }
  | { kind: 'NotIdentity'; identity: IdentityToken }
  | { kind: 'Seated' }
  | { kind: 'Unseated' };

export type EntityExpr =
  | { kind: 'self' }
  | { kind: 'binding'; name: string; targetType?: ObjectType; filters?: BindingFilter[] }
  | {
      kind: 'event';
      field: 'subjectId' | 'targetId' | 'observerId' | 'seatId' | 'cupId' | 'guestId';
    }
  | { kind: 'const'; id: string }
  | { kind: 'ofType'; type: ObjectType }
  | { kind: 'corresponding'; of: EntityExpr; targetType: ObjectType }
  | { kind: 'ownerOf'; of: EntityExpr }
  | { kind: 'ownedBy'; of: EntityExpr }
  | { kind: 'seatOf'; of: EntityExpr }
  | { kind: 'occupantOf'; of: EntityExpr }
  | { kind: 'followTarget'; of: EntityExpr }
  | { kind: 'reflectTarget'; of: EntityExpr }
  | { kind: 'focusTarget'; of: EntityExpr }
  | { kind: 'nearestGuests'; of: EntityExpr };

export type CompareOp = '=' | '≠' | '>' | '≥' | '<' | '≤' | 'contains' | 'notContains';

export type PropertyName =
  | 'identity'
  | 'roundRingCount'
  | 'totalRingCount'
  | 'raised'
  | 'exists'
  | 'retainedEvidenceType'
  | 'isRetainedCupOwner'
  | 'ownerless';

export interface ExistenceCondition {
  kind: 'Existence';
  target: EntityExpr;
  exists: boolean;
}

export interface PropertyCondition {
  kind: 'Property';
  target: EntityExpr;
  property: PropertyName;
  op: CompareOp;
  /**
   * 标量属性用 string/number/boolean；identity 集合的 =/≠ 用受控身份令牌数组（空数组=空集合）。
   * 旧草稿的字符串值对 identity =/≠ 仍按单元素集合兼容。
   */
  value: string | number | boolean | string[];
}

export interface CountCondition {
  kind: 'Count';
  set: EntityExpr;
  op: CompareOp;
  value: number;
}

export interface RelationCondition {
  kind: 'Relation';
  relation: RelationKind;
  left: EntityExpr;
  right: EntityExpr;
}

export interface StreakCondition {
  kind: 'Streak';
  event: EventKind;
  mode: 'consecutive' | 'cumulative';
  op: CompareOp;
  value: number;
}

export type Condition =
  | ExistenceCondition
  | PropertyCondition
  | CountCondition
  | RelationCondition
  | StreakCondition;

export interface EventTrigger {
  event: EventKind;
  /** 可选事件参数过滤。 */
  observerId?: string;
  legal?: boolean;
  guestId?: string;
}

export type SubjectSelector =
  | {
      kind: 'type';
      type?: ObjectType;
      identity?: IdentityToken;
      alsoIdentity?: IdentityToken;
      excludeIdentity?: IdentityToken;
      seated?: 'seated' | 'unseated';
    }
  | { kind: 'id'; id: string }
  | { kind: 'eventSubject' }
  | { kind: 'provenMaster' };

export interface TokenTarget {
  kind: 'token';
  value: TextToken;
}

export interface ActionDef {
  kind: ActionKind;
  polarity?: 'add' | 'remove';
  /** Belong / SeatAt / Follow / Face / Display / Raise 的目标表达式。 */
  target?: EntityExpr | TokenTarget;
  /** Become 的身份；Raise 无参数; Ring 无参数。 */
  identity?: IdentityToken;
  /** 仅灰色规则可用：成功离席时签发合法离席记录并派发“合法离席”。 */
  signLegalLeave?: boolean;
}

export interface RuleDef {
  id: string;
  ownerKind: 'player' | 'gray';
  label?: string;
  trigger?: EventTrigger;
  subject: SubjectSelector;
  conditions: Condition[];
  exception?: Condition | null;
  action: ActionDef;
  /** 灰色 G：证明成立后由系统启用。 */
  autoActivateOnProof?: boolean;
}

export type PlayerRuleSlots = [RuleDef | null, RuleDef | null, RuleDef | null, RuleDef | null];

/* ------------------------------------------------------------------ */
/* 输入、事件、追踪、快照                                              */
/* ------------------------------------------------------------------ */

export type InputRecord =
  | {
      command: 'ring' | 'silentOpen';
      rules: (RuleDef | null)[];
      activateGray: string[];
      grantUnlocks: string[];
    }
  | { command: 'focus'; targetId: string | null }
  | { command: 'manualLeave'; guestId: string; seatId: string };

export interface RunCommand {
  kind: 'ring' | 'silentOpen' | 'focus' | 'manualLeave';
  /** ring / silentOpen：提交的四个槽（可含 null）；省略表示沿用当前规则。 */
  rules?: (RuleDef | null)[];
  activateGray?: string[];
  grantUnlocks?: string[];
  targetId?: string | null;
  guestId?: string;
  seatId?: string;
}

export interface EventInstance {
  serial: number;
  type: EventKind;
  sourceRuleId: string;
  sourceKind: 'input' | 'rule' | 'system';
  subjectId?: string;
  targetId?: string;
  guestId?: string;
  seatId?: string;
  cupId?: string;
  legal?: boolean;
  signerRuleId?: string;
  members?: string[];
  /** 明确记录产生该事件的规则触发实例（fireId），不靠日志顺序猜。 */
  sourceFireIds?: string[];
}

export interface TraceFire {
  /** 本步内唯一的触发实例 ID，用于关联 producedEventIds。 */
  fireId?: string;
  /** 触发该规则绑定的事件 serial（复查步为 null）。 */
  eventId?: number | null;
  /** 该触发实例实际产生的后继事件 serial（去重、排序）。 */
  producedEventIds?: number[];
  ruleId: string;
  binding: Record<string, string>;
  action: ActionKind;
  status: 'proposed' | 'noop' | 'ambiguous' | 'skipped';
  targetIds?: string[];
  target?: string;
  reason?: string;
  /** 动作提案在原子提交阶段的最终结果（不是仅凭规则匹配推断）。 */
  outcome?: 'accepted' | 'rejected' | 'noop' | 'ambiguous' | 'skipped';
  rejectionReason?: string;
  events?: string[];
  graySource?: boolean;
}

export interface TraceMiss {
  ruleId: string;
  reason: string;
  subjectId?: string;
  binding?: Record<string, string>;
}

/** 执行期条件真值明细：每条绑定每个条件是否通过（例外以 passed=是否命中记录）。 */
export interface ConditionCheck {
  eventId: number | null;
  ruleId: string;
  subjectId: string;
  binding: Record<string, string>;
  index: number | 'exception';
  kind: string;
  summary: string;
  passed: boolean;
}

export interface StepTrace {
  step: number;
  kind: 'event' | 'review';
  event: EventInstance | null;
  eventId: number | null;
  fires: TraceFire[];
  misses: TraceMiss[];
  conditionChecks: ConditionCheck[];
  conflictsTouched: string[];
  eventsDispatched: EventInstance[];
  diff: string[];
  goalBefore: { completion: number; resolvedSeats: string[] };
  goal: { completion: number; resolvedSeats: string[] };
  triggerLocksAdded: string[];
  triggerLocksRemoved: string[];
}

export interface EventLogEntry {
  step: number;
  direction: 'popped' | 'dispatched';
  eventId: number;
  type: EventKind;
  sourceRuleId: string;
  sourceFireIds?: string[];
  subjectId?: string;
  targetId?: string;
  legal?: boolean;
  members?: string[];
}

export interface Snapshot {
  snapshotId: string;
  parentId: string | null;
  branchId: string;
  round: number;
  world: WorldState;
  activePlayerRules: (RuleDef | null)[];
  activeGrayRules: string[];
  triggerLocks: string[];
  evidenceAtInput: EvidenceSlot | null;
  unlocks: string[];
  seed: number;
  version: number;
  goal: GoalState;
  resultHash: string;
  inputRecord: InputRecord | null;
  eventLog: EventLogEntry[];
  trace: StepTrace[];
  /** 时间线元数据，不参与 ResultHash。 */
  children: string[];
}

export interface SimulationAbort {
  code:
    | 'StepLimitExceeded'
    | 'BindingLimitExceeded'
    | 'QueueLimitExceeded'
    | 'ExactStateCycle'
    | 'CounterOverflow';
  message: string;
  limit?: number;
  steps: number;
  cause?: string;
  lastEvent?: string | null;
}

export interface ValidationIssue {
  code: string;
  message: string;
  ruleId?: string;
  path?: string;
}

export interface AbortOutcome {
  ok: false;
  phase: 'simulation';
  abort: SimulationAbort;
  trace: StepTrace[];
  baseSnapshot: Snapshot;
}

export interface ValidationOutcome {
  ok: false;
  phase: 'validation';
  errors: ValidationIssue[];
  baseSnapshot: Snapshot;
}

export interface SuccessOutcome {
  ok: true;
  snapshot: Snapshot;
  trace: StepTrace[];
  steps: number;
  unchanged?: boolean;
}

export type RunOutcome = SuccessOutcome | AbortOutcome | ValidationOutcome;

/**
 * 《谜向》跨引擎可重放测试夹具：版本化 JSON 结构（TS 侧类型定义）。
 * 该文件只描述数据形状，不参与判定；生成器与独立重放校验器都按这里约定的字段读写。
 */
import type {
  EvidenceSlot,
  EventKind,
  EventInstance,
  RuleDef,
  RunCommand,
  SimulationLimits,
  StepTrace,
  TraceFire,
} from '../src/index.ts';

export const FIXTURE_SCHEMA = 'mixiang.cross-engine.replay-suite';
export const FIXTURE_SCHEMA_VERSION = 1;
export const FIXTURE_RELATIVE_PATH = 'test/fixtures/cross-engine/v1/replay-suite.json';

export type ReplayOperation =
  | {
      op: 'ring' | 'silentOpen';
      rules: (RuleDef | null)[];
      activateGray: string[];
      grantUnlocks: string[];
    }
  | { op: 'focus'; targetId: string | null }
  | { op: 'manualLeave'; guestId: string; seatId: string }
  | {
      op: 'retainEvidence';
      evidence: {
        objectId: string;
        conflictType?: 'Ownerless';
        visiblePhenomenon?: string;
        sourceSnapshotId?: string;
      };
    }
  | { op: 'clearEvidence' }
  | { op: 'backtrack'; toSnapshot: string };

export interface CupPoseExpectation {
  raised: boolean;
  anomaly: boolean;
  hoverWeight: number;
  owner: string | null;
  seatId: string | null;
  occupant: string | null;
  phaseLabel: string;
  /** 落碟基准位姿（非动画中间帧）：nodes.json rest + 举杯 y+0.385，cup.06 未举起时去倾斜。 */
  basePosition: number[];
  baseQuaternion: number[];
}

export interface TraceFireSummary {
  ruleId: string;
  status: TraceFire['status'];
  outcome?: TraceFire['outcome'];
  rejectionReason?: string;
  targetIds?: string[];
}

export interface TraceStepSummary {
  step: number;
  kind: StepTrace['kind'];
  event: { serial: number; type: EventKind; sourceRuleId: string } | null;
  eventId: number | null;
  goalCompletion: number;
  resolvedSeats: string[];
  fires: TraceFireSummary[];
  misses: Array<{ ruleId: string; reason: string; subjectId?: string }>;
}

export interface ExpectedState {
  ok: true;
  snapshotId: string;
  parentId: string | null;
  branchId: string;
  round: number;
  seed: number;
  version: number;
  resultHash: string;
  goal: {
    completion: number;
    resolvedSeats: string[];
    seatStatus: Record<string, {
      seatId: string;
      resolved: boolean;
      via: 'Fulfillment' | 'LegalLeave' | null;
      reason: string;
      blockedBy: string[];
      guestId: string | null;
      cupId: string | null;
    }>;
  };
  counts: {
    traceSteps: number;
    eventLogEntries: number;
    /** 按 trace 消费的事件计数（含输入源事件，如玩家敲钟的 system.ringInput）。 */
    popped: Record<EventKind, number>;
    /** 按 eventLog.direction=dispatched 的事件计数（由系统/规则新派发；输入源初始事件不计入）。 */
    dispatched: Record<EventKind, number>;
    raiseRecords: number;
    legalLeaves: number;
    anomalies: number;
    conflicts: number;
    bellRoundRingCount: number;
    bellTotalRingCount: number;
  };
  seats: {
    seatedAt: Record<string, string>;
    occupants: Record<string, string[]>;
  };
  relations: {
    belongs: Record<string, string>;
    seatedAt: Record<string, string>;
    follows: Record<string, string>;
    facing: Record<string, string>;
    observes: Record<string, string>;
    reflects: Record<string, string>;
    corresponds: Record<string, string[]>;
  };
  identities: Record<string, string[]>;
  raised: Record<string, boolean>;
  proof: {
    tags: Record<string, { tie?: true; follow?: true; reflection?: true }>;
    ledger: string[];
  };
  ruleState: {
    activePlayerRuleSlots: Array<string | null>;
    activeGrayRules: string[];
    triggerLocks: string[];
    unlocks: string[];
    focusId: string | null;
  };
  worldStats: {
    raiseRecords: Array<{ guestId: string; seatId: string; cupId: string }>;
    legalLeaves: Array<{ seatId: string; guestId: string; issuerRuleId: string }>;
    eventCounts: Record<string, number>;
    streaks: Record<string, number>;
    cumulative: Record<string, number>;
  };
  events: {
    /** 按真实派发/创建顺序排列的完整 EventInstance（含 serial、来源、成员、合法离席签发者）。 */
    dispatched: EventInstance[];
    /** 按消费顺序排列的已弹出事件（trace 中每个事件步一条；复查步不在其中）。 */
    popped: Array<{ step: number; serial: number; type: EventKind; sourceRuleId: string }>;
    /** 每个推演步的因果摘要（事件、计分、fire 结果与 miss 原因）。 */
    trace: TraceStepSummary[];
  };
  anomalies: Array<Record<string, unknown>>;
  conflicts: Array<Record<string, unknown>>;
  /** 六只杯子的逻辑状态与关键基准位姿（跨引擎比对全部六杯）。 */
  cupPoses: Record<string, CupPoseExpectation>;
  chapter: {
    stageId: string;
    stageIndex: number;
    stepsTotal: number;
    steps: Array<{ index: number; label: string; state: 'done' | 'current' | 'upcoming' }>;
    milestones: Record<string, boolean>;
    evidenceCupId: string | null;
    proofOwnerId: string | null;
    sandboxComplete: boolean;
    storyEnding: boolean;
    endingAchieved: boolean;
    dangerousCompletion: boolean;
    warnings: string[];
    endingText: string[];
    presentation: {
      phase: 'mist' | 'cloud' | 'overlap';
      phaseLabel: string;
      mist: number;
      cloud: number;
      overlap: number;
      reasons: string[];
      evidenceHeld: { objectId: string; label: string } | null;
    };
  };
  evidence: EvidenceSlot | null;
}

export interface FixtureStep {
  /** 1 起始的操作序号（同一案例内）。 */
  step: number;
  operation: ReplayOperation;
  expect: ExpectedState;
}

export interface FixtureCase {
  id: string;
  title: string;
  description: string;
  covers: string[];
  steps: FixtureStep[];
}

export interface ReplayFixture {
  schema: typeof FIXTURE_SCHEMA;
  schemaVersion: typeof FIXTURE_SCHEMA_VERSION;
  title: string;
  generator: {
    command: string;
    source: string;
    note: string;
  };
  engineConfig: {
    version: number;
    seed: number;
    limits: SimulationLimits;
    grayRules: Record<string, RuleDef>;
    vocabulary: Record<string, readonly string[]>;
    eventPriority: Record<string, number>;
  };
  tolerances: {
    cupPosePosition: number;
    cupPoseQuaternion: number;
    note: string;
  };
  poseConstants: {
    raiseLift: number;
    anomalyLift: number;
    anomalyBob: number;
    anomalySwayX: number;
    anomalySwayZ: number;
    cup06RestY: number;
  };
  /** 完整 S0 世界数据；C# 可直接重建初态并与 initialState 比对。 */
  initialWorld: Record<string, unknown>;
  /** S0 的完整预期投影（无操作时的初态）。 */
  initialState: ExpectedState;
  cases: FixtureCase[];
}

/** 仅用于类型校验：操作可直接转成引擎 RunCommand。 */
export type OperationAsCommand = RunCommand;

/**
 * 把真实引擎当前状态投影为跨引擎可字段级比对的预期结构。
 * 生成器与独立重放校验器共用这个只读观察器：它不执行规则、不写时间线，也不含任何预期常量。
 */
import { readFileSync } from 'node:fs';
import {
  EVENT_KINDS,
  cloneJson,
  deriveChapterState,
  type RuleEngine,
} from '../src/index.ts';
import type {
  EventInstance,
  EventKind,
  StepTrace,
  TraceFire,
} from '../src/index.ts';
import type {
  CupPoseExpectation,
  ExpectedState,
  TraceFireSummary,
  TraceStepSummary,
} from './schema.ts';
// @ts-expect-error - 浏览器无构建纯 JS 模块，与 Node 同步测试/生成器共用同一份位姿实现
import * as core from '../editor/public/three3d-core.js';

const MANIFEST = JSON.parse(
  readFileSync(new URL('../editor/public/runtime/nodes.json', import.meta.url), 'utf8'),
) as unknown;
const CUP_IDS: string[] = [...core.CUP_IDS];
const MANIFEST_INDEX = core.indexManifest(MANIFEST) as Record<string, unknown>;

export const POSE_CONSTANTS = {
  raiseLift: Number(core.RAISE_LIFT),
  anomalyLift: Number(core.ANOMALY_LIFT),
  anomalyBob: Number(core.ANOMALY_BOB),
  anomalySwayX: Number(core.ANOMALY_SWAY_X),
  anomalySwayZ: Number(core.ANOMALY_SWAY_Z),
  cup06RestY: Number((MANIFEST_INDEX['cup.06'] as { rest: number[] }).rest[1]),
};

function summarizeFire(fire: TraceFire): TraceFireSummary {
  const out: TraceFireSummary = { ruleId: fire.ruleId, status: fire.status };
  if (fire.outcome !== undefined) out.outcome = fire.outcome;
  if (fire.rejectionReason !== undefined) out.rejectionReason = fire.rejectionReason;
  if (fire.targetIds !== undefined) out.targetIds = [...fire.targetIds];
  return out;
}

function summarizeTraceStep(step: StepTrace): TraceStepSummary {
  return {
    step: step.step,
    kind: step.kind,
    event: step.event
      ? {
          serial: step.event.serial,
          type: step.event.type,
          sourceRuleId: step.event.sourceRuleId,
        }
      : null,
    eventId: step.eventId,
    goalCompletion: step.goal.completion,
    resolvedSeats: [...step.goal.resolvedSeats],
    fires: step.fires.map(summarizeFire),
    misses: step.misses.map((m) => {
      const out: { ruleId: string; reason: string; subjectId?: string } = {
        ruleId: m.ruleId,
        reason: m.reason,
      };
      if (m.subjectId !== undefined) out.subjectId = m.subjectId;
      return out;
    }),
  };
}

export function projectCupPoses(engine: RuleEngine): Record<string, CupPoseExpectation> {
  const snapshot = engine.getCurrent();
  const world = snapshot.world;
  const poses: Record<string, CupPoseExpectation> = {};
  for (const id of CUP_IDS) {
    const desc = core.describeWorldCup(world, snapshot.round, id);
    const base = core.computeBasePose(MANIFEST_INDEX, id, desc.raised) as {
      position: number[];
      quaternion: number[];
    };
    poses[id] = {
      raised: Boolean(desc.raised),
      anomaly: Boolean(desc.anomaly),
      hoverWeight: desc.anomaly ? 1 : 0,
      owner: desc.owner ?? null,
      seatId: desc.seatId ?? null,
      occupant: desc.occupant ?? null,
      phaseLabel: String(core.cupPhaseLabel(desc)),
      basePosition: [...base.position],
      baseQuaternion: [...base.quaternion],
    };
  }
  return poses;
}

export function projectState(engine: RuleEngine): ExpectedState {
  const snapshot = engine.getCurrent();
  const world = snapshot.world;
  const trace = snapshot.trace;

  const dispatched = {} as Record<EventKind, number>;
  const poppedCounts = {} as Record<EventKind, number>;
  for (const kind of EVENT_KINDS) {
    dispatched[kind] = snapshot.eventLog.filter(
      (e) => e.direction === 'dispatched' && e.type === kind,
    ).length;
    poppedCounts[kind] = trace.filter((step) => step.event?.type === kind).length;
  }

  const eventsDispatched: EventInstance[] = [];
  for (const step of trace) {
    for (const ev of step.eventsDispatched) eventsDispatched.push(ev);
  }

  const popped = trace
    .filter((step) => step.event !== null)
    .map((step) => ({
      step: step.step,
      serial: step.event!.serial,
      type: step.event!.type,
      sourceRuleId: step.event!.sourceRuleId,
    }));

  const identities: Record<string, string[]> = {};
  for (const id of Object.keys(world.objects).sort()) {
    const ids = world.objects[id].identities;
    if (ids.length > 0) identities[id] = [...ids];
  }

  const raised: Record<string, boolean> = {};
  for (const id of CUP_IDS) raised[id] = Boolean(world.objects[id]?.raised);

  const seatIds = Array.from(
    new Set([
      ...world.ringOrder,
      ...Object.values(world.objects).filter((o) => o.type === 'Seat').map((o) => o.id),
    ]),
  ).sort();
  const occupants: Record<string, string[]> = {};
  for (const seatId of seatIds) {
    occupants[seatId] = Object.keys(world.relations.seatedAt)
      .filter((guestId) => world.relations.seatedAt[guestId] === seatId)
      .sort();
  }

  const chapter = deriveChapterState(engine);
  const bell = world.objects['bell.01'];
  const state: ExpectedState = {
    ok: true,
    snapshotId: snapshot.snapshotId,
    parentId: snapshot.parentId,
    branchId: snapshot.branchId,
    round: snapshot.round,
    seed: snapshot.seed,
    version: snapshot.version,
    resultHash: snapshot.resultHash,
    goal: cloneJson(snapshot.goal),
    counts: {
      traceSteps: trace.length,
      eventLogEntries: snapshot.eventLog.length,
      popped: poppedCounts,
      dispatched,
      raiseRecords: world.roundStats.raiseRecords.length,
      legalLeaves: world.roundStats.legalLeaves.length,
      anomalies: world.anomalies.length,
      conflicts: world.conflicts.length,
      bellRoundRingCount: bell?.roundRingCount ?? 0,
      bellTotalRingCount: bell?.totalRingCount ?? 0,
    },
    seats: {
      seatedAt: cloneJson(world.relations.seatedAt),
      occupants,
    },
    relations: cloneJson(world.relations),
    identities,
    raised,
    proof: {
      tags: cloneJson(world.proofTags),
      ledger: [...world.proofLedger],
    },
    ruleState: {
      activePlayerRuleSlots: snapshot.activePlayerRules.map((r) => (r ? r.id : null)),
      activeGrayRules: [...snapshot.activeGrayRules],
      triggerLocks: [...snapshot.triggerLocks],
      unlocks: [...snapshot.unlocks],
      focusId: world.focusId,
    },
    worldStats: cloneJson(world.roundStats),
    events: {
      dispatched: cloneJson(eventsDispatched),
      popped,
      trace: trace.map(summarizeTraceStep),
    },
    anomalies: cloneJson(world.anomalies) as Array<Record<string, unknown>>,
    conflicts: cloneJson(world.conflicts) as Array<Record<string, unknown>>,
    cupPoses: projectCupPoses(engine),
    chapter: {
      stageId: chapter.stageId,
      stageIndex: chapter.stageIndex,
      stepsTotal: chapter.stepsTotal,
      steps: cloneJson(chapter.steps),
      milestones: cloneJson(chapter.milestones) as unknown as Record<string, boolean>,
      evidenceCupId: chapter.evidenceCupId,
      proofOwnerId: chapter.proofOwnerId,
      sandboxComplete: chapter.sandboxComplete,
      storyEnding: chapter.storyEnding,
      endingAchieved: chapter.endingAchieved,
      dangerousCompletion: chapter.dangerousCompletion,
      warnings: [...chapter.warnings],
      endingText: [...chapter.endingText],
      presentation: cloneJson(chapter.presentation),
    },
    evidence: engine.getEvidence(),
  };
  // JSON 往返规范化为夹具中实际存在的字段形状，去掉 undefined 等非 JSON 值。
  return cloneJson(state);
}

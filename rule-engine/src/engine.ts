import { cloneJson, deepFreeze, sortedUnique } from './canonical.ts';
import { GRAY_RULES, validateDraft, validateRule } from './rules.ts';
import {
  computeResultHash,
  simulateRun,
  type SimCore,
  type SimOutcome,
  type SimulationEnv,
  type SimulationLimits,
} from './simulation.ts';
import type {
  EvidenceSlot,
  InputRecord,
  RuleDef,
  RunCommand,
  RunOutcome,
  SimulationAbort,
  Snapshot,
  StepTrace,
  ValidationIssue,
} from './types.ts';
import { computeGoal, createInitialWorld } from './world.ts';

export interface EngineOptions {
  grayRules?: Record<string, RuleDef>;
  seed?: number;
  version?: number;
  limits?: Partial<SimulationLimits>;
  rootWorld?: ReturnType<typeof createInitialWorld>;
  initialUnlocks?: string[];
  initialPlayerRules?: (RuleDef | null)[];
}

export interface EvidenceInput {
  objectId: string;
  conflictType?: 'Ownerless';
  visiblePhenomenon?: string;
  sourceSnapshotId?: string;
}

export type EvidenceOutcome =
  | { ok: true; evidence: EvidenceSlot }
  | { ok: false; code: string; message: string };

export interface ReplayTransitionResult {
  ok: boolean;
  match: boolean;
  replayedHash?: string;
  expectedHash: string;
  abort?: SimulationAbort;
}

export type PreviewOutcome =
  | {
      ok: true;
      baseSnapshot: Snapshot;
      core: SimCore;
      trace: StepTrace[];
      evidenceAtInput: EvidenceSlot | null;
      unchanged?: boolean;
    }
  | { ok: false; phase: 'validation'; errors: ValidationIssue[]; baseSnapshot: Snapshot }
  | { ok: false; phase: 'simulation'; abort: SimulationAbort; trace: StepTrace[]; baseSnapshot: Snapshot };

type PreparedCommand =
  | { ok: true; base: Snapshot; inputRecord: InputRecord; unchanged?: boolean }
  | { ok: false; phase: 'validation'; errors: ValidationIssue[]; baseSnapshot: Snapshot };

export interface ReplayPathResult {
  ok: boolean;
  match: boolean;
  hashes: string[];
  expectedHashes: string[];
  mismatchAt?: string;
  abort?: SimulationAbort;
}

const DEFAULT_LIMITS: SimulationLimits = {
  maxSteps: 64,
  maxBindingsPerRule: 32,
  maxQueue: 128,
};

const KNOWN_UNLOCKS = new Set(['become:Nonexistent']);

export class RuleEngine {
  readonly timeline = new Map<string, Snapshot>();
  readonly grayRules: Record<string, RuleDef>;
  readonly limits: SimulationLimits;
  readonly seed: number;
  readonly version: number;
  private currentSnapshotId: string;
  private snapshotSeq = 0;
  private evidenceSlot: EvidenceSlot | null = null;

  constructor(options: EngineOptions = {}) {
    this.grayRules = { ...GRAY_RULES, ...(options.grayRules ?? {}) };
    this.limits = { ...DEFAULT_LIMITS, ...(options.limits ?? {}) };
    this.seed = options.seed ?? 20261229;
    this.version = options.version ?? 1;

    const world = options.rootWorld ? cloneJson(options.rootWorld) : createInitialWorld();
    const activePlayerRules = padSlots(options.initialPlayerRules ?? []);
    const activeGrayRules: string[] = [];
    const unlocks = sortedUnique(options.initialUnlocks ?? []);
    const triggerLocks: string[] = [];
    const goal = computeGoal(world, activeGrayRules);
    const resultHash = computeResultHash({
      version: this.version,
      seed: this.seed,
      round: 0,
      world,
      activePlayerRules,
      activeGrayRules,
      triggerLocks,
      evidenceAtInput: null,
      unlocks,
      goal,
    });
    const root: Snapshot = {
      snapshotId: 'snap.0000',
      parentId: null,
      branchId: 'main',
      round: 0,
      world: deepFreeze(world),
      activePlayerRules: deepFreeze(activePlayerRules),
      activeGrayRules: deepFreeze(activeGrayRules),
      triggerLocks: deepFreeze(triggerLocks),
      evidenceAtInput: null,
      unlocks: deepFreeze(unlocks),
      seed: this.seed,
      version: this.version,
      goal: deepFreeze(goal),
      resultHash,
      inputRecord: null,
      eventLog: [],
      trace: [],
      children: [],
    };
    this.timeline.set(root.snapshotId, root);
    this.currentSnapshotId = root.snapshotId;
  }

  get currentId(): string {
    return this.currentSnapshotId;
  }

  getCurrent(): Snapshot {
    return this.timeline.get(this.currentSnapshotId)!;
  }

  getSnapshot(snapshotId: string): Snapshot | undefined {
    return this.timeline.get(snapshotId);
  }

  private makeEnv(): SimulationEnv {
    return {
      grayRules: this.grayRules,
      limits: this.limits,
      version: this.version,
      seed: this.seed,
      evidenceSourceExists: (id) => this.timeline.has(id),
    };
  }

  /* --------------------------- 异常保留槽 --------------------------- */

  getEvidence(): EvidenceSlot | null {
    return this.evidenceSlot ? cloneJson(this.evidenceSlot) : null;
  }

  retainEvidence(input: EvidenceInput, opts: { confirmReplace?: boolean } = {}): EvidenceOutcome {
    if (this.evidenceSlot && !opts.confirmReplace) {
      return {
        ok: false,
        code: 'EVIDENCE_REPLACE_CONFIRM',
        message: '异常保留槽已有证据；替换需显式确认',
      };
    }
    const sourceId = input.sourceSnapshotId ?? this.currentSnapshotId;
    const source = this.timeline.get(sourceId);
    if (!source) {
      return { ok: false, code: 'EVIDENCE_SOURCE_MISSING', message: `来源快照不存在：${sourceId}` };
    }
    const obj = source.world.objects[input.objectId];
    if (!obj || !obj.exists) {
      return { ok: false, code: 'EVIDENCE_OBJECT_MISSING', message: `对象不存在：${input.objectId}` };
    }
    const evidence: EvidenceSlot = {
      sourceSnapshotId: sourceId,
      objectId: input.objectId,
      conflictType: input.conflictType ?? 'Ownerless',
      visiblePhenomenon: input.visiblePhenomenon ?? '悬空',
      version: this.version,
      retainedAtRound: source.round,
    };
    this.evidenceSlot = evidence;
    return { ok: true, evidence: cloneJson(evidence) };
  }

  clearEvidence(): { ok: true; cleared: boolean } {
    const cleared = this.evidenceSlot !== null;
    this.evidenceSlot = null;
    return { ok: true, cleared };
  }

  replaceEvidence(input: EvidenceInput): EvidenceOutcome {
    return this.retainEvidence(input, { confirmReplace: true });
  }

  /* ------------------------------ 回溯 ------------------------------ */

  backtrack(snapshotId: string): { ok: true; snapshot: Snapshot } | { ok: false; error: string } {
    const snap = this.timeline.get(snapshotId);
    if (!snap) return { ok: false, error: `快照不存在：${snapshotId}` };
    this.currentSnapshotId = snapshotId;
    return { ok: true, snapshot: snap };
  }

  /* ------------------------------ 提交 ------------------------------ */

  /** 校验并把 RunCommand 规范化为引擎输入；submit 与无副作用 preview 共用，避免两套判定。 */
  private prepareCommand(command: RunCommand): PreparedCommand {
    const base = this.getCurrent();
    const validationErrors: ValidationIssue[] = [];
    const activateGray = sortedUnique(command.activateGray ?? []);
    const grantUnlocks = sortedUnique(command.grantUnlocks ?? []);
    for (const gid of activateGray) {
      if (!this.grayRules[gid]) {
        validationErrors.push({ code: 'UNKNOWN_GRAY_RULE', message: `未知灰色规则：${gid}` });
      }
    }
    for (const u of grantUnlocks) {
      if (!KNOWN_UNLOCKS.has(u)) {
        validationErrors.push({ code: 'UNKNOWN_UNLOCK', message: `未知解锁令牌：${u}` });
      }
    }
    const effectiveUnlocks = sortedUnique([...base.unlocks, ...grantUnlocks]);

    if (command.kind === 'ring' || command.kind === 'silentOpen') {
      let rules: (RuleDef | null)[];
      if (command.rules !== undefined) {
        if (!Array.isArray(command.rules)) {
          validationErrors.push({
            code: 'INVALID_RULE',
            message: '规则槽必须是数组（最多 4 条），null/非数组草稿不会提交',
            path: 'rules',
          });
          rules = padSlots([]);
        } else {
          validationErrors.push(
            ...validateDraft(command.rules, { world: base.world, unlocks: effectiveUnlocks }),
          );
          rules = padSlots(command.rules);
        }
      } else {
        rules = padSlots(cloneJson(base.activePlayerRules) as (RuleDef | null)[]);
      }
      if (validationErrors.length > 0) {
        return { ok: false, phase: 'validation', errors: validationErrors, baseSnapshot: base };
      }
      return {
        ok: true,
        base,
        inputRecord: { command: command.kind, rules, activateGray, grantUnlocks },
      };
    }

    if (command.kind === 'focus') {
      if (command.targetId === undefined) {
        validationErrors.push({ code: 'INVALID_FOCUS_TARGET', message: '焦点输入必须提供 targetId（可为 null）' });
      } else if (command.targetId !== null) {
        const target = base.world.objects[command.targetId];
        if (!target || !target.exists || target.type === 'Banquet') {
          validationErrors.push({ code: 'INVALID_FOCUS_TARGET', message: `不能注视目标：${command.targetId}` });
        }
      }
      if (validationErrors.length > 0) {
        return { ok: false, phase: 'validation', errors: validationErrors, baseSnapshot: base };
      }
      if (command.targetId === base.world.focusId) {
        return { ok: true, base, inputRecord: { command: 'focus', targetId: command.targetId! }, unchanged: true };
      }
      return { ok: true, base, inputRecord: { command: 'focus', targetId: command.targetId! } };
    }

    if (command.kind === 'manualLeave') {
      if (!command.guestId || !command.seatId) {
        validationErrors.push({ code: 'INVALID_LEAVE', message: '手动离开必须提供 guestId 与 seatId' });
      } else if (base.world.relations.seatedAt[command.guestId] !== command.seatId) {
        validationErrors.push({
          code: 'NOT_SEATED',
          message: `${command.guestId} 当前并未入席 ${command.seatId}`,
        });
      }
      if (validationErrors.length > 0) {
        return { ok: false, phase: 'validation', errors: validationErrors, baseSnapshot: base };
      }
      return {
        ok: true,
        base,
        inputRecord: { command: 'manualLeave', guestId: command.guestId, seatId: command.seatId },
      };
    }

    validationErrors.push({ code: 'UNKNOWN_COMMAND', message: `未知输入类型：${String(command.kind)}` });
    return { ok: false, phase: 'validation', errors: validationErrors, baseSnapshot: base };
  }

  submit(command: RunCommand): RunOutcome {
    const prepared = this.prepareCommand(command);
    if (!prepared.ok) {
      return { ok: false, phase: 'validation', errors: prepared.errors, baseSnapshot: prepared.baseSnapshot };
    }
    if (prepared.unchanged) {
      return { ok: true, snapshot: prepared.base, trace: [], steps: 0, unchanged: true };
    }
    return this.executeAndCommit(prepared.base, prepared.inputRecord);
  }

  /**
   * 无副作用预演：与 submit 共用校验、输入规范化与真实模拟器，但不写时间线、不移动当前快照、
   * 不改异常槽或分支；返回的 core/trace 用于 UI 展示差异。
   */
  preview(command: RunCommand): PreviewOutcome {
    const prepared = this.prepareCommand(command);
    if (!prepared.ok) {
      return { ok: false, phase: 'validation', errors: prepared.errors, baseSnapshot: prepared.baseSnapshot };
    }
    const base = prepared.base;
    const evidenceAtInput = this.evidenceSlot ? cloneJson(this.evidenceSlot) : null;
    if (prepared.unchanged) {
      const core: SimCore = {
        world: cloneJson(base.world),
        round: base.round,
        activePlayerRules: cloneJson(base.activePlayerRules) as (RuleDef | null)[],
        activeGrayRules: [...base.activeGrayRules],
        triggerLocks: [...base.triggerLocks],
        unlocks: [...base.unlocks],
        goal: cloneJson(base.goal),
        resultHash: base.resultHash,
        trace: [],
        eventLog: [],
      };
      return { ok: true, baseSnapshot: base, core, trace: [], evidenceAtInput, unchanged: true };
    }
    const out = simulateRun(base, prepared.inputRecord, this.evidenceSlot, this.makeEnv());
    if (!out.ok) {
      return { ok: false, phase: 'simulation', abort: out.abort, trace: out.trace, baseSnapshot: base };
    }
    const core = cloneJson(out.core);
    return {
      ok: true,
      baseSnapshot: base,
      core,
      trace: core.trace,
      evidenceAtInput: evidenceAtInput ? cloneJson(evidenceAtInput) : null,
    };
  }

  private executeAndCommit(base: Snapshot, inputRecord: InputRecord): RunOutcome {
    const out = simulateRun(base, inputRecord, this.evidenceSlot, this.makeEnv());
    if (!out.ok) {
      return { ok: false, phase: 'simulation', abort: out.abort, trace: out.trace, baseSnapshot: base };
    }
    const core = out.core;
    const snapshotId = `snap.${String(++this.snapshotSeq).padStart(4, '0')}`;
    // 线性延伸继承当前分支；一旦从已有子节点的快照分叉，就以新分叉根快照 ID 作为全局唯一 branchId。
    const branchId = base.children.length === 0 ? base.branchId : `branch:${snapshotId}`;
    const snapshot: Snapshot = {
      snapshotId,
      parentId: base.snapshotId,
      branchId,
      round: core.round,
      world: deepFreeze(cloneJson(core.world)),
      activePlayerRules: deepFreeze(cloneJson(core.activePlayerRules)),
      activeGrayRules: deepFreeze([...core.activeGrayRules]),
      triggerLocks: deepFreeze([...core.triggerLocks]),
      evidenceAtInput: deepFreeze(this.evidenceSlot ? cloneJson(this.evidenceSlot) : null),
      unlocks: deepFreeze([...core.unlocks]),
      seed: this.seed,
      version: this.version,
      goal: deepFreeze(cloneJson(core.goal)),
      resultHash: core.resultHash,
      inputRecord: deepFreeze(cloneJson(inputRecord)),
      eventLog: deepFreeze(cloneJson(core.eventLog)),
      trace: deepFreeze(cloneJson(core.trace)),
      children: [],
    };
    this.timeline.set(snapshotId, snapshot);
    base.children.push(snapshotId);
    this.currentSnapshotId = snapshotId;
    return { ok: true, snapshot, trace: snapshot.trace, steps: snapshot.trace.length };
  }

  /* ------------------------------ 回放 ------------------------------ */

  /** 以某快照为基座，直接重放一条输入并返回模拟结果（不写时间线）。 */
  simulateFrom(snapshotId: string, input: InputRecord, evidenceAtInput?: EvidenceSlot | null): SimOutcome {
    const base = this.timeline.get(snapshotId);
    if (!base) {
      return {
        ok: false,
        abort: { code: 'StepLimitExceeded', message: `快照不存在：${snapshotId}`, steps: 0 },
        trace: [],
      };
    }
    const ev = evidenceAtInput === undefined ? this.evidenceSlot : evidenceAtInput;
    return simulateRun(base, input, ev, this.makeEnv());
  }

  replayTransition(parentId: string, childId: string): ReplayTransitionResult {
    const child = this.timeline.get(childId);
    if (!child) return { ok: false, match: false, expectedHash: '', abort: { code: 'StepLimitExceeded', message: `快照不存在：${childId}`, steps: 0 } };
    if (!child.inputRecord) {
      return { ok: true, match: true, replayedHash: child.resultHash, expectedHash: child.resultHash };
    }
    const out = this.simulateFrom(parentId, child.inputRecord, child.evidenceAtInput);
    const parent = this.timeline.get(parentId);
    if (!parent || child.parentId !== parentId) {
      return {
        ok: false,
        match: false,
        expectedHash: child.resultHash,
        abort: { code: 'StepLimitExceeded', message: '父子关系不匹配', steps: 0 },
      };
    }
    if (!out.ok) {
      return { ok: false, match: false, expectedHash: child.resultHash, abort: out.abort };
    }
    return {
      ok: true,
      match: out.core.resultHash === child.resultHash,
      replayedHash: out.core.resultHash,
      expectedHash: child.resultHash,
    };
  }

  replayTo(snapshotId: string): ReplayPathResult {
    const target = this.timeline.get(snapshotId);
    if (!target) {
      return {
        ok: false,
        match: false,
        hashes: [],
        expectedHashes: [],
        mismatchAt: snapshotId,
      };
    }
    const path: Snapshot[] = [];
    let cursor: Snapshot | undefined = target;
    while (cursor) {
      path.push(cursor);
      cursor = cursor.parentId ? this.timeline.get(cursor.parentId) : undefined;
    }
    path.reverse();
    const expectedHashes = path.map((s) => s.resultHash);
    const hashes: string[] = [path[0].resultHash];
    let replayState: Snapshot = path[0];
    for (let i = 1; i < path.length; i += 1) {
      const stored = path[i];
      const input = stored.inputRecord;
      if (!input) {
        return { ok: false, match: false, hashes, expectedHashes, mismatchAt: stored.snapshotId };
      }
      const out = simulateRun(replayState, input, stored.evidenceAtInput, this.makeEnv());
      if (!out.ok) {
        return {
          ok: false,
          match: false,
          hashes,
          expectedHashes,
          mismatchAt: stored.snapshotId,
          abort: out.abort,
        };
      }
      hashes.push(out.core.resultHash);
      if (out.core.resultHash !== stored.resultHash) {
        return { ok: false, match: false, hashes, expectedHashes, mismatchAt: stored.snapshotId };
      }
      replayState = rebuildSnapshotForReplay(replayState, stored, out.core);
    }
    return { ok: true, match: true, hashes, expectedHashes };
  }

  /** 供测试/工具：校验单条规则（默认按玩家规则）。 */
  validateRuleForCurrent(rule: unknown): ValidationIssue[] {
    const base = this.getCurrent();
    return validateRule(rule, { world: base.world, unlocks: base.unlocks, requirePlayerOwner: true });
  }
}

function rebuildSnapshotForReplay(base: Snapshot, stored: Snapshot, core: SimCore): Snapshot {
  return {
    snapshotId: stored.snapshotId,
    parentId: stored.parentId,
    branchId: stored.branchId,
    round: core.round,
    world: core.world,
    activePlayerRules: core.activePlayerRules,
    activeGrayRules: core.activeGrayRules,
    triggerLocks: core.triggerLocks,
    evidenceAtInput: stored.evidenceAtInput,
    unlocks: core.unlocks,
    seed: base.seed,
    version: base.version,
    goal: core.goal,
    resultHash: core.resultHash,
    inputRecord: stored.inputRecord,
    eventLog: core.eventLog,
    trace: core.trace,
    children: [],
  };
}

function padSlots(rules: (RuleDef | null)[]): (RuleDef | null)[] {
  const out: (RuleDef | null)[] = [];
  for (let i = 0; i < 4; i += 1) out.push(rules[i] ?? null);
  return out;
}

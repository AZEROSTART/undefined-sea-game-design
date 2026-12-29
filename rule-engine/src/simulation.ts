import {
  canonicalRule,
  canonicalize,
  cloneJson,
  normalizeWorld,
  sha256,
  sortedUnique,
  stableStringify,
  worldForHash,
} from './canonical.ts';
import {
  ROOT_IDS,
  computeFrozenPositions,
  computeGoal,
  effectiveSeatedGuests,
  emptyRoundStats,
  getCorresponding,
  getOccupant,
  getOccupants,
  isEligibleGuest,
  nearestGuests,
} from './world.ts';
import { EVENT_PRIORITY, EVENT_KINDS } from './vocabulary.ts';
import type {
  ActionDef,
  AnomalyRecord,
  BindingFilter,
  Condition,
  ConflictRecord,
  ConflictValueSource,
  EntityExpr,
  EventInstance,
  EventKind,
  EventLogEntry,
  EventTrigger,
  EvidenceSlot,
  GoalState,
  IdentityToken,
  RuleDef,
  SeatStatus,
  Snapshot,
  SubjectSelector,
  TextToken,
  TraceFire,
  TraceMiss,
  ConditionCheck,
  WorldState,
  WorldObject,
  StepTrace,
  SimulationAbort,
  InputRecord,
} from './types.ts';

export interface SimulationLimits {
  maxSteps: number;
  maxBindingsPerRule: number;
  maxQueue: number;
}

export interface SimulationEnv {
  grayRules: Record<string, RuleDef>;
  limits: SimulationLimits;
  version: number;
  seed: number;
  evidenceSourceExists: (snapshotId: string) => boolean;
}

export interface SimCore {
  world: WorldState;
  round: number;
  activePlayerRules: (RuleDef | null)[];
  activeGrayRules: string[];
  triggerLocks: string[];
  unlocks: string[];
  goal: GoalState;
  resultHash: string;
  trace: StepTrace[];
  eventLog: EventLogEntry[];
}

export type SimOutcome =
  | { ok: true; core: SimCore }
  | { ok: false; abort: SimulationAbort; trace: StepTrace[] };

/* ----------------------------- 小工具 ----------------------------- */

function identitySetOf(value: unknown): string[] {
  if (Array.isArray(value)) return sortedUnique(value.map((v) => String(v)));
  if (value === null || value === undefined) return [];
  return [String(value)];
}

function compareValues(actual: unknown, op: string, expected: string | number | boolean | string[]): boolean {
  if (op === 'contains') {
    if (Array.isArray(actual)) return actual.includes(expected as never);
    if (typeof actual === 'string') return actual.includes(String(expected));
    return false;
  }
  if (op === 'notContains') {
    if (Array.isArray(actual)) return !actual.includes(expected as never);
    if (typeof actual === 'string') return !actual.includes(String(expected));
    return true;
  }
  // 集合类型（身份集合等）：= / ≠ 按集合相等/不等，与顺序、重复无关；旧单值按单元素集合兼容。
  if (Array.isArray(actual)) {
    if (op === '=' || op === '≠') {
      const a = sortedUnique(actual.map((v) => String(v)));
      const b = identitySetOf(expected);
      const equal = a.length === b.length && a.every((v, i) => v === b[i]);
      return op === '=' ? equal : !equal;
    }
    return false;
  }
  if (typeof actual === 'number' && typeof expected === 'number') {
    switch (op) {
      case '=':
        return actual === expected;
      case '≠':
        return actual !== expected;
      case '>':
        return actual > expected;
      case '≥':
        return actual >= expected;
      case '<':
        return actual < expected;
      case '≤':
        return actual <= expected;
      default:
        return false;
    }
  }
  switch (op) {
    case '=':
      return actual === expected;
    case '≠':
      return actual !== expected;
    default:
      return false;
  }
}

const PROPERTY_LABELS: Record<string, string> = {
  identity: '身份',
  roundRingCount: '本轮钟响次数',
  totalRingCount: '累计钟响次数',
  raised: '已举杯',
  exists: '存在',
  retainedEvidenceType: '保留证据类型',
  isRetainedCupOwner: '是保留杯主人',
  ownerless: '无主',
};

const IDENTITY_LABELS_SIM: Record<string, string> = {
  Guest: '宾客',
  MissingWarden: '失踪守界员',
  Autonomous: '自主者',
  Operator: '操作者',
  Nonexistent: '不存在者',
};

const RELATION_LABELS: Record<string, string> = {
  BelongsTo: '属于',
  SeatedAt: '入席于',
  CorrespondsTo: '对应',
  NearestTo: '最近于',
  Observes: '注视',
  Reflects: '映照',
};

function exprLabel(expr: unknown): string {
  if (!expr || typeof expr !== 'object') return String(expr);
  const e = expr as Record<string, unknown>;
  switch (e.kind) {
    case 'self':
      return '主体';
    case 'binding':
      return `变量:${String(e.name)}`;
    case 'const':
      return String(e.id);
    case 'event':
      return `事件.${String(e.field)}`;
    case 'ofType':
      return `任一${String(e.type)}`;
    case 'corresponding':
      return `${exprLabel(e.of)}的对应${String(e.targetType)}`;
    case 'ownerOf':
      return `${exprLabel(e.of)}的主人`;
    case 'ownedBy':
      return `${exprLabel(e.of)}拥有的对象`;
    case 'seatOf':
      return `${exprLabel(e.of)}的席位`;
    case 'occupantOf':
      return `${exprLabel(e.of)}的入席者`;
    case 'followTarget':
      return `${exprLabel(e.of)}的跟随目标`;
    case 'reflectTarget':
      return `${exprLabel(e.of)}的映照对象`;
    case 'focusTarget':
      return `${exprLabel(e.of)}的注视目标`;
    case 'nearestGuests':
      return `最近于${exprLabel(e.of)}的宾客`;
    case 'token':
      return `文字令牌(${String(e.value)})`;
    default:
      return String(e.kind ?? '?');
  }
}

function conditionSummary(cond: Condition | null | undefined): string {
  if (!cond) return '';
  switch (cond.kind) {
    case 'Existence':
      return `存在(${exprLabel(cond.target)}) ${cond.exists ? '存在' : '不存在'}`;
    case 'Property': {
      if (cond.property === 'identity') {
        if (cond.op === 'contains' || cond.op === 'notContains') {
          return `${exprLabel(cond.target)}.身份 ${cond.op === 'contains' ? '拥有' : '不拥有'} ${IDENTITY_LABELS_SIM[String(cond.value)] ?? String(cond.value)}`;
        }
        const tokens = identitySetOf(cond.value);
        const text = tokens.length ? `{${tokens.map((v) => IDENTITY_LABELS_SIM[v] ?? v).join('、')}}` : '空集合';
        return `${exprLabel(cond.target)}.身份集合 ${cond.op} ${text}`;
      }
      return `${exprLabel(cond.target)}.${PROPERTY_LABELS[cond.property] ?? cond.property} ${cond.op} ${String(cond.value)}`;
    }
    case 'Count':
      return `数量(${exprLabel(cond.set)}) ${cond.op} ${cond.value}`;
    case 'Relation':
      return `${exprLabel(cond.left)} ${RELATION_LABELS[cond.relation] ?? cond.relation} ${exprLabel(cond.right)}`;
    case 'Streak':
      return `${cond.event} ${cond.mode === 'consecutive' ? '连续' : '累计'}次数 ${cond.op} ${cond.value}`;
    default:
      return String((cond as { kind?: string }).kind ?? '');
  }
}

function fireIdsOf(sources: Source[]): string[] {
  return sortedUnique(sources.map((s) => s.fireId).filter((id): id is string => !!id));
}

function containsNearest(expr: unknown): boolean {
  if (!expr || typeof expr !== 'object') return false;
  const e = expr as Record<string, unknown>;
  if (e.kind === 'nearestGuests') return true;
  return containsNearest(e.of);
}

function isBindingVar(expr: EntityExpr, env: Record<string, string>): expr is Extract<EntityExpr, { kind: 'binding' }> {
  return expr.kind === 'binding' && !(expr.name in env);
}

function eventFingerprint(event: EventInstance): unknown {
  return {
    type: event.type,
    sourceRuleId: event.sourceRuleId,
    sourceKind: event.sourceKind,
    subjectId: event.subjectId,
    targetId: event.targetId,
    guestId: event.guestId,
    seatId: event.seatId,
    cupId: event.cupId,
    legal: event.legal,
    signerRuleId: event.signerRuleId,
    members: event.members,
  };
}

function compareEvents(a: EventInstance, b: EventInstance): number {
  const pa = EVENT_PRIORITY[a.type];
  const pb = EVENT_PRIORITY[b.type];
  if (pa !== pb) return pa - pb;
  const keys: Array<(e: EventInstance) => string> = [
    (e) => e.sourceRuleId ?? '',
    (e) => e.subjectId ?? '',
    (e) => e.targetId ?? '',
    (e) => e.type,
    (e) => (e.members ?? []).join(','),
    (e) => (e.legal === undefined ? '' : String(e.legal)),
  ];
  for (const key of keys) {
    const cmp = key(a).localeCompare(key(b));
    if (cmp !== 0) return cmp;
  }
  // 保持同批相同事件的稳定顺序（不依赖入队先后以外的状态）
  return 0;
}

function normalizeEventBatch(events: EventInstance[]): EventInstance[] {
  return [...events].sort(compareEvents);
}

function addAnomaly(world: WorldState, anomaly: AnomalyRecord): boolean {
  if (world.anomalies.some((a) => a.key === anomaly.key)) return false;
  world.anomalies.push({ ...anomaly, details: canonicalize(anomaly.details) as Record<string, unknown> });
  return true;
}

function upsertConflict(world: WorldState, conflict: ConflictRecord): void {
  const idx = world.conflicts.findIndex((c) => c.key === conflict.key);
  if (idx >= 0) world.conflicts[idx] = conflict;
  else world.conflicts.push(conflict);
}

function removeConflict(world: WorldState, key: string): boolean {
  const before = world.conflicts.length;
  world.conflicts = world.conflicts.filter((c) => c.key !== key);
  return world.conflicts.length !== before;
}

function addProofTag(world: WorldState, objectId: string, tag: 'tie' | 'follow' | 'reflection'): boolean {
  const tags = world.proofTags[objectId] ?? {};
  if (tags[tag]) return false;
  world.proofTags[objectId] = { ...tags, [tag]: true };
  return true;
}

function addProofLedger(world: WorldState, ownerId: string): boolean {
  if (world.proofLedger.includes(ownerId)) return false;
  world.proofLedger.push(ownerId);
  world.proofLedger.sort();
  return true;
}

function proofChainComplete(world: WorldState, objectId: string): boolean {
  const tags = world.proofTags[objectId];
  return !!(tags && tags.tie && tags.follow && tags.reflection);
}

function removeRaiseRecordsByGuest(world: WorldState, guestId: string): boolean {
  const before = world.roundStats.raiseRecords.length;
  world.roundStats.raiseRecords = world.roundStats.raiseRecords.filter((r) => r.guestId !== guestId);
  return world.roundStats.raiseRecords.length !== before;
}

function removeRaiseRecordsByCup(world: WorldState, cupId: string): boolean {
  const before = world.roundStats.raiseRecords.length;
  world.roundStats.raiseRecords = world.roundStats.raiseRecords.filter((r) => r.cupId !== cupId);
  return world.roundStats.raiseRecords.length !== before;
}

/* --------------------------- 求值上下文 --------------------------- */

interface EvalContext {
  world: WorldState; // 只读 step-start 视图
  evidence: EvidenceSlot | null;
  event: EventInstance | null;
}

interface ResolveResult {
  ids: string[];
}

function resolveEntities(expr: EntityExpr, env: Record<string, string>, ctx: EvalContext): ResolveResult {
  const world = ctx.world;
  const existsObj = (id: string | undefined | null): id is string =>
    !!id && !!world.objects[id] && world.objects[id].exists;
  switch (expr.kind) {
    case 'self':
      return { ids: env.self && existsObj(env.self) ? [env.self] : [] };
    case 'binding': {
      const id = env[expr.name];
      return { ids: existsObj(id) ? [id] : [] };
    }
    case 'const':
      return { ids: existsObj(expr.id) ? [expr.id] : [] };
    case 'event': {
      const e = ctx.event;
      if (!e) return { ids: [] };
      let id: string | undefined;
      switch (expr.field) {
        case 'subjectId':
          id = e.subjectId;
          break;
        case 'targetId':
          id = e.targetId;
          break;
        case 'observerId':
          id = ROOT_IDS.operator;
          break;
        case 'seatId':
          id = e.seatId ?? e.targetId;
          break;
        case 'cupId':
          id = e.cupId ?? e.targetId;
          break;
        case 'guestId':
          id = e.guestId ?? e.subjectId;
          break;
      }
      return { ids: existsObj(id) ? [id] : [] };
    }
    case 'ofType':
      return {
        ids: Object.keys(world.objects)
          .sort()
          .filter((id) => world.objects[id].exists && world.objects[id].type === expr.type),
      };
    case 'corresponding': {
      const out: string[] = [];
      for (const src of resolveEntities(expr.of, env, ctx).ids) {
        for (const dst of world.relations.corresponds[src] ?? []) {
          if (existsObj(dst) && world.objects[dst].type === expr.targetType) out.push(dst);
        }
      }
      return { ids: sortedUnique(out) };
    }
    case 'ownerOf': {
      const out: string[] = [];
      for (const src of resolveEntities(expr.of, env, ctx).ids) {
        const owner = world.relations.belongs[src];
        if (existsObj(owner)) out.push(owner);
      }
      return { ids: sortedUnique(out) };
    }
    case 'ownedBy': {
      const out: string[] = [];
      const owners = new Set(resolveEntities(expr.of, env, ctx).ids);
      for (const id of Object.keys(world.relations.belongs).sort()) {
        const owner = world.relations.belongs[id];
        if (owners.has(owner) && existsObj(id)) out.push(id);
      }
      return { ids: sortedUnique(out) };
    }
    case 'seatOf': {
      const out: string[] = [];
      for (const src of resolveEntities(expr.of, env, ctx).ids) {
        const seat = world.relations.seatedAt[src];
        if (existsObj(seat)) out.push(seat);
      }
      return { ids: sortedUnique(out) };
    }
    case 'occupantOf': {
      const out: string[] = [];
      for (const seat of resolveEntities(expr.of, env, ctx).ids) {
        out.push(...getOccupants(world, seat));
      }
      return { ids: sortedUnique(out) };
    }
    case 'followTarget': {
      const out: string[] = [];
      for (const src of resolveEntities(expr.of, env, ctx).ids) {
        const target = world.relations.follows[src];
        if (existsObj(target)) out.push(target);
      }
      return { ids: sortedUnique(out) };
    }
    case 'reflectTarget': {
      const out: string[] = [];
      for (const src of resolveEntities(expr.of, env, ctx).ids) {
        const target = world.relations.reflects[src];
        if (existsObj(target)) out.push(target);
      }
      return { ids: sortedUnique(out) };
    }
    case 'focusTarget': {
      const out: string[] = [];
      for (const src of resolveEntities(expr.of, env, ctx).ids) {
        const target = world.relations.observes[src];
        if (existsObj(target)) out.push(target);
      }
      return { ids: sortedUnique(out) };
    }
    case 'nearestGuests': {
      const out: string[] = [];
      for (const src of resolveEntities(expr.of, env, ctx).ids) {
        out.push(...nearestGuests(world, src));
      }
      return { ids: sortedUnique(out) };
    }
    default:
      return { ids: [] };
  }
}

function relationHolds(relation: string, left: string, right: string, world: WorldState): boolean {
  switch (relation) {
    case 'BelongsTo':
      return world.relations.belongs[left] === right;
    case 'SeatedAt':
      return world.relations.seatedAt[left] === right;
    case 'CorrespondsTo':
      return (world.relations.corresponds[left] ?? []).includes(right);
    case 'NearestTo':
      return nearestGuests(world, left).includes(right);
    case 'Observes':
      return world.relations.observes[left] === right;
    case 'Reflects':
      return world.relations.reflects[left] === right;
    default:
      return false;
  }
}

function bindingMatches(id: string, filters: BindingFilter[] | undefined, ctx: EvalContext): boolean {
  if (!filters || filters.length === 0) return true;
  const obj = ctx.world.objects[id];
  if (!obj || !obj.exists) return false;
  for (const f of filters) {
    switch (f.kind) {
      case 'EmptySeat':
        if (obj.type !== 'Seat' || getOccupants(ctx.world, id).length > 0) return false;
        break;
      case 'HasIdentity':
        if (!obj.identities.includes(f.identity)) return false;
        break;
      case 'NotIdentity':
        if (obj.identities.includes(f.identity)) return false;
        break;
      case 'Seated':
        if (!ctx.world.relations.seatedAt[id]) return false;
        break;
      case 'Unseated':
        if (ctx.world.relations.seatedAt[id]) return false;
        break;
    }
  }
  return true;
}

function candidateBindingIds(
  expr: Extract<EntityExpr, { kind: 'binding' }>,
  ctx: EvalContext,
): string[] {
  return Object.keys(ctx.world.objects)
    .sort()
    .filter((id) => {
      const obj = ctx.world.objects[id];
      if (!obj.exists) return false;
      if (expr.targetType && obj.type !== expr.targetType) return false;
      return bindingMatches(id, expr.filters, ctx);
    });
}

function evalProperty(id: string, property: string, ctx: EvalContext): unknown {
  const world = ctx.world;
  const obj = world.objects[id];
  if (!obj) return undefined;
  switch (property) {
    case 'identity':
      return obj.identities;
    case 'roundRingCount':
      return obj.roundRingCount ?? 0;
    case 'totalRingCount':
      return obj.totalRingCount ?? 0;
    case 'raised':
      return !!obj.raised;
    case 'exists':
      return !!obj.exists;
    case 'retainedEvidenceType': {
      const ev = ctx.evidence;
      if (!ev || ev.objectId !== id) return null;
      if (!proofChainComplete(world, id)) return null;
      return ev.conflictType;
    }
    case 'isRetainedCupOwner': {
      const ev = ctx.evidence;
      if (!ev) return false;
      if (!world.objects[ev.objectId]) return false;
      return world.relations.belongs[ev.objectId] === id;
    }
    case 'ownerless':
      return !world.relations.belongs[id];
    default:
      return undefined;
  }
}

function evalConditionBoolean(cond: Condition, env: Record<string, string>, ctx: EvalContext): boolean {
  switch (cond.kind) {
    case 'Existence': {
      const ids = resolveEntities(cond.target, env, ctx).ids;
      return (ids.length > 0) === cond.exists;
    }
    case 'Property': {
      const ids = resolveEntities(cond.target, env, ctx).ids;
      if (ids.length === 0) return false;
      return ids.every((id) => compareValues(evalProperty(id, cond.property, ctx), cond.op, cond.value));
    }
    case 'Count': {
      const count = resolveEntities(cond.set, env, ctx).ids.length;
      return compareValues(count, cond.op, cond.value);
    }
    case 'Relation': {
      if (isBindingVar(cond.left, env) || isBindingVar(cond.right, env)) {
        return expandCondition(cond, env, ctx).length > 0;
      }
      const left = resolveEntities(cond.left, env, ctx).ids;
      const right = resolveEntities(cond.right, env, ctx).ids;
      for (const l of left) for (const r of right) if (relationHolds(cond.relation, l, r, ctx.world)) return true;
      return false;
    }
    case 'Streak': {
      const actual =
        cond.mode === 'consecutive'
          ? ctx.world.roundStats.streaks[cond.event] ?? 0
          : ctx.world.roundStats.cumulative[cond.event] ?? 0;
      return compareValues(actual, cond.op, cond.value);
    }
    default:
      return false;
  }
}

function expandCondition(
  cond: Condition,
  env: Record<string, string>,
  ctx: EvalContext,
): Array<Record<string, string>> {
  if (cond.kind !== 'Relation') {
    return evalConditionBoolean(cond, env, ctx) ? [env] : [];
  }
  const leftBinding = isBindingVar(cond.left, env) ? cond.left : null;
  const rightBinding = isBindingVar(cond.right, env) ? cond.right : null;
  const leftIds = leftBinding ? [] : resolveEntities(cond.left, env, ctx).ids;
  const rightIds = rightBinding ? [] : resolveEntities(cond.right, env, ctx).ids;
  if (!leftBinding && leftIds.length === 0) return [];
  if (!rightBinding && rightIds.length === 0) return [];
  const seen = new Set<string>();
  const out: Array<Record<string, string>> = [];
  if (!leftBinding && !rightBinding) {
    for (const l of leftIds) {
      for (const r of rightIds) {
        if (relationHolds(cond.relation, l, r, ctx.world)) return [env];
      }
    }
    return [];
  }
  if (leftBinding && !rightBinding) {
    for (const l of candidateBindingIds(leftBinding, ctx)) {
      for (const r of rightIds) {
        if (relationHolds(cond.relation, l, r, ctx.world)) {
          const next = { ...env, [leftBinding.name]: l };
          const key = stableStringify(next);
          if (!seen.has(key)) {
            seen.add(key);
            out.push(next);
          }
        }
      }
    }
    return out;
  }
  if (!leftBinding && rightBinding) {
    for (const l of leftIds) {
      for (const r of candidateBindingIds(rightBinding, ctx)) {
        if (relationHolds(cond.relation, l, r, ctx.world)) {
          const next = { ...env, [rightBinding.name]: r };
          const key = stableStringify(next);
          if (!seen.has(key)) {
            seen.add(key);
            out.push(next);
          }
        }
      }
    }
    return out;
  }
  // 两侧都未绑定的通用展开
  for (const l of candidateBindingIds(leftBinding!, ctx)) {
    for (const r of candidateBindingIds(rightBinding!, ctx)) {
      if (relationHolds(cond.relation, l, r, ctx.world)) {
        const next = { ...env, [leftBinding!.name]: l, [rightBinding!.name]: r };
        const key = stableStringify(next);
        if (!seen.has(key)) {
          seen.add(key);
          out.push(next);
        }
      }
    }
  }
  return out;
}

function selectSubjects(selector: SubjectSelector, ctx: EvalContext): string[] {
  const world = ctx.world;
  switch (selector.kind) {
    case 'id': {
      const obj = world.objects[selector.id];
      return obj && obj.exists ? [selector.id] : [];
    }
    case 'eventSubject': {
      const e = ctx.event;
      if (!e) return [];
      const id = e.guestId ?? e.subjectId;
      const obj = id ? world.objects[id] : undefined;
      return id && obj && obj.exists ? [id] : [];
    }
    case 'provenMaster':
      return world.proofLedger.filter((id) => world.objects[id]?.exists).sort();
    case 'type': {
      return Object.keys(world.objects)
        .sort()
        .filter((id) => {
          const obj = world.objects[id];
          if (!obj.exists) return false;
          if (selector.type && obj.type !== selector.type) return false;
          if (selector.identity && !obj.identities.includes(selector.identity)) return false;
          if (selector.alsoIdentity && !obj.identities.includes(selector.alsoIdentity)) return false;
          if (selector.excludeIdentity && obj.identities.includes(selector.excludeIdentity)) return false;
          if (selector.seated === 'seated' && !world.relations.seatedAt[id]) return false;
          if (selector.seated === 'unseated' && world.relations.seatedAt[id]) return false;
          return true;
        });
    }
    default:
      return [];
  }
}

function triggerMatches(trigger: EventTrigger | undefined, event: EventInstance): boolean {
  if (!trigger) return false;
  if (trigger.event !== event.type) return false;
  if (trigger.legal !== undefined && event.legal !== trigger.legal) return false;
  if (trigger.guestId !== undefined) {
    if (event.guestId !== trigger.guestId && event.subjectId !== trigger.guestId) return false;
  }
  if (trigger.observerId !== undefined) {
    const observer = (event as unknown as { observerId?: string }).observerId;
    if (observer !== undefined && observer !== trigger.observerId) return false;
  }
  return true;
}

/* --------------------------- 提案与动作计划 --------------------------- */

interface Source {
  ruleId: string;
  gray: boolean;
  /** 持久规则完整绑定的触发锁键；仅在提案被实际接受后消耗。 */
  lockKey?: string;
  /** 本步触发实例 ID，用于显式关联后继事件。 */
  fireId?: string;
}

type Proposal =
  | { kind: 'owner'; objectId: string; value: string | null; source: Source }
  | { kind: 'follow'; objectId: string; value: string | null; source: Source }
  | { kind: 'face'; objectId: string; value: string | null; source: Source }
  | { kind: 'reflects'; objectId: string; value: string; source: Source }
  | { kind: 'name'; objectId: string; value: TextToken; source: Source }
  | { kind: 'identityAdd'; objectId: string; identity: IdentityToken; source: Source }
  | { kind: 'identityRemove'; objectId: string; identity: IdentityToken; source: Source }
  | { kind: 'seatEnter'; guestId: string; seatId: string; source: Source }
  | { kind: 'seatLeave'; guestId: string; seatId: string; signLegalLeave: boolean; source: Source }
  | { kind: 'ring'; bellId: string; source: Source }
  | { kind: 'raise'; guestId: string; seatId: string; cupId: string; source: Source };

interface PlanResult {
  status: 'proposed' | 'ambiguous' | 'skipped' | 'noop';
  targetIds?: string[];
  targetKey?: string;
  reason?: string;
  proposal?: Proposal;
  anomalies?: AnomalyRecord[];
  proofTags?: Array<{ objectId: string; tag: 'tie' | 'follow' | 'reflection' }>;
}

function planAction(rule: RuleDef, env: Record<string, string>, ctx: EvalContext): PlanResult {
  const view = ctx.world;
  const selfId = env.self;
  const subject = view.objects[selfId];
  const source: Source = { ruleId: rule.id, gray: rule.ownerKind === 'gray' };
  const act: ActionDef = rule.action;
  const polarity = act.polarity ?? 'add';

  if (!subject) return { status: 'skipped', reason: 'SubjectMissing' };
  if (subject.type === 'Banquet') return { status: 'skipped', reason: 'TargetProtected' };

  if (act.kind === 'Ring') {
    if (subject.type !== 'Bell') return { status: 'skipped', reason: 'SubjectNotBell' };
    return { status: 'proposed', targetIds: [selfId], targetKey: selfId, proposal: { kind: 'ring', bellId: selfId, source } };
  }
  if (act.kind === 'Become') {
    if (!act.identity) return { status: 'skipped', reason: 'MissingIdentity' };
    if (subject.type === 'Banquet') return { status: 'skipped', reason: 'TargetProtected' };
    if (polarity === 'remove') {
      return {
        status: 'proposed',
        targetIds: [selfId],
        targetKey: `identity:${act.identity}`,
        proposal: { kind: 'identityRemove', objectId: selfId, identity: act.identity, source },
      };
    }
    return {
      status: 'proposed',
      targetIds: [selfId],
      targetKey: `identity:${act.identity}`,
      proposal: { kind: 'identityAdd', objectId: selfId, identity: act.identity, source },
    };
  }

  if (act.kind === 'Display' && act.target && (act.target as { kind?: string }).kind === 'token') {
    if (subject.type !== 'Badge') {
      return { status: 'skipped', reason: 'InvalidDisplaySubject' };
    }
    const token = (act.target as { kind: 'token'; value: TextToken }).value;
    return {
      status: 'proposed',
      targetIds: [selfId],
      targetKey: `name:${token}`,
      proposal: { kind: 'name', objectId: selfId, value: token, source },
    };
  }

  const targetExpr = act.target as EntityExpr | undefined;
  if (!targetExpr || typeof targetExpr !== 'object' || (targetExpr as { kind?: string }).kind === 'token') {
    return { status: 'skipped', reason: 'TargetMissing' };
  }
  const resolved = resolveEntities(targetExpr, env, ctx).ids;
  if (resolved.length === 0) return { status: 'skipped', reason: 'TargetMissing' };
  if (resolved.length > 1) {
    const proofTags: PlanResult['proofTags'] = [];
    if (containsNearest(targetExpr)) proofTags.push({ objectId: selfId, tag: 'tie' });
    const anomaly: AnomalyRecord = {
      key: `ambiguous:${rule.id}:${selfId}:${resolved.join(',')}`,
      type: 'TargetAmbiguous',
      message: '无法唯一指认：目标并列，不按 ID 偷选',
      subjectId: selfId,
      blocking: false,
      details: { ruleId: rule.id, action: act.kind, candidates: resolved },
    };
    return {
      status: 'ambiguous',
      targetIds: resolved,
      targetKey: `ambiguous:${resolved.join(',')}`,
      anomalies: [anomaly],
      proofTags,
    };
  }
  const targetId = resolved[0];
  const targetObj = view.objects[targetId];

  switch (act.kind) {
    case 'Belong': {
      if (!['Cup', 'Badge', 'Reflection'].includes(subject.type)) {
        return { status: 'skipped', reason: 'InvalidBelongSubject', targetIds: resolved };
      }
      if (polarity === 'remove') {
        const current = view.relations.belongs[selfId] ?? null;
        if (current !== targetId) return { status: 'skipped', reason: 'NotCurrentOwner', targetIds: resolved };
        return {
          status: 'proposed',
          targetIds: resolved,
          targetKey: targetId,
          proposal: { kind: 'owner', objectId: selfId, value: null, source },
        };
      }
      if (targetObj.type === 'Banquet') return { status: 'skipped', reason: 'TargetProtected', targetIds: resolved };
      const already = (view.relations.belongs[selfId] ?? null) === targetId;
      return {
        status: already ? 'noop' : 'proposed',
        targetIds: resolved,
        targetKey: targetId,
        proposal: { kind: 'owner', objectId: selfId, value: targetId, source },
      };
    }
    case 'SeatAt': {
      if (targetObj.type !== 'Seat') return { status: 'skipped', reason: 'TargetNotSeat', targetIds: resolved };
      const guest = view.objects[selfId];
      if (polarity === 'remove') {
        const current = view.relations.seatedAt[selfId];
        if (!current) return { status: 'skipped', reason: 'NotSeated', targetIds: resolved };
        if (current !== targetId) return { status: 'skipped', reason: 'DifferentSeat', targetIds: resolved };
        // 玩家离席与入席一样需要当前宾客身份；灰色 L 的合法离席签发是唯一例外（保留不存在者离席能力）。
        if (!(rule.ownerKind === 'gray' && act.signLegalLeave) && !guest.identities.includes('Guest')) {
          return { status: 'skipped', reason: 'MissingGuestIdentity', targetIds: resolved };
        }
        return {
          status: 'proposed',
          targetIds: resolved,
          targetKey: targetId,
          proposal: { kind: 'seatLeave', guestId: selfId, seatId: targetId, signLegalLeave: !!act.signLegalLeave, source },
        };
      }
      if (!guest.identities.includes('Guest')) return { status: 'skipped', reason: 'MissingGuestIdentity', targetIds: resolved };
      if (guest.identities.includes('Nonexistent')) return { status: 'skipped', reason: 'NonexistentCannotSeat', targetIds: resolved };
      if (!isEligibleGuest(view, selfId)) return { status: 'skipped', reason: 'GuestNotEligible', targetIds: resolved };
      const currentSeat = view.relations.seatedAt[selfId] ?? null;
      if (currentSeat !== null && currentSeat !== targetId) {
        return { status: 'skipped', reason: 'AlreadySeatedElsewhere', targetIds: resolved };
      }
      if (currentSeat === targetId) {
        return {
          status: 'noop',
          targetIds: resolved,
          targetKey: targetId,
          proposal: { kind: 'seatEnter', guestId: selfId, seatId: targetId, source },
        };
      }
      const occupant = getOccupant(view, targetId);
      if (occupant !== null && occupant !== selfId) {
        return { status: 'skipped', reason: 'SeatOccupied', targetIds: resolved };
      }
      return {
        status: 'proposed',
        targetIds: resolved,
        targetKey: targetId,
        proposal: { kind: 'seatEnter', guestId: selfId, seatId: targetId, source },
      };
    }
    case 'Follow': {
      if (polarity === 'remove') {
        const current = view.relations.follows[selfId] ?? null;
        if (current !== targetId) return { status: 'skipped', reason: 'NotCurrentFollowTarget', targetIds: resolved };
        return {
          status: 'proposed',
          targetIds: resolved,
          targetKey: targetId,
          proposal: { kind: 'follow', objectId: selfId, value: null, source },
        };
      }
      if (targetObj.type === 'Banquet') return { status: 'skipped', reason: 'TargetProtected', targetIds: resolved };
      return {
        status: 'proposed',
        targetIds: resolved,
        targetKey: targetId,
        proposal: { kind: 'follow', objectId: selfId, value: targetId, source },
      };
    }
    case 'Face': {
      if (targetObj.type === 'Banquet') return { status: 'skipped', reason: 'TargetProtected', targetIds: resolved };
      if (!['Cup', 'Seat', 'Reflection'].includes(subject.type) && !subject.identities.includes('Guest')) {
        return { status: 'skipped', reason: 'InvalidFaceSubject', targetIds: resolved };
      }
      return {
        status: 'proposed',
        targetIds: resolved,
        targetKey: targetId,
        proposal: { kind: 'face', objectId: selfId, value: polarity === 'remove' ? null : targetId, source },
      };
    }
    case 'Display': {
      if (subject.type !== 'Reflection') return { status: 'skipped', reason: 'InvalidDisplaySubject', targetIds: resolved };
      if (targetObj.type === 'Banquet') return { status: 'skipped', reason: 'TargetProtected', targetIds: resolved };
      return {
        status: 'proposed',
        targetIds: resolved,
        targetKey: targetId,
        proposal: { kind: 'reflects', objectId: selfId, value: targetId, source },
      };
    }
    case 'Raise': {
      if (targetObj.type !== 'Cup') return { status: 'skipped', reason: 'TargetNotCup', targetIds: resolved };
      if (!isEligibleGuest(view, selfId)) return { status: 'skipped', reason: 'GuestNotEligible', targetIds: resolved };
      const seatId = view.relations.seatedAt[selfId];
      if (!seatId) return { status: 'skipped', reason: 'NotSeated', targetIds: resolved };
      const correspondingCups = getCorresponding(view, seatId, 'Cup');
      if (!correspondingCups.includes(targetId)) {
        return { status: 'skipped', reason: 'NotCorrespondingCup', targetIds: resolved };
      }
      if (view.relations.belongs[targetId] !== selfId) {
        return { status: 'skipped', reason: 'DoesNotOwnCup', targetIds: resolved };
      }
      return {
        status: 'proposed',
        targetIds: resolved,
        targetKey: `${seatId}|${targetId}`,
        proposal: { kind: 'raise', guestId: selfId, seatId, cupId: targetId, source },
      };
    }
    default:
      return { status: 'skipped', reason: 'UnsupportedAction', targetIds: resolved };
  }
}

/* --------------------------- 提案收集与原子提交 --------------------------- */

interface Collector {
  owner: Map<string, Array<{ value: string | null; source: Source }>>;
  follow: Map<string, Array<{ value: string | null; source: Source }>>;
  face: Map<string, Array<{ value: string | null; source: Source }>>;
  reflects: Map<string, Array<{ value: string; source: Source }>>;
  names: Map<string, Array<{ value: TextToken; source: Source }>>;
  identities: Map<
    string,
    { objectId: string; identity: IdentityToken; adds: Source[]; removes: Source[] }
  >;
  seatEnters: Array<{ guestId: string; seatId: string; source: Source }>;
  seatLeaves: Array<{ guestId: string; seatId: string; signLegalLeave: boolean; source: Source }>;
  rings: Array<{ bellId: string; source: Source }>;
  raises: Map<string, { guestId: string; seatId: string; cupId: string; sources: Source[] }>;
  anomalies: AnomalyRecord[];
  proofTags: Array<{ objectId: string; tag: 'tie' | 'follow' | 'reflection' }>;
}

function newCollector(): Collector {
  return {
    owner: new Map(),
    follow: new Map(),
    face: new Map(),
    reflects: new Map(),
    names: new Map(),
    identities: new Map(),
    seatEnters: [],
    seatLeaves: [],
    rings: [],
    raises: new Map(),
    anomalies: [],
    proofTags: [],
  };
}

function pushMap<K, V>(map: Map<K, V[]>, key: K, value: V): void {
  const list = map.get(key);
  if (list) list.push(value);
  else map.set(key, [value]);
}

function collectPlan(collector: Collector, plan: PlanResult): void {
  if (plan.proposal) {
    const p = plan.proposal;
    switch (p.kind) {
      case 'owner':
        pushMap(collector.owner, p.objectId, { value: p.value, source: p.source });
        break;
      case 'follow':
        pushMap(collector.follow, p.objectId, { value: p.value, source: p.source });
        break;
      case 'face':
        pushMap(collector.face, p.objectId, { value: p.value, source: p.source });
        break;
      case 'reflects':
        pushMap(collector.reflects, p.objectId, { value: p.value, source: p.source });
        break;
      case 'name':
        pushMap(collector.names, p.objectId, { value: p.value, source: p.source });
        break;
      case 'identityAdd': {
        const key = `${p.objectId}\u0000${p.identity}`;
        const entry = collector.identities.get(key) ?? {
          objectId: p.objectId,
          identity: p.identity,
          adds: [],
          removes: [],
        };
        entry.adds.push(p.source);
        collector.identities.set(key, entry);
        break;
      }
      case 'identityRemove': {
        const key = `${p.objectId}\u0000${p.identity}`;
        const entry = collector.identities.get(key) ?? {
          objectId: p.objectId,
          identity: p.identity,
          adds: [],
          removes: [],
        };
        entry.removes.push(p.source);
        collector.identities.set(key, entry);
        break;
      }
      case 'seatEnter':
        collector.seatEnters.push({ guestId: p.guestId, seatId: p.seatId, source: p.source });
        break;
      case 'seatLeave':
        collector.seatLeaves.push({
          guestId: p.guestId,
          seatId: p.seatId,
          signLegalLeave: p.signLegalLeave,
          source: p.source,
        });
        break;
      case 'ring':
        collector.rings.push({ bellId: p.bellId, source: p.source });
        break;
      case 'raise': {
        const key = `${p.guestId}|${p.seatId}|${p.cupId}`;
        const entry = collector.raises.get(key);
        if (entry) entry.sources.push(p.source);
        else collector.raises.set(key, { guestId: p.guestId, seatId: p.seatId, cupId: p.cupId, sources: [p.source] });
        break;
      }
    }
  }
  if (plan.anomalies) collector.anomalies.push(...plan.anomalies);
  if (plan.proofTags) collector.proofTags.push(...plan.proofTags);
}

interface ApplyResult {
  diff: string[];
  conflictsTouched: string[];
  events: EventInstance[];
  acceptedLockKeys: string[];
  producedEventIdsByFire: Record<string, number[]>;
  acceptedFireIds: string[];
  rejectedFireIds: Record<string, string>;
}

function groupSources(sources: Source[]): { ids: string[]; gray: boolean } {
  const ids = sortedUnique(sources.map((s) => s.ruleId));
  return { ids, gray: sources.some((s) => s.gray) };
}

function makeValueGroups<T extends string | boolean | null>(
  proposals: Array<{ value: T; source: Source }>,
): Array<{ value: T; sources: string[]; gray: boolean; rawSources: Source[] }> {
  const groups = new Map<string, { value: T; sources: Source[] }>();
  for (const p of proposals) {
    const key = JSON.stringify(p.value);
    const g = groups.get(key);
    if (g) g.sources.push(p.source);
    else groups.set(key, { value: p.value, sources: [p.source] });
  }
  return Array.from(groups.values())
    .map((g) => ({
      value: g.value,
      sources: sortedUnique(g.sources.map((s) => s.ruleId)),
      gray: g.sources.some((s) => s.gray),
      rawSources: g.sources,
    }))
    .sort((a, b) => JSON.stringify(a.value).localeCompare(JSON.stringify(b.value)));
}

function applySingleValueProposals<T extends string | boolean | null>(args: {
  working: WorldState;
  view: WorldState;
  propertyPrefix: string;
  conflictType: ConflictRecord['type'];
  propertyName: string;
  objectId: string;
  proposals: Array<{ value: T; source: Source }>;
  oldValue: T;
  onChange: (value: T, winnerSources: string[]) => void;
  onAccepted?: (sources: Source[]) => void;
  onRejected?: (sources: Source[], reason: string) => void;
  onLockOnly?: (sources: Source[]) => void;
  diff: string[];
  conflictsTouched: string[];
}): void {
  const { working, propertyPrefix, conflictType, propertyName, objectId, proposals, oldValue } = args;
  const key = `${propertyPrefix}:${objectId}`;
  args.conflictsTouched.push(key);
  const groups = makeValueGroups<T>(proposals);
  if (groups.length === 1) {
    removeConflict(working, key);
    args.onAccepted?.(groups[0].rawSources);
    args.onChange(groups[0].value, groups[0].sources);
    return;
  }
  const grayGroups = groups.filter((g) => g.gray);
  const valueKey = groups.map((g) => JSON.stringify(g.value)).join('|');
  if (grayGroups.length === 1) {
    const winner = grayGroups[0];
    const rejected = sortedUnique(
      groups.filter((g) => g.value !== winner.value).flatMap((g) => g.sources),
    );
    removeConflict(working, key);
    const anomaly: AnomalyRecord = {
      key: `gray.override:${propertyPrefix}:${objectId}`,
      type: 'GrayOverride',
      message: '灰色规则优先于普通提案，保留被拒来源并生成越界',
      objectId,
      blocking: false,
      details: { property: propertyName, oldValue, winner: winner.value, winnerSources: winner.sources, rejectedSources: rejected },
    };
    if (addAnomaly(working, anomaly)) args.diff.push(`anomaly:${anomaly.key}`);
    const losingSources = groups.filter((g) => g !== winner).flatMap((g) => g.rawSources);
    // 灰色优先是已裁决的结果：赢家提案被接受；输家触发记为被灰色覆盖（失败日志），但持久锁仍视为已处理，避免下一步翻盘。
    args.onAccepted?.(winner.rawSources);
    args.onRejected?.(losingSources, '灰色优先：被灰色规则覆盖');
    args.onLockOnly?.(losingSources);
    args.onChange(winner.value, winner.sources);
    return;
  }
  const values: ConflictValueSource[] = groups.map((g) => ({ value: g.value, sources: g.sources, gray: g.gray }));
  const sources = sortedUnique(values.flatMap((v) => v.sources));
  const conflict: ConflictRecord = {
    key,
    type: conflictType,
    property: propertyName,
    objectId,
    oldValue,
    values,
    sources,
    message: `同轮互斥：${propertyName} 收到不同值，保留旧值作为稳定锚点`,
  };
  upsertConflict(working, conflict);
  const anomaly: AnomalyRecord = {
    key: `mutual.exclusion:${propertyPrefix}:${objectId}:${valueKey}`,
    type: 'MutualExclusion',
    message: conflict.message,
    objectId,
    blocking: true,
    details: { property: propertyName, oldValue, values },
  };
  if (addAnomaly(working, anomaly)) args.diff.push(`anomaly:${anomaly.key}`);
  args.onRejected?.(groups.flatMap((g) => g.rawSources), `同轮互斥：${propertyName} 保留旧值`);
}

function applyProposals(
  working: WorldState,
  view: WorldState,
  collector: Collector,
  round: number,
  makeEvent: (type: EventKind, fields: Partial<EventInstance> & { sourceRuleId: string; sourceKind: EventInstance['sourceKind'] }) => EventInstance,
): ApplyResult {
  const diff: string[] = [];
  const conflictsTouched: string[] = [];
  const events: EventInstance[] = [];
  const acceptedLockKeys = new Set<string>();
  const acceptedFireIds = new Set<string>();
  const rejectedFireIds: Record<string, string> = {};
  const producedEventIdsByFire: Record<string, number[]> = {};
  const acceptLockOnly = (sources: Source[]): void => {
    for (const src of sources) {
      if (src.lockKey) acceptedLockKeys.add(src.lockKey);
    }
  };
  const acceptSources = (sources: Source[]): void => {
    acceptLockOnly(sources);
    for (const fireId of fireIdsOf(sources)) acceptedFireIds.add(fireId);
  };
  const rejectSources = (sources: Source[], reason: string): void => {
    for (const fireId of fireIdsOf(sources)) {
      if (!acceptedFireIds.has(fireId) && !(fireId in rejectedFireIds)) rejectedFireIds[fireId] = reason;
    }
  };
  const recordProduced = (sources: Source[], ev: EventInstance): void => {
    for (const fireId of fireIdsOf(sources)) {
      const list = producedEventIdsByFire[fireId] ?? [];
      if (!list.includes(ev.serial)) list.push(ev.serial);
      producedEventIdsByFire[fireId] = list;
    }
  };

  // 1) 动作目标并列产生的越界与证据标签
  for (const a of collector.anomalies) {
    if (addAnomaly(working, a)) diff.push(`anomaly:${a.key}`);
  }
  for (const pt of collector.proofTags) {
    if (addProofTag(working, pt.objectId, pt.tag)) diff.push(`proofTag:${pt.objectId}:${pt.tag}`);
  }

  // 2) 单值属性：Owner / Follow / Face / Reflects / Name
  for (const objectId of [...collector.owner.keys()].sort()) {
    const proposals = collector.owner.get(objectId)!;
    const oldValue = view.relations.belongs[objectId] ?? null;
    applySingleValueProposals<string | null>({
      working,
      view,
      propertyPrefix: 'owner',
      conflictType: 'Owner',
      propertyName: 'Owner',
      objectId,
      proposals,
      oldValue,
      diff,
      conflictsTouched,
      onAccepted: acceptSources,
      onRejected: rejectSources,
      onLockOnly: acceptLockOnly,
      onChange: (value) => {
        const current = working.relations.belongs[objectId] ?? null;
        if (current === value) return;
        if (value === null) delete working.relations.belongs[objectId];
        else working.relations.belongs[objectId] = value;
        diff.push(`owner:${objectId}:${current ?? 'none'}->${value ?? 'none'}`);
        if (removeRaiseRecordsByCup(working, objectId)) diff.push(`clearRaiseRecords:cup:${objectId}`);
        if (value !== null && value === objectId) {
          const anomaly: AnomalyRecord = {
            key: `self.owner:${objectId}`,
            type: 'SelfReference',
            message: '自己属于自己：自指关系合法，仅提示越界',
            objectId,
            blocking: false,
            details: { objectId, ownerId: value },
          };
          if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
        }
      },
    });
  }

  for (const objectId of [...collector.follow.keys()].sort()) {
    const proposals = collector.follow.get(objectId)!;
    const oldValue = view.relations.follows[objectId] ?? null;
    applySingleValueProposals<string | null>({
      working,
      view,
      propertyPrefix: 'follow',
      conflictType: 'Follow',
      propertyName: 'FollowTarget',
      objectId,
      proposals,
      oldValue,
      diff,
      conflictsTouched,
      onAccepted: acceptSources,
      onRejected: rejectSources,
      onLockOnly: acceptLockOnly,
      onChange: (value) => {
        const current = working.relations.follows[objectId] ?? null;
        if (current === value) return;
        if (value === null) delete working.relations.follows[objectId];
        else working.relations.follows[objectId] = value;
        diff.push(`follow:${objectId}:${current ?? 'none'}->${value ?? 'none'}`);
        if (value !== null && addProofTag(working, objectId, 'follow')) diff.push(`proofTag:${objectId}:follow`);
      },
    });
  }

  for (const objectId of [...collector.face.keys()].sort()) {
    const proposals = collector.face.get(objectId)!;
    const oldValue = view.relations.facing[objectId] ?? null;
    applySingleValueProposals<string | null>({
      working,
      view,
      propertyPrefix: 'face',
      conflictType: 'Facing',
      propertyName: 'Facing',
      objectId,
      proposals,
      oldValue,
      diff,
      conflictsTouched,
      onAccepted: acceptSources,
      onRejected: rejectSources,
      onLockOnly: acceptLockOnly,
      onChange: (value) => {
        const current = working.relations.facing[objectId] ?? null;
        if (current === value) return;
        if (value === null) delete working.relations.facing[objectId];
        else working.relations.facing[objectId] = value;
        diff.push(`face:${objectId}:${current ?? 'none'}->${value ?? 'none'}`);
      },
    });
  }

  for (const objectId of [...collector.reflects.keys()].sort()) {
    const proposals = collector.reflects.get(objectId)!;
    const oldValue = view.relations.reflects[objectId] ?? null;
    applySingleValueProposals<string | null>({
      working,
      view,
      propertyPrefix: 'reflects',
      conflictType: 'Reflects',
      propertyName: 'DisplaySource',
      objectId,
      proposals: proposals.map((p) => ({ value: p.value as string | null, source: p.source })),
      oldValue,
      diff,
      conflictsTouched,
      onAccepted: acceptSources,
      onRejected: rejectSources,
      onLockOnly: acceptLockOnly,
      onChange: (value) => {
        const current = working.relations.reflects[objectId] ?? null;
        if (current === value || value === null) return;
        working.relations.reflects[objectId] = value;
        diff.push(`reflects:${objectId}:${current ?? 'none'}->${value}`);
        const cupId = getCorresponding(working, objectId, 'Cup')[0];
        if (cupId && addProofTag(working, cupId, 'reflection')) {
          diff.push(`proofTag:${cupId}:reflection`);
        }
      },
    });
  }

  for (const objectId of [...collector.names.keys()].sort()) {
    const proposals = collector.names.get(objectId)!;
    const oldValue = view.objects[objectId]?.name ?? null;
    applySingleValueProposals<string | null>({
      working,
      view,
      propertyPrefix: 'name',
      conflictType: 'Name',
      propertyName: 'Name',
      objectId,
      proposals: proposals.map((p) => ({ value: p.value as string | null, source: p.source })),
      oldValue,
      diff,
      conflictsTouched,
      onAccepted: acceptSources,
      onRejected: rejectSources,
      onLockOnly: acceptLockOnly,
      onChange: (value) => {
        const obj = working.objects[objectId];
        if (!obj || value === null || obj.name === value) return;
        obj.name = value as TextToken;
        diff.push(`name:${objectId}=${value}`);
      },
    });
  }

  // 3) IdentitySet：集合可合并，但同一身份同轮增删互斥
  const identityEntries = [...collector.identities.values()].sort((a, b) =>
    `${a.objectId}|${a.identity}`.localeCompare(`${b.objectId}|${b.identity}`),
  );
  for (const entry of identityEntries) {
    const obj = working.objects[entry.objectId];
    if (!obj) continue;
    if (obj.type === 'Banquet') continue;
    const key = `identity:${entry.objectId}:${entry.identity}`;
    conflictsTouched.push(key);
    const oldValue = obj.identities.includes(entry.identity);
    const applyAdd = (sourceIds: string[], grayWinner: boolean | null) => {
      if (oldValue) return;
      obj.identities = sortedUnique([...obj.identities, entry.identity]);
      diff.push(`identity:+${entry.objectId}:${entry.identity}`);
      if (entry.identity === 'Guest' && !['Guest', 'Operator'].includes(obj.type)) {
        const anomaly: AnomalyRecord = {
          key: `cross.identity:${entry.objectId}:Guest`,
          type: 'CrossCategoryIdentity',
          message: '身份越界：非宾客类别获得宾客身份，原类型保留',
          objectId: entry.objectId,
          blocking: false,
          details: { objectId: entry.objectId, identity: 'Guest' },
        };
        if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
      }
      if (entry.identity === 'Nonexistent') {
        if (removeRaiseRecordsByGuest(working, entry.objectId)) diff.push(`clearRaiseRecords:guest:${entry.objectId}`);
      }
    };
    const applyRemove = () => {
      if (!oldValue) return;
      obj.identities = obj.identities.filter((i) => i !== entry.identity);
      diff.push(`identity:-${entry.objectId}:${entry.identity}`);
      if (entry.identity === 'Guest') {
        if (removeRaiseRecordsByGuest(working, entry.objectId)) diff.push(`clearRaiseRecords:guest:${entry.objectId}`);
      }
    };
    if (entry.adds.length > 0 && entry.removes.length > 0) {
      const grayAdd = entry.adds.some((s) => s.gray);
      const grayRemove = entry.removes.some((s) => s.gray);
      if (grayAdd !== grayRemove) {
        removeConflict(working, key);
        const winnerAdd = grayAdd;
        const winnerSources = sortedUnique((winnerAdd ? entry.adds : entry.removes).map((s) => s.ruleId));
        const rejected = sortedUnique((winnerAdd ? entry.removes : entry.adds).map((s) => s.ruleId));
        const anomaly: AnomalyRecord = {
          key: `gray.override:identity:${entry.objectId}:${entry.identity}`,
          type: 'GrayOverride',
          message: '灰色提案优先于普通提案，保留被拒来源并生成越界',
          objectId: entry.objectId,
          blocking: false,
          details: { property: 'Identity', identity: entry.identity, oldValue, winner: winnerAdd ? 'add' : 'remove', winnerSources, rejectedSources: rejected },
        };
        if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
        // 灰色优先为已裁决结果：赢家提案被接受，输家记为被灰色覆盖；双方锁均消耗，保持稳定
        const winnerRaw = winnerAdd ? entry.adds : entry.removes;
        const loserRaw = winnerAdd ? entry.removes : entry.adds;
        acceptSources(winnerRaw);
        rejectSources(loserRaw, '灰色优先：被灰色规则覆盖');
        acceptLockOnly(loserRaw);
        if (winnerAdd) applyAdd(winnerSources, true);
        else applyRemove();
        continue;
      }
      const values: ConflictValueSource[] = [
        { value: true, sources: sortedUnique(entry.adds.map((s) => s.ruleId)), gray: entry.adds.some((s) => s.gray) },
        { value: false, sources: sortedUnique(entry.removes.map((s) => s.ruleId)), gray: entry.removes.some((s) => s.gray) },
      ];
      const conflict: ConflictRecord = {
        key,
        type: 'Identity',
        property: 'Identity',
        objectId: entry.objectId,
        oldValue,
        values,
        sources: sortedUnique(values.flatMap((v) => v.sources)),
        message: `同轮互斥：身份 ${entry.identity} 同时被增删，保留旧成员资格作为锚点`,
      };
      upsertConflict(working, conflict);
      const anomaly: AnomalyRecord = {
        key: `mutual.exclusion:identity:${entry.objectId}:${entry.identity}`,
        type: 'MutualExclusion',
        message: conflict.message,
        objectId: entry.objectId,
        blocking: true,
        details: { property: 'Identity', identity: entry.identity, oldValue, values },
      };
      if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
      rejectSources([...entry.adds, ...entry.removes], `同轮互斥：身份 ${entry.identity} 保留旧锚点`);
      continue;
    }
    if (entry.adds.length > 0) {
      removeConflict(working, key);
      acceptSources(entry.adds);
      applyAdd(sortedUnique(entry.adds.map((s) => s.ruleId)), null);
    } else if (entry.removes.length > 0) {
      removeConflict(working, key);
      acceptSources(entry.removes);
      applyRemove();
    }
  }

  // 4) 席位置换：争抢同席 / 一人抢两席 / 同轮入席+离席 按互斥处理
  type SeatValue = { value: string | null; sources: Source[] };
  const guestValues = new Map<string, Map<string, SeatValue>>();
  const seatValues = new Map<string, Map<string, SeatValue>>();
  const addValue = (
    map: Map<string, Map<string, SeatValue>>,
    id: string,
    value: string | null,
    source: Source,
  ) => {
    let inner = map.get(id);
    if (!inner) {
      inner = new Map();
      map.set(id, inner);
    }
    const key = JSON.stringify(value);
    const cur = inner.get(key);
    if (cur) cur.sources.push(source);
    else inner.set(key, { value, sources: [source] });
  };
  for (const p of [...collector.seatEnters].sort((a, b) => `${a.guestId}|${a.seatId}|${a.source.ruleId}`.localeCompare(`${b.guestId}|${b.seatId}|${b.source.ruleId}`))) {
    addValue(guestValues, p.guestId, p.seatId, p.source);
    addValue(seatValues, p.seatId, p.guestId, p.source);
  }
  for (const p of [...collector.seatLeaves].sort((a, b) => `${a.guestId}|${a.seatId}|${a.source.ruleId}`.localeCompare(`${b.guestId}|${b.seatId}|${b.source.ruleId}`))) {
    addValue(guestValues, p.guestId, null, p.source);
    addValue(seatValues, p.seatId, null, p.source);
  }
  const conflictedGuests = new Set<string>();
  const conflictedSeats = new Set<string>();
  const toConflictValues = (inner: Map<string, SeatValue>): ConflictValueSource[] =>
    Array.from(inner.values())
      .map((g) => ({
        value: g.value,
        sources: sortedUnique(g.sources.map((s) => s.ruleId)),
        gray: g.sources.some((s) => s.gray),
      }))
      .sort((a, b) => JSON.stringify(a.value).localeCompare(JSON.stringify(b.value)));

  for (const guestId of [...guestValues.keys()].sort()) {
    const inner = guestValues.get(guestId)!;
    const key = `guestSeat:${guestId}`;
    if (inner.size > 1) {
      conflictedGuests.add(guestId);
      const oldValue = view.relations.seatedAt[guestId] ?? null;
      const values = toConflictValues(inner);
      const conflict: ConflictRecord = {
        key,
        type: 'Seat',
        property: 'SeatedAt',
        objectId: guestId,
        oldValue,
        values,
        sources: sortedUnique(values.flatMap((v) => v.sources)),
        message: `同轮互斥：${guestId} 同时被安排到多个席位/离席，保留旧边作为锚点`,
      };
      upsertConflict(working, conflict);
      const anomaly: AnomalyRecord = {
        key: `seat.contention:guest:${guestId}:${values.map((v) => JSON.stringify(v.value)).join('|')}`,
        type: 'SeatContention',
        message: '一人抢两席或同轮入席与离席冲突，不静默覆盖',
        subjectId: guestId,
        blocking: true,
        details: { guestId, oldValue, values },
      };
      if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
      conflictsTouched.push(key);
    } else {
      if (removeConflict(working, key)) diff.push(`conflictResolved:${key}`);
      conflictsTouched.push(key);
    }
  }
  for (const seatId of [...seatValues.keys()].sort()) {
    const inner = seatValues.get(seatId)!;
    const key = `seat:${seatId}`;
    if (inner.size > 1) {
      conflictedSeats.add(seatId);
      const oldValue = getOccupant(view, seatId);
      const values = toConflictValues(inner);
      const conflict: ConflictRecord = {
        key,
        type: 'Seat',
        property: 'SeatedAt',
        objectId: seatId,
        oldValue,
        values,
        sources: sortedUnique(values.flatMap((v) => v.sources)),
        message: `同轮互斥：多个主体争抢 ${seatId}，保留旧占座作为锚点`,
      };
      upsertConflict(working, conflict);
      const anomaly: AnomalyRecord = {
        key: `seat.contention:seat:${seatId}:${values.map((v) => JSON.stringify(v.value)).join('|')}`,
        type: 'SeatContention',
        message: '争抢同席，不静默覆盖',
        seatId,
        blocking: true,
        details: { seatId, oldValue, values },
      };
      if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
      conflictsTouched.push(key);
    } else {
      if (removeConflict(working, key)) diff.push(`conflictResolved:${key}`);
      conflictsTouched.push(key);
    }
  }

  // 合并重复离席提案：任一灰色签发来源即可签发记录
  const leaveGroups = new Map<
    string,
    { guestId: string; seatId: string; sign: boolean; signerRuleId?: string; sourceIds: string[]; sources: Source[] }
  >();
  for (const p of collector.seatLeaves) {
    const key = `${p.guestId}|${p.seatId}`;
    const g = leaveGroups.get(key) ?? {
      guestId: p.guestId,
      seatId: p.seatId,
      sign: false,
      sourceIds: [],
      sources: [],
    };
    g.sourceIds.push(p.source.ruleId);
    g.sources.push(p.source);
    if (p.signLegalLeave) {
      g.sign = true;
      if (!g.signerRuleId || p.source.ruleId < g.signerRuleId) g.signerRuleId = p.source.ruleId;
    }
    leaveGroups.set(key, g);
  }
  for (const key of [...leaveGroups.keys()].sort()) {
    const g = leaveGroups.get(key)!;
    if (conflictedGuests.has(g.guestId) || conflictedSeats.has(g.seatId)) {
      rejectSources(g.sources, '同轮互斥：席位冲突，离席提案未写入');
      continue;
    }
    if (working.relations.seatedAt[g.guestId] !== g.seatId) {
      rejectSources(g.sources, '离席前置条件已失效');
      continue;
    }
    delete working.relations.seatedAt[g.guestId];
    acceptSources(g.sources);
    diff.push(`leave:${g.guestId}@${g.seatId}`);
    if (removeRaiseRecordsByGuest(working, g.guestId)) diff.push(`clearRaiseRecords:guest:${g.guestId}`);
    const sourceIds = sortedUnique(g.sourceIds);
    if (g.sign) {
      const signer = g.signerRuleId!;
      const exists = working.roundStats.legalLeaves.some(
        (r) => r.seatId === g.seatId && r.guestId === g.guestId && r.issuerRuleId === signer,
      );
      if (!exists) {
        working.roundStats.legalLeaves.push({ seatId: g.seatId, guestId: g.guestId, issuerRuleId: signer });
      }
      diff.push(`legalLeave:${g.seatId}:${signer}`);
      const leaveEvent = makeEvent('Leave', {
        sourceRuleId: signer,
        sourceKind: 'rule',
        subjectId: g.guestId,
        targetId: g.seatId,
        guestId: g.guestId,
        seatId: g.seatId,
        legal: true,
        signerRuleId: signer,
        sourceFireIds: fireIdsOf(g.sources),
      });
      events.push(leaveEvent);
      recordProduced(g.sources, leaveEvent);
    } else {
      const leaveEvent = makeEvent('Leave', {
        sourceRuleId: sourceIds[0],
        sourceKind: 'rule',
        subjectId: g.guestId,
        targetId: g.seatId,
        guestId: g.guestId,
        seatId: g.seatId,
        legal: false,
        sourceFireIds: fireIdsOf(g.sources),
      });
      events.push(leaveEvent);
      recordProduced(g.sources, leaveEvent);
    }
  }

  // 合并重复入席提案
  const enterGroups = new Map<string, { guestId: string; seatId: string; sources: Source[] }>();
  for (const p of collector.seatEnters) {
    const key = `${p.guestId}|${p.seatId}`;
    const existing = enterGroups.get(key);
    if (existing) existing.sources.push(p.source);
    else enterGroups.set(key, { guestId: p.guestId, seatId: p.seatId, sources: [p.source] });
  }
  for (const key of [...enterGroups.keys()].sort()) {
    const g = enterGroups.get(key)!;
    if (conflictedGuests.has(g.guestId) || conflictedSeats.has(g.seatId)) {
      rejectSources(g.sources, '同轮互斥：席位冲突，入席提案未写入');
      continue;
    }
    const currentSeat = working.relations.seatedAt[g.guestId] ?? null;
    if (currentSeat === g.seatId) {
      // 同值重复写入直接收敛，但该提案已被接受（消费触发锁）
      acceptSources(g.sources);
      continue;
    }
    if (currentSeat !== null) {
      rejectSources(g.sources, '目标主体已另有席位');
      continue;
    }
    if (getOccupant(working, g.seatId) !== null) {
      rejectSources(g.sources, '目标席位已被占用');
      continue;
    }
    working.relations.seatedAt[g.guestId] = g.seatId;
    acceptSources(g.sources);
    diff.push(`seat:${g.guestId}@${g.seatId}`);
    if (removeRaiseRecordsByGuest(working, g.guestId)) diff.push(`clearRaiseRecords:guest:${g.guestId}`);
    const beforeLeaves = working.roundStats.legalLeaves.length;
    working.roundStats.legalLeaves = working.roundStats.legalLeaves.filter((r) => r.seatId !== g.seatId);
    if (working.roundStats.legalLeaves.length !== beforeLeaves) diff.push(`invalidateLegalLeave:${g.seatId}`);
    if (g.guestId === g.seatId) {
      const anomaly: AnomalyRecord = {
        key: `self.seat:${g.guestId}`,
        type: 'SelfReference',
        message: '自我入席：席位成为宾客并坐上自己（合法，仅提示）',
        subjectId: g.guestId,
        seatId: g.seatId,
        blocking: false,
        details: { guestId: g.guestId, seatId: g.seatId },
      };
      if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
    }
  }

  // 5) Ring：每个成功提案产生一次钟响事件（计数在消费事件时递增）
  for (const r of [...collector.rings].sort((a, b) => `${a.source.ruleId}|${a.bellId}`.localeCompare(`${b.source.ruleId}|${b.bellId}`))) {
    acceptSources([r.source]);
    const bellEvent = makeEvent('BellRung', {
      sourceRuleId: r.source.ruleId,
      sourceKind: 'rule',
      subjectId: r.bellId,
      targetId: r.bellId,
      sourceFireIds: fireIdsOf([r.source]),
    });
    events.push(bellEvent);
    recordProduced([r.source], bellEvent);
  }

  // 6) Raise：同人同杯合并；成功者恰好覆盖步首全部有效入席宾客且非空时派发一次全员举杯
  const stepStartSeated = effectiveSeatedGuests(view);
  const successfulRaisers = new Set<string>();
  const raiseList = [...collector.raises.values()].sort((a, b) =>
    `${a.guestId}|${a.seatId}|${a.cupId}`.localeCompare(`${b.guestId}|${b.seatId}|${b.cupId}`),
  );
  for (const r of raiseList) {
    acceptSources(r.sources);
    const guest = working.objects[r.guestId];
    const cup = working.objects[r.cupId];
    if (guest) guest.raised = true;
    if (cup) cup.raised = true;
    const already = working.roundStats.raiseRecords.some(
      (x) => x.guestId === r.guestId && x.seatId === r.seatId && x.cupId === r.cupId,
    );
    if (!already) {
      working.roundStats.raiseRecords.push({ guestId: r.guestId, seatId: r.seatId, cupId: r.cupId });
      diff.push(`raise:${r.guestId}@${r.seatId}:${r.cupId}`);
    }
    successfulRaisers.add(r.guestId);
    const sourceIds = sortedUnique(r.sources.map((s) => s.ruleId));
    const raiseEvent = makeEvent('RaiseSucceeded', {
      sourceRuleId: sourceIds.join('+'),
      sourceKind: 'rule',
      subjectId: r.guestId,
      targetId: r.cupId,
      guestId: r.guestId,
      seatId: r.seatId,
      cupId: r.cupId,
      sourceFireIds: fireIdsOf(r.sources),
    });
    events.push(raiseEvent);
    recordProduced(r.sources, raiseEvent);
    if (r.guestId === r.cupId) {
      const anomaly: AnomalyRecord = {
        key: `self.raise:${r.guestId}:${r.cupId}`,
        type: 'SelfReference',
        message: '自己举起自己：合法收敛，显示自指/悬浮越界',
        subjectId: r.guestId,
        objectId: r.cupId,
        blocking: false,
        details: { guestId: r.guestId, cupId: r.cupId, seatId: r.seatId },
      };
      if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
    }
  }
  if (successfulRaisers.size > 0 && stepStartSeated.length > 0) {
    const same =
      successfulRaisers.size === stepStartSeated.length &&
      stepStartSeated.every((g) => successfulRaisers.has(g));
    if (same) {
      const members = [...stepStartSeated].sort();
      const allRaiseSources = raiseList.flatMap((r) => r.sources);
      const allRaisedEvent = makeEvent('AllSeatedRaised', {
        sourceRuleId: 'system.allSeatedRaised',
        sourceKind: 'system',
        subjectId: members.join(','),
        targetId: members.join(','),
        members,
        sourceFireIds: fireIdsOf(allRaiseSources),
      });
      events.push(allRaisedEvent);
      recordProduced(allRaiseSources, allRaisedEvent);
      diff.push(`allSeatedRaised:${members.join(',')}`);
    }
  }

  // 6b) 同轮后续写入若造成离席/换主/失去资格，立即清掉不再成立的举杯记录
  const beforePrune = working.roundStats.raiseRecords.length;
  working.roundStats.raiseRecords = working.roundStats.raiseRecords.filter((r) => {
    const guest = working.objects[r.guestId];
    if (!guest || !guest.exists) return false;
    if (!guest.identities.includes('Guest') || guest.identities.includes('Nonexistent')) return false;
    if (working.relations.seatedAt[r.guestId] !== r.seatId) return false;
    if (!getCorresponding(working, r.seatId, 'Cup').includes(r.cupId)) return false;
    if (working.relations.belongs[r.cupId] !== r.guestId) return false;
    return true;
  });
  if (working.roundStats.raiseRecords.length !== beforePrune) diff.push('pruneInvalidRaiseRecords');

  // 7) 失去宾客身份但仍有占座边：待处理冲突，不能悄悄删除
  working.conflicts = working.conflicts.filter((c) => c.type !== 'ResidualSeat');
  for (const guestId of Object.keys(working.relations.seatedAt).sort()) {
    const seatId = working.relations.seatedAt[guestId];
    const guest = working.objects[guestId];
    if (guest && guest.exists && !guest.identities.includes('Guest')) {
      const key = `residual:${guestId}@${seatId}`;
      const conflict: ConflictRecord = {
        key,
        type: 'ResidualSeat',
        property: 'Identity',
        objectId: guestId,
        oldValue: seatId,
        values: [{ value: 'SeatedWithoutGuest', sources: ['system.qualification'], gray: false }],
        sources: ['system.qualification'],
        message: `席位 ${seatId} 仍记得一个已不是宾客的对象 ${guestId}`,
      };
      upsertConflict(working, conflict);
      conflictsTouched.push(key);
      const anomaly: AnomalyRecord = {
        key,
        type: 'ResidualSeat',
        message: conflict.message,
        subjectId: guestId,
        seatId,
        blocking: true,
        details: { guestId, seatId },
      };
      if (addAnomaly(working, anomaly)) diff.push(`anomaly:${anomaly.key}`);
    }
  }

  // 8) 证明链：同一保留杯在本分支留下并列、跟随、映照三项日志，且主人=映照对象
  if (working.objects && collector) {
    // evidence 在调用方通过 ctx 传入；这里由 simulateRun 在 apply 后补充 proofLedger
  }

  for (const list of Object.values(producedEventIdsByFire)) list.sort((a, b) => a - b);
  return {
    diff,
    conflictsTouched,
    events,
    acceptedLockKeys: [...acceptedLockKeys].sort(),
    producedEventIdsByFire,
    acceptedFireIds: [...acceptedFireIds].sort(),
    rejectedFireIds,
  };
}

/* ----------------------------- 主模拟入口 ----------------------------- */

function padRules(rules: (RuleDef | null)[]): (RuleDef | null)[] {
  const out: (RuleDef | null)[] = [];
  for (let i = 0; i < 4; i += 1) out.push(rules[i] ?? null);
  return out;
}

export function computeResultHash(args: {
  version: number;
  seed: number;
  round: number;
  world: WorldState;
  activePlayerRules: (RuleDef | null)[];
  activeGrayRules: string[];
  triggerLocks: string[];
  evidenceAtInput: EvidenceSlot | null;
  unlocks: string[];
  goal: GoalState;
}): string {
  return sha256(
    stableStringify({
      version: args.version,
      seed: args.seed,
      round: args.round,
      world: worldForHash(args.world),
      // 展示/槽位顺序不参与语义：先按稳定规则 ID 排序，拖拽规则不改变结果哈希。
      activePlayerRules: args.activePlayerRules
        .filter((r): r is RuleDef => !!r)
        .sort((a, b) => a.id.localeCompare(b.id)),
      activeGrayRules: [...args.activeGrayRules].sort(),
      triggerLocks: [...args.triggerLocks].sort(),
      evidenceAtInput: args.evidenceAtInput,
      unlocks: [...args.unlocks].sort(),
      goal: args.goal,
    }),
  );
}

export function simulateRun(
  base: Snapshot,
  input: InputRecord,
  evidenceAtInput: EvidenceSlot | null,
  env: SimulationEnv,
): SimOutcome {
  const working: WorldState = cloneJson(base.world);
  let round = base.round;
  const isOpen = input.command === 'ring' || input.command === 'silentOpen';
  const activePlayerRules = padRules(
    cloneJson(isOpen ? input.rules : base.activePlayerRules) as (RuleDef | null)[],
  );
  const explicitGray = input.command === 'ring' || input.command === 'silentOpen' ? input.activateGray : [];
  const activeGrayRules = sortedUnique([...base.activeGrayRules, ...explicitGray]);
  const unlocks = sortedUnique([
    ...base.unlocks,
    ...(input.command === 'ring' || input.command === 'silentOpen' ? input.grantUnlocks : []),
  ]);

  // 规则锁名空间：只有 ID 与内容都保持不变的规则保留锁；重装重置。
  const baseRuleMap = new Map<string, RuleDef>();
  for (const r of base.activePlayerRules) if (r) baseRuleMap.set(r.id, r);
  for (const gid of base.activeGrayRules) {
    const g = env.grayRules[gid];
    if (g) baseRuleMap.set(g.id, g);
  }
  const newRuleMap = new Map<string, RuleDef>();
  for (const r of activePlayerRules) if (r) newRuleMap.set(r.id, r);
  for (const gid of activeGrayRules) {
    const g = env.grayRules[gid];
    if (g) newRuleMap.set(g.id, g);
  }
  const keptRuleIds = new Set<string>();
  for (const [rid, rule] of newRuleMap) {
    const old = baseRuleMap.get(rid);
    if (old && canonicalRule(old) === canonicalRule(rule)) keptRuleIds.add(rid);
  }
  const locks = new Set<string>(
    base.triggerLocks.filter((key) => keptRuleIds.has(key.split('|')[0])),
  );
  // 换规则重查：冲突来源规则已变更/移除的非残留冲突在开轮重查时清除；残留冲突由状态重算。
  if (isOpen) {
    working.conflicts = working.conflicts.filter(
      (c) => c.type === 'ResidualSeat' || c.sources.every((s) => keptRuleIds.has(s)),
    );
  }

  const evidenceUsable =
    !!evidenceAtInput &&
    evidenceAtInput.version === env.version &&
    env.evidenceSourceExists(evidenceAtInput.sourceSnapshotId) &&
    !!working.objects[evidenceAtInput.objectId] &&
    working.objects[evidenceAtInput.objectId].exists;
  const evidence = evidenceUsable ? evidenceAtInput : null;

  let queue: EventInstance[] = [];
  let needsReview = false;
  let serial = 1;
  const makeEvent = (
    type: EventKind,
    fields: Partial<EventInstance> & { sourceRuleId: string; sourceKind: EventInstance['sourceKind'] },
  ): EventInstance => ({
    serial: serial++,
    type,
    ...fields,
  });

  const baselineContext: EvalContext = { world: working, evidence, event: null };

  if (isOpen) {
    round = base.round + 1;
    working.roundStats = emptyRoundStats();
    for (const id of Object.keys(working.objects).sort()) {
      const obj = working.objects[id];
      if (obj.type === 'Bell' && obj.roundRingCount !== undefined) obj.roundRingCount = 0;
    }
    working.frozenSeatPositions = computeFrozenPositions(working);
    queue.push(makeEvent('RoundStarted', { sourceRuleId: 'system.round', sourceKind: 'system' }));
    if (input.command === 'ring') {
      const bellIds = Object.keys(working.objects)
        .sort()
        .filter((id) => working.objects[id].type === 'Bell' && working.objects[id].exists);
      if (bellIds.length === 0) {
        return {
          ok: false,
          abort: { code: 'CounterOverflow', message: '找不到可响起的钟', steps: 0 },
          trace: [],
        };
      }
      queue.push(
        makeEvent('BellRung', {
          sourceRuleId: 'system.ringInput',
          sourceKind: 'input',
          subjectId: bellIds[0],
          targetId: bellIds[0],
        }),
      );
    } else {
      needsReview = true;
    }
  } else if (input.command === 'focus') {
    const oldFocus = base.world.focusId;
    const target = input.targetId;
    if (oldFocus !== target) {
      delete working.relations.observes[ROOT_IDS.operator];
      if (target !== null) working.relations.observes[ROOT_IDS.operator] = target;
      working.focusId = target;
      if (target !== null) {
        queue.push(
          makeEvent('ObserveStarted', {
            sourceRuleId: 'system.focusInput',
            sourceKind: 'input',
            subjectId: target,
            targetId: target,
          }),
        );
      }
      needsReview = true;
    }
  } else if (input.command === 'manualLeave') {
    if (working.relations.seatedAt[input.guestId] === input.seatId) {
      delete working.relations.seatedAt[input.guestId];
      removeRaiseRecordsByGuest(working, input.guestId);
      queue.push(
        makeEvent('Leave', {
          sourceRuleId: 'system.manualLeave',
          sourceKind: 'input',
          subjectId: input.guestId,
          targetId: input.seatId,
          guestId: input.guestId,
          seatId: input.seatId,
          legal: false,
        }),
      );
      needsReview = true;
    }
  }

  const trace: StepTrace[] = [];
  const eventLog: EventLogEntry[] = [];
  let steps = 0;
  const activeGraySet = () => new Set(activeGrayRules);

  const abort = (
    code: SimulationAbort['code'],
    message: string,
    extra: Partial<SimulationAbort> = {},
  ): SimOutcome => ({
    ok: false,
    abort: { code, message, steps, ...extra },
    trace,
  });

  const orderedRules: RuleDef[] = [];
  for (const r of activePlayerRules) if (r) orderedRules.push(r);
  for (const gid of activeGrayRules) {
    const g = env.grayRules[gid];
    if (g) orderedRules.push(g);
  }
  orderedRules.sort((a, b) => a.id.localeCompare(b.id));

  const seen = new Set<string>();

  while (queue.length > 0 || needsReview) {
    if (steps >= env.limits.maxSteps) {
      return abort('StepLimitExceeded', '推演无法收束：超过单次输入最大步数，已回滚整个输入', {
        limit: env.limits.maxSteps,
        lastEvent: queue[0]?.type ?? null,
      });
    }
    const fingerprint = stableStringify({
      world: normalizeWorld(working),
      queue: queue.map(eventFingerprint),
      needsReview,
      locks: [...locks].sort(),
    });
    if (seen.has(fingerprint)) {
      return abort('ExactStateCycle', '推演无法收束：规范化状态精确重复且无出口，已回滚整个输入', {
        lastEvent: queue[0]?.type ?? null,
      });
    }
    seen.add(fingerprint);

    const beforeStep = stableStringify(normalizeWorld(working));
    const goalBeforeFull = computeGoal(working, activeGrayRules);
    const priorNeedsReview = needsReview;
    const popped = queue.length > 0 ? queue.shift()! : null;
    const isReview = popped === null;
    const isRoundStartStep = popped?.type === 'RoundStarted';
    if (popped) {
      eventLog.push({
        step: steps,
        direction: 'popped',
        eventId: popped.serial,
        type: popped.type,
        sourceRuleId: popped.sourceRuleId,
        ...(popped.sourceFireIds ? { sourceFireIds: popped.sourceFireIds } : {}),
        ...(popped.subjectId ? { subjectId: popped.subjectId } : {}),
        ...(popped.targetId ? { targetId: popped.targetId } : {}),
        ...(popped.legal !== undefined ? { legal: popped.legal } : {}),
        ...(popped.members ? { members: popped.members } : {}),
      });
    }

    const diff: string[] = [];
    const conflictsTouched: string[] = [];
    const fires: TraceFire[] = [];
    const misses: TraceMiss[] = [];
    const conditionChecks: ConditionCheck[] = [];
    const eventsDispatchedPreview: EventInstance[] = [];

    // 消费事件事实：钟响计数、事件统计/连续计数
    if (popped) {
      if (popped.type === 'BellRung') {
        const bell = popped.subjectId ? working.objects[popped.subjectId] : undefined;
        if (bell && bell.type === 'Bell') {
          const nextRound = (bell.roundRingCount ?? 0) + 1;
          const nextTotal = (bell.totalRingCount ?? 0) + 1;
          if (nextRound > 2147483647 || nextTotal > 2147483647) {
            return abort('CounterOverflow', '钟响计数将溢出 32 位非负整数上限，已回滚整个输入');
          }
          bell.roundRingCount = nextRound;
          bell.totalRingCount = nextTotal;
          diff.push(`ringCount:${bell.id}:round=${nextRound}:total=${nextTotal}`);
        }
      }
      const stats = working.roundStats;
      for (const kind of EVENT_KINDS) {
        if (kind === popped.type) {
          const next = (stats.streaks[kind] ?? 0) + 1;
          if (next > 2147483647) return abort('CounterOverflow', '连续事件计数溢出，已回滚整个输入');
          stats.streaks[kind] = next;
        } else if (stats.streaks[kind] !== undefined && stats.streaks[kind] !== 0) {
          stats.streaks[kind] = 0;
        }
      }
      const nextCount = (stats.eventCounts[popped.type] ?? 0) + 1;
      const nextCum = (stats.cumulative[popped.type] ?? 0) + 1;
      if (nextCount > 2147483647 || nextCum > 2147483647) {
        return abort('CounterOverflow', '事件统计计数溢出，已回滚整个输入');
      }
      stats.eventCounts[popped.type] = nextCount;
      stats.cumulative[popped.type] = nextCum;
    }

    // 同一只读视图：事件事实已应用，但本步提案尚未写入
    const view: WorldState = cloneJson(working);
    const ctx: EvalContext = { world: view, evidence, event: popped };
    const collector = newCollector();
    const effectiveByRule = new Map<string, Set<string>>();
    // 无目标唯一性异常的立即生效锁（并列异常记录后即视为本次触发已处理）
    const immediateLocks = new Set<string>();
    const processedPersistent: string[] = [];

    for (const rule of orderedRules) {
      const isPersistent = !rule.trigger;
      const shouldEvaluate = isRoundStartStep
        ? !!rule.trigger && triggerMatches(rule.trigger, popped!)
        : isReview
          ? isPersistent
          : isPersistent || (!!rule.trigger && popped && triggerMatches(rule.trigger, popped));
      if (!shouldEvaluate) continue;

      // 按主体展开
      const subjects = selectSubjects(rule.subject, ctx);
      if (subjects.length === 0) {
        misses.push({ ruleId: rule.id, reason: 'NoSubjectMatch' });
        if (isPersistent) {
          processedPersistent.push(rule.id);
          effectiveByRule.set(rule.id, new Set());
        }
        continue;
      }
      if (subjects.length > env.limits.maxBindingsPerRule) {
        return abort(
          'BindingLimitExceeded',
          `推演无法收束：规则 ${rule.id} 单步绑定数超过 ${env.limits.maxBindingsPerRule}，已回滚整个输入`,
          { limit: env.limits.maxBindingsPerRule, lastEvent: popped?.type ?? null },
        );
      }
      const completeBindings: Array<{
        env: Record<string, string>;
        passedChecks: Array<{ index: number; kind: string; summary: string }>;
      }> = [];
      for (const subject of subjects) {
        // 沿条件链携带“已通过检查”，最终绑定展开后再补全完整绑定与 fireId，避免丢失新绑定变量。
        let states: Array<{ env: Record<string, string>; passedChecks: Array<{ index: number; kind: string; summary: string }> }> = [
          { env: { self: subject }, passedChecks: [] },
        ];
        for (let condIndex = 0; condIndex < rule.conditions.length; condIndex += 1) {
          const cond = rule.conditions[condIndex];
          const summary = conditionSummary(cond);
          const nextStates: Array<{ env: Record<string, string>; passedChecks: Array<{ index: number; kind: string; summary: string }> }> = [];
          for (const state of states) {
            const expanded = expandCondition(cond, state.env, ctx);
            if (expanded.length === 0) {
              conditionChecks.push({
                eventId: popped?.serial ?? null,
                ruleId: rule.id,
                subjectId: subject,
                binding: { ...state.env },
                index: condIndex,
                kind: cond.kind,
                summary,
                passed: false,
              });
            } else {
              for (const nextEnv of expanded) {
                nextStates.push({
                  env: nextEnv,
                  passedChecks: [...state.passedChecks, { index: condIndex, kind: cond.kind, summary }],
                });
              }
            }
          }
          states = nextStates;
          if (states.length === 0) break;
        }
        if (states.length === 0) {
          misses.push({ ruleId: rule.id, subjectId: subject, reason: 'ConditionsNotSatisfied' });
        }
        for (const state of states) {
          completeBindings.push(state);
          if (completeBindings.length > env.limits.maxBindingsPerRule) {
            return abort(
              'BindingLimitExceeded',
              `推演无法收束：规则 ${rule.id} 单步绑定数超过 ${env.limits.maxBindingsPerRule}，已回滚整个输入`,
              { limit: env.limits.maxBindingsPerRule, lastEvent: popped?.type ?? null },
            );
          }
        }
      }
      if (isPersistent) {
        processedPersistent.push(rule.id);
        if (!effectiveByRule.has(rule.id)) effectiveByRule.set(rule.id, new Set());
      }

      const pushBindingChecks = (
        binding: { env: Record<string, string>; passedChecks: Array<{ index: number; kind: string; summary: string }> },
        fireId: string | undefined,
        exceptionPassed: boolean | null,
      ): void => {
        for (const c of binding.passedChecks) {
          conditionChecks.push({
            eventId: popped?.serial ?? null,
            ruleId: rule.id,
            subjectId: binding.env.self,
            binding: { ...binding.env },
            ...(fireId ? { fireId } : {}),
            index: c.index,
            kind: c.kind,
            summary: c.summary,
            passed: true,
          });
        }
        if (rule.exception && exceptionPassed !== null) {
          conditionChecks.push({
            eventId: popped?.serial ?? null,
            ruleId: rule.id,
            subjectId: binding.env.self,
            binding: { ...binding.env },
            ...(fireId ? { fireId } : {}),
            index: 'exception',
            kind: 'Exception',
            summary: `例外：${conditionSummary(rule.exception)}`,
            passed: exceptionPassed,
          });
        }
      };

      for (const binding of completeBindings) {
        const env = binding.env;
        const exceptionHit = rule.exception ? evalConditionBoolean(rule.exception, env, ctx) : false;
        if (exceptionHit) {
          pushBindingChecks(binding, undefined, true);
          misses.push({ ruleId: rule.id, subjectId: env.self, binding: env, reason: 'Exception' });
          continue;
        }
        const plan = planAction(rule, env, ctx);
        if (plan.status === 'skipped') {
          const fireId = `S${steps}.E${popped?.serial ?? 'R'}.${rule.id}.${fires.length}`;
          pushBindingChecks(binding, fireId, rule.exception ? false : null);
          fires.push({
            fireId,
            eventId: popped?.serial ?? null,
            producedEventIds: [],
            ruleId: rule.id,
            binding: env,
            action: rule.action.kind,
            status: 'skipped',
            reason: plan.reason,
            ...(plan.targetIds ? { targetIds: plan.targetIds } : {}),
          });
          misses.push({ ruleId: rule.id, subjectId: env.self, binding: env, reason: plan.reason ?? 'Skipped' });
          continue;
        }
        const fireId = `S${steps}.E${popped?.serial ?? 'R'}.${rule.id}.${fires.length}`;
        if (plan.proposal) plan.proposal.source.fireId = fireId;
        if (isPersistent) {
          const key = `${rule.id}|${stableStringify(env)}|${plan.targetKey ?? ''}`;
          effectiveByRule.get(rule.id)!.add(key);
          if (locks.has(key)) {
            // 已锁跳过：依旧记录完整绑定的条件真值（无 fireId），避免后续误判为无条件。
            pushBindingChecks(binding, undefined, rule.exception ? false : null);
            misses.push({ ruleId: rule.id, subjectId: env.self, binding: env, reason: 'AlreadyTriggered' });
            continue;
          }
          if (plan.status === 'ambiguous' || !plan.proposal) {
            // 目标并列异常/无提案：异常已记录，立即锁住避免复查重复刷异常
            immediateLocks.add(key);
          } else {
            // 提案型持久规则：把锁键挂在来源上，只有提案被实际接受（非同级互斥拒绝）才消耗锁
            plan.proposal.source.lockKey = key;
          }
          pushBindingChecks(binding, fireId, rule.exception ? false : null);
          collectPlan(collector, plan);
          fires.push({
            fireId,
            eventId: popped?.serial ?? null,
            producedEventIds: [],
            ruleId: rule.id,
            binding: env,
            action: rule.action.kind,
            status: plan.status === 'ambiguous' ? 'ambiguous' : plan.status === 'noop' ? 'noop' : 'proposed',
            ...(plan.targetIds ? { targetIds: plan.targetIds } : {}),
            ...(plan.reason ? { reason: plan.reason } : {}),
            graySource: rule.ownerKind === 'gray',
          });
        } else {
          pushBindingChecks(binding, fireId, rule.exception ? false : null);
          collectPlan(collector, plan);
          fires.push({
            fireId,
            eventId: popped?.serial ?? null,
            producedEventIds: [],
            ruleId: rule.id,
            binding: env,
            action: rule.action.kind,
            status: plan.status === 'ambiguous' ? 'ambiguous' : plan.status === 'noop' ? 'noop' : 'proposed',
            ...(plan.targetIds ? { targetIds: plan.targetIds } : {}),
            ...(plan.reason ? { reason: plan.reason } : {}),
            graySource: rule.ownerKind === 'gray',
          });
        }
      }
    }

    // 持久规则触发锁：条件变假/目标缺失则解除；本次首次触发则加锁
    const locksAdded: string[] = [];
    const locksRemoved: string[] = [];
    for (const rid of processedPersistent) {
      const effective = effectiveByRule.get(rid) ?? new Set<string>();
      const prefix = `${rid}|`;
      for (const key of [...locks]) {
        if (key.startsWith(prefix) && !effective.has(key)) {
          locks.delete(key);
          locksRemoved.push(key);
        }
      }
    }
    const applied = applyProposals(working, view, collector, round, makeEvent);
    diff.push(...applied.diff);
    conflictsTouched.push(...applied.conflictsTouched);
    for (const fire of fires) {
      if (fire.fireId) {
        fire.producedEventIds = [...(applied.producedEventIdsByFire[fire.fireId] ?? [])];
        if (fire.status === 'skipped') {
          fire.outcome = 'skipped';
        } else if (fire.status === 'ambiguous') {
          fire.outcome = 'ambiguous';
        } else if (applied.acceptedFireIds.includes(fire.fireId)) {
          fire.outcome = fire.status === 'noop' ? 'noop' : 'accepted';
        } else if (fire.fireId in applied.rejectedFireIds) {
          fire.outcome = 'rejected';
          fire.rejectionReason = applied.rejectedFireIds[fire.fireId];
        } else {
          fire.outcome = 'skipped';
          fire.rejectionReason = fire.rejectionReason ?? '提案未写入';
        }
      }
    }
    // 成功触发锁：立即锁 + 实际被接受提案所携带的锁键；被同级互斥拒绝的提案不消耗锁
    for (const key of [...immediateLocks, ...applied.acceptedLockKeys]) {
      if (!locks.has(key)) {
        locks.add(key);
        locksAdded.push(key);
      }
    }

    // 证明成立：证据有效 + 三项日志齐全 + 保留杯主人 = 倒影映照对象
    if (evidence) {
      const cupId = evidence.objectId;
      if (proofChainComplete(working, cupId)) {
        const reflectionId = getCorresponding(working, cupId, 'Reflection')[0];
        const reflected = reflectionId ? working.relations.reflects[reflectionId] : undefined;
        const owner = working.relations.belongs[cupId];
        if (reflected && owner === reflected) {
          if (addProofLedger(working, owner)) diff.push(`proof:${owner}`);
        }
      }
    }

    // 追加后继事件：同批排序后入队；队列上限检查
    const batch = normalizeEventBatch(applied.events);
    if (queue.length + batch.length > env.limits.maxQueue) {
      return abort(
        'QueueLimitExceeded',
        `推演无法收束：事件队列超过 ${env.limits.maxQueue} 项，已回滚整个输入`,
        { limit: env.limits.maxQueue, lastEvent: popped?.type ?? null },
      );
    }
    queue.push(...batch);
    for (const ev of batch) {
      eventsDispatchedPreview.push(ev);
      eventLog.push({
        step: steps,
        direction: 'dispatched',
        eventId: ev.serial,
        type: ev.type,
        sourceRuleId: ev.sourceRuleId,
        ...(ev.sourceFireIds ? { sourceFireIds: ev.sourceFireIds } : {}),
        ...(ev.subjectId ? { subjectId: ev.subjectId } : {}),
        ...(ev.targetId ? { targetId: ev.targetId } : {}),
        ...(ev.legal !== undefined ? { legal: ev.legal } : {}),
        ...(ev.members ? { members: ev.members } : {}),
      });
    }

    const goal = computeGoal(working, activeGrayRules);
    const afterStep = stableStringify(normalizeWorld(working));
    const factChanged = beforeStep !== afterStep;
    if (popped?.type === 'RoundStarted') {
      needsReview = priorNeedsReview || factChanged;
    } else {
      needsReview = factChanged;
    }

    trace.push({
      step: steps,
      kind: isReview ? 'review' : 'event',
      event: popped,
      eventId: popped?.serial ?? null,
      fires,
      misses,
      conditionChecks,
      conflictsTouched: sortedUnique(conflictsTouched),
      eventsDispatched: batch,
      diff,
      goalBefore: {
        completion: goalBeforeFull.completion,
        resolvedSeats: [...goalBeforeFull.resolvedSeats],
      },
      goal: { completion: goal.completion, resolvedSeats: [...goal.resolvedSeats] },
      triggerLocksAdded: locksAdded.sort(),
      triggerLocksRemoved: locksRemoved.sort(),
    });
    steps += 1;
  }

  // 证明成立后由系统启用灰色 G（在快照冻结前）
  for (const gid of Object.keys(env.grayRules).sort()) {
    const g = env.grayRules[gid];
    if (g.autoActivateOnProof && working.proofLedger.length > 0 && !activeGrayRules.includes(gid)) {
      activeGrayRules.push(gid);
    }
  }
  activeGrayRules.sort();

  const normalized = normalizeWorld(working);
  const goal = computeGoal(normalized, activeGrayRules);
  const locksSorted = [...locks].sort();
  const resultHash = computeResultHash({
    version: env.version,
    seed: env.seed,
    round,
    world: normalized,
    activePlayerRules,
    activeGrayRules,
    triggerLocks: locksSorted,
    evidenceAtInput,
    unlocks,
    goal,
  });
  return {
    ok: true,
    core: {
      world: normalized,
      round,
      activePlayerRules,
      activeGrayRules,
      triggerLocks: locksSorted,
      unlocks,
      goal,
      resultHash,
      trace,
      eventLog,
    },
  };
}

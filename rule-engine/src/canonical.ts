import { createHash } from 'node:crypto';
import type { WorldState, RuleDef } from './types.ts';

export function canonicalize(value: unknown): unknown {
  if (Array.isArray(value)) return value.map(canonicalize);
  if (value && typeof value === 'object') {
    const out: Record<string, unknown> = {};
    for (const key of Object.keys(value as Record<string, unknown>).sort()) {
      const v = (value as Record<string, unknown>)[key];
      if (v === undefined) continue;
      out[key] = canonicalize(v);
    }
    return out;
  }
  return value;
}

export function stableStringify(value: unknown): string {
  return JSON.stringify(canonicalize(value));
}

export function sha256(text: string): string {
  return createHash('sha256').update(text).digest('hex');
}

export function cloneJson<T>(value: T): T {
  return JSON.parse(JSON.stringify(value)) as T;
}

export function deepFreeze<T>(value: T): T {
  if (value && typeof value === 'object' && !Object.isFrozen(value)) {
    Object.freeze(value);
    for (const key of Object.keys(value as Record<string, unknown>)) {
      deepFreeze((value as Record<string, unknown>)[key]);
    }
  }
  return value;
}

export function sortedKeys<T>(record: Record<string, T>): Record<string, T> {
  const out: Record<string, T> = {};
  for (const key of Object.keys(record).sort()) out[key] = record[key];
  return out;
}

export function sortedUnique<T extends string>(values: Iterable<T>): T[] {
  return Array.from(new Set(values)).sort();
}

export function canonicalRule(rule: RuleDef | null | undefined): string {
  return rule ? stableStringify(rule) : 'null';
}

/** 把世界状态规范化为稳定顺序，同时返回新对象（不修改输入）。 */
export function normalizeWorld(world: WorldState): WorldState {
  const objects: WorldState['objects'] = {};
  for (const id of Object.keys(world.objects).sort()) {
    const obj = world.objects[id];
    objects[id] = {
      ...obj,
      identities: [...obj.identities].sort(),
    };
  }
  const relations: WorldState['relations'] = {
    belongs: sortedKeys(world.relations.belongs),
    seatedAt: sortedKeys(world.relations.seatedAt),
    follows: sortedKeys(world.relations.follows),
    facing: sortedKeys(world.relations.facing),
    observes: sortedKeys(world.relations.observes),
    reflects: sortedKeys(world.relations.reflects),
    corresponds: {},
  };
  for (const key of Object.keys(world.relations.corresponds).sort()) {
    relations.corresponds[key] = [...new Set(world.relations.corresponds[key])].sort();
  }
  const roundStats: WorldState['roundStats'] = {
    raiseRecords: [...world.roundStats.raiseRecords]
      .map((r) => ({ ...r }))
      .sort((a, b) =>
        `${a.guestId}|${a.seatId}|${a.cupId}`.localeCompare(`${b.guestId}|${b.seatId}|${b.cupId}`),
      ),
    legalLeaves: [...world.roundStats.legalLeaves]
      .map((r) => ({ ...r }))
      .sort((a, b) =>
        `${a.seatId}|${a.guestId}|${a.issuerRuleId}`.localeCompare(
          `${b.seatId}|${b.guestId}|${b.issuerRuleId}`,
        ),
      ),
    eventCounts: sortedKeys(world.roundStats.eventCounts),
    streaks: sortedKeys(world.roundStats.streaks),
    cumulative: sortedKeys(world.roundStats.cumulative),
  };
  const anomalies = [...world.anomalies]
    .map((a) => ({ ...a, details: canonicalize(a.details) as Record<string, unknown> }))
    .sort((a, b) => a.key.localeCompare(b.key));
  const conflicts = [...world.conflicts]
    .map((c) => ({
      ...c,
      values: c.values.map((v) => ({ ...v, sources: [...v.sources].sort() })),
      sources: [...c.sources].sort(),
    }))
    .sort((a, b) => a.key.localeCompare(b.key));
  const proofTags: WorldState['proofTags'] = {};
  for (const key of Object.keys(world.proofTags).sort()) proofTags[key] = { ...world.proofTags[key] };
  const frozenSeatPositions: WorldState['frozenSeatPositions'] = {};
  for (const key of Object.keys(world.frozenSeatPositions).sort()) {
    frozenSeatPositions[key] = world.frozenSeatPositions[key];
  }
  return {
    objects,
    relations,
    roundStats,
    anomalies,
    conflicts,
    proofTags,
    proofLedger: sortedUnique(world.proofLedger),
    frozenSeatPositions,
    ringOrder: [...world.ringOrder],
    focusId: world.focusId,
  };
}

export function worldForHash(world: WorldState): unknown {
  const normalized = normalizeWorld(world);
  return {
    objects: normalized.objects,
    relations: normalized.relations,
    roundStats: normalized.roundStats,
    anomalies: normalized.anomalies,
    conflicts: normalized.conflicts,
    proofTags: normalized.proofTags,
    proofLedger: normalized.proofLedger,
    frozenSeatPositions: normalized.frozenSeatPositions,
    ringOrder: normalized.ringOrder,
    focusId: normalized.focusId,
  };
}

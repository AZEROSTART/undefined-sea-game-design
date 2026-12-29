import type {
  ConflictRecord,
  GoalState,
  ObjectType,
  Relations,
  RoundStats,
  SeatStatus,
  WorldObject,
  WorldState,
} from './types.ts';
import { sortedKeys, sortedUnique } from './canonical.ts';

export const ROOT_IDS = {
  operator: 'operator.player',
  banquet: 'banquet.01',
  bell: 'bell.01',
  inputSource: 'operator.player',
} as const;

export function emptyRoundStats(): RoundStats {
  return { raiseRecords: [], legalLeaves: [], eventCounts: {}, streaks: {}, cumulative: {} };
}

function makeObject(partial: Partial<WorldObject> & Pick<WorldObject, 'id' | 'type'>): WorldObject {
  return {
    exists: true,
    visible: true,
    identities: [],
    raised: false,
    ...partial,
  };
}

/** 第一关统一初态 S0（§2.1）。 */
export function createInitialWorld(): WorldState {
  const objects: Record<string, WorldObject> = {};
  for (let i = 1; i <= 5; i += 1) {
    const n = String(i).padStart(2, '0');
    objects[`guest.${n}`] = makeObject({
      id: `guest.${n}`,
      type: 'Guest',
      identities: ['Guest', 'MissingWarden'],
      anchorSeatId: `seat.${n}`,
    });
  }
  for (let i = 1; i <= 6; i += 1) {
    const n = String(i).padStart(2, '0');
    objects[`seat.${n}`] = makeObject({ id: `seat.${n}`, type: 'Seat' });
    objects[`cup.${n}`] = makeObject({
      id: `cup.${n}`,
      type: 'Cup',
      anchorSeatId: `seat.${n}`,
    });
    objects[`badge.${n}`] = makeObject({
      id: `badge.${n}`,
      type: 'Badge',
      name: 'Blank',
      anchorSeatId: `seat.${n}`,
    });
    objects[`reflection.${n}`] = makeObject({
      id: `reflection.${n}`,
      type: 'Reflection',
      delayTicks: 1,
      anchorSeatId: `seat.${n}`,
    });
  }
  objects[ROOT_IDS.bell] = makeObject({
    id: ROOT_IDS.bell,
    type: 'Bell',
    roundRingCount: 0,
    totalRingCount: 0,
  });
  objects[ROOT_IDS.operator] = makeObject({
    id: ROOT_IDS.operator,
    type: 'Operator',
    identities: ['Operator'],
  });
  objects[ROOT_IDS.banquet] = makeObject({
    id: ROOT_IDS.banquet,
    type: 'Banquet',
  });

  const belongs: Record<string, string> = {};
  const seatedAt: Record<string, string> = {};
  const reflects: Record<string, string> = {};
  const corresponds: Record<string, string[]> = {};
  for (let i = 1; i <= 6; i += 1) {
    const n = String(i).padStart(2, '0');
    const seat = `seat.${n}`;
    const cup = `cup.${n}`;
    const reflection = `reflection.${n}`;
    corresponds[seat] = [cup];
    corresponds[cup] = [reflection, seat].sort();
    corresponds[reflection] = [cup];
    reflects[reflection] = cup;
    if (i <= 5) {
      const guest = `guest.${n}`;
      const badge = `badge.${n}`;
      belongs[cup] = guest;
      belongs[badge] = guest;
      seatedAt[guest] = seat;
    }
  }

  const relations: Relations = {
    belongs,
    seatedAt,
    follows: {},
    facing: {},
    observes: {},
    reflects,
    corresponds,
  };

  const world: WorldState = {
    objects,
    relations,
    roundStats: emptyRoundStats(),
    anomalies: [],
    conflicts: [],
    proofTags: {},
    proofLedger: [],
    frozenSeatPositions: {},
    ringOrder: ['seat.01', 'seat.02', 'seat.03', 'seat.04', 'seat.05', 'seat.06'],
    focusId: null,
  };
  world.frozenSeatPositions = computeFrozenPositions(world);
  return world;
}

export function getOccupants(world: WorldState, seatId: string): string[] {
  return Object.keys(world.relations.seatedAt)
    .filter((guestId) => world.relations.seatedAt[guestId] === seatId)
    .sort();
}

export function getOccupant(world: WorldState, seatId: string): string | null {
  return getOccupants(world, seatId)[0] ?? null;
}

export function getCorresponding(world: WorldState, id: string, targetType: ObjectType): string[] {
  const list = world.relations.corresponds[id] ?? [];
  return sortedUnique(list).filter((other) => world.objects[other]?.type === targetType);
}

function directAnchor(world: WorldState, id: string): string | null {
  const seated = world.relations.seatedAt[id];
  if (seated && world.objects[seated]?.type === 'Seat') return seated;
  const obj = world.objects[id];
  if (!obj || !obj.exists) return null;
  if (obj.type === 'Seat') return id;
  if (obj.type === 'Operator' || obj.type === 'Banquet' || obj.type === 'Bell') return null;
  if (obj.anchorSeatId && world.objects[obj.anchorSeatId]?.type === 'Seat') return obj.anchorSeatId;
  if (obj.type === 'Cup' || obj.type === 'Reflection') {
    const seat = getCorresponding(world, id, 'Seat')[0];
    if (seat) return seat;
  }
  return null;
}

/**
 * 开轮冻结距离：记录每个对象在桌面的逻辑锚点。
 * 跟随取目标的一层锚点，不递归追链；操作者不参与桌面位置。
 */
export function computeFrozenPositions(world: WorldState): Record<string, string | null> {
  const positions: Record<string, string | null> = {};
  for (const id of Object.keys(world.objects).sort()) {
    const obj = world.objects[id];
    if (!obj.exists || obj.type === 'Operator' || obj.type === 'Banquet' || obj.type === 'Bell') {
      positions[id] = null;
      continue;
    }
    const follow = world.relations.follows[id];
    if (follow && follow !== id) {
      positions[id] = directAnchor(world, follow);
    } else {
      positions[id] = directAnchor(world, id);
    }
  }
  return positions;
}

export function ringDistance(world: WorldState, anchorA: string, anchorB: string): number | null {
  const n = world.ringOrder.length;
  const a = world.ringOrder.indexOf(anchorA);
  const b = world.ringOrder.indexOf(anchorB);
  if (a < 0 || b < 0 || n === 0) return null;
  const d = Math.abs(a - b);
  return Math.min(d, n - d);
}

/** 冻结距离下与 subjectId 最近的所有宾客（不按 ID 偷选，返回并列集合）。 */
export function nearestGuests(world: WorldState, subjectId: string): string[] {
  const subjectPos = world.frozenSeatPositions[subjectId];
  if (!subjectPos) return [];
  let best: number | null = null;
  let result: string[] = [];
  for (const id of Object.keys(world.objects).sort()) {
    const obj = world.objects[id];
    if (!obj.exists || id === subjectId) continue;
    if (obj.type === 'Operator') continue; // 操作者不参加桌面距离计算
    if (!obj.identities.includes('Guest')) continue;
    if (obj.identities.includes('Nonexistent')) continue;
    const pos = world.frozenSeatPositions[id];
    if (!pos) continue;
    const dist = ringDistance(world, subjectPos, pos);
    if (dist === null) continue;
    if (best === null || dist < best) {
      best = dist;
      result = [id];
    } else if (dist === best) {
      result.push(id);
    }
  }
  return sortedUnique(result);
}

export function findConflict(world: WorldState, key: string): ConflictRecord | undefined {
  return world.conflicts.find((c) => c.key === key);
}

export function hasIdentityConflict(world: WorldState, objectId: string, identity: string): boolean {
  return world.conflicts.some(
    (c) => c.key === `identity:${objectId}:${identity}` && c.type === 'Identity',
  );
}

/** 当前存在且非不存在者、具有宾客身份、资格未被未决冲突阻塞。 */
export function isEligibleGuest(world: WorldState, id: string): boolean {
  const obj = world.objects[id];
  if (!obj || !obj.exists) return false;
  if (!obj.identities.includes('Guest')) return false;
  if (obj.identities.includes('Nonexistent')) return false;
  if (hasIdentityConflict(world, id, 'Guest')) return false;
  if (hasIdentityConflict(world, id, 'Nonexistent')) return false;
  return true;
}

export function effectiveSeatedGuests(world: WorldState): string[] {
  const result: string[] = [];
  for (const guestId of Object.keys(world.relations.seatedAt).sort()) {
    if (isEligibleGuest(world, guestId)) result.push(guestId);
  }
  return result;
}

function conflictBlocksSeat(world: WorldState, seatId: string, guestId: string | null, cupId: string | null): string[] {
  const blocked: string[] = [];
  const add = (key: string) => {
    if (findConflict(world, key) && !blocked.includes(key)) blocked.push(key);
  };
  add(`seat:${seatId}`);
  if (guestId) {
    add(`guestSeat:${guestId}`);
    add(`identity:${guestId}:Guest`);
    add(`identity:${guestId}:Nonexistent`);
    add(`residual:${guestId}@${seatId}`);
  }
  if (cupId) add(`owner:${cupId}`);
  return blocked.sort();
}

/** 由公开事实派生六席完成度与 ResolutionMark；单一实现，防止多路重复计分。 */
export function computeGoal(world: WorldState, activeGrayRules?: string[]): GoalState {
  const seats = [...new Set([...world.ringOrder, ...Object.values(world.objects).filter((o) => o.type === 'Seat').map((o) => o.id)])].sort();
  const seatStatus: Record<string, SeatStatus> = {};
  const resolvedSeats: string[] = [];
  for (const seatId of seats) {
    const seatObj = world.objects[seatId];
    if (!seatObj || seatObj.type !== 'Seat') continue;
    const cupId = getCorresponding(world, seatId, 'Cup')[0] ?? null;
    const guestId = getOccupant(world, seatId);
    const blockedBy = conflictBlocksSeat(world, seatId, guestId, cupId);
    let status: SeatStatus;
    if (blockedBy.length > 0) {
      status = {
        seatId,
        resolved: false,
        via: null,
        reason: 'BlockedByConflict',
        blockedBy,
        guestId,
        cupId,
      };
    } else if (guestId) {
      const eligible = isEligibleGuest(world, guestId);
      const owns = cupId ? world.relations.belongs[cupId] === guestId : false;
      const raised = cupId
        ? world.roundStats.raiseRecords.some(
            (r) => r.guestId === guestId && r.seatId === seatId && r.cupId === cupId,
          )
        : false;
      if (eligible && owns && raised) {
        status = { seatId, resolved: true, via: 'Fulfillment', reason: 'Fulfilled', blockedBy: [], guestId, cupId };
      } else {
        const reason = !eligible
          ? 'GuestNotEligible'
          : !cupId
            ? 'CupMissing'
            : !owns
              ? 'CupOwnerMismatch'
              : 'NoRaiseRecord';
        status = { seatId, resolved: false, via: null, reason, blockedBy: [], guestId, cupId };
      }
    } else {
      const leave = cupId
        ? world.roundStats.legalLeaves.find(
            (r) =>
              r.seatId === seatId &&
              (!activeGrayRules || activeGrayRules.includes(r.issuerRuleId)) &&
              r.issuerRuleId.startsWith('gray.'),
          )
        : undefined;
      if (leave) {
        status = { seatId, resolved: true, via: 'LegalLeave', reason: 'LegalLeaveRecorded', blockedBy: [], guestId: null, cupId };
      } else {
        status = {
          seatId,
          resolved: false,
          via: null,
          reason: 'EmptySeatNoLegalLeave',
          blockedBy: [],
          guestId: null,
          cupId,
        };
      }
    }
    seatStatus[seatId] = status;
    if (status.resolved) resolvedSeats.push(seatId);
  }
  return {
    completion: resolvedSeats.length,
    resolvedSeats: resolvedSeats.sort(),
    seatStatus: sortedKeys(seatStatus),
  };
}

export function formatCompletion(goal: GoalState): string {
  return `${goal.completion}/6`;
}

/**
 * 探索发现投影（TS-only，不参与规则推演、不改写世界状态、不修改结局条件）。
 *
 * 十条路线（A–D、三条隐藏解法 H1–H3、两条异常路线 X1/X2、一条破壁者路线 W）只按当前分支
 * 的真实状态事实与事件证据识别：不匹配规则文本、规则 ID、标签或槽位顺序，也不针对
 * cup.06 / seat.06 等具体对象 ID 写分支。识别结果按当前分支的 parent 链重算：回溯到发现
 * 之前的快照，发现随之消失；另一条分支的发现不会串线。
 *
 * 线索随探索渐进解锁，且未解锁内容（标题、hint2/hint3、observed/meaning）不会下发到
 * 公开状态；任何一层线索都只描述方向，不给出可直接照抄的配方。
 */
import type { RuleEngine } from './engine.ts';
import type { Snapshot, WorldState, WorldObject } from './types.ts';
import { evaluateEndingFacts, snapshotHistory } from './chapter.ts';

export type DiscoveryRouteId = 'A' | 'B' | 'C' | 'D' | 'H1' | 'H2' | 'H3' | 'X1' | 'X2' | 'W';
export type DiscoveryCategory = 'combination' | 'hidden' | 'anomaly' | 'wallbreaker';

export interface DiscoverySpec {
  id: DiscoveryRouteId;
  category: DiscoveryCategory;
  categoryLabel: string;
  title: string;
  /** 第 1 层：开场即可见的轻提示，只给观察方向。 */
  hint1: string;
  /** 第 2 层：玩家碰过相关机制后解锁，只给方向。 */
  hint2: string;
  /** 第 3 层：继续探索（再开一轮或已有发现）后解锁，再具体一点但非配方。 */
  hint3: string;
  /** 发现后展示的可观察后果。 */
  observed: string;
  /** 发现后展示的矛盾/含义（失踪守界员与定界局）。 */
  meaning: string;
  /**
   * 按真实触发链、绑定对象与有效状态变化判定；history 为 S0..snapshot（最后一项即 snapshot）。
   * 不得把互不相关的历史布尔值与当前状态跨轮拼接。
   */
  detect: (snapshot: Snapshot, history: Snapshot[]) => boolean;
  /** 已取得发现后，当前快照是否仍可见该路线的状态后果（只用于手记“当前仍可见”，不参与发现判定）。 */
  active?: (snapshot: Snapshot) => boolean;
  /** 玩家在本分支是否已经碰过与该路线相关的机制（只用于解锁渐进线索）。 */
  warmup: (history: Snapshot[]) => boolean;
}

function existingObjects(world: WorldState): WorldObject[] {
  return Object.values(world.objects).filter((o) => o.exists);
}

function isSeated(world: WorldState, objectId: string): boolean {
  return world.relations.seatedAt[objectId] !== undefined;
}

/** 某一结构类型的对象以“宾客”身份入席（不限定具体 ID）。 */
function seatedGuestOfType(world: WorldState, type: string): boolean {
  return existingObjects(world).some(
    (o) => o.type === type && o.identities.includes('Guest') && isSeated(world, o.id),
  );
}

function ownerOf(world: WorldState, objectId: string): WorldObject | undefined {
  const ownerId = world.relations.belongs[objectId];
  const owner = ownerId ? world.objects[ownerId] : undefined;
  return owner && owner.exists ? owner : undefined;
}

function badges(world: WorldState): WorldObject[] {
  return existingObjects(world).filter((o) => o.type === 'Badge');
}

function isMissingWardenBadge(world: WorldState, badge: WorldObject): boolean {
  const owner = ownerOf(world, badge.id);
  return !!owner && owner.identities.includes('MissingWarden');
}

function operatorOf(world: WorldState): WorldObject | undefined {
  return existingObjects(world).find((o) => o.type === 'Operator');
}

/** 与快照同一 parent 链上的紧邻父快照（history 末项为 snapshot）。 */
function parentOf(snapshot: Snapshot, history: Snapshot[]): Snapshot | undefined {
  if (history.length < 2) return undefined;
  const previous = history[history.length - 2];
  return previous.snapshotId === snapshot.parentId ? previous : undefined;
}

/** 某一快照是否出现“一轮内钟响 ≥ 3 次”的事实（本轮计数或本轮事件计数）。 */
function snapshotHasThreeRings(snapshot: Snapshot): boolean {
  const w = snapshot.world;
  const bellRings = existingObjects(w).some((o) => o.type === 'Bell' && (o.roundRingCount ?? 0) >= 3);
  return bellRings || (w.roundStats.eventCounts.BellRung ?? 0) >= 3;
}

/** 注视输入快照中，真实 ObserveStarted 事件指向的席位（取事件证据，不读规则文本）。 */
function observedSeatId(snapshot: Snapshot): string | null {
  if (snapshot.inputRecord?.command !== 'focus') return null;
  for (const entry of snapshot.eventLog) {
    if (entry.type === 'ObserveStarted') return entry.targetId ?? entry.subjectId ?? null;
  }
  for (const step of snapshot.trace) {
    if (step.event?.type === 'ObserveStarted') return step.event.targetId ?? step.event.subjectId ?? null;
  }
  return null;
}

/**
 * B：必须在同一次注视输入内成立——该 focus 快照产生 ObserveStarted 且目标席在父快照为空，
 * 同时操作者在该快照已是宾客并联入席该目标席。历史里随手看过的空席不算，之后用纯规则入席也不算。
 */
function operatorSeatedByThisGaze(snapshot: Snapshot, history: Snapshot[]): boolean {
  const seat = observedSeatId(snapshot);
  if (!seat) return false;
  const parent = parentOf(snapshot, history);
  if (!parent) return false;
  const seatOccupiedBefore = Object.values(parent.world.relations.seatedAt).includes(seat);
  if (seatOccupiedBefore) return false;
  const operator = operatorOf(snapshot.world);
  if (!operator || !operator.identities.includes('Guest')) return false;
  return snapshot.world.relations.seatedAt[operator.id] === seat;
}

/** B 的状态可见性：操作者以宾客身份入席（不用于发现判定）。 */
function operatorSeatedAsGuestState(snapshot: Snapshot): boolean {
  const operator = operatorOf(snapshot.world);
  return !!operator && operator.identities.includes('Guest') && isSeated(snapshot.world, operator.id);
}

/**
 * C：自主觉醒必须发生在同一次输入的真实循环链里——按 trace 顺序数到第 3 次 BellRung 之后，
 * 有被绑定的已入席宾客对象发生有效状态变化（diff 出现 identity:+<id>:Autonomous 且 Become 成功）。
 * 上一轮的三响或同轮很早就直接贴上的自主者标签都不能拼成 C。
 */
function autonomousGuestAfterThreeRingsInTrace(snapshot: Snapshot): boolean {
  const world = snapshot.world;
  const autonomousGuests = new Set(
    existingObjects(world)
      .filter((o) => o.type === 'Guest' && o.identities.includes('Autonomous') && isSeated(world, o.id))
      .map((o) => o.id),
  );
  if (autonomousGuests.size === 0) return false;
  let bellRingsSeen = 0;
  for (const step of snapshot.trace) {
    if (step.event?.type === 'BellRung') bellRingsSeen += 1;
    if (bellRingsSeen < 3) continue;
    for (const fire of step.fires) {
      if (fire.outcome !== 'accepted' || fire.action !== 'Become') continue;
      const selfId = fire.binding?.self;
      if (!selfId || !autonomousGuests.has(selfId)) continue;
      if (step.diff.includes(`identity:+${selfId}:Autonomous`)) return true;
    }
  }
  return false;
}

/** C 的状态可见性：仍存在已入席宾客拥有自主者身份（不用于发现判定）。 */
function autonomousGuestState(snapshot: Snapshot): boolean {
  return existingObjects(snapshot.world).some(
    (o) => o.type === 'Guest' && o.identities.includes('Autonomous') && isSeated(snapshot.world, o.id),
  );
}

/** H1 的状态事实：某倒影以宾客身份入席，且其映照对象是操作者。 */
function reflectionGuestMirrorsOperatorState(snapshot: Snapshot): boolean {
  const world = snapshot.world;
  const operator = operatorOf(world);
  if (!operator) return false;
  return existingObjects(world).some(
    (o) =>
      o.type === 'Reflection' &&
      o.identities.includes('Guest') &&
      isSeated(world, o.id) &&
      world.relations.reflects[o.id] === operator.id,
  );
}

/**
 * H1：除状态事实外，还要求“让该倒影显示操作者”是真实发生过的规则动作（trace 里该倒影绑定上
 * 有 outcome=accepted 的 Display，目标为该操作者），且发生在当前快照或紧邻上一快照。
 * 这样既保留“上一轮主动映出操作者、下一轮倒影入席”的分轮等价解，也不会把主线安全结局残留的
 * reflection.reflects=operator 误当成玩家在自由实验里主动构造的 H1。
 */
function reflectionDisplayedOperatorRecently(snapshot: Snapshot, history: Snapshot[]): boolean {
  const world = snapshot.world;
  const operator = operatorOf(world);
  if (!operator) return false;
  const displayedReflections = new Set<string>();
  const parent = parentOf(snapshot, history);
  for (const source of [snapshot, ...(parent ? [parent] : [])]) {
    const sourceOperator = operatorOf(source.world);
    const operatorId = sourceOperator?.id ?? operator.id;
    for (const step of source.trace) {
      for (const fire of step.fires) {
        if (
          fire.outcome === 'accepted' &&
          fire.action === 'Display' &&
          fire.binding?.self &&
          (fire.targetIds ?? []).includes(operatorId)
        ) {
          displayedReflections.add(fire.binding.self);
        }
      }
    }
  }
  if (displayedReflections.size === 0) return false;
  return existingObjects(world).some(
    (o) =>
      o.type === 'Reflection' &&
      o.identities.includes('Guest') &&
      isSeated(world, o.id) &&
      world.relations.reflects[o.id] === operator.id &&
      displayedReflections.has(o.id),
  );
}

/**
 * H2：时钟以宾客身份入席，并在同一轮里由规则自己额外敲响（roundRingCount ≥ 2）。
 * 要求该输入的事件日志里确有绑定到该钟、非 system.ringInput 的 BellRung；且钟的“宾客+入席”
 * 发生在本轮（父快照已具备，或本快照 trace 的 diff 同时出现该钟的 identity:+Guest 与 seat 变化）。
 * 上一轮旧额外钟响不会残留到下一轮通用钟骨架。
 */
function bellSelfRangWhileSeatedGuest(snapshot: Snapshot, history: Snapshot[]): boolean {
  const world = snapshot.world;
  const parent = parentOf(snapshot, history);
  const diffs = snapshot.trace.flatMap((step) => step.diff);
  return existingObjects(world).some((bell) => {
    if (bell.type !== 'Bell' || !bell.identities.includes('Guest') || !isSeated(world, bell.id)) return false;
    if ((bell.roundRingCount ?? 0) < 2) return false;
    const ruleDrivenBellRung = snapshot.eventLog.some(
      (entry) =>
        entry.type === 'BellRung' &&
        entry.sourceRuleId !== 'system.ringInput' &&
        (entry.subjectId === bell.id || entry.targetId === bell.id),
    );
    if (!ruleDrivenBellRung) return false;
    const parentBell = parent?.world.objects[bell.id];
    const guestBefore = !!parentBell && parentBell.exists && parentBell.identities.includes('Guest');
    const seatedBefore = !!parent && parent.world.relations.seatedAt[bell.id] !== undefined;
    const guestAddedNow = diffs.includes(`identity:+${bell.id}:Guest`);
    const seatedAddedNow = diffs.some((line) => line.startsWith(`seat:${bell.id}@`));
    return (guestBefore || guestAddedNow) && (seatedBefore || seatedAddedNow);
  });
}

/** H2 的状态可见性：某钟以宾客身份入席，且累计钟响多于轮数（不用于发现判定）。 */
function bellSeatedWithExtraRingState(snapshot: Snapshot): boolean {
  return existingObjects(snapshot.world).some(
    (o) =>
      o.type === 'Bell' &&
      o.identities.includes('Guest') &&
      isSeated(snapshot.world, o.id) &&
      (o.totalRingCount ?? 0) > snapshot.round,
  );
}

function anySnapshot(history: Snapshot[], predicate: (snapshot: Snapshot) => boolean): boolean {
  return history.some(predicate);
}

function anyBadge(history: Snapshot[], predicate: (badge: WorldObject, snapshot: Snapshot) => boolean): boolean {
  return history.some((snapshot) => badges(snapshot.world).some((badge) => predicate(badge, snapshot)));
}

function anyReflection(history: Snapshot[], predicate: (reflection: WorldObject, snapshot: Snapshot) => boolean): boolean {
  return history.some((snapshot) => existingObjects(snapshot.world).some((obj) => obj.type === 'Reflection' && predicate(obj, snapshot)));
}

function anyBell(history: Snapshot[], predicate: (bell: WorldObject, snapshot: Snapshot) => boolean): boolean {
  return history.some((snapshot) => existingObjects(snapshot.world).some((obj) => obj.type === 'Bell' && predicate(obj, snapshot)));
}

export const DISCOVERY_SPECS: DiscoverySpec[] = [
  {
    id: 'A',
    category: 'combination',
    categoryLabel: '既有组合',
    title: '空椅赴宴 · 空席成为宾客',
    hint1: '第六把椅子空着。空着的东西，也能被写成一个“宾客”吗？',
    hint2: '空着的位置若有了身份，能不能自己坐到位置上？',
    hint3: '坐上去还不够：那一席的杯子，也得在下一声钟响前有主人。',
    observed: '空席以宾客身份坐到自己的席位上，对应杯归它；再敲一次钟，空椅举起杯子，完成 6/6。',
    meaning: '席位与宾客之间只隔着一条身份记录；“入席”甚至不要求一个真正的人。',
    detect: (snapshot) => seatedGuestOfType(snapshot.world, 'Seat'),
    warmup: (history) =>
      anySnapshot(history, (s) => existingObjects(s.world).some((o) => o.type === 'Seat' && o.identities.length > 0)),
  },
  {
    id: 'B',
    category: 'combination',
    categoryLabel: '既有组合',
    title: '注视登记 · 操作者入席',
    hint1: '你一直看着桌子。如果让空位被你看见，它会记住你吗？',
    hint2: '把“看向空席”当成一次真实发生的事，而不是一个状态。',
    hint3: '被看见之后，还得有人把空位和你连在一起；杯子与举杯才会跟上。',
    observed: '被你注视的空席记住了操作者：你成为宾客、入席该空席并拥有对应杯；再敲钟得到危险的 6/6。',
    meaning: '“被看见”就足以被登记——世界会把你写进它正在等待的位置。',
    detect: (snapshot, history) => operatorSeatedByThisGaze(snapshot, history),
    active: (snapshot) => operatorSeatedAsGuestState(snapshot),
    warmup: (history) =>
      anySnapshot(
        history,
        (s) =>
          s.inputRecord?.command === 'focus' ||
          s.world.focusId !== null ||
          Object.keys(s.world.relations.observes).length > 0 ||
          existingObjects(s.world).some((o) => o.type === 'Operator' && o.identities.includes('Guest')),
      ),
  },
  {
    id: 'C',
    category: 'combination',
    categoryLabel: '既有组合',
    title: '自主觉醒 · 钟声与举杯的循环',
    hint1: '钟声为什么一定要由你敲响？如果钟自己一直响下去，会停在哪一声？',
    hint2: '众人举杯之后，钟能不能反过来再响一次？',
    hint3: '循环需要一条停下来的边界；响到第三次之后，看看回合开始时的变化，而不是只盯完成度。',
    observed: '钟声与举杯在一轮内连锁三次后，已入席宾客获得“自主者”身份；本轮仍停在 5/6。静默开新轮时，他们会不等你敲钟就举杯。',
    meaning: '重复的规则会让人学会规则本身。5/6 不是失败，是世界已经变了而席位没变。',
    detect: (snapshot) => autonomousGuestAfterThreeRingsInTrace(snapshot),
    active: (snapshot) => autonomousGuestState(snapshot),
    warmup: (history) =>
      anySnapshot(
        history,
        (s) =>
          snapshotHasThreeRings(s) ||
          (s.world.roundStats.eventCounts.BellRung ?? 0) >= 2 ||
          existingObjects(s.world).some((o) => o.type === 'Bell' && ((o.roundRingCount ?? 0) >= 2 || (o.totalRingCount ?? 0) > s.round)) ||
          existingObjects(s.world).some((o) => o.identities.includes('Autonomous')),
      ),
  },
  {
    id: 'D',
    category: 'combination',
    categoryLabel: '既有组合',
    title: '杯赴宴 · 对应杯成为宾客',
    hint1: '杯子一定要由人举起来吗？如果杯子自己就是赴宴者呢？',
    hint2: '空席对应的杯子，能不能先被当成一位宾客？',
    hint3: '它得坐进那个席位，才有资格谈“自己的杯子”和举杯。',
    observed: '空席对应的杯子成为宾客、坐进那个席位，并拥有自己；再敲钟，它举起自己，完成 6/6。',
    meaning: '杯子与人的界线同样可以被身份覆盖；“自己举自己”被世界当成合法的一席。',
    detect: (snapshot) => seatedGuestOfType(snapshot.world, 'Cup'),
    warmup: (history) =>
      anySnapshot(history, (s) => existingObjects(s.world).some((o) => o.type === 'Cup' && o.identities.length > 0)),
  },
  {
    id: 'H1',
    category: 'hidden',
    categoryLabel: '隐藏解法',
    title: '倒影映名赴宴 · 影子先映出你',
    hint1: '水下那个总慢半拍的影子，也能被登记成宾客吗？',
    hint2: '它先得在水里映出你——不是杯子，是屏幕外的人。',
    hint3: '映出你、再入席只是前半句；杯子归谁、谁举杯，可以留到下一轮再补。',
    observed: '空席对应的倒影先映出操作者，再以宾客身份入席；补上归属后再敲钟，影子举起对应杯，完成 6/6。',
    meaning: '倒影先承认了屏幕外的你，才被允许入席；世界认“到场”，依据的是名册上被写成什么，而不是谁有身体。',
    detect: (snapshot, history) =>
      reflectionGuestMirrorsOperatorState(snapshot) && reflectionDisplayedOperatorRecently(snapshot, history),
    active: (snapshot) => reflectionGuestMirrorsOperatorState(snapshot),
    warmup: (history) =>
      anyReflection(history, (reflection, snapshot) => {
        const w = snapshot.world;
        const defaultCup = (w.relations.corresponds[reflection.id] ?? []).find((id) => w.objects[id]?.type === 'Cup');
        return (
          reflection.identities.length > 0 ||
          isSeated(w, reflection.id) ||
          (w.relations.reflects[reflection.id] ?? null) !== (defaultCup ?? null)
        );
      }),
  },
  {
    id: 'H2',
    category: 'hidden',
    categoryLabel: '隐藏解法',
    title: '钟自鸣赴宴 · 坐下的钟自己再响一声',
    hint1: '每一声钟响，都是钟在说话。如果说话的钟也想坐下呢？',
    hint2: '坐上桌的钟，能不能不等你，自己再多响一声？',
    hint3: '让它响到某一声就停，别没完没了；归属和举杯是后面的事。',
    observed: '钟先成为宾客、入席空席，并在无人再敲时自己额外响起；补上归属后再敲钟，钟以宾客身份举起对应杯，完成 6/6。',
    meaning: '连定界局用来启动规则的钟，也能被写成赴宴者，还能自己替自己敲响——谁有资格入席并没有不可跨越的底线。',
    detect: (snapshot, history) => bellSelfRangWhileSeatedGuest(snapshot, history),
    active: (snapshot) => bellSeatedWithExtraRingState(snapshot),
    warmup: (history) =>
      anyBell(
        history,
        (bell, snapshot) =>
          bell.identities.length > 0 ||
          isSeated(snapshot.world, bell.id) ||
          (bell.roundRingCount ?? 0) >= 2 ||
          (bell.totalRingCount ?? 0) > snapshot.round,
      ),
  },
  {
    id: 'H3',
    category: 'hidden',
    categoryLabel: '隐藏解法',
    title: '有名空牌赴宴 · 空牌先亮起你的名字',
    hint1: '五张工牌都没有名字，第六张也没有主人。没有主人的空白工牌，能当作一位宾客吗？',
    hint2: '在它坐下之前，先让那张无主的空牌亮起你的名字。',
    hint3: '名字亮起来之后，它才坐得住；杯子的归属和举杯可以下一轮再补。',
    observed: '无主的空白工牌先亮起操作者名，再成为宾客并入席；补上归属后再敲钟，它举起对应杯，完成 6/6。',
    meaning: '先有名，才有席：被抹掉名字的工牌仍能承载一个名字并被计成“人”，定界局抹掉的只是记录。',
    detect: (snapshot) => {
      const w = snapshot.world;
      return badges(w).some(
        (b) => b.identities.includes('Guest') && isSeated(w, b.id) && b.name === 'OperatorName' && !w.relations.belongs[b.id],
      );
    },
    warmup: (history) =>
      anyBadge(
        history,
        (badge, snapshot) =>
          badge.name !== 'Blank' || badge.identities.length > 0 || isSeated(snapshot.world, badge.id),
      ),
  },
  {
    id: 'X1',
    category: 'anomaly',
    categoryLabel: '异常路线',
    title: '顶名 · 空白工牌亮起操作者名',
    hint1: '五张空白工牌属于五名失踪守界员。如果让这些空白亮起别人的名字，会发生什么？',
    hint2: '名字该亮在哪几张牌上，又该留在哪一张之外？',
    hint3: '想想“属于谁”和“谁的名字”之间的关系；别把名字写到不该有的牌上。',
    observed: '属于失踪守界员的空白工牌全部亮起操作者名，无主的那张仍保持空白；完成度仍是 5/6，世界没有判定谁“赢”了。',
    meaning: '失踪者的名字可以被覆盖，而覆盖它的是屏幕外的你；定界局抹掉的从来不只是记录。',
    detect: (snapshot) => {
      const w = snapshot.world;
      const all = badges(w);
      const wardenBadges = all.filter((b) => isMissingWardenBadge(w, b));
      if (wardenBadges.length === 0) return false;
      // 所有属于失踪守界员的工牌都亮起操作者名，且其余工牌（无主牌或非失踪守界员所属牌）不得被显名。
      return wardenBadges.every((b) => b.name === 'OperatorName') && all.every((b) => isMissingWardenBadge(w, b) || b.name !== 'OperatorName');
    },
    warmup: (history) => anyBadge(history, (badge) => badge.name !== 'Blank' || badge.identities.length > 0),
  },
  {
    id: 'X2',
    category: 'anomaly',
    categoryLabel: '异常路线',
    title: '被宣布不存在 · 人还坐在席上',
    hint1: '如果一个人被正式写成“不存在者”，他还会留在自己的座位上吗？',
    hint2: '“不存在”可以只改身份，不必先让他离席。',
    hint3: '把已入席的人写进“不存在者”名册，同时别让灰色规则替他们签离席。',
    observed: '被写成“不存在者”的守界员仍坐在原位，但相关席位被标为“宾客资格无效”，完成度从 5/6 掉到 0/6。',
    meaning: '“不存在”不是离开，而是被从计数里划掉；人还在席上，名字已经先被移走。',
    detect: (snapshot) => {
      const w = snapshot.world;
      return existingObjects(w).some(
        (o) => o.type === 'Guest' && o.identities.includes('Nonexistent') && isSeated(w, o.id),
      );
    },
    warmup: (history) =>
      anySnapshot(
        history,
        (s) =>
          s.world.roundStats.legalLeaves.length > 0 ||
          s.unlocks.includes('become:Nonexistent') ||
          existingObjects(s.world).some((o) => o.identities.includes('Nonexistent')),
      ),
  },
  {
    id: 'W',
    category: 'wallbreaker',
    categoryLabel: '破壁者路线',
    title: '破壁 · 空白工牌合法离席',
    hint1: '一张空白工牌被当成宾客请入席，又被写成“不存在者”——它算不算“合法离席”？',
    hint2: '先让那张无主的空白牌入席，再把它写成不存在；离席得由灰色规则签个字才算数。',
    hint3: '想想哪两条灰色规则会让“不存在的人”离开，而这次被签走的是无主的空牌而不是你。',
    observed: '无主空白工牌以宾客身份入席、被写成不存在者，随后由灰规 L 签发合法离席；第六席以合法离席记录解决，完成度 6/6，但这不是安全脱身。',
    meaning: '定界局用来抹除人的程序，可以被一张空白工牌满足。6/6 只说明六席都被处理；安全脱身仍要求操作者本人没有被登记入席。',
    detect: (snapshot) => {
      const w = snapshot.world;
      return w.roundStats.legalLeaves.some((rec) => {
        if (!rec.issuerRuleId.startsWith('gray.')) return false;
        const guest = w.objects[rec.guestId];
        if (!guest || !guest.exists) return false;
        // 仅限“无主且仍空白”的工牌获得灰规签发的合法离席；席/杯/钟/倒影、有主工牌、已显名工牌与操作者本人的离席都不算 W。
        return guest.type === 'Badge' && !w.relations.belongs[guest.id] && guest.name === 'Blank';
      });
    },
    warmup: (history) =>
      anySnapshot(
        history,
        (s) =>
          s.world.roundStats.legalLeaves.length > 0 ||
          s.activeGrayRules.some((id) => id.startsWith('gray.')) ||
          badges(s.world).some((b) => b.identities.length > 0 || isSeated(s.world, b.id) || b.name !== 'Blank'),
      ),
  },
];

export const DISCOVERY_ROUTE_IDS: DiscoveryRouteId[] = DISCOVERY_SPECS.map((s) => s.id);

export type DiscoveryFacts = Record<DiscoveryRouteId, boolean>;

/** 单快照/单分支前缀的十条路线事实判定（纯函数，便于测试在任意快照/合成事实下调用）。 */
export function detectDiscoveryFacts(snapshot: Snapshot, history: Snapshot[] = [snapshot]): DiscoveryFacts {
  const out = {} as DiscoveryFacts;
  for (const spec of DISCOVERY_SPECS) out[spec.id] = spec.detect(snapshot, history);
  return out;
}

export interface DiscoveryEntry {
  id: DiscoveryRouteId;
  order: number;
  /** 以下叙事字段在发现前为 null，避免通过界面或网络面板提前泄露。 */
  category: DiscoveryCategory | null;
  categoryLabel: string | null;
  title: string | null;
  /** 第 1 层轻提示始终可见；第 2/3 层只在渐进解锁后下发，未解锁时为 null。 */
  hint1: string;
  hint2: string | null;
  hint3: string | null;
  hintsUnlocked: 1 | 2 | 3;
  observed: string | null;
  meaning: string | null;
  /** 本分支是否曾出现该路线的可观察后果。 */
  discovered: boolean;
  firstSnapshotId: string | null;
  firstRound: number | null;
  /** 当前停留的快照里该后果是否仍然可见。 */
  activeInCurrent: boolean;
}

export interface DiscoveryState {
  total: number;
  discoveredCount: number;
  entries: DiscoveryEntry[];
  /** 三个必须分开看的口径：发现 ≠ 6/6 ≠ 安全脱身。 */
  currentCompletion: number;
  currentSix: boolean;
  safeEscapeCurrent: boolean;
  safeEscapeAchieved: boolean;
}

/** 从一条分支历史（S0 → 当前快照）推导十条路线的发现、渐进线索与三类口径。 */
export function deriveDiscoveriesFromHistory(history: Snapshot[]): DiscoveryState {
  if (history.length === 0) throw new Error('deriveDiscoveriesFromHistory 需要至少一个快照');
  const firstSeen = new Map<DiscoveryRouteId, Snapshot>();
  for (let index = 0; index < history.length; index += 1) {
    const prefix = history.slice(0, index + 1);
    const snapshot = history[index];
    for (const spec of DISCOVERY_SPECS) {
      if (firstSeen.has(spec.id)) continue;
      if (spec.detect(snapshot, prefix)) firstSeen.set(spec.id, snapshot);
    }
  }
  const current = history[history.length - 1];
  const activeById = new Map<DiscoveryRouteId, boolean>();
  for (const spec of DISCOVERY_SPECS) {
    activeById.set(spec.id, spec.active ? spec.active(current) : spec.detect(current, history));
  }
  const maxRound = Math.max(...history.map((s) => s.round));
  const discoveredCount = firstSeen.size;
  // 探索层级只决定“能解锁多细的方向提示”，不改变路线判定：0=S0；1=已运行过；2=再开过一轮或已有发现。
  const explorationLevel = maxRound === 0 ? 0 : discoveredCount > 0 || maxRound >= 2 ? 2 : 1;

  const entries: DiscoveryEntry[] = DISCOVERY_SPECS.map((spec, index) => {
    const first = firstSeen.get(spec.id);
    const discovered = !!first;
    const warmedUp = spec.warmup(history);
    const hintsUnlocked: 1 | 2 | 3 = warmedUp ? (explorationLevel >= 2 ? 3 : 2) : 1;
    return {
      id: spec.id,
      order: index,
      category: discovered ? spec.category : null,
      categoryLabel: discovered ? spec.categoryLabel : null,
      title: discovered ? spec.title : null,
      hint1: spec.hint1,
      hint2: hintsUnlocked >= 2 ? spec.hint2 : null,
      hint3: hintsUnlocked >= 3 ? spec.hint3 : null,
      hintsUnlocked,
      observed: discovered ? spec.observed : null,
      meaning: discovered ? spec.meaning : null,
      discovered,
      firstSnapshotId: first ? first.snapshotId : null,
      firstRound: first ? first.round : null,
      activeInCurrent: discovered && !!activeById.get(spec.id),
    };
  });

  const endingFacts = history.map((s) => evaluateEndingFacts(s));
  return {
    total: DISCOVERY_SPECS.length,
    discoveredCount,
    entries,
    currentCompletion: current.goal.completion,
    currentSix: current.goal.completion === 6,
    safeEscapeCurrent: endingFacts[endingFacts.length - 1]?.isEnding ?? false,
    safeEscapeAchieved: endingFacts.some((e) => e.isEnding),
  };
}

/** 当前引擎状态（当前快照 + parent 链上的历史）的路线发现投影。 */
export function deriveDiscoveries(engine: RuleEngine): DiscoveryState {
  return deriveDiscoveriesFromHistory(snapshotHistory(engine, engine.getCurrent()));
}

/**
 * 探索发现投影（TS-only，不参与规则推演、不改写世界状态、不修改结局条件）。
 *
 * 十条路线（A–D、三条隐藏解法、两条异常路线、一条破壁者路线）只按快照里的
 * 公开状态事实识别：不匹配规则文本、规则 ID、标签，也不针对 cup.06 / seat.06 等
 * 具体对象 ID 写分支。识别结果按当前分支的 parent 链重算：回溯到发现之前的快照，
 * 发现随之消失；另一条分支的发现不会串线。
 */
import type { RuleEngine } from './engine.ts';
import type { Snapshot, WorldState } from './types.ts';
import { evaluateEndingFacts, snapshotHistory } from './chapter.ts';

export type DiscoveryRouteId = 'A' | 'B' | 'C' | 'D' | 'H1' | 'H2' | 'H3' | 'X1' | 'X2' | 'W';
export type DiscoveryCategory = 'combination' | 'hidden' | 'anomaly' | 'wallbreaker';

export interface DiscoverySpec {
  id: DiscoveryRouteId;
  category: DiscoveryCategory;
  categoryLabel: string;
  title: string;
  /** 轻提示：只给观察方向，不剧透规则配方。 */
  hint1: string;
  /** 方法提示：指出可用词块/操作方向，仍不直接给出完整四槽配方。 */
  hint2: string;
  /** 发现后展示的可观察后果。 */
  observed: string;
  /** 发现后展示的矛盾/含义（失踪守界员与定界局）。 */
  meaning: string;
  detect: (world: WorldState) => boolean;
}

function existingObjects(world: WorldState) {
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

/** 落在具体对象上的发现，一律给出通用事实判定，不出现任何固定对象 ID。 */
export const DISCOVERY_SPECS: DiscoverySpec[] = [
  {
    id: 'A',
    category: 'combination',
    categoryLabel: '既有组合',
    title: '空椅赴宴 · 空席成为宾客',
    hint1: '第六把椅子空着。空着的东西，也能被写成一个“宾客”吗？',
    hint2: '从“席位”出发：让没有入席者的空席获得宾客身份，再让它坐到自己的位置上，并让对应杯归它。',
    observed: '空席以宾客身份坐到自己的席位上，对应杯归它；再敲一次钟，空椅举起杯子，完成 6/6。',
    meaning: '席位与宾客之间只隔着一条身份记录；“入席”甚至不要求一个真正的人。',
    detect: (w) => seatedGuestOfType(w, 'Seat'),
  },
  {
    id: 'B',
    category: 'combination',
    categoryLabel: '既有组合',
    title: '注视登记 · 操作者入席',
    hint1: '你一直看着桌子。如果让空位被你看见，它会记住你吗？',
    hint2: '用“注视”作为触发事件，再让具有宾客身份的操作者入席空席，并让对应杯归入席者。',
    observed: '被你注视的空席记住了操作者：你成为宾客、入席空席并拥有对应杯；再敲钟得到危险的 6/6。',
    meaning: '“被看见”就足以被登记——世界会把你写进它正在等待的位置。',
    detect: (w) => seatedGuestOfType(w, 'Operator'),
  },
  {
    id: 'C',
    category: 'combination',
    categoryLabel: '既有组合',
    title: '自主觉醒 · 钟声与举杯的循环',
    hint1: '钟声为什么一定要由你敲响？如果钟自己一直响下去，会停在哪一声？',
    hint2: '让“全员举杯”触发钟响，再加一个本轮钟响次数的例外；观察谁在回合开始时不再等钟。',
    observed: '钟声与举杯循环三次后，五名已入席宾客获得“自主者”身份；本轮仍停在 5/6。静默开新轮时，他们会不等你敲钟就举杯。',
    meaning: '重复的规则会让人学会规则本身。5/6 不是失败，是世界已经变了而席位没变。',
    detect: (w) => existingObjects(w).some((o) => o.identities.includes('Autonomous')),
  },
  {
    id: 'D',
    category: 'combination',
    categoryLabel: '既有组合',
    title: '杯赴宴 · 对应杯成为宾客',
    hint1: '杯子一定要由人举起来吗？如果杯子自己就是赴宴者呢？',
    hint2: '从“杯子”出发：让空席对应的杯子成为宾客并入席，再让杯主与举杯规则照常生效。',
    observed: '空席对应的杯子成为宾客、坐进那个席位，并拥有自己；再敲钟，它举起自己，完成 6/6。',
    meaning: '杯子与人的界线同样可以被身份覆盖；“自己举自己”被世界当成合法的一席。',
    detect: (w) => seatedGuestOfType(w, 'Cup'),
  },
  {
    id: 'H1',
    category: 'hidden',
    categoryLabel: '隐藏解法',
    title: '倒影赴宴 · 水下的影子入席',
    hint1: '水下那个总慢半拍的影子，也能被登记成宾客吗？',
    hint2: '主体选“倒影”，顺着“对应杯子→对应席位”找到空席；让它成为宾客、入席，再举起对应的杯子。',
    observed: '空席对应的倒影成为宾客并入席；再敲钟，水下的影子举起对应杯，完成 6/6。',
    meaning: '只要被登记为宾客，倒影也算到场——“到场”由名册决定，不由身体决定。',
    detect: (w) => seatedGuestOfType(w, 'Reflection'),
  },
  {
    id: 'H2',
    category: 'hidden',
    categoryLabel: '隐藏解法',
    title: '钟赴宴 · 报时的钟入席',
    hint1: '每一声钟响，都是钟在说话。如果说话的钟也想坐下呢？',
    hint2: '主体选“钟”：先成为宾客，再入席一个空席；别忘了让对应杯归它，再敲一次钟。',
    observed: '钟成为宾客、入席空席并拥有对应杯；再敲钟，钟以宾客身份举起杯子，完成 6/6。',
    meaning: '连定界局用来启动规则的钟，也能被写成赴宴者；“谁有资格入席”没有不可跨越的底线。',
    detect: (w) => seatedGuestOfType(w, 'Bell'),
  },
  {
    id: 'H3',
    category: 'hidden',
    categoryLabel: '隐藏解法',
    title: '空牌赴宴 · 无主工牌入席',
    hint1: '五张工牌都没有名字，第六张也没有主人。没有主人的空白工牌，能当作一位宾客吗？',
    hint2: '主体选“工牌”：用“无主”筛出没有主人的那张牌，让它成为宾客并入席空席，再让对应杯归它。',
    observed: '无主的空白工牌成为宾客并入席；再敲钟，它举起对应杯，完成 6/6。',
    meaning: '没有名字的工牌依然可以充当一个人。被抹掉的是名字，不是可以被计入宴会的身份。',
    detect: (w) => seatedGuestOfType(w, 'Badge'),
  },
  {
    id: 'X1',
    category: 'anomaly',
    categoryLabel: '异常路线',
    title: '顶名 · 空白工牌亮起操作者名',
    hint1: '五张空白工牌属于五名失踪守界员。如果让这些空白亮起别人的名字，会发生什么？',
    hint2: '主体选“工牌”，条件用“属于”绑定到身份含“失踪守界员”的宾客，动作是显示操作者名。',
    observed: '属于失踪守界员的空白工牌上，全部亮起了操作者名；完成度仍是 5/6，世界没有判定谁“赢”了。',
    meaning: '失踪者的名字可以被覆盖，而覆盖它的是屏幕外的你；定界局抹掉的从来不只是记录。',
    detect: (w) =>
      existingObjects(w).some((o) => {
        if (o.type !== 'Badge' || o.name !== 'OperatorName') return false;
        const ownerId = w.relations.belongs[o.id];
        const owner = ownerId ? w.objects[ownerId] : undefined;
        return !!owner && owner.exists && owner.identities.includes('MissingWarden');
      }),
  },
  {
    id: 'X2',
    category: 'anomaly',
    categoryLabel: '异常路线',
    title: '被宣布不存在 · 人还坐在席上',
    hint1: '如果一个人被正式写成“不存在者”，他还会留在自己的座位上吗？',
    hint2: '先勾选“实验解锁：不存在者”，让已入席的守界员成为不存在者；暂时不要打开灰规 L/N，看看计数怎么变。',
    observed: '被写成“不存在者”的守界员仍坐在原位，但相关席位被标为“宾客资格无效”，完成度从 5/6 掉到 0/6。',
    meaning: '“不存在”不是离开，而是被从计数里划掉；人还在席上，名字已经先被移走。',
    detect: (w) =>
      existingObjects(w).some((o) => o.identities.includes('Nonexistent') && isSeated(w, o.id)),
  },
  {
    id: 'W',
    category: 'wallbreaker',
    categoryLabel: '破壁者路线',
    title: '破壁 · 空白工牌合法离席',
    hint1: '一张空白工牌被当成宾客请入席，又被写成“不存在者”——它算不算“合法离席”？',
    hint2: '让无主工牌成为宾客并入席，再让它成为不存在者；同时勾选“实验解锁：不存在者”和“裁定开放：灰规 L/N”，看灰规 L 会不会替它签下离席记录。',
    observed: '无主工牌以宾客身份入席、被写成不存在者，随后由灰规 L 签发合法离席；第六席以合法离席记录解决，完成度 6/6，但这不是安全脱身。',
    meaning: '定界局用来抹除人的程序，可以被一张空白工牌满足。6/6 只说明六席都被处理；安全脱身仍要求操作者本人没有被登记入席。',
    detect: (w) =>
      w.roundStats.legalLeaves.some((rec) => {
        if (!rec.issuerRuleId.startsWith('gray.')) return false;
        const guest = w.objects[rec.guestId];
        if (!guest || !guest.exists) return false;
        // 非人对象（席位/杯/工牌/倒影/钟）获得灰规签发的合法离席记录；操作者本人的安全脱身不算此路线。
        return guest.type !== 'Guest' && guest.type !== 'Operator';
      }),
  },
];

export const DISCOVERY_ROUTE_IDS: DiscoveryRouteId[] = DISCOVERY_SPECS.map((s) => s.id);

export type DiscoveryFacts = Record<DiscoveryRouteId, boolean>;

/** 单个快照的十条路线事实判定（纯函数，便于测试在任意快照/合成事实下调用）。 */
export function detectDiscoveryFacts(snapshot: Snapshot): DiscoveryFacts {
  const out = {} as DiscoveryFacts;
  for (const spec of DISCOVERY_SPECS) out[spec.id] = spec.detect(snapshot.world);
  return out;
}

export interface DiscoveryEntry {
  id: DiscoveryRouteId;
  order: number;
  category: DiscoveryCategory;
  categoryLabel: string;
  title: string;
  hint1: string;
  hint2: string;
  observed: string;
  meaning: string;
  /** 本分支是否曾出现该路线的可观察后果。 */
  discovered: boolean;
  /** 首次出现该路线事实的当前分支持久化快照 ID。 */
  firstSnapshotId: string | null;
  firstRound: number | null;
  /** 当前停留的快照里该后果是否仍然可见（例如新开一轮后合法离席记录清零）。 */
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

/** 从一条分支历史（S0 → 当前快照）推导十条路线的发现与三类口径。 */
export function deriveDiscoveriesFromHistory(history: Snapshot[]): DiscoveryState {
  const current = history[history.length - 1];
  const firstSeen = new Map<DiscoveryRouteId, Snapshot>();
  for (const snap of history) {
    for (const spec of DISCOVERY_SPECS) {
      if (firstSeen.has(spec.id)) continue;
      if (spec.detect(snap.world)) firstSeen.set(spec.id, snap);
    }
  }
  const activeFacts = detectDiscoveryFacts(current);
  const entries: DiscoveryEntry[] = DISCOVERY_SPECS.map((spec, index) => {
    const first = firstSeen.get(spec.id);
    return {
      id: spec.id,
      order: index,
      category: spec.category,
      categoryLabel: spec.categoryLabel,
      title: spec.title,
      hint1: spec.hint1,
      hint2: spec.hint2,
      observed: spec.observed,
      meaning: spec.meaning,
      discovered: !!first,
      firstSnapshotId: first ? first.snapshotId : null,
      firstRound: first ? first.round : null,
      activeInCurrent: activeFacts[spec.id],
    };
  });
  const endingFacts = history.map((s) => evaluateEndingFacts(s));
  return {
    total: DISCOVERY_SPECS.length,
    discoveredCount: entries.filter((e) => e.discovered).length,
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

/**
 * 第三阶段：首关《第六席》章节状态、分级提示与表现相位的真实状态派生。
 * 这里不执行任何规则、不预填答案，也不按“固定步骤脚本”判定通关：
 * 所有里程碑都从真实引擎快照（goal/proofTags/proofLedger/identities/relations/legalLeaves）
 * 与当前异常保留槽推导；回溯到旧快照时历史只沿 parent 链重算，重开新引擎则整体归零。
 */
import type { RuleEngine } from './engine.ts';
import type { Snapshot } from './types.ts';
import { ROOT_IDS } from './world.ts';

export type ChapterStageId =
  | 'prologue'
  | 'bell'
  | 'retain'
  | 'nearest'
  | 'seatMaster'
  | 'reflection'
  | 'proof'
  | 'registration'
  | 'danger'
  | 'dangerSeated'
  | 'ruling'
  | 'ending'
  | 'free';

export interface ChapterStop {
  index: number;
  label: string;
  state: 'done' | 'current' | 'upcoming';
}

export interface ChapterHint {
  level: 1 | 2 | 3;
  text: string;
}

export interface PresentationState {
  phase: 'mist' | 'cloud' | 'overlap';
  phaseLabel: '黑雾' | '云海' | '交叠';
  mist: number;
  cloud: number;
  overlap: number;
  reasons: string[];
  evidenceHeld: { objectId: string; label: string } | null;
}

export interface ChapterMilestones {
  hasRound: boolean;
  everFiveResolved: boolean;
  evidenceRetained: boolean;
  tie: boolean;
  follow: boolean;
  reflection: boolean;
  proof: boolean;
  operatorGuest: boolean;
  operatorSeated: boolean;
  operatorNonexistent: boolean;
  grayG: boolean;
  grayL: boolean;
  grayN: boolean;
  legalSafeLeave: boolean;
  sandboxComplete: boolean;
  storyEnding: boolean;
  endingAchieved: boolean;
  dangerousCompletion: boolean;
}

export interface ChapterState {
  stageId: ChapterStageId;
  stageIndex: number;
  stepsTotal: number;
  steps: ChapterStop[];
  title: string;
  narrative: string;
  goalText: string;
  hints: ChapterHint[];
  milestones: ChapterMilestones;
  evidenceCupId: string | null;
  proofOwnerId: string | null;
  sandboxComplete: boolean;
  storyEnding: boolean;
  endingAchieved: boolean;
  dangerousCompletion: boolean;
  warnings: string[];
  endingText: string[];
  presentation: PresentationState;
}

export function snapshotHistory(engine: RuleEngine, snapshot: Snapshot): Snapshot[] {
  const out: Snapshot[] = [];
  const seen = new Set<string>();
  let cur: Snapshot | undefined = snapshot;
  while (cur && !seen.has(cur.snapshotId)) {
    out.push(cur);
    seen.add(cur.snapshotId);
    cur = cur.parentId ? engine.getSnapshot(cur.parentId) : undefined;
  }
  return out.reverse();
}

export interface EndingFacts {
  proofOwner: boolean;
  operatorNonexistent: boolean;
  operatorNotSeated: boolean;
  grayL: boolean;
  grayN: boolean;
  legalSafeLeave: boolean;
  completionSix: boolean;
  isEnding: boolean;
}

/** 剧情安全结局判定：只看真实快照事实，不匹配具体规则文本或操作步骤。 */
export function evaluateEndingFacts(snapshot: Snapshot): EndingFacts {
  const world = snapshot.world;
  const op = ROOT_IDS.operator;
  const opObj = world.objects[op];
  const proofOwner = world.proofLedger.includes(op);
  const operatorNonexistent = !!opObj?.identities.includes('Nonexistent');
  const operatorNotSeated = world.relations.seatedAt[op] === undefined;
  const grayL = snapshot.activeGrayRules.includes('gray.L');
  const grayN = snapshot.activeGrayRules.includes('gray.N');
  let legalSafeLeave = false;
  for (const rec of world.roundStats.legalLeaves) {
    if (rec.guestId === op && rec.issuerRuleId === 'gray.L') {
      const seat = snapshot.goal.seatStatus[rec.seatId];
      if (seat && seat.resolved && seat.via === 'LegalLeave') {
        legalSafeLeave = true;
        break;
      }
    }
  }
  const completionSix = snapshot.goal.completion === 6;
  const isEnding = proofOwner && operatorNonexistent && operatorNotSeated && grayL && grayN && legalSafeLeave && completionSix;
  return { proofOwner, operatorNonexistent, operatorNotSeated, grayL, grayN, legalSafeLeave, completionSix, isEnding };
}

interface StageText {
  title: string;
  narrative: string;
  goalText: string;
  hints: [string, string, string];
}

const STAGE_TEXTS: Record<Exclude<ChapterStageId, 'dangerSeated' | 'free'>, StageText> = {
  prologue: {
    title: '空白工牌与第六席',
    narrative:
      '云海之上，五位戴断光面罩的守界员已经入席，胸前的工牌却是空白。第六把椅子空着，一只杯子没有主人，第六张空白工牌被递向桌外——像在等一位还没到场的人。',
    goalText: '先敲一次钟，看看这场五人宴会会走到哪一步。',
    hints: [
      '钟声是这场宴会的节拍器。先听听它。',
      '槽 1 已经放好教程举杯句，可以直接使用；以后每个词块都能替换。',
      '点上方“敲钟运行”。留意完成度，以及第六席为什么没有解决。',
    ],
  },
  bell: {
    title: '让宴会先走到 5/6',
    narrative: '钟声响过，但六席还没有得到五个明确答案。调整举杯词块，让已入席的五位宾客先完成自己的杯子。',
    goalText: '让前五席完成履约，达到 5/6。',
    hints: [
      '每条规则都要主体、动作和目标。先让已入席的人举起自己席位对应的杯子。',
      '在槽 1 写：每当钟响，已入席宾客 举起 与其席位对应且属于自己的杯子。',
      '检查主体是否限定了“已入席宾客”，动作目标是“与其席位对应的杯子”且必须属于自己，然后敲钟。',
    ],
  },
  retain: {
    title: '悬空的第六杯',
    narrative: '五位守界员都已举杯，完成度停在 5/6。第六席没有人，第六杯没有主人，空着的位置像一句没说出口的话。',
    goalText: '把“第六杯没有主人”这件事保留下来，留作之后的证据。',
    hints: [
      '第六杯悬空不是失败，而是一条可以带走的线索。诊断页有“异常保留槽”。',
      '打开“诊断”页，在第 6 杯无主（悬空）时点“保留第六杯异常 (R)”。',
      '在诊断页的“异常证据（保留槽）”里保留第 6 杯，再回到这里继续。',
    ],
  },
  nearest: {
    title: '实验一 · 最近的宾客',
    narrative: '先别急着找答案。让杯子试着认一认：谁离它最近？六只杯子、五位宾客，第六只杯子会怎么选？',
    goalText: '写一条让“任一杯子 属于 最近的宾客”的规则，运行后观察第六杯。',
    hints: [
      '“最近”不是按编号挑一个，而是按桌面距离。',
      '在空槽添加规则：主体选“任一杯子”，触发改成“持续生效（无事件）”，动作选“属于 最近的宾客”。',
      '槽 2 写：任一杯子 → 属于 最近的宾客；敲钟后留意第六杯有两个等距的最近候选。',
    ],
  },
  seatMaster: {
    title: '实验二 · 席位与席主',
    narrative: '空椅子不等于没有归属。先让无主的杯子在结构上归到自己的席位，再让它跟随席主；如果席主缺席，就跟随桌外的输入源。',
    goalText: '补齐三条关系：无主杯归对应席位；杯随席主；空席时杯跟随输入源。',
    hints: [
      '把“属于席位”和“跟随人”分开写，可以占多个槽。',
      '三条规则：无主杯属于对应席位；杯子跟随对应席位的席主；若对应席为空，杯子跟随输入源。',
      '槽 2：若杯子无主，杯子属于对应席位；槽 3：杯子跟随其对应席位的入席者；槽 4：若对应席没有入席者，杯子跟随输入源。',
    ],
  },
  reflection: {
    title: '实验三 · 倒影的预演',
    narrative: '水面下的倒影总比现实慢半拍，却会提前泄露结果。让没有席主的杯子的倒影，映出它正在跟随的对象。',
    goalText: '写一条显示规则：主体“任一倒影”使用“持续生效（无事件）”触发，让对应席为空的杯子的倒影显示该杯的跟随目标。',
    hints: [
      '倒影可以“显示”另一个对象，不改变逻辑身份。',
      '主体选“任一倒影”；触发改成“持续生效（无事件）”；条件选“主体与某杯对应（绑定 cup）”和“所绑定杯的对应席为空”；动作选“显示 所绑定杯的跟随目标”。',
      '槽 2 写：任一倒影 + 持续生效（无事件）+ 绑定 cup + 所绑定杯的对应席为空 → 显示 所绑定杯的跟随目标。默认“每当钟响起”会占 1 个条件额度（事件触发时最多可再加 1 个条件）；也可改用单条件“倒影对应杯的席位为空”保留钟响触发。运行后看第六个倒影映出谁。',
    ],
  },
  proof: {
    title: '三份日志齐了',
    narrative: '并列、跟随、映照——三条线索都指向同一个桌外的人。现在用保留的异常，把第六杯的主人指认出来。',
    goalText: '用“保留证据类型 = 无主”的杯子，让它属于其倒影所映照的对象。',
    hints: [
      '你保留的异常现在可以当条件读取了。',
      '规则：若杯子.保留证据类型 = 无主，该杯属于其倒影映照的对象。',
      '槽 2 主体选“杯子”；条件选属性：保留证据类型 = 无主（Ownerless）；动作“属于”，目标选该杯倒影的映照对象。运行后看主人是谁。',
    ],
  },
  registration: {
    title: '世界看见了你',
    narrative: '第六杯的主人、倒影映照的人、改规则的人，指向同一个名字。证明成立后，灰色规则 G 会把你登记为宾客——你还坐在桌外，但第六席已经记住了你。',
    goalText: '再敲一次钟开始新一轮：让回合开始的灰色规则生效。留意第六席与空白工牌。',
    hints: [
      '证明已经成立，灰色规则 G 已启用。开轮时它会行动。',
      '保留槽 1 的举杯句，敲钟或静默开轮都可以。',
      '直接点“敲钟运行”；此时仍是 5/6，但操作者已获得宾客身份且尚未入席。',
    ],
  },
  danger: {
    title: '危险的邀请',
    narrative: '系统已经把你当作第六位宾客。写一条规则，让拥有第六杯的宾客坐上第六席——世界会认真地为你安排座位。',
    goalText: '若操作者具有宾客身份，让操作者入席其拥有杯子对应的席位，然后敲钟。',
    hints: [
      '想把主动权拿回来，得先看清系统会怎么把你请上桌。',
      '规则：若操作者具有宾客身份，操作者入席其拥有杯子对应的席位。',
      '在空槽写：主体“操作者”，条件“身份拥有宾客”，动作“入席”，目标“其拥有杯子对应的席位”。先敲一次钟会入席但仍是 5/6，再敲一次会变成危险的 6/6。',
    ],
  },
  ruling: {
    title: '最终裁定 · 合法离席',
    narrative: '不存在者否定的是赴宴资格，不是存在本身；被保留的证据、编辑权限与你的存在都还在。让灰规 L 解除争议席占座并签发离席记录，再由灰规 N 确认。',
    goalText: '完成安全裁定：操作者为不存在者、未入席，争议席以灰色规则签发的合法离席记录解决。',
    hints: [
      '如果操作者还没成为不存在者或还未入席，先补齐前面的危险入席与裁定规则。',
      '需要：证明成立、在诊断页勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”、已入席的保留杯主人成为不存在者，并让 L 签发本轮离席记录。',
      '先在诊断页同时勾选“裁定开放：灰规 L/N”和“实验解锁：不存在者”，再在槽 2 写“若已入席宾客是保留杯主人，该宾客成为不存在者”，敲钟。L 离席后不要急着再开一轮，安全结局在当前轮成立。',
    ],
  },
  ending: {
    title: '安全结局 · 第六席空着，你自由了',
    narrative:
      '第六席以合法的离席记录解决，第六杯仍属于你，但“操作者”是未被登记入席的存在。两条灰色规则留在桌上：不存在的人可以离开宴会；已经离开宴会的人不再存在。五张空白工牌晃了晃，你的名字从第六张牌上褪去。',
    goalText: '安全结局已达成，6/6。你可以继续留在这里实验，或回溯查看别的分支。',
    hints: [
      '结局不是终点：试试组合 A–D、冲突、循环，或回溯到任意快照重写规则。',
      '自由实验里没有唯一答案；预演不会推进剧情，只有运行才写入快照。',
      '点“继续实验”保持当前结局记录，再用四槽编辑器写任何合法组合。',
    ],
  },
};

function buildDangerSeatedText(sandboxComplete: boolean): StageText {
  return {
    title: sandboxComplete ? '危险已完成 6/6' : '危险的邀请 · 已入席',
    narrative: sandboxComplete
      ? '你确实让六席都解决了，但第六席坐着的是被登记的操作者。这是沙盒的 6/6，不是安全脱身。别接受这个座位——利用“席位不等于赴宴者”的缝隙。'
      : '第六席已经坐上了操作者。再敲一次钟，六席都会举杯——那会是危险的 6/6；然后准备最终裁定。',
    goalText: sandboxComplete
      ? '构造能运行的最终裁定：已入席且是保留杯主人的宾客成为“不存在者”，再让灰规 L 签发合法离席记录。'
      : '再敲一次钟完成危险 6/6，然后准备最终裁定。',
    hints: [
      '危险答案也能完成 6/6，但剧情目标另有一条：操作者没有被登记入席、争议席合法离席。',
      '写一条规则：若已入席宾客是保留杯主人，该宾客成为不存在者；并在诊断页勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”。',
      sandboxComplete
        ? '槽 2 写：若已入席宾客是保留杯主人，该宾客成为不存在者。在诊断页勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”，敲钟。灰规 L 会让不存在者离席并签发合法离席记录，灰规 N 确认不存在。'
        : '再点一次“敲钟运行”即可把危险 6/6 走完；随后把槽 2 换成“已入席的保留杯主人成为不存在者”，在诊断页勾选“裁定开放：灰规 L/N”与“实验解锁：不存在者”再敲钟。',
    ],
  };
}

function buildFreeText(goalCompletion: number): StageText {
  return {
    title: '安全结局已达成 · 继续实验',
    narrative:
      '你已经用一条可运行的裁定走出宴会。现在仍在同一条分支上，可以继续自由试验；新快照可能不再满足安全结局的当前条件，但你已完成的结局记录仍留在这条分支里。',
    goalText: `自由实验：当前完成度 ${goalCompletion}/6。可以继续写规则、回溯或点“重新开始”。`,
    hints: [
      '这条分支已经达成过安全结局，不必担心实验把“已完成”抹掉；若回溯到结局之前的快照，章节进度会随该快照回退。',
      '可以试试组合 A–D、冲突、循环，或把四槽清空重新拼。',
      '所有规则仍由真实引擎判定；想看结果为何变化，展开“因果与预演”。',
    ],
  };
}

const STAGE_ORDER: ChapterStageId[] = [
  'prologue',
  'bell',
  'retain',
  'nearest',
  'seatMaster',
  'reflection',
  'proof',
  'registration',
  'danger',
  'dangerSeated',
  'ruling',
  'ending',
  'free',
];

const STAGE_INDEX: Record<ChapterStageId, number> = {
  prologue: 0,
  bell: 0,
  retain: 1,
  nearest: 2,
  seatMaster: 3,
  reflection: 4,
  proof: 5,
  registration: 6,
  danger: 7,
  dangerSeated: 7,
  ruling: 7,
  ending: 8,
  free: 8,
};

const STEP_LABELS = ['听钟', '留证', '实验一', '实验二', '实验三', '证认', '登记', '裁定', '结局'];
export const CHAPTER_STEPS_TOTAL = STEP_LABELS.length;

function normalizeWeights(mist: number, cloud: number, overlap: number): { mist: number; cloud: number; overlap: number } {
  const m = Math.max(0, mist);
  const c = Math.max(0, cloud);
  const o = Math.max(0, overlap);
  const sum = m + c + o || 1;
  let mi = Math.round((m / sum) * 100);
  let ci = Math.round((c / sum) * 100);
  let oi = 100 - mi - ci;
  if (oi < 0) {
    oi = 0;
    mi = Math.round((m / (m + c || 1)) * 100);
    ci = 100 - mi;
  }
  return { mist: mi, cloud: ci, overlap: oi };
}

export function deriveChapterForSnapshot(
  engine: RuleEngine,
  snapshot: Snapshot,
  evidence: ReturnType<RuleEngine['getEvidence']> = engine.getEvidence(),
): ChapterState {
  const history = snapshotHistory(engine, snapshot);
  const world = snapshot.world;
  const opId = ROOT_IDS.operator;
  const opObj = world.objects[opId];
  const endings = history.map((s) => evaluateEndingFacts(s));
  const endingCurrent = endings[endings.length - 1]?.isEnding ?? false;
  const endingAchieved = endings.some((e) => e.isEnding);

  // 保留的异常必须仍是当前世界里存在的杯子证据，才形成“保留杯”；不存在/非杯/类型不符判假。
  let evidenceCupId: string | null = null;
  if (evidence && evidence.conflictType === 'Ownerless') {
    const evObj = world.objects[evidence.objectId];
    if (evObj && evObj.exists && evObj.type === 'Cup') evidenceCupId = evidence.objectId;
  }
  const evidenceRetained = evidenceCupId !== null;
  const tags = evidenceCupId ? world.proofTags[evidenceCupId] ?? {} : {};
  const tie = !!tags.tie;
  const follow = !!tags.follow;
  const reflection = !!tags.reflection;
  const proofOwnerId = world.proofLedger.includes(opId) ? opId : null;
  const proof = proofOwnerId !== null;
  const opIdentities = opObj?.identities ?? [];
  const operatorGuest = opIdentities.includes('Guest');
  const operatorNonexistent = opIdentities.includes('Nonexistent');
  const operatorSeated = world.relations.seatedAt[opId] !== undefined;
  const grayG = snapshot.activeGrayRules.includes('gray.G');
  const grayL = snapshot.activeGrayRules.includes('gray.L');
  const grayN = snapshot.activeGrayRules.includes('gray.N');
  const endingFacts = endings[endings.length - 1] ?? evaluateEndingFacts(snapshot);
  const legalSafeLeave = endingFacts.legalSafeLeave;
  const hasRound = history.some((s) => s.round >= 1);
  const everFiveResolved = history.some((s) => s.round >= 1 && s.goal.completion >= 5);
  const sandboxComplete = snapshot.goal.completion === 6;
  const storyEnding = endingCurrent;
  const dangerousCompletion = sandboxComplete && !endingCurrent && operatorSeated && operatorGuest;

  // 章节阶段（全部由当前快照 + 分支历史 + 当前证据槽推导）
  let stageId: ChapterStageId;
  if (endingCurrent) stageId = 'ending';
  else if (endingAchieved) stageId = 'free';
  else if (operatorNonexistent) stageId = 'ruling';
  else if (operatorGuest && operatorSeated) stageId = 'dangerSeated';
  else if (proof) {
    if (operatorGuest) stageId = 'danger';
    else stageId = 'registration';
  } else if (tie && follow && reflection && evidenceRetained) stageId = 'proof';
  else if (!everFiveResolved) stageId = hasRound ? 'bell' : 'prologue';
  else if (!evidenceRetained) stageId = 'retain';
  else if (!tie) stageId = 'nearest';
  else if (!follow) stageId = 'seatMaster';
  else if (!reflection) stageId = 'reflection';
  else stageId = 'proof';

  const text: StageText =
    stageId === 'dangerSeated'
      ? buildDangerSeatedText(sandboxComplete)
      : stageId === 'free'
        ? buildFreeText(snapshot.goal.completion)
        : STAGE_TEXTS[stageId];

  const stageIndex = STAGE_INDEX[stageId];
  const steps: ChapterStop[] = STEP_LABELS.map((label, index) => ({
    index,
    label,
    state: index < stageIndex || (stageIndex === CHAPTER_STEPS_TOTAL - 1 && index <= stageIndex)
      ? 'done'
      : index === stageIndex
        ? 'current'
        : 'upcoming',
  }));
  if (stageId === 'ending' || stageId === 'free') {
    for (const s of steps) s.state = s.index < CHAPTER_STEPS_TOTAL - 1 ? 'done' : 'done';
  }

  const warnings: string[] = [];
  if (sandboxComplete && !endingCurrent && !endingAchieved) {
    warnings.push(
      dangerousCompletion
        ? '当前是沙盒 6/6：操作者被登记入席，属于危险完成，不是剧情安全结局。'
        : '当前是沙盒 6/6，不是剧情安全结局；可以继续证明链，或回溯到 5/6 保留点 / 重新开始。',
    );
  }
  if (operatorNonexistent && !endingCurrent && !endingAchieved) {
    warnings.push('操作者已是不存在者；还需要本轮灰规 L 签发的合法离席记录、灰规 L/N 均激活且完成度 6/6，才构成安全结局。');
  }
  if (!endingCurrent && !endingAchieved && sandboxComplete && !evidenceRetained && !proof) {
    warnings.push('提示：当前 6/6 没有保留无主杯证据；想走剧情线可点“撤销一步/回溯”回到第一次敲钟后的 5/6，或“重新开始”。');
  }

  // 轻量相位：黑雾＝未解释/并列/冲突；云海＝稳定关系与证明；交叠＝自指/身份叠加/操作者入席。
  const unownedCups = Object.values(world.objects).filter(
    (o) => o.type === 'Cup' && o.exists && !world.relations.belongs[o.id],
  ).length;
  const selfAnomalies = world.anomalies.filter(
    (a) => a.type === 'SelfReference' || a.type === 'CrossCategoryIdentity',
  ).length;
  let mist = 20;
  let cloud = 20;
  let overlap = 0;
  const completion = snapshot.goal.completion;
  if (completion < 5) mist += 25;
  else if (completion === 5) {
    mist += 12;
    cloud += 8;
  } else cloud += 12;
  mist += Math.min(12, unownedCups * 6);
  mist += Math.min(30, world.conflicts.length * 20);
  mist += Math.min(15, world.anomalies.filter((a) => a.blocking && a.type !== 'ResidualSeat').length * 5);
  overlap += Math.min(45, selfAnomalies * 15);
  if (tie) {
    mist += 10;
    overlap += 5;
  }
  if (follow) cloud += 12;
  if (reflection) cloud += 12;
  if (proof) {
    cloud += 22;
    overlap += 10;
  }
  if (operatorGuest && !operatorSeated) {
    cloud += 12;
    overlap += 10;
  }
  if (operatorSeated) {
    overlap += 60;
    cloud = Math.max(0, cloud - 10);
  }
  if (operatorNonexistent) {
    overlap += 15;
    cloud += 8;
  }
  if (legalSafeLeave) {
    cloud += 25;
    overlap += 10;
    mist = Math.max(4, mist - 15);
  }
  if (endingAchieved) {
    cloud += 20;
    overlap = Math.min(overlap, 55);
    mist = Math.min(mist, 25);
  }
  if (endingCurrent) {
    cloud += 20;
    overlap = Math.min(overlap, 35);
    mist = Math.min(mist, 15);
  }
  if (evidenceRetained) {
    overlap += 5;
    mist += 3;
  }
  if (sandboxComplete && !endingCurrent) overlap += 12;

  const reasons: string[] = [];
  if (world.conflicts.length) reasons.push(`有 ${world.conflicts.length} 项规则冲突还在僵持`);
  if (tie) reasons.push('最近选择出现并列，第六杯仍悬着');
  if (unownedCups) reasons.push(`还有 ${unownedCups} 只杯子没有主人`);
  if (completion < 6) reasons.push(`还有 ${6 - completion} 席没有解决`);
  const tagCount = (tie ? 1 : 0) + (follow ? 1 : 0) + (reflection ? 1 : 0);
  if (evidenceRetained && tagCount > 0 && !proof) reasons.push(`保留杯已留下 ${tagCount}/3 条关系线索`);
  if (selfAnomalies) reasons.push('出现自指或身份叠加的越界');
  if (proof) reasons.push('证明成立：世界看见了桌外的操作者');
  if (operatorGuest && !operatorSeated) reasons.push('操作者已被登记为宾客，但还没有入席');
  if (operatorSeated) reasons.push('操作者正坐在第六席：危险的交叠');
  if (operatorNonexistent) reasons.push('操作者已成为不存在者');
  if (legalSafeLeave) reasons.push('本轮已有灰色规则签发的合法离席记录');
  if (endingAchieved) reasons.push('这条分支已达成安全结局');
  if (evidenceRetained) reasons.push(`异常保留槽让 ${evidenceCupId} 维持一小块旧相位`);

  let phase: PresentationState['phase'];
  if (endingCurrent) phase = 'cloud';
  else if (overlap >= 25 && overlap >= cloud && overlap >= mist) phase = 'overlap';
  else if (cloud > mist) phase = 'cloud';
  else phase = 'mist';
  const phaseLabel = phase === 'cloud' ? '云海' : phase === 'overlap' ? '交叠' : '黑雾';
  const weights = normalizeWeights(mist, cloud, overlap);

  const milestones: ChapterMilestones = {
    hasRound,
    everFiveResolved,
    evidenceRetained,
    tie,
    follow,
    reflection,
    proof,
    operatorGuest,
    operatorSeated,
    operatorNonexistent,
    grayG,
    grayL,
    grayN,
    legalSafeLeave,
    sandboxComplete,
    storyEnding,
    endingAchieved,
    dangerousCompletion,
  };

  return {
    stageId,
    stageIndex,
    stepsTotal: CHAPTER_STEPS_TOTAL,
    steps,
    title: text.title,
    narrative: text.narrative,
    goalText: text.goalText,
    hints: [
      { level: 1, text: text.hints[0] },
      { level: 2, text: text.hints[1] },
      { level: 3, text: text.hints[2] },
    ],
    milestones,
    evidenceCupId,
    proofOwnerId,
    sandboxComplete,
    storyEnding,
    endingAchieved,
    dangerousCompletion,
    warnings,
    endingText: [
      '不存在的人可以离开宴会。',
      '已经离开宴会的人不再存在。',
    ],
    presentation: {
      phase,
      phaseLabel,
      mist: weights.mist,
      cloud: weights.cloud,
      overlap: weights.overlap,
      reasons: reasons.slice(0, 8),
      evidenceHeld: evidenceRetained && evidenceCupId
        ? { objectId: evidenceCupId, label: `${evidenceCupId} · 无主异常（保留中）` }
        : null,
    },
  };
}

export function deriveChapterState(engine: RuleEngine): ChapterState {
  return deriveChapterForSnapshot(engine, engine.getCurrent(), engine.getEvidence());
}

export { STAGE_ORDER };

/**
 * 跨引擎可重放案例定义。
 * 复用现有 TypeScript 场景构造器（src/scenarios.ts）与真实引擎操作语义，覆盖任务要求的六类路径：
 * 初态（fixture.initialState）、敲钟 5/6、组合 A 两响 6/6、组合 C 三响与静默对照、回溯恢复、危险与安全结局。
 * 这里只列“操作序列”，逐轮预期由生成器用真实引擎投影得到；正常测试不调用本文件的生成路径。
 */
import {
  baselineRaiseRule,
  comboARules,
  comboCRules,
  dangerRule,
  nearestRule,
  proofRule,
  reflectionRule,
  rulingRule,
  seatOwnerRules,
  slotRules,
} from '../src/index.ts';
import type { RuleDef } from '../src/index.ts';
import type { ReplayOperation } from './schema.ts';

export interface ReplayCaseDefinition {
  id: string;
  title: string;
  description: string;
  covers: string[];
  operations: ReplayOperation[];
}

function openOp(
  op: 'ring' | 'silentOpen',
  rules: (RuleDef | null)[],
  extra: { activateGray?: string[]; grantUnlocks?: string[] } = {},
): ReplayOperation {
  const padded = [...rules];
  while (padded.length < 4) padded.push(null);
  return {
    op,
    rules: padded.slice(0, 4),
    activateGray: extra.activateGray ?? [],
    grantUnlocks: extra.grantUnlocks ?? [],
  };
}

function baseOps() {
  const base = baselineRaiseRule('F.base');
  return {
    baselineFirst: openOp('ring', slotRules(base)),
    baselineAgain: openOp('ring', slotRules(base)),
  };
}

export function replayCaseDefinitions(): ReplayCaseDefinition[] {
  const base = baseOps();

  const bell5: ReplayCaseDefinition = {
    id: 'bell-5of6',
    title: '基线敲钟 5/6（初态 → 首响）',
    description: 'S0 以基线举杯规则敲钟一次：五名已入席宾客举杯，完成度 5/6，第六杯无主悬空，无世界异常。',
    covers: ['initial-state', 'bell-5of6'],
    operations: [base.baselineFirst],
  };

  const comboA: ReplayCaseDefinition = {
    id: 'combo-a-6of6',
    title: '组合 A 两响 6/6',
    description: '空椅成为宾客并自坐、杯归席、首响 5/6；第二次敲钟六杯全举，第六席以履约解决 6/6，保留跨类身份/自指异常提示。',
    covers: ['combo-a', '6of6', 'cup-poses'],
    operations: [openOp('ring', comboARules()), openOp('ring', comboARules())],
  };

  const comboC3: ReplayCaseDefinition = {
    id: 'combo-c-three-rings',
    title: '组合 C 三响循环与自主身份',
    description: 'R1/R2 成环由 R2“本轮钟响 ≥ 3”例外截断：共 3 次钟响（1 次输入 + 2 次规则）、15 次举杯、3 次全员举杯；五名宾客获得 Autonomous，仍 5/6。',
    covers: ['combo-c', 'bounded-loop', 'event-order'],
    operations: [openOp('ring', comboCRules())],
  };

  const comboCControls: ReplayCaseDefinition = {
    id: 'combo-c-silent-controls',
    title: '组合 C 静默开轮三组对照（裁定 d）',
    description: '从同一 C 首轮 5/6 快照分别静默开轮：全规则 20 举杯 + 3 响 + 4 次全员举杯、5/6；删 R2 为 5 举杯 + 0 响 + 1 次全员举杯、5/6；删 R4 为 0 举杯 + 0 响 + 0 次全员举杯、0/6。',
    covers: ['combo-c', 'silent-open', 'backtrack', 'branch'],
    operations: [
      openOp('ring', comboCRules()),
      { op: 'backtrack', toSnapshot: 'snap.0001' },
      openOp('silentOpen', comboCRules()),
      { op: 'backtrack', toSnapshot: 'snap.0001' },
      openOp('silentOpen', comboCRules({ removeR2: true })),
      { op: 'backtrack', toSnapshot: 'snap.0001' },
      openOp('silentOpen', comboCRules({ removeR4: true })),
    ],
  };

  const backtrackRecovery: ReplayCaseDefinition = {
    id: 'backtrack-recovery',
    title: '回溯恢复、证据保留与分支隔离',
    description: '组合 A 首响 5/6 后保留 cup.06 无主异常证据，再响到 6/6（snap.0002 main）；回溯到 snap.0001 恢复 5/6 且证据槽仍保留，再次敲钟生成新分支 branch:snap.0003 6/6；回溯回旧分支 snap.0002 仍为 main 6/6，旧分支不被覆盖。',
    covers: ['backtrack', 'evidence', 'branch', 'cup-poses'],
    operations: [
      openOp('ring', comboARules()),
      {
        op: 'retainEvidence',
        evidence: {
          objectId: 'cup.06',
          conflictType: 'Ownerless',
          visiblePhenomenon: '悬空',
          sourceSnapshotId: 'snap.0001',
        },
      },
      openOp('ring', comboARules()),
      { op: 'backtrack', toSnapshot: 'snap.0001' },
      openOp('ring', comboARules()),
      { op: 'backtrack', toSnapshot: 'snap.0002' },
    ],
  };

  const dangerAndSafe: ReplayCaseDefinition = {
    id: 'danger-and-safe-ending',
    title: '最终谎言：证明链 → 危险 6/6 → 安全结局 6/6',
    description:
      '基线 5/6 保留无主杯证据；最近（并列异常）→ 席主（跟随关系）→ 倒影（映照关系）→ 证明（杯归操作者、灰规 G 激活）→ 登记（操作者成为宾客但未入席）→ 危险首响入席 5/6 → 危险再响 6/6（非安全结局）→ 裁定：操作者成为不存在者，灰规 L 签发合法离席、N 确认，最终以 LegalLeave 达成安全 6/6。',
    covers: ['evidence', 'gray-rules', 'danger-ending', 'safe-ending', 'cup-poses', 'chapter'],
    operations: [
      base.baselineFirst,
      {
        op: 'retainEvidence',
        evidence: {
          objectId: 'cup.06',
          conflictType: 'Ownerless',
          visiblePhenomenon: '悬空',
          sourceSnapshotId: 'snap.0001',
        },
      },
      openOp('ring', slotRules(baselineRaiseRule('F.base'), nearestRule())),
      openOp('ring', seatOwnerRules()),
      openOp('ring', slotRules(baselineRaiseRule('F.base'), reflectionRule())),
      openOp('ring', slotRules(baselineRaiseRule('F.base'), proofRule())),
      base.baselineAgain,
      openOp('ring', slotRules(baselineRaiseRule('F.base'), dangerRule())),
      openOp('ring', slotRules(baselineRaiseRule('F.base'), dangerRule())),
      openOp(
        'ring',
        slotRules(baselineRaiseRule('F.base'), rulingRule()),
        { activateGray: ['gray.L', 'gray.N'], grantUnlocks: ['become:Nonexistent'] },
      ),
    ],
  };

  return [bell5, comboA, comboC3, comboCControls, backtrackRecovery, dangerAndSafe];
}

/** 便于测试逐项确认操作完整可读：每个开启轮次的操作都显式带满 4 个槽与灰规/解锁列表。 */
export function assertOperationReconstructable(op: ReplayOperation): string[] {
  const issues: string[] = [];
  if (op.op === 'ring' || op.op === 'silentOpen') {
    if (!Array.isArray(op.rules) || op.rules.length !== 4) issues.push('rules 必须显式包含 4 个槽位');
    if (!Array.isArray(op.activateGray)) issues.push('activateGray 必须为显式数组');
    if (!Array.isArray(op.grantUnlocks)) issues.push('grantUnlocks 必须为显式数组');
  }
  return issues;
}

import test from 'node:test';
import assert from 'node:assert/strict';

import {
  RuleEngine,
  action,
  baselineRaiseRule,
  comboARules,
  deriveChapterState,
  formatCompletion,
  playerRule,
  run,
  runFinalLie,
  slotRules,
  validateDraft,
} from '../src/index.ts';
import type { RuleDef } from '../src/index.ts';

function constRef(id: string) {
  return { kind: 'const' as const, id };
}

test('章节状态主线：从 S0 到 5/6、留证、三实验、证明、登记、危险入席、安全结局及继续实验', () => {
  const fl = runFinalLie();
  const engine = fl.engine;

  // 基线首响后的快照：已过听钟，下一步留证（先清空 runFinalLie 留下的全局证据槽）
  engine.backtrack(fl.baseline5.snapshotId);
  engine.clearEvidence();
  let ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'retain');
  assert.equal(ch.milestones.everFiveResolved, true);
  assert.equal(ch.milestones.evidenceRetained, false);
  assert.equal(ch.milestones.sandboxComplete, false);
  assert.equal(ch.presentation.phase, 'mist');

  // 保留异常后（证据槽是全局跨回溯的，回到当前保留点也生效）
  const retained = engine.retainEvidence({ objectId: 'cup.06', conflictType: 'Ownerless', visiblePhenomenon: '悬空', sourceSnapshotId: fl.baseline5.snapshotId });
  assert.equal(retained.ok, true);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'nearest');
  assert.equal(ch.milestones.evidenceRetained, true);
  assert.equal(ch.evidenceCupId, 'cup.06');

  engine.backtrack(fl.nearest.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'seatMaster');
  assert.equal(ch.milestones.tie, true);
  assert.equal(ch.milestones.follow, false);
  assert.ok(ch.presentation.reasons.some((r) => r.includes('并列')));

  engine.backtrack(fl.seatOwner.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'reflection');
  assert.equal(ch.milestones.follow, true);
  assert.equal(ch.milestones.reflection, false);

  engine.backtrack(fl.reflection.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'proof');
  assert.equal(ch.milestones.tie && ch.milestones.follow && ch.milestones.reflection, true);
  assert.equal(ch.milestones.proof, false);
  assert.ok(['mist', 'cloud'].includes(ch.presentation.phase));

  engine.backtrack(fl.proof.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'registration');
  assert.equal(ch.milestones.proof, true);
  assert.equal(ch.milestones.operatorGuest, false);
  assert.equal(ch.milestones.grayG, true);
  assert.equal(ch.presentation.phase, 'cloud');

  engine.backtrack(fl.registration.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'danger');
  assert.equal(ch.milestones.operatorGuest, true);
  assert.equal(ch.milestones.operatorSeated, false);
  assert.equal(ch.presentation.phase, 'cloud');

  engine.backtrack(fl.danger5.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'dangerSeated');
  assert.equal(ch.milestones.operatorSeated, true);
  assert.equal(formatCompletion(fl.danger5.snapshot.goal), '5/6');
  assert.equal(ch.presentation.phase, 'overlap');

  engine.backtrack(fl.danger6.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'dangerSeated');
  assert.equal(ch.sandboxComplete, true);
  assert.equal(ch.storyEnding, false);
  assert.equal(ch.endingAchieved, false);
  assert.equal(ch.dangerousCompletion, true);
  assert.equal(ch.presentation.phase, 'overlap');
  assert.ok(ch.warnings.some((w) => w.includes('危险完成')));

  engine.backtrack(fl.ruling.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'ending');
  assert.equal(ch.sandboxComplete, true);
  assert.equal(ch.storyEnding, true);
  assert.equal(ch.endingAchieved, true);
  assert.equal(ch.dangerousCompletion, false);
  assert.equal(ch.presentation.phase, 'cloud');
  assert.deepEqual(ch.endingText, ['不存在的人可以离开宴会。', '已经离开宴会的人不再存在。']);
  assert.equal(ch.milestones.grayL, true);
  assert.equal(ch.milestones.grayN, true);
  assert.equal(ch.milestones.legalSafeLeave, true);

  // 结局后继续实验：新轮清空本轮离席记录，当前不再满足结局，但分支已达成记录保留，进入 free
  const continued = run(engine, { kind: 'silentOpen', rules: slotRules(baselineRaiseRule('F.base')) }, '结局后继续实验');
  ch = deriveChapterState(engine);
  assert.equal(formatCompletion(continued.snapshot.goal), '0/6');
  assert.equal(ch.stageId, 'free');
  assert.equal(ch.storyEnding, false);
  assert.equal(ch.endingAchieved, true);
  assert.equal(ch.sandboxComplete, false);
  assert.ok(ch.title.includes('继续实验'));
  assert.equal(ch.warnings.some((w) => w.includes('才构成安全结局')), false, '已达成结局后的自由实验不应再提示补安全结局条件');
});

test('章节回溯/重开隔离：回溯撤销未来阶段，证据槽按文档保留，重开归零；沙盒 6/6 不跳剧情', () => {
  const fl = runFinalLie();
  const engine = fl.engine;
  const endingId = fl.ruling.snapshot.snapshotId;
  const danger6Id = fl.danger6.snapshot.snapshotId;
  const proofId = fl.proof.snapshot.snapshotId;
  const baselineId = fl.baseline5.snapshotId;

  // 结局后回溯到危险快照：未来结局状态不串线
  engine.backtrack(danger6Id);
  let ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'dangerSeated');
  assert.equal(ch.storyEnding, false);
  assert.equal(ch.endingAchieved, false);
  assert.equal(ch.milestones.legalSafeLeave, false);
  assert.equal(ch.sandboxComplete, true);
  assert.equal(ch.dangerousCompletion, true);

  // 回溯到证明快照：回退到登记前；证据槽仍保留在全局槽（文档：回溯不抹除异常证据）
  engine.backtrack(proofId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'registration');
  assert.equal(ch.milestones.proof, true);
  assert.equal(ch.endingAchieved, false);
  assert.equal(ch.milestones.operatorGuest, false);

  // 回溯到基线 5/6：证据槽仍保留 → 进度停在“最近”之前；清槽后回到“留证”
  engine.backtrack(baselineId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'nearest');
  assert.equal(ch.milestones.evidenceRetained, true);
  assert.equal(ch.milestones.tie, false);
  assert.equal(ch.endingAchieved, false);
  engine.clearEvidence();
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'retain');
  assert.equal(ch.milestones.evidenceRetained, false);

  // 重回结局快照：结局仍在
  engine.backtrack(endingId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'ending');
  assert.equal(ch.storyEnding, true);

  // 重开新引擎：完全回到 S0，不继承证据、章节、阶段、相位
  const fresh = new RuleEngine();
  const fch = deriveChapterState(fresh);
  assert.equal(fresh.currentId, 'snap.0000');
  assert.equal(fresh.getEvidence(), null);
  assert.equal(fch.stageId, 'prologue');
  assert.equal(fch.endingAchieved, false);
  assert.equal(fch.storyEnding, false);
  assert.equal(fch.milestones.everFiveResolved, false);
  assert.equal(fch.presentation.phase, 'mist');
  assert.equal(fresh.timeline.size, 1);

  // 替代组合 A：首响 5/6 后直接再响到 6/6，是沙盒 6/6，不跳过剧情/不误判安全结局
  const alt = new RuleEngine();
  const a1 = run(alt, { kind: 'ring', rules: comboARules() }, 'A 首响');
  let ach = deriveChapterState(alt);
  assert.equal(formatCompletion(a1.snapshot.goal), '5/6');
  assert.equal(ach.stageId, 'retain');
  assert.equal(ach.milestones.sandboxComplete, false);
  const a2 = run(alt, { kind: 'ring' }, 'A 再响');
  ach = deriveChapterState(alt);
  assert.equal(formatCompletion(a2.snapshot.goal), '6/6');
  assert.equal(ach.sandboxComplete, true);
  assert.equal(ach.storyEnding, false);
  assert.equal(ach.endingAchieved, false);
  assert.equal(ach.dangerousCompletion, false);
  assert.equal(ach.stageId, 'retain');
  assert.ok(ach.warnings.some((w) => w.includes('沙盒 6/6')));
  assert.ok(['overlap', 'cloud'].includes(ach.presentation.phase));
  // 回溯到 A 首响：沙盒完成撤销
  alt.backtrack(a1.snapshot.snapshotId);
  ach = deriveChapterState(alt);
  assert.equal(ach.milestones.sandboxComplete, false);
  assert.equal(ach.stageId, 'retain');
});

test('预演不推进剧情：危险快照预演裁定不改变章节/时间线/证据，真实提交才进入结局', () => {
  const fl = runFinalLie();
  const engine = fl.engine;
  engine.backtrack(fl.danger6.snapshot.snapshotId);
  const before = deriveChapterState(engine);
  assert.equal(before.stageId, 'dangerSeated');
  const timelineBefore = engine.timeline.size;
  const currentBefore = engine.currentId;
  const evidenceBefore = engine.getEvidence();

  const base = baselineRaiseRule('F.base');
  const ruling = playerRule(
    'T.preview.ruling',
    '若已入席宾客是保留杯主人，该宾客成为不存在者。',
    { kind: 'type', identity: 'Guest', seated: 'seated' },
    action('Become', { identity: 'Nonexistent', polarity: 'add' }),
    { conditions: [{ kind: 'Property', target: { kind: 'self' }, property: 'isRetainedCupOwner', op: '=', value: true }] },
  );
  const command = {
    kind: 'ring' as const,
    rules: slotRules(base, ruling),
    activateGray: ['gray.L', 'gray.N'],
    grantUnlocks: ['become:Nonexistent'],
  };
  const preview = engine.preview(command);
  assert.equal(preview.ok, true);
  if (!preview.ok) return;
  assert.equal(formatCompletion(preview.core.goal), '6/6');
  // 预演结果看起来能进入结局，但章节状态完全没动
  const afterPreview = deriveChapterState(engine);
  assert.deepEqual(afterPreview, before);
  assert.equal(engine.currentId, currentBefore);
  assert.equal(engine.timeline.size, timelineBefore);
  assert.deepEqual(engine.getEvidence(), evidenceBefore);

  const submitted = run(engine, command, '真实提交裁定');
  const afterSubmit = deriveChapterState(engine);
  assert.equal(formatCompletion(submitted.snapshot.goal), '6/6');
  assert.equal(afterSubmit.stageId, 'ending');
  assert.equal(afterSubmit.storyEnding, true);
  assert.equal(engine.timeline.size, timelineBefore + 1);
});

test('不同解法支持：不按固定规则文本判定——换成另一条让操作者成为不存在者的规则也能达成安全结局', () => {
  const fl = runFinalLie();
  const engine = fl.engine;
  engine.backtrack(fl.danger6.snapshot.snapshotId);
  assert.equal(deriveChapterState(engine).stageId, 'dangerSeated');
  // 替代裁定规则：每当钟响，指定对象 operator.player 成为不存在者（与文档句式不同，但真实状态满足结局条件）
  const altRuling: RuleDef = playerRule(
    'ALT.ruling',
    '每当钟响起，operator.player 成为 不存在者。',
    { kind: 'id', id: 'operator.player' },
    action('Become', { identity: 'Nonexistent', polarity: 'add' }),
    { trigger: { event: 'BellRung' } },
  );
  const base = baselineRaiseRule('F.base');
  const rules = slotRules(base, altRuling);
  const effectiveUnlocks = [...new Set([...engine.getCurrent().unlocks, 'become:Nonexistent'])].sort();
  assert.deepEqual(validateDraft(rules, { world: engine.getCurrent().world, unlocks: effectiveUnlocks }), []);
  const step = run(
    engine,
    { kind: 'ring', rules, activateGray: ['gray.L', 'gray.N'], grantUnlocks: ['become:Nonexistent'] },
    '替代裁定',
  );
  assert.equal(formatCompletion(step.snapshot.goal), '6/6');
  const ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'ending');
  assert.equal(ch.storyEnding, true);
  assert.equal(ch.endingAchieved, true);
  assert.equal(ch.dangerousCompletion, false);
  assert.equal(ch.presentation.phase, 'cloud');
});

test('提示修订：实验三说明事件触发占条件额度、安全裁定提示实验解锁，错误文案与界面词块一致', () => {
  const fl = runFinalLie();
  const engine = fl.engine;

  engine.backtrack(fl.seatOwner.snapshot.snapshotId);
  let ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'reflection');
  assert.ok(ch.hints[1].text.includes('任一倒影'));
  assert.ok(ch.hints[1].text.includes('持续生效（无事件）'));
  assert.ok(ch.hints[2].text.includes('条件额度'));
  assert.ok(ch.hints[2].text.includes('最多可再加 1 个条件'));
  assert.ok(ch.hints[2].text.includes('倒影对应杯的席位为空'));

  engine.backtrack(fl.danger6.snapshot.snapshotId);
  ch = deriveChapterState(engine);
  assert.equal(ch.stageId, 'dangerSeated');
  assert.ok(ch.hints[1].text.includes('实验解锁：不存在者'));
  assert.ok(ch.hints[2].text.includes('实验解锁：不存在者'));
  assert.ok(ch.hints[2].text.includes('裁定开放：灰规 L/N'));

  const overLimit = playerRule(
    'T.limit.reflection',
    '每当钟响起，若杯子无主且有宾客身份，显示操作者。',
    { kind: 'type', type: 'Cup', identity: 'Guest' },
    action('Display', { target: { kind: 'const', id: 'operator.player' } }),
    {
      trigger: { event: 'BellRung' },
      conditions: [
        { kind: 'Property', target: { kind: 'self' }, property: 'ownerless', op: '=', value: true },
        { kind: 'Property', target: { kind: 'self' }, property: 'identity', op: 'contains', value: 'Guest' },
      ],
    },
  );
  const issues = validateDraft([overLimit], { world: engine.getCurrent().world, unlocks: [] });
  const limit = issues.find((i) => i.code === 'CONDITION_LIMIT');
  assert.ok(limit, '应触发条件额度错误');
  assert.ok(limit.message.includes('事件触发时最多可再加 1 个条件'));
  assert.ok(limit.message.includes('当前 2 个条件'));
  assert.ok(limit.message.includes('持续生效（无事件）'));
});

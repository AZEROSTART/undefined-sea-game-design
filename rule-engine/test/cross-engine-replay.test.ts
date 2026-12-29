import test from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import {
  chmodSync,
  copyFileSync,
  mkdtempSync,
  readFileSync,
  rmSync,
  statSync,
  writeFileSync,
} from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

import { compareValues, cupPoseToleranceFor } from '../replay/compare.ts';
import { assertOperationReconstructable } from '../replay/cases.ts';
import {
  FIXTURE_RELATIVE_PATH,
  FIXTURE_SCHEMA,
  FIXTURE_SCHEMA_VERSION,
  type ReplayFixture,
} from '../replay/schema.ts';
import { verifyFixtureObject, verifyFixtureText } from '../replay/verify.ts';

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const FIXTURE_PATH = resolve(ROOT, FIXTURE_RELATIVE_PATH);

function readFixture<T = ReplayFixture>(): T {
  return JSON.parse(readFileSync(FIXTURE_PATH, 'utf8')) as T;
}

function sha256File(path: string): string {
  return createHash('sha256').update(readFileSync(path)).digest('hex');
}

function runNode(script: string, args: string[]) {
  return spawnSync(process.execPath, [resolve(ROOT, script), ...args], {
    cwd: ROOT,
    encoding: 'utf8',
  });
}

function mustCase(fixture: ReplayFixture, id: string) {
  const found = fixture.cases.find((c) => c.id === id);
  assert.ok(found, `夹具应包含案例 ${id}`);
  return found!;
}

test('跨引擎夹具结构、版本与六类覆盖内容完整可重建', () => {
  const fixture = readFixture();
  assert.equal(fixture.schema, FIXTURE_SCHEMA);
  assert.equal(fixture.schemaVersion, FIXTURE_SCHEMA_VERSION);
  assert.equal(fixture.engineConfig.version, 1);
  assert.equal(fixture.engineConfig.seed, 20261229);
  assert.deepEqual(fixture.engineConfig.limits, { maxSteps: 64, maxBindingsPerRule: 32, maxQueue: 128 });
  assert.deepEqual(Object.keys(fixture.engineConfig.grayRules).sort(), ['gray.G', 'gray.L', 'gray.N']);
  assert.ok(fixture.tolerances.cupPosePosition > 0 && fixture.tolerances.cupPoseQuaternion > 0);
  assert.ok(Object.keys(fixture.initialWorld).length > 0);

  // 初态 S0
  const init = fixture.initialState;
  assert.equal(init.snapshotId, 'snap.0000');
  assert.equal(init.round, 0);
  assert.equal(init.goal.completion, 0);
  assert.equal(init.counts.raiseRecords, 0);
  assert.equal(init.cupPoses['cup.06'].raised, false);
  assert.equal(init.cupPoses['cup.06'].anomaly, false, 'S0 落碟，不悬空');
  assert.equal(init.cupPoses['cup.06'].basePosition[1], 1.605);
  assert.deepEqual(init.cupPoses['cup.06'].baseQuaternion, [0, 0, 0, 1]);
  assert.equal(init.chapter.stageId, 'prologue');

  // 所有操作显式完整：满 4 槽 + 灰规/解锁数组；规则定义是完整可重建 JSON 对象
  let opCount = 0;
  for (const caseDef of fixture.cases) {
    assert.ok(caseDef.steps.length > 0);
    for (const step of caseDef.steps) {
      opCount += 1;
      assert.deepEqual(assertOperationReconstructable(step.operation), []);
      if (step.operation.op === 'ring' || step.operation.op === 'silentOpen') {
        for (const rule of step.operation.rules) {
          if (!rule) continue;
          assert.ok(rule.id && rule.ownerKind === 'player');
          assert.ok(rule.subject && rule.action && Array.isArray(rule.conditions));
        }
      }
      const exp = step.expect;
      assert.equal(exp.ok, true);
      assert.ok(exp.resultHash.length === 64);
      assert.ok(exp.goal && Array.isArray(exp.goal.resolvedSeats));
      assert.ok(exp.counts.popped && exp.counts.dispatched);
      assert.deepEqual(Object.keys(exp.seats.occupants), [
        'seat.01', 'seat.02', 'seat.03', 'seat.04', 'seat.05', 'seat.06',
      ]);
      assert.deepEqual(Object.keys(exp.cupPoses), [
        'cup.01', 'cup.02', 'cup.03', 'cup.04', 'cup.05', 'cup.06',
      ]);
      assert.ok(Array.isArray(exp.events.dispatched) && Array.isArray(exp.events.popped));
      assert.ok(Array.isArray(exp.anomalies) && Array.isArray(exp.conflicts));
      assert.ok(exp.chapter && typeof exp.chapter.stageId === 'string');
    }
  }
  assert.equal(opCount, 27);

  // 敲钟 5/6
  const bell5 = mustCase(fixture, 'bell-5of6').steps[0].expect;
  assert.equal(bell5.goal.completion, 5);
  assert.deepEqual(bell5.goal.resolvedSeats, ['seat.01', 'seat.02', 'seat.03', 'seat.04', 'seat.05']);
  assert.equal(bell5.goal.seatStatus['seat.06'].reason, 'EmptySeatNoLegalLeave');
  assert.equal(bell5.counts.dispatched.RaiseSucceeded, 5);
  assert.equal(bell5.counts.popped.BellRung, 1);
  assert.equal(bell5.cupPoses['cup.06'].anomaly, true);
  assert.equal(bell5.cupPoses['cup.06'].basePosition[1], 1.605);
  assert.deepEqual(bell5.cupPoses['cup.06'].baseQuaternion, [0, 0, 0, 1]);
  assert.equal(bell5.raised['cup.06'], false);
  assert.deepEqual(
    bell5.events.dispatched.map((e) => e.type),
    ['RaiseSucceeded', 'RaiseSucceeded', 'RaiseSucceeded', 'RaiseSucceeded', 'RaiseSucceeded', 'AllSeatedRaised'],
  );
  assert.deepEqual(
    bell5.events.popped.slice(0, 2).map((e) => [e.type, e.sourceRuleId]),
    [['RoundStarted', 'system.round'], ['BellRung', 'system.ringInput']],
  );

  // 组合 A 两响 6/6
  const comboA = mustCase(fixture, 'combo-a-6of6');
  assert.deepEqual(comboA.steps.map((s) => s.expect.goal.completion), [5, 6]);
  const a2 = comboA.steps[1].expect;
  assert.equal(a2.goal.seatStatus['seat.06'].via, 'Fulfillment');
  assert.equal(a2.counts.raiseRecords, 6);
  assert.equal(a2.relations.belongs['cup.06'], 'seat.06');
  assert.equal(a2.cupPoses['cup.06'].raised, true);
  assert.ok(Math.abs(a2.cupPoses['cup.06'].basePosition[1] - (1.605 + 0.385)) < 1e-9);
  assert.deepEqual(a2.cupPoses['cup.06'].baseQuaternion, [
    0.08328869938850403, 0.01645033434033394, 0.19306699931621552, 0.9775058627128601,
  ]);
  assert.deepEqual(a2.anomalies.map((a) => a.key), [
    'cross.identity:seat.06:Guest', 'self.seat:seat.06',
  ]);

  // 组合 C 三响 + 静默三组对照
  const c3 = mustCase(fixture, 'combo-c-three-rings').steps[0].expect;
  assert.equal(c3.goal.completion, 5);
  assert.equal(c3.counts.popped.BellRung, 3);
  assert.equal(c3.counts.dispatched.BellRung, 2, '输入钟响之外由 R2 派发 2 次');
  assert.equal(c3.counts.dispatched.RaiseSucceeded, 15);
  assert.equal(c3.counts.dispatched.AllSeatedRaised, 3);
  assert.equal(c3.counts.bellRoundRingCount, 3);
  for (let i = 1; i <= 5; i += 1) {
    assert.ok(c3.identities[`guest.0${i}`].includes('Autonomous'));
  }
  assert.equal(c3.identities['seat.06'], undefined);

  const cControls = mustCase(fixture, 'combo-c-silent-controls');
  assert.equal(cControls.steps.length, 7);
  const fullSilent = cControls.steps[2].expect;
  const noR2Silent = cControls.steps[4].expect;
  const noR4Silent = cControls.steps[6].expect;
  assert.equal(fullSilent.round, 2);
  assert.equal(fullSilent.goal.completion, 5);
  assert.equal(fullSilent.counts.dispatched.RaiseSucceeded, 20);
  assert.equal(fullSilent.counts.popped.BellRung, 3);
  assert.equal(fullSilent.counts.dispatched.AllSeatedRaised, 4);
  assert.equal(fullSilent.counts.bellRoundRingCount, 3);
  assert.ok(fullSilent.events.popped.every((e) => !(e.type === 'BellRung' && e.sourceRuleId === 'system.ringInput')));
  assert.equal(noR2Silent.goal.completion, 5);
  assert.equal(noR2Silent.counts.dispatched.RaiseSucceeded, 5);
  assert.equal(noR2Silent.counts.popped.BellRung, 0);
  assert.equal(noR2Silent.counts.dispatched.AllSeatedRaised, 1);
  assert.equal(noR2Silent.counts.bellRoundRingCount, 0);
  assert.equal(noR4Silent.goal.completion, 0);
  assert.equal(noR4Silent.counts.dispatched.RaiseSucceeded, 0);
  assert.equal(noR4Silent.counts.popped.BellRung, 0);
  assert.equal(noR4Silent.counts.dispatched.AllSeatedRaised, 0);
  assert.equal(noR4Silent.counts.raiseRecords, 0);
  assert.equal(cControls.steps[2].expect.snapshotId, 'snap.0002');
  assert.equal(cControls.steps[4].expect.branchId, 'branch:snap.0003');
  assert.equal(cControls.steps[6].expect.branchId, 'branch:snap.0004');

  // 回溯恢复与分支隔离
  const back = mustCase(fixture, 'backtrack-recovery');
  assert.deepEqual(back.steps.map((s) => s.expect.goal.completion), [5, 5, 6, 5, 6, 6]);
  assert.deepEqual(back.steps.map((s) => s.expect.snapshotId), [
    'snap.0001', 'snap.0001', 'snap.0002', 'snap.0001', 'snap.0003', 'snap.0002',
  ]);
  assert.equal(back.steps[2].expect.branchId, 'main');
  assert.equal(back.steps[4].expect.branchId, 'branch:snap.0003');
  assert.equal(back.steps[5].expect.branchId, 'main');
  assert.equal(back.steps[2].expect.resultHash, back.steps[4].expect.resultHash);
  assert.equal(back.steps[1].expect.evidence?.objectId, 'cup.06');
  assert.equal(back.steps[3].expect.evidence?.objectId, 'cup.06', '回溯不抹除证据槽');
  assert.equal(back.steps[5].expect.evidence?.objectId, 'cup.06');
  assert.equal(back.steps[3].expect.relations.seatedAt['seat.06'], 'seat.06');
  assert.equal(back.steps[3].expect.identities['seat.06'][0], 'Guest');
  assert.equal(back.steps[3].expect.raised['cup.06'], false);

  // 危险结局与安全结局
  const ending = mustCase(fixture, 'danger-and-safe-ending');
  assert.equal(ending.steps.length, 10);
  const nearest = ending.steps[2].expect;
  assert.equal(nearest.anomalies[0].type, 'TargetAmbiguous');
  assert.deepEqual((nearest.anomalies[0].details as { candidates: string[] }).candidates, ['guest.01', 'guest.05']);
  const proof = ending.steps[5].expect;
  assert.equal(proof.relations.belongs['cup.06'], 'operator.player');
  assert.deepEqual(proof.proof.ledger, ['operator.player']);
  assert.ok(proof.ruleState.activeGrayRules.includes('gray.G'));
  const danger5 = ending.steps[7].expect;
  assert.equal(danger5.relations.seatedAt['operator.player'], 'seat.06');
  assert.equal(danger5.goal.seatStatus['seat.06'].reason, 'NoRaiseRecord');
  assert.equal(danger5.goal.completion, 5);
  const danger6 = ending.steps[8].expect;
  assert.equal(danger6.goal.completion, 6);
  assert.equal(danger6.chapter.stageId, 'dangerSeated');
  assert.equal(danger6.chapter.sandboxComplete, true);
  assert.equal(danger6.chapter.dangerousCompletion, true);
  assert.equal(danger6.chapter.storyEnding, false);
  assert.equal(danger6.chapter.endingAchieved, false);
  assert.equal(danger6.cupPoses['cup.06'].raised, true);
  assert.ok(Math.abs(danger6.cupPoses['cup.06'].basePosition[1] - 1.99) < 1e-9);
  const safe = ending.steps[9].expect;
  assert.equal(safe.goal.completion, 6);
  assert.equal(safe.goal.seatStatus['seat.06'].via, 'LegalLeave');
  assert.deepEqual(safe.identities['operator.player'], ['Guest', 'Nonexistent', 'Operator']);
  assert.equal(safe.relations.seatedAt['operator.player'], undefined);
  assert.deepEqual(safe.worldStats.legalLeaves, [
    { seatId: 'seat.06', guestId: 'operator.player', issuerRuleId: 'gray.L' },
  ]);
  assert.deepEqual(safe.ruleState.activeGrayRules, ['gray.G', 'gray.L', 'gray.N']);
  assert.equal(safe.chapter.stageId, 'ending');
  assert.equal(safe.chapter.storyEnding, true);
  assert.equal(safe.chapter.endingAchieved, true);
  assert.equal(safe.chapter.dangerousCompletion, false);
  assert.equal(safe.counts.raiseRecords, 5);
});

test('独立重放校验：已提交夹具从 JSON 从零重建并通过字段级比对', () => {
  const beforeHash = sha256File(FIXTURE_PATH);
  const beforeMtime = statSync(FIXTURE_PATH).mtimeMs;
  const result = verifyFixtureText(readFileSync(FIXTURE_PATH, 'utf8'));
  assert.deepEqual(result.diffs, []);
  assert.equal(result.ok, true);
  assert.equal(result.cases.length, 6);
  assert.equal(result.steps, 27);
  assert.ok(result.checked > 20000, `应逐字段比对大量字段，实际 ${result.checked}`);

  const cli = runNode('replay/verify.ts', ['--file', FIXTURE_RELATIVE_PATH]);
  assert.equal(cli.status, 0, cli.stderr || cli.stdout);
  assert.match(cli.stdout, /PASS 案例 bell-5of6/);
  assert.match(cli.stdout, /案例 6 个 \/ 操作 27 步/);
  assert.match(cli.stdout, /0 差异/);
  assert.equal(sha256File(FIXTURE_PATH), beforeHash, '校验命令不得改写夹具');
  assert.equal(statSync(FIXTURE_PATH).mtimeMs, beforeMtime);
});

test('重复生成字节一致且与已提交夹具一致；生成只写显式 --out 临时路径', () => {
  const beforeHash = sha256File(FIXTURE_PATH);
  const beforeMtime = statSync(FIXTURE_PATH).mtimeMs;
  const dir = mkdtempSync(join(tmpdir(), 'mixiang-replay-gen-'));
  try {
    const outA = join(dir, 'a.json');
    const outB = join(dir, 'b.json');
    const genA = runNode('replay/generate.ts', ['--out', outA]);
    const genB = runNode('replay/generate.ts', ['--out', outB]);
    assert.equal(genA.status, 0, genA.stderr || genA.stdout);
    assert.equal(genB.status, 0, genB.stderr || genB.stdout);
    const bytesA = readFileSync(outA);
    const bytesB = readFileSync(outB);
    assert.ok(bytesA.equals(bytesB), '连续两次生成应字节完全一致');
    const committed = readFileSync(FIXTURE_PATH);
    assert.ok(bytesA.equals(committed), '重复生成结果应与已提交夹具字节一致');
    assert.ok(!bytesA.toString('utf8').includes(ROOT), '夹具不得写入本机绝对路径或时间戳');
    assert.equal(sha256File(FIXTURE_PATH), beforeHash, '正常生成到临时路径不得覆盖已提交夹具');
    assert.equal(statSync(FIXTURE_PATH).mtimeMs, beforeMtime);

    // 缺少显式 --out 时生成器拒绝执行且不写任何文件
    const noOut = runNode('replay/generate.ts', []);
    assert.notEqual(noOut.status, 0);
    assert.match(noOut.stderr, /--out <path>/);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('篡改预期能定位到具体字段路径（值、浮点、事件顺序、缺字段），CLI 返回失败', () => {
  const original = readFixture();
  const tampered = JSON.parse(JSON.stringify(original)) as ReplayFixture;
  const caseIndex = tampered.cases.findIndex((c) => c.id === 'bell-5of6');
  assert.ok(caseIndex >= 0);
  const expect = tampered.cases[caseIndex].steps[0].expect;
  expect.goal.completion = 4;
  expect.cupPoses['cup.06'].basePosition[1] = 1.615;
  expect.events.dispatched[0].type = 'Leave';
  delete (expect.ruleState as unknown as Record<string, unknown>).focusId;

  const result = verifyFixtureObject(tampered);
  assert.equal(result.ok, false);
  const paths = result.diffs.map((d) => d.path);
  const prefix = `$.cases[${caseIndex}].steps[0].expect`;
  assert.ok(paths.includes(`${prefix}.goal.completion`), paths.join('\n'));
  assert.ok(paths.includes(`${prefix}.cupPoses.cup.06.basePosition[1]`), paths.join('\n'));
  assert.ok(paths.includes(`${prefix}.events.dispatched[0].type`), paths.join('\n'));
  assert.ok(paths.includes(`${prefix}.ruleState.focusId`), paths.join('\n'));
  const goalDiff = result.diffs.find((d) => d.path === `${prefix}.goal.completion`)!;
  assert.equal(goalDiff.expected, 4);
  assert.equal(goalDiff.actual, 5);
  assert.equal(goalDiff.kind, 'value');
  const poseDiff = result.diffs.find((d) => d.path === `${prefix}.cupPoses.cup.06.basePosition[1]`)!;
  assert.match(poseDiff.message, /超出容差/);

  const dir = mkdtempSync(join(tmpdir(), 'mixiang-replay-tamper-'));
  try {
    const tamperedPath = join(dir, 'tampered.json');
    writeFileSync(tamperedPath, `${JSON.stringify(tampered, null, 2)}\n`, 'utf8');
    const cli = runNode('replay/verify.ts', ['--file', tamperedPath]);
    assert.equal(cli.status, 1);
    assert.match(cli.stdout, /校验失败/);
    assert.ok(cli.stdout.includes(`${prefix}.goal.completion`));
    assert.ok(cli.stdout.includes(`${prefix}.cupPoses.cup.06.basePosition[1]`));
    assert.ok(cli.stdout.includes(`${prefix}.events.dispatched[0].type`));
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('浮点容差仅作用于杯位姿分量；其余数值与事件顺序必须精确', () => {
  const fixture = readFixture();
  const caseIndex = fixture.cases.findIndex((c) => c.id === 'bell-5of6');
  const within = JSON.parse(JSON.stringify(fixture)) as ReplayFixture;
  const withinExpect = within.cases[caseIndex].steps[0].expect;
  withinExpect.cupPoses['cup.06'].basePosition[1] += 5e-7;
  assert.equal(verifyFixtureObject(within).ok, true, '5e-7 在 1e-6 容差内');

  const beyond = JSON.parse(JSON.stringify(fixture)) as ReplayFixture;
  const beyondExpect = beyond.cases[caseIndex].steps[0].expect;
  beyondExpect.cupPoses['cup.06'].basePosition[1] += 2e-6;
  const beyondResult = verifyFixtureObject(beyond);
  assert.equal(beyondResult.ok, false);
  assert.deepEqual(
    beyondResult.diffs.map((d) => d.path),
    [`$.cases[${caseIndex}].steps[0].expect.cupPoses.cup.06.basePosition[1]`],
  );

  // 同一数值改动若发生在非位姿字段（如钟计数）不受容差保护
  const countTamper = JSON.parse(JSON.stringify(fixture)) as ReplayFixture;
  countTamper.cases[caseIndex].steps[0].expect.counts.bellTotalRingCount += 1;
  const countResult = verifyFixtureObject(countTamper);
  assert.equal(countResult.ok, false);
  assert.ok(
    countResult.diffs.some((d) => d.path === `$.cases[${caseIndex}].steps[0].expect.counts.bellTotalRingCount`),
  );

  const tolerances = { cupPosePosition: 1e-6, cupPoseQuaternion: 1e-6 };
  const toleranceFor = (path: string) => cupPoseToleranceFor(tolerances, path);
  assert.equal(
    compareValues(1.605, 1.6050005, { path: '$.cupPoses.cup.06.basePosition[1]', toleranceFor }).diffs.length,
    0,
  );
  assert.equal(
    compareValues(1.605, 1.605005, { path: '$.cupPoses.cup.06.basePosition[1]', toleranceFor }).diffs.length,
    1,
  );
  assert.equal(
    compareValues(3, 4, { path: '$.counts.bellTotalRingCount', toleranceFor }).diffs.length,
    1,
  );
});

test('校验器只读拒绝被改版本夹具；只读文件也能跑通', () => {
  const fixture = readFixture();
  const future = JSON.parse(JSON.stringify(fixture)) as Record<string, unknown>;
  future.schemaVersion = 2;
  const badVersion = verifyFixtureObject(future);
  assert.equal(badVersion.ok, false);
  assert.equal(badVersion.diffs[0].path, '$.schemaVersion');

  const dir = mkdtempSync(join(tmpdir(), 'mixiang-replay-readonly-'));
  try {
    const readonlyPath = join(dir, 'readonly.json');
    copyFileSync(FIXTURE_PATH, readonlyPath);
    chmodSync(readonlyPath, 0o444);
    const before = sha256File(readonlyPath);
    const cli = runNode('replay/verify.ts', ['--file', readonlyPath]);
    assert.equal(cli.status, 0, cli.stderr || cli.stdout);
    assert.equal(sha256File(readonlyPath), before);
  } finally {
    try {
      chmodSync(join(dir, 'readonly.json'), 0o644);
    } catch {
      // 文件可能已被清理
    }
    rmSync(dir, { recursive: true, force: true });
  }
});

test('独立规格结构校验：空集、缺案例、截断/删末步、重复替换与操作标识篡改均失败', () => {
  const original = readFixture();
  const runCliOn = (fixture: unknown) => {
    const dir = mkdtempSync(join(tmpdir(), 'mixiang-replay-struct-'));
    const path = join(dir, 'fixture.json');
    writeFileSync(path, `${JSON.stringify(fixture, null, 2)}\n`, 'utf8');
    try {
      return runNode('replay/verify.ts', ['--file', path]);
    } finally {
      rmSync(dir, { recursive: true, force: true });
    }
  };

  // cases=[]：不能空集通过，必须报出所有必测案例缺失。
  const empty = JSON.parse(JSON.stringify(original)) as ReplayFixture;
  empty.cases = [];
  const emptyResult = verifyFixtureObject(empty);
  assert.equal(emptyResult.ok, false);
  const emptyText = emptyResult.diffs.map((d) => `${d.path} ${d.message}`).join('\n');
  for (const id of [
    'bell-5of6', 'combo-a-6of6', 'combo-c-three-rings',
    'combo-c-silent-controls', 'backtrack-recovery', 'danger-and-safe-ending',
  ]) {
    assert.ok(emptyText.includes(id), `应报告缺少必测案例 ${id}`);
  }
  assert.equal(runCliOn(empty).status, 1);

  // 删整案 combo-a-6of6。
  const missingComboA = JSON.parse(JSON.stringify(original)) as ReplayFixture;
  missingComboA.cases = missingComboA.cases.filter((c) => c.id !== 'combo-a-6of6');
  const missingComboAResult = verifyFixtureObject(missingComboA);
  assert.equal(missingComboAResult.ok, false);
  assert.ok(
    missingComboAResult.diffs.some((d) => d.kind === 'missing' && d.expected === 'combo-a-6of6'),
    missingComboAResult.diffs.map((d) => `${d.path} ${d.message}`).join('\n'),
  );
  assert.equal(runCliOn(missingComboA).status, 1);

  // 删 combo-a-6of6 末步。
  const cutComboA = JSON.parse(JSON.stringify(original)) as ReplayFixture;
  const comboAIdx = cutComboA.cases.findIndex((c) => c.id === 'combo-a-6of6');
  cutComboA.cases[comboAIdx].steps.pop();
  const cutComboAResult = verifyFixtureObject(cutComboA);
  assert.equal(cutComboAResult.ok, false);
  assert.ok(cutComboAResult.diffs.some((d) => d.path === `$.cases[${comboAIdx}].steps`));
  assert.ok(cutComboAResult.diffs.some((d) => d.path === `$.cases[${comboAIdx}].steps[1]` && d.kind === 'missing'));
  assert.equal(runCliOn(cutComboA).status, 1);

  // 删 danger-and-safe-ending 末步（不能只保留前 9 步仍通过）。
  const cutDanger = JSON.parse(JSON.stringify(original)) as ReplayFixture;
  const dangerIdx = cutDanger.cases.findIndex((c) => c.id === 'danger-and-safe-ending');
  cutDanger.cases[dangerIdx].steps.pop();
  const cutDangerResult = verifyFixtureObject(cutDanger);
  assert.equal(cutDangerResult.ok, false);
  assert.ok(
    cutDangerResult.diffs.some((d) => d.path === `$.cases[${dangerIdx}].steps` && d.expected === 10 && d.actual === 9),
    cutDangerResult.diffs.map((d) => `${d.path} ${d.kind} ${d.message}`).join('\n'),
  );
  assert.ok(
    cutDangerResult.diffs.some((d) => d.path === `$.cases[${dangerIdx}].steps[9]` && d.kind === 'missing'),
    cutDangerResult.diffs.map((d) => `${d.path} ${d.kind} ${d.message}`).join('\n'),
  );
  assert.equal(runCliOn(cutDanger).status, 1);

  // 删整案 combo-c-silent-controls（静默对照不可缺）。
  const missingSilent = JSON.parse(JSON.stringify(original)) as ReplayFixture;
  missingSilent.cases = missingSilent.cases.filter((c) => c.id !== 'combo-c-silent-controls');
  const missingSilentResult = verifyFixtureObject(missingSilent);
  assert.equal(missingSilentResult.ok, false);
  assert.ok(
    missingSilentResult.diffs.some((d) => d.kind === 'missing' && d.expected === 'combo-c-silent-controls'),
    missingSilentResult.diffs.map((d) => `${d.path} ${d.message}`).join('\n'),
  );
  assert.equal(runCliOn(missingSilent).status, 1);

  // 重复案例/重复替换：把末案 id 改成前面的 combo-a-6of6。
  const duplicate = JSON.parse(JSON.stringify(original)) as ReplayFixture;
  duplicate.cases[duplicate.cases.length - 1].id = 'combo-a-6of6';
  const duplicateResult = verifyFixtureObject(duplicate);
  assert.equal(duplicateResult.ok, false);
  const duplicateText = duplicateResult.diffs.map((d) => `${d.path} ${d.message}`).join('\n');
  assert.match(duplicateText, /案例 id 重复/);
  assert.ok(duplicateResult.diffs.some((d) => d.kind === 'missing' && d.expected === 'danger-and-safe-ending'));
  assert.equal(runCliOn(duplicate).status, 1);

  // 替换操作标识（把 combo-c 静默第一步回溯目标改错），独立规格必须拒绝。
  const replacedOp = JSON.parse(JSON.stringify(original)) as ReplayFixture;
  const silentIdx = replacedOp.cases.findIndex((c) => c.id === 'combo-c-silent-controls');
  const backtrackStep = replacedOp.cases[silentIdx].steps[1].operation;
  assert.equal(backtrackStep.op, 'backtrack');
  if (backtrackStep.op === 'backtrack') backtrackStep.toSnapshot = 'snap.0002';
  const replacedResult = verifyFixtureObject(replacedOp);
  assert.equal(replacedResult.ok, false);
  assert.ok(
    replacedResult.diffs.some(
      (d) => d.path === `$.cases[${silentIdx}].steps[1].operation` && d.kind === 'value',
    ),
    replacedResult.diffs.map((d) => `${d.path} ${d.kind} ${d.message}`).join('\n'),
  );
  assert.equal(runCliOn(replacedOp).status, 1);
});

test('独立配置校验：放宽容差+改位姿必须失败，且容差上限与配置逐项篡改均失败', () => {
  const original = readFixture();
  const clone = () => JSON.parse(JSON.stringify(original)) as ReplayFixture;

  // 同时把容差放宽到 0.01 并改位姿 +0.005：不能因被测容差放宽而通过，配置与位姿都应报出。
  const loose = clone();
  loose.tolerances.cupPosePosition = 0.01;
  const bellIdx = loose.cases.findIndex((c) => c.id === 'bell-5of6');
  loose.cases[bellIdx].steps[0].expect.cupPoses['cup.06'].basePosition[1] += 0.005;
  const looseResult = verifyFixtureObject(loose);
  assert.equal(looseResult.ok, false);
  const loosePaths = looseResult.diffs.map((d) => d.path);
  assert.ok(loosePaths.includes('$.tolerances.cupPosePosition'), loosePaths.join('\n'));
  assert.ok(
    loosePaths.includes(`$.cases[${bellIdx}].steps[0].expect.cupPoses.cup.06.basePosition[1]`),
    loosePaths.join('\n'),
  );
  const tolDiff = looseResult.diffs.find((d) => d.path === '$.tolerances.cupPosePosition')!;
  assert.match(tolDiff.message, /独立可信上限/);

  const dir = mkdtempSync(join(tmpdir(), 'mixiang-replay-config-'));
  try {
    const loosePath = join(dir, 'loose.json');
    writeFileSync(loosePath, `${JSON.stringify(loose, null, 2)}\n`, 'utf8');
    const cli = runNode('replay/verify.ts', ['--file', loosePath]);
    assert.equal(cli.status, 1);
    assert.ok(cli.stdout.includes('$.tolerances.cupPosePosition'));
    assert.ok(cli.stdout.includes(`$.cases[${bellIdx}].steps[0].expect.cupPoses.cup.06.basePosition[1]`));
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }

  // 逐项改关键配置：每一项都必须失败并定位到配置路径。
  const configMutations: Array<{ name: string; mutate: (f: ReplayFixture) => void; path: string }> = [
    { name: 'poseConstants.raiseLift', mutate: (f) => { f.poseConstants.raiseLift = 0.4; }, path: '$.poseConstants.raiseLift' },
    { name: 'poseConstants.anomalyLift', mutate: (f) => { f.poseConstants.anomalyLift = 0.33; }, path: '$.poseConstants.anomalyLift' },
    { name: 'poseConstants.anomalyBob', mutate: (f) => { f.poseConstants.anomalyBob = 0.06; }, path: '$.poseConstants.anomalyBob' },
    { name: 'poseConstants.anomalySwayX', mutate: (f) => { f.poseConstants.anomalySwayX = 0.04; }, path: '$.poseConstants.anomalySwayX' },
    { name: 'poseConstants.anomalySwayZ', mutate: (f) => { f.poseConstants.anomalySwayZ = 0.03; }, path: '$.poseConstants.anomalySwayZ' },
    { name: 'poseConstants.cup06RestY', mutate: (f) => { f.poseConstants.cup06RestY = 1.61; }, path: '$.poseConstants.cup06RestY' },
    { name: 'eventPriority.BellRung', mutate: (f) => { (f.engineConfig.eventPriority as Record<string, number>).BellRung = 9; }, path: '$.engineConfig.eventPriority.BellRung' },
    { name: 'eventPriority.Leave', mutate: (f) => { (f.engineConfig.eventPriority as Record<string, number>).Leave = 9; }, path: '$.engineConfig.eventPriority.Leave' },
    { name: 'vocabulary.actions[0]', mutate: (f) => { (f.engineConfig.vocabulary.actions as unknown as string[])[0] = 'Explode'; }, path: '$.engineConfig.vocabulary.actions[0]' },
    { name: 'vocabulary.events', mutate: (f) => { (f.engineConfig.vocabulary.events as unknown as string[]).push('ExtraEvent'); }, path: '$.engineConfig.vocabulary.events[6]' },
    { name: 'vocabulary.identities', mutate: (f) => { (f.engineConfig.vocabulary.identities as unknown as string[])[0] = 'Visitor'; }, path: '$.engineConfig.vocabulary.identities[0]' },
    { name: 'limits.maxSteps', mutate: (f) => { f.engineConfig.limits.maxSteps = 65; }, path: '$.engineConfig.limits.maxSteps' },
    { name: 'limits.maxBindingsPerRule', mutate: (f) => { f.engineConfig.limits.maxBindingsPerRule = 33; }, path: '$.engineConfig.limits.maxBindingsPerRule' },
    { name: 'limits.maxQueue', mutate: (f) => { f.engineConfig.limits.maxQueue = 129; }, path: '$.engineConfig.limits.maxQueue' },
    { name: 'engineConfig.version', mutate: (f) => { f.engineConfig.version = 2; }, path: '$.engineConfig.version' },
    { name: 'engineConfig.seed', mutate: (f) => { (f.engineConfig as { seed: number }).seed = 1; }, path: '$.engineConfig.seed' },
    { name: 'grayRules.gray.G.label', mutate: (f) => { (f.engineConfig.grayRules['gray.G'] as { label?: string }).label = 'tampered'; }, path: '$.engineConfig.grayRules.gray.G.label' },
    { name: 'tolerances.cupPosePosition', mutate: (f) => { f.tolerances.cupPosePosition = 0.01; }, path: '$.tolerances.cupPosePosition' },
    { name: 'tolerances.cupPoseQuaternion', mutate: (f) => { f.tolerances.cupPoseQuaternion = 0.01; }, path: '$.tolerances.cupPoseQuaternion' },
    { name: 'tolerances.negative', mutate: (f) => { f.tolerances.cupPosePosition = -0.001; }, path: '$.tolerances.cupPosePosition' },
    { name: 'tolerances.nonfinite', mutate: (f) => { f.tolerances.cupPosePosition = Number.POSITIVE_INFINITY; }, path: '$.tolerances.cupPosePosition' },
    { name: 'tolerances.string', mutate: (f) => { (f.tolerances as unknown as Record<string, unknown>).cupPosePosition = '0.01'; }, path: '$.tolerances.cupPosePosition' },
  ];
  for (const item of configMutations) {
    const tampered = clone();
    item.mutate(tampered);
    const result = verifyFixtureObject(tampered);
    assert.equal(result.ok, false, `${item.name} 篡改必须失败`);
    assert.ok(
      result.diffs.some((d) => d.path === item.path),
      `${item.name} 应定位到 ${item.path}，实际：\n${result.diffs.map((d) => `${d.path} ${d.message}`).join('\n')}`,
    );
  }

  // CLI 对被改坏的关键配置同样非零退出（抽查 limits 与 eventPriority）。
  for (const item of configMutations.filter((x) => x.name === 'limits.maxSteps' || x.name === 'eventPriority.BellRung')) {
    const tampered = clone();
    item.mutate(tampered);
    const dir2 = mkdtempSync(join(tmpdir(), 'mixiang-replay-cfg-cli-'));
    try {
      const p = join(dir2, 'config.json');
      writeFileSync(p, `${JSON.stringify(tampered, null, 2)}\n`, 'utf8');
      const cli = runNode('replay/verify.ts', ['--file', p]);
      assert.equal(cli.status, 1, `${item.name} CLI 应失败`);
      assert.ok(cli.stdout.includes(item.path));
    } finally {
      rmSync(dir2, { recursive: true, force: true });
    }
  }
});

test('容差边界正反例：上限内允许、超限/负数/非有限拒绝，非位姿字段仍精确', () => {
  const fixture = readFixture();
  const bellIdx = fixture.cases.findIndex((c) => c.id === 'bell-5of6');
  const clone = () => JSON.parse(JSON.stringify(fixture)) as ReplayFixture;

  // 容差边界（直接比较器）：差值恰为 1e-6 允许，超过 1e-6 拒绝；容差 0 只接受完全相等。
  const tolerances = { cupPosePosition: 1e-6, cupPoseQuaternion: 1e-6 };
  const toleranceFor = (path: string) => cupPoseToleranceFor(tolerances, path);
  assert.equal(
    compareValues(0, 1e-6, { path: '$.cupPoses.cup.06.basePosition[0]', toleranceFor }).diffs.length,
    0,
    '差值等于容差上限应通过',
  );
  assert.equal(
    compareValues(0, 1.000001e-6, { path: '$.cupPoses.cup.06.basePosition[0]', toleranceFor }).diffs.length,
    1,
    '差值超过容差上限应失败',
  );
  assert.equal(
    compareValues(0, 0, { path: '$.cupPoses.cup.06.baseQuaternion[0]', toleranceFor }).diffs.length,
    0,
  );
  assert.equal(
    compareValues(0, 1e-300, { path: '$.cupPoses.cup.06.baseQuaternion[0]', toleranceFor: () => 0 }).diffs.length,
    1,
    '非位姿路径容差为 0 时微小差异也必须失败',
  );

  // 夹具声明更紧容差 5e-7 时，4e-7 位姿改动通过，6e-7 拒绝。
  const tighter = clone();
  tighter.tolerances.cupPosePosition = 5e-7;
  tighter.cases[bellIdx].steps[0].expect.cupPoses['cup.06'].basePosition[1] += 4e-7;
  assert.equal(verifyFixtureObject(tighter).ok, true);
  const tighterBeyond = clone();
  tighterBeyond.tolerances.cupPosePosition = 5e-7;
  tighterBeyond.cases[bellIdx].steps[0].expect.cupPoses['cup.06'].basePosition[1] += 6e-7;
  const tighterBeyondResult = verifyFixtureObject(tighterBeyond);
  assert.equal(tighterBeyondResult.ok, false);
  assert.ok(
    tighterBeyondResult.diffs.some(
      (d) => d.path === `$.cases[${bellIdx}].steps[0].expect.cupPoses.cup.06.basePosition[1]`,
    ),
  );

  // 合法上限 1e-6 内的 +5e-7 与超上限 +2e-6 正反例（既有回归的边界补充）。
  const within = clone();
  within.cases[bellIdx].steps[0].expect.cupPoses['cup.06'].basePosition[1] += 5e-7;
  assert.equal(verifyFixtureObject(within).ok, true);
  const beyond = clone();
  beyond.cases[bellIdx].steps[0].expect.cupPoses['cup.06'].basePosition[1] += 2e-6;
  const beyondResult = verifyFixtureObject(beyond);
  assert.equal(beyondResult.ok, false);
  assert.deepEqual(
    beyondResult.diffs.map((d) => d.path),
    [`$.cases[${bellIdx}].steps[0].expect.cupPoses.cup.06.basePosition[1]`],
  );

  // 容差缺失/非对象/多余字段也必须拒绝。
  for (const bad of [
    { key: 'missing', mutate: (f: ReplayFixture) => { delete (f as unknown as Record<string, unknown>).tolerances; } },
    {
      key: 'one key missing',
      mutate: (f: ReplayFixture) => { delete (f.tolerances as unknown as Record<string, unknown>).cupPoseQuaternion; },
    },
    {
      key: 'array',
      mutate: (f: ReplayFixture) => { (f as unknown as Record<string, unknown>).tolerances = []; },
    },
    {
      key: 'extra tolerance key',
      mutate: (f: ReplayFixture) => { (f.tolerances as unknown as Record<string, unknown>).cupPoseAll = 1; },
    },
  ]) {
    const tampered = clone();
    bad.mutate(tampered);
    assert.equal(verifyFixtureObject(tampered).ok, false, `${bad.key} 应失败`);
  }
});

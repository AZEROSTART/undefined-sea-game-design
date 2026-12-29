/**
 * 独立重放校验命令：只读取夹具 JSON，从 initialWorld + 内嵌规则/操作从零重建引擎并逐步重放，
 * 再用字段级比对定位任何预期差异。不导入案例定义或生成器，不写任何文件，绝不覆盖预期。
 */
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { RuleEngine } from '../src/index.ts';
import type { WorldState } from '../src/index.ts';
import {
  compareValues,
  cupPoseToleranceFor,
  type FieldDiff,
} from './compare.ts';
import { projectState } from './projection.ts';
import {
  FIXTURE_RELATIVE_PATH,
  FIXTURE_SCHEMA,
  FIXTURE_SCHEMA_VERSION,
  type ReplayFixture,
  type ReplayOperation,
} from './schema.ts';
import {
  REPLAY_SPEC_VERSION,
  REQUIRED_CASES,
  TRUSTED_ENGINE,
  TRUSTED_EVENT_PRIORITY,
  TRUSTED_GRAY_RULES,
  TRUSTED_LIMITS,
  TRUSTED_POSE_CONSTANTS,
  TRUSTED_TOLERANCE_MAX,
  TRUSTED_VOCABULARY,
  operationSignature,
} from './spec.ts';

export interface VerifyCaseSummary {
  id: string;
  steps: number;
  ok: boolean;
  lastSnapshotId: string | null;
  lastCompletion: number | null;
}

export interface VerifyResult {
  ok: boolean;
  diffs: FieldDiff[];
  checked: number;
  cases: VerifyCaseSummary[];
  steps: number;
}

function schemaError(
  path: string,
  expected: unknown,
  actual: unknown,
  message: string,
): VerifyResult {
  return {
    ok: false,
    diffs: [{ path, kind: 'value', expected, actual, message }],
    checked: 1,
    cases: [],
    steps: 0,
  };
}

function configDiff(
  diffs: FieldDiff[],
  path: string,
  kind: FieldDiff['kind'],
  expected: unknown,
  actual: unknown,
  message: string,
): void {
  diffs.push({ path, kind, expected, actual, message });
}

interface ConfigValidation {
  diffs: FieldDiff[];
  checked: number;
  tolerances: { cupPosePosition: number; cupPoseQuaternion: number };
}

/**
 * 关键配置校验：所有通过标准来自 replay/spec.ts 的独立版本化规格，
 * 尤其是 tolerances 必须在独立可信上限内且为有限数，绝不使用夹具自报容差放宽比对。
 */
function validateConfig(fixture: Partial<ReplayFixture>): ConfigValidation {
  const diffs: FieldDiff[] = [];
  let checked = 0;
  const check = (expected: unknown, actual: unknown, path: string) => {
    const res = compareValues(expected, actual, { path });
    diffs.push(...res.diffs);
    checked += res.checked;
  };

  const cfg = (fixture.engineConfig ?? {}) as NonNullable<ReplayFixture['engineConfig']>;
  check(TRUSTED_ENGINE.version, cfg.version, '$.engineConfig.version');
  check(TRUSTED_ENGINE.seed, cfg.seed, '$.engineConfig.seed');
  check(TRUSTED_LIMITS, cfg.limits, '$.engineConfig.limits');
  check(TRUSTED_EVENT_PRIORITY, cfg.eventPriority, '$.engineConfig.eventPriority');
  check(TRUSTED_VOCABULARY, cfg.vocabulary, '$.engineConfig.vocabulary');
  check(TRUSTED_GRAY_RULES, cfg.grayRules, '$.engineConfig.grayRules');
  check(TRUSTED_POSE_CONSTANTS, fixture.poseConstants, '$.poseConstants');

  const effective = {
    cupPosePosition: 0,
    cupPoseQuaternion: 0,
  };
  const assertToleranceKey = (
    raw: unknown,
    key: 'cupPosePosition' | 'cupPoseQuaternion',
    max: number,
  ) => {
    const path = `$.tolerances.${key}`;
    if (typeof raw !== 'number') {
      configDiff(
        diffs,
        path,
        raw === undefined ? 'missing' : 'type',
        `有限数值，范围 [0, ${max}]`,
        raw,
        `容差 ${key} 必须为有限数值且在独立可信上限 ${max} 内`,
      );
      checked += 1;
      return;
    }
    if (!Number.isFinite(raw)) {
      configDiff(
        diffs,
        path,
        'value',
        `有限数值，范围 [0, ${max}]`,
        String(raw),
        `容差 ${key} 不能是 NaN/Infinity`,
      );
      checked += 1;
      return;
    }
    if (raw < 0) {
      configDiff(diffs, path, 'value', `>= 0`, raw, `容差 ${key} 不能为负数`);
      checked += 1;
      return;
    }
    if (raw > max) {
      configDiff(
        diffs,
        path,
        'value',
        `<= ${max}`,
        raw,
        `容差 ${key}=${raw} 超出独立可信上限 ${max}，不得以被测数据放宽通过标准`,
      );
      checked += 1;
      return;
    }
    checked += 1;
    effective[key] = Math.min(raw, max);
  };

  const tolRaw = fixture.tolerances as unknown;
  if (!tolRaw || typeof tolRaw !== 'object' || Array.isArray(tolRaw)) {
    configDiff(
      diffs,
      '$.tolerances',
      tolRaw === undefined ? 'missing' : 'type',
      'object { cupPosePosition, cupPoseQuaternion }',
      tolRaw,
      '缺少容差声明对象',
    );
    checked += 1;
  } else {
    const tolerances = tolRaw as Record<string, unknown>;
    assertToleranceKey(
      Object.prototype.hasOwnProperty.call(tolerances, 'cupPosePosition') ? tolerances.cupPosePosition : undefined,
      'cupPosePosition',
      TRUSTED_TOLERANCE_MAX.cupPosePosition,
    );
    assertToleranceKey(
      Object.prototype.hasOwnProperty.call(tolerances, 'cupPoseQuaternion') ? tolerances.cupPoseQuaternion : undefined,
      'cupPoseQuaternion',
      TRUSTED_TOLERANCE_MAX.cupPoseQuaternion,
    );
    if ('note' in tolerances && typeof tolerances.note !== 'string') {
      configDiff(diffs, '$.tolerances.note', 'type', 'string', tolerances.note, '容差 note 必须为字符串');
      checked += 1;
    }
    for (const key of Object.keys(tolerances)) {
      if (!['cupPosePosition', 'cupPoseQuaternion', 'note'].includes(key)) {
        configDiff(diffs, `$.tolerances.${key}`, 'unexpected', undefined, tolerances[key], '未声明的容差字段');
        checked += 1;
      }
    }
  }
  return { diffs, checked, tolerances: effective };
}

/** 独立规格核对：必测案例 ID 完整且唯一、步数/步序/操作标识/快照顺序与 v1 规格一致。 */
function validateCasesSpec(fixture: Partial<ReplayFixture>): { diffs: FieldDiff[]; checked: number } {
  const diffs: FieldDiff[] = [];
  let checked = 0;
  const rawCases = fixture.cases as unknown;
  if (!Array.isArray(rawCases)) {
    configDiff(
      diffs,
      '$.cases',
      rawCases === undefined ? 'missing' : 'type',
      'array of required cases',
      rawCases,
      'cases 必须为数组',
    );
    return { diffs, checked: checked + 1 };
  }
  const cases = rawCases as unknown[];
  const requiredIds = REQUIRED_CASES.map((c) => c.id);
  const requiredSet = new Set(requiredIds);
  const indicesById = new Map<string, number[]>();
  const ids: Array<string | null> = [];

  cases.forEach((raw, index) => {
    checked += 1;
    if (!raw || typeof raw !== 'object' || Array.isArray(raw)) {
      ids.push(null);
      configDiff(diffs, `$.cases[${index}]`, 'type', 'object case', raw, '案例必须为对象');
      return;
    }
    const id = (raw as { id?: unknown }).id;
    if (typeof id !== 'string' || id.length === 0) {
      ids.push(null);
      configDiff(diffs, `$.cases[${index}].id`, 'type', 'non-empty string', id, '案例 id 必须为非空字符串');
      return;
    }
    ids.push(id);
    const list = indicesById.get(id) ?? [];
    list.push(index);
    indicesById.set(id, list);
  });

  for (const [id, indices] of indicesById) {
    if (indices.length > 1) {
      for (const index of indices.slice(1)) {
        configDiff(
          diffs,
          `$.cases[${index}].id`,
          'value',
          `唯一案例 id（首次出现在 cases[${indices[0]}]）`,
          id,
          `案例 id 重复：${id}`,
        );
        checked += 1;
      }
    }
  }
  for (const req of REQUIRED_CASES) {
    if (!indicesById.has(req.id)) {
      configDiff(
        diffs,
        '$.cases',
        'missing',
        req.id,
        undefined,
        `缺少 v${REPLAY_SPEC_VERSION} 必测案例：${req.id}`,
      );
      checked += 1;
    }
  }
  for (const [id, indices] of indicesById) {
    if (!requiredSet.has(id)) {
      for (const index of indices) {
        configDiff(
          diffs,
          `$.cases[${index}].id`,
          'unexpected',
          undefined,
          id,
          `案例 ${id} 不在 v${REPLAY_SPEC_VERSION} 必测规格中`,
        );
        checked += 1;
      }
    }
  }
  // 要求必测案例顺序与规格一致（用于阻止替换/重排后仍复用旧预期）。
  for (let index = 0; index < REQUIRED_CASES.length; index += 1) {
    const expectedId = REQUIRED_CASES[index].id;
    const actualId = ids[index] ?? undefined;
    if (actualId !== expectedId) {
      configDiff(
        diffs,
        `$.cases[${index}].id`,
        actualId === undefined ? 'missing' : 'value',
        expectedId,
        actualId,
        `案例顺序不符合 v${REPLAY_SPEC_VERSION} 规格：第 ${index + 1} 个应为 ${expectedId}`,
      );
      checked += 1;
    }
  }

  // 对每个必测案例（按首次出现的 id）核对步数、步序、操作标识与预期快照/分支顺序。
  REQUIRED_CASES.forEach((req) => {
    const indices = indicesById.get(req.id);
    if (!indices || indices.length === 0) return;
    const index = indices[0];
    const caseRaw = cases[index] as Record<string, unknown>;
    const stepsRaw = caseRaw.steps;
    const prefix = `$.cases[${index}]`;
    if (!Array.isArray(stepsRaw)) {
      configDiff(
        diffs,
        `${prefix}.steps`,
        stepsRaw === undefined ? 'missing' : 'type',
        `array(${req.stepCount})`,
        stepsRaw,
        `必测案例 ${req.id} 的 steps 必须为数组`,
      );
      checked += 1;
      return;
    }
    const steps = stepsRaw as unknown[];
    checked += 1;
    if (steps.length !== req.stepCount) {
      configDiff(
        diffs,
        `${prefix}.steps`,
        'value',
        req.stepCount,
        steps.length,
        `案例 ${req.id} 步数 ${steps.length} 不符合 v${REPLAY_SPEC_VERSION} 规格 ${req.stepCount}（禁止截断/省略/追加）`,
      );
    }
    for (let j = 0; j < steps.length; j += 1) {
      const stepRaw = steps[j];
      const stepPrefix = `${prefix}.steps[${j}]`;
      checked += 1;
      if (!stepRaw || typeof stepRaw !== 'object' || Array.isArray(stepRaw)) {
        configDiff(diffs, stepPrefix, 'type', 'object step', stepRaw, '步骤必须为对象');
        continue;
      }
      const step = stepRaw as Record<string, unknown>;
      if (j >= req.stepCount) {
        configDiff(
          diffs,
          `${stepPrefix}.operation`,
          'unexpected',
          undefined,
          operationSignature(step.operation),
          `案例 ${req.id} 多出第 ${j + 1} 步，超出 v${REPLAY_SPEC_VERSION} 规格`,
        );
        continue;
      }
      const expectedStepNumber = j + 1;
      if (step.step !== expectedStepNumber) {
        configDiff(
          diffs,
          `${stepPrefix}.step`,
          'value',
          expectedStepNumber,
          step.step,
          `案例 ${req.id} 第 ${j + 1} 步的 step 编号必须为 ${expectedStepNumber}`,
        );
      }
      const expectedSig = req.stepSignatures[j];
      const actualSig = operationSignature(step.operation);
      if (actualSig !== expectedSig) {
        configDiff(
          diffs,
          `${stepPrefix}.operation`,
          'value',
          expectedSig,
          actualSig,
          `案例 ${req.id} 第 ${j + 1} 步操作标识不符合 v${REPLAY_SPEC_VERSION} 规格`,
        );
      }
      const expectRaw = step.expect;
      if (!expectRaw || typeof expectRaw !== 'object' || Array.isArray(expectRaw)) {
        configDiff(
          diffs,
          `${stepPrefix}.expect`,
          expectRaw === undefined ? 'missing' : 'type',
          'object expect',
          expectRaw,
          '步骤缺少预期对象',
        );
        continue;
      }
      const expect = expectRaw as Record<string, unknown>;
      if (expect.snapshotId !== req.expectedSnapshots[j]) {
        configDiff(
          diffs,
          `${stepPrefix}.expect.snapshotId`,
          'value',
          req.expectedSnapshots[j],
          expect.snapshotId,
          `案例 ${req.id} 第 ${j + 1} 步预期快照不符合 v${REPLAY_SPEC_VERSION} 规格`,
        );
      }
      if (expect.branchId !== req.expectedBranchIds[j]) {
        configDiff(
          diffs,
          `${stepPrefix}.expect.branchId`,
          'value',
          req.expectedBranchIds[j],
          expect.branchId,
          `案例 ${req.id} 第 ${j + 1} 步预期分支不符合 v${REPLAY_SPEC_VERSION} 规格`,
        );
      }
    }
    for (let j = steps.length; j < req.stepCount; j += 1) {
      configDiff(
        diffs,
        `${prefix}.steps[${j}]`,
        'missing',
        { step: j + 1, operation: req.stepSignatures[j] },
        undefined,
        `案例 ${req.id} 缺少 v${REPLAY_SPEC_VERSION} 必测第 ${j + 1} 步（${req.stepSignatures[j]}）`,
      );
      checked += 1;
    }
  });
  return { diffs, checked };
}

function applyOperation(
  engine: RuleEngine,
  op: ReplayOperation,
  path: string,
): FieldDiff[] {
  const fail = (message: string, actual: unknown): FieldDiff[] => [
    {
      path: `${path}.operation`,
      kind: 'value',
      expected: 'ok',
      actual,
      message,
    },
  ];
  switch (op.op) {
    case 'ring':
    case 'silentOpen': {
      const outcome = engine.submit({
        kind: op.op,
        rules: op.rules,
        activateGray: op.activateGray,
        grantUnlocks: op.grantUnlocks,
      });
      if (!outcome.ok) {
        const detail =
          outcome.phase === 'validation'
            ? { phase: outcome.phase, errors: outcome.errors }
            : { phase: outcome.phase, abort: outcome.abort };
        return fail(`${op.op} 重放未成功`, detail);
      }
      return [];
    }
    case 'focus': {
      const outcome = engine.submit({ kind: 'focus', targetId: op.targetId });
      if (!outcome.ok) return fail('focus 重放未成功', { phase: outcome.phase });
      return [];
    }
    case 'manualLeave': {
      const outcome = engine.submit({
        kind: 'manualLeave',
        guestId: op.guestId,
        seatId: op.seatId,
      });
      if (!outcome.ok) return fail('manualLeave 重放未成功', { phase: outcome.phase });
      return [];
    }
    case 'retainEvidence': {
      const outcome = engine.retainEvidence({
        ...op.evidence,
        ...(op.evidence.conflictType ? { conflictType: op.evidence.conflictType } : {}),
      });
      if (!outcome.ok) return fail('retainEvidence 重放未成功', outcome);
      return [];
    }
    case 'clearEvidence': {
      engine.clearEvidence();
      return [];
    }
    case 'backtrack': {
      const outcome = engine.backtrack(op.toSnapshot);
      if (!outcome.ok) return fail(`backtrack 到 ${op.toSnapshot} 重放未成功`, outcome);
      return [];
    }
    default: {
      const unknownOp = op as { op?: unknown };
      return fail('未知操作类型', unknownOp.op);
    }
  }
}

export function verifyFixtureObject(raw: unknown): VerifyResult {
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) {
    return schemaError('$', 'object fixture', typeof raw, '夹具 JSON 顶层必须是对象');
  }
  const fixture = raw as Partial<ReplayFixture>;
  if (fixture.schema !== FIXTURE_SCHEMA) {
    return schemaError('$.schema', FIXTURE_SCHEMA, fixture.schema, '夹具 schema 不匹配');
  }
  if (fixture.schemaVersion !== FIXTURE_SCHEMA_VERSION) {
    return schemaError(
      '$.schemaVersion',
      FIXTURE_SCHEMA_VERSION,
      fixture.schemaVersion,
      `夹具版本不受支持（当前校验器只接受 v${FIXTURE_SCHEMA_VERSION}）`,
    );
  }
  if (!fixture.engineConfig || !fixture.initialWorld || !fixture.initialState) {
    return schemaError('$', '含 engineConfig/initialWorld/initialState 的夹具', '字段缺失', '夹具结构不完整');
  }

  const results: VerifyResult = { ok: true, diffs: [], checked: 0, cases: [], steps: 0 };
  // 0) 先按独立版本化规格核对关键配置与必测案例结构；不信任被测 JSON 自报的容差/配置。
  const configValidation = validateConfig(fixture);
  const caseValidation = validateCasesSpec(fixture);
  results.diffs.push(...configValidation.diffs, ...caseValidation.diffs);
  results.checked += configValidation.checked + caseValidation.checked;
  const toleranceFor = (path: string) => cupPoseToleranceFor(configValidation.tolerances, path);
  const addCompare = (expected: unknown, actual: unknown, path: string) => {
    const res = compareValues(expected, actual, { path, toleranceFor });
    results.diffs.push(...res.diffs);
    results.checked += res.checked;
  };

  const makeEngine = () =>
    new RuleEngine({
      version: fixture.engineConfig!.version,
      seed: fixture.engineConfig!.seed,
      limits: fixture.engineConfig!.limits,
      grayRules: fixture.engineConfig!.grayRules,
      rootWorld: fixture.initialWorld as unknown as WorldState,
    });

  let rootEngine: RuleEngine;
  try {
    rootEngine = makeEngine();
  } catch (error) {
    configDiff(
      results.diffs,
      '$.initialWorld',
      'value',
      '可由真实引擎重建的 S0 世界',
      String(error),
      '无法从夹具配置/initialWorld 重建引擎',
    );
    results.checked += 1;
    results.ok = false;
    return results;
  }

  // 1) 从夹具完整初态重建 S0，并字段级比对 initialWorld 与 initialState。
  addCompare(fixture.initialWorld, rootEngine.getCurrent().world, '$.initialWorld');
  addCompare(fixture.initialState, projectState(rootEngine), '$.initialState');

  // 2) 每个案例独立从 S0 重放，逐步比对完整预期投影；异常夹具也不得让校验器崩掉。
  if (Array.isArray(fixture.cases)) {
    fixture.cases.forEach((caseDef, caseIndex) => {
      if (!caseDef || typeof caseDef !== 'object' || Array.isArray(caseDef)) return;
      const casePrefix = `$.cases[${caseIndex}]`;
      let engine: RuleEngine;
      try {
        engine = makeEngine();
      } catch (error) {
        configDiff(
          results.diffs,
          casePrefix,
          'value',
          '可重放案例',
          String(error),
          '无法为该案例重建干净引擎',
        );
        results.checked += 1;
        return;
      }
      let caseOk = true;
      let lastSnapshotId: string | null = null;
      let lastCompletion: number | null = null;
      const steps = Array.isArray(caseDef.steps) ? caseDef.steps : [];
      steps.forEach((stepDef, stepIndex) => {
        const stepPrefix = `${casePrefix}.steps[${stepIndex}]`;
        if (!stepDef || typeof stepDef !== 'object' || Array.isArray(stepDef)) {
          caseOk = false;
          return;
        }
        try {
          const opDiffs = applyOperation(engine, stepDef.operation, stepPrefix);
          if (opDiffs.length > 0) {
            results.diffs.push(...opDiffs);
            results.checked += opDiffs.length;
            caseOk = false;
            lastSnapshotId = engine.currentId;
            lastCompletion = engine.getCurrent().goal.completion;
            return;
          }
          const actual = projectState(engine);
          const before = results.diffs.length;
          addCompare(stepDef.expect, actual, `${stepPrefix}.expect`);
          if (results.diffs.length > before) caseOk = false;
          lastSnapshotId = actual.snapshotId;
          lastCompletion = actual.goal.completion;
        } catch (error) {
          const diffs: FieldDiff[] = [{
            path: stepPrefix,
            kind: 'value',
            expected: '可重放步骤',
            actual: String(error),
            message: '重放过程中抛出异常',
          }];
          results.diffs.push(...diffs);
          results.checked += 1;
          caseOk = false;
          lastSnapshotId = engine.currentId;
          lastCompletion = engine.getCurrent().goal.completion;
        }
      });
      results.steps += steps.length;
      results.cases.push({
        id: typeof caseDef.id === 'string' ? caseDef.id : `#${caseIndex}`,
        steps: steps.length,
        ok: caseOk,
        lastSnapshotId,
        lastCompletion,
      });
    });
  }

  results.ok = results.diffs.length === 0;
  return results;
}

export function verifyFixtureText(text: string): VerifyResult {
  let parsed: unknown;
  try {
    parsed = JSON.parse(text);
  } catch (error) {
    return schemaError('$', '合法 JSON', String(error), '夹具文件不是合法 JSON');
  }
  return verifyFixtureObject(parsed);
}

function printValue(value: unknown): string {
  if (value === undefined) return '<missing>';
  const text = JSON.stringify(value);
  if (text === undefined) return String(value);
  return text.length > 200 ? `${text.slice(0, 197)}...` : text;
}

function parseFileArg(argv: string[]): string | null {
  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (arg === '--file') return argv[i + 1] ?? null;
    if (arg.startsWith('--file=')) return arg.slice('--file='.length);
  }
  return null;
}

function main(): void {
  const fileArg = parseFileArg(process.argv.slice(2));
  const fixturePath = fileArg
    ? resolve(process.cwd(), fileArg)
    : resolve(dirname(fileURLToPath(import.meta.url)), '..', FIXTURE_RELATIVE_PATH);
  let text: string;
  try {
    text = readFileSync(fixturePath, 'utf8');
  } catch (error) {
    console.error(`无法读取夹具: ${fixturePath}\n${String(error)}`);
    process.exitCode = 1;
    return;
  }
  const result = verifyFixtureText(text);
  console.log(`夹具: ${fixturePath}`);
  if (result.ok) {
    for (const summary of result.cases) {
      console.log(
        `PASS 案例 ${summary.id} · ${summary.steps} 步 · 末快照 ${summary.lastSnapshotId} ${summary.lastCompletion}/6`,
      );
    }
    console.log(
      `通过: 初态 1 项 + 案例 ${result.cases.length} 个 / 操作 ${result.steps} 步，字段级比对 ${result.checked} 项，0 差异。`,
    );
    return;
  }
  console.log(`校验失败: 共 ${result.diffs.length} 处字段差异（不写入/不覆盖夹具）`);
  const limit = 100;
  for (const diff of result.diffs.slice(0, limit)) {
    console.log(`DIFF ${diff.path} [${diff.kind}] ${diff.message}`);
    console.log(`  expected: ${printValue(diff.expected)}`);
    console.log(`  actual:   ${printValue(diff.actual)}`);
  }
  if (result.diffs.length > limit) {
    console.log(`... 其余 ${result.diffs.length - limit} 处差异省略`);
  }
  process.exitCode = 1;
}

const isMain = process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href;
if (isMain) main();

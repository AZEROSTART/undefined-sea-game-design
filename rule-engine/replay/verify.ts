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
  if (!fixture.engineConfig || !fixture.initialWorld || !fixture.initialState || !Array.isArray(fixture.cases)) {
    return schemaError('$', '含 engineConfig/initialWorld/initialState/cases 的夹具', '字段缺失', '夹具结构不完整');
  }
  if (!fixture.tolerances) {
    return schemaError('$.tolerances', 'object', fixture.tolerances, '缺少浮点容差声明');
  }

  const results: VerifyResult = { ok: true, diffs: [], checked: 0, cases: [], steps: 0 };
  const toleranceFor = (path: string) => cupPoseToleranceFor(fixture.tolerances!, path);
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

  // 1) 从夹具完整初态重建 S0，并字段级比对 initialWorld 与 initialState。
  const rootEngine = makeEngine();
  addCompare(fixture.initialWorld, rootEngine.getCurrent().world, '$.initialWorld');
  addCompare(fixture.initialState, projectState(rootEngine), '$.initialState');

  // 2) 每个案例独立从 S0 重放，逐步比对完整预期投影。
  fixture.cases.forEach((caseDef, caseIndex) => {
    const casePrefix = `$.cases[${caseIndex}]`;
    const engine = makeEngine();
    let caseOk = true;
    let lastSnapshotId: string | null = null;
    let lastCompletion: number | null = null;
    const steps = Array.isArray(caseDef.steps) ? caseDef.steps : [];
    steps.forEach((stepDef, stepIndex) => {
      const stepPrefix = `${casePrefix}.steps[${stepIndex}]`;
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
    });
    results.steps += steps.length;
    results.cases.push({
      id: caseDef.id,
      steps: steps.length,
      ok: caseOk,
      lastSnapshotId,
      lastCompletion,
    });
  });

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

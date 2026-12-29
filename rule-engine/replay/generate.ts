/**
 * 显式生成跨引擎可重放夹具：只由 `npm run replay:generate`（或 node replay/generate.ts --out <file>）调用。
 * 正常测试从不导入/执行本文件覆盖预期；测试只会生成到临时目录并与已提交夹具做字节比对。
 */
import { createHash } from 'node:crypto';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import {
  EVENT_PRIORITY,
  GRAY_RULES,
  RuleEngine,
  VOCABULARY,
  cloneJson,
} from '../src/index.ts';
import { replayCaseDefinitions } from './cases.ts';
import { POSE_CONSTANTS, projectState } from './projection.ts';
import {
  FIXTURE_RELATIVE_PATH,
  FIXTURE_SCHEMA,
  FIXTURE_SCHEMA_VERSION,
  type ExpectedState,
  type FixtureCase,
  type FixtureStep,
  type ReplayFixture,
  type ReplayOperation,
} from './schema.ts';

interface EngineLike {
  submit: RuleEngine['submit'];
  retainEvidence: RuleEngine['retainEvidence'];
  clearEvidence: RuleEngine['clearEvidence'];
  backtrack: RuleEngine['backtrack'];
}

function applyOperation(engine: EngineLike, op: ReplayOperation, context: string): void {
  switch (op.op) {
    case 'ring':
    case 'silentOpen': {
      const outcome = engine.submit({
        kind: op.op,
        rules: cloneJson(op.rules),
        activateGray: [...op.activateGray],
        grantUnlocks: [...op.grantUnlocks],
      });
      if (!outcome.ok) {
        throw new Error(`${context} 提交失败: ${outcome.phase}`);
      }
      return;
    }
    case 'focus': {
      const outcome = engine.submit({ kind: 'focus', targetId: op.targetId });
      if (!outcome.ok) throw new Error(`${context} 注视提交失败`);
      return;
    }
    case 'manualLeave': {
      const outcome = engine.submit({ kind: 'manualLeave', guestId: op.guestId, seatId: op.seatId });
      if (!outcome.ok) throw new Error(`${context} 手动离席提交失败`);
      return;
    }
    case 'retainEvidence': {
      const outcome = engine.retainEvidence(cloneJson(op.evidence));
      if (!outcome.ok) throw new Error(`${context} 保留证据失败: ${outcome.code} ${outcome.message}`);
      return;
    }
    case 'clearEvidence': {
      engine.clearEvidence();
      return;
    }
    case 'backtrack': {
      const outcome = engine.backtrack(op.toSnapshot);
      if (!outcome.ok) throw new Error(`${context} 回溯失败: ${outcome.error}`);
      return;
    }
  }
}

export function buildReplayFixture(): ReplayFixture {
  const rootEngine = new RuleEngine();
  const rootSnapshot = rootEngine.getCurrent();
  const initialState: ExpectedState = projectState(rootEngine);

  const cases: FixtureCase[] = replayCaseDefinitions().map((def) => {
    const engine = new RuleEngine({
      version: rootSnapshot.version,
      seed: rootSnapshot.seed,
      limits: rootEngine.limits,
    });
    const steps: FixtureStep[] = def.operations.map((operation, index) => {
      const context = `${def.id} step ${index + 1} (${operation.op})`;
      applyOperation(engine, operation, context);
      return {
        step: index + 1,
        operation: cloneJson(operation),
        expect: projectState(engine),
      };
    });
    return {
      id: def.id,
      title: def.title,
      description: def.description,
      covers: [...def.covers],
      steps,
    };
  });

  return {
    schema: FIXTURE_SCHEMA,
    schemaVersion: FIXTURE_SCHEMA_VERSION,
    title: '《谜向》第一关确定性规则引擎跨引擎可重放测试夹具',
    generator: {
      command: 'npm run replay:generate',
      source: 'rule-engine/replay/generate.ts',
      note: '仅显式生成命令会写入此文件；正常测试与校验命令只读，不会覆盖预期。',
    },
    engineConfig: {
      version: rootSnapshot.version,
      seed: rootSnapshot.seed,
      limits: cloneJson(rootEngine.limits),
      grayRules: cloneJson(GRAY_RULES),
      vocabulary: cloneJson(VOCABULARY) as unknown as Record<string, readonly string[]>,
      eventPriority: cloneJson(EVENT_PRIORITY),
    },
    tolerances: {
      cupPosePosition: 1e-6,
      cupPoseQuaternion: 1e-6,
      note: '仅 cupPoses.*.basePosition/baseQuaternion 分量使用绝对浮点容差；其余字段（计数、席位、事件顺序、哈希、枚举、布尔）精确比对。',
    },
    poseConstants: POSE_CONSTANTS,
    initialWorld: cloneJson(rootSnapshot.world) as unknown as Record<string, unknown>,
    initialState,
    cases,
  };
}

export function serializeReplayFixture(fixture: ReplayFixture): string {
  return `${JSON.stringify(fixture, null, 2)}\n`;
}

function parseOutArg(argv: string[]): string | null {
  for (let i = 0; i < argv.length; i += 1) {
    const arg = argv[i];
    if (arg === '--out') return argv[i + 1] ?? null;
    if (arg.startsWith('--out=')) return arg.slice('--out='.length);
  }
  return null;
}

function main(): void {
  const outArg = parseOutArg(process.argv.slice(2));
  if (!outArg) {
    console.error(
      '用法: node replay/generate.ts --out <path>\n' +
        `推荐: npm run replay:generate（写入 ${FIXTURE_RELATIVE_PATH}）`,
    );
    process.exitCode = 2;
    return;
  }
  const outPath = resolve(process.cwd(), outArg);
  const fixture = buildReplayFixture();
  const text = serializeReplayFixture(fixture);
  mkdirSync(dirname(outPath), { recursive: true });
  writeFileSync(outPath, text, 'utf8');
  const sha = createHash('sha256').update(text, 'utf8').digest('hex');
  const steps = fixture.cases.reduce((sum, c) => sum + c.steps.length, 0);
  console.log(`已生成跨引擎重放夹具: ${outPath}`);
  console.log(`schema=${fixture.schema} v${fixture.schemaVersion} 初态 1 + 案例 ${fixture.cases.length} / 操作 ${steps} 步`);
  console.log(`bytes=${Buffer.byteLength(text, 'utf8')} sha256=${sha}`);
}

const isMain = process.argv[1] && import.meta.url === pathToFileURL(resolve(process.argv[1])).href;
if (isMain) main();

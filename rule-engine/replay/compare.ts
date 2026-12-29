/**
 * 字段级深度比对器：按 JSON 路径报告差异，而不是只比较整包哈希。
 * - 字符串/布尔/null/整数/对象键集合/数组顺序全部精确比较；
 * - 仅杯位姿的 basePosition/baseQuaternion 分量允许夹具声明的绝对浮点容差；
 * - 返回路径如 `$.cases[1].steps[0].expect.goal.completion`，便于篡改定位与 C# 移植对齐。
 */
export interface FieldDiff {
  path: string;
  kind: 'type' | 'value' | 'missing' | 'unexpected' | 'array-length';
  expected: unknown;
  actual: unknown;
  message: string;
}

export interface CompareResult {
  diffs: FieldDiff[];
  checked: number;
}

export interface CompareOptions {
  path?: string;
  toleranceFor?: (path: string) => number;
}

export type CupPoseTolerances = {
  cupPosePosition: number;
  cupPoseQuaternion: number;
};

/** 只有 cupPoses.cup.XX.basePosition[N] / baseQuaternion[N] 使用浮点容差，其余数值精确比对。 */
export function cupPoseToleranceFor(
  tolerances: CupPoseTolerances,
  path: string,
): number {
  const match = /(?:^|\.)cupPoses\.cup\.\d+\.(basePosition|baseQuaternion)\[\d+\]$/.exec(path);
  if (!match) return 0;
  return match[1] === 'basePosition'
    ? tolerances.cupPosePosition
    : tolerances.cupPoseQuaternion;
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function typeName(value: unknown): string {
  if (value === null) return 'null';
  if (Array.isArray(value)) return 'array';
  return typeof value;
}

function describe(value: unknown): string {
  if (value === undefined) return '<missing>';
  let text: string;
  try {
    text = JSON.stringify(value);
  } catch {
    text = String(value);
  }
  if (text === undefined) text = String(value);
  return text.length > 240 ? `${text.slice(0, 237)}...` : text;
}

function pushDiff(
  diffs: FieldDiff[],
  diff: Omit<FieldDiff, 'message'>,
): void {
  const message =
    diff.kind === 'missing'
      ? 'expected 字段存在但 actual 缺失'
      : diff.kind === 'unexpected'
        ? 'actual 多出 expected 中不存在的字段'
        : diff.kind === 'array-length'
          ? `数组长度不一致：expected=${(diff.expected as unknown[]).length} actual=${(diff.actual as unknown[]).length}`
          : diff.kind === 'type'
            ? `类型不一致：expected=${typeName(diff.expected)} actual=${typeName(diff.actual)}`
            : `值不一致：expected=${describe(diff.expected)} actual=${describe(diff.actual)}`;
  diffs.push({ ...diff, message });
}

function compareInner(
  expected: unknown,
  actual: unknown,
  path: string,
  options: CompareOptions,
  result: CompareResult,
): void {
  if (Array.isArray(expected)) {
    if (!Array.isArray(actual)) {
      pushDiff(result.diffs, { path, kind: 'type', expected: typeName(expected), actual: typeName(actual) });
      result.checked += 1;
      return;
    }
    if (expected.length !== actual.length) {
      pushDiff(result.diffs, { path, kind: 'array-length', expected, actual });
    }
    const common = Math.min(expected.length, actual.length);
    for (let i = 0; i < common; i += 1) {
      compareInner(expected[i], actual[i], `${path}[${i}]`, options, result);
    }
    for (let i = common; i < expected.length; i += 1) {
      pushDiff(result.diffs, {
        path: `${path}[${i}]`,
        kind: 'missing',
        expected: expected[i],
        actual: undefined,
      });
      result.checked += 1;
    }
    for (let i = common; i < actual.length; i += 1) {
      pushDiff(result.diffs, {
        path: `${path}[${i}]`,
        kind: 'unexpected',
        expected: undefined,
        actual: actual[i],
      });
      result.checked += 1;
    }
    return;
  }

  if (isPlainObject(expected)) {
    if (!isPlainObject(actual)) {
      pushDiff(result.diffs, { path, kind: 'type', expected: typeName(expected), actual: typeName(actual) });
      result.checked += 1;
      return;
    }
    const keys = Array.from(new Set([...Object.keys(expected), ...Object.keys(actual)])).sort();
    for (const key of keys) {
      const childPath = `${path}.${key}`;
      if (!(key in expected)) {
        pushDiff(result.diffs, {
          path: childPath,
          kind: 'unexpected',
          expected: undefined,
          actual: actual[key],
        });
        result.checked += 1;
      } else if (!(key in actual)) {
        pushDiff(result.diffs, {
          path: childPath,
          kind: 'missing',
          expected: expected[key],
          actual: undefined,
        });
        result.checked += 1;
      } else {
        compareInner(expected[key], actual[key], childPath, options, result);
      }
    }
    return;
  }

  result.checked += 1;
  if (typeof expected === 'number' && typeof actual === 'number') {
    const tolerance = options.toleranceFor ? options.toleranceFor(path) : 0;
    if (Number.isFinite(tolerance) && tolerance > 0) {
      if (Math.abs(expected - actual) > tolerance) {
        pushDiff(result.diffs, { path, kind: 'value', expected, actual });
        result.diffs[result.diffs.length - 1].message += `（超出容差 ${tolerance}，差值 ${Math.abs(expected - actual)}）`;
      }
      return;
    }
    if (expected !== actual) {
      pushDiff(result.diffs, { path, kind: 'value', expected, actual });
    }
    return;
  }

  if (expected !== actual) {
    pushDiff(result.diffs, {
      path,
      kind: typeof expected === typeof actual ? 'value' : 'type',
      expected,
      actual,
    });
  }
}

export function compareValues(
  expected: unknown,
  actual: unknown,
  options: CompareOptions = {},
): CompareResult {
  const result: CompareResult = { diffs: [], checked: 0 };
  compareInner(expected, actual, options.path ?? '$', options, result);
  return result;
}

import {
  ACTION_KINDS,
  CONDITION_KINDS,
  EVENT_KINDS,
  IDENTITY_TOKENS,
  RELATION_KINDS,
  isActionKind,
  isEventKind,
  isIdentityToken,
  isObjectType,
  isRelationKind,
  isTextToken,
} from './vocabulary.ts';
import type {
  ActionDef,
  BindingFilter,
  CompareOp,
  Condition,
  EntityExpr,
  EventTrigger,
  PropertyName,
  RuleDef,
  SubjectSelector,
  ValidationIssue,
  WorldState,
} from './types.ts';
import { ROOT_IDS } from './world.ts';

/* ----------------------- 表达式/规则构造助手 ----------------------- */

export const self: EntityExpr = { kind: 'self' };
export const operatorRef: EntityExpr = { kind: 'const', id: ROOT_IDS.operator };
export const inputSourceRef: EntityExpr = { kind: 'const', id: ROOT_IDS.inputSource };
export const bellRef: EntityExpr = { kind: 'const', id: ROOT_IDS.bell };

export function bindVar(name: string, targetType?: import('./vocabulary.ts').ObjectType, filters?: BindingFilter[]): EntityExpr {
  return { kind: 'binding', name, ...(targetType ? { targetType } : {}), ...(filters ? { filters } : {}) };
}
export function constRef(id: string): EntityExpr {
  return { kind: 'const', id };
}
export function corresponding(of: EntityExpr, targetType: import('./vocabulary.ts').ObjectType): EntityExpr {
  return { kind: 'corresponding', of, targetType };
}
export function seatOf(of: EntityExpr): EntityExpr {
  return { kind: 'seatOf', of };
}
export function occupantOf(of: EntityExpr): EntityExpr {
  return { kind: 'occupantOf', of };
}
export function ownerOf(of: EntityExpr): EntityExpr {
  return { kind: 'ownerOf', of };
}
export function ownedBy(of: EntityExpr): EntityExpr {
  return { kind: 'ownedBy', of };
}
export function followTarget(of: EntityExpr): EntityExpr {
  return { kind: 'followTarget', of };
}
export function reflectTarget(of: EntityExpr): EntityExpr {
  return { kind: 'reflectTarget', of };
}
export function nearestGuests(of: EntityExpr): EntityExpr {
  return { kind: 'nearestGuests', of };
}
/** 与 world.ts 的查询函数 nearestGuests 同名；barrel 中以本别名导出表达式构造器。 */
export const nearestGuestsExpr = nearestGuests;
export function ofType(type: import('./vocabulary.ts').ObjectType): EntityExpr {
  return { kind: 'ofType', type };
}

export function propertyCond(
  target: EntityExpr,
  property: PropertyName,
  op: CompareOp,
  value: string | number | boolean,
): Condition {
  return { kind: 'Property', target, property, op, value };
}
export function existenceCond(target: EntityExpr, exists: boolean): Condition {
  return { kind: 'Existence', target, exists };
}
export function relationCond(relation: import('./vocabulary.ts').RelationKind, left: EntityExpr, right: EntityExpr): Condition {
  return { kind: 'Relation', relation, left, right };
}
export function countCond(set: EntityExpr, op: CompareOp, value: number): Condition {
  return { kind: 'Count', set, op, value };
}
export function streakCond(
  event: import('./vocabulary.ts').EventKind,
  mode: 'consecutive' | 'cumulative',
  op: CompareOp,
  value: number,
): Condition {
  return { kind: 'Streak', event, mode, op, value };
}

export function action(kind: import('./vocabulary.ts').ActionKind, rest: Partial<ActionDef> = {}): ActionDef {
  return { kind, polarity: 'add', ...rest };
}

export function playerRule(
  id: string,
  label: string,
  subject: SubjectSelector,
  act: ActionDef,
  opts: { trigger?: EventTrigger; conditions?: Condition[]; exception?: Condition | null } = {},
): RuleDef {
  return {
    id,
    ownerKind: 'player',
    label,
    subject,
    conditions: opts.conditions ?? [],
    ...(opts.trigger ? { trigger: opts.trigger } : {}),
    ...(opts.exception ? { exception: opts.exception } : {}),
    action: act,
  };
}

export function grayRule(
  id: string,
  label: string,
  subject: SubjectSelector,
  act: ActionDef,
  opts: { trigger?: EventTrigger; conditions?: Condition[]; exception?: Condition | null; autoActivateOnProof?: boolean } = {},
): RuleDef {
  return {
    id,
    ownerKind: 'gray',
    label,
    subject,
    conditions: opts.conditions ?? [],
    ...(opts.trigger ? { trigger: opts.trigger } : {}),
    ...(opts.exception ? { exception: opts.exception } : {}),
    ...(opts.autoActivateOnProof ? { autoActivateOnProof: true } : {}),
    action: act,
  };
}

/* ------------------------------ 灰色规则 ------------------------------ */

export const GRAY_RULES: Record<string, RuleDef> = {
  'gray.G': grayRule(
    'gray.G',
    '每当回合开始且已证明的主人不是不存在者，该主人成为宾客。',
    { kind: 'provenMaster' },
    action('Become', { identity: 'Guest', polarity: 'add' }),
    {
      trigger: { event: 'RoundStarted' },
      conditions: [propertyCond(self, 'identity', 'notContains', 'Nonexistent')],
      autoActivateOnProof: true,
    },
  ),
  'gray.L': grayRule(
    'gray.L',
    '已入席的不存在者离开所在席。',
    { kind: 'type', identity: 'Nonexistent', seated: 'seated' },
    action('SeatAt', { polarity: 'remove', target: seatOf(self), signLegalLeave: true }),
  ),
  'gray.N': grayRule(
    'gray.N',
    '每当合法离席，该宾客成为不存在者。',
    { kind: 'eventSubject' },
    action('Become', { identity: 'Nonexistent', polarity: 'add' }),
    { trigger: { event: 'Leave', legal: true } },
  ),
};

/* ------------------------------ 规则校验 ------------------------------ */

export interface ValidationContext {
  world: WorldState;
  unlocks: string[];
  /** 校验玩家草稿时使用；灰色规则库自检时设为 false。 */
  requirePlayerOwner?: boolean;
  maxConditions?: number;
}

const PROPERTY_NAMES: PropertyName[] = [
  'identity',
  'roundRingCount',
  'totalRingCount',
  'raised',
  'exists',
  'retainedEvidenceType',
  'isRetainedCupOwner',
  'ownerless',
];

const COMPARE_OPS: CompareOp[] = ['=', '≠', '>', '≥', '<', '≤', 'contains', 'notContains'];

const EXPR_KINDS = [
  'self',
  'binding',
  'event',
  'const',
  'ofType',
  'corresponding',
  'ownerOf',
  'ownedBy',
  'seatOf',
  'occupantOf',
  'followTarget',
  'reflectTarget',
  'focusTarget',
  'nearestGuests',
];

function isRecord(value: unknown): value is Record<string, unknown> {
  return !!value && typeof value === 'object' && !Array.isArray(value);
}

function validateBindingFilters(filters: unknown, issues: ValidationIssue[], path: string): void {
  if (filters === undefined) return;
  if (!Array.isArray(filters)) {
    issues.push({ code: 'INVALID_FILTER', message: '绑定过滤必须是数组', path });
    return;
  }
  for (const f of filters) {
    if (!isRecord(f) || typeof f.kind !== 'string') {
      issues.push({ code: 'INVALID_FILTER', message: '无法识别的绑定过滤', path });
      continue;
    }
    if (f.kind === 'HasIdentity' || f.kind === 'NotIdentity') {
      if (!isIdentityToken(f.identity)) {
        issues.push({ code: 'INVALID_VOCABULARY', message: `未知身份令牌：${String(f.identity)}`, path });
      }
    } else if (!['EmptySeat', 'Seated', 'Unseated'].includes(f.kind)) {
      issues.push({ code: 'INVALID_FILTER', message: `未知绑定过滤：${f.kind}`, path });
    }
  }
}

function validateExpr(expr: unknown, world: WorldState, issues: ValidationIssue[], path: string): void {
  if (!isRecord(expr) || typeof expr.kind !== 'string' || !EXPR_KINDS.includes(expr.kind)) {
    issues.push({ code: 'INVALID_VOCABULARY', message: '无法识别的对象引用表达式', path });
    return;
  }
  if (expr.kind === 'binding') {
    if (typeof expr.name !== 'string' || !expr.name) {
      issues.push({ code: 'INVALID_RULE', message: '绑定变量缺少名字', path });
    }
    if (expr.targetType !== undefined && !isObjectType(expr.targetType)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知对象类型：${String(expr.targetType)}`, path });
    }
    validateBindingFilters(expr.filters, issues, path);
    return;
  }
  if (expr.kind === 'const') {
    if (typeof expr.id !== 'string' || !world.objects[expr.id]) {
      issues.push({ code: 'UNKNOWN_OBJECT', message: `目标必须是存在对象：${String(expr.id)}`, path });
    }
    return;
  }
  if (expr.kind === 'ofType') {
    if (!isObjectType(expr.type)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知对象类型：${String(expr.type)}`, path });
    }
    return;
  }
  if (expr.kind === 'event') {
    const fields = ['subjectId', 'targetId', 'observerId', 'seatId', 'cupId', 'guestId'];
    if (!fields.includes(String(expr.field))) {
      issues.push({ code: 'INVALID_RULE', message: `未知事件字段：${String(expr.field)}`, path });
    }
    return;
  }
  if (expr.kind === 'corresponding') {
    if (!isObjectType(expr.targetType)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知对象类型：${String(expr.targetType)}`, path });
    }
    validateExpr(expr.of, world, issues, `${path}.of`);
    return;
  }
  if (['ownerOf', 'ownedBy', 'seatOf', 'occupantOf', 'followTarget', 'reflectTarget', 'focusTarget', 'nearestGuests'].includes(expr.kind)) {
    validateExpr(expr.of, world, issues, `${path}.of`);
  }
}

function validateCondition(
  cond: unknown,
  world: WorldState,
  issues: ValidationIssue[],
  path: string,
  isException = false,
): void {
  if (!isRecord(cond)) {
    issues.push({ code: 'INVALID_RULE', message: '条件必须是对象', path });
    return;
  }
  if (isException && ('exception' in cond || 'exceptions' in cond)) {
    issues.push({ code: 'NESTED_EXCEPTION', message: '首关只支持一层例外，例外中不能嵌套例外', path });
    return;
  }
  const kind = cond.kind;
  if (typeof kind !== 'string') {
    issues.push({ code: 'INVALID_RULE', message: '条件缺少 kind', path });
    return;
  }
  if (!(CONDITION_KINDS as readonly string[]).includes(kind)) {
    issues.push({
      code: kind === 'Or' || kind === 'And' || kind === 'Group' ? 'UNSUPPORTED_LOGIC' : 'INVALID_VOCABULARY',
      message: `首关不支持该条件类型：${kind}`,
      path,
    });
    return;
  }
  if (kind === 'Event') {
    issues.push({ code: 'EVENT_MUST_BE_TRIGGER', message: '事件条件应作为规则触发器，而不是并列条件', path });
    return;
  }
  if (kind === 'Existence') {
    validateExpr(cond.target, world, issues, `${path}.target`);
    if (typeof cond.exists !== 'boolean') {
      issues.push({ code: 'INVALID_RULE', message: '存在条件缺少布尔 exists', path });
    }
    return;
  }
  if (kind === 'Property') {
    validateExpr(cond.target, world, issues, `${path}.target`);
    if (!PROPERTY_NAMES.includes(cond.property as PropertyName)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知属性：${String(cond.property)}`, path });
    }
    if (!COMPARE_OPS.includes(cond.op as CompareOp)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知比较运算符：${String(cond.op)}`, path });
    }
    if (cond.property === 'identity') {
      // 身份是集合：拥有/不拥有用单个身份令牌；集合 =/≠ 用身份令牌数组（旧草稿字符串按单元素集合兼容）。
      const op = cond.op;
      if (!['contains', 'notContains', '=', '≠'].includes(String(op))) {
        issues.push({ code: 'INVALID_VALUE', message: '身份属性只支持 拥有(contains)/不拥有(notContains)/集合 =(=)/≠', path });
      } else if (op === 'contains' || op === 'notContains') {
        if (!isIdentityToken(cond.value)) {
          issues.push({ code: 'INVALID_VALUE', message: '身份“拥有/不拥有”比较值必须是单个受控身份令牌', path });
        }
      } else if (Array.isArray(cond.value)) {
        if (cond.value.some((v) => !isIdentityToken(v))) {
          issues.push({ code: 'INVALID_VOCABULARY', message: '身份集合中的每一项必须是受控身份令牌', path });
        }
      } else if (!isIdentityToken(cond.value)) {
        issues.push({ code: 'INVALID_VALUE', message: '身份集合 =/≠ 的值必须是身份令牌或身份令牌数组（旧草稿单令牌按单元素集合兼容）', path });
      }
    } else if (typeof cond.value !== 'string' && typeof cond.value !== 'number' && typeof cond.value !== 'boolean') {
      issues.push({ code: 'INVALID_VALUE', message: '属性比较值必须是受控标量', path });
    }
    return;
  }
  if (kind === 'Count') {
    validateExpr(cond.set, world, issues, `${path}.set`);
    if (!COMPARE_OPS.includes(cond.op as CompareOp)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知比较运算符：${String(cond.op)}`, path });
    }
    if (typeof cond.value !== 'number' || !Number.isInteger(cond.value) || cond.value < 0) {
      issues.push({ code: 'INVALID_VALUE', message: '数量比较值必须是非负整数', path });
    }
    return;
  }
  if (kind === 'Relation') {
    if (!isRelationKind(cond.relation)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知关系：${String(cond.relation)}`, path });
    }
    validateExpr(cond.left, world, issues, `${path}.left`);
    validateExpr(cond.right, world, issues, `${path}.right`);
    return;
  }
  if (kind === 'Streak') {
    if (!isEventKind(cond.event)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知事件：${String(cond.event)}`, path });
    }
    if (cond.mode !== 'consecutive' && cond.mode !== 'cumulative') {
      issues.push({ code: 'INVALID_VALUE', message: '连续/累计模式非法', path });
    }
    if (!COMPARE_OPS.includes(cond.op as CompareOp)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知比较运算符：${String(cond.op)}`, path });
    }
    if (typeof cond.value !== 'number' || !Number.isInteger(cond.value) || cond.value < 0) {
      issues.push({ code: 'INVALID_VALUE', message: '连续/累计比较值必须是非负整数', path });
    }
  }
}

function validateTargetExpr(
  target: unknown,
  actionKind: string,
  world: WorldState,
  issues: ValidationIssue[],
  path: string,
  allowToken: boolean,
): void {
  if (isRecord(target) && target.kind === 'token') {
    if (!allowToken) {
      issues.push({ code: 'INVALID_ACTION_TARGET_TYPE', message: `“${actionKind}”的目标必须是对象引用`, path });
    } else if (!isTextToken(target.value)) {
      issues.push({ code: 'INVALID_VOCABULARY', message: `未知文字令牌：${String(target.value)}`, path });
    }
    return;
  }
  validateExpr(target, world, issues, path);
  if (isRecord(target)) {
    const isProtectedExpr =
      (target.kind === 'const' && target.id === ROOT_IDS.banquet) ||
      (target.kind === 'ofType' && target.type === 'Banquet') ||
      (target.kind === 'corresponding' && target.targetType === 'Banquet');
    if (isProtectedExpr) {
      issues.push({ code: 'TARGET_PROTECTED', message: '宴会/目标判定器受保护，不能被普通动作直接改写', path });
    }
  }
}

function selectorGuaranteesType(subject: unknown, type: string, world: WorldState): boolean {
  if (!isRecord(subject)) return false;
  if (subject.kind === 'id') {
    return typeof subject.id === 'string' && world.objects[subject.id]?.type === type;
  }
  if (subject.kind === 'type') return subject.type === type;
  return false;
}

function selectorGuaranteesIdentity(rule: RuleDef, identity: string, world: WorldState): boolean {
  const subject: unknown = (rule as { subject?: unknown } | null)?.subject;
  if (isRecord(subject)) {
    if (subject.kind === 'type') {
      // 显式排除该身份时，即使结构类型同名或条件要求该身份，也不能视为具备能力。
      if (subject.excludeIdentity === identity) return false;
      if (subject.identity === identity) return true;
      if (subject.alsoIdentity === identity) return true;
      // 类型归一化：对象类型 Guest 本身就是宾客筛选；运行时仍按当前身份集合复核资格。
      if (identity === 'Guest' && subject.type === 'Guest') return true;
    }
    if (subject.kind === 'id' && typeof subject.id === 'string') {
      const obj = world.objects[subject.id];
      if (obj && (obj.identities as readonly string[]).includes(identity)) return true;
    }
  }
  const conditions = Array.isArray(rule?.conditions) ? rule.conditions : [];
  return conditions.some(
    (c) =>
      isRecord(c) &&
      c.kind === 'Property' &&
      c.property === 'identity' &&
      c.op === 'contains' &&
      c.value === identity &&
      isRecord(c.target) &&
      c.target.kind === 'self',
  );
}

/** 已知的结构类型；type 通配/仅身份筛选/缺失主体返回 undefined。 */
function selectorStructuralType(subject: SubjectSelector | undefined | null, world: WorldState): string | undefined {
  if (!isRecord(subject)) return undefined;
  if (subject.kind === 'type') return typeof subject.type === 'string' ? subject.type : undefined;
  if (subject.kind === 'id' && typeof subject.id === 'string') return world.objects[subject.id]?.type;
  return undefined;
}

function selectorHasScope(subject: Extract<SubjectSelector, { kind: 'type' }>): boolean {
  return (
    typeof subject.type === 'string' ||
    typeof subject.identity === 'string' ||
    typeof subject.alsoIdentity === 'string'
  );
}

/** 单条规则的白名单/类型/权限校验（§5.3）。 */
export function validateRule(rule: unknown, ctx: ValidationContext): ValidationIssue[] {
  const issues: ValidationIssue[] = [];
  const world = ctx.world;
  const maxConditions = ctx.maxConditions ?? 2;
  if (!isRecord(rule)) return [{ code: 'INVALID_RULE', message: '规则必须是结构化对象' }];
  const ruleId = typeof rule.id === 'string' ? rule.id : undefined;
  const withRule = (issue: Omit<ValidationIssue, 'ruleId'>): ValidationIssue => ({
    ...issue,
    ...(ruleId ? { ruleId } : {}),
  });
  if (!ruleId) issues.push(withRule({ code: 'INVALID_RULE', message: '规则缺少稳定 ID' }));
  if (rule.ownerKind !== 'player' && rule.ownerKind !== 'gray') {
    issues.push(withRule({ code: 'INVALID_RULE', message: '规则必须声明 ownerKind=player|gray' }));
  } else if (ctx.requirePlayerOwner && rule.ownerKind === 'gray') {
    issues.push(withRule({ code: 'GRAY_RULE_NOT_EDITABLE', message: '灰色规则不占玩家槽，不可编辑/删除/复制' }));
  }

  const trigger = rule.trigger;
  if (trigger !== undefined) {
    if (!isRecord(trigger)) {
      issues.push(withRule({ code: 'INVALID_RULE', message: '事件触发器必须是对象', path: 'trigger' }));
    } else if (!isEventKind(trigger.event)) {
      issues.push(withRule({ code: 'INVALID_VOCABULARY', message: `未知事件：${String(trigger.event)}`, path: 'trigger.event' }));
    }
  }

  const subject = rule.subject as SubjectSelector | undefined;
  if (!isRecord(subject) || typeof subject.kind !== 'string') {
    issues.push(withRule({ code: 'INVALID_RULE', message: '规则缺少主体筛选', path: 'subject' }));
  } else if (subject.kind === 'type') {
    if (subject.type !== undefined && !isObjectType(subject.type)) {
      issues.push(withRule({ code: 'INVALID_VOCABULARY', message: `未知对象类型：${String(subject.type)}`, path: 'subject.type' }));
    }
    for (const key of ['identity', 'alsoIdentity', 'excludeIdentity'] as const) {
      const v = (subject as Record<string, unknown>)[key];
      if (v !== undefined && !isIdentityToken(v)) {
        issues.push(withRule({ code: 'INVALID_VOCABULARY', message: `未知身份令牌：${String(v)}`, path: `subject.${key}` }));
      }
    }
    if (subject.seated !== undefined && subject.seated !== 'seated' && subject.seated !== 'unseated') {
      issues.push(withRule({ code: 'INVALID_RULE', message: 'seated 过滤只能是 seated/unseated', path: 'subject.seated' }));
    }
    if (subject.type === 'Banquet') {
      issues.push(withRule({ code: 'TARGET_PROTECTED', message: '宴会/完成度是受保护目标，不能作为玩家规则主体', path: 'subject' }));
    }
    if (!selectorHasScope(subject)) {
      issues.push(withRule({
        code: 'SUBJECT_SCOPE_REQUIRED',
        message: '主体必须有明确对象类型或身份筛选，不能是“全部对象”通配；请选择具体对象或筛选',
        path: 'subject',
      }));
    }
  } else if (subject.kind === 'id') {
    if (typeof subject.id !== 'string' || !world.objects[subject.id]) {
      issues.push(withRule({ code: 'UNKNOWN_OBJECT', message: `主体对象不存在：${String(subject.id)}`, path: 'subject.id' }));
    } else if (subject.id === ROOT_IDS.banquet) {
      issues.push(withRule({ code: 'TARGET_PROTECTED', message: '宴会/完成度是受保护目标，不能作为玩家规则主体', path: 'subject' }));
    }
  } else if (subject.kind === 'eventSubject') {
    if (!isRecord(trigger)) {
      issues.push(withRule({ code: 'INVALID_RULE', message: 'eventSubject 主体只能用于事件规则', path: 'subject' }));
    }
  } else if (subject.kind === 'provenMaster') {
    if (rule.ownerKind !== 'gray') {
      issues.push(withRule({ code: 'PERMISSION_DENIED', message: '“已证明的主人”是灰色规则专用主体', path: 'subject' }));
    }
  } else {
    issues.push(withRule({ code: 'INVALID_VOCABULARY', message: `未知主体筛选：${subject.kind}`, path: 'subject' }));
  }

  const conditions = rule.conditions;
  if (!Array.isArray(conditions)) {
    issues.push(withRule({ code: 'INVALID_RULE', message: 'conditions 必须是数组（不支持或/条件组）', path: 'conditions' }));
  } else {
    if ((trigger ? 1 : 0) + conditions.length > maxConditions) {
      issues.push(withRule({
        code: 'CONDITION_LIMIT',
        message: trigger
          ? `首关每条规则最多 ${maxConditions} 个“且”条件；事件触发时最多可再加 ${Math.max(0, maxConditions - 1)} 个条件（当前 ${conditions.length} 个条件），可把触发改为“持续生效（无事件）”；不支持或/条件组嵌套`
          : `首关每条规则最多 ${maxConditions} 个“且”条件（当前 ${conditions.length} 个条件）；不支持或/条件组嵌套`,
        path: 'conditions',
      }));
    }
    conditions.forEach((c, idx) => {
      const before = issues.length;
      validateCondition(c, world, issues, `conditions[${idx}]`);
      for (let i = before; i < issues.length; i += 1) issues[i].ruleId = ruleId;
    });
  }

  if (rule.exception !== undefined && rule.exception !== null) {
    if (Array.isArray(rule.exception)) {
      issues.push(withRule({ code: 'EXCEPTION_LIMIT', message: '首关每条规则最多一个例外条件', path: 'exception' }));
    } else {
      const before = issues.length;
      validateCondition(rule.exception, world, issues, 'exception', true);
      for (let i = before; i < issues.length; i += 1) issues[i].ruleId = ruleId;
    }
  } else if ('exceptions' in rule) {
    issues.push(withRule({ code: 'EXCEPTION_LIMIT', message: '首关每条规则最多一个例外条件', path: 'exceptions' }));
  }

  const act = rule.action as ActionDef | undefined;
  if (!isRecord(act) || !isActionKind(act.kind)) {
    issues.push(withRule({ code: 'INVALID_VOCABULARY', message: `未知动作：${String(isRecord(act) ? act.kind : act)}`, path: 'action' }));
    return issues;
  }
  const polarity = act.polarity ?? 'add';
  if (polarity !== 'add' && polarity !== 'remove') {
    issues.push(withRule({ code: 'INVALID_POLARITY', message: 'polarity 只能是 add/remove', path: 'action.polarity' }));
  }
  if (polarity === 'remove' && !['Belong', 'SeatAt', 'Follow', 'Become'].includes(act.kind)) {
    issues.push(withRule({ code: 'INVALID_POLARITY', message: `“${act.kind}”不支持反转/移除`, path: 'action.polarity' }));
  }
  if (act.signLegalLeave) {
    if (rule.ownerKind !== 'gray') {
      issues.push(withRule({ code: 'PERMISSION_DENIED', message: '只有灰色规则可签发合法离席记录', path: 'action.signLegalLeave' }));
    }
    if (act.kind !== 'SeatAt' || polarity !== 'remove') {
      issues.push(withRule({ code: 'INVALID_RULE', message: '合法离席签发只能用于 SeatAt remove', path: 'action.signLegalLeave' }));
    }
  }

  const subjType = selectorStructuralType(subject as SubjectSelector | undefined, world);
  // Display 仅执行两种明确语义：倒影显示对象、工牌显示受控名字令牌。
  const actAllowToken = act.kind === 'Display' && subjType === 'Badge';
  if (act.target !== undefined || ['Belong', 'SeatAt', 'Follow', 'Face', 'Display', 'Raise'].includes(act.kind)) {
    if (act.kind === 'Display' && subjType === 'Reflection') {
      validateTargetExpr(act.target, act.kind, world, issues, 'action.target', false);
    } else if (act.target !== undefined) {
      validateTargetExpr(act.target, act.kind, world, issues, 'action.target', actAllowToken);
    }
  }

  switch (act.kind) {
    case 'Ring': {
      if (!selectorGuaranteesType(subject as SubjectSelector, 'Bell', world)) {
        issues.push(withRule({ code: 'ACTION_SUBJECT_MISMATCH', message: '只有钟能执行响起', path: 'action' }));
      }
      if (act.target !== undefined || act.identity !== undefined) {
        issues.push(withRule({ code: 'INVALID_ACTION_ARGS', message: '响起不接受目标或身份参数', path: 'action' }));
      }
      break;
    }
    case 'Raise': {
      if (!act.target || isRecord(act.target) && (act.target as Record<string, unknown>).kind === 'token') {
        issues.push(withRule({ code: 'INVALID_ACTION_TARGET_TYPE', message: '举起必须指定单杯目标', path: 'action.target' }));
      }
      if (!selectorGuaranteesIdentity({ subject, conditions: Array.isArray(conditions) ? conditions : [], trigger, exception: rule.exception, action: act, id: ruleId ?? '', ownerKind: rule.ownerKind } as RuleDef, 'Guest', world)) {
        issues.push(withRule({ code: 'MISSING_GUEST_CAPABILITY', message: '主体需具有宾客身份才能举杯', path: 'action' }));
      }
      break;
    }
    case 'SeatAt': {
      if (!(rule.ownerKind === 'gray' && act.signLegalLeave) && !selectorGuaranteesIdentity({ subject, conditions: Array.isArray(conditions) ? conditions : [], trigger, exception: rule.exception, action: act, id: ruleId ?? '', ownerKind: rule.ownerKind } as RuleDef, 'Guest', world)) {
        issues.push(withRule({ code: 'MISSING_GUEST_CAPABILITY', message: '主体需具有宾客身份才能入席/离开；可先让其“成为宾客”', path: 'action' }));
      }
      if (!act.target) {
        issues.push(withRule({ code: 'INVALID_ACTION_TARGET_TYPE', message: '入席/离开必须指定席位', path: 'action.target' }));
      }
      break;
    }
    case 'Belong': {
      if (!subjType || !['Cup', 'Badge', 'Reflection'].includes(subjType)) {
        issues.push(withRule({ code: 'INVALID_ACTION_SUBJECT_TYPE', message: '“属于”的主体仅支持杯子、工牌、倒影', path: 'subject' }));
      }
      if (!act.target) {
        issues.push(withRule({ code: 'INVALID_ACTION_TARGET_TYPE', message: '“属于”的目标必须是对象', path: 'action.target' }));
      }
      break;
    }
    case 'Follow': {
      if (!act.target || (isRecord(act.target) && (act.target as Record<string, unknown>).kind === 'token')) {
        issues.push(withRule({ code: 'INVALID_ACTION_TARGET_TYPE', message: '“跟随”目标必须是可见对象', path: 'action.target' }));
      }
      break;
    }
    case 'Face': {
      const faceTypes = subjType ? [subjType] : [];
      const faceTypeOk = faceTypes.length > 0 && faceTypes.every((t) => ['Cup', 'Seat', 'Reflection'].includes(t));
      const faceGuestOk = selectorGuaranteesIdentity(
        { subject, conditions: Array.isArray(conditions) ? conditions : [], trigger, exception: rule.exception, action: act, id: ruleId ?? '', ownerKind: rule.ownerKind } as RuleDef,
        'Guest',
        world,
      );
      if (!faceTypeOk && !faceGuestOk) {
        issues.push(withRule({ code: 'INVALID_ACTION_SUBJECT_TYPE', message: '“朝向”的主体仅支持杯子、席位、宾客、倒影', path: 'subject' }));
      }
      if (!act.target || (isRecord(act.target) && (act.target as Record<string, unknown>).kind === 'token')) {
        issues.push(withRule({ code: 'INVALID_ACTION_TARGET_TYPE', message: '“朝向”目标必须是可见对象', path: 'action.target' }));
      }
      break;
    }
    case 'Display': {
      if (!['Reflection', 'Badge'].includes(subjType ?? '')) {
        issues.push(withRule({
          code: 'INVALID_ACTION_SUBJECT_TYPE',
          message: '“显示”仅支持倒影（显示对象）与工牌（名字令牌）；席位的显示/公开标记在首关无已定义可写属性',
          path: 'subject',
        }));
      }
      if (subjType === 'Badge') {
        if (!isRecord(act.target) || act.target.kind !== 'token') {
          issues.push(withRule({ code: 'INVALID_ACTION_TARGET_TYPE', message: '工牌只接受名字令牌', path: 'action.target' }));
        }
      } else if (subjType === 'Reflection') {
        if (isRecord(act.target) && act.target.kind === 'token') {
          issues.push(withRule({ code: 'INVALID_ACTION_TARGET_TYPE', message: '倒影显示对象同步更新映照，不接受文字令牌', path: 'action.target' }));
        }
      }
      break;
    }
    case 'Become': {
      if (!isIdentityToken(act.identity)) {
        const code = String(act.identity) === '6/6' || subjType === 'Banquet' ? 'TARGET_PROTECTED' : 'INVALID_VOCABULARY';
        issues.push(withRule({ code, message: `不能把主体变成该身份/目标：${String(act.identity)}`, path: 'action.identity' }));
        break;
      }
      if (act.identity === 'MissingWarden' || act.identity === 'Operator') {
        issues.push(withRule({ code: 'PROTECTED_IDENTITY', message: '出生身份与编辑权限不可改（失踪守界员/操作者身份受保护）', path: 'action.identity' }));
      }
      if (act.identity === 'Nonexistent' && rule.ownerKind === 'player' && !ctx.unlocks.includes('become:Nonexistent')) {
        issues.push(withRule({ code: 'PERMISSION_DENIED', message: '“不存在者”身份令牌尚未在剧情中开放（请在“诊断”页勾选“实验解锁：不存在者”）', path: 'action.identity' }));
      }
      if (subjType === 'Banquet') {
        issues.push(withRule({ code: 'TARGET_PROTECTED', message: '不能直接改写宴会/完成度', path: 'action' }));
      }
      break;
    }
    default:
      break;
  }
  return issues;
}

/** 校验四槽草稿：第 5 条直接拒绝且不覆盖旧槽。 */
export function validateDraft(
  draft: unknown,
  ctx: ValidationContext,
): ValidationIssue[] {
  const issues: ValidationIssue[] = [];
  if (!Array.isArray(draft)) {
    return [{ code: 'INVALID_RULE', message: '规则槽必须是数组（最多 4 条）', path: 'rules' }];
  }
  if (draft.length > 4) {
    issues.push({ code: 'SLOT_LIMIT', message: '玩家规则槽最多 4 条，第 5 条被阻止，旧规则未被覆盖', path: 'rules' });
  }
  const seen = new Set<string>();
  draft.forEach((rule, idx) => {
    if (rule === null || rule === undefined) return;
    const before = issues.length;
    issues.push(...validateRule(rule, { ...ctx, requirePlayerOwner: ctx.requirePlayerOwner ?? true }));
    for (let i = before; i < issues.length; i += 1) {
      if (!issues[i].path) issues[i].path = `rules[${idx}]`;
      if (isRecord(rule) && typeof rule.id === 'string') issues[i].ruleId ??= rule.id;
    }
    if (isRecord(rule) && typeof rule.id === 'string') {
      if (seen.has(rule.id)) {
        issues.push({ code: 'DUPLICATE_RULE_ID', message: `规则 ID 重复：${rule.id}`, ruleId: rule.id, path: `rules[${idx}]` });
      }
      seen.add(rule.id);
    }
  });
  return issues;
}

/** 供测试/文档检查：列举词表里的非法示例。 */
export function illegalExampleIssues(world: WorldState, unlocks: string[] = []): Record<string, ValidationIssue[]> {
  const cases: Record<string, unknown> = {
    '宴会 属于 蓝色。': {
      id: 'illegal.color',
      ownerKind: 'player',
      subject: { kind: 'id', id: ROOT_IDS.banquet },
      conditions: [],
      action: { kind: 'Belong', polarity: 'add', target: { kind: 'const', id: '蓝色' } },
    },
    '杯子 入席 席位。': {
      id: 'illegal.cup-seat',
      ownerKind: 'player',
      subject: { kind: 'type', type: 'Cup' },
      conditions: [],
      action: { kind: 'SeatAt', polarity: 'add', target: { kind: 'const', id: 'seat.06' } },
    },
    '操作者 响起。': {
      id: 'illegal.operator-ring',
      ownerKind: 'player',
      subject: { kind: 'type', type: 'Operator' },
      conditions: [],
      action: { kind: 'Ring' },
    },
    '当不存在时，全部成为全部。': {
      id: 'illegal.empty-subject',
      ownerKind: 'player',
      subject: { kind: 'type' },
      conditions: [],
      action: { kind: 'Become', polarity: 'add', identity: 'Guest' },
    },
    '完成度 成为 6/6。': {
      id: 'illegal.goal',
      ownerKind: 'player',
      subject: { kind: 'type', type: 'Banquet' },
      conditions: [],
      action: { kind: 'Become', polarity: 'add', identity: '6/6' },
    },
    '若 A 或 B 且 C……': {
      id: 'illegal.or-and',
      ownerKind: 'player',
      subject: { kind: 'id', id: 'cup.06' },
      conditions: [
        { kind: 'Existence', target: { kind: 'const', id: 'cup.06' }, exists: true },
        { kind: 'Existence', target: { kind: 'const', id: 'seat.06' }, exists: true },
        { kind: 'Existence', target: { kind: 'const', id: 'guest.01' }, exists: true },
      ],
      action: { kind: 'Belong', polarity: 'add', target: { kind: 'const', id: 'seat.06' } },
    },
    '例外中再加例外': {
      id: 'illegal.nested-exception',
      ownerKind: 'player',
      subject: { kind: 'id', id: 'cup.06' },
      conditions: [],
      exception: {
        kind: 'Existence',
        target: { kind: 'const', id: 'cup.06' },
        exists: true,
        exception: { kind: 'Existence', target: { kind: 'const', id: 'seat.06' }, exists: true },
      },
      action: { kind: 'Belong', polarity: 'add', target: { kind: 'const', id: 'seat.06' } },
    },
  };
  const result: Record<string, ValidationIssue[]> = {};
  for (const [label, rule] of Object.entries(cases)) {
    const issues = validateRule(rule, { world, unlocks });
    result[label] = issues.length > 0 ? issues : [{ code: 'UNEXPECTEDLY_VALID', message: '该非法示例未被拒绝' }];
  }
  return result;
}

/** 检查规则对象只含已声明字段，辅助 T14 词表一致检查。 */
export function collectUsedVocabulary(rules: RuleDef[]): {
  actions: Set<string>;
  conditions: Set<string>;
  relations: Set<string>;
} {
  const actions = new Set<string>();
  const conditions = new Set<string>();
  const relations = new Set<string>();
  const walkExpr = (expr: any): void => {
    if (!expr || typeof expr !== 'object') return;
    if (expr.kind === 'nearestGuests') relations.add('NearestTo');
    if (expr.of) walkExpr(expr.of);
  };
  const walkCond = (cond: any): void => {
    if (!cond || typeof cond !== 'object') return;
    if (typeof cond.kind === 'string') conditions.add(cond.kind);
    if (cond.kind === 'Relation' && typeof cond.relation === 'string') relations.add(cond.relation);
    if (cond.target) walkExpr(cond.target);
    if (cond.left) walkExpr(cond.left);
    if (cond.right) walkExpr(cond.right);
    if (cond.set) walkExpr(cond.set);
  };
  for (const rule of rules) {
    if (!rule) continue;
    if (rule.trigger) conditions.add('Event');
    actions.add(rule.action.kind);
    if (rule.action.target) walkExpr(rule.action.target);
    for (const c of rule.conditions ?? []) walkCond(c);
    if (rule.exception) walkCond(rule.exception);
  }
  return { actions, conditions, relations };
}

export function vocabularyLists(): { actions: string[]; conditions: string[]; relations: string[] } {
  return {
    actions: [...ACTION_KINDS],
    conditions: [...CONDITION_KINDS],
    relations: [...RELATION_KINDS],
  };
}

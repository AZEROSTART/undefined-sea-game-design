/**
 * 干系人可读词表（来源：04-rule-engine-and-combination-design.md §3）。
 * 引擎只认识这里声明的对象、动作、条件、关系与参数类型；
 * 任何规则校验、场景构造和测试都从这里取词，避免偷偷扩展语言。
 */

export const OBJECT_TYPES = [
  'Guest',
  'Seat',
  'Cup',
  'Bell',
  'Badge',
  'Reflection',
  'Operator',
  'Banquet',
] as const;
export type ObjectType = (typeof OBJECT_TYPES)[number];

export const ACTION_KINDS = [
  'Belong',
  'SeatAt',
  'Follow',
  'Face',
  'Display',
  'Ring',
  'Raise',
  'Become',
] as const;
export type ActionKind = (typeof ACTION_KINDS)[number];

export const CONDITION_KINDS = [
  'Event',
  'Existence',
  'Property',
  'Count',
  'Relation',
  'Streak',
] as const;
export type ConditionKind = (typeof CONDITION_KINDS)[number];

export const RELATION_KINDS = [
  'BelongsTo',
  'SeatedAt',
  'CorrespondsTo',
  'NearestTo',
  'Observes',
  'Reflects',
] as const;
export type RelationKind = (typeof RELATION_KINDS)[number];

export const EVENT_KINDS = [
  'RoundStarted',
  'BellRung',
  'ObserveStarted',
  'RaiseSucceeded',
  'AllSeatedRaised',
  'Leave',
] as const;
export type EventKind = (typeof EVENT_KINDS)[number];

export const IDENTITY_TOKENS = [
  'Guest',
  'MissingWarden',
  'Autonomous',
  'Operator',
  'Nonexistent',
] as const;
export type IdentityToken = (typeof IDENTITY_TOKENS)[number];

export const PARAMETER_TYPES = [
  'Bool',
  'BoundedInt',
  'Enum',
  'ObjectRef',
  'ObjectSet',
  'IdentitySet',
  'TextToken',
  'EventRef',
] as const;
export type ParameterType = (typeof PARAMETER_TYPES)[number];

export const TEXT_TOKENS = ['Blank', 'OperatorName'] as const;
export type TextToken = (typeof TEXT_TOKENS)[number];

/** 顺序即 §6.4 同批事件排序优先级（数字越小越先）。 */
export const EVENT_PRIORITY: Record<EventKind, number> = {
  RoundStarted: 0,
  ObserveStarted: 0,
  BellRung: 1,
  RaiseSucceeded: 2,
  AllSeatedRaised: 3,
  Leave: 4,
};

export const VOCABULARY = {
  objectTypes: OBJECT_TYPES,
  actions: ACTION_KINDS,
  conditions: CONDITION_KINDS,
  relations: RELATION_KINDS,
  identities: IDENTITY_TOKENS,
  parameterTypes: PARAMETER_TYPES,
  events: EVENT_KINDS,
  textTokens: TEXT_TOKENS,
} as const;

export function isObjectType(value: unknown): value is ObjectType {
  return typeof value === 'string' && (OBJECT_TYPES as readonly string[]).includes(value);
}
export function isActionKind(value: unknown): value is ActionKind {
  return typeof value === 'string' && (ACTION_KINDS as readonly string[]).includes(value);
}
export function isRelationKind(value: unknown): value is RelationKind {
  return typeof value === 'string' && (RELATION_KINDS as readonly string[]).includes(value);
}
export function isEventKind(value: unknown): value is EventKind {
  return typeof value === 'string' && (EVENT_KINDS as readonly string[]).includes(value);
}
export function isIdentityToken(value: unknown): value is IdentityToken {
  return typeof value === 'string' && (IDENTITY_TOKENS as readonly string[]).includes(value);
}
export function isTextToken(value: unknown): value is TextToken {
  return typeof value === 'string' && (TEXT_TOKENS as readonly string[]).includes(value);
}

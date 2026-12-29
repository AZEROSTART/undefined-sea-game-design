export * from './vocabulary.ts';
export * from './types.ts';
export * from './canonical.ts';
export * from './world.ts';
// rules.ts 与 world.ts 都有 nearestGuests：直接模块保留原名，barrel 只导出 world 查询函数 + 表达式别名。
export {
  self,
  operatorRef,
  inputSourceRef,
  bellRef,
  constRef,
  bindVar,
  corresponding,
  seatOf,
  occupantOf,
  ownerOf,
  ownedBy,
  followTarget,
  reflectTarget,
  nearestGuestsExpr,
  ofType,
  propertyCond,
  existenceCond,
  relationCond,
  countCond,
  streakCond,
  action,
  playerRule,
  grayRule,
  GRAY_RULES,
  validateRule,
  validateDraft,
  illegalExampleIssues,
  collectUsedVocabulary,
  vocabularyLists,
} from './rules.ts';
export type { ValidationContext } from './rules.ts';
export * from './simulation.ts';
export * from './analysis.ts';
export * from './engine.ts';
export * from './chapter.ts';
export * from './discoveries.ts';
export * from './scenarios.ts';

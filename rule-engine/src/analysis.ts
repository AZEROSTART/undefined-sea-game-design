import type { EventKind, RuleDef } from './types.ts';

export interface StaticCycleInfo {
  rules: string[];
  /** 环上任一规则带例外条件时，静态上视为可能有出口；是否真截断仍由运行时状态决定。 */
  hasDeclaredExit: boolean;
  exitRules: string[];
  producedEvents: string[];
  triggerEvents: string[];
}

export interface StaticCycleAnalysis {
  nodes: string[];
  edges: Array<{ from: string; to: string; via: EventKind }>;
  cycles: StaticCycleInfo[];
  notes: string[];
}

/** 规则动作可能派发的事件类型（静态上界，不是精确预测）。 */
export function producedEventTypes(rule: RuleDef): EventKind[] {
  const out: EventKind[] = [];
  switch (rule.action.kind) {
    case 'Ring':
      out.push('BellRung');
      break;
    case 'Raise':
      out.push('RaiseSucceeded', 'AllSeatedRaised');
      break;
    case 'SeatAt':
      if ((rule.action.polarity ?? 'add') === 'remove') out.push('Leave');
      break;
    default:
      break;
  }
  return out;
}

/**
 * §6.8 因果图预览的静态部分：构建“规则触发事件 → 事件触发规则”有向图并找强连通分量。
 * 它只用于提交前提示“有环/是否声明了例外”；是否真正循环收敛由运行时的
 * 规范化状态哈希 + 64 步硬上限确认，不依赖本静态近似。
 */
export function analyzeRuleCycles(rules: Array<RuleDef | null | undefined>): StaticCycleAnalysis {
  const active = rules.filter((r): r is RuleDef => !!r);
  const nodes = active.map((r) => r.id);
  const produces = new Map<string, EventKind[]>();
  for (const r of active) produces.set(r.id, producedEventTypes(r));
  const edges: Array<{ from: string; to: string; via: EventKind }> = [];
  for (const from of active) {
    const made = produces.get(from.id)!;
    for (const to of active) {
      if (to.trigger) {
        for (const ev of made) {
          if (to.trigger.event === ev) edges.push({ from: from.id, to: to.id, via: ev });
        }
      } else {
        // 持续规则在任意事件步与复查步都会求值
        for (const ev of made) edges.push({ from: from.id, to: to.id, via: ev });
      }
    }
  }
  // Tarjan SCC
  const adj = new Map<string, Array<{ to: string; via: EventKind }>>();
  for (const id of nodes) adj.set(id, []);
  for (const e of edges) adj.get(e.from)!.push({ to: e.to, via: e.via });
  let index = 0;
  const indices = new Map<string, number>();
  const lowlink = new Map<string, number>();
  const stack: string[] = [];
  const onStack = new Set<string>();
  const sccs: string[][] = [];
  const strongConnect = (v: string): void => {
    indices.set(v, index);
    lowlink.set(v, index);
    index += 1;
    stack.push(v);
    onStack.add(v);
    for (const { to } of adj.get(v)!) {
      if (!indices.has(to)) {
        strongConnect(to);
        lowlink.set(v, Math.min(lowlink.get(v)!, lowlink.get(to)!));
      } else if (onStack.has(to)) {
        lowlink.set(v, Math.min(lowlink.get(v)!, indices.get(to)!));
      }
    }
    if (lowlink.get(v) === indices.get(v)) {
      const comp: string[] = [];
      while (stack.length > 0) {
        const w = stack.pop()!;
        onStack.delete(w);
        comp.push(w);
        if (w === v) break;
      }
      sccs.push(comp.sort());
    }
  };
  for (const id of nodes) if (!indices.has(id)) strongConnect(id);

  const ruleById = new Map(active.map((r) => [r.id, r]));
  const cycles: StaticCycleInfo[] = [];
  for (const comp of sccs) {
    const selfLoop = comp.length === 1 && edges.some((e) => e.from === comp[0] && e.to === comp[0]);
    if (comp.length < 2 && !selfLoop) continue;
    const exitRules = comp.filter((id) => {
      const r = ruleById.get(id)!;
      return !!r.exception;
    });
    const producedEvents = Array.from(new Set(comp.flatMap((id) => produces.get(id) ?? []))).sort();
    const triggerEvents = Array.from(
      new Set(comp.map((id) => ruleById.get(id)!.trigger?.event).filter((e): e is EventKind => !!e)),
    ).sort();
    cycles.push({
      rules: comp,
      hasDeclaredExit: exitRules.length > 0,
      exitRules,
      producedEvents,
      triggerEvents,
    });
  }
  return {
    nodes,
    edges,
    cycles,
    notes: [
      '静态 SCC 只列“规则→事件→规则”可能成环的规则组；带例外=有声明出口，不代表运行时一定可达。',
      '运行时仍以规范化状态哈希精确重复与 64 步/32 绑定/128 队列硬上限为准。',
    ],
  };
}

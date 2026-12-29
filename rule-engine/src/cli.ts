import {
  RuleEngine,
  baselineRaiseRule,
  comboARules,
  comboBRules,
  comboCRules,
  comboDRules,
  formatCompletion,
  run,
  runFinalLie,
  slotRules,
  analyzeRuleCycles,
} from './index.ts';

function line(label: string, snapshot: any, extra = ''): void {
  console.log(
    `${label.padEnd(14)} ${formatCompletion(snapshot.goal).padEnd(4)} round=${String(snapshot.round).padEnd(2)} hash=${snapshot.resultHash.slice(0, 10)}${extra ? `  ${extra}` : ''}`,
  );
}

function demo(): void {
  console.log('《谜向》第一关确定性规则引擎 demo（Node 原生 TS，无依赖）');
  console.log('');

  let engine = new RuleEngine();
  const baseline = run(engine, { kind: 'ring', rules: slotRules(baselineRaiseRule()) }, 'baseline');
  line('7.1 基线', baseline.snapshot, `seat.06=${baseline.snapshot.goal.seatStatus['seat.06'].reason}`);

  engine = new RuleEngine();
  line('A 空椅首响', run(engine, { kind: 'ring', rules: comboARules() }, 'A1').snapshot);
  line('A 空椅再响', run(engine, { kind: 'ring' }, 'A2').snapshot);

  engine = new RuleEngine();
  run(engine, { kind: 'ring', rules: comboBRules() }, 'B1');
  run(engine, { kind: 'focus', targetId: 'seat.01' }, 'Bf1');
  run(engine, { kind: 'focus', targetId: 'seat.06' }, 'Bf6');
  line('B 危险 6/6', run(engine, { kind: 'ring' }, 'B2').snapshot, '操作者被登记入席');

  engine = new RuleEngine();
  const c1 = run(engine, { kind: 'ring', rules: comboCRules() }, 'C1');
  line('C 三次循环', c1.snapshot, `ring=${c1.snapshot.world.objects['bell.01'].roundRingCount}`);
  const cBase = c1.snapshot.snapshotId;
  engine.backtrack(cBase);
  const full = run(engine, { kind: 'silentOpen', rules: comboCRules() }, 'Cfull');
  line('C 全规则静默', full.snapshot, `raises=${full.snapshot.eventLog.filter((x) => x.direction === 'dispatched' && x.type === 'RaiseSucceeded').length} bells=${full.trace.filter((t) => t.event?.type === 'BellRung').length}`);
  engine.backtrack(cBase);
  const noR2 = run(engine, { kind: 'silentOpen', rules: comboCRules({ removeR2: true }) }, 'CnoR2');
  line('C 删 R2 静默', noR2.snapshot, `raises=${noR2.snapshot.eventLog.filter((x) => x.direction === 'dispatched' && x.type === 'RaiseSucceeded').length} bells=${noR2.trace.filter((t) => t.event?.type === 'BellRung').length}`);
  engine.backtrack(cBase);
  const noR4 = run(engine, { kind: 'silentOpen', rules: comboCRules({ removeR4: true }) }, 'CnoR4');
  line('C 删 R4 静默', noR4.snapshot, `raises=${noR4.snapshot.eventLog.filter((x) => x.direction === 'dispatched' && x.type === 'RaiseSucceeded').length} bells=${noR4.trace.filter((t) => t.event?.type === 'BellRung').length}`);
  const preview = analyzeRuleCycles(comboCRules());
  console.log(`  SCC 预览: cycles=${JSON.stringify(preview.cycles.map((c) => ({ rules: c.rules, exit: c.exitRules })))}`);

  engine = new RuleEngine();
  run(engine, { kind: 'ring', rules: comboDRules() }, 'D1');
  line('D 杯子赴宴', run(engine, { kind: 'ring' }, 'D2').snapshot, '自指/悬浮仍 6/6');

  engine = new RuleEngine();
  const aborted = engine.submit({ kind: 'ring', rules: comboCRules({ removeException: true }) });
  if (!aborted.ok && aborted.phase === 'simulation') {
    console.log(`C 去掉例外     ABORT ${aborted.abort.code} steps=${aborted.abort.steps} 当前=${engine.currentId} 目标=${formatCompletion(engine.getCurrent().goal)}`);
  }

  engine = new RuleEngine();
  const fl = runFinalLie(engine);
  for (const [key, label] of [
    ['nearest', '7.6 最近'],
    ['seatOwner', '7.6 席主'],
    ['reflection', '7.6 倒影'],
    ['proof', '7.6 证明'],
    ['registration', '7.6 登记'],
    ['danger5', '7.6 危险首声'],
    ['danger6', '7.6 危险再响'],
    ['ruling', '7.6 裁定'],
  ] as const) {
    const step = (fl as any)[key];
    line(label, step.snapshot);
  }
  const replay = engine.replayTo(fl.ruling.snapshot.snapshotId);
  console.log(`最终谎言逐快照重放: match=${replay.match} hashes=${replay.hashes.length}`);
}

demo();

/* 《谜向》第六席实时 3D 视图的纯逻辑核心（无 DOM、无 three 依赖）。
 * 浏览器 editor/public/three3d.js 与 Node 同步测试 test/view3d-sync.test.js 共用同一份实现：
 * - 杯位姿严格按 art/first-level/runtime/README.md：rest + rotationXYZW；举起 y + 0.385；
 *   cup.06 未举起时清除倾斜落碟；真实提交事件驱动举杯/落杯；无主第六杯在开轮后悬空。
 * - 重置/回溯/跳转/连续操作调用 resetFromWorld()，递增 generation 并直接丢弃旧动画。
 * - 射线多命中按距离解析：碟子不阻挡；桌面/人物/坐席/工牌参与深度；透明钟罩后的杯子保留为后续候选。 */

export const CUP_IDS = ['cup.01', 'cup.02', 'cup.03', 'cup.04', 'cup.05', 'cup.06'];
export const BADGE_IDS = ['badge.01', 'badge.02', 'badge.03', 'badge.04', 'badge.05', 'badge.06'];
export const RAISE_LIFT = 0.385;
export const ANOMALY_LIFT = 0.34;
export const ANOMALY_BOB = 0.05;
export const ANOMALY_SWAY_X = 0.03;
export const ANOMALY_SWAY_Z = 0.025;

export const SAUCER_NODE_BY_CUP = {
  'cup.01': 'RT_Saucer_01',
  'cup.02': 'RT_Saucer_02',
  'cup.03': 'RT_Saucer_03',
  'cup.04': 'RT_Saucer_04',
  'cup.05': 'RT_Saucer_05',
  'cup.06': 'RT_Saucer_06',
};

/* ----------------------------- 四元数/插值工具 ----------------------------- */

export function quatMul(a, b) {
  const [ax, ay, az, aw] = a;
  const [bx, by, bz, bw] = b;
  return [
    aw * bx + ax * bw + ay * bz - az * by,
    aw * by - ax * bz + ay * bw + az * bx,
    aw * bz + ax * by - ay * bx + az * bw,
    aw * bw - ax * bx - ay * by - az * bz,
  ];
}

export function quatNormalize(q) {
  const len = Math.hypot(q[0], q[1], q[2], q[3]) || 1;
  return [q[0] / len, q[1] / len, q[2] / len, q[3] / len];
}

/** 小角度欧拉 XYZ -> 四元数（仅用于异常悬浮的轻摆，不用于复位基准姿态）。 */
export function quatFromEulerXYZ(x, y, z) {
  const cx = Math.cos(x / 2);
  const sx = Math.sin(x / 2);
  const cy = Math.cos(y / 2);
  const sy = Math.sin(y / 2);
  const cz = Math.cos(z / 2);
  const sz = Math.sin(z / 2);
  return quatNormalize([
    sx * cy * cz + cx * sy * sz,
    cx * sy * cz - sx * cy * sz,
    cx * cy * sz + sx * sy * cz,
    cx * cy * cz - sx * sy * sz,
  ]);
}

export function quatSlerp(a, b, t) {
  let bx = b[0];
  let by = b[1];
  let bz = b[2];
  let bw = b[3];
  let dot = a[0] * bx + a[1] * by + a[2] * bz + a[3] * bw;
  if (dot < 0) {
    dot = -dot;
    bx = -bx;
    by = -by;
    bz = -bz;
    bw = -bw;
  }
  if (dot > 0.9995) {
    return quatNormalize([
      a[0] + (bx - a[0]) * t,
      a[1] + (by - a[1]) * t,
      a[2] + (bz - a[2]) * t,
      a[3] + (bw - a[3]) * t,
    ]);
  }
  const theta = Math.acos(Math.min(1, Math.max(-1, dot)));
  const sinTheta = Math.sin(theta);
  const wa = Math.sin((1 - t) * theta) / sinTheta;
  const wb = Math.sin(t * theta) / sinTheta;
  return [
    a[0] * wa + bx * wb,
    a[1] * wa + by * wb,
    a[2] * wa + bz * wb,
    a[3] * wa + bw * wb,
  ];
}

export function lerp3(a, b, t) {
  return [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
}

export function easeInOutCubic(t) {
  return t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
}

export function clonePose(p) {
  return { position: [...p.position], quaternion: [...p.quaternion] };
}

export function samePose(a, b, eps = 1e-4) {
  if (!a || !b) return false;
  for (let i = 0; i < 3; i += 1) {
    if (Math.abs(a.position[i] - b.position[i]) > eps) return false;
  }
  const dot = Math.abs(
    a.quaternion[0] * b.quaternion[0] +
    a.quaternion[1] * b.quaternion[1] +
    a.quaternion[2] * b.quaternion[2] +
    a.quaternion[3] * b.quaternion[3],
  );
  return Math.abs(dot - 1) < 1e-4;
}

/* ----------------------------- 清单与位姿 ----------------------------- */

/** nodes.json -> 以引擎 id 为键的查表；杯子的落碟基准取 spec.rest，其余取 position。 */
export function indexManifest(manifest) {
  const byId = {};
  const nodes = manifest && manifest.nodes ? manifest.nodes : {};
  for (const [nodeName, spec] of Object.entries(nodes)) {
    if (!spec || !spec.id) continue;
    const rest = Array.isArray(spec.rest) ? spec.rest : spec.position;
    byId[spec.id] = {
      id: spec.id,
      nodeName,
      rest: [...rest],
      position: [...spec.position],
      rotationXYZW: [...spec.rotationXYZW],
      min: spec.min ? [...spec.min] : null,
      max: spec.max ? [...spec.max] : null,
      parts: Array.isArray(spec.parts) ? [...spec.parts] : [],
    };
  }
  return byId;
}

/** 规范基准姿态：杯底中心 rest；举起时 y + 0.385；cup.06 未举起清除倾斜，其余保留各自朝向。 */
export function computeBasePose(manifestIndex, cupId, raised) {
  const spec = manifestIndex[cupId];
  if (!spec) throw new Error(`nodes.json 缺少杯子节点：${cupId}`);
  const position = [...spec.rest];
  const quaternion = [...spec.rotationXYZW];
  if (cupId === 'cup.06' && !raised) {
    quaternion[0] = 0;
    quaternion[1] = 0;
    quaternion[2] = 0;
    quaternion[3] = 1;
  }
  if (raised) position[1] += RAISE_LIFT;
  return { position, quaternion };
}

/** 从当前世界与轮次推导杯子的逻辑状态；异常悬浮只在开轮后、无主且未举起时成立（初态 S0 落碟）。 */
export function describeWorldCup(world, round, cupId) {
  const obj = world && world.objects ? world.objects[cupId] : null;
  const relations = (world && world.relations) || {};
  const belongs = relations.belongs || {};
  const corresponds = relations.corresponds || {};
  const seatedAt = relations.seatedAt || {};
  const owner = belongs[cupId] || null;
  const seatId = (corresponds[cupId] || []).find((x) => world?.objects?.[x]?.type === 'Seat') || null;
  const occupant = seatId
    ? Object.keys(seatedAt).sort().find((g) => seatedAt[g] === seatId) || null
    : null;
  const exists = !!obj && obj.exists !== false;
  const raised = !!(obj && obj.raised);
  const anomaly = exists && cupId === 'cup.06' && !raised && !owner && (round || 0) > 0;
  return {
    id: cupId,
    exists,
    raised,
    owner,
    ownerLabel: owner || '无主',
    seatId,
    occupant,
    anomaly,
  };
}

export function cupPhaseLabel(desc) {
  if (!desc.exists) return '不存在';
  if (desc.anomaly) return '悬空异常（无主）';
  if (desc.raised) return '已举杯';
  if (desc.owner) return '已落碟';
  return '初态落碟';
}

/** 在基准姿态上叠加异常悬浮的轻微起伏/摆动（weight 0 时精确等于基准姿态）。 */
export function computeDisplayPose(basePose, anomalyWeight, time, phase = 0) {
  const w = Math.max(0, Math.min(1, anomalyWeight || 0));
  if (w <= 0) return clonePose(basePose);
  const position = [
    basePose.position[0] + w * ANOMALY_SWAY_X * Math.sin(time * 0.7 + phase),
    basePose.position[1] + w * (ANOMALY_LIFT + ANOMALY_BOB * Math.sin(time * 2.1 + phase)),
    basePose.position[2] + w * ANOMALY_SWAY_Z * Math.cos(time * 0.6 + phase),
  ];
  const sway = quatFromEulerXYZ(
    w * 0.1 * Math.sin(time * 1.3 + phase),
    w * 0.22 * Math.sin(time * 0.8 + phase),
    w * 0.09 * Math.cos(time * 1.1 + phase),
  );
  const quaternion = quatNormalize(quatMul(sway, basePose.quaternion));
  return { position, quaternion };
}

/* ----------------------------- 真实事件规划 ----------------------------- */

/** 按真实 StepTrace 顺序提取举杯成功的杯子（保持首次出现顺序、去重）。 */
export function raiseEventCupOrder(trace) {
  const order = [];
  const pushEvent = (ev) => {
    if (!ev || ev.type !== 'RaiseSucceeded') return;
    const id = ev.cupId || ev.targetId;
    if (CUP_IDS.includes(id) && !order.includes(id)) order.push(id);
  };
  for (const step of trace || []) {
    if (step && step.event) pushEvent(step.event);
    for (const ev of step?.eventsDispatched || []) pushEvent(ev);
  }
  return order;
}

/** 按真实 StepTrace 顺序提取 BellRung（钟响）事件，返回相对提交时刻的脉冲时间。
 * 事件既会作为后续步骤的 event 出现，也会出现在前一步的 eventsDispatched 中；
 * 这里按真实事件 serial 去重，确保规则连锁钟声只按真实次数排脉冲（如组合 C 为 3 次）。 */
export function bellEventTimes(trace, startTime, stagger = 0.26) {
  const times = [];
  const seen = new Set();
  const pushEvent = (ev) => {
    if (!ev || ev.type !== 'BellRung') return;
    const key = ev.serial !== undefined ? `serial:${ev.serial}` : `${ev.sourceRuleId}|${ev.sourceKind}|${ev.subjectId || ''}`;
    if (seen.has(key)) return;
    seen.add(key);
    times.push(startTime + times.length * stagger);
  };
  for (const step of trace || []) {
    if (step && step.event) pushEvent(step.event);
  }
  for (const step of trace || []) {
    for (const ev of step?.eventsDispatched || []) pushEvent(ev);
  }
  return times;
}

/** 纯规划函数：便于测试断言一次真实提交会触发哪些杯子的举/落/悬浮变化。 */
export function planTransition(prevSnapshot, nextSnapshot, trace) {
  const raiseOrder = raiseEventCupOrder(trace);
  const prevWorld = prevSnapshot?.world;
  const nextWorld = nextSnapshot?.world;
  const prevRound = prevSnapshot?.round || 0;
  const nextRound = nextSnapshot?.round || 0;
  const cups = {};
  for (const id of CUP_IDS) {
    const prev = describeWorldCup(prevWorld, prevRound, id);
    const next = describeWorldCup(nextWorld, nextRound, id);
    let action = 'none';
    if (raiseOrder.includes(id)) action = 'raise';
    else if (prev.raised && !next.raised) action = 'lower';
    else if (!prev.anomaly && next.anomaly) action = 'anomalize';
    else if (prev.anomaly && !next.anomaly) action = 'land';
    else if (prev.raised !== next.raised) action = next.raised ? 'raise' : 'lower';
    cups[id] = {
      action,
      delay: action === 'raise' ? raiseOrder.indexOf(id) * 0.09 : 0,
      prev,
      next,
    };
  }
  return { raiseOrder, bellTimes: bellEventTimes(trace, 0), cups };
}

/* ----------------------------- 动画状态机 ----------------------------- */

export class CupViewAnimator {
  constructor(manifest, opts = {}) {
    this.index = indexManifest(manifest);
    this.now = 0;
    this.generation = 0;
    this.raiseDuration = opts.raiseDuration ?? 0.62;
    this.lowerDuration = opts.lowerDuration ?? 0.46;
    this.transitionDuration = opts.transitionDuration ?? 0.55;
    this.stagger = opts.stagger ?? 0.09;
    this.cups = {};
    CUP_IDS.forEach((id, idx) => {
      if (!this.index[id]) return;
      const base = computeBasePose(this.index, id, false);
      this.cups[id] = {
        id,
        phase: idx * 1.37,
        basePose: clonePose(base),
        fromBase: clonePose(base),
        toBase: clonePose(base),
        anim: null,
        hoverWeight: 0,
        fromWeight: 0,
        toWeight: 0,
        raised: false,
        anomaly: false,
        animating: false,
        pose: computeDisplayPose(base, 0, 0, idx * 1.37),
      };
    });
  }

  _advance(cup, now) {
    const a = cup.anim;
    if (!a) {
      cup.animating = false;
      return;
    }
    if (now <= a.start) {
      cup.basePose = clonePose(a.fromBase);
      cup.hoverWeight = a.fromWeight;
      cup.animating = true;
      return;
    }
    const t = (now - a.start) / a.duration;
    if (t >= 1) {
      cup.basePose = clonePose(a.toBase);
      cup.hoverWeight = a.toWeight;
      cup.anim = null;
      cup.animating = false;
      return;
    }
    const k = easeInOutCubic(t);
    cup.basePose = {
      position: lerp3(a.fromBase.position, a.toBase.position, k),
      quaternion: quatSlerp(a.fromBase.quaternion, a.toBase.quaternion, k),
    };
    cup.hoverWeight = a.fromWeight + (a.toWeight - a.fromWeight) * k;
    cup.animating = true;
  }

  /** 撤销/跳转/重开/连续操作：丢弃所有旧动画，直接按快照世界复位（generation 递增）。 */
  resetFromWorld(snapshot, now = this.now) {
    this.generation += 1;
    this.now = now;
    const world = snapshot?.world;
    const round = snapshot?.round || 0;
    for (const id of CUP_IDS) {
      const cup = this.cups[id];
      if (!cup) continue;
      const desc = describeWorldCup(world, round, id);
      const base = computeBasePose(this.index, id, desc.raised);
      cup.basePose = clonePose(base);
      cup.fromBase = clonePose(base);
      cup.toBase = clonePose(base);
      cup.anim = null;
      cup.hoverWeight = desc.anomaly ? 1 : 0;
      cup.fromWeight = cup.hoverWeight;
      cup.toWeight = cup.hoverWeight;
      cup.raised = desc.raised;
      cup.anomaly = desc.anomaly;
      cup.animating = false;
      cup.pose = computeDisplayPose(cup.basePose, cup.hoverWeight, now, cup.phase);
    }
    return this.generation;
  }

  /** 真实提交成功：保留当前可见姿态作为起点，按真实 trace 事件安排举杯/落杯/异常过渡。 */
  applySubmit(prevSnapshot, nextSnapshot, trace, now = this.now) {
    this.generation += 1;
    const gen = this.generation;
    this.now = now;
    const prevWorld = prevSnapshot?.world;
    const nextWorld = nextSnapshot?.world;
    const prevRound = prevSnapshot?.round || 0;
    const nextRound = nextSnapshot?.round || 0;
    const raiseOrder = raiseEventCupOrder(trace);

    for (const id of CUP_IDS) {
      const cup = this.cups[id];
      if (!cup) continue;
      this._advance(cup, now);
      const fromBase = clonePose(cup.basePose);
      const fromWeight = cup.hoverWeight;
      const prevDesc = describeWorldCup(prevWorld, prevRound, id);
      const desc = describeWorldCup(nextWorld, nextRound, id);
      const toBase = computeBasePose(this.index, id, desc.raised);
      const toWeight = desc.anomaly ? 1 : 0;
      const baseChanged = !samePose(fromBase, toBase);
      const weightChanged = Math.abs(fromWeight - toWeight) > 1e-4;

      let delay = 0;
      let duration = this.transitionDuration;
      if (desc.raised && raiseOrder.includes(id)) {
        delay = raiseOrder.indexOf(id) * this.stagger;
        duration = this.raiseDuration;
      } else if (prevDesc.raised && !desc.raised) {
        duration = this.lowerDuration;
      } else if (prevDesc.anomaly !== desc.anomaly) {
        duration = this.transitionDuration;
      }

      cup.raised = desc.raised;
      cup.anomaly = desc.anomaly;
      cup.fromBase = fromBase;
      cup.toBase = clonePose(toBase);
      cup.fromWeight = fromWeight;
      cup.toWeight = toWeight;
      cup.hoverWeight = fromWeight;
      cup.basePose = clonePose(fromBase);

      if (baseChanged || weightChanged) {
        cup.anim = {
          generation: gen,
          start: now + delay,
          duration: Math.max(0.05, duration),
          fromBase: clonePose(fromBase),
          toBase: clonePose(toBase),
          fromWeight,
          toWeight,
        };
        cup.animating = true;
      } else {
        cup.anim = null;
        cup.animating = false;
        cup.basePose = clonePose(toBase);
        cup.hoverWeight = toWeight;
      }
    }
    return gen;
  }

  /** 采样当前时刻所有杯子的显示位姿（异常悬浮会叠加连续轻摆）。 */
  sample(now = this.now) {
    this.now = now;
    const out = {};
    for (const id of CUP_IDS) {
      const cup = this.cups[id];
      if (!cup) continue;
      this._advance(cup, now);
      cup.pose = computeDisplayPose(cup.basePose, cup.hoverWeight, now, cup.phase);
      out[id] = {
        position: [...cup.pose.position],
        quaternion: [...cup.pose.quaternion],
        basePosition: [...cup.basePose.position],
        baseQuaternion: [...cup.basePose.quaternion],
        raised: cup.raised,
        anomaly: cup.anomaly,
        hoverWeight: cup.hoverWeight,
        animating: cup.animating,
        hasAnim: !!cup.anim,
      };
    }
    return out;
  }

  isAnimating() {
    return Object.values(this.cups).some((c) => !!c.anim);
  }

  getActiveAnimations() {
    return Object.values(this.cups)
      .filter((c) => !!c.anim)
      .map((c) => ({ cupId: c.id, start: c.anim.start, duration: c.anim.duration, fromWeight: c.fromWeight, toWeight: c.toWeight }));
  }

  getSummary(now = this.now) {
    this.sample(now);
    const cups = {};
    for (const id of CUP_IDS) {
      const cup = this.cups[id];
      if (!cup) continue;
      cups[id] = {
        position: [...cup.pose.position],
        quaternion: [...cup.pose.quaternion],
        basePosition: [...cup.basePose.position],
        baseQuaternion: [...cup.basePose.quaternion],
        raised: cup.raised,
        anomaly: cup.anomaly,
        hoverWeight: cup.hoverWeight,
        animating: cup.animating,
        hasAnim: !!cup.anim,
      };
    }
    return { generation: this.generation, now, cups };
  }
}

/* ----------------------------- 射线多命中与选择 ----------------------------- */

export function classifyHit(hit) {
  const engineId = hit && hit.engineId ? String(hit.engineId) : null;
  const name = hit && hit.name ? String(hit.name) : '';
  if (engineId && engineId.startsWith('cup.')) return { kind: 'cup', selectable: true, ignore: false };
  if (engineId === 'bell.01') return { kind: 'bell', selectable: true, ignore: false };
  if (!engineId && /^RT_Saucer_/.test(name)) return { kind: 'saucer', selectable: false, ignore: true };
  if (engineId === 'banquet.01') return { kind: 'table', selectable: false, ignore: false, label: '桌面' };
  if (engineId && engineId.startsWith('guest.')) return { kind: 'guest', selectable: false, ignore: false, label: '人物' };
  if (engineId && engineId.startsWith('seat.')) return { kind: 'seat', selectable: false, ignore: false, label: '坐席' };
  if (engineId && engineId.startsWith('badge.')) return { kind: 'badge', selectable: false, ignore: false, label: '工牌' };
  return { kind: 'occluder', selectable: false, ignore: false, label: name || '其他物体' };
}

/**
 * 将射线命中（近→远，可乱序传入）解析为候选交互目标：
 * - 碟子忽略（不派发事件也不阻挡）；
 * - 桌面/人物/坐席/工牌是实体遮挡，会截断更远候选；
 * - 玻璃钟（透明）与杯子均为可选候选，钟罩后方的杯子保留为次候选，支持切换目标。
 */
export function resolveHitStack(hitStack) {
  const hits = [...(hitStack || [])].sort((a, b) => (a.distance ?? 0) - (b.distance ?? 0));
  const candidates = [];
  const seen = new Set();
  let blocker = null;
  for (const hit of hits) {
    const cls = classifyHit(hit);
    if (cls.ignore) continue;
    if (cls.selectable) {
      // 同一节点的多个材质子网格会各产生一条命中；按 engineId 去重，保留最近命中。
      if (seen.has(hit.engineId)) continue;
      seen.add(hit.engineId);
      candidates.push({
        engineId: hit.engineId,
        kind: cls.kind,
        distance: hit.distance ?? 0,
        name: hit.name || '',
      });
      continue;
    }
    blocker = {
      engineId: hit.engineId || null,
      name: hit.name || '',
      kind: cls.kind,
      label: cls.label || cls.kind,
    };
    break;
  }
  return { candidates, blocker, blocked: candidates.length === 0 && !!blocker };
}

/* ----------------------------- 玻璃钟点击节流门 ----------------------------- */

/** 3D 玻璃钟两次独立点击的最小间隔（毫秒）：吸收快速双击，同时不影响稍后主动再敲。 */
export const BELL_RING_COOLDOWN_MS = 450;

/**
 * 3D 玻璃钟点击门：同时处理“请求仍在途”和“请求极快返回后的快速第二击”。
 * - begin(now) 返回 { accept, reason, token }；in-flight 或冷却期内拒绝；
 * - finish(ok, now, token) 结束一次点击；ok=false（校验/中止/网络异常）立即清除冷却，允许重试；
 * - 过期的 finish（例如撤销/复位触发 cancel 后）不会覆盖新状态；
 * - cancel() 用于撤销/跳转/重开/快照复位，绝不拦截规则自身连锁钟声或后续主动敲钟。
 */
export function createBellTriggerGate(opts = {}) {
  const cooldownMs = opts.cooldownMs ?? BELL_RING_COOLDOWN_MS;
  let busy = false;
  let lastAcceptedAt = -Infinity;
  let generation = 0;
  return {
    begin(now) {
      if (busy) return { accept: false, reason: 'in-flight', token: 0, cooldownMs };
      if (now - lastAcceptedAt < cooldownMs) return { accept: false, reason: 'double-click', token: 0, cooldownMs };
      busy = true;
      lastAcceptedAt = now;
      const token = ++generation;
      return { accept: true, reason: '', token, cooldownMs };
    },
    finish(ok, now = 0, token) {
      if (token !== undefined && token !== generation) return;
      busy = false;
      if (!ok) lastAcceptedAt = -Infinity;
    },
    cancel() {
      generation += 1;
      busy = false;
      lastAcceptedAt = -Infinity;
    },
    snapshot(now = 0) {
      return {
        busy,
        lastAcceptedAt: lastAcceptedAt === -Infinity ? null : lastAcceptedAt,
        cooldownMs,
        cooling: now - lastAcceptedAt < cooldownMs,
      };
    },
  };
}

export function pickFromHits(hitStack, lastPick = null) {
  const resolved = resolveHitStack(hitStack);
  const { candidates, blocker, blocked } = resolved;
  if (candidates.length === 0) {
    return {
      status: blocked ? 'blocked' : 'none',
      action: 'none',
      index: 0,
      total: 0,
      cycle: false,
      target: null,
      candidates,
      blocker,
      signature: '',
    };
  }
  const signature = candidates.map((c) => c.engineId).join('|');
  let index = 0;
  let cycle = false;
  if (lastPick && lastPick.signature === signature && candidates.length > 1) {
    index = (lastPick.index + 1) % candidates.length;
    cycle = true;
  }
  const target = candidates[index];
  return {
    status: 'pick',
    action: target.kind === 'bell' ? 'ring' : 'select',
    index,
    total: candidates.length,
    cycle,
    target,
    candidates,
    blocker,
    signature,
  };
}

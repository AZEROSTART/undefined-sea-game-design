/* 《谜向》第二阶段本地中文规则编辑器前端。
 * 纯原生 ES 模块，无构建、无第三方依赖；所有判定/预演/提交都调用本地 server.ts -> 真实引擎。 */

const TYPES = {
  Guest: '宾客', Seat: '席位', Cup: '杯子', Bell: '钟', Badge: '工牌',
  Reflection: '倒影', Operator: '操作者', Banquet: '宴会',
};
const IDENTITIES = {
  Guest: '宾客', MissingWarden: '失踪守界员', Autonomous: '自主者', Operator: '操作者', Nonexistent: '不存在者',
};
const EVENTS = {
  RoundStarted: '回合开始', BellRung: '钟响', ObserveStarted: '注视开始',
  RaiseSucceeded: '举杯成功', AllSeatedRaised: '全员举杯', Leave: '离席',
};
const EVENT_OPTIONS = [
  { value: '', label: '持续（无事件）' },
  { value: 'RoundStarted', label: '每当回合开始' },
  { value: 'BellRung', label: '每当钟响' },
  { value: 'ObserveStarted', label: '每当注视开始' },
  { value: 'RaiseSucceeded', label: '每当举杯成功' },
  { value: 'AllSeatedRaised', label: '每当全员举杯' },
  { value: 'Leave', label: '每当离席（任意）' },
  { value: 'Leave:legal', label: '每当合法离席' },
];
const ACTIONS = {
  Belong: '属于 / 不再属于', SeatAt: '入席 / 离开', Follow: '跟随 / 停止跟随', Face: '朝向',
  Display: '显示', Ring: '响起', Raise: '举起', Become: '成为 / 不再是',
};
const CONDITIONS = {
  Existence: '存在', Property: '属性', Relation: '关系', Count: '数量', Streak: '连续/累计',
};
const RELATIONS = {
  BelongsTo: '属于', SeatedAt: '入席于', CorrespondsTo: '对应', NearestTo: '最近于',
  Observes: '注视', Reflects: '映照',
};
const PROPERTIES = {
  identity: '身份', roundRingCount: '本轮钟响次数', totalRingCount: '累计钟响次数',
  raised: '已举杯', exists: '存在', retainedEvidenceType: '保留证据类型',
  isRetainedCupOwner: '是保留杯主人', ownerless: '无主',
};
const OPS = ['=', '≠', '>', '≥', '<', '≤', 'contains', 'notContains'];
const OP_LABELS = { '=': '=', '≠': '≠', '>': '>', '≥': '≥', '<': '<', '≤': '≤', contains: '包含', notContains: '不含' };
const EXPR_KINDS = [
  { value: 'self', label: '主体自己' },
  { value: 'const', label: '指定对象' },
  { value: 'binding', label: '绑定变量' },
  { value: 'eventTarget', label: '事件目标' },
  { value: 'corresponding', label: '对应对象' },
  { value: 'ownerOf', label: '的主人' },
  { value: 'ownedBy', label: '其拥有的对象' },
  { value: 'seatOf', label: '所在席位' },
  { value: 'occupantOf', label: '入席者' },
  { value: 'followTarget', label: '跟随目标' },
  { value: 'reflectTarget', label: '映照对象' },
  { value: 'focusTarget', label: '注视目标' },
  { value: 'nearestGuests', label: '最近宾客' },
  { value: 'ofType', label: '某一类型' },
];
const SEAT_REASONS = {
  Fulfilled: '已履约', LegalLeaveRecorded: '合法离席', EmptySeatNoLegalLeave: '无人入席，也还没有被允许离席',
  BlockedByConflict: '冲突未决', GuestNotEligible: '宾客资格无效', CupOwnerMismatch: '对应杯主人不符',
  NoRaiseRecord: '本轮尚无举杯记录', CupMissing: '缺少对应杯',
};
const FIRE_REASONS = {
  TargetMissing: '目标缺失', NotCurrentOwner: '当前不是该主人', NotSeated: '未入席', DifferentSeat: '不在目标席',
  AlreadySeatedElsewhere: '主体已在别席入席', SeatOccupied: '目标席位已被占', GuestNotEligible: '宾客资格不符',
  NonexistentCannotSeat: '不存在者不能入席', MissingGuestIdentity: '缺少当前宾客身份', NotCorrespondingCup: '不是该席对应杯',
  DoesNotOwnCup: '不拥有该杯', TargetProtected: '宴会/目标受保护', TargetNotSeat: '目标不是席位', TargetNotCup: '目标不是杯子',
  NotCurrentFollowTarget: '当前未跟随该目标', InvalidDisplaySubject: '显示主体不合法', InvalidFaceSubject: '主体不具朝向能力',
  InvalidBelongSubject: '属于主体不合法', SubjectNotBell: '主体不是钟', SubjectMissing: '主体不存在', MissingIdentity: '缺少身份',
  ConditionsNotSatisfied: '条件不满足', Exception: '被例外排除', AlreadyTriggered: '持续规则已触发（锁）', NoSubjectMatch: '没有匹配主体',
  UnsupportedAction: '动作不受支持',
};
const OUTCOME_LABELS = {
  accepted: '成功', rejected: '被拒', noop: '同值收敛', ambiguous: '目标并列越界', skipped: '跳过',
};
const STATUS_LABELS = { open: '未开轮', draft: '草稿', active: '已生效' };

/* ----------------------------- 工具 ----------------------------- */

const $ = (id) => document.getElementById(id);
const clone = (v) => (v === undefined ? undefined : JSON.parse(JSON.stringify(v)));

function h(tag, attrs = {}, ...children) {
  const el = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs || {})) {
    if (v === undefined || v === null || v === false) continue;
    if (k === 'class') el.className = v;
    else if (k === 'dataset') Object.assign(el.dataset, v);
    else if (k === 'onclick') el.addEventListener('click', v);
    else if (k === 'onchange') el.addEventListener('change', v);
    else if (k === 'oninput') el.addEventListener('input', v);
    else if (k === 'onkeydown') el.addEventListener('keydown', v);
    else if (k === 'value') el.value = String(v);
    else if (k === 'checked') el.checked = !!v;
    else if (k === 'disabled') {
      if (v) el.disabled = true;
    } else if (k === 'title') el.title = v;
    else if (k === 'text') el.textContent = String(v);
    else el.setAttribute(k, String(v));
  }
  const append = (child) => {
    if (child === null || child === undefined || child === false) return;
    if (Array.isArray(child)) child.forEach(append);
    else if (child instanceof Node) el.appendChild(child);
    else el.appendChild(document.createTextNode(String(child)));
  };
  children.forEach(append);
  return el;
}

function selectEl(value, options, onChange, attrs = {}) {
  const sel = h('select', attrs);
  for (const opt of options) {
    const o = h('option', {
      value: opt.value,
      disabled: !!opt.disabled,
      title: opt.title,
      text: opt.label,
    });
    sel.appendChild(o);
  }
  sel.value = value ?? '';
  if (attrs.onchange) sel.addEventListener('change', attrs.onchange);
  if (!attrs.onchange) sel.addEventListener('change', () => onChange(sel.value));
  return sel;
}

function inputEl(type, value, onChange, attrs = {}) {
  const inp = h('input', { ...attrs, type, value });
  inp.addEventListener('change', () => onChange(inp.value));
  return inp;
}

function checkEl(checked, onChange, attrs = {}) {
  const inp = h('input', { ...attrs, type: 'checkbox', checked });
  inp.addEventListener('change', () => onChange(inp.checked));
  return inp;
}

function canon(v) {
  if (Array.isArray(v)) return v.map(canon);
  if (v && typeof v === 'object') {
    const out = {};
    for (const k of Object.keys(v).sort()) {
      if (v[k] !== undefined) out[k] = canon(v[k]);
    }
    return out;
  }
  return v;
}

async function api(path, body) {
  const init = body === undefined
    ? { method: 'GET' }
    : { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) };
  const res = await fetch(path, init);
  const data = await res.json();
  if (!res.ok && data.ok !== false) throw new Error(data.message || data.error || `HTTP ${res.status}`);
  return data;
}

/* ----------------------------- 规则模型转换 ----------------------------- */

let ruleSeq = 0;
function newRuleId(slotIdx) {
  ruleSeq += 1;
  return `u.s${slotIdx + 1}.${Date.now().toString(36)}.${ruleSeq}`;
}

function defaultTargetExpr() {
  return { kind: 'corresponding', of: { kind: 'seatOf', of: { kind: 'self' } }, targetType: 'Cup' };
}

function newBaselineModel(slotIdx) {
  return {
    id: newRuleId(slotIdx),
    trigger: { event: 'BellRung' },
    subject: { kind: 'type', type: '', identity: 'Guest', alsoIdentity: '', excludeIdentity: '', seated: 'seated', id: '' },
    conditions: [],
    exception: null,
    action: { kind: 'Raise', polarity: 'add', target: defaultTargetExpr(), identity: 'Guest' },
  };
}

function defaultExpr(kind, prev) {
  switch (kind) {
    case 'self': return { kind: 'self' };
    case 'const': return { kind: 'const', id: 'seat.01' };
    case 'binding': return { kind: 'binding', name: 'seat', targetType: 'Seat' };
    case 'eventTarget': return { kind: 'event', field: 'targetId' };
    case 'corresponding': return { kind: 'corresponding', of: { kind: 'self' }, targetType: 'Cup' };
    case 'ofType': return { kind: 'ofType', type: 'Cup' };
    case 'ownerOf': case 'ownedBy': case 'seatOf': case 'occupantOf':
    case 'followTarget': case 'reflectTarget': case 'focusTarget': case 'nearestGuests':
      return { kind, of: { kind: 'self' } };
    default:
      return { kind: 'self' };
  }
}

function cleanExpr(e) {
  if (!e || typeof e !== 'object') return { kind: 'self' };
  if (e.kind === 'token') return { kind: 'token', value: e.value || 'Blank' };
  if (e.kind === 'self') return { kind: 'self' };
  if (e.kind === 'const') return { kind: 'const', id: e.id || 'seat.01' };
  if (e.kind === 'event') return { kind: 'event', field: e.field || 'targetId' };
  if (e.kind === 'ofType') return { kind: 'ofType', type: e.type || 'Cup' };
  if (e.kind === 'binding') {
    const out = { kind: 'binding', name: e.name || 'v' };
    if (e.targetType) out.targetType = e.targetType;
    if (Array.isArray(e.filters) && e.filters.length) out.filters = clone(e.filters);
    return out;
  }
  if (e.kind === 'corresponding') {
    return { kind: 'corresponding', of: cleanExpr(e.of), targetType: e.targetType || 'Seat' };
  }
  return { kind: e.kind, of: cleanExpr(e.of) };
}

function cleanCondition(c) {
  if (!c) return null;
  if (c.kind === 'Existence') return { kind: 'Existence', target: cleanExpr(c.target), exists: !!c.exists };
  if (c.kind === 'Property') {
    let value = c.value;
    if (c.property === 'identity' && Array.isArray(c.value)) {
      value = [...new Set(c.value.map(String))].sort();
    }
    return { kind: 'Property', target: cleanExpr(c.target), property: c.property, op: c.op, value };
  }
  if (c.kind === 'Count') {
    return { kind: 'Count', set: cleanExpr(c.set), op: c.op, value: Number(c.value) || 0 };
  }
  if (c.kind === 'Relation') {
    return { kind: 'Relation', relation: c.relation, left: cleanExpr(c.left), right: cleanExpr(c.right) };
  }
  if (c.kind === 'Streak') {
    return { kind: 'Streak', event: c.event, mode: c.mode, op: c.op, value: Number(c.value) || 0 };
  }
  return clone(c);
}

function cleanSubject(s) {
  if (!s) return { kind: 'type', type: 'Cup' };
  if (s.kind === 'id') return { kind: 'id', id: s.id || '' };
  if (s.kind === 'type') {
    const out = { kind: 'type' };
    if (s.type) out.type = s.type;
    if (s.identity) out.identity = s.identity;
    if (s.alsoIdentity) out.alsoIdentity = s.alsoIdentity;
    if (s.excludeIdentity) out.excludeIdentity = s.excludeIdentity;
    if (s.seated) out.seated = s.seated;
    return out;
  }
  return clone(s.raw || s);
}

const REMOVABLE_ACTIONS = new Set(['Belong', 'SeatAt', 'Follow', 'Become']);

function modelToRule(model) {
  if (!model) return null;
  const subject = cleanSubject(model.subject);
  const action = { kind: model.action.kind };
  if (REMOVABLE_ACTIONS.has(action.kind)) action.polarity = model.action.polarity === 'remove' ? 'remove' : 'add';
  else action.polarity = 'add';
  if (action.kind === 'Become') {
    action.identity = model.action.identity || 'Guest';
  } else if (action.kind === 'Ring') {
    // 无参数
  } else if (action.kind === 'Display' && model.action.target && model.action.target.kind === 'token') {
    action.target = { kind: 'token', value: model.action.target.value || 'Blank' };
  } else {
    action.target = cleanExpr(model.action.target);
  }
  const rule = {
    id: model.id,
    ownerKind: 'player',
    subject,
    conditions: (model.conditions || []).filter(Boolean).map(cleanCondition),
    action,
  };
  if (model.trigger) {
    rule.trigger = model.trigger.event === 'Leave' && model.trigger.legal === true
      ? { event: 'Leave', legal: true }
      : { event: model.trigger.event };
  }
  if (model.exception) rule.exception = cleanCondition(model.exception);
  return rule;
}

function ruleToModel(rule) {
  if (!rule) return null;
  const rawSubj = rule.subject || { kind: 'type', type: 'Cup' };
  const subject = {
    kind: rawSubj.kind,
    type: rawSubj.type || '',
    identity: rawSubj.identity || '',
    alsoIdentity: rawSubj.alsoIdentity || '',
    excludeIdentity: rawSubj.excludeIdentity || '',
    seated: rawSubj.seated || '',
    id: rawSubj.id || '',
  };
  if (rawSubj.kind !== 'type' && rawSubj.kind !== 'id') subject.raw = clone(rawSubj);
  let trigger = null;
  if (rule.trigger) {
    trigger = rule.trigger.event === 'Leave' && rule.trigger.legal === true
      ? { event: 'Leave', legal: true }
      : { event: rule.trigger.event };
  }
  const act = rule.action || { kind: 'Raise' };
  let target = null;
  if (act.target) target = clone(act.target);
  const action = {
    kind: act.kind,
    polarity: act.polarity || 'add',
    target,
    identity: act.identity || 'Guest',
  };
  return {
    id: rule.id,
    trigger,
    subject,
    conditions: clone(rule.conditions || []),
    exception: rule.exception ? clone(rule.exception) : null,
    action,
  };
}

function defaultActionFor(kind) {
  switch (kind) {
    case 'Raise': return { kind, polarity: 'add', target: defaultTargetExpr(), identity: 'Guest' };
    case 'SeatAt': return { kind, polarity: 'add', target: { kind: 'const', id: 'seat.06' }, identity: '' };
    case 'Belong': return { kind, polarity: 'add', target: { kind: 'const', id: 'seat.06' }, identity: '' };
    case 'Follow': return { kind, polarity: 'add', target: { kind: 'const', id: 'seat.06' }, identity: '' };
    case 'Face': return { kind, polarity: 'add', target: { kind: 'const', id: 'seat.06' }, identity: '' };
    case 'Display': return { kind, polarity: 'add', target: { kind: 'token', value: 'Blank' }, identity: '' };
    case 'Ring': return { kind, polarity: 'add', target: null, identity: '' };
    case 'Become': return { kind, polarity: 'add', target: null, identity: 'Guest' };
    default: return { kind, polarity: 'add', target: { kind: 'self' }, identity: '' };
  }
}

function defaultCondition(kind) {
  switch (kind) {
    case 'Existence': return { kind, target: { kind: 'self' }, exists: false };
    case 'Property': return { kind, target: { kind: 'self' }, property: 'identity', op: 'contains', value: 'Guest' };
    case 'Relation': return { kind, relation: 'CorrespondsTo', left: { kind: 'self' }, right: { kind: 'binding', name: 'seat', targetType: 'Seat' } };
    case 'Count': return { kind, set: { kind: 'ofType', type: 'Cup' }, op: '=', value: 1 };
    case 'Streak': return { kind, event: 'BellRung', mode: 'consecutive', op: '≥', value: 1 };
    default: return { kind: 'Existence', target: { kind: 'self' }, exists: false };
  }
}

/* ----------------------------- 可读句子 ----------------------------- */

function exprDesc(e) {
  if (!e || typeof e !== 'object') return '（空）';
  if (e.kind === 'token') return `文字令牌「${e.value === 'OperatorName' ? '操作者名' : '空白'}」`;
  switch (e.kind) {
    case 'self': return '主体';
    case 'const': return e.id || '（未选对象）';
    case 'binding': {
      let s = `变量「${e.name || 'v'}」`;
      if (e.targetType) s += `（${TYPES[e.targetType] || e.targetType}）`;
      if (e.filters && e.filters[0]) s += `[${filterLabel(e.filters[0])}]`;
      return s;
    }
    case 'event': return `事件.${({ targetId: '目标', subjectId: '主体', guestId: '宾客', seatId: '席位', cupId: '杯', observerId: '观察者' })[e.field] || e.field}`;
    case 'ofType': return `任意${TYPES[e.type] || e.type}`;
    case 'corresponding': return `${exprDesc(e.of)}的对应${TYPES[e.targetType] || e.targetType}`;
    case 'ownerOf': return `${exprDesc(e.of)}的主人`;
    case 'ownedBy': return `${exprDesc(e.of)}拥有的对象`;
    case 'seatOf': return `${exprDesc(e.of)}的席位`;
    case 'occupantOf': return `${exprDesc(e.of)}的入席者`;
    case 'followTarget': return `${exprDesc(e.of)}的跟随目标`;
    case 'reflectTarget': return `${exprDesc(e.of)}的映照对象`;
    case 'focusTarget': return `${exprDesc(e.of)}的注视目标`;
    case 'nearestGuests': return `最近于${exprDesc(e.of)}的宾客`;
    default: return e.kind || '？';
  }
}

function conditionDesc(c) {
  if (!c) return '';
  if (c.kind === 'Existence') return `${exprDesc(c.target)}${c.exists ? '存在' : '不存在'}`;
  if (c.kind === 'Property') {
    if (c.property === 'identity') {
      if (c.op === 'contains' || c.op === 'notContains') {
        const name = IDENTITIES[c.value] || c.value;
        return `${exprDesc(c.target)} ${c.op === 'contains' ? '拥有' : '不拥有'}身份「${name}」`;
      }
      const tokens = Array.isArray(c.value) ? [...new Set(c.value)].sort() : (c.value ? [c.value] : []);
      const text = tokens.length ? `{${tokens.map((v) => IDENTITIES[v] || v).join('、')}}` : '空集合';
      return `${exprDesc(c.target)}的身份集合 ${c.op} ${text}`;
    }
    const val = String(c.value);
    return `${exprDesc(c.target)}.${PROPERTIES[c.property] || c.property} ${OP_LABELS[c.op] || c.op} ${val}`;
  }
  if (c.kind === 'Count') return `数量(${exprDesc(c.set)}) ${OP_LABELS[c.op] || c.op} ${c.value}`;
  if (c.kind === 'Relation') return `${exprDesc(c.left)} ${RELATIONS[c.relation] || c.relation} ${exprDesc(c.right)}`;
  if (c.kind === 'Streak') return `${EVENTS[c.event] || c.event} ${c.mode === 'consecutive' ? '连续' : '累计'}次数 ${OP_LABELS[c.op] || c.op} ${c.value}`;
  return c.kind;
}

function subjectDesc(s) {
  if (!s) return '（未选主体）';
  if (s.kind === 'id') return s.id || '（未选对象）';
  if (s.kind !== 'type') return '高级主体';
  // 常见宾客筛选写成短句：宾客 / 已入席宾客 / 未入席宾客
  if (!s.type && s.identity === 'Guest' && !s.alsoIdentity && !s.excludeIdentity) {
    if (s.seated === 'seated') return '已入席宾客';
    if (s.seated === 'unseated') return '未入席宾客';
    return '宾客';
  }
  if (!s.type && s.identity === 'Guest' && s.alsoIdentity && !s.excludeIdentity) {
    return `身份含宾客且含${IDENTITIES[s.alsoIdentity] || s.alsoIdentity}的对象`;
  }
  const bits = [];
  if (s.type) bits.push(TYPES[s.type] || s.type);
  else bits.push('任意对象');
  if (s.identity) bits.push(`身份含${IDENTITIES[s.identity] || s.identity}`);
  if (s.alsoIdentity) bits.push(`且含${IDENTITIES[s.alsoIdentity] || s.alsoIdentity}`);
  if (s.excludeIdentity) bits.push(`不含${IDENTITIES[s.excludeIdentity] || s.excludeIdentity}`);
  if (s.seated) bits.push(s.seated === 'seated' ? '已入席' : '未入席');
  return bits.join(' ');
}

function actionDesc(a) {
  if (!a) return '';
  const p = a.polarity === 'remove';
  switch (a.kind) {
    case 'Belong': return `主体 ${p ? '不再属于' : '属于'} ${exprDesc(a.target)}`;
    case 'SeatAt': return `主体 ${p ? '离开' : '入席'} ${exprDesc(a.target)}`;
    case 'Follow': return `主体 ${p ? '停止跟随' : '跟随'} ${exprDesc(a.target)}`;
    case 'Face': return `主体 朝向 ${exprDesc(a.target)}`;
    case 'Display': return `主体 显示 ${a.target && a.target.kind === 'token' ? exprDesc(a.target) : exprDesc(a.target)}`;
    case 'Ring': return '主体 响起';
    case 'Raise': return `主体 举起 ${exprDesc(a.target)}`;
    case 'Become': return `主体 ${p ? '不再是' : '成为'} ${IDENTITIES[a.identity] || a.identity || '（未选身份）'}`;
    default: return a.kind;
  }
}

function describeRule(model) {
  if (!model) return '';
  const parts = [];
  if (model.trigger) {
    const t = model.trigger;
    const label = t.event === 'Leave' && t.legal === true ? EVENTS.Leave + '（合法）' : (EVENTS[t.event] || t.event);
    parts.push(`每${t.event === 'RoundStarted' ? '当回合开始' : t.event === 'BellRung' ? '当钟响' : '当' + label}`);
  } else {
    parts.push('持续条件');
  }
  if (model.conditions && model.conditions.length) {
    parts.push('若 ' + model.conditions.map(conditionDesc).join(' 且 '));
  }
  parts.push(subjectDesc(model.subject));
  parts.push(actionDesc(model.action));
  let text = parts.join('，') + '。';
  if (model.exception) text = text.replace(/。$/, `；例外：${conditionDesc(model.exception)}。`);
  return text;
}

function triggerText(trigger) {
  if (!trigger) return '持续条件';
  if (trigger.event === 'Leave' && trigger.legal === true) return '合法离席';
  return EVENTS[trigger.event] || trigger.event;
}

/* ----------------------------- 全局状态 ----------------------------- */

let state = null;
let draft = [null, null, null, null];
let copyGuards = [false, false, false, false];
let copySourceKeys = [null, null, null, null];
let preview = null;
let previewSeq = 0;
let previewTimer = null;
let previewBusy = false;
let previewKindUsed = 'ring';
let viewMode = 'effective'; // effective | preview
let uiMode = 'play'; // play | studio
let playHintLevel = 1;
let playCausalOpen = false;
let playContinued = false;
let playDiscoveryOpen = false;
let playDiscoveryRevealed = new Map(); // 路线 ID -> 已查看的追加线索层数（0..2）
let playDiscoveryLockNote = new Set(); // 点了“再看一点”但线索尚未随探索解锁的路线
let playDiscoveryFreshIds = new Set();
let playDiscoveryFreshHintIds = new Set();
let lastSeenHintsUnlocked = new Map();
let lastSeenDiscoveryIds = new Set();
let playDiscoveryInitialized = false;
let lastPlayStageId = null;
let selectedStep = null;
let lastNotice = null; // { type, text }
let evidenceNote = null; // { type, text }
let lastEvidenceActionAt = 0;

/* ----------------------------- 第四阶段：实时 3D 控制器 ----------------------------- */
let threeD = null;
let threeDInitPromise = null;
let ringInFlight = false; // 真实敲钟/静默请求在途保护（与 3D 玻璃钟双击冷却互补）

const MAX_CONDITIONS = 2;

/* ----------------------------- 表达式/条件渲染 ----------------------------- */

function filterValue(filters) {
  if (!Array.isArray(filters) || filters.length === 0) return '';
  const f = filters[0];
  if (!f) return '';
  if (f.kind === 'EmptySeat') return 'EmptySeat';
  if (f.kind === 'Seated') return 'Seated';
  if (f.kind === 'Unseated') return 'Unseated';
  if (f.kind === 'HasIdentity') return `HasIdentity:${f.identity}`;
  if (f.kind === 'NotIdentity') return `NotIdentity:${f.identity}`;
  return '';
}
function filterFromValue(v) {
  if (!v) return undefined;
  if (v === 'EmptySeat' || v === 'Seated' || v === 'Unseated') return [{ kind: v }];
  const [kind, identity] = v.split(':');
  if ((kind === 'HasIdentity' || kind === 'NotIdentity') && identity) return [{ kind, identity }];
  return undefined;
}
function filterLabel(f) {
  if (!f) return '';
  switch (f.kind) {
    case 'EmptySeat': return '空席';
    case 'Seated': return '已入席';
    case 'Unseated': return '未入席';
    case 'HasIdentity': return `身份含${IDENTITIES[f.identity] || f.identity}`;
    case 'NotIdentity': return `身份不含${IDENTITIES[f.identity] || f.identity}`;
    default: return f.kind;
  }
}

function objectOptions(world) {
  const objs = world && world.objects ? world.objects : {};
  return Object.keys(objs).sort().map((id) => {
    const obj = objs[id];
    if (id === 'banquet.01' || obj.type === 'Banquet') {
      return { value: id, label: `${id} · 宴会（受保护，禁用）`, disabled: true, title: '宴会/完成度是受保护目标，不能被普通动作直接改写或作为主体' };
    }
    return { value: id, label: `${id} · ${TYPES[obj.type] || obj.type}` };
  });
}

function renderExprEditor(expr, onChange, opts = {}) {
  const e = expr || { kind: 'self' };
  const world = state.current.world;
  const shell = h('div', { class: `expr-shell${opts.inline ? ' inline' : ''}` });
  const kindValue = e.kind === 'event' ? 'eventTarget' : e.kind;
  const kindSel = selectEl(
    kindValue,
    EXPR_KINDS,
    (v) => onChange(defaultExpr(v, e)),
    { title: '选择对象引用/目标词块', 'aria-label': opts.label || '目标表达式' },
  );
  shell.appendChild(kindSel);

  if (e.kind === 'const') {
    shell.appendChild(selectEl(e.id || 'seat.01', objectOptions(world), (v) => onChange({ kind: 'const', id: v }), {
      title: '目标对象筛选：宴会/完成度受保护，已禁用',
      'aria-label': '指定对象',
    }));
  } else if (e.kind === 'binding') {
    shell.appendChild(inputEl('text', e.name || 'v', (v) => onChange({ ...clone(e), name: v || 'v' }), {
      placeholder: '变量名', title: '绑定变量名', 'aria-label': '绑定变量名', style: 'width:74px',
    }));
    const typeOptions = [{ value: '', label: '不限类型' }, ...Object.keys(TYPES).filter((t) => t !== 'Banquet').map((t) => ({ value: t, label: TYPES[t] }))];
    shell.appendChild(selectEl(e.targetType || '', typeOptions, (v) => onChange({ ...clone(e), targetType: v || undefined }), {
      title: '绑定变量目标类型', 'aria-label': '绑定变量类型',
    }));
    const fv = filterValue(e.filters);
    shell.appendChild(selectEl(fv, [
      { value: '', label: '无过滤' },
      { value: 'EmptySeat', label: '空席' },
      { value: 'Seated', label: '已入席' },
      { value: 'Unseated', label: '未入席' },
      { value: 'HasIdentity:Guest', label: '身份含宾客' },
      { value: 'NotIdentity:Guest', label: '身份不含宾客' },
    ], (v) => {
      const next = { ...clone(e) };
      const filters = filterFromValue(v);
      if (filters) next.filters = filters; else delete next.filters;
      onChange(next);
    }, { title: '绑定过滤条件', 'aria-label': '绑定过滤' }));
  } else if (e.kind === 'event') {
    shell.appendChild(selectEl(e.field || 'targetId', [
      { value: 'targetId', label: '事件.目标' },
      { value: 'subjectId', label: '事件.主体' },
      { value: 'guestId', label: '事件.宾客' },
      { value: 'seatId', label: '事件.席位' },
      { value: 'cupId', label: '事件.杯' },
    ], (v) => onChange({ kind: 'event', field: v }), { title: '事件参数', 'aria-label': '事件字段' }));
  } else if (e.kind === 'ofType') {
    shell.appendChild(selectEl(e.type || 'Cup', Object.keys(TYPES).filter((t) => t !== 'Banquet').map((t) => ({ value: t, label: TYPES[t] })), (v) => onChange({ kind: 'ofType', type: v }), {
      title: '对象类型筛选', 'aria-label': '对象类型',
    }));
  } else if (e.kind === 'corresponding') {
    shell.appendChild(selectEl(e.targetType || 'Cup', Object.keys(TYPES).filter((t) => t !== 'Banquet').map((t) => ({ value: t, label: `对应${TYPES[t]}` })), (v) => onChange({ ...clone(e), targetType: v }), {
      title: '对应关系的终点类型', 'aria-label': '对应终点类型',
    }));
    shell.appendChild(h('div', { class: 'expr-nested' },
      h('span', { class: 'small-note' }, '谁的对应：'),
      renderExprEditor(e.of || { kind: 'self' }, (sub) => onChange({ ...clone(e), of: sub }), { inline: true }),
    ));
  } else if (e.kind !== 'self' && e.kind !== 'token') {
    shell.appendChild(h('div', { class: 'expr-nested' },
      h('span', { class: 'small-note' }, '作用于：'),
      renderExprEditor(e.of || { kind: 'self' }, (sub) => onChange({ ...clone(e), of: sub }), { inline: true }),
    ));
  }
  return shell;
}

function propertyValueControl(cond, onChange) {
  const prop = cond.property;
  if (prop === 'identity') {
    if (cond.op === 'contains' || cond.op === 'notContains') {
      const opts = Object.keys(IDENTITIES).map((v) => ({ value: v, label: IDENTITIES[v] }));
      return selectEl(String(cond.value), opts, (v) => onChange({ ...clone(cond), value: v }), {
        title: '单身份检查：拥有/不拥有某个受控身份令牌', 'aria-label': '身份比较值',
      });
    }
    // 身份集合 = / ≠：多选身份令牌；顺序无关，空选=空集合；旧单令牌草稿显示为选中一项
    const raw = Array.isArray(cond.value) ? cond.value : (cond.value ? [cond.value] : []);
    const selected = new Set(raw.filter((v) => Object.prototype.hasOwnProperty.call(IDENTITIES, v)));
    const group = h('div', { class: 'cond-set', title: '身份集合相等/不等：勾选任意个身份令牌；集合比较与顺序无关；空选表示空集合' });
    for (const [id, label] of Object.entries(IDENTITIES)) {
      const cb = checkEl(selected.has(id), (checked) => {
        const next = new Set(selected);
        if (checked) next.add(id); else next.delete(id);
        onChange({ ...clone(cond), value: [...next].sort() });
      }, { 'aria-label': `身份集合包含${label}` });
      group.appendChild(h('label', { class: 'cond-set-item' }, cb, h('span', {}, label)));
    }
    return group;
  }
  if (prop === 'retainedEvidenceType') {
    return selectEl(String(cond.value), [{ value: 'Ownerless', label: '无主（Ownerless）' }], (v) => onChange({ ...clone(cond), value: v }), {
      title: '保留证据类型（首关仅 Ownerless）', 'aria-label': '证据类型',
    });
  }
  if (['raised', 'exists', 'ownerless', 'isRetainedCupOwner'].includes(prop)) {
    return selectEl(String(!!cond.value), [{ value: 'true', label: '真' }, { value: 'false', label: '假' }], (v) => onChange({ ...clone(cond), value: v === 'true' }), {
      title: '布尔值', 'aria-label': '布尔值',
    });
  }
  return inputEl('number', cond.value, (v) => onChange({ ...clone(cond), value: Number(v) || 0 }), {
    min: 0, step: 1, style: 'width:74px', title: '数值（0–8 或内部计数）', 'aria-label': '数值',
  });
}

function propertyOpOptions(property) {
  if (property === 'identity') {
    return [
      { value: 'contains', label: '拥有（含）' },
      { value: 'notContains', label: '不拥有（不含）' },
      { value: '=', label: '身份集合 =' },
      { value: '≠', label: '身份集合 ≠' },
    ];
  }
  if (property === 'retainedEvidenceType') return ['=', '≠'].map((v) => ({ value: v, label: OP_LABELS[v] }));
  if (['raised', 'exists', 'ownerless', 'isRetainedCupOwner'].includes(property)) return ['=', '≠'].map((v) => ({ value: v, label: OP_LABELS[v] }));
  return ['=', '≠', '>', '≥', '<', '≤'].map((v) => ({ value: v, label: OP_LABELS[v] }));
}

function defaultProperty(property) {
  if (property === 'identity') return { property, op: 'contains', value: 'Guest' };
  if (property === 'retainedEvidenceType') return { property, op: '=', value: 'Ownerless' };
  if (['raised', 'exists', 'ownerless', 'isRetainedCupOwner'].includes(property)) return { property, op: '=', value: true };
  return { property, op: '≥', value: 1 };
}

function renderConditionEditor(cond, onChange, opts = {}) {
  const box = h('div', { class: `cond-box${opts.isException ? ' exception' : ''}` });
  const head = h('div', { class: 'cond-head' },
    h('span', {}, opts.isException ? '例外条件（最多 1 个）' : `条件 ${opts.index !== undefined ? opts.index + 1 : ''}`),
    h('button', {
      class: 'btn btn-tiny btn-ghost', type: 'button', title: opts.isException ? '移除例外' : '移除该条件',
      onclick: () => onChange(null),
    }, '移除'),
  );
  box.appendChild(head);
  const line = h('div', { class: 'cond-line' });
  line.appendChild(selectEl(cond.kind, Object.entries(CONDITIONS).map(([value, label]) => ({ value, label })), (v) => onChange(defaultCondition(v)), {
    title: opts.isException ? '例外条件类型' : '条件类型（且）', 'aria-label': opts.isException ? '例外类型' : '条件类型',
  }));
  if (cond.kind === 'Existence') {
    line.appendChild(h('span', { class: 'small-note' }, '对象'));
    line.appendChild(renderExprEditor(cond.target, (e) => onChange({ ...clone(cond), target: e }), { inline: true, label: '存在条件对象' }));
    line.appendChild(selectEl(String(!!cond.exists), [{ value: 'true', label: '存在' }, { value: 'false', label: '不存在' }], (v) => onChange({ ...clone(cond), exists: v === 'true' }), {
      title: '存在性判定', 'aria-label': '存在或不存在',
    }));
  } else if (cond.kind === 'Property') {
    line.appendChild(h('span', { class: 'small-note' }, '对象'));
    line.appendChild(renderExprEditor(cond.target, (e) => onChange({ ...clone(cond), target: e }), { inline: true, label: '属性条件对象' }));
    line.appendChild(selectEl(cond.property, Object.entries(PROPERTIES).map(([value, label]) => ({ value, label })), (v) => {
      const next = clone(cond);
      Object.assign(next, defaultProperty(v));
      onChange(next);
    }, { title: '属性名', 'aria-label': '属性名' }));
    line.appendChild(selectEl(cond.op, propertyOpOptions(cond.property), (v) => {
      const next = clone(cond);
      next.op = v;
      if (next.property === 'identity') {
        if ((v === '=' || v === '≠') && !Array.isArray(next.value)) {
          next.value = typeof next.value === 'string' && next.value ? [next.value] : [];
        } else if ((v === 'contains' || v === 'notContains') && Array.isArray(next.value)) {
          next.value = next.value[0] || 'Guest';
        }
      }
      onChange(next);
    }, { title: '比较运算符；身份单值检查请用“拥有/不拥有”，集合检查用“身份集合 =/≠”', 'aria-label': '比较运算' }));
    line.appendChild(propertyValueControl(cond, onChange));
  } else if (cond.kind === 'Relation') {
    line.appendChild(h('span', { class: 'small-note' }, '左'));
    line.appendChild(renderExprEditor(cond.left, (e) => onChange({ ...clone(cond), left: e }), { inline: true, label: '关系左侧' }));
    line.appendChild(selectEl(cond.relation, Object.entries(RELATIONS).map(([value, label]) => ({ value, label })), (v) => onChange({ ...clone(cond), relation: v }), {
      title: '关系类型', 'aria-label': '关系类型',
    }));
    line.appendChild(h('span', { class: 'small-note' }, '右'));
    line.appendChild(renderExprEditor(cond.right, (e) => onChange({ ...clone(cond), right: e }), { inline: true, label: '关系右侧' }));
  } else if (cond.kind === 'Count') {
    line.appendChild(h('span', { class: 'small-note' }, '对象集合'));
    line.appendChild(renderExprEditor(cond.set, (e) => onChange({ ...clone(cond), set: e }), { inline: true, label: '数量集合' }));
    line.appendChild(selectEl(cond.op, ['=', '≠', '>', '≥', '<', '≤'].map((v) => ({ value: v, label: OP_LABELS[v] })), (v) => onChange({ ...clone(cond), op: v }), { title: '数量比较', 'aria-label': '数量比较' }));
    line.appendChild(inputEl('number', cond.value, (v) => onChange({ ...clone(cond), value: Number(v) || 0 }), { min: 0, step: 1, style: 'width:70px', 'aria-label': '数量值' }));
  } else if (cond.kind === 'Streak') {
    line.appendChild(h('span', { class: 'small-note' }, '事件'));
    line.appendChild(selectEl(cond.event, Object.entries(EVENTS).map(([value, label]) => ({ value, label })), (v) => onChange({ ...clone(cond), event: v }), { title: '连续/累计事件', 'aria-label': '连续事件' }));
    line.appendChild(selectEl(cond.mode, [{ value: 'consecutive', label: '连续' }, { value: 'cumulative', label: '累计' }], (v) => onChange({ ...clone(cond), mode: v }), { title: '连续或累计', 'aria-label': '连续或累计' }));
    line.appendChild(selectEl(cond.op, ['≥', '=', '>', '≤', '<'].map((v) => ({ value: v, label: OP_LABELS[v] })), (v) => onChange({ ...clone(cond), op: v }), { title: '次数比较', 'aria-label': '次数比较' }));
    line.appendChild(inputEl('number', cond.value, (v) => onChange({ ...clone(cond), value: Number(v) || 0 }), { min: 0, step: 1, style: 'width:70px', 'aria-label': '次数值' }));
  }
  box.appendChild(line);
  return box;
}

/* ----------------------------- 槽位编辑器 ----------------------------- */

function readCheckbox(id) {
  const el = $(id);
  return !!(el && el.checked);
}

function effectiveGrants() {
  if (readCheckbox('chk-unlock') && !state.current.unlocks.includes('become:Nonexistent')) return ['become:Nonexistent'];
  return [];
}
function effectiveActivateGray() {
  if (readCheckbox('chk-ruling-gray')) return ['gray.L', 'gray.N'];
  return [];
}

function ensureSlotModel(slotIdx) {
  if (!draft[slotIdx]) draft[slotIdx] = newBaselineModel(slotIdx);
  return draft[slotIdx];
}

function ruleBodyKey(model) {
  if (!model) return null;
  const r = modelToRule(model);
  delete r.id;
  return JSON.stringify(canon(r));
}

function refreshCopyGuard(slotIdx) {
  copyGuards[slotIdx] = copySourceKeys[slotIdx] !== null && ruleBodyKey(draft[slotIdx]) === copySourceKeys[slotIdx];
}

function mutateSlot(slotIdx, fn) {
  const model = ensureSlotModel(slotIdx);
  fn(model);
  if (copySourceKeys[slotIdx] !== null) refreshCopyGuard(slotIdx);
  else copyGuards[slotIdx] = false;
  renderEditor();
  updateDirtyIndicators();
  schedulePreview({ previewView: true });
}

function slotErrors(slotIdx) {
  if (!preview || preview.ok || preview.phase !== 'validation') return [];
  const model = draft[slotIdx];
  return (preview.errors || []).filter((e) =>
    (model && e.ruleId && e.ruleId === model.id) ||
    e.path === `rules[${slotIdx}]` ||
    (model && typeof e.path === 'string' && e.path.startsWith(`rules[${slotIdx}].`)),
  );
}

function renderSubjectEditor(model, slotIdx, onChange) {
  const wrap = h('div', { class: 'block-body' });
  const sub = model.subject;
  if (sub.kind !== 'type' && sub.kind !== 'id') {
    wrap.appendChild(h('span', { class: 'small-note' }, `高级主体（只读）：${JSON.stringify(sub.raw || sub)}`));
    wrap.appendChild(h('button', { type: 'button', class: 'btn btn-tiny btn-ghost', onclick: () => onChange({ kind: 'type', type: 'Guest', identity: '', alsoIdentity: '', excludeIdentity: '', seated: '', id: '' }) }, '改为普通主体'));
    return wrap;
  }
  wrap.appendChild(selectEl(sub.kind, [{ value: 'type', label: '按类型/身份筛选' }, { value: 'id', label: '指定对象 ID' }], (v) => {
    if (v === 'id') onChange({ kind: 'id', id: 'guest.01', type: '', identity: '', alsoIdentity: '', excludeIdentity: '', seated: '' });
    else onChange({ kind: 'type', type: 'Guest', identity: '', alsoIdentity: '', excludeIdentity: '', seated: '', id: '' });
  }, { id: `slot-${slotIdx + 1}-subject-kind`, title: '主体筛选方式', 'aria-label': '主体筛选方式' }));

  if (sub.kind === 'id') {
    wrap.appendChild(selectEl(sub.id || 'guest.01', objectOptions(state.current.world), (v) => onChange({ ...clone(sub), id: v }), {
      id: `slot-${slotIdx + 1}-subject-id`, title: '主体对象筛选：宴会/完成度受保护，已禁用', 'aria-label': '主体对象',
    }));
    wrap.appendChild(h('span', { class: 'small-note' }, '点选具体对象；运行时能力仍按该对象当前身份/资格检查。'));
    return wrap;
  }

  wrap.appendChild(h('span', { class: 'small-note' }, '类型'));
  wrap.appendChild(selectEl(sub.type || '', [
    { value: '', label: '任意类型（需身份筛选）' },
    ...Object.keys(TYPES).map((t) => (t === 'Banquet'
      ? { value: t, label: '宴会（受保护，禁用）', disabled: true, title: '宴会/完成度是受保护目标，不能作为玩家规则主体' }
      : { value: t, label: TYPES[t] })),
  ], (v) => onChange({ ...clone(sub), type: v }), { id: `slot-${slotIdx + 1}-subject-type`, title: '结构类型；宴会受保护不可选', 'aria-label': '主体类型' }));

  const idOptions = [{ value: '', label: '不限身份' }, ...Object.keys(IDENTITIES).map((idn) => ({ value: idn, label: IDENTITIES[idn] }))];
  wrap.appendChild(h('span', { class: 'small-note' }, '身份含'));
  wrap.appendChild(selectEl(sub.identity || '', idOptions, (v) => onChange({ ...clone(sub), identity: v }), { id: `slot-${slotIdx + 1}-subject-identity`, title: '主体身份筛选', 'aria-label': '身份包含' }));
  wrap.appendChild(h('span', { class: 'small-note' }, '且含'));
  wrap.appendChild(selectEl(sub.alsoIdentity || '', idOptions, (v) => onChange({ ...clone(sub), alsoIdentity: v }), { title: '附加身份（同时包含）', 'aria-label': '同时包含身份' }));
  wrap.appendChild(h('span', { class: 'small-note' }, '不含'));
  wrap.appendChild(selectEl(sub.excludeIdentity || '', idOptions, (v) => onChange({ ...clone(sub), excludeIdentity: v }), { title: '排除身份', 'aria-label': '排除身份' }));
  wrap.appendChild(selectEl(sub.seated || '', [
    { value: '', label: '入席不限' }, { value: 'seated', label: '已入席' }, { value: 'unseated', label: '未入席' },
  ], (v) => onChange({ ...clone(sub), seated: v }), { id: `slot-${slotIdx + 1}-subject-seated`, title: '入席状态筛选', 'aria-label': '入席状态' }));
  wrap.appendChild(h('div', { class: 'field-reason', style: 'flex-basis:100%' }, '类型“宾客”等同宾客筛选；运行时仍按当前身份集合复核（撤销身份后不再具备能力）。'));
  return wrap;
}

function renderActionEditor(model, slotIdx, onChange) {
  const wrap = h('div', { class: 'block-body' });
  const act = model.action;
  wrap.appendChild(h('span', { class: 'small-note' }, '动作'));
  wrap.appendChild(selectEl(act.kind, Object.entries(ACTIONS).map(([value, label]) => ({ value, label })), (v) => onChange(defaultActionFor(v)), {
    id: `slot-${slotIdx + 1}-action-kind`, title: '动作类型（八种固定动词）', 'aria-label': '动作类型',
  }));

  if (REMOVABLE_ACTIONS.has(act.kind)) {
    const labels = act.kind === 'Belong' ? ['属于', '不再属于']
      : act.kind === 'SeatAt' ? ['入席', '离开']
      : act.kind === 'Follow' ? ['跟随', '停止跟随']
      : ['成为', '不再是'];
    wrap.appendChild(selectEl(act.polarity === 'remove' ? 'remove' : 'add', [
      { value: 'add', label: labels[0] }, { value: 'remove', label: labels[1] },
    ], (v) => onChange({ ...clone(act), polarity: v }), { id: `slot-${slotIdx + 1}-action-polarity`, title: '添加/移除（反转词块）', 'aria-label': '动作极性' }));
  }

  if (act.kind === 'Become') {
    const unlocked = state.current.unlocks.includes('become:Nonexistent') || readCheckbox('chk-unlock');
    const idOpts = [
      { value: 'Guest', label: '宾客' },
      { value: 'Autonomous', label: '自主者' },
      {
        value: 'Nonexistent',
        label: unlocked ? '不存在者' : '不存在者（需解锁）',
        disabled: !unlocked,
        title: unlocked ? '' : '未开放：勾选工具栏“实验解锁：不存在者”或由剧情解锁',
      },
      { value: 'Operator', label: '操作者（不可改）', disabled: true, title: '出生身份与编辑权限不可改' },
      { value: 'MissingWarden', label: '失踪守界员（不可改）', disabled: true, title: '出生身份与编辑权限不可改' },
    ];
    if (!unlocked && act.identity === 'Nonexistent') idOpts[2].disabled = false; // 保留已选值以便给出引擎校验原因
    wrap.appendChild(h('span', { class: 'small-note' }, '身份'));
    wrap.appendChild(selectEl(act.identity || 'Guest', idOpts, (v) => onChange({ ...clone(act), identity: v }), {
      id: `slot-${slotIdx + 1}-action-identity`, title: '成为/不再是身份', 'aria-label': '成为身份',
    }));
    wrap.appendChild(h('div', { class: 'field-reason', style: 'flex-basis:100%' }, '禁用原因：失踪守界员/操作者是出生身份/编辑权限，不可改；不存在者需实验解锁或剧情开放。'));
    return wrap;
  }

  if (act.kind === 'Ring') {
    wrap.appendChild(h('span', { class: 'small-note' }, '钟 响起（无目标参数）'));
    return wrap;
  }

  if (act.kind === 'Display') {
    const isToken = act.target && act.target.kind === 'token';
    wrap.appendChild(selectEl(isToken ? 'token' : 'expr', [
      { value: 'token', label: '显示受控文字令牌' }, { value: 'expr', label: '显示对象（表达式）' },
    ], (v) => onChange({ ...clone(act), target: v === 'token' ? { kind: 'token', value: 'Blank' } : { kind: 'const', id: 'cup.06' } }), {
      id: `slot-${slotIdx + 1}-display-target-kind`, title: '显示目标类型', 'aria-label': '显示目标类型',
    }));
    if (isToken) {
      wrap.appendChild(selectEl(act.target.value || 'Blank', [{ value: 'Blank', label: '空白（Blank）' }, { value: 'OperatorName', label: '操作者名（OperatorName）' }], (v) => onChange({ ...clone(act), target: { kind: 'token', value: v } }), {
        title: '工牌只接受受控名字令牌；席位显示第一关不支持', 'aria-label': '名字令牌',
      }));
      wrap.appendChild(h('div', { class: 'field-reason', style: 'flex-basis:100%' }, '第一关 Display 只支持倒影显示对象、工牌显示名字令牌；席位无已定义可写公开标记，校验会明确拒绝。'));
    } else {
      wrap.appendChild(h('span', { class: 'small-note' }, '显示对象'));
      wrap.appendChild(renderExprEditor(act.target || { kind: 'const', id: 'cup.06' }, (e) => onChange({ ...clone(act), target: e }), { label: '显示对象' }));
    }
    return wrap;
  }

  wrap.appendChild(h('span', { class: 'small-note' }, '目标'));
  wrap.appendChild(renderExprEditor(act.target || { kind: 'self' }, (e) => onChange({ ...clone(act), target: e }), { label: '动作目标' }));
  if (['Belong', 'Follow', 'Face'].includes(act.kind)) {
    wrap.appendChild(h('div', { class: 'field-reason', style: 'flex-basis:100%' }, '对象目标中宴会/完成度受保护，选择器已禁用；动作主体限制请以预演校验提示为准。'));
  }
  return wrap;
}

function renderSlotCard(slotIdx) {
  const model = draft[slotIdx];
  const activeModel = ruleToModel(state.current.activePlayerRules[slotIdx]);
  const isDirty = JSON.stringify(canon(modelToRule(model))) !== JSON.stringify(canon(state.current.activePlayerRules[slotIdx]));
  const card = h('div', { class: `slot-card${model ? '' : ' slot-empty'}${isDirty ? ' slot-dirty' : ''}`, id: `slot-${slotIdx + 1}` });

  if (!model) {
    card.appendChild(h('div', {}, h('strong', {}, `槽 ${slotIdx + 1}`), h('span', { class: 'subtle' }, ' 空槽（不生效）')));
    card.appendChild(h('button', {
      id: `add-slot-${slotIdx + 1}`, class: 'btn btn-small', type: 'button', title: '在空槽创建一条草稿规则（预填基线举杯句，可逐词块替换）',
      onclick: () => {
        draft[slotIdx] = newBaselineModel(slotIdx);
        copyGuards[slotIdx] = false;
        copySourceKeys[slotIdx] = null;
        renderEditor(); updateDirtyIndicators(); schedulePreview({ previewView: true });
      },
    }, '＋ 添加规则'));
    return card;
  }

  const hasEmpty = draft.some((x) => x === null);
  const head = h('div', { class: 'slot-head' });
  const title = h('div', { class: 'slot-title' },
    h('span', {}, `槽 ${slotIdx + 1}`),
    h('span', { class: `badge ${isDirty ? 'badge-draft' : 'badge-clean'}` }, isDirty ? '草稿·未提交' : '已生效'),
    h('span', { class: 'subtle mono' }, model.id),
  );
  const actions = h('div', { class: 'slot-actions' });
  const copyBtn = h('button', {
    id: `copy-slot-${slotIdx + 1}`, class: 'btn btn-small btn-ghost', type: 'button',
    disabled: !hasEmpty,
    title: hasEmpty ? '复制本规则到空槽；复制后至少修改一个字段才能提交' : '没有空槽可复制（复制只能放入空槽）',
    onclick: () => copySlot(slotIdx),
  }, '复制到空槽');
  actions.appendChild(copyBtn);
  if (!hasEmpty) actions.appendChild(h('span', { class: 'field-reason' }, '无空槽，复制禁用'));
  actions.appendChild(h('button', {
    id: `delete-slot-${slotIdx + 1}`, class: 'btn btn-small btn-danger', type: 'button', title: '删除这条玩家草稿规则（敲钟/静默开轮后生效）',
    onclick: () => {
      draft[slotIdx] = null; copyGuards[slotIdx] = false; copySourceKeys[slotIdx] = null;
      renderEditor(); updateDirtyIndicators(); schedulePreview({ previewView: true });
    },
  }, '删除'));
  head.appendChild(title);
  head.appendChild(actions);
  card.appendChild(head);

  const sentence = h('div', { class: 'rule-sentence' },
    h('span', { class: 'rule-id' }, model.id),
    describeRule(model),
  );
  card.appendChild(sentence);

  if (copyGuards[slotIdx]) {
    card.appendChild(h('div', { class: 'copy-guard' }, '这条规则是从别的槽复制的：至少修改一个字段后才能预演/提交（防止无意义重复）。'));
  }

  const errs = slotErrors(slotIdx);
  if (errs.length) {
    const ul = h('ul', { class: 'rule-errors' });
    for (const e of errs) ul.appendChild(h('li', {}, `${e.code}：${e.message}${e.path ? `（${e.path}）` : ''}`));
    card.appendChild(ul);
  }

  // 触发事件
  const triggerVal = model.trigger ? (model.trigger.event === 'Leave' && model.trigger.legal === true ? 'Leave:legal' : model.trigger.event) : '';
  const triggerRow = h('div', { class: 'block-row' },
    h('div', { class: 'block-label' }, '触发'),
    h('div', { class: 'block-body' },
      selectEl(triggerVal, EVENT_OPTIONS, (v) => {
        mutateSlot(slotIdx, (m) => {
          if (!v) m.trigger = null;
          else if (v === 'Leave:legal') m.trigger = { event: 'Leave', legal: true };
          else m.trigger = { event: v };
        });
      }, { id: `slot-${slotIdx + 1}-trigger`, title: '事件条件（占 1 个条件名额）或持续（无事件）', 'aria-label': '触发事件' }),
      h('span', { class: 'small-note' }, model.trigger ? '事件步匹配' : '每次事件/复查步求值，假→真执行一次'),
    ),
  );
  card.appendChild(triggerRow);

  // 条件
  const condWrap = h('div', { class: 'block-body', style: 'flex-direction:column;align-items:stretch;gap:5px' });
  model.conditions.forEach((cond, idx) => {
    condWrap.appendChild(renderConditionEditor(cond, (next) => {
      mutateSlot(slotIdx, (m) => {
        if (next === null) m.conditions.splice(idx, 1);
        else m.conditions[idx] = next;
      });
    }, { index: idx }));
  });
  const condCount = (model.trigger ? 1 : 0) + model.conditions.length;
  const condFull = condCount >= MAX_CONDITIONS;
  const addCondBtn = h('button', {
    id: `slot-${slotIdx + 1}-add-condition`, class: 'btn btn-tiny', type: 'button',
    disabled: condFull,
    title: condFull ? `已达上限：首关每条规则最多 ${MAX_CONDITIONS} 个“且”条件（事件触发占 1 个），不能再加条件` : '添加一个“且”条件',
    onclick: () => {
      if ((ensureSlotModel(slotIdx).trigger ? 1 : 0) + ensureSlotModel(slotIdx).conditions.length >= MAX_CONDITIONS) return;
      mutateSlot(slotIdx, (m) => { m.conditions.push(defaultCondition('Existence')); });
    },
  }, '＋ 添加条件');
  condWrap.appendChild(h('div', { class: 'block-body' },
    addCondBtn,
    h('span', { class: 'field-reason' }, condFull ? `已达上限：最多 ${MAX_CONDITIONS} 个“且”条件（事件触发占 1 个），按钮已禁用` : `条件 ${condCount}/${MAX_CONDITIONS}（事件触发与且条件合计）`),
  ));
  card.appendChild(h('div', { class: 'block-row' }, h('div', { class: 'block-label' }, '条件'), condWrap));

  // 例外
  const excWrap = h('div', { class: 'block-body', style: 'flex-direction:column;align-items:stretch;gap:5px' });
  if (model.exception) {
    excWrap.appendChild(renderConditionEditor(model.exception, (next) => {
      mutateSlot(slotIdx, (m) => { m.exception = next; });
    }, { isException: true }));
  } else {
    excWrap.appendChild(h('div', { class: 'block-body' },
      h('button', {
        id: `slot-${slotIdx + 1}-add-exception`, class: 'btn btn-tiny', type: 'button', title: '为首关规则添加一个例外条件（最多 1 个，不支持例外内再例外）',
        onclick: () => mutateSlot(slotIdx, (m) => { m.exception = { kind: 'Property', target: { kind: 'self' }, property: 'roundRingCount', op: '≥', value: 3 }; }),
      }, '＋ 添加例外'),
      h('span', { class: 'field-reason' }, '最多一层例外；命中时本条不触发'),
    ));
  }
  card.appendChild(h('div', { class: 'block-row' }, h('div', { class: 'block-label' }, '例外'), excWrap));

  // 主体
  card.appendChild(h('div', { class: 'block-row' },
    h('div', { class: 'block-label' }, '主体'),
    renderSubjectEditor(model, slotIdx, (next) => mutateSlot(slotIdx, (m) => { m.subject = next; })),
  ));

  // 动作
  card.appendChild(h('div', { class: 'block-row' },
    h('div', { class: 'block-label' }, '动作'),
    renderActionEditor(model, slotIdx, (next) => mutateSlot(slotIdx, (m) => { m.action = next; })),
  ));

  return card;
}

function copySlot(slotIdx) {
  const empty = draft.findIndex((x) => x === null);
  if (empty < 0 || !draft[slotIdx]) return;
  const sourceBodyKey = ruleBodyKey(draft[slotIdx]);
  const copy = clone(draft[slotIdx]);
  copy.id = newRuleId(empty);
  draft[empty] = copy;
  copySourceKeys[empty] = sourceBodyKey;
  copyGuards[empty] = true;
  renderEditor(); updateDirtyIndicators(); schedulePreview({ previewView: true });
}

function renderEditor() {
  const host = $('slots');
  host.textContent = '';
  for (let i = 0; i < 4; i += 1) host.appendChild(renderSlotCard(i));
}

function renderGrayRules() {
  const host = $('gray-rules');
  host.textContent = '';
  const active = new Set(state.current.activeGrayRules || []);
  for (const g of state.grayRules || []) {
    const isActive = active.has(g.id);
    const item = h('div', { class: `gray-item${isActive ? ' active' : ''}`, id: `gray-${g.id.replace(/\./g, '-')}` },
      h('div', {},
        h('div', { class: 'gray-text' }, h('span', { class: 'gray-id' }, g.id), g.label),
        h('div', { class: 'small-note' }, g.autoActivateOnProof ? '证明成立后由系统自动启用；不可编辑' : '裁定/剧情开放时激活；不可编辑'),
      ),
      h('span', { class: `badge ${isActive ? 'badge-effective' : 'badge-lock'}` }, isActive ? '已激活·只读' : '未激活·只读'),
    );
    host.appendChild(item);
  }
}

/* ----------------------------- 顶部/状态面板 ----------------------------- */

function activeRulesInView(view) {
  return view.activePlayerRules || state.current.activePlayerRules || [];
}

function ruleSentenceById(ruleId, view) {
  const gray = (state.grayRules || []).find((g) => g.id === ruleId);
  if (gray) return `灰规：${gray.label}`;
  const rules = activeRulesInView(view) || [];
  for (const r of rules) {
    if (r && r.id === ruleId) return describeRule(ruleToModel(r));
  }
  return '';
}

function ruleExplicitConditionCount(ruleId, view) {
  const gray = (state.grayRules || []).find((g) => g.id === ruleId);
  if (gray) return gray.conditionCount ?? 0;
  const rules = activeRulesInView(view) || [];
  for (const r of rules) {
    if (r && r.id === ruleId) {
      const model = ruleToModel(r);
      return (model.conditions?.length || 0) + (model.exception ? 1 : 0);
    }
  }
  return null;
}

function sameBinding(a, b) {
  if (!a || !b) return false;
  const ak = Object.keys(a).sort();
  const bk = Object.keys(b).sort();
  if (ak.length !== bk.length) return false;
  return ak.every((k, i) => k === bk[i] && a[k] === b[k]);
}

function formatFireId(fireId) {
  if (!fireId) return '';
  const m = /^S(\d+)\.E([^.]+)\.(.*)\.(\d+)$/.exec(fireId);
  if (!m) return fireId;
  return `步骤 ${Number(m[1]) + 1} · 触发#${m[4]}`;
}

function displayView() {
  if (viewMode === 'preview' && preview && preview.ok) {
    const core = preview.core;
    return {
      isPreview: true,
      world: core.world,
      goal: core.goal,
      trace: core.trace,
      eventLog: core.eventLog,
      round: core.round,
      activePlayerRules: core.activePlayerRules,
      activeGrayRules: core.activeGrayRules,
      resultHash: core.resultHash,
      evidenceAtInput: preview.evidenceAtInput,
      branchId: '预演（未提交）',
      snapshotId: null,
      triggerLocks: core.triggerLocks,
    };
  }
  const cur = state.current;
  return {
    isPreview: false,
    world: cur.world,
    goal: cur.goal,
    trace: cur.trace,
    eventLog: cur.eventLog,
    round: cur.round,
    activePlayerRules: cur.activePlayerRules,
    activeGrayRules: cur.activeGrayRules,
    resultHash: cur.resultHash,
    evidenceAtInput: cur.evidenceAtInput,
    branchId: cur.branchId,
    snapshotId: cur.snapshotId,
    triggerLocks: cur.triggerLocks,
  };
}

function shortId(id) {
  if (!id) return '—';
  if (id.startsWith('guest.')) return `宾${id.slice(-2)}`;
  if (id.startsWith('seat.')) return `席${id.slice(-2)}`;
  if (id.startsWith('cup.')) return `杯${id.slice(-2)}`;
  if (id.startsWith('badge.')) return `牌${id.slice(-2)}`;
  if (id.startsWith('reflection.')) return `影${id.slice(-2)}`;
  if (id === 'operator.player') return '操作者';
  if (id === 'bell.01') return '钟';
  return id;
}

function presentLabel(kind) {
  const map = { RoundStarted: '回合开始', BellRung: '钟响', ObserveStarted: '注视开始', RaiseSucceeded: '举杯成功', AllSeatedRaised: '全员举杯', Leave: '离席' };
  const s = map[kind] || kind;
  if (kind === 'Leave') return s;
  return s;
}

function seatReasonText(status) {
  if (!status) return '未处理';
  if (status.resolved) return status.via === 'Fulfillment' ? '履约' : '合法离席';
  const reason = SEAT_REASONS[status.reason] || status.reason || '未解决';
  return reason;
}

function eventLine(event, opts = {}) {
  if (!event) return h('div', { class: 'small-note' }, '无事件复查（只重算持续条件）');
  const kindClass = event.sourceKind === 'input' ? 'input' : event.sourceKind === 'system' ? 'system' : '';
  const line = h('div', { class: 'event-line' },
    h('span', { class: `event-id ${kindClass}`, title: `真实事件 serial=${event.serial}（本次运行内序号）` }, `E${event.serial}`),
    h('span', { class: 'event-type' }, presentLabel(event.type)),
    h('span', { class: 'event-source' },
      event.sourceKind === 'input' ? `玩家输入 · ${event.sourceRuleId}`
        : event.sourceKind === 'rule' ? `由规则 ${event.sourceRuleId} 产生`
        : `系统 · ${event.sourceRuleId}`,
    ),
  );
  const details = [];
  if (event.subjectId) details.push(`主体 ${event.subjectId}`);
  if (event.targetId && event.targetId !== event.subjectId) details.push(`目标 ${event.targetId}`);
  if (event.guestId && event.guestId !== event.subjectId) details.push(`宾客 ${event.guestId}`);
  if (event.seatId) details.push(`席位 ${event.seatId}`);
  if (event.cupId) details.push(`杯 ${event.cupId}`);
  if (event.legal !== undefined) details.push(event.legal ? '合法离席' : '非合法离席');
  if (event.members && event.members.length) details.push(`成员 ${event.members.join('、')}`);
  if (details.length) line.appendChild(h('span', { class: 'event-source' }, `（${details.join(' · ')}）`));
  if (event.sourceFireIds && event.sourceFireIds.length) {
    line.appendChild(h('span', { class: 'event-source', title: '产生该事件的触发实例（可点击回到产生步骤）' }, '由触发实例：'));
    for (const fid of event.sourceFireIds) {
      const m = /^S(\d+)\./.exec(fid);
      const stepIdx = m ? Number(m[1]) : null;
      line.appendChild(h('button', {
        type: 'button', class: 'link-chip', disabled: stepIdx === null, title: `点击定位到产生该事件的步骤（内部 fireId: ${fid}）`,
        onclick: () => { if (stepIdx !== null) jumpToStep(stepIdx); },
      }, formatFireId(fid)));
    }
  }
  if (opts.withJump) {
    line.appendChild(h('button', {
      class: 'btn btn-tiny btn-ghost', type: 'button', title: '在步骤列表中定位此事件', onclick: () => jumpToStep(opts.withJump),
    }, '定位'));
  }
  return line;
}

function jumpToStep(stepIndex) {
  selectedStep = stepIndex;
  renderTrace();
  const detail = $('trace-detail');
  if (detail && detail.scrollIntoView) detail.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
}

function jumpToEventSerial(serial) {
  const view = displayView();
  const step = (view.trace || []).find((t) => t.event && t.event.serial === serial);
  if (step) jumpToStep(step.step);
}

function latestStepForSeat(seatId, view) {
  const trace = view.trace || [];
  for (let i = trace.length - 1; i >= 0; i -= 1) {
    const t = trace[i];
    const before = (t.goalBefore?.resolvedSeats || []).includes(seatId);
    const after = (t.goal?.resolvedSeats || []).includes(seatId);
    if (before !== after) return t.step;
    if ((t.diff || []).some((d) => d.includes(seatId) || d.includes(`@${seatId}`))) return t.step;
  }
  return trace.length ? trace[trace.length - 1].step : null;
}

function latestScoreStep(view) {
  const trace = view.trace || [];
  for (let i = trace.length - 1; i >= 0; i -= 1) {
    if ((trace[i].goalBefore?.completion ?? 0) !== (trace[i].goal?.completion ?? 0)) return trace[i].step;
  }
  return trace.length ? trace[trace.length - 1].step : null;
}

function renderTable() {
  const view = displayView();
  const world = view.world;
  const goal = view.goal;
  const ring = $('seat-ring');
  ring.textContent = '';
  const seats = (world.ringOrder || []).filter((id) => world.objects[id]?.type === 'Seat');
  for (const id of Object.keys(world.objects).sort()) {
    if (world.objects[id]?.type === 'Seat' && !seats.includes(id)) seats.push(id);
  }
  const focusId = world.focusId || null;
  const seatedAt = world.relations.seatedAt || {};
  const corresponds = world.relations.corresponds || {};
  const belongs = world.relations.belongs || {};
  seats.forEach((seatId, idx) => {
    const status = goal.seatStatus[seatId] || { resolved: false, via: null, reason: 'Unknown' };
    const occupant = Object.keys(seatedAt).sort().find((g) => seatedAt[g] === seatId) || null;
    const cupId = (corresponds[seatId] || []).find((c) => world.objects[c]?.type === 'Cup') || null;
    const owner = cupId ? belongs[cupId] || null : null;
    const heldObj = state.chapter?.presentation?.evidenceHeld?.objectId || null;
    const heldSeat = heldObj && world.objects[heldObj]?.type === 'Cup'
      ? (corresponds[heldObj] || []).find((x) => world.objects[x]?.type === 'Seat') || null
      : heldObj;
    const dangerSeat = occupant === 'operator.player' && world.objects['operator.player']?.identities?.includes('Guest');
    const cls = `seat-node seat-${idx} ${status.resolved ? 'resolved' : ''} ${status.blockedBy && status.blockedBy.length ? 'blocked' : ''} ${focusId === seatId ? 'focus-seat' : ''} ${heldSeat === seatId ? 'evidence-held' : ''} ${dangerSeat ? 'danger-seat' : ''}`;
    const node = h('div', {
      class: cls, tabindex: '0', role: 'button', id: `seat-node-${idx + 1}`,
      dataset: { seatId },
      title: `点击追踪 ${seatId} 最近变化步骤；${status.resolved ? '已处理' : '未处理'}：${seatReasonText(status)}${status.blockedBy?.length ? `（阻塞：${status.blockedBy.join('、')}）` : ''}`,
      onclick: () => { const s = latestStepForSeat(seatId, view); if (s !== null) jumpToStep(s); },
      onkeydown: (ev) => { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); const s = latestStepForSeat(seatId, view); if (s !== null) jumpToStep(s); } },
    },
      h('div', { class: 'seat-name' }, h('span', {}, `席 ${idx + 1} · ${shortId(seatId)}`), h('span', { class: 'seat-status' }, status.resolved ? (status.via === 'Fulfillment' ? '已履约' : '合法离席') : (status.blockedBy?.length ? '冲突' : '未处理'))),
      h('div', { class: 'seat-line' }, h('span', { class: 'k' }, '入席 '), occupant || '空'),
      h('div', { class: 'seat-line' }, h('span', { class: 'k' }, '杯主 '), cupId ? `${shortId(cupId)} ← ${owner ? shortId(owner) : '无主'}` : '—'),
      h('div', { class: 'seat-reason', title: status.blockedBy?.length ? `未决冲突：${status.blockedBy.join('、')}` : '' }, status.resolved ? (status.via === 'LegalLeave' ? '合法离席记录' : '本轮已履约') : seatReasonText(status)),
    );
    if (occupant) {
      node.appendChild(h('button', {
        class: 'seat-leave', type: 'button', title: '手动离开：不签发灰色合法离席记录（5/6 对照）',
        onclick: (ev) => { ev.stopPropagation(); manualLeave(occupant, seatId); },
      }, '手动离席'));
    }
    ring.appendChild(node);
  });
  ring.appendChild(h('div', { class: 'score-center', 'aria-hidden': 'true' },
    h('div', { class: 'center-label' }, '六席完成度'),
    h('div', { class: `score-value${goal.completion < 6 ? ' unsolved' : ''}`, style: 'font-size:22px' }, `${goal.completion}/6`),
    h('div', { class: 'center-round' }, `第 ${view.round} 轮`),
  ));

  const scoreBtn = $('score-card');
  $('score-value').textContent = `${goal.completion}/6`;
  $('score-value').className = `score-value${goal.completion < 6 ? ' unsolved' : ''}`;
  const unresolved = seats.filter((s) => !goal.seatStatus[s]?.resolved);
  $('score-note').textContent = view.round === 0 ? '尚未开宴' : unresolved.length === 0
    ? (goal.resolvedSeats.every((s) => goal.seatStatus[s]?.via === 'LegalLeave') ? '全部合法离席' : '六席全部解决')
    : `未解决 ${unresolved.length} 席：${unresolved.map((s) => shortId(s)).join('、')}`;
  scoreBtn.dataset.view = view.isPreview ? 'preview' : 'effective';

  const legend = $('seat-legend');
  legend.textContent = '';
  for (const seatId of seats) {
    const st = goal.seatStatus[seatId];
    const chip = h('span', { class: `legend-chip${st?.resolved ? ' resolved' : ''}${st?.blockedBy?.length ? ' blocked' : ''}`, title: st?.blockedBy?.length ? `冲突：${st.blockedBy.join('、')}` : seatReasonText(st) },
      `${shortId(seatId)} ${st?.resolved ? '✓' : '·'} ${seatReasonText(st)}${st?.blockedBy?.length ? '（冲突）' : ''}`,
    );
    legend.appendChild(chip);
  }

  $('display-mode-note').textContent = view.isPreview
    ? '正在显示无副作用预演（未提交，不写入时间线）'
    : '当前生效快照 · 点击席位或分数可追踪最近一次变化';

  // 焦点与证据区从当前生效快照更新
  renderFocusEvidence();
}

function populateFocusSelect() {
  const sel = $('focus-target');
  const prev = sel.value;
  const world = state.current.world;
  const opts = [];
  for (const id of Object.keys(world.objects).sort()) {
    const obj = world.objects[id];
    if (!obj || !obj.exists || obj.type === 'Banquet') continue;
    opts.push({ value: id, label: `${id} · ${TYPES[obj.type] || obj.type}` });
  }
  sel.textContent = '';
  for (const o of opts) sel.appendChild(h('option', { value: o.value, text: o.label }));
  if (prev && opts.some((o) => o.value === prev)) sel.value = prev;
  else if (opts.some((o) => o.value === 'seat.06')) sel.value = 'seat.06';
  else if (opts.length) sel.value = opts[0].value;
}

function populateEvidenceSelect() {
  const sel = $('evidence-object');
  const prev = sel.value;
  const world = state.current.world;
  const cups = Object.keys(world.objects).sort().filter((id) => world.objects[id]?.type === 'Cup' && !(world.relations.belongs[id]));
  sel.textContent = '';
  if (cups.length === 0) {
    sel.appendChild(h('option', { value: '', text: '（当前没有无主杯）' }));
    sel.disabled = true;
  } else {
    sel.disabled = false;
    for (const id of cups) sel.appendChild(h('option', { value: id, text: `${id} · 无主（悬空）` }));
    if (cups.includes(prev)) sel.value = prev;
    else if (cups.includes('cup.06')) sel.value = 'cup.06';
  }
  return cups;
}

function renderFocusEvidence() {
  const world = state.current.world;
  const focus = world.focusId || null;
  $('focus-current').textContent = focus ? `当前焦点：${focus}（操作者注视中）` : '当前焦点：无';
  const ev = state.evidence;
  const box = $('evidence-current');
  if (ev) {
    box.className = 'evidence-box has';
    box.textContent = `对象 ${ev.objectId} · 类型 无主（${ev.conflictType}） · 可见现象：${ev.visiblePhenomenon} · 来源快照 ${ev.sourceSnapshotId}（第 ${ev.retainedAtRound} 轮，v${ev.version}）`;
  } else {
    box.className = 'evidence-box';
    box.textContent = '空（尚未保留任何异常证据）';
  }
  const cups = populateEvidenceSelect();
  const btn = $('btn-evidence-retain');
  if (state.evidence) {
    btn.textContent = '替换异常';
    const confirm = $('chk-evidence-confirm').checked;
    btn.disabled = !confirm || cups.length === 0;
    btn.title = !confirm ? '已有保留证据：替换需先勾选“确认替换已有证据”' : '用所选无主杯证据替换当前保留槽';
  } else {
    btn.textContent = '保留异常';
    btn.disabled = cups.length === 0;
    btn.title = cups.length === 0 ? '当前没有无主杯可保留' : '保存 cup 无主异常证据；不改世界状态，也不执行规则';
  }
  $('btn-evidence-clear').disabled = !state.evidence;
  const note = $('evidence-note');
  if (evidenceNote) {
    note.textContent = evidenceNote.text;
    note.style.color = evidenceNote.type === 'error' ? '#ffb7c2' : evidenceNote.type === 'ok' ? '#a9efcf' : '';
  } else {
    note.textContent = state.evidence ? '证据槽跨回溯保留；分叉使用当前槽，历史重放使用当时槽。' : '可保留无主杯异常；替换需确认；清空不影响历史。';
    note.style.color = '';
  }
}

/* ----------------------------- 预演面板 ----------------------------- */

function renderPreviewPanel() {
  const badge = $('preview-badge');
  const summary = $('preview-summary');
  const issuesHost = $('preview-issues');
  const diffHost = $('preview-diff');
  issuesHost.textContent = '';
  diffHost.textContent = '';

  if (!preview) {
    badge.textContent = previewBusy ? '预演中…' : '尚未预演';
    badge.className = 'badge';
    summary.textContent = previewBusy ? '正在调用真实引擎做无副作用预演…' : '编辑草稿后将在此显示无副作用的预演结果。';
    summary.className = 'preview-summary';
    return;
  }
  if (preview.ok) {
    const base = state.current.goal;
    const next = preview.core.goal;
    const goalChanged = base.completion !== next.completion || JSON.stringify(base.resolvedSeats) !== JSON.stringify(next.resolvedSeats);
    const draftChanged = hasDraftChanges();
    // 差异列表先收集：即使分数不变，轮次/清空本轮记录/事件日志/字段差异也属于真实世界变化
    const items = [];
    for (const t of preview.core.trace) {
      for (const d of t.diff || []) items.push({ step: t.step, d });
    }
    const traceChanged = (preview.core.trace || []).some((t) =>
      (t.diff || []).length > 0 ||
      (t.goalBefore?.completion ?? 0) !== (t.goal?.completion ?? 0) ||
      JSON.stringify(t.goalBefore?.resolvedSeats || []) !== JSON.stringify(t.goal?.resolvedSeats || []),
    );
    const worldChanged =
      preview.core.resultHash !== state.current.resultHash ||
      preview.core.round !== state.current.round ||
      items.length > 0 ||
      traceChanged ||
      (preview.core.eventLog?.length || 0) > 0;
    const changed = goalChanged || draftChanged || worldChanged;
    const label = goalChanged ? '预演有差异（未提交）' : changed ? '预演：分数不变，世界有变化（未提交）' : '预演：结果与当前一致';
    badge.textContent = label;
    badge.className = `badge ${changed ? 'badge-preview' : 'badge-effective'}`;
    summary.className = `preview-summary ${changed ? 'warn' : 'ok'}`;
    summary.textContent = '';
    summary.appendChild(h('span', { class: 'big' }, `预演：当前 ${base.completion}/6 → 预演 ${next.completion}/6${goalChanged ? '' : '（分数不变）'}`));
    const changeNote = changed
      ? (goalChanged ? '完成度/席位有变化，点击对应运行按钮才会提交' : (worldChanged ? '分数不变，但轮次/事件/字段有变化，点击对应运行按钮才会提交' : '仅规则草稿有变化，点击对应运行按钮才会提交'))
      : '与当前生效一致（无变化）';
    summary.appendChild(h('span', { class: 'subtle' }, ` · 预演方式：${previewKindUsed === 'silentOpen' ? '静默开轮' : '敲钟运行'} · 第 ${preview.core.round} 轮 · 预演快照不写入时间线，不移动当前快照` + (items.length ? ` · 字段差异 ${items.length} 项` : '') + ` · ${changeNote}`));
    if (items.length === 0) {
      diffHost.appendChild(h('div', { class: 'diff-item' }, `预演无字段差异${changed ? '（分数不变；规则草稿或结果哈希不同，未提交）' : '。'}`));
    } else {
      diffHost.appendChild(h('div', { class: 'diff-item score' }, `计分 ${base.completion}/6 → ${next.completion}/6；已解决席位：${next.resolvedSeats.join('、') || '无'}`));
      const seen = new Set();
      let count = 0;
      for (const it of items) {
        const key = `${it.d}@${it.step}`;
        if (seen.has(key)) continue;
        seen.add(key);
        if (count >= 60) { diffHost.appendChild(h('div', { class: 'diff-item' }, '…（更多差异见因果追踪）')); break; }
        diffHost.appendChild(h('div', { class: 'diff-item' }, `步骤 ${it.step + 1}：${it.d}`));
        count += 1;
      }
    }
    return;
  }
  if (preview.phase === 'validation') {
    badge.textContent = '校验未通过（草稿未提交）';
    badge.className = 'badge badge-danger';
    summary.className = 'preview-summary err';
    summary.textContent = '规则未进入槽位，不触发世界变化，也不产生越界异常；请按提示修改词块。';
    const errs = preview.errors || [];
    for (const e of errs) {
      issuesHost.appendChild(h('div', { class: 'issue-item' },
        h('span', { class: 'code' }, e.code || 'ERROR'),
        `${e.message || ''}${e.ruleId ? `（规则 ${e.ruleId}）` : ''}${e.path ? ` · ${e.path}` : ''}`,
      ));
    }
    if (errs.length === 0) issuesHost.appendChild(h('div', { class: 'issue-item' }, '未返回具体校验信息。'));
    return;
  }
  // simulation abort
  badge.textContent = '程序保护中止（已回滚）';
  badge.className = 'badge badge-danger';
  summary.className = 'preview-summary err';
  const ab = preview.abort || {};
  summary.textContent = `推演无法收束：${ab.message || ''}（${ab.code || 'ABORT'}，步数 ${ab.steps ?? '—'}${ab.limit ? ` / 上限 ${ab.limit}` : ''}）。这是程序保护，不伪装成剧情越界异常；当前生效快照未改变。`;
}

/* ----------------------------- 因果追踪 ----------------------------- */

function outcomeLabel(fire) {
  return OUTCOME_LABELS[fire.outcome || ''] || (fire.status === 'proposed' ? '成功提案' : fire.status === 'skipped' ? '跳过' : fire.status);
}

function statusPillClass(fire) {
  if (fire.outcome === 'accepted' || fire.outcome === 'noop') return 'ok';
  if (fire.outcome === 'rejected') return 'bad';
  if (fire.outcome === 'skipped' || fire.outcome === 'ambiguous') return 'warn';
  return '';
}

function renderTrace() {
  const view = displayView();
  const usingPreview = view.isPreview;
  const trace = view.trace || [];
  const tabEff = $('trace-tab-effective');
  const tabPrev = $('trace-tab-preview');
  tabEff.classList.toggle('active', !usingPreview);
  tabPrev.classList.toggle('active', usingPreview);
  tabPrev.disabled = !(preview && preview.ok);
  $('trace-meta').textContent = usingPreview
    ? `正在查看预演追踪（未提交）：${trace.length} 步 · 事件 ID 为该次预演运行内真实 serial · 预演结果不会提交`
    : `正在查看生效快照 ${view.snapshotId || ''} · 分支 ${view.branchId || ''} · 第 ${view.round} 轮 · ${trace.length} 步 · 事件 ID 为该次运行内真实 serial`;

  const stepsHost = $('trace-steps');
  const detailHost = $('trace-detail');
  stepsHost.textContent = '';
  if (trace.length === 0) {
    detailHost.textContent = '';
    detailHost.appendChild(h('div', { class: 'trace-empty' }, usingPreview ? '预演没有产生事件步骤（例如未成功的空操作）。' : '此快照尚无事件记录（S0 初始状态或焦点未变化）。'));
    selectedStep = null;
    return;
  }
  if (selectedStep === null || !trace.some((t) => t.step === selectedStep)) {
    // 默认定位到最近有实质动作/差异/计分变化的步骤；都没有才退回条件/复查或最后一步
    const reversed = [...trace].reverse();
    const fired = reversed.find((t) =>
      (t.fires && t.fires.length > 0) ||
      (t.diff && t.diff.length > 0) ||
      (t.goalBefore?.completion ?? 0) !== (t.goal?.completion ?? 0)
    );
    const checked = reversed.find((t) => (t.conditionChecks && t.conditionChecks.length > 0));
    selectedStep = (fired || checked || trace[trace.length - 1]).step;
  }

  for (const t of trace) {
    const evLabel = t.event ? `E${t.event.serial} ${presentLabel(t.event.type)}` : '持续复查';
    const scoreChanged = (t.goalBefore?.completion ?? 0) !== (t.goal?.completion ?? 0);
    const btn = h('button', {
      class: `trace-step${t.step === selectedStep ? ' selected' : ''}`, type: 'button', dataset: { step: String(t.step) },
      title: `跳到步骤 ${t.step + 1}${t.event ? `（事件 E${t.event.serial}）` : '（无事件复查）'}`,
      onclick: () => { selectedStep = t.step; renderTrace(); },
    },
      h('span', { class: 'step-id' }, `步骤 ${t.step + 1}`),
      h('span', { class: 'step-event' }, evLabel),
      h('span', { class: `step-score${scoreChanged ? ' changed' : ''}` }, `${t.goalBefore?.completion ?? 0}/6 → ${t.goal?.completion ?? 0}/6${scoreChanged ? ' ●' : ''}`),
    );
    stepsHost.appendChild(btn);
  }

  const t = trace.find((x) => x.step === selectedStep) || trace[trace.length - 1];
  detailHost.textContent = '';
  detailHost.appendChild(h('div', { class: 'cause-section' },
    h('div', { class: 'cause-title' }, `步骤 ${t.step + 1} · ${t.kind === 'review' ? '无事件复查' : '事件步'} · 输入与事件`),
    eventLine(t.event),
  ));

  const added = (t.goal?.resolvedSeats || []).filter((s) => !(t.goalBefore?.resolvedSeats || []).includes(s));
  const removed = (t.goalBefore?.resolvedSeats || []).filter((s) => !(t.goal?.resolvedSeats || []).includes(s));
  const scoreText = `${t.goalBefore?.completion ?? 0}/6 → ${t.goal?.completion ?? 0}/6`;
  const deltaBits = [];
  if (added.length) deltaBits.push(`新增解决：${added.join('、')}`);
  if (removed.length) deltaBits.push(`撤销解决：${removed.join('、')}`);
  detailHost.appendChild(h('div', { class: 'cause-section' },
    h('div', { class: 'cause-title' }, '计分变化（六席）'),
    h('div', {}, `完成度 ${scoreText}${deltaBits.length ? ` · ${deltaBits.join('；')}` : ' · 席位解决集合未变'}`),
  ));

  // 触发的规则与条件真值
  const fires = t.fires || [];
  const misses = t.misses || [];
  const checks = t.conditionChecks || [];
  const fireSection = h('div', { class: 'cause-section' },
    h('div', { class: 'cause-title' }, `规则与条件（触发 ${fires.length} 个绑定；未触发/被拒见下）`),
  );
  if (fires.length === 0) fireSection.appendChild(h('div', { class: 'small-note' }, '本步没有规则动作提案。'));
  for (const f of fires) {
    const bindingBits = Object.entries(f.binding || {}).map(([k, v]) => `${k}=${v}`).join('，');
    const condForFire = checks.filter((c) => {
      if (c.ruleId !== f.ruleId) return false;
      if (f.fireId && c.fireId) return c.fireId === f.fireId;
      return c.subjectId === f.binding?.self && sameBinding(c.binding, f.binding);
    });
    const condChips = h('div', {});
    for (const c of condForFire) {
      const isExc = c.index === 'exception';
      const passed = c.passed;
      let cls = 'cond-chip';
      if (isExc) cls += passed ? ' fail' : ' pass';
      else cls += passed ? ' pass' : ' fail';
      const label = isExc ? `例外 ${c.summary.replace(/^例外：/, '')}：${passed ? '命中（排除本条）' : '未命中'}` : `条件${typeof c.index === 'number' ? ` ${c.index + 1}` : ''}：${c.summary} ${passed ? '✓ 通过' : '✗ 未通过'}`;
      condChips.appendChild(h('span', { class: cls, title: isExc ? '例外命中时本条不触发' : '执行期真实条件求值结果' }, label));
    }
    if (condForFire.length === 0) {
      const condCount = ruleExplicitConditionCount(f.ruleId, view);
      if (condCount === 0) {
        condChips.appendChild(h('span', { class: 'small-note' }, '无条件（主体匹配即触发；事件触发由本步事件提供）'));
      } else {
        // 有显式条件却没有任何真值记录时，绝不误称“无条件”
        condChips.appendChild(h('span', { class: 'small-note', style: 'color:#ffd08a' }, `条件真值未记录（该规则声明了 ${condCount ?? '?'} 项条件/例外，未求值不能显示为无条件）`));
      }
    }

    const produced = f.producedEventIds || [];
    const producedChips = h('span', {});
    for (const id of produced) {
      const consumer = trace.find((x) => x.event && x.event.serial === id);
      producedChips.appendChild(h('button', {
        type: 'button', class: 'link-chip next', disabled: !consumer,
        title: consumer ? `跳到消费事件 E${id} 的步骤，追踪后续影响` : `本快照内未找到消费 E${id} 的步骤`,
        onclick: () => jumpToEventSerial(id),
      }, `→ E${id}`));
    }
    const card = h('div', { class: `fire-card ${f.outcome === 'rejected' ? 'rejected' : f.outcome === 'skipped' ? 'skipped' : ''}` },
      h('div', { class: 'fire-head' },
        h('span', { class: 'fire-rule' }, `规则 ${f.ruleId}`),
        h('span', { class: `status-pill ${statusPillClass(f)}` }, outcomeLabel(f)),
        h('span', { class: 'fire-id', title: `内部触发实例 ID：${f.fireId || ''}` }, formatFireId(f.fireId)),
      ),
      h('div', { class: 'small-note' }, ruleSentenceById(f.ruleId, view)),
      h('div', { class: 'fire-meta' },
        h('span', {}, `触发事件：${f.eventId !== null && f.eventId !== undefined ? `E${f.eventId}` : '无（复查）'}`),
        h('span', {}, `动作：${ACTIONS[f.action] || f.action}`),
        h('span', {}, `目标：${(f.targetIds || []).join('、') || '—'}`),
        h('span', {}, `绑定：${bindingBits || '—'}`),
        f.outcome === 'rejected' && f.rejectionReason ? h('span', { style: 'color:#ffb7c2' }, `被拒原因：${f.rejectionReason}`) : null,
        f.reason ? h('span', { style: 'color:#f1d293' }, `原因：${FIRE_REASONS[f.reason] || f.reason}`) : null,
        produced.length ? h('span', {}, '后续事件：', producedChips) : h('span', { class: 'small-note' }, '未产生后继事件'),
      ),
      condChips,
    );
    fireSection.appendChild(card);
  }
  detailHost.appendChild(fireSection);

  if (misses.length) {
    const missSection = h('div', { class: 'cause-section' }, h('div', { class: 'cause-title' }, `未触发 / 未通过（${misses.length}）`));
    for (const m of misses.slice(0, 40)) {
      const failedConds = checks.filter((c) => {
        if (c.ruleId !== m.ruleId) return false;
        if (m.subjectId && c.subjectId !== m.subjectId) return false;
        if (m.binding && c.binding) {
          // 失败条件可能只绑定到部分变量：要求 c.binding 是 m.binding 的子集且值相同
          const keys = Object.keys(c.binding);
          if (!keys.every((k) => m.binding[k] === c.binding[k])) return false;
        }
        return (c.index === 'exception' && c.passed) || (c.index !== 'exception' && !c.passed);
      });
      const detail = failedConds.length ? `（${failedConds.map((c) => c.index === 'exception' ? `${c.summary}：命中` : `${c.summary}：未通过`).join('；')}）` : '';
      missSection.appendChild(h('div', { class: 'miss-line' },
        `规则 ${m.ruleId}${m.subjectId ? ` · 主体 ${m.subjectId}` : ''} · ${FIRE_REASONS[m.reason] || m.reason}${detail}`,
      ));
    }
    if (misses.length > 40) missSection.appendChild(h('div', { class: 'small-note' }, `…其余 ${misses.length - 40} 条未触发记录略`));
    detailHost.appendChild(missSection);
  }

  if ((t.diff || []).length) {
    detailHost.appendChild(h('div', { class: 'cause-section' },
      h('div', { class: 'cause-title' }, '本步字段差异'),
      h('div', { class: 'diff-mini' }, t.diff.join(' · ')),
    ));
  }
}

/* ----------------------------- 时间线 ----------------------------- */

function renderTimeline() {
  const host = $('timeline-list');
  host.textContent = '';
  $('timeline-count').textContent = `${state.timeline.length} 个快照 · 当前 ${state.currentId}`;
  for (const item of state.timeline) {
    const row = h('div', { class: `timeline-item${item.isCurrent ? ' current' : ''}`, dataset: { snapshotId: item.snapshotId } },
      h('div', { class: 'timeline-main' },
        h('span', { class: 'timeline-id' }, item.snapshotId),
        h('span', { class: 'timeline-branch', title: '分支 ID' }, item.branchId),
        h('span', {}, `第 ${item.round} 轮`),
        h('span', {}, `${item.completion}/6`),
        h('span', { class: 'subtle' }, ({ root: '初态', ring: '敲钟', silentOpen: '静默开轮', focus: '注视', manualLeave: '手动离席' })[item.inputKind] || item.inputKind),
        item.parentId ? h('span', { class: 'timeline-parent' }, `← ${item.parentId}`) : null,
        h('span', { class: 'timeline-parent mono', title: `ResultHash ${item.resultHash}` }, `#${item.resultHash.slice(0, 8)}`),
      ),
      h('div', {},
        item.isCurrent
          ? h('span', { class: 'badge badge-effective' }, '当前')
          : h('button', {
            class: 'btn btn-tiny', type: 'button', title: '回溯到此快照；草稿将载入该快照的生效规则，之后运行会从有子节点的快照创建新分支',
            onclick: () => backtrackTo(item.snapshotId),
          }, '回溯到此'),
      ),
    );
    host.appendChild(row);
  }
}

/* ----------------------------- 头部/横幅 ----------------------------- */

function draftDirtySlots() {
  const activeRules = state.current.activePlayerRules || [];
  const out = [];
  for (let i = 0; i < 4; i += 1) {
    if (JSON.stringify(canon(modelToRule(draft[i]))) !== JSON.stringify(canon(activeRules[i]))) out.push(i + 1);
  }
  return out;
}

function hasDraftChanges() {
  return draftDirtySlots().length > 0 || copyGuards.some(Boolean);
}

function updateHeader() {
  const view = displayView();
  const badge = $('view-badge');
  if (view.isPreview) {
    badge.textContent = '预演（未提交）';
    badge.className = 'badge badge-preview';
  } else {
    badge.textContent = '当前生效';
    badge.className = 'badge badge-effective';
  }
  $('round-info').textContent = `第 ${view.round} 轮`;
  $('branch-info').textContent = view.isPreview ? '预演（不写入时间线）' : `分支 ${view.branchId}`;
  $('hash-info').textContent = `hash ${(view.resultHash || '').slice(0, 12)}`;
  $('hash-info').title = `ResultHash ${view.resultHash || ''}`;

  const dirtySlots = draftDirtySlots();
  const ds = $('draft-status');
  if (dirtySlots.length || copyGuards.some(Boolean)) {
    ds.textContent = `草稿有未提交修改（槽 ${dirtySlots.join('、') || '—'}）`;
    ds.className = 'badge badge-draft';
  } else {
    ds.textContent = '与生效快照一致';
    ds.className = 'badge badge-clean';
  }
}

function updateDirtyIndicators() {
  updateHeader();
}

function renderBanner() {
  const b = $('banner');
  if (!lastNotice) { b.hidden = true; b.textContent = ''; return; }
  b.hidden = false;
  b.className = `banner ${lastNotice.type}`;
  b.textContent = lastNotice.text;
}

function setNotice(type, text) {
  lastNotice = { type, text };
  renderBanner();
}

function renderAll() {
  if (!state) return;
  populateFocusSelect();
  renderEditor();
  renderGrayRules();
  updateHeader();
  renderBanner();
  renderTable();
  renderPreviewPanel();
  renderTrace();
  renderTimeline();
  renderPlayStory();
  updatePlayControls();
}

function renderAfterPreview() {
  // 预演响应回来时刷新展示与校验，但不重置草稿/时间线
  renderEditor();
  renderPreviewPanel();
  updateHeader();
  renderTable();
  renderTrace();
  updatePlayControls();
}

/* ----------------------------- 草稿/状态同步 ----------------------------- */

function prefillTutorialIfNeeded() {
  // 仅在新开局 S0、四槽皆空时预填教程举杯句（文档 §5.4：可替换的教程预填，不自动拼后续答案）
  if (!state || state.current.round !== 0) return;
  const active = state.current.activePlayerRules || [];
  const hasActive = active.some((r) => !!r);
  const hasDraft = draft.some((r) => !!r);
  if (!hasActive && !hasDraft) {
    draft[0] = newBaselineModel(0);
  }
}

function loadDraftFromState() {
  draft = [0, 1, 2, 3].map((i) => ruleToModel(state.current.activePlayerRules[i]));
  copyGuards = [false, false, false, false];
  copySourceKeys = [null, null, null, null];
  prefillTutorialIfNeeded();
  syncCheckboxesFromState();
}

function syncCheckboxesFromState() {
  const unlocked = state.current.unlocks.includes('become:Nonexistent');
  const chk = $('chk-unlock');
  chk.checked = unlocked;
  chk.disabled = unlocked;
  chk.parentElement.title = unlocked ? '当前快照已永久开放“不存在者”令牌（故事/实验解锁，回溯到更早快照前保持）' : '自由实验：允许玩家规则使用“不存在者”身份令牌';

  const grayOpen = state.current.activeGrayRules.includes('gray.N') || state.current.activeGrayRules.includes('gray.L');
  const rg = $('chk-ruling-gray');
  rg.checked = grayOpen;
  rg.disabled = grayOpen;
  rg.parentElement.title = grayOpen ? '当前快照已激活只读灰规 L/N（不可关闭或编辑）' : '裁定开放时以只读方式激活灰规 L/N（G 在证明成立后自动启用）';
}

function clientCopyGuardIssues() {
  const issues = [];
  for (let i = 0; i < 4; i += 1) {
    if (draft[i] && copyGuards[i]) {
      issues.push({
        code: 'COPY_REQUIRES_EDIT', ruleId: draft[i].id, path: `rules[${i}]`,
        message: '复制的规则尚未修改任何字段，至少修改一个字段后才能预演/提交（防止无意义重复）',
      });
    }
  }
  return issues;
}

function buildCommand(kind) {
  const rules = draft.map((m) => (m ? modelToRule(m) : null));
  return {
    kind,
    rules,
    activateGray: effectiveActivateGray(),
    grantUnlocks: effectiveGrants(),
  };
}

function currentPreviewKind() {
  const sel = $('preview-kind');
  return sel && sel.value === 'silentOpen' ? 'silentOpen' : 'ring';
}

function schedulePreview(opts = {}) {
  if (!state) return;
  if (opts.previewView) viewMode = 'preview';
  if (previewTimer) clearTimeout(previewTimer);
  const mySeq = ++previewSeq;
  previewBusy = true;
  preview = null;
  selectedStep = null;
  $('busy-indicator').hidden = false;
  const tabPrevPending = $('trace-tab-preview');
  if (tabPrevPending) tabPrevPending.disabled = true;
  renderPreviewPanel();
  updateHeader();
  renderTable();
  renderTrace();
  const guardIssues = clientCopyGuardIssues();
  if (guardIssues.length > 0) {
    previewTimer = setTimeout(() => {
      if (mySeq !== previewSeq) return;
      previewBusy = false;
      $('busy-indicator').hidden = true;
      preview = { ok: false, phase: 'validation', errors: guardIssues };
      renderAfterPreview();
    }, 30);
    return;
  }
  previewTimer = setTimeout(async () => {
    try {
      previewKindUsed = currentPreviewKind();
      const resp = await api('/api/preview', buildCommand(previewKindUsed));
      if (mySeq !== previewSeq) return;
      preview = resp;
      previewBusy = false;
      $('busy-indicator').hidden = true;
      if (!resp.ok && viewMode === 'preview') {
        // 预演失败时回退显示生效快照，错误留在预演面板
        viewMode = 'effective';
      }
      renderAfterPreview();
    } catch (err) {
      if (mySeq !== previewSeq) return;
      previewBusy = false;
      $('busy-indicator').hidden = true;
      preview = { ok: false, phase: 'simulation', abort: { code: 'CLIENT_ERROR', message: String(err.message || err), steps: 0 } };
      if (viewMode === 'preview') viewMode = 'effective';
      renderAfterPreview();
    }
  }, 180);
}

/* ----------------------------- 服务端动作 ----------------------------- */

async function refreshStateOnly() {
  const resp = await api('/api/state');
  if (resp.ok) state = resp.state;
}

function syncThreeD(snapshot, opts = {}) {
  if (!threeD || !snapshot) return;
  threeD.syncSnapshot(snapshot, opts);
}

function resetThreeDFromSnapshot() {
  if (state?.current) syncThreeD(state.current, { reset: true });
}

async function handleRunResponse(resp, kind, label, runCtx = {}) {
  if (resp.state) state = resp.state;
  previewSeq += 1; // 丢弃旧预演响应
  if (previewTimer) { clearTimeout(previewTimer); previewTimer = null; }
  previewBusy = false;
  $('busy-indicator').hidden = true;

  if (resp.ok) {
    if (kind === 'ring' || kind === 'silentOpen') {
      loadDraftFromState();
      setNotice('ok', `${label} 已提交并生效：第 ${state.current.round} 轮，完成度 ${state.current.goal.completion}/6，生成快照 ${state.current.snapshotId}（分支 ${state.current.branchId}）。`);
    } else if (resp.unchanged) {
      setNotice('warn', `${label}：目标已是当前焦点，未改变状态，也未新增快照。`);
    } else {
      setNotice('ok', `${label} 已提交：第 ${state.current.round} 轮，完成度 ${state.current.goal.completion}/6，生成快照 ${state.current.snapshotId}（分支 ${state.current.branchId}）。`);
    }
    if (state.chapter && state.chapter.stageId !== 'ending' && !state.chapter.endingAchieved) playContinued = false;
    viewMode = 'effective';
    selectedStep = null;
    preview = null;
    renderAll();
    // 真实提交成功且带真实 trace：按事件驱动 3D 举杯/钟响；其他真实输入（注视/离席/未变化）直接按快照复位并取消旧动画。
    if (!resp.unchanged && (kind === 'ring' || kind === 'silentOpen') && runCtx.prevSnapshot && Array.isArray(resp.trace)) {
      syncThreeD(state.current, { animate: true, prevSnapshot: runCtx.prevSnapshot, trace: resp.trace });
    } else {
      resetThreeDFromSnapshot();
    }
    schedulePreview();
    return { ok: true, submitted: !resp.unchanged, unchanged: !!resp.unchanged, phase: 'ok' };
  }

  if (resp.phase === 'validation') {
    preview = { ok: false, phase: 'validation', errors: resp.errors || [] };
    setNotice('error', `${label} 未提交：校验未通过（规则不进入槽位，不触发世界变化）。\n` + (resp.errors || []).map((e) => `${e.code}：${e.message}`).join('\n'));
    viewMode = 'effective';
    renderAll();
    resetThreeDFromSnapshot(); // 连续操作：取消过期动画，从当前生效快照复位
    return { ok: false, submitted: false, phase: 'validation' };
  }

  preview = { ok: false, phase: 'simulation', abort: resp.abort, trace: resp.trace || [] };
  const ab = resp.abort || {};
  setNotice('error', `${label} 被程序保护中止，已回滚整个输入，当前快照仍为 ${state.currentId}（未新增快照，未写入异常槽）。\n${ab.message || ''}（${ab.code || 'ABORT'}，步数 ${ab.steps ?? '—'}${ab.limit ? ` / 上限 ${ab.limit}` : ''}）`);
  viewMode = 'effective';
  selectedStep = null;
  renderAll();
  resetThreeDFromSnapshot(); // 中止/回滚：取消过期动画，从当前生效快照复位
  return { ok: false, submitted: true, phase: 'simulation' };
}

async function runRing(kind) {
  if (!state) return { ok: false, submitted: false, reason: 'no-state' };
  if (ringInFlight) return { ok: false, submitted: false, reason: 'in-flight' };
  const label = kind === 'ring' ? '敲钟运行' : '静默开轮';
  const guard = clientCopyGuardIssues();
  if (guard.length) {
    preview = { ok: false, phase: 'validation', errors: guard };
    setNotice('error', `${label} 未提交：${guard[0].message}`);
    viewMode = 'effective';
    renderAll();
    return { ok: false, submitted: false, phase: 'validation', reason: 'copy-guard' };
  }
  ringInFlight = true;
  $('btn-ring').disabled = true;
  $('btn-silent').disabled = true;
  $('btn-ring').setAttribute('aria-busy', 'true');
  const prevSnapshot = state.current;
  try {
    const resp = await api('/api/run', buildCommand(kind));
    return await handleRunResponse(resp, kind, label, { prevSnapshot });
  } catch (err) {
    setNotice('error', `${label} 请求失败：${err.message || err}`);
    resetThreeDFromSnapshot();
    return { ok: false, submitted: true, phase: 'network', error: String(err?.message || err) };
  } finally {
    ringInFlight = false;
    $('btn-ring').disabled = false;
    $('btn-silent').disabled = false;
    $('btn-ring').removeAttribute('aria-busy');
  }
}

async function doFocus(targetId) {
  if (!state) return;
  try {
    const resp = await api('/api/run', { kind: 'focus', targetId });
    await handleRunResponse(resp, 'focus', targetId === null ? '移开注视' : `注视 ${targetId}`);
  } catch (err) {
    setNotice('error', `注视请求失败：${err.message || err}`);
    resetThreeDFromSnapshot();
  }
}

async function manualLeave(guestId, seatId) {
  if (!state) return;
  try {
    const resp = await api('/api/run', { kind: 'manualLeave', guestId, seatId });
    await handleRunResponse(resp, 'manualLeave', `手动离席 ${guestId}@${seatId}`);
  } catch (err) {
    setNotice('error', `手动离席请求失败：${err.message || err}`);
    resetThreeDFromSnapshot();
  }
}

async function retainEvidence() {
  if (!state) return;
  const objectId = $('evidence-object').value;
  if (!objectId) { evidenceNote = { type: 'error', text: '当前没有无主杯可保留。' }; renderFocusEvidence(); return; }
  const replacing = !!state.evidence;
  if (replacing && !$('chk-evidence-confirm').checked) {
    evidenceNote = { type: 'error', text: '异常保留槽已有证据：替换需先勾选“确认替换已有证据”。' };
    renderFocusEvidence();
    return;
  }
  try {
    const resp = await api('/api/evidence', {
      action: replacing ? 'replace' : 'retain',
      objectId,
      conflictType: 'Ownerless',
      visiblePhenomenon: '悬空',
      sourceSnapshotId: state.current.snapshotId,
      confirmReplace: replacing,
    });
    if (resp.ok) {
      state = resp.state;
      $('chk-evidence-confirm').checked = false;
      evidenceNote = { type: 'ok', text: `${replacing ? '已替换' : '已保留'}：${objectId} 无主（Ownerless）异常证据；世界状态未改变，未自动执行任何规则。` };
      renderAll();
      schedulePreview({ previewView: true });
    } else {
      evidenceNote = { type: 'error', text: resp.message || resp.code || '保留失败' };
      renderFocusEvidence();
    }
  } catch (err) {
    evidenceNote = { type: 'error', text: err.message || String(err) };
    renderFocusEvidence();
  }
}

async function clearEvidence() {
  if (!state) return;
  try {
    const resp = await api('/api/evidence', { action: 'clear' });
    if (resp.ok) {
      state = resp.state;
      evidenceNote = { type: 'ok', text: '异常保留槽已清空；历史与时间线不受影响。' };
      renderAll();
      schedulePreview({ previewView: true });
    }
  } catch (err) {
    evidenceNote = { type: 'error', text: err.message || String(err) };
    renderFocusEvidence();
  }
}

async function backtrackTo(snapshotId) {
  if (!state) return;
  try {
    const resp = await api('/api/backtrack', { snapshotId });
    if (resp.state) state = resp.state;
    if (!resp.ok) {
      setNotice('error', resp.error || '回溯失败');
      renderAll();
      return;
    }
    loadDraftFromState();
    preview = null;
    previewSeq += 1;
    if (previewTimer) { clearTimeout(previewTimer); previewTimer = null; }
    viewMode = 'effective';
    selectedStep = null;
    playContinued = false;
    lastPlayStageId = null;
    const previewKindEl = $('preview-kind');
    if (previewKindEl) previewKindEl.value = 'ring';
    evidenceNote = { type: '', text: `已回溯到 ${snapshotId}；草稿已载入该快照的生效规则；异常保留槽仍为当前槽（不随回溯清除）。` };
    setNotice('ok', `已回溯到 ${snapshotId}（第 ${state.current.round} 轮，${state.current.goal.completion}/6，分支 ${state.current.branchId}）。之后运行会从有子节点的快照创建新分支。`);
    renderAll();
    resetThreeDFromSnapshot(); // 回溯/跳转：取消过期动画，直接按目标快照复位（如杯落碟）
    schedulePreview();
  } catch (err) {
    setNotice('error', `回溯请求失败：${err.message || err}`);
  }
}

async function resetSession() {
  try {
    const resp = await api('/api/reset', {});
    if (resp.ok) {
      state = resp.state;
      loadDraftFromState();
      $('preview-kind').value = 'ring';
      preview = null; previewSeq += 1;
      if (previewTimer) { clearTimeout(previewTimer); previewTimer = null; }
      viewMode = 'effective'; selectedStep = null; evidenceNote = null;
      playContinued = false; playHintLevel = 1; lastPlayStageId = null;
      playDiscoveryOpen = false; playDiscoveryRevealed = new Map(); playDiscoveryLockNote = new Set(); playDiscoveryFreshIds = new Set();
      playDiscoveryFreshHintIds = new Set(); lastSeenHintsUnlocked = new Map();
      lastSeenDiscoveryIds = new Set(); playDiscoveryInitialized = false;
      setNotice('ok', '已重置到 S0 初态（第 0 轮，0/6）；时间线、证据槽、灰规与解锁均已重置。');
      renderAll();
      resetThreeDFromSnapshot(); // 重开：取消过期动画，从 S0 快照复位
      schedulePreview();
    }
  } catch (err) {
    setNotice('error', `重置失败：${err.message || err}`);
  }
}

/* ----------------------------- 初始化与事件绑定 ----------------------------- */

function markThreeDFallback(reason) {
  const panel = $('view3d-panel');
  const status = $('view3d-status');
  const fallback = $('view3d-fallback');
  const text = $('view3d-fallback-text');
  const toggle = $('view3d-toggle2d');
  const metrics = $('view3d-metrics');
  const pausedText = '3D 已暂停 · 二维降级中（已清除 3D 帧率/绘制指标）';
  if (panel) panel.dataset.fallback = 'true';
  if (status) status.textContent = '二维降级中：3D 模块未启用，二维六席图与规则/判定仍可用';
  if (fallback) fallback.hidden = false;
  if (text) text.textContent = `实时 3D 不可用，已自动降级为二维六席图：${reason}`;
  if (metrics) metrics.textContent = pausedText;
  if (toggle) toggle.disabled = true;
  const table = $('panel-table');
  if (table) table.classList.remove('view3d-active');
  const zeroMetrics = () => ({ fps: 0, calls: 0, triangles: 0, points: 0, lines: 0, renderMs: 0 });
  window.__mystic3d = {
    ready: Promise.resolve({ ready: false, fallback: true, fallbackReason: reason }),
    getDebugState: () => ({ ready: false, fallback: true, fallbackReason: reason, loaded: false, metricsText: pausedText, metrics: zeroMetrics() }),
    getMetrics: zeroMetrics,
    syncSnapshot: () => {},
  };
}

function initThreeDView() {
  if (threeD || threeDInitPromise) return threeDInitPromise;
  threeDInitPromise = (async () => {
    try {
      const mod = await import('./three3d.js');
      const ctrl = mod.initThreeD({
        getSnapshot: () => state?.current || null,
        onRing: () => runRing('ring'),
        onFocus: (targetId) => { void doFocus(targetId); },
        onSelect: (id) => {
          const sel = $('focus-target');
          if (sel && id && [...sel.options].some((o) => o.value === id)) sel.value = id;
        },
      });
      threeD = ctrl;
      await ctrl.ready;
      if (state?.current && ctrl.loaded) ctrl.syncSnapshot(state.current, { reset: true });
      return ctrl;
    } catch (err) {
      const msg = err instanceof Error ? err.message : String(err);
      markThreeDFallback(msg);
      return null;
    }
  })();
  return threeDInitPromise;
}

async function init() {
  applyModeMounts();
  try {
    const resp = await api('/api/state');
    state = resp.state;
    loadDraftFromState();
    applyModeMounts();
    renderAll();
    schedulePreview();
    void initThreeDView();
  } catch (err) {
    setNotice('error', `无法读取引擎状态：${err.message || err}`);
    renderBanner();
  }

  $('mode-play').addEventListener('click', () => setMode('play'));
  $('mode-studio').addEventListener('click', () => setMode('studio'));
  $('play-undo').addEventListener('click', () => togglePlayFromButton('undo'));
  $('play-restart').addEventListener('click', () => togglePlayFromButton('restart'));
  $('play-toggle-causal').addEventListener('click', () => togglePlayFromButton('causal'));
  $('play-continue').addEventListener('click', () => togglePlayFromButton('continue'));
  $('btn-ring').addEventListener('click', () => runRing('ring'));
  $('btn-silent').addEventListener('click', () => runRing('silentOpen'));
  $('btn-reset').addEventListener('click', () => resetSession());
  $('btn-focus').addEventListener('click', () => doFocus($('focus-target').value));
  $('btn-focus-clear').addEventListener('click', () => doFocus(null));
  $('btn-evidence-retain').addEventListener('click', () => retainEvidence());
  $('btn-evidence-clear').addEventListener('click', () => clearEvidence());
  $('chk-evidence-confirm').addEventListener('change', () => renderFocusEvidence());
  $('chk-unlock').addEventListener('change', () => {
    // 未提交前切换解锁会改变草稿校验口径，触发预演
    renderEditor();
    schedulePreview({ previewView: true });
  });
  $('chk-ruling-gray').addEventListener('change', () => schedulePreview({ previewView: true }));
  $('preview-kind').addEventListener('change', () => schedulePreview({ previewView: true }));
  $('trace-tab-effective').addEventListener('click', () => { viewMode = 'effective'; renderHeaderAndViews(); });
  $('trace-tab-preview').addEventListener('click', () => {
    if (preview && preview.ok) { viewMode = 'preview'; renderHeaderAndViews(); }
  });
  $('score-card').addEventListener('click', () => {
    const s = latestScoreStep(displayView());
    if (s !== null) jumpToStep(s);
  });

  document.addEventListener('keydown', (ev) => {
    if ((ev.ctrlKey || ev.metaKey) && ev.key === 'Enter') {
      ev.preventDefault();
      runRing('ring');
    } else if (ev.altKey && ev.key === 'Enter') {
      ev.preventDefault();
      runRing('silentOpen');
    }
  });
}

/* ----------------------------- 第三阶段：试玩引导模式 ----------------------------- */

function applyModeMounts() {
  const isPlay = uiMode === 'play';
  const playRoot = $('play-root');
  const studioRoot = $('studio-root');
  if (playRoot) playRoot.hidden = !isPlay;
  if (studioRoot) studioRoot.hidden = isPlay;
  const modePlay = $('mode-play');
  const modeStudio = $('mode-studio');
  if (modePlay) {
    modePlay.classList.toggle('active', isPlay);
    modePlay.setAttribute('aria-selected', String(isPlay));
  }
  if (modeStudio) {
    modeStudio.classList.toggle('active', !isPlay);
    modeStudio.setAttribute('aria-selected', String(!isPlay));
  }
  document.body.classList.toggle('ui-play', isPlay);
  document.body.classList.toggle('ui-studio', !isPlay);
  if (!isPlay) document.body.dataset.phase = '';
  const map = isPlay
    ? {
        'panel-slots': 'play-workshop-mount',
        'panel-gray': 'play-gray-mount',
        'panel-table': 'play-table-mount',
        'panel-preview': 'play-preview-mount',
        'panel-trace': 'play-trace-mount',
        'panel-timeline': 'play-timeline-mount',
      }
    : {
        'panel-slots': 'studio-slots-mount',
        'panel-gray': 'studio-gray-mount',
        'panel-table': 'studio-table-mount',
        'panel-preview': 'studio-preview-mount',
        'panel-trace': 'studio-trace-mount',
        'panel-timeline': 'studio-timeline-mount',
      };
  for (const [panelId, mountId] of Object.entries(map)) {
    const panel = $(panelId);
    const mount = $(mountId);
    if (panel && mount && panel.parentElement !== mount) mount.appendChild(panel);
  }
}

function setMode(mode, refresh = true) {
  uiMode = mode === 'studio' ? 'studio' : 'play';
  applyModeMounts();
  if (refresh && state) {
    if (uiMode === 'play') {
      renderPlayStory();
      updatePlayControls();
      document.body.dataset.phase = state.chapter?.presentation?.phase || 'mist';
    } else {
      document.body.dataset.phase = '';
    }
    renderTable();
    renderPreviewPanel();
    renderTrace();
    renderTimeline();
    updateHeader();
  }
}

function hintLevelFor(ch) {
  return Math.max(1, Math.min(3, playHintLevel));
}

function updatePlayControls() {
  if (!state?.chapter) return;
  const ch = state.chapter;
  const undo = $('play-undo');
  if (undo) {
    const parentId = state.current.parentId;
    undo.disabled = !parentId;
    undo.title = parentId ? `回溯到上一提交点 ${parentId}` : '已在 S0 起点，没有更早快照可回溯';
  }
  const cont = $('play-continue');
  if (cont) cont.hidden = !(ch.stageId === 'ending' && !playContinued);
  const toggle = $('play-toggle-causal');
  if (toggle) {
    toggle.textContent = playCausalOpen ? '收起因果与预演' : '展开因果与预演';
    toggle.setAttribute('aria-expanded', String(playCausalOpen));
  }
  const wrap = $('play-causal-wrap');
  if (wrap) wrap.hidden = !playCausalOpen;
  const grayDetails = $('play-gray-details');
  const hasGray = (state.current.activeGrayRules || []).length > 0;
  if (grayDetails) grayDetails.hidden = !hasGray;
}

function renderPlayStory() {
  const host = $('play-story');
  if (!host) return;
  const ch = state?.chapter;
  if (!state || !ch) {
    host.textContent = '正在读取章节状态…';
    return;
  }
  const playRoot = $('play-root');
  if (playRoot) {
    playRoot.classList.remove('phase-mist', 'phase-cloud', 'phase-overlap');
    playRoot.classList.add(`phase-${ch.presentation.phase}`);
  }
  if (uiMode === 'play') document.body.dataset.phase = ch.presentation.phase;

  // 阶段变化时回到第一层提示；保留用户在本阶段内选择的提示层级
  if (lastPlayStageId !== ch.stageId) {
    playHintLevel = 1;
    lastPlayStageId = ch.stageId;
  }
  if (ch.stageId !== 'ending' && !ch.endingAchieved) playContinued = false;
  if (ch.stageId === 'free') playContinued = true;

  host.textContent = '';
  host.dataset.stage = ch.stageId;
  host.dataset.phase = ch.presentation.phase;

  const kicker = h('div', { class: 'story-kicker' },
    h('span', {}, `第 ${state.current.round} 轮 · 第 ${Math.min(ch.stageIndex + 1, ch.stepsTotal)}/${ch.stepsTotal} 步`),
    h('span', { class: `phase-chip ${ch.presentation.phase}`, id: 'play-phase-chip', title: '相位由当前真实快照推导，不随预演推进' },
      `${ch.presentation.phaseLabel} ${ch.presentation[ch.presentation.phase]}%`),
  );
  host.appendChild(kicker);
  host.appendChild(h('h2', { class: 'story-title', id: 'play-story-title' }, ch.title));
  host.appendChild(h('p', { class: 'story-narrative', id: 'play-story-narrative' }, ch.narrative));
  host.appendChild(h('div', { class: 'story-goal', id: 'play-story-goal' }, h('strong', {}, '这一小步：'), ch.goalText));

  const badges = h('div', { class: 'story-badges', id: 'play-story-badges' });
  if (ch.storyEnding) badges.appendChild(h('span', { class: 'badge badge-effective', id: 'badge-safe-ending' }, '安全结局 6/6'));
  else if (ch.endingAchieved) badges.appendChild(h('span', { class: 'badge badge-effective', id: 'badge-safe-ending' }, '本分支曾达成安全结局'));
  if (ch.sandboxComplete && !ch.storyEnding) {
    badges.appendChild(h('span', { class: 'badge badge-preview', id: 'badge-sandbox-complete' },
      ch.dangerousCompletion ? '危险 6/6（沙盒完成，非安全结局）' : '沙盒 6/6（非安全结局）'));
  }
  if (ch.endingAchieved && !ch.storyEnding) badges.appendChild(h('span', { class: 'badge badge-preview' }, `当前 ${state.current.goal.completion}/6 · 自由实验`));
  if (ch.stageId === 'ending' && playContinued) badges.appendChild(h('span', { class: 'badge badge-preview' }, '继续实验已开启'));
  if (badges.children.length) host.appendChild(badges);

  const progress = h('div', { class: 'story-progress', id: 'play-progress', 'aria-label': '章节进度' });
  for (const step of ch.steps) {
    progress.appendChild(h('span', {
      class: `story-dot ${step.state}`,
      title: step.state === 'done' ? `${step.label} · 已完成` : step.state === 'current' ? `${step.label} · 当前` : '后续步骤',
      'aria-label': step.state === 'done' ? `${step.label} 已完成` : step.state === 'current' ? `${step.label} 当前` : '后续步骤',
    }, step.state === 'done' ? '✓' : String(step.index + 1)));
  }
  host.appendChild(progress);

  // 分级提示：只给文字提示，绝不自动填规则
  const level = hintLevelFor(ch);
  const hint = ch.hints.find((x) => x.level === level) || ch.hints[0];
  const hintBox = h('div', { class: 'hint-box', id: 'play-hint' },
    h('div', { class: 'hint-head' },
      h('span', {}, `提示 ${level}/3 · 只看需要的一层`),
      h('span', { class: 'subtle' }, level === 1 ? '轻提示' : level === 2 ? '方法提示' : '词块提示'),
    ),
    h('div', { class: 'hint-text', id: 'play-hint-text' }, hint ? hint.text : ''),
  );
  const hintControls = h('div', { class: 'hint-controls' });
  for (const lvl of [1, 2, 3]) {
    hintControls.appendChild(h('button', {
      type: 'button', class: `btn btn-tiny hint-level-btn${lvl === level ? ' active' : ''}`, id: `play-hint-${lvl}`,
      title: lvl === 1 ? '轻提示' : lvl === 2 ? '方法提示' : '更具体的词块提示（不自动填入）',
      onclick: () => { playHintLevel = lvl; renderPlayStory(); },
    }, `提示 ${lvl}`));
  }
  hintBox.appendChild(hintControls);
  host.appendChild(hintBox);

  if (ch.warnings && ch.warnings.length) {
    const warn = h('ul', { class: 'story-warnings', id: 'play-warnings' });
    for (const w of ch.warnings) warn.appendChild(h('li', {}, w));
    host.appendChild(warn);
  }

  // 相位权重与真实原因
  const meter = h('div', { class: 'phase-meter', id: 'play-phase-meter' },
    h('span', { class: 'subtle' }, `黑雾 ${ch.presentation.mist}%`),
    h('div', { class: 'phase-bar', title: `黑雾 ${ch.presentation.mist}% · 云海 ${ch.presentation.cloud}% · 交叠 ${ch.presentation.overlap}%` },
      h('span', { class: 'seg-mist', style: `width:${ch.presentation.mist}%` }),
      h('span', { class: 'seg-cloud', style: `width:${ch.presentation.cloud}%` }),
      h('span', { class: 'seg-overlap', style: `width:${ch.presentation.overlap}%` }),
    ),
    h('span', { class: 'subtle' }, `云海 ${ch.presentation.cloud}%`),
    h('span', { class: 'subtle' }, `交叠 ${ch.presentation.overlap}%`),
  );
  host.appendChild(meter);
  if (ch.presentation.reasons.length) {
    const reasons = h('ul', { class: 'phase-reasons', id: 'play-phase-reasons' });
    for (const r of ch.presentation.reasons.slice(0, 5)) reasons.appendChild(h('li', {}, r));
    host.appendChild(reasons);
  }

  // 五名失踪守界员/空白工牌伏笔与第六席
  const sixthNote = ch.endingAchieved
    ? '名字褪去，重新空白'
    : ch.milestones.operatorGuest
      ? '浮现操作者名（登记中）'
      : '空白，递向桌外';
  const wardenStrip = h('div', { class: 'warden-strip', id: 'play-wardens' },
    h('div', { class: 'warden-strip-title' }, '桌上五名守界员：断光面罩，五张空白工牌；第六张空白工牌一直递向第六席。'),
    h('div', { class: 'warden-cards' },
      ...Array.from({ length: 5 }, (_, i) => h('span', { class: 'warden-card' },
        h('span', { class: 'mask-icon', 'aria-hidden': 'true' }, '◡'),
        `守界员 0${i + 1} · 工牌`, h('span', { class: 'blank-badge', title: '空白工牌' }),
      )),
      h('span', { class: 'warden-card', id: 'play-sixth-badge' },
        '第六席 · ', h('span', { class: 'blank-badge', title: sixthNote }), ` ${sixthNote}`,
      ),
    ),
  );
  host.appendChild(wardenStrip);
  host.appendChild(renderDiscoveryLog());

  if (ch.endingAchieved || ch.stageId === 'ruling' || ch.stageId === 'ending') {
    const rulesBox = h('div', { class: 'ending-rules', id: 'play-ending-rules' },
      h('div', { class: 'subtle' }, '留在桌上的两条灰色规则（只读）'),
      ...ch.endingText.map((t) => h('div', {}, h('span', { class: 'rule-mark' }, '◆'), t)),
    );
    host.appendChild(rulesBox);
  }
}

function renderDiscoveryLog() {
  const d = state?.discoveries;
  if (!d) return h('div', {});
  const currentIds = new Set(d.entries.filter((e) => e.discovered).map((e) => e.id));
  const newlySeen = new Set([...currentIds].filter((id) => !lastSeenDiscoveryIds.has(id)));
  if (playDiscoveryInitialized && newlySeen.size > 0) {
    playDiscoveryFreshIds = newlySeen;
    playDiscoveryOpen = true;
  } else {
    playDiscoveryFreshIds = new Set();
  }
  // 渐进线索解锁：已有发现/第 2 轮后，相关路线会解锁更细线索；手记自动展开并标“新线索已解锁”。
  const currentHints = new Map(d.entries.map((e) => [e.id, e.hintsUnlocked || 1]));
  const newlyUnlockedHintIds = new Set(
    [...currentHints.entries()]
      .filter(([id, count]) => count > (lastSeenHintsUnlocked.get(id) ?? 1))
      .map(([id]) => id)
      .filter((id) => !currentIds.has(id)),
  );
  if (playDiscoveryInitialized && newlyUnlockedHintIds.size > 0) {
    playDiscoveryFreshHintIds = newlyUnlockedHintIds;
    playDiscoveryOpen = true;
    for (const id of newlyUnlockedHintIds) playDiscoveryLockNote.delete(id);
  } else {
    playDiscoveryFreshHintIds = new Set();
  }
  lastSeenHintsUnlocked = currentHints;
  lastSeenDiscoveryIds = currentIds;
  playDiscoveryInitialized = true;

  const sixLabel = d.currentSix
    ? (state.chapter?.dangerousCompletion ? '当前 6/6（危险完成，非安全脱身）' : '当前 6/6（沙盒完成，非安全脱身）')
    : `当前完成度 ${d.currentCompletion}/6`;
  const safeLabel = d.safeEscapeCurrent
    ? '安全脱身：当前已达成'
    : d.safeEscapeAchieved
      ? '安全脱身：本分支曾达成'
      : '安全脱身：未达成';

  const box = h('div', { class: 'discovery-log', id: 'play-discovery' },
    h('div', { class: 'discovery-head' },
      h('strong', {}, `桌面手记 · 已发现 ${d.discoveredCount}/${d.total}`),
      h('span', { class: 'subtle' }, '发现 ≠ 6/6 ≠ 安全脱身'),
    ),
    h('div', { class: 'discovery-tally', id: 'play-discovery-tally' },
      h('span', { class: `tally-chip${d.discoveredCount > 0 ? ' on' : ''}`, id: 'tally-discoveries' }, `路线发现 ${d.discoveredCount}/${d.total}`),
      h('span', { class: `tally-chip${d.currentSix ? ' on' : ''}`, id: 'tally-six' }, sixLabel),
      h('span', { class: `tally-chip${d.safeEscapeAchieved ? ' good' : ''}`, id: 'tally-safe' }, safeLabel),
    ),
  );

  const details = h('details', {
    class: 'discovery-list', id: 'play-discovery-details',
    ...(playDiscoveryOpen ? { open: 'open' } : {}),
  });
  details.addEventListener('toggle', () => { playDiscoveryOpen = details.open; });
  const summary = h('summary', {}, '翻看桌面手记（未发现的条目只给轻提示）');
  details.appendChild(summary);
  details.appendChild(h('p', { class: 'small-note discovery-intro' },
    '世界没有唯一的正确解释。这里只记录真实照做过的后果；未发现的条目只有轻提示，追加线索会随你的探索逐层出现，且不会直接给出配方。'));

  for (const e of d.entries) {
    const fresh = playDiscoveryFreshIds.has(e.id);
    const card = h('div', {
      class: `discovery-item ${e.discovered ? `discovered cat-${e.category}` : 'undiscovered'}${fresh ? ' fresh' : ''}`,
      id: `discovery-${e.id}`,
      'data-route': e.id,
      'data-discovered': e.discovered ? 'true' : 'false',
      ...(e.category ? { 'data-category': e.category } : {}),
    });
    if (e.discovered) {
      card.appendChild(h('div', { class: 'discovery-item-head' },
        h('span', { class: 'discovery-mark', 'aria-hidden': 'true' }, '◆'),
        h('strong', {}, e.title || '已发现的路线'),
        h('span', { class: 'discovery-cat' }, e.categoryLabel || '已发现'),
        fresh ? h('span', { class: 'badge badge-effective discovery-new' }, '新发现') : null,
      ));
      card.appendChild(h('p', { class: 'discovery-observed' }, h('span', { class: 'small-note' }, '看到了：'), e.observed || ''));
      card.appendChild(h('p', { class: 'discovery-meaning' }, h('span', { class: 'small-note' }, '意味着：'), e.meaning || ''));
      card.appendChild(h('div', { class: 'discovery-meta small-note' },
        `首次出现：${e.firstSnapshotId}（第 ${e.firstRound} 轮） · ${e.activeInCurrent ? '当前快照仍可见' : '仅留在这条分支的记录里'}`));
    } else {
      const unlocked = Math.max(1, Math.min(3, e.hintsUnlocked || 1));
      const revealed = Math.max(0, Math.min(unlocked - 1, playDiscoveryRevealed.get(e.id) || 0));
      const canRevealMore = revealed < unlocked - 1;
      const allUnlockedRevealed = revealed >= 2 || (revealed >= unlocked - 1 && unlocked >= 3);
      const hasFreshHint = playDiscoveryFreshHintIds.has(e.id) && canRevealMore;
      card.appendChild(h('div', { class: 'discovery-item-head' },
        h('span', { class: 'discovery-mark', 'aria-hidden': 'true' }, '◇'),
        h('strong', {}, '？？？'),
        h('span', { class: 'discovery-cat' }, '未发现'),
        hasFreshHint ? h('span', { class: 'badge badge-preview discovery-new-hint' }, '新线索已解锁') : null,
      ));
      card.appendChild(h('p', { class: 'discovery-hint' }, h('span', { class: 'small-note' }, '轻提示：'), e.hint1));
      if (revealed >= 1 && e.hint2) {
        card.appendChild(h('p', { class: 'discovery-hint more' }, h('span', { class: 'small-note' }, '再看一点：'), e.hint2));
      }
      if (revealed >= 2 && e.hint3) {
        card.appendChild(h('p', { class: 'discovery-hint more' }, h('span', { class: 'small-note' }, '再细一点：'), e.hint3));
      }
      if (!allUnlockedRevealed) {
        card.appendChild(h('button', {
          type: 'button', class: 'btn btn-tiny btn-ghost discovery-more-btn', id: `discovery-more-${e.id}`,
          title: '线索随探索渐进解锁；任何一层都只给方向，不自动填写规则',
          onclick: () => {
            const nowRevealed = playDiscoveryRevealed.get(e.id) || 0;
            if (canRevealMore) {
              playDiscoveryRevealed.set(e.id, Math.min(unlocked - 1, nowRevealed + 1));
              playDiscoveryLockNote.delete(e.id);
              playDiscoveryFreshHintIds.delete(e.id);
            } else {
              playDiscoveryLockNote.add(e.id);
            }
            renderPlayStory();
          },
        }, '再看一点'));
      }
      if (playDiscoveryLockNote.has(e.id) && !canRevealMore) {
        card.appendChild(h('p', { class: 'discovery-lock-note small-note', id: `discovery-lock-${e.id}` },
          unlocked >= 3
            ? '这条的线索已经全部翻完；还是没想通的话，换一种主体或条件再试试。'
            : '线索还没到：先亲手运行世界，或尝试与它相关的规则；探索越深，再多一点方向。'));
      }
    }
    details.appendChild(card);
  }
  box.appendChild(details);
  return box;
}

function togglePlayFromButton(kind) {
  if (!state) return;
  if (kind === 'undo') {
    const parent = state.current.parentId;
    if (parent) {
      playContinued = false;
      void backtrackTo(parent);
    }
  } else if (kind === 'restart') {
    playContinued = false;
    playHintLevel = 1;
    lastPlayStageId = null;
    playCausalOpen = false;
    void resetSession();
  } else if (kind === 'causal') {
    playCausalOpen = !playCausalOpen;
    updatePlayControls();
    if (playCausalOpen) {
      renderPreviewPanel();
      renderTrace();
      renderTimeline();
    }
  } else if (kind === 'continue') {
    playContinued = true;
    setNotice('ok', '结局记录已保留在这条分支：可以继续自由实验；预演不会写入世界，只有“敲钟运行 / 静默开轮”等真实输入才会开启新快照。');
    renderPlayStory();
    updatePlayControls();
    const slots = $('panel-slots');
    if (slots && slots.scrollIntoView) slots.scrollIntoView({ block: 'start', behavior: 'smooth' });
  }
}

function renderHeaderAndViews() {
  updateHeader();
  renderTable();
  renderTrace();
}

window.addEventListener('DOMContentLoaded', init);

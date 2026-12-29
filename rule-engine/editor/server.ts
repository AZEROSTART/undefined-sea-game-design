/**
 * 《谜向》第二阶段本地编辑器服务。
 * 只监听 127.0.0.1；直接复用 rule-engine/src 的真实 TypeScript 引擎（Node 原生类型擦除），
 * 不复制任何判定逻辑。前端为静态中文页面，无构建步骤、无第三方依赖。
 *
 * 启动：node editor/server.ts [--port 4173]
 */
import { createServer, type IncomingMessage, type ServerResponse } from 'node:http';
import { readFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

import { RuleEngine, deriveChapterState, deriveDiscoveries, validateDraft } from '../src/index.ts';
import type { EvidenceSlot, RunCommand, Snapshot, ValidationIssue } from '../src/index.ts';
import { STATIC_SECURITY_HEADERS, resolveStaticRoute } from './static-routes.ts';

const HERE = dirname(fileURLToPath(import.meta.url));
const PUBLIC_DIR = resolve(HERE, 'public');

function parsePort(): number {
  const args = process.argv.slice(2);
  const idx = args.indexOf('--port');
  if (idx >= 0 && args[idx + 1]) {
    const n = Number(args[idx + 1]);
    if (Number.isInteger(n) && n > 0 && n < 65536) return n;
  }
  const envPort = Number(process.env.PORT);
  if (Number.isInteger(envPort) && envPort > 0 && envPort < 65536) return envPort;
  return 4173;
}

const PORT = parsePort();
let engine = new RuleEngine();

function buildState() {
  const current = engine.getCurrent();
  const timeline = Array.from(engine.timeline.values()).map((s: Snapshot) => ({
    snapshotId: s.snapshotId,
    parentId: s.parentId,
    branchId: s.branchId,
    round: s.round,
    completion: s.goal.completion,
    resolvedSeats: s.goal.resolvedSeats,
    children: [...s.children],
    inputKind: s.inputRecord?.command ?? 'root',
    resultHash: s.resultHash,
    isCurrent: s.snapshotId === engine.currentId,
  }));
  const grayRules = Object.values(engine.grayRules).map((r) => ({
    id: r.id,
    label: r.label ?? r.id,
    ownerKind: r.ownerKind,
    autoActivateOnProof: !!r.autoActivateOnProof,
    conditionCount: (r.conditions?.length ?? 0) + (r.exception ? 1 : 0),
    hasConditions: (r.conditions?.length ?? 0) > 0,
    hasException: !!r.exception,
  }));
  return {
    current,
    timeline,
    chapter: deriveChapterState(engine),
    // 十条路线的发现投影（只读、TS-only）：与章节阶段/结局判定分开，不改变既有结局条件。
    discoveries: deriveDiscoveries(engine),
    evidence: engine.getEvidence(),
    grayRules,
    limits: engine.limits,
    seed: engine.seed,
    version: engine.version,
    currentId: engine.currentId,
  };
}

function compactOutcome(outcome: ReturnType<RuleEngine['submit']>) {
  if (outcome.ok) {
    return {
      ok: true,
      unchanged: !!outcome.unchanged,
      steps: outcome.steps,
      snapshotId: outcome.snapshot.snapshotId,
      // 仅原样附带真实引擎产出的事件追踪，供 3D 表现层按真实提交事件驱动举杯/钟响；不参与判定。
      trace: outcome.trace,
      eventLog: outcome.snapshot.eventLog,
    };
  }
  if (outcome.phase === 'validation') {
    return { ok: false, phase: 'validation', errors: outcome.errors };
  }
  return { ok: false, phase: 'simulation', abort: outcome.abort, trace: outcome.trace };
}

function sendJson(res: ServerResponse, status: number, body: unknown): void {
  const text = JSON.stringify(body);
  res.writeHead(status, {
    ...STATIC_SECURITY_HEADERS,
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store',
    'Content-Length': Buffer.byteLength(text),
  });
  res.end(text);
}

async function readJson(req: IncomingMessage): Promise<Record<string, unknown>> {
  const chunks: Buffer[] = [];
  let total = 0;
  for await (const chunk of req) {
    const buf = Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk);
    total += buf.length;
    if (total > 2_000_000) throw new Error('请求体过大');
    chunks.push(buf);
  }
  if (chunks.length === 0) return {};
  const parsed = JSON.parse(Buffer.concat(chunks).toString('utf8'));
  if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) throw new Error('请求体必须是 JSON 对象');
  return parsed as Record<string, unknown>;
}

function normalizeCommand(body: Record<string, unknown>): RunCommand {
  const kind = body.kind;
  if (kind === 'ring' || kind === 'silentOpen') {
    const command: RunCommand = { kind };
    if (body.rules !== undefined) command.rules = body.rules as RunCommand['rules'];
    if (Array.isArray(body.activateGray)) command.activateGray = body.activateGray.map(String);
    if (Array.isArray(body.grantUnlocks)) command.grantUnlocks = body.grantUnlocks.map(String);
    return command;
  }
  if (kind === 'focus') {
    return { kind: 'focus', targetId: (body.targetId ?? null) as string | null };
  }
  if (kind === 'manualLeave') {
    return { kind: 'manualLeave', guestId: String(body.guestId ?? ''), seatId: String(body.seatId ?? '') };
  }
  return { kind: String(kind) as RunCommand['kind'] };
}

function validateEvidenceDraft(body: Record<string, unknown>): { objectId: string; conflictType?: 'Ownerless'; visiblePhenomenon?: string; sourceSnapshotId?: string } | null {
  const objectId = typeof body.objectId === 'string' ? body.objectId : '';
  if (!objectId) return null;
  return {
    objectId,
    conflictType: 'Ownerless',
    visiblePhenomenon: typeof body.visiblePhenomenon === 'string' ? body.visiblePhenomenon : '悬空',
    ...(typeof body.sourceSnapshotId === 'string' ? { sourceSnapshotId: body.sourceSnapshotId } : {}),
  };
}

async function handleApi(req: IncomingMessage, res: ServerResponse, pathname: string): Promise<void> {
  try {
    if (req.method === 'GET' && pathname === '/api/state') {
      sendJson(res, 200, { ok: true, state: buildState() });
      return;
    }
    if (req.method === 'GET' && pathname === '/api/health') {
      sendJson(res, 200, { ok: true, currentId: engine.currentId, snapshots: engine.timeline.size });
      return;
    }
    if (req.method !== 'POST') {
      sendJson(res, 405, { ok: false, error: 'METHOD_NOT_ALLOWED' });
      return;
    }
    const body = await readJson(req);
    if (pathname === '/api/preview') {
      const command = normalizeCommand(body);
      // 额外做一次草稿校验以便前端定位到具体槽（仍完全复用引擎白名单；preview 自身也校验）。
      if ((command.kind === 'ring' || command.kind === 'silentOpen') && command.rules !== undefined) {
        const base = engine.getCurrent();
        const grants = Array.isArray(command.grantUnlocks) ? command.grantUnlocks : [];
        const unlocks = [...new Set([...base.unlocks, ...grants])].sort();
        const issues: ValidationIssue[] = validateDraft(command.rules, { world: base.world, unlocks });
        if (issues.length > 0) {
          sendJson(res, 200, { ok: false, phase: 'validation', errors: issues });
          return;
        }
      }
      const outcome = engine.preview(command);
      if (!outcome.ok) {
        if (outcome.phase === 'validation') {
          sendJson(res, 200, { ok: false, phase: 'validation', errors: outcome.errors });
        } else {
          sendJson(res, 200, {
            ok: false,
            phase: 'simulation',
            abort: outcome.abort,
            trace: outcome.trace,
            baseSnapshotId: outcome.baseSnapshot.snapshotId,
          });
        }
        return;
      }
      sendJson(res, 200, {
        ok: true,
        unchanged: !!outcome.unchanged,
        baseSnapshotId: outcome.baseSnapshot.snapshotId,
        baseGoal: outcome.baseSnapshot.goal,
        core: outcome.core,
        evidenceAtInput: outcome.evidenceAtInput,
      });
      return;
    }
    if (pathname === '/api/run') {
      const command = normalizeCommand(body);
      const outcome = engine.submit(command);
      sendJson(res, 200, { ...compactOutcome(outcome), state: buildState() });
      return;
    }
    if (pathname === '/api/evidence') {
      const action = String(body.action ?? '');
      if (action === 'clear') {
        engine.clearEvidence();
        sendJson(res, 200, { ok: true, state: buildState() });
        return;
      }
      if (action === 'retain' || action === 'replace') {
        const input = validateEvidenceDraft(body);
        if (!input) {
          sendJson(res, 200, { ok: false, code: 'BAD_EVIDENCE_INPUT', message: '缺少要保留的对象 ID' });
          return;
        }
        const outcome =
          action === 'replace'
            ? engine.replaceEvidence(input)
            : engine.retainEvidence(input, { confirmReplace: body.confirmReplace === true });
        sendJson(res, 200, { ...outcome, state: buildState() });
        return;
      }
      sendJson(res, 400, { ok: false, error: '未知证据操作' });
      return;
    }
    if (pathname === '/api/backtrack') {
      const snapshotId = String(body.snapshotId ?? '');
      const out = engine.backtrack(snapshotId);
      if (!out.ok) {
        sendJson(res, 200, { ok: false, error: out.error, state: buildState() });
        return;
      }
      sendJson(res, 200, { ok: true, state: buildState() });
      return;
    }
    if (pathname === '/api/reset') {
      engine = new RuleEngine();
      sendJson(res, 200, { ok: true, state: buildState() });
      return;
    }
    sendJson(res, 404, { ok: false, error: 'NOT_FOUND' });
  } catch (err) {
    const message = err instanceof Error ? err.message : String(err);
    sendJson(res, 500, { ok: false, error: 'SERVER_ERROR', message });
  }
}

async function handleStatic(req: IncomingMessage, res: ServerResponse, pathname: string): Promise<void> {
  if (pathname === '/favicon.ico') {
    res.writeHead(204, { ...STATIC_SECURITY_HEADERS, 'Cache-Control': 'public, max-age=3600' });
    res.end();
    return;
  }
  const route = resolveStaticRoute(pathname);
  if (!route) {
    res.writeHead(404, { ...STATIC_SECURITY_HEADERS, 'Content-Type': 'text/plain; charset=utf-8' });
    res.end('未开放该资源');
    return;
  }
  const filePath = resolve(PUBLIC_DIR, route.file);
  if (!filePath.startsWith(`${PUBLIC_DIR}/`)) {
    res.writeHead(403, { ...STATIC_SECURITY_HEADERS });
    res.end('Forbidden');
    return;
  }
  try {
    const data = await readFile(filePath);
    res.writeHead(200, {
      ...STATIC_SECURITY_HEADERS,
      'Content-Type': route.contentType,
      'Cache-Control': pathname.startsWith('/runtime/') || pathname.startsWith('/vendor/')
        ? 'public, max-age=3600'
        : 'no-store',
      'Content-Length': data.length,
    });
    res.end(req.method === 'HEAD' ? undefined : data);
  } catch {
    res.writeHead(404, { ...STATIC_SECURITY_HEADERS, 'Content-Type': 'text/plain; charset=utf-8' });
    res.end('未找到页面');
  }
}

const server = createServer((req, res) => {
  const url = new URL(req.url ?? '/', `http://127.0.0.1:${PORT}`);
  let pathname: string;
  try {
    pathname = decodeURIComponent(url.pathname);
  } catch {
    res.writeHead(400, { 'Content-Type': 'text/plain; charset=utf-8' });
    res.end('Bad Request');
    return;
  }
  if (pathname.startsWith('/api/')) {
    void handleApi(req, res, pathname);
  } else if (req.method === 'GET' || req.method === 'HEAD') {
    void handleStatic(req, res, pathname);
  } else {
    res.writeHead(405, { ...STATIC_SECURITY_HEADERS });
    res.end('Method Not Allowed');
  }
});

server.listen(PORT, '127.0.0.1', () => {
  console.log(`《谜向》规则编辑器已启动：http://127.0.0.1:${PORT}/`);
  console.log('只监听本机回环地址；按 Ctrl+C 停止。');
});

process.on('SIGINT', () => {
  server.close(() => process.exit(0));
});
process.on('SIGTERM', () => {
  server.close(() => process.exit(0));
});

export type { EvidenceSlot };

/* 《谜向》第六席实时 3D 视图（本地 three.js + GLTFLoader）。
 * 只做表现与拾取：不改模型文件、不复制规则判定；所有状态与输入仍由 app.js -> server.ts -> 真实引擎完成。
 * 姿态/事件规划/多命中解析复用 ./three3d-core.js，并与 Node 同步测试共用。 */
import * as THREE from 'three';
import { GLTFLoader } from '/vendor/loaders/GLTFLoader.js';
import {
  CUP_IDS,
  CupViewAnimator,
  bellEventTimes,
  computeDisplayPose,
  createBellTriggerGate,
  cupPhaseLabel,
  describeWorldCup,
  indexManifest,
  pickFromHits,
  resolveHitStack,
} from './three3d-core.js';

const CAMERA_NAMES = ['Hero', 'Survey'];
const RUNTIME_GLB = '/runtime/sixth.glb';
const RUNTIME_NODES = '/runtime/nodes.json';

function hasWebGL() {
  if (typeof window === 'undefined' || !window.WebGLRenderingContext) return false;
  const probe = document.createElement('canvas');
  try {
    const gl = probe.getContext('webgl2') || probe.getContext('webgl');
    if (!gl) return false;
    const lose = gl.getExtension('WEBGL_lose_context');
    if (lose) lose.loseContext();
    return true;
  } catch {
    return false;
  }
}

function shortId(id) {
  return String(id || '').replace(/^(guest|seat|cup|badge|reflection)\./, (m) => m);
}

/**
 * 初始化 3D 控制器。所有回调都只转发到 app.js 的既有流程：
 * - onRing(): 复用 runRing('ring')（提交草稿并敲钟开轮）
 * - onFocus(targetId | null): 复用 doFocus()（原有注视输入）
 * - onSelect(id | null): 选中对象变化（同步原有注视下拉）
 * - getSnapshot(): 取当前生效快照（不用预演视图）
 */
export function initThreeD(options = {}) {
  const $ = (id) => document.getElementById(id);
  const panel = $('view3d-panel');
  const stage = $('view3d-stage');
  const stageWrap = stage ? stage.closest('.view3d-stage-wrap') : null;
  const tablePanel = $('panel-table');
  const statusEl = $('view3d-status');
  const metricsEl = $('view3d-metrics');
  const selectedEl = $('view3d-selected');
  const actionsEl = $('view3d-actions');
  const anomalyTag = $('view3d-anomaly-tag');
  const toastEl = $('view3d-toast');
  const fallbackEl = $('view3d-fallback');
  const fallbackText = $('view3d-fallback-text');
  const btnHero = $('view3d-cam-hero');
  const btnSurvey = $('view3d-cam-survey');
  const btnToggle2d = $('view3d-toggle2d');
  const btnRestore = $('view3d-restore');
  const btnFocus = $('view3d-focus');
  const btnFocusClear = $('view3d-focus-clear');
  const btnCycle = $('view3d-cycle');
  const cupStrip = $('view3d-cupstrip');

  let renderer = null;
  let scene = null;
  let cameraMap = {};
  let activeCamera = null;
  let resAnimator = null;
  let manifest = null;
  let manifestIndex = null;
  let byEngineId = new Map();
  let cupNodes = {};
  let pickMeshes = [];
  let bellNode = null;
  let bellBaseQuat = null;
  let bellBaseScale = 1;
  let selectionRing = null;
  let focusRing = null;
  let anomalyRing = null;
  let anomalyBeam = null;
  let cup06BaseY = 1.605;
  let cup06Pos = [0, 1.605, 2.02];

  let loaded = false;
  let loadedStatusText = '';
  let loadMs = 0;
  let started = false;
  let starting = null;
  let fallbackMode = false;
  let fallbackReason = '';
  let prefer2d = new URLSearchParams(location.search).get('view3d') === '0'
    || new URLSearchParams(location.search).get('view') === '2d';
  let cameraName = 'Hero';

  let selectedId = null;
  let selectedMats = [];
  let focusId = null;
  let lastPick = null;
  let lastHitStack = null;
  let lastPickDebug = null;
  let lastSnapshot = null;
  let pendingSync = null;

  // 玻璃钟点击门：吸收仍在途/极快返回后的快速第二击；异常或撤销复位后可立即重试。
  const bellGate = createBellTriggerGate();
  const PAUSED_METRICS_TEXT = '3D 已暂停 · 二维降级中（已清除 3D 帧率/绘制指标）';

  let bellPulses = [];
  let activeBellStart = null;
  let baseTime = 0;

  let toastTimer = null;
  let rafId = 0;
  let fps = 0;
  let frameCount = 0;
  let fpsFrames = 0;
  let fpsWindowStart = 0;
  let lastFrameTs = 0;
  let lastFrameMs = 0;
  let lastRenderMs = 0;
  let renderMsAvg = 0;
  let lastMetricsUpdate = 0;
  let metrics = { fps: 0, calls: 0, triangles: 0, points: 0, lines: 0, renderMs: 0 };

  let resizeObserver = null;
  const raycaster = new THREE.Raycaster();
  const ndc = new THREE.Vector2();
  const nowSec = () => performance.now() / 1000;

  function showToast(text, ms = 2200) {
    if (!toastEl) return;
    toastEl.textContent = text;
    toastEl.hidden = false;
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(() => { toastEl.hidden = true; }, ms);
  }

  function setStatus(text) {
    if (statusEl) statusEl.textContent = text;
  }

  function updatePanelMode() {
    const active = loaded && !fallbackMode;
    if (tablePanel) tablePanel.classList.toggle('view3d-active', active);
    if (panel) panel.dataset.fallback = String(fallbackMode);
    if (fallbackEl) fallbackEl.hidden = !fallbackMode;
    if (btnToggle2d) btnToggle2d.textContent = fallbackMode ? '恢复三维' : '二维降级';
    if (btnToggle2d) btnToggle2d.disabled = fallbackMode && (!hasWebGL() && !!fallbackReason);
  }

  function clear3DMetricsForFallback() {
    metrics = { fps: 0, calls: 0, triangles: 0, points: 0, lines: 0, renderMs: 0 };
    fps = 0;
    fpsFrames = 0;
    fpsWindowStart = 0;
    frameCount = 0;
    lastFrameTs = 0;
    lastFrameMs = 0;
    lastRenderMs = 0;
    renderMsAvg = 0;
    lastMetricsUpdate = 0;
    if (metricsEl) metricsEl.textContent = PAUSED_METRICS_TEXT;
  }

  function applyFallback(on, reason = '') {
    fallbackMode = !!on;
    if (on && reason) fallbackReason = reason;
    if (on) {
      setStatus('二维降级中：下方二维六席图与全部规则/判定仍可用');
      if (fallbackText) fallbackText.textContent = reason || '三维实时视图未启用；下方二维六席图、注视、异常保留与全部规则/判定仍可用。';
      if (anomalyTag) anomalyTag.hidden = true;
      clear3DMetricsForFallback();
    } else if (loaded && loadedStatusText) {
      setStatus(loadedStatusText);
      if (metricsEl && metricsEl.textContent === PAUSED_METRICS_TEXT) {
        metricsEl.textContent = '3D 已恢复 · 指标采样中…';
      }
    }
    updatePanelMode();
  }

  function toast(message) {
    showToast(message);
  }

  function createRenderer() {
    if (!hasWebGL()) throw new Error('当前浏览器/环境未提供 WebGL 上下文');
    const r = new THREE.WebGLRenderer({ antialias: true, alpha: false, powerPreference: 'high-performance' });
    r.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    r.outputColorSpace = THREE.SRGBColorSpace;
    r.toneMapping = THREE.ACESFilmicToneMapping;
    r.toneMappingExposure = 1.1;
    r.setClearColor(0x06111f, 1);
    return r;
  }

  function addLights() {
    // 按 art/first-level/runtime/README.md：冷色半球光、左上主光、背光、暖色前补光，背景深蓝。
    const hemi = new THREE.HemisphereLight(0x9bcaff, 0x081422, 1.2);
    scene.add(hemi);
    const key = new THREE.DirectionalLight(0xe6f1ff, 2.5);
    key.position.set(-5.5, 8.5, 5.5);
    scene.add(key);
    const back = new THREE.DirectionalLight(0x6da8ff, 1.5);
    back.position.set(4.5, 6.5, -6.5);
    scene.add(back);
    const warm = new THREE.DirectionalLight(0xffb27a, 1.15);
    warm.position.set(3.0, 2.4, 6.5);
    scene.add(warm);
  }

  function prepareScene(gltf, manifestData) {
    manifest = manifestData;
    manifestIndex = indexManifest(manifest);
    scene = new THREE.Scene();
    scene.background = new THREE.Color(0x06111f);
    addLights();

    const root = gltf.scene;
    scene.add(root);

    // 两台已有透视相机按名称选取。
    cameraMap = {};
    for (const cam of gltf.cameras || []) {
      if (CAMERA_NAMES.includes(cam.name)) cameraMap[cam.name] = cam;
    }
    if (!cameraMap.Hero || !cameraMap.Survey) {
      throw new Error(`模型缺少 Hero/Survey 相机（找到：${(gltf.cameras || []).map((c) => c.name).join(', ') || '无'}）`);
    }
    activeCamera = cameraMap[cameraName] || cameraMap.Hero;

    // 索引 userData.engineId；材质逐个克隆，避免共享材质导致单独高亮串色。
    byEngineId = new Map();
    cupNodes = {};
    const byNodeName = new Map();
    root.traverse((o) => {
      if (o.userData && o.userData.engineId) {
        byEngineId.set(o.userData.engineId, o);
        if (o.userData.engineId.startsWith('cup.')) cupNodes[o.userData.engineId] = o;
      }
      if (o.name) byNodeName.set(o.name, o);
      if (o.isMesh) {
        const mats = Array.isArray(o.material) ? o.material : [o.material];
        const cloned = mats.map((m) => {
          const c = m.clone();
          if (c.name === 'Crystal' || c.transparent || c.opacity < 1) {
            c.transparent = true;
            c.depthWrite = false; // 透明钟罩不阻挡后方杯子的深度/可见性
            c.side = THREE.DoubleSide;
          }
          return c;
        });
        o.material = Array.isArray(o.material) ? cloned : cloned[0];
      }
    });

    // 射线拾取集合：带 engineId 的网格 + 碟子/桌面/人物/坐席/工牌等深度阻挡物。
    let originalMeshCount = 0;
    root.traverse((o) => { if (o.isMesh) originalMeshCount += 1; });
    pickMeshes = [];
    root.traverse((o) => {
      if (!o.isMesh) return;
      let cur = o;
      let engineId = null;
      let nodeName = '';
      while (cur && cur !== scene) {
        if (!engineId && cur.userData && cur.userData.engineId) engineId = cur.userData.engineId;
        if (!nodeName && cur.name && /^RT_/.test(cur.name)) nodeName = cur.name;
        cur = cur.parent;
      }
      o.userData._pickEngineId = engineId || null;
      o.userData._pickNodeName = nodeName;
      pickMeshes.push(o);
    });

    bellNode = byEngineId.get('bell.01') || null;
    if (bellNode) {
      bellBaseQuat = bellNode.quaternion.clone();
      bellBaseScale = bellNode.scale.x;
    }

    // 规范姿态初始化：先按 README 落第六杯并清除倾斜（S0 初态）。
    resAnimator = new CupViewAnimator(manifest, { raiseDuration: 0.62, lowerDuration: 0.46, transitionDuration: 0.55, stagger: 0.09 });
    for (const id of CUP_IDS) {
      const node = cupNodes[id];
      if (!node) continue;
      const base = manifestIndex[id];
      if (base) {
        node.position.fromArray(base.rest);
        node.quaternion.fromArray(base.rotationXYZW);
        if (id === 'cup.06') {
          node.quaternion.set(0, 0, 0, 1);
          cup06BaseY = base.rest[1];
          cup06Pos = [...base.rest];
        }
      }
    }

    // 选中/注视/异常辅助环（单位半径，按对象尺寸缩放；不进入 pickMeshes）。
    selectionRing = new THREE.Mesh(
      new THREE.TorusGeometry(1, 0.055, 8, 48),
      new THREE.MeshBasicMaterial({ color: 0xffd166, transparent: true, opacity: 0.92, depthTest: false, depthWrite: false }),
    );
    selectionRing.rotation.x = -Math.PI / 2;
    selectionRing.renderOrder = 20;
    selectionRing.visible = false;
    scene.add(selectionRing);

    focusRing = new THREE.Mesh(
      new THREE.TorusGeometry(1, 0.038, 8, 56),
      new THREE.MeshBasicMaterial({ color: 0x6fe8d2, transparent: true, opacity: 0.75, depthTest: false, depthWrite: false }),
    );
    focusRing.rotation.x = -Math.PI / 2;
    focusRing.renderOrder = 19;
    focusRing.visible = false;
    scene.add(focusRing);

    anomalyRing = new THREE.Mesh(
      new THREE.TorusGeometry(0.4, 0.02, 8, 48),
      new THREE.MeshBasicMaterial({ color: 0xffa64d, transparent: true, opacity: 0.8, depthTest: false, depthWrite: false }),
    );
    anomalyRing.rotation.x = -Math.PI / 2;
    anomalyRing.renderOrder = 18;
    anomalyRing.visible = false;
    scene.add(anomalyRing);

    anomalyBeam = new THREE.Mesh(
      new THREE.CylinderGeometry(0.34, 0.5, 0.46, 24, 1, true),
      new THREE.MeshBasicMaterial({
        color: 0xffa64d,
        transparent: true,
        opacity: 0.13,
        side: THREE.DoubleSide,
        depthWrite: false,
        blending: THREE.AdditiveBlending,
      }),
    );
    anomalyBeam.position.set(cup06Pos[0], cup06BaseY + 0.23, cup06Pos[2]);
    anomalyBeam.visible = false;
    anomalyBeam.renderOrder = 17;
    scene.add(anomalyBeam);

    setCameraButtons();
    updateCupStrip();
    updateSelectedUI();
    return originalMeshCount;
  }

  function setupRenderer() {
    renderer = createRenderer();
    renderer.domElement.setAttribute('aria-label', '第六席三维画布');
    stage.appendChild(renderer.domElement);
    resize();
    if (window.ResizeObserver) {
      resizeObserver = new ResizeObserver(() => resize());
      resizeObserver.observe(stage);
    }
    window.addEventListener('resize', () => resize());
    document.addEventListener('visibilitychange', () => {
      if (!document.hidden) { fpsWindowStart = performance.now(); fpsFrames = 0; }
    });

    let down = null;
    renderer.domElement.addEventListener('pointerdown', (e) => { down = { x: e.clientX, y: e.clientY }; });
    renderer.domElement.addEventListener('pointerup', (e) => {
      if (!down) return;
      const dist = Math.hypot(e.clientX - down.x, e.clientY - down.y);
      down = null;
      if (dist <= 6) handleCanvasClick(e.clientX, e.clientY);
    });
    renderer.domElement.addEventListener('pointercancel', () => { down = null; });
  }

  function resize() {
    if (!renderer || !activeCamera || !stage) return;
    const w = stage.clientWidth;
    const h = stage.clientHeight;
    if (!w || !h) return;
    renderer.setSize(w, h, false);
    activeCamera.aspect = w / h;
    activeCamera.updateProjectionMatrix();
  }

  function setCameraButtons() {
    for (const [name, btn] of [['Hero', btnHero], ['Survey', btnSurvey]]) {
      if (!btn) continue;
      const active = name === cameraName;
      btn.classList.toggle('active', active);
      btn.setAttribute('aria-pressed', String(active));
    }
  }

  function setCamera(name, opts = {}) {
    if (!CAMERA_NAMES.includes(name)) return;
    cameraName = name;
    if (cameraMap && cameraMap[name]) activeCamera = cameraMap[name];
    setCameraButtons();
    resize();
    if (!opts.silent && loaded) showToast(`机位：${name === 'Hero' ? 'Hero（主视角）' : 'Survey（俯视）'}`);
  }

  function materialsOf(node) {
    const mats = [];
    if (!node) return mats;
    node.traverse((o) => {
      if (!o.isMesh) return;
      const list = Array.isArray(o.material) ? o.material : [o.material];
      for (const m of list) if (m) mats.push(m);
    });
    return mats;
  }

  function clearSelectionHighlight() {
    for (const entry of selectedMats) {
      const m = entry.mat;
      if (m.emissive && m.emissive.isColor) {
        m.emissive.setHex(entry.baseHex);
        m.emissiveIntensity = entry.baseIntensity;
      }
    }
    selectedMats = [];
    if (selectionRing) selectionRing.visible = false;
  }

  function applySelectionHighlight() {
    clearSelectionHighlight();
    if (!selectedId) return;
    const node = byEngineId.get(selectedId);
    if (!node) return;
    const mats = materialsOf(node);
    for (const m of mats) {
      if (!m.emissive || !m.emissive.isColor) continue;
      selectedMats.push({ mat: m, baseHex: m.emissive.getHex(), baseIntensity: m.emissiveIntensity ?? 1 });
      m.emissive.setHex(selectedId === 'bell.01' ? 0xffd166 : 0xffc857);
      m.emissiveIntensity = (m.emissiveIntensity ?? 1) + 0.65;
    }
  }

  function selectedDescription() {
    if (!selectedId) return null;
    const snap = options.getSnapshot ? options.getSnapshot() : lastSnapshot;
    const world = snap?.world || lastSnapshot?.world;
    const round = snap?.round ?? lastSnapshot?.round ?? 0;
    if (selectedId.startsWith('cup.')) {
      const desc = describeWorldCup(world, round, selectedId);
      const spec = manifestIndex?.[selectedId];
      return {
        id: selectedId,
        kind: 'cup',
        nodeName: spec?.nodeName || 'RT_Cup_?',
        desc,
        text: `${selectedId} · 节点 ${spec?.nodeName || ''} · 杯主 ${desc.ownerLabel}${desc.seatId ? `（${desc.seatId}${desc.occupant ? ` · 入席 ${desc.occupant}` : ''}）` : ''} · ${cupPhaseLabel(desc)}`,
      };
    }
    if (selectedId === 'bell.01') {
      return { id: selectedId, kind: 'bell', nodeName: 'RT_Bell', text: 'bell.01 · 玻璃钟 · 点击走现有敲钟流程（提交草稿并敲钟运行）' };
    }
    return { id: selectedId, kind: 'other', text: selectedId };
  }

  function updateSelectedUI() {
    if (!selectedEl) return;
    const info = selectedDescription();
    selectedEl.textContent = '';
    if (!info) {
      selectedEl.textContent = '点击杯子拾取选中，点击玻璃钟敲钟运行';
    } else if (info.kind === 'cup') {
      const strong = document.createElement('strong');
      strong.textContent = `已选 ${info.id}`;
      selectedEl.appendChild(strong);
      selectedEl.appendChild(document.createTextNode(` → ${info.nodeName} · 杯主 ${info.desc.ownerLabel}${info.desc.seatId ? `（${info.desc.seatId}${info.desc.occupant ? ` 入席 ${info.desc.occupant}` : ''}）` : ''} · ${cupPhaseLabel(info.desc)}`));
    } else {
      const strong = document.createElement('strong');
      strong.textContent = `已选 ${info.id}`;
      selectedEl.appendChild(strong);
      selectedEl.appendChild(document.createTextNode(` · ${info.text.replace(/^.*? · /, '')}`));
    }
    if (btnFocus) {
      btnFocus.disabled = !selectedId;
      btnFocus.title = selectedId
        ? `对选中对象 ${selectedId} 提交原有“注视”输入（走 /api/run focus 流程）`
        : '先在 3D 或下方杯子列表选中一个对象';
    }
    if (btnFocusClear) {
      btnFocusClear.disabled = !focusId;
      btnFocusClear.title = focusId ? `当前注视 ${focusId}；点击移开视线（focus=null）` : '当前没有注视目标';
    }
    if (btnCycle) {
      btnCycle.hidden = !(lastPickDebug && lastPickDebug.total > 1 && lastPickDebug.candidates);
      if (!btnCycle.hidden) {
        btnCycle.textContent = `切换命中目标 (${lastPickDebug.index + 1}/${lastPickDebug.total})`;
        btnCycle.title = `同一射线候选：${lastPickDebug.candidates.map((c) => c.engineId).join(' → ')}；点击切换`;
      }
    }
    const infoForDebug = selectedDescription();
    selectedInfo = infoForDebug;
  }
  let selectedInfo = null;

  function updateCupStrip() {
    if (!cupStrip) return;
    const snap = options.getSnapshot ? options.getSnapshot() : lastSnapshot;
    const world = snap?.world || lastSnapshot?.world;
    const round = snap?.round ?? lastSnapshot?.round ?? 0;
    // 原地更新按钮，不重建 DOM：保持键盘焦点与 Tab 顺序稳定。
    const existing = new Map([...cupStrip.querySelectorAll('.view3d-cupchip')].map((b) => [b.dataset.cupId, b]));
    for (const id of CUP_IDS) {
      const desc = describeWorldCup(world, round, id);
      let btn = existing.get(id);
      if (!btn) {
        btn = document.createElement('button');
        btn.type = 'button';
        btn.dataset.cupId = id;
        btn.addEventListener('click', () => selectTarget(id, 'chip'));
        cupStrip.appendChild(btn);
      }
      btn.className = `view3d-cupchip${selectedId === id ? ' selected' : ''}${desc.raised ? ' raised' : ''}${desc.anomaly ? ' anomaly' : ''}`;
      btn.setAttribute('aria-pressed', String(selectedId === id));
      btn.setAttribute('aria-label', `选中 ${id}，杯主 ${desc.ownerLabel}${desc.seatId ? `，对应 ${desc.seatId}` : ''}，${cupPhaseLabel(desc)}；映射到引擎对象 ${id}`);
      btn.title = `${id} · ${cupPhaseLabel(desc)} · 杯主 ${desc.ownerLabel}；点击或聚焦后按 Enter/空格选中并映射到引擎对象 ${id}`;
      const dot = document.createElement('span');
      dot.className = 'cup-dot';
      const owner = desc.owner ? desc.owner.replace(/^guest\./, 'g').replace(/^seat\./, 's') : (desc.anomaly ? '悬空' : '无主');
      btn.textContent = '';
      btn.appendChild(dot);
      btn.appendChild(document.createTextNode(`${id} ${owner}`));
    }
  }

  function selectTarget(id, source = '3d') {
    if (!id) {
      selectedId = null;
    } else {
      if (id !== 'bell.01' && !id.startsWith('cup.')) return;
      if (!byEngineId.has(id)) return;
      selectedId = id;
    }
    lastPickDebug = lastPickDebug && lastPickDebug.target && lastPickDebug.target.engineId === id ? lastPickDebug : lastPickDebug;
    applySelectionHighlight();
    updateSelectedUI();
    updateCupStrip();
    const focusSel = $('focus-target');
    if (selectedId && focusSel && [...focusSel.options].some((o) => o.value === selectedId)) {
      focusSel.value = selectedId;
    }
    if (typeof options.onSelect === 'function') options.onSelect(selectedId, source);
    if (selectedId && source === '3d') {
      const info = selectedDescription();
      if (info) showToast(`已选中 ${selectedId} → 引擎对象 ${selectedId}（${info.kind === 'cup' ? cupPhaseLabel(info.desc) : '玻璃钟'}）`);
    }
  }

  function hitStackFromRay(clientX, clientY) {
    if (!renderer || !activeCamera || !pickMeshes.length) return [];
    const rect = renderer.domElement.getBoundingClientRect();
    if (!rect.width || !rect.height) return [];
    ndc.x = ((clientX - rect.left) / rect.width) * 2 - 1;
    ndc.y = -((clientY - rect.top) / rect.height) * 2 + 1;
    scene.updateMatrixWorld(true);
    activeCamera.updateMatrixWorld(true);
    raycaster.setFromCamera(ndc, activeCamera);
    const hits = raycaster.intersectObjects(pickMeshes, false);
    return hits.map((hit) => ({
      engineId: hit.object.userData._pickEngineId || null,
      name: hit.object.userData._pickNodeName || hit.object.name || '',
      distance: hit.distance,
      objectName: hit.object.name || '',
    }));
  }

  function applyPickResult(res) {
    if (res.status === 'blocked') {
      lastPick = null;
      updateSelectedUI();
      showToast(`点击被 ${res.blocker.label}（${res.blocker.engineId || res.blocker.name}）遮挡；可切 Hero 机位或用下方杯子按钮`, 2600);
      return;
    }
    if (res.status === 'none') {
      lastPick = null;
      updateSelectedUI();
      showToast('未命中可交互对象');
      return;
    }
    lastPick = { signature: res.signature, index: res.index };
    if (res.action === 'ring') {
      const gate = bellGate.begin(performance.now());
      if (!gate.accept) {
        lastPickDebug = res;
        updateSelectedUI();
        showToast(gate.reason === 'in-flight'
          ? '上一次敲钟请求仍在处理中，已忽略重复点击'
          : '双击已合并：快速连点玻璃钟只开一轮；稍后再点可继续敲钟', 1700);
        return;
      }
      selectTarget('bell.01', '3d');
      lastPickDebug = res;
      updateSelectedUI();
      showToast(res.cycle ? '命中切换：bell.01（玻璃钟）· 走原有敲钟流程' : '命中玻璃钟 bell.01 · 走原有敲钟流程', 1800);
      let result;
      try {
        result = typeof options.onRing === 'function' ? options.onRing() : undefined;
      } catch (err) {
        result = { ok: false, submitted: true, error: String((err && err.message) || err) };
      }
      if (result && typeof result.then === 'function') {
        Promise.resolve(result).then(
          (r) => { bellGate.finish(!(r && r.ok === false), performance.now(), gate.token); },
          () => { bellGate.finish(false, performance.now(), gate.token); },
        );
      } else {
        bellGate.finish(!(result && result.ok === false), performance.now(), gate.token);
      }
      return;
    }
    selectTarget(res.target.engineId, '3d');
    lastPickDebug = res;
    if (res.total > 1) {
      showToast(`同一射线命中 ${res.total} 个可交互对象，当前 ${res.index + 1}/${res.total}：${res.target.engineId}（再次点击或按“切换命中目标”切换）`, 2600);
    }
    updateSelectedUI();
  }

  function handleCanvasClick(clientX, clientY) {
    if (!loaded || fallbackMode) return;
    const hitStack = hitStackFromRay(clientX, clientY);
    lastHitStack = hitStack;
    const res = pickFromHits(hitStack, lastPick);
    lastPickDebug = res;
    applyPickResult(res);
  }

  function cyclePick() {
    if (!lastHitStack) { showToast('当前没有可切换的多重命中'); return; }
    const res = pickFromHits(lastHitStack, lastPick || { signature: lastPickDebug?.signature, index: lastPickDebug?.index ?? 0 });
    lastPickDebug = res;
    applyPickResult(res);
    updateSelectedUI();
  }

  function resetBellPose() {
    if (bellNode && bellBaseQuat) {
      bellNode.quaternion.copy(bellBaseQuat);
      bellNode.scale.setScalar(bellBaseScale);
    }
  }

  /** 生效快照同步入口：真实提交用 animate:true + prevSnapshot + trace 驱动；其余一律 reset 复位。 */
  function syncSnapshot(snapshot, syncOpts = {}) {
    if (!snapshot) return;
    lastSnapshot = snapshot;
    if (!loaded || !resAnimator) {
      pendingSync = { snapshot, opts: syncOpts };
      updateCupStrip();
      return;
    }
    pendingSync = null;
    const now = nowSec();
    focusId = snapshot.world?.focusId || null;
    if (syncOpts.animate && syncOpts.prevSnapshot && syncOpts.trace) {
      resAnimator.applySubmit(syncOpts.prevSnapshot, snapshot, syncOpts.trace, now);
      bellPulses = bellEventTimes(syncOpts.trace, now + 0.04);
      activeBellStart = null;
    } else {
      resAnimator.resetFromWorld(snapshot, now);
      bellPulses = [];
      activeBellStart = null;
      resetBellPose();
      // 撤销/跳转/重开/真实输入复位：清空玻璃钟冷却（不拦截撤销或规则自身连锁钟声）。
      bellGate.cancel();
    }
    // 选中反馈/列表状态以新快照为准刷新
    if (selectedId && !byEngineId.has(selectedId)) selectedId = null;
    applySelectionHighlight();
    updateSelectedUI();
    updateCupStrip();
    if (fallbackMode) setStatus('二维降级中：下方二维六席图与全部规则/判定仍可用');
  }

  function setFocusHighlight(id) {
    focusId = id || null;
    updateSelectedUI();
  }

  function placeRing(ring, engineId, radius, yOffset, time, spin = false) {
    if (!ring) return;
    if (!engineId) { ring.visible = false; return; }
    let node = byEngineId.get(engineId);
    if (!node) { ring.visible = false; return; }
    if (!scene) return;
    scene.updateMatrixWorld();
    const p = new THREE.Vector3();
    node.getWorldPosition(p);
    ring.visible = true;
    ring.position.set(p.x, p.y + yOffset, p.z);
    ring.scale.setScalar(radius);
    if (spin) ring.rotation.z = time * 0.8;
  }

  function updateScene(now) {
    if (!loaded || !resAnimator) return;
    const sample = resAnimator.sample(now);
    for (const id of CUP_IDS) {
      const node = cupNodes[id];
      const st = sample[id];
      if (!node || !st) continue;
      node.position.fromArray(st.position);
      node.quaternion.fromArray(st.quaternion);
    }
    scene.updateMatrixWorld(true);

    // 钟响脉冲（真实 BellRung 事件时间表）
    while (bellPulses.length && bellPulses[0] <= now) {
      activeBellStart = bellPulses.shift();
    }
    if (bellNode) {
      if (activeBellStart !== null) {
        const t = now - activeBellStart;
        if (t >= 0 && t < 1.0) {
          const decay = Math.exp(-4.2 * t);
          const yaw = new THREE.Quaternion().setFromAxisAngle(new THREE.Vector3(0, 1, 0), 0.085 * Math.sin(t * 22) * decay);
          bellNode.quaternion.copy(bellBaseQuat).multiply(yaw);
          const s = bellBaseScale * (1 + 0.045 * Math.sin(t * 26) * decay);
          bellNode.scale.setScalar(s);
        } else {
          activeBellStart = null;
          resetBellPose();
        }
      }
    }

    // 选中环/材质脉动
    if (selectionRing) {
      if (selectedId && byEngineId.has(selectedId)) {
        const radius = selectedId === 'bell.01' ? 0.42 : 0.34;
        placeRing(selectionRing, selectedId, radius, selectedId === 'bell.01' ? 0.02 : 0.035, now);
        selectionRing.material.opacity = 0.74 + 0.22 * Math.sin(now * 5.2);
        selectionRing.scale.multiplyScalar(1 + 0.03 * Math.sin(now * 5.2));
      } else {
        selectionRing.visible = false;
      }
    }
    for (const entry of selectedMats) {
      const m = entry.mat;
      if (m.emissive && m.emissive.isColor) {
        m.emissiveIntensity = entry.baseIntensity + 0.58 + 0.24 * Math.sin(now * 5.2);
      }
    }

    // 注视环
    if (focusRing) {
      if (focusId && byEngineId.has(focusId)) {
        const spec = manifestIndex?.[focusId];
        let radius = 0.43;
        if (spec && spec.min && spec.max) {
          const dx = spec.max[0] - spec.min[0];
          const dz = spec.max[2] - spec.min[2];
          radius = Math.max(0.34, Math.min(0.95, Math.max(dx, dz) * 0.65));
        }
        if (focusId === 'bell.01') radius = 0.52;
        placeRing(focusRing, focusId, radius, 0.012, now, true);
        focusRing.material.opacity = 0.55 + 0.22 * Math.sin(now * 3.4 + 1);
      } else {
        focusRing.visible = false;
      }
    }

    // 第六杯无主悬空异常
    const c6 = sample['cup.06'];
    const anomalyOn = !!(c6 && c6.anomaly && c6.hoverWeight > 0.04);
    if (anomalyRing && anomalyBeam) {
      anomalyRing.visible = anomalyOn;
      anomalyBeam.visible = anomalyOn;
      if (anomalyOn) {
        const n6 = cupNodes['cup.06'];
        anomalyRing.position.set(c6.position[0], c6.position[1] + 0.02, c6.position[2]);
        anomalyRing.material.opacity = 0.38 + 0.42 * c6.hoverWeight + 0.14 * Math.sin(now * 4.2);
        anomalyRing.scale.setScalar(1 + 0.05 * Math.sin(now * 4.2));
        anomalyBeam.material.opacity = (0.08 + 0.08 * Math.sin(now * 3.1)) * c6.hoverWeight;
        anomalyBeam.position.set(cup06Pos[0], cup06BaseY + 0.22, cup06Pos[2]);
        anomalyBeam.scale.setScalar(1);
        if (n6) n6.updateMatrixWorld();
      }
    }
    if (anomalyTag) {
      if (anomalyOn) {
        const p = new THREE.Vector3(c6.position[0], c6.position[1] + 0.56, c6.position[2]).project(activeCamera);
        const w = stage.clientWidth;
        const h = stage.clientHeight;
        const inFront = p.z < 1 && p.z > -1;
        anomalyTag.hidden = !inFront;
        if (inFront) {
          anomalyTag.style.left = `${(p.x * 0.5 + 0.5) * w}px`;
          anomalyTag.style.top = `${(-p.y * 0.5 + 0.5) * h}px`;
        }
      } else {
        anomalyTag.hidden = true;
      }
    }
  }

  function updateMetrics(ts) {
    if (!renderer) return;
    const info = renderer.info.render;
    metrics = {
      fps,
      calls: info.calls,
      triangles: info.triangles,
      points: info.points || 0,
      lines: info.lines || 0,
      renderMs: +renderMsAvg.toFixed(2),
    };
    if (metricsEl) {
      const timing = fps >= 20
        ? `${fps} fps`
        : `渲染 ${renderMsAvg.toFixed(2)} ms/帧（rAF 后台节流 ${fps} fps）`;
      metricsEl.textContent = `${timing} · draw calls ${info.calls} · 三角面 ${info.triangles.toLocaleString('en-US')} · DPR ${renderer.getPixelRatio()}`;
    }
  }

  function frame(ts) {
    rafId = requestAnimationFrame(frame);
    if (!renderer || !loaded || fallbackMode) {
      lastFrameTs = ts;
      return;
    }
    if (document.hidden) { lastFrameTs = ts; return; }
    const w = stage.clientWidth;
    const h = stage.clientHeight;
    if (!w || !h || stage.offsetParent === null) { lastFrameTs = ts; return; }
    if (lastFrameTs) lastFrameMs = lastFrameMs ? lastFrameMs * 0.9 + (ts - lastFrameTs) * 0.1 : (ts - lastFrameTs);
    lastFrameTs = ts;
    frameCount += 1;
    fpsFrames += 1;
    if (!fpsWindowStart) fpsWindowStart = ts;
    if (ts - fpsWindowStart >= 1000) {
      fps = Math.round((fpsFrames * 1000) / (ts - fpsWindowStart));
      fpsFrames = 0;
      fpsWindowStart = ts;
    }
    const renderStart = performance.now();
    updateScene(ts / 1000);
    renderer.render(scene, activeCamera);
    lastRenderMs = performance.now() - renderStart;
    renderMsAvg = renderMsAvg ? renderMsAvg * 0.9 + lastRenderMs * 0.1 : lastRenderMs;
    if (ts - lastMetricsUpdate >= 500) {
      lastMetricsUpdate = ts;
      updateMetrics(ts);
    }
  }

  async function loadAll() {
    const t0 = performance.now();
    const [manifestResp, gltf] = await Promise.all([
      fetch(RUNTIME_NODES).then((r) => {
        if (!r.ok) throw new Error(`nodes.json 载入失败（HTTP ${r.status}）`);
        return r.json();
      }),
      new GLTFLoader().loadAsync(RUNTIME_GLB),
    ]);
    setupRenderer();
    const meshNodes = prepareScene(gltf, manifestResp);
    loadMs = Math.round(performance.now() - t0);
    const manifestNodeCount = Object.keys(manifestResp.nodes || {}).length;
    loadedStatusText = `已载入本地 sixth.glb + nodes.json · ${manifestNodeCount} 清单节点 / ${meshNodes} 网格 · 2 机位 · ${loadMs} ms`;
    setStatus(loadedStatusText);
    loaded = true;
    applyFallback(false);
    if (metricsEl) metricsEl.textContent = `载入 ${loadMs} ms · 渲染采样中…`;
    // 应用初始化期间到达的最新快照
    const pending = pendingSync;
    pendingSync = null;
    const initialSnap = pending?.snapshot || (options.getSnapshot ? options.getSnapshot() : null);
    if (initialSnap) syncSnapshot(initialSnap, { reset: true });
    if (!rafId) rafId = requestAnimationFrame(frame);
    return { manifestNodeCount, meshNodes, meshCount: pickMeshes.length };
  }

  function start() {
    if (started) return Promise.resolve();
    if (starting) return starting;
    const run = (async () => {
      try {
        if (prefer2d) {
          applyFallback(true, '当前以二维降级模式打开（URL ?view3d=0）；点击“恢复三维”可重新载入本地 3D 视图。');
          return;
        }
        if (!hasWebGL()) throw new Error('当前浏览器/环境未提供 WebGL 上下文');
        await loadAll();
        started = true;
      } catch (err) {
        const msg = err instanceof Error ? err.message : String(err);
        fallbackReason = msg;
        loaded = false;
        applyFallback(true, `实时 3D 不可用，已自动降级为二维六席图：${msg}`);
      }
    })();
    starting = run;
    const clear = () => { if (starting === run) starting = null; };
    run.then(clear, clear);
    return run;
  }

  async function restore3D() {
    if (fallbackMode) {
      prefer2d = false;
      fallbackReason = '';
      fallbackMode = false;
      updatePanelMode();
      if (!loaded) setStatus('正在载入本地模型与清单…');
      await start();
      if (fallbackMode) {
        showToast(`无法恢复三维：${fallbackReason}`, 2800);
      } else {
        applyFallback(false);
        if (loaded && lastSnapshot) syncSnapshot(lastSnapshot, { reset: true });
        resize();
        updatePanelMode();
      }
    }
  }

  function toggle2D() {
    if (fallbackMode) { void restore3D(); return; }
    applyFallback(true, '已手动切到二维降级；下方二维六席图、规则/判定与全部操作保持不变。');
    showToast('已切换到二维降级（原有六席图）', 1800);
  }

  // DOM 事件
  if (btnHero) btnHero.addEventListener('click', () => setCamera('Hero'));
  if (btnSurvey) btnSurvey.addEventListener('click', () => setCamera('Survey'));
  if (btnToggle2d) btnToggle2d.addEventListener('click', toggle2D);
  if (btnRestore) btnRestore.addEventListener('click', () => { void restore3D(); });
  if (btnCycle) btnCycle.addEventListener('click', cyclePick);
  if (btnFocus) btnFocus.addEventListener('click', () => {
    if (!selectedId) { showToast('请先选中一只杯子或玻璃钟'); return; }
    if (typeof options.onFocus === 'function') options.onFocus(selectedId);
  });
  if (btnFocusClear) btnFocusClear.addEventListener('click', () => {
    if (typeof options.onFocus === 'function') options.onFocus(null);
  });
  if (stage) {
    stage.addEventListener('keydown', (e) => {
      if (e.key === 'Escape') { selectTarget(null, 'key'); return; }
      if (!e.ctrlKey && !e.metaKey && !e.altKey && /^[1-6]$/.test(e.key)) {
        e.preventDefault();
        const id = CUP_IDS[Number(e.key) - 1];
        selectTarget(id, 'key');
        showToast(`键盘选中 ${id} → 引擎对象 ${id}`, 1400);
      }
    });
  }
  updateSelectedUI();
  updateCupStrip();
  updatePanelMode();

  // 调试/验证探针（只读状态与坐标，不替代真实点击；供浏览器验证与性能检查读取）
  function getCupScreenPoints() {
    if (!loaded || !renderer || !activeCamera) return { ready: false, cups: [] };
    const now = nowSec();
    updateScene(now);
    scene.updateMatrixWorld(true);
    activeCamera.updateMatrixWorld(true);
    activeCamera.updateProjectionMatrix();
    const rect = renderer.domElement.getBoundingClientRect();
    const cups = [];
    for (const id of CUP_IDS) {
      const node = cupNodes[id];
      const spec = manifestIndex?.[id];
      if (!node || !spec) { cups.push({ cupId: id, visible: false, reason: 'missing' }); continue; }
      const min = spec.min || [-0.2, 0, -0.2];
      const max = spec.max || [0.2, 0.28, 0.2];
      const cx = (min[0] + max[0]) / 2;
      const cy = (min[1] + max[1]) / 2;
      const cz = (min[2] + max[2]) / 2;
      const hx = (max[0] - min[0]) / 2;
      const hy = (max[1] - min[1]) / 2;
      const hz = (max[2] - min[2]) / 2;
      const localSamples = [
        [cx, cy, cz],
        [cx, max[1] * 0.72, cz],
        [cx - hx * 0.45, cy, cz],
        [cx + hx * 0.45, cy, cz],
        [cx, cy, cz + hz * 0.45],
        [cx, cy, cz - hz * 0.45],
      ];
      let chosen = null;
      for (const ls of localSamples) {
        const world = new THREE.Vector3(ls[0], ls[1], ls[2]).applyMatrix4(node.matrixWorld);
        const v = world.clone().project(activeCamera);
        if (v.z >= 1 || v.z <= -1) continue;
        const x = rect.left + (v.x * 0.5 + 0.5) * rect.width;
        const y = rect.top + (-v.y * 0.5 + 0.5) * rect.height;
        if (x < rect.left || x > rect.right || y < rect.top || y > rect.bottom) continue;
        const stack = hitStackFromRay(x, y);
        const resolved = resolveHitStack(stack);
        const candidateIds = resolved.candidates.map((c) => c.engineId);
        if (!chosen) chosen = { x, y, ndc: [v.x, v.y], candidateIds, inBounds: true, occluded: !candidateIds.includes(id) };
        if (candidateIds.includes(id)) {
          chosen = { x, y, ndc: [v.x, v.y], candidateIds, inBounds: true, occluded: false, blocker: resolved.blocker };
          break;
        }
      }
      cups.push({ cupId: id, ...(chosen || { visible: false, occluded: true }), rect: { left: rect.left, top: rect.top, width: rect.width, height: rect.height } });
    }
    return { ready: true, camera: cameraName, cups };
  }

  function debugPickAt(clientX, clientY) {
    if (!loaded) return { ready: false };
    const stack = hitStackFromRay(clientX, clientY);
    const res = pickFromHits(stack, null);
    return { ready: true, hitStack: stack, resolved: resolveHitStack(stack), pick: res };
  }

  function getObjectScreenPoint(engineId) {
    if (!loaded || !renderer || !activeCamera) return { ready: false };
    const node = byEngineId.get(engineId);
    if (!node) return { ready: true, found: false };
    updateScene(nowSec());
    scene.updateMatrixWorld(true);
    activeCamera.updateMatrixWorld(true);
    const spec = manifestIndex?.[engineId];
    const world = new THREE.Vector3();
    if (spec && spec.min && spec.max) {
      const c = [(spec.min[0] + spec.max[0]) / 2, (spec.min[1] + spec.max[1]) / 2, (spec.min[2] + spec.max[2]) / 2];
      world.set(c[0], c[1], c[2]).applyMatrix4(node.matrixWorld);
    } else {
      node.getWorldPosition(world);
    }
    const v = world.project(activeCamera);
    const rect = renderer.domElement.getBoundingClientRect();
    const x = rect.left + (v.x * 0.5 + 0.5) * rect.width;
    const y = rect.top + (-v.y * 0.5 + 0.5) * rect.height;
    const stack = hitStackFromRay(x, y);
    const resolved = resolveHitStack(stack);
    return {
      ready: true,
      found: true,
      engineId,
      x,
      y,
      ndc: [v.x, v.y],
      inBounds: x >= rect.left && x <= rect.right && y >= rect.top && y <= rect.bottom,
      candidateIds: resolved.candidates.map((c) => c.engineId),
      blocker: resolved.blocker,
    };
  }

  function getDebugState() {
    const now = nowSec();
    let anim = null;
    if (loaded && resAnimator) {
      anim = resAnimator.getSummary(now);
    }
    const points = loaded ? getCupScreenPoints().cups : [];
    return {
      ready: loaded && !fallbackMode,
      loaded,
      fallback: fallbackMode,
      fallbackReason,
      camera: cameraName,
      selectedId,
      selectedInfo,
      focusId,
      loadMs,
      nodeCount: manifest ? Object.keys(manifest.nodes || {}).length : 0,
      meshCount: pickMeshes.length,
      cameras: Object.keys(cameraMap),
      animator: anim,
      cups: anim ? anim.cups : null,
      activeAnimations: resAnimator ? resAnimator.getActiveAnimations() : [],
      generation: resAnimator ? resAnimator.generation : null,
      bellPulses: [...bellPulses],
      activeBellStart,
      lastPick: lastPickDebug,
      bellGate: bellGate.snapshot(performance.now()),
      metrics: getMetrics(),
      metricsText: metricsEl ? metricsEl.textContent : '',
      selectedCupPoints: points,
      stage: stage ? { width: stage.clientWidth, height: stage.clientHeight, aspect: stage.clientWidth && stage.clientHeight ? +(stage.clientWidth / stage.clientHeight).toFixed(4) : 0 } : null,
      modalActive: tablePanel ? tablePanel.classList.contains('view3d-active') : false,
      toast: toastEl && !toastEl.hidden ? toastEl.textContent : '',
    };
  }

  function getMetrics() {
    return {
      ...metrics,
      fps,
      frameCount,
      lastFrameMs: +lastFrameMs.toFixed(2),
      lastRenderMs: +lastRenderMs.toFixed(2),
      renderMs: +renderMsAvg.toFixed(2),
      dpr: renderer ? renderer.getPixelRatio() : null,
      bufferWidth: renderer ? renderer.domElement.width : 0,
      bufferHeight: renderer ? renderer.domElement.height : 0,
      loadMs,
      nodeCount: manifest ? Object.keys(manifest.nodes || {}).length : 0,
      meshCount: pickMeshes.length,
    };
  }

  const ready = start().then(() => getDebugState());

  const controller = {
    ready,
    syncSnapshot,
    setFocusHighlight,
    selectTarget,
    setCamera,
    getDebugState,
    getMetrics,
    getCupScreenPoints,
    getObjectScreenPoint,
    debugPickAt,
    toggle2D,
    restore3D,
    showToast,
    get fallback() { return fallbackMode; },
    get loaded() { return loaded; },
  };
  if (typeof window !== 'undefined') window.__mystic3d = controller;
  return controller;
}

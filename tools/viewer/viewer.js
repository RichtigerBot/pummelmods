// Live 3D preview for the Avatar Skins converter. Loads the preview model (all parts, shape keys, original textures)
// and applies the look the converter window sends: hidden parts, discarded UV tiles, hue shift, colour, blendshapes.
// Toggles are only changed in the converter window; this page only shows (rotate, zoom).
import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';

const msgEl = document.getElementById('msg');
const hintEl = document.getElementById('hint');
const resetEl = document.getElementById('reset');
let texts = {};
const t = (key, fallback) => texts[key] || fallback;

let renderer;
try {
  renderer = new THREE.WebGLRenderer({ antialias: true });
} catch (e) {
  msgEl.textContent = 'This browser cannot show 3D (WebGL is off). Please open the link in another browser.\n'
    + 'Dieser Browser kann kein 3D anzeigen (WebGL ist aus). Bitte den Link in einem anderen Browser öffnen.';
  throw e;
}
renderer.setPixelRatio(window.devicePixelRatio);
renderer.setSize(window.innerWidth, window.innerHeight);
renderer.outputColorSpace = THREE.SRGBColorSpace;
document.body.appendChild(renderer.domElement);

const scene = new THREE.Scene();
scene.background = new THREE.Color(0x2b2d33);
const camera = new THREE.PerspectiveCamera(30, window.innerWidth / window.innerHeight, 0.01, 100);
const controls = new OrbitControls(camera, renderer.domElement);
controls.enableDamping = true;
scene.add(new THREE.HemisphereLight(0xffffff, 0x8a8a99, 1.6));
const sun = new THREE.DirectionalLight(0xffffff, 1.4);
sun.position.set(0.6, 1.2, 1.5);
scene.add(sun);

// toon look: three flat light steps (approximation; the game's toon shader is not reproduced exactly)
const gradient = new THREE.DataTexture(new Uint8Array([150, 210, 255]), 3, 1, THREE.RedFormat);
gradient.minFilter = gradient.magFilter = THREE.NearestFilter;
gradient.needsUpdate = true;

let model = null;      // THREE.Group
let modelKey = null;
let parts = [];        // {mesh, meshName, slot, material, baseMap, index, tiles: {ch: {row, col}}, tileKey, hueKey}
let home = null;       // {pos, target}
let lastState = null;

window.addEventListener('resize', () => {
  camera.aspect = window.innerWidth / window.innerHeight;
  camera.updateProjectionMatrix();
  renderer.setSize(window.innerWidth, window.innerHeight);
});
resetEl.addEventListener('click', () => frame());

renderer.setAnimationLoop(() => {
  controls.update();
  renderer.render(scene, camera);
});

function setMessage(text) { msgEl.textContent = text || ''; }

function applyTexts() {
  hintEl.textContent = t('hint', 'Drag: rotate · Wheel: zoom · Right drag: move');
  resetEl.textContent = t('reset', 'Reset view');
  document.title = t('title', 'Avatar Skins – 3D');
}

// ------------------------------------------------------------------ model
async function loadModel(key) {
  setMessage(t('loading', 'Loading model …'));
  const gltf = await new GLTFLoader().loadAsync('model.glb?k=' + encodeURIComponent(key));
  if (model) {
    scene.remove(model);
    model.traverse(o => { if (o.isMesh) { o.geometry.dispose(); } });
  }
  model = gltf.scene;
  parts = [];
  model.traverse(o => {
    if (!o.isMesh) return;
    const src = o.material;
    const ud = (src && src.userData) || {};
    const mat = new THREE.MeshToonMaterial({
      map: src.map || null, color: 0xffffff, gradientMap: gradient,
      alphaTest: src.alphaTest || 0, transparent: false, side: src.side,
    });
    o.material = mat;
    const g = o.geometry;
    if (!g.index) {
      const n = g.attributes.position.count;
      const idx = new Uint32Array(n);
      for (let i = 0; i < n; i++) idx[i] = i;
      g.setIndex(new THREE.BufferAttribute(idx, 1));
    }
    parts.push({ mesh: o, meshName: ud.avatarSkinsMesh || o.name, slot: ud.avatarSkinsSlot || '', material: mat,
                 baseMap: src.map || null, index: g.index.array.slice(), tiles: {}, tileKey: '', hueKey: '' });
  });
  scene.add(model);
  modelKey = key;
  home = null;
  if (lastState) applyState(lastState);
  frame();
  setMessage('');
}

function frame() {
  if (!model) return;
  const box = new THREE.Box3();
  model.traverse(o => { if (o.isMesh && o.visible) box.expandByObject(o); });
  if (box.isEmpty()) box.setFromObject(model);
  const size = box.getSize(new THREE.Vector3());
  const center = box.getCenter(new THREE.Vector3());
  const dist = Math.max(size.y, size.x * camera.aspect ** -1) / (2 * Math.tan(THREE.MathUtils.degToRad(camera.fov / 2))) * 1.15;
  camera.near = dist / 100;
  camera.far = dist * 100;
  camera.updateProjectionMatrix();
  camera.position.set(center.x, center.y, center.z + dist + size.z / 2);
  controls.target.copy(center);
  controls.update();
}

// ------------------------------------------------------------------ look
function triangleTiles(part, ch) {
  if (part.tiles[ch]) return part.tiles[ch];
  const uv = part.mesh.geometry.getAttribute(ch === 0 ? 'uv' : 'uv' + ch);
  const idx = part.index;
  const n = idx.length / 3;
  const row = new Int16Array(n), col = new Int16Array(n);
  if (uv) {
    for (let f = 0; f < n; f++) {
      let u = 0, v = 0;
      for (let k = 0; k < 3; k++) { const i = idx[f * 3 + k]; u += uv.getX(i); v += uv.getY(i); }
      // glTF flips V; the tiles are counted like in Unity/Blender (v from the bottom)
      row[f] = Math.floor(1 - v / 3);
      col[f] = Math.floor(u / 3);
    }
  }
  return (part.tiles[ch] = { row, col, ok: !!uv });
}

function applyTiles(part, slot) {
  const tiles = (slot && slot.tiles) || [];
  const key = tiles.length ? slot.uv + ':' + JSON.stringify(tiles) : '';
  if (key === part.tileKey) return;
  part.tileKey = key;
  const g = part.mesh.geometry;
  if (!key) {
    g.setIndex(new THREE.BufferAttribute(part.index, 1));
    return;
  }
  const tt = triangleTiles(part, slot.uv);
  if (!tt.ok) return;
  const drop = new Set(tiles.map(([r, c]) => r + ',' + c));
  const out = [];
  for (let f = 0; f < tt.row.length; f++) {
    if (drop.has(tt.row[f] + ',' + tt.col[f])) continue;
    out.push(part.index[f * 3], part.index[f * 3 + 1], part.index[f * 3 + 2]);
  }
  g.setIndex(new THREE.BufferAttribute(new Uint32Array(out), 1));
}

const hueCache = new Map();
function hueTexture(base, hue) {
  const key = base.uuid + ':' + hue.toFixed(4);
  if (hueCache.has(key)) return hueCache.get(key);
  const img = base.image;
  const w = img.width, h = img.height;
  const canvas = document.createElement('canvas');
  canvas.width = w; canvas.height = h;
  const ctx = canvas.getContext('2d', { willReadFrequently: true });
  ctx.drawImage(img, 0, 0);
  const data = ctx.getImageData(0, 0, w, h);
  const p = data.data;
  for (let i = 0; i < p.length; i += 4) {
    const [r, g, b] = rotateHue(p[i] / 255, p[i + 1] / 255, p[i + 2] / 255, hue);
    p[i] = r * 255; p[i + 1] = g * 255; p[i + 2] = b * 255;
  }
  ctx.putImageData(data, 0, 0);
  const tex = new THREE.CanvasTexture(canvas);
  tex.flipY = base.flipY;
  tex.colorSpace = base.colorSpace;
  tex.wrapS = base.wrapS; tex.wrapT = base.wrapT;
  tex.anisotropy = base.anisotropy;
  hueCache.set(key, tex);
  return tex;
}

// same HSV rotation as blender_export.hue_rotate
function rotateHue(r, g, b, amount) {
  const mx = Math.max(r, g, b), mn = Math.min(r, g, b), d = mx - mn;
  let h = 0;
  if (d > 1e-6) {
    if (mx === r) h = (((g - b) / d) % 6 + 6) % 6;
    else if (mx === g) h = (b - r) / d + 2;
    else h = (r - g) / d + 4;
  }
  h = ((h / 6 + amount) % 1 + 1) % 1;
  const s = mx > 1e-6 ? d / mx : 0, v = mx;
  const i = Math.floor(h * 6) % 6, f = h * 6 - Math.floor(h * 6);
  const p = v * (1 - s), q = v * (1 - f * s), tt = v * (1 - (1 - f) * s);
  return [[v, tt, p], [q, v, p], [p, v, tt], [p, q, v], [tt, p, v], [v, p, q]][i];
}

function applyHueAndColor(part, slot) {
  const hue = slot ? ((slot.hue % 1) + 1) % 1 : 0;
  const color = slot ? slot.color : [1, 1, 1];
  part.material.color.setRGB(color[0], color[1], color[2], THREE.SRGBColorSpace);
  const key = part.baseMap && hue > 1e-4 && hue < 1 - 1e-4 ? hue.toFixed(4) : '';
  if (key === part.hueKey) return;
  part.hueKey = key;
  part.material.map = key ? hueTexture(part.baseMap, hue) : part.baseMap;
  part.material.needsUpdate = true;
}

function applyShapes(part, meshState) {
  const infl = part.mesh.morphTargetInfluences;
  if (!infl) return;
  infl.fill(0);
  for (const [i, v] of Object.entries(meshState.shapesByIndex || {})) {
    const j = Number(i);
    if (j < infl.length) infl[j] = v / 100;
  }
  const dict = part.mesh.morphTargetDictionary || {};
  for (const [name, v] of Object.entries(meshState.shapesByName || {})) {
    if (name in dict) infl[dict[name]] = v / 100;
  }
}

function applyState(state) {
  lastState = state;
  if (!model || !state) return;
  const removed = new Set(state.remove || []);
  for (const part of parts) {
    const ms = (state.meshes || {})[part.meshName];
    const slot = ms && ms.slots ? ms.slots[part.slot] : null;
    part.mesh.visible = !removed.has(part.meshName) && !(slot && slot.hidden);
    applyTiles(part, slot);
    applyHueAndColor(part, slot);
    if (ms) applyShapes(part, ms);
  }
}

// ------------------------------------------------------------------ connection to the converter
async function poll() {
  let version = -1;
  let first = true;
  for (;;) {
    let snap;
    try {
      const r = await fetch('state?since=' + (first ? -1 : version), { cache: 'no-store' });
      if (!r.ok) throw new Error(r.status);
      snap = await r.json();
    } catch (e) {
      setMessage(t('disconnected', 'No connection to the converter.\nIs the converter window still open?'));
      await new Promise(res => setTimeout(res, 2000));
      continue;
    }
    first = false;
    if (snap.version === version) continue;
    version = snap.version;
    texts = snap.texts || {};
    applyTexts();
    try {
      if (snap.model && snap.model !== modelKey) await loadModel(snap.model);
      if (snap.state) applyState(snap.state);
      setMessage(snap.message || (snap.model ? '' : t('waiting', 'Choose an avatar in the converter.')));
    } catch (e) {
      setMessage(t('failed', 'Model could not be loaded') + ':\n' + e);
    }
  }
}

window.avatarSkinsViewer = { get parts() { return parts; }, applyState };  // for debugging in the console
applyTexts();
poll();

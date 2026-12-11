/* Model showcase core: stage, loading, particles, shards, gallery, turntable inspection.
   A concept's "In action" view is a scene registered with Showcase.register(id, factory, looks);
   looks maps a model id to a function that restyles that model for its tab as the scene shows it.
   see scene-frost-lance.js. Effects and helpers several scenes share live in kit.js.
   A concept with "scene": "turntable" needs no code at all. */
(function () {
'use strict';
const T = THREE;
const $ = id => document.getElementById(id);
const clamp = (v, a = 0, b = 1) => Math.max(a, Math.min(b, v));
const reduce = matchMedia('(prefers-reduced-motion: reduce)').matches;
const esc = s => String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
const S = { scenes: {}, clamp, reduce, esc, time: { scale: 1, hitstop: 0 } };
window.Showcase = S;
S.register = (id, factory, looks = {}) => { S.scenes[id] = { factory, looks }; };
S.rand = (a, b) => a + Math.random() * (b - a);
S.outBack = t => { const c = 1.9; t -= 1; return 1 + (c + 1) * t * t * t + c * t * t; };

/* ---------- renderer and stage ---------- */
const view = $('view');
const renderer = new T.WebGLRenderer({ antialias: true });
renderer.setPixelRatio(Math.min(2, devicePixelRatio || 1));
renderer.outputEncoding = T.sRGBEncoding;
renderer.toneMapping = T.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.05;
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = T.PCFSoftShadowMap;
view.prepend(renderer.domElement);

const scene = new T.Scene();
const skyCol = new T.Color('#f0c48f');
scene.background = skyCol;
scene.fog = new T.Fog(skyCol, 24, 70);
const camera = new T.PerspectiveCamera(36, 16 / 9, 0.03, 200);
const controls = new T.OrbitControls(camera, renderer.domElement);
controls.enableDamping = true;
controls.maxPolarAngle = Math.PI * 0.495;
controls.minDistance = 0.25;
controls.maxDistance = 45;
controls.autoRotateSpeed = 1.4;
/* the view, for checks scripted from the browser console (scenes get these through ctx) */
S.view = { camera, controls };

{ /* image-based light from the stage's own sky and sand, so metal reads as metal, not black */
  const sky = new T.Scene();
  const dome = new T.Mesh(new T.SphereGeometry(10, 32, 16), new T.ShaderMaterial({
    side: T.BackSide,
    vertexShader: 'varying vec3 vP;void main(){vP=position;gl_Position=projectionMatrix*modelViewMatrix*vec4(position,1.);}',
    fragmentShader: 'varying vec3 vP;void main(){float h=normalize(vP).y;vec3 top=vec3(1.,.88,.72),hor=vec3(.98,.78,.56),low=vec3(.55,.40,.26);gl_FragColor=vec4(h>0.?mix(hor,top,pow(h,.6)):mix(hor,low,pow(-h,.4)),1.);}'
  }));
  sky.add(dome);
  const pmrem = new T.PMREMGenerator(renderer);
  scene.environment = pmrem.fromScene(sky, 0.02).texture;
  pmrem.dispose();
}
scene.add(new T.HemisphereLight('#fff1dc', '#9a7048', 0.35));
const sun = new T.DirectionalLight('#fff3dd', 1.2);
sun.position.set(6, 13, 8);
sun.castShadow = true;
sun.shadow.mapSize.set(2048, 2048);
Object.assign(sun.shadow.camera, { left: -9, right: 9, top: 9, bottom: -9, near: 1, far: 45 });
sun.shadow.bias = -0.0004;
sun.shadow.normalBias = 0.02;
scene.add(sun);

const ground = new T.Mesh(new T.CircleGeometry(70, 72), new T.MeshStandardMaterial({ color: '#c99a62', roughness: 1 }));
ground.rotation.x = -Math.PI / 2;
ground.receiveShadow = true;
scene.add(ground);
{ /* a ring of low-poly mesas so the stage reads as the desert, not a void */
  let s = 5;
  const rnd = () => (s = s * 16807 % 2147483647) / 2147483647;
  const rockMat = new T.MeshStandardMaterial({ color: '#b97f5c', roughness: 1, flatShading: true });
  for (let i = 0; i < 22; i++) {
    const a = i / 22 * Math.PI * 2 + rnd() * 0.2, r = 22 + rnd() * 14;
    const rock = new T.Mesh(new T.IcosahedronGeometry(1, 0), rockMat);
    rock.scale.set(2 + rnd() * 4, 1.5 + rnd() * 4, 2 + rnd() * 4);
    rock.position.set(Math.cos(a) * r, rock.scale.y * 0.35, Math.sin(a) * r);
    rock.rotation.y = rnd() * 6;
    scene.add(rock);
  }
}
const stage = new T.Group();
scene.add(stage);
S.stage = stage;

const composer = new T.EffectComposer(renderer);
composer.addPass(new T.RenderPass(scene, camera));
const bloom = new T.UnrealBloomPass(new T.Vector2(512, 512), 0.55, 0.3, 0.97);
composer.addPass(bloom);
composer.addPass(new T.ShaderPass(T.GammaCorrectionShader));
let useBloom = true;

function resize() {
  const w = Math.max(1, view.clientWidth), h = Math.max(1, view.clientHeight);
  renderer.setSize(w, h, false);
  composer.setSize(w, h);
  camera.aspect = w / h;
  camera.updateProjectionMatrix();
  pointScale = h * renderer.getPixelRatio() / (2 * Math.tan(T.MathUtils.degToRad(camera.fov) / 2));
  glow.material.uniforms.scale.value = pointScale;
  mist.material.uniforms.scale.value = pointScale;
}
let pointScale = 600;

/* ---------- particles: soft round sprites, sized in metres ---------- */
function glowTexture() {
  const c = document.createElement('canvas');
  c.width = c.height = 64;
  const g = c.getContext('2d'), r = g.createRadialGradient(32, 32, 0, 32, 32, 32);
  r.addColorStop(0, 'rgba(255,255,255,1)');
  r.addColorStop(0.35, 'rgba(255,255,255,.75)');
  r.addColorStop(1, 'rgba(255,255,255,0)');
  g.fillStyle = r;
  g.fillRect(0, 0, 64, 64);
  return new T.CanvasTexture(c);
}
const spriteTex = glowTexture();
S.spriteTex = spriteTex;
class Particles {
  constructor(max, blending) {
    this.max = max;
    this.list = [];
    const g = new T.BufferGeometry();
    this.pos = new Float32Array(max * 3);
    this.col = new Float32Array(max * 3);
    this.size = new Float32Array(max);
    this.alpha = new Float32Array(max);
    g.setAttribute('position', new T.BufferAttribute(this.pos, 3).setUsage(T.DynamicDrawUsage));
    g.setAttribute('pcolor', new T.BufferAttribute(this.col, 3).setUsage(T.DynamicDrawUsage));
    g.setAttribute('size', new T.BufferAttribute(this.size, 1).setUsage(T.DynamicDrawUsage));
    g.setAttribute('alpha', new T.BufferAttribute(this.alpha, 1).setUsage(T.DynamicDrawUsage));
    this.material = new T.ShaderMaterial({
      uniforms: { map: { value: spriteTex }, scale: { value: pointScale } },
      vertexShader: 'attribute float size;attribute float alpha;attribute vec3 pcolor;varying float vA;varying vec3 vC;uniform float scale;void main(){vA=alpha;vC=pcolor;vec4 mv=modelViewMatrix*vec4(position,1.);gl_PointSize=size*scale/max(.01,-mv.z);gl_Position=projectionMatrix*mv;}',
      fragmentShader: 'uniform sampler2D map;varying float vA;varying vec3 vC;void main(){vec4 t=texture2D(map,gl_PointCoord);gl_FragColor=vec4(vC*t.rgb,t.a*vA);}',
      transparent: true, depthWrite: false, blending
    });
    this.geo = g;
    this.points = new T.Points(g, this.material);
    this.points.frustumCulled = false;
    this.points.renderOrder = 5;
    scene.add(this.points);
  }
  emit(o) {
    if (this.list.length >= this.max) this.list.shift();
    this.list.push(Object.assign({ vx: 0, vy: 0, vz: 0, g: 0, drag: 0, size: 0.1, grow: 0, alpha: 1, color: new T.Color(1, 1, 1) }, o, { age: 0 }));
  }
  burst(at, n, o) {
    for (let i = 0; i < n; i++) {
      const d = new T.Vector3(S.rand(-1, 1), S.rand(-1, 1), S.rand(-1, 1)).normalize().multiplyScalar(S.rand(o.speed * 0.35, o.speed));
      this.emit(Object.assign({}, o, { x: at.x, y: at.y, z: at.z, vx: d.x, vy: d.y + (o.lift || 0), vz: d.z, life: S.rand(o.life * 0.6, o.life), size: S.rand(o.size * 0.6, o.size) }));
    }
  }
  update(dt) {
    const keep = [];
    for (const p of this.list) {
      p.age += dt;
      if (p.age >= p.life) continue;
      const k = Math.exp(-p.drag * dt);
      p.vx *= k; p.vy = p.vy * k - p.g * dt; p.vz *= k;
      p.x += p.vx * dt; p.y += p.vy * dt; p.z += p.vz * dt;
      if (p.y < 0.02 && p.g > 0) { p.y = 0.02; p.vy *= -0.3; p.vx *= 0.6; p.vz *= 0.6; }
      keep.push(p);
    }
    this.list = keep;
    keep.forEach((p, i) => {
      const t = p.age / p.life;
      this.pos[i * 3] = p.x; this.pos[i * 3 + 1] = p.y; this.pos[i * 3 + 2] = p.z;
      this.col[i * 3] = p.color.r; this.col[i * 3 + 1] = p.color.g; this.col[i * 3 + 2] = p.color.b;
      this.size[i] = p.size * (1 + p.grow * t);
      this.alpha[i] = p.alpha * (t < 0.1 ? t / 0.1 : 1 - (t - 0.1) / 0.9);
    });
    this.geo.setDrawRange(0, keep.length);
    for (const a of ['position', 'pcolor', 'size', 'alpha']) this.geo.attributes[a].needsUpdate = true;
  }
  clear() { this.list = []; this.geo.setDrawRange(0, 0); }
}
const glow = new Particles(1500, T.AdditiveBlending);
const mist = new Particles(700, T.NormalBlending);
S.fx = { glow, mist };

/* ---------- shards: loose meshes with gravity, spin, ground bounce, shrink-out ---------- */
let shards = [];
S.addShard = (mesh, o) => {
  stage.add(mesh);
  shards.push(Object.assign({ mesh, v: new T.Vector3(), spin: new T.Vector3(), life: 1.6, age: 0, base: mesh.scale.clone() }, o));
};
function updateShards(dt) {
  shards = shards.filter(s => {
    s.age += dt;
    const m = s.mesh;
    if (s.age >= s.life) { m.removeFromParent(); return false; }
    s.v.y -= 18 * dt;
    m.position.addScaledVector(s.v, dt);
    m.rotation.x += s.spin.x * dt; m.rotation.y += s.spin.y * dt; m.rotation.z += s.spin.z * dt;
    if (m.position.y < 0.03) { m.position.y = 0.03; s.v.y *= -0.32; s.v.x *= 0.55; s.v.z *= 0.55; s.spin.multiplyScalar(0.6); }
    const k = clamp((s.life - s.age) / 0.45);
    m.scale.copy(s.base).multiplyScalar(k);
    return true;
  });
}

/* ---------- tickers: per-frame helpers (kit.js) that live as long as the stage ---------- */
const tickers = [];
S.addTicker = t => { tickers.push(t); };

/* ---------- juice ---------- */
let shakeMag = 0, flashA = 0;
S.shake = m => { if (!reduce) shakeMag = Math.max(shakeMag, m); };
S.flash = a => { if (!reduce) flashA = Math.max(flashA, a); };
S.hitstop = s => { S.time.hitstop = Math.max(S.time.hitstop, s); };

/* ---------- sound: synthesized, so the page ships no audio files ---------- */
let AC = null, noiseBuf = null;
S.soundOn = true;
S.unlockAudio = () => {
  if (!AC) { const C = window.AudioContext || window.webkitAudioContext; if (C) AC = new C(); }
  if (AC && AC.state === 'suspended') AC.resume();
};
S.tone = (f0, f1, dur, type, gain, delay = 0) => {
  if (!AC || !S.soundOn) return;
  const t = AC.currentTime + delay, o = AC.createOscillator(), v = AC.createGain();
  o.type = type;
  o.frequency.setValueAtTime(f0, t);
  o.frequency.exponentialRampToValueAtTime(f1, t + dur);
  v.gain.setValueAtTime(gain, t);
  v.gain.exponentialRampToValueAtTime(0.001, t + dur);
  o.connect(v).connect(AC.destination);
  o.start(t); o.stop(t + dur + 0.02);
};
S.noise = (dur, freq, q, gain, ftype = 'bandpass', delay = 0) => {
  if (!AC || !S.soundOn) return;
  if (!noiseBuf) {
    noiseBuf = AC.createBuffer(1, AC.sampleRate, AC.sampleRate);
    const d = noiseBuf.getChannelData(0);
    for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
  }
  const t = AC.currentTime + delay, s = AC.createBufferSource(), f = AC.createBiquadFilter(), v = AC.createGain();
  s.buffer = noiseBuf; f.type = ftype; f.frequency.value = freq; f.Q.value = q;
  v.gain.setValueAtTime(gain, t);
  v.gain.exponentialRampToValueAtTime(0.001, t + dur);
  s.connect(f).connect(v).connect(AC.destination);
  s.start(t); s.stop(t + dur + 0.02);
};
S.hum = () => {
  if (!AC || !S.soundOn) return null;
  const o = AC.createOscillator(), o2 = AC.createOscillator(), f = AC.createBiquadFilter(), v = AC.createGain();
  o.type = 'sawtooth'; o2.type = 'sine'; f.type = 'lowpass'; f.frequency.value = 1500;
  v.gain.value = 0.0001;
  v.gain.exponentialRampToValueAtTime(0.045, AC.currentTime + 0.1);
  o.connect(f); o2.connect(f); f.connect(v).connect(AC.destination);
  o.start(); o2.start();
  return {
    set(k) { o.frequency.setTargetAtTime(200 + 520 * k, AC.currentTime, 0.03); o2.frequency.setTargetAtTime(640 + 1300 * k, AC.currentTime, 0.03); },
    stop() { v.gain.setTargetAtTime(0.0001, AC.currentTime, 0.02); o.stop(AC.currentTime + 0.12); o2.stop(AC.currentTime + 0.12); }
  };
};

/* ---------- assets ---------- */
const loader = new T.GLTFLoader();
const assets = { player: null, models: {}, clips: [], rawClips: [] };
S.assets = assets;
function loadGLB(url, onBytes) {
  return new Promise((res, rej) => loader.load(url, res, e => onBytes(e.loaded, e.total), rej));
}
/* Mixamo clips walk away from the origin; the showcase moves bodies itself, so the hips keep
   only their vertical travel. In this export the hips' parent is Z-up (the armature's 90-degree
   X rotation), so X and Y are the ground plane. */
function stripRootMotion(clip) {
  for (const tr of clip.tracks) {
    if (!/Hips\.position$/.test(tr.name)) continue;
    const v = tr.values, x0 = v[0], y0 = v[1];
    for (let i = 0; i < v.length; i += 3) { v[i] = x0; v[i + 1] = y0; }
  }
  return clip;
}
function prepare(root) {
  root.traverse(o => {
    if (!o.isMesh) return;
    o.castShadow = true;
    o.receiveShadow = true;
    for (const m of [].concat(o.material)) {
      /* palette.blend's Mat_Emissive_* have no emission in Blender (Unity lights them), so glow them by name */
      if (m.emissive && /^Mat_Emissive_/.test(m.name)) m.emissive.copy(m.color);
      if (m.emissive && m.emissive.getHex() !== 0) m.emissiveIntensity = 2.2;
      /* three's transmission pass renders the palette glass near-black; plain alpha blending reads as the Eevee renders do */
      if (m.transmission) m.transmission = 0;
      if (m.transparent) m.depthWrite = false;
    }
  });
}
function stats(root) {
  let tris = 0, parts = 0;
  const box = new T.Box3().setFromObject(root), size = box.getSize(new T.Vector3());
  root.traverse(o => {
    if (!o.isMesh) return;
    parts++;
    const g = o.geometry;
    tris += (g.index ? g.index.count : g.attributes.position.count) / 3;
  });
  return { tris: Math.round(tris), parts, size };
}
S.cloneDeep = (root) => {
  const c = T.SkeletonUtils.clone(root);
  c.traverse(o => { if (o.isMesh) o.material = Array.isArray(o.material) ? o.material.map(m => m.clone()) : o.material.clone(); });
  return c;
};

/* A player body: the game's astronaut with its own mixer, and its own materials when asked. */
S.makePlayer = (opts = {}) => {
  const obj = opts.ownMaterials ? S.cloneDeep(assets.player.scene) : T.SkeletonUtils.clone(assets.player.scene);
  obj.traverse(o => { if (o.isMesh) { o.frustumCulled = false; o.castShadow = true; } });
  const mixer = new T.AnimationMixer(obj);
  const actions = {};
  for (const clip of assets.clips) actions[clip.name] = mixer.clipAction(clip);
  let current = null;
  const body = {
    obj, mixer, actions,
    clip: () => current,
    /* a scene's own variant of a clip (see kit.inPlace), played by name like the stock ones */
    useClip(name, clip) { actions[name] = mixer.clipAction(clip); },
    /* stop every clip at once, with no fade: before measuring a pose or a hard cut */
    rest() { mixer.stopAllAction(); current = null; },
    play(name, fade = 0.2, once = false) {
      const a = actions[name];
      if (!a || current === a) return a;
      a.reset();
      a.setLoop(once ? T.LoopOnce : T.LoopRepeat, Infinity);
      a.clampWhenFinished = once;
      a.play();
      if (current) current.crossFadeTo(a, fade, false);
      current = a;
      return a;
    },
    bone: n => obj.getObjectByName(n),
    materials() { const out = []; obj.traverse(o => { if (o.isMesh) out.push(...[].concat(o.material)); }); return out; }
  };
  return body;
};

/* ---------- UI ---------- */
let manifest = null, concept = null, current = null, tabKey = null;
const controlsEl = $('controls');
const liveButtons = [];

function setLoading(text, frac) {
  $('loadText').textContent = text;
  $('loadBar').style.width = Math.round(clamp(frac) * 100) + '%';
}
function button(label, sub, onClick, extra = {}) {
  const b = document.createElement('button');
  b.className = 'btn' + (extra.toggle ? ' tog' : '');
  b.type = 'button';
  b.innerHTML = esc(label) + (sub ? '<small>' + esc(sub) + '</small>' : '');
  if (extra.toggle) b.setAttribute('aria-pressed', String(!!extra.on));
  if (extra.press) {
    b.classList.add('hold');
    let down = false;
    const up = () => { if (down) { down = false; extra.release(); } };
    b.addEventListener('pointerdown', e => { S.unlockAudio(); down = true; b.setPointerCapture(e.pointerId); extra.press(); });
    b.addEventListener('pointerup', up);
    b.addEventListener('pointercancel', up);
    b.addEventListener('keydown', e => { if ((e.code === 'Space' || e.code === 'Enter') && !e.repeat) { e.preventDefault(); down = true; extra.press(); } });
    b.addEventListener('keyup', e => { if (e.code === 'Space' || e.code === 'Enter') { e.preventDefault(); up(); } });
  } else b.addEventListener('click', () => {
    S.unlockAudio();
    if (extra.toggle) { const on = b.getAttribute('aria-pressed') !== 'true'; b.setAttribute('aria-pressed', String(on)); onClick(on); }
    else onClick();
  });
  if (extra.live) liveButtons.push({ b, live: extra.live });
  return b;
}
function group(title, buttons) {
  const g = document.createElement('div');
  if (title) { const h = document.createElement('h3'); h.textContent = title; g.append(h); }
  const r = document.createElement('div');
  r.className = 'row';
  r.append(...buttons);
  g.append(r);
  return g;
}
function commonToggles() {
  return group('View', [
    button('Sound', '', on => { S.soundOn = on; }, { toggle: true, on: S.soundOn }),
    button('Slow motion', '', on => { S.time.scale = on ? 0.3 : 1; }, { toggle: true, on: S.time.scale < 1 }),
    button('Glow', '', on => { useBloom = on; }, { toggle: true, on: useBloom })
  ]);
}

function clearStage() {
  if (current && current.dispose) current.dispose();
  current = null;
  stage.clear();
  shards = [];
  glow.clear();
  mist.clear();
  liveButtons.length = 0;
  controlsEl.replaceChildren();
  $('tag').hidden = true;
  floatersEl.replaceChildren();
  floaters = [];
  tickers.forEach(t => t.clear());
  $('hud').replaceChildren();
  controls.autoRotate = false;
  S.time.hitstop = 0;
}
function frame(target, radius, dir) {
  const dist = radius / Math.sin(T.MathUtils.degToRad(camera.fov) / 2) * 1.08;
  controls.target.copy(target);
  camera.position.copy(target).addScaledVector(dir.clone().normalize(), dist);
  controls.update();
}

function showAction() {
  clearStage();
  current = S.scenes[concept.scene].factory({ T, S, stage, camera, controls, concept, models: assets.models, frame });
  for (const g of current.groups) controlsEl.append(group(g.title, g.buttons.map(d => button(d.label, d.sub, d.run, d))));
  controlsEl.append(commonToggles());
  $('hint').textContent = current.hint || 'Drag to orbit, scroll to zoom';
}
function showModel(name, gltf, isPlayer, look) {
  clearStage();
  const obj = S.cloneDeep(gltf.scene);
  if (look) look(obj);
  const box = new T.Box3().setFromObject(obj), c = box.getCenter(new T.Vector3()), size = box.getSize(new T.Vector3());
  const small = size.length() < 1.5;
  obj.position.sub(new T.Vector3(c.x, box.min.y, c.z));
  const holder = new T.Group();
  holder.add(obj);
  if (small) holder.position.y = 0.35;
  stage.add(holder);
  let mixer = null;
  if (isPlayer) {
    mixer = new T.AnimationMixer(obj);
    mixer.clipAction(assets.clips.find(k => k.name === 'Idle')).play();
  }
  const r = size.length() / 2;
  frame(new T.Vector3(0, holder.position.y + size.y / 2, 0), r, new T.Vector3(1, 0.45, 1.3));
  controls.autoRotate = !reduce;
  const mats = [];
  obj.traverse(o => { if (o.isMesh) mats.push(...[].concat(o.material)); });
  current = {
    update(dt) {
      if (mixer) mixer.update(dt);
      if (small) holder.position.y = 0.35 + Math.sin(performance.now() / 700) * 0.02;
    }
  };
  controlsEl.append(group('Inspect', [
    button('Wireframe', 'see the topology', on => mats.forEach(m => { m.wireframe = on; }), { toggle: true }),
    button('Turntable', 'auto-rotate', on => { controls.autoRotate = on; }, { toggle: true, on: controls.autoRotate }),
    button('Reset view', '', () => frame(new T.Vector3(0, holder.position.y + size.y / 2, 0), r, new T.Vector3(1, 0.45, 1.3)))
  ]));
  controlsEl.append(commonToggles());
  const st = stats(gltf.scene);
  $('hud').innerHTML = '<span class="chip">' + esc(name) + '</span><span class="chip">' + st.tris.toLocaleString() + ' <b>tris</b></span>';
  $('hint').textContent = 'Drag to orbit, scroll to zoom';
}

function renderTabs() {
  const tabs = [];
  if (concept.scene !== 'turntable') tabs.push({ key: 'action', label: 'In action', show: showAction });
  for (const m of concept.models) tabs.push({ key: m.id, label: m.name, show: () => showModel(m.name, assets.models[m.id], false, S.scenes[concept.scene]?.looks[m.id]) });
  tabs.push({ key: 'player', label: manifest.player.name + ' (player)', show: () => showModel(manifest.player.name, assets.player, true) });
  const el = $('tabs');
  el.replaceChildren(...tabs.map(t => {
    const b = document.createElement('button');
    b.className = 'tab';
    b.type = 'button';
    b.setAttribute('role', 'tab');
    b.textContent = t.label;
    b.setAttribute('aria-selected', 'false');
    b.addEventListener('click', () => { S.unlockAudio(); select(t); });
    t.el = b;
    return b;
  }));
  function select(t) {
    tabKey = t.key;
    tabs.forEach(x => x.el.setAttribute('aria-selected', String(x === t)));
    t.show();
  }
  select(tabs.find(t => t.key === tabKey) || tabs[0]);
}
function renderModelTable() {
  const rows = concept.models.map(m => ({ name: m.name, gltf: assets.models[m.id], build: m.build }));
  rows.push({ name: manifest.player.name + ' (player)', gltf: assets.player, build: manifest.player.build });
  $('modelsTitle').textContent = concept.name + ': models';
  $('modelRows').innerHTML = rows.map(r => {
    const s = stats(r.gltf.scene);
    return '<tr><td>' + esc(r.name) + '</td><td class="n">' + s.tris.toLocaleString() + '</td><td class="n">' + s.parts +
      '</td><td class="n">' + [s.size.x, s.size.y, s.size.z].map(v => v.toFixed(2)).join(' x ') + '</td><td><code>' + esc(r.build) + '</code></td></tr>';
  }).join('');
  $('modelNote').textContent = concept.summary + ' Sizes are true metres; the player is the game\'s 2.98 m astronaut.';
}
function renderRack() {
  $('rack').replaceChildren(...manifest.concepts.map(c => {
    const b = document.createElement('button');
    b.className = 'card';
    b.type = 'button';
    b.innerHTML = '<b>' + esc(c.name) + '</b><span>' + esc(c.kind) + ', ' + esc(c.status.toLowerCase()) + '</span><span>' + esc(c.models.length + ' model' + (c.models.length === 1 ? '' : 's')) + '</span>';
    b.setAttribute('aria-current', String(c === concept));
    b.addEventListener('click', () => openConcept(c));
    return b;
  }));
}
async function openConcept(c) {
  concept = c;
  tabKey = null;
  renderRack();
  const todo = c.models.filter(m => !assets.models[m.id]);
  if (todo.length) {
    $('loading').hidden = false;
    for (const m of todo) {
      assets.models[m.id] = await loadGLB(m.file, (a, t) => setLoading('Loading ' + m.name, t ? a / t : 0.5));
      prepare(assets.models[m.id].scene);
    }
    $('loading').hidden = true;
  }
  renderTabs();
  renderModelTable();
}

/* ---------- input ---------- */
view.addEventListener('keydown', e => {
  if (e.code !== 'Space' || e.repeat || !current || !current.press) return;
  e.preventDefault(); S.unlockAudio(); current.press();
});
view.addEventListener('keyup', e => {
  if (e.code !== 'Space' || !current || !current.release) return;
  e.preventDefault(); current.release();
});
view.addEventListener('pointerdown', S.unlockAudio);
document.querySelectorAll('[data-copy]').forEach(b => b.addEventListener('click', () => {
  const text = $(b.dataset.copy).textContent;
  navigator.clipboard.writeText(text).then(() => { b.textContent = 'Copied'; }, () => { b.textContent = 'Select to copy'; });
}));

/* ---------- loop ---------- */
const tagEl = $('tag'), pipRow = $('tagPips'), pipEls = [...pipRow.querySelectorAll('i')], tagLabel = $('tagLabel');
const tagBar = $('tagBar'), tagFill = tagBar.querySelector('b'), flashEl = $('flash'), floatersEl = $('floaters');
let hudKey = '', floaters = [];
function toScreen(world) {
  const p = world.clone().project(camera);
  return p.z > 1 ? null : { x: (p.x + 1) / 2 * view.clientWidth, y: (1 - p.y) / 2 * view.clientHeight };
}
/* The label over a body: `pips` (0-3 stacks) and `bar` (0-1 health) are each shown only when given. */
S.tag = (world, { label = '', pips = null, bar = null, barColor = '#c79bff' } = {}) => {
  const at = world && toScreen(world);
  if (!at) { tagEl.hidden = true; return; }
  tagEl.hidden = false;
  tagEl.style.left = at.x + 'px';
  tagEl.style.top = at.y + 'px';
  tagLabel.textContent = label;
  pipRow.hidden = pips === null;
  pipEls.forEach((el, i) => el.classList.toggle('on', i < pips));
  tagBar.hidden = bar === null;
  tagFill.style.width = Math.round(clamp(bar ?? 0) * 100) + '%';
  tagFill.style.background = barColor;
};
/* Text that rises off a point in the world and fades: damage numbers, "Out of range". */
S.floatText = (world, text, color = '#fff') => {
  const el = document.createElement('span');
  el.textContent = text;
  el.style.color = color;
  floatersEl.append(el);
  floaters.push({ el, world: world.clone(), age: 0, life: 0.9 });
};
function updateFloaters(dt) {
  floaters = floaters.filter(f => {
    f.age += dt;
    const at = toScreen(f.world.clone().add(new T.Vector3(0, f.age * 0.9, 0)));
    if (f.age >= f.life || !at) { f.el.remove(); return false; }
    f.el.style.left = at.x + 'px';
    f.el.style.top = at.y + 'px';
    f.el.style.opacity = String(1 - Math.max(0, f.age / f.life - 0.6) / 0.4);
    return true;
  });
}
let last = performance.now(), liveTick = 0;
function loop(now) {
  const raw = Math.min(0.05, (now - last) / 1000);
  last = now;
  const dt = raw * S.time.scale;
  let gdt = dt;
  if (S.time.hitstop > 0) { S.time.hitstop -= dt; gdt = 0; }
  controls.update();
  if (current && current.update) current.update(gdt, dt);
  glow.update(gdt || dt * 0.2);
  mist.update(gdt || dt * 0.2);
  updateShards(gdt);
  tickers.forEach(t => t.update(gdt));
  updateFloaters(raw);
  if (current && current.hud) {
    const chips = current.hud(), key = chips.join('|');
    if (key !== hudKey) { hudKey = key; $('hud').innerHTML = chips.map(c => '<span class="chip">' + c + '</span>').join(''); }
  }
  if ((liveTick += raw) > 0.1) { liveTick = 0; liveButtons.forEach(x => x.b.classList.toggle('live', !!x.live())); }
  const off = new T.Vector3();
  if (shakeMag > 0) { off.set(S.rand(-1, 1), S.rand(-1, 1), S.rand(-1, 1)).multiplyScalar(shakeMag); camera.position.add(off); }
  if (useBloom) composer.render(); else renderer.render(scene, camera);
  camera.position.sub(off);
  shakeMag = Math.max(0, shakeMag - raw * 0.5);
  flashA = Math.max(0, flashA - raw * 2.4);
  flashEl.style.opacity = flashA;
  requestAnimationFrame(loop);
}

S.boot = async () => {
  new ResizeObserver(resize).observe(view);
  resize();
  frame(new T.Vector3(0, 1.5, 0), 5, new T.Vector3(0.3, 0.35, 1));
  requestAnimationFrame(loop);
  try {
    manifest = await (await fetch('manifest.json')).json();
    assets.player = await loadGLB(manifest.player.file, (a, t) => setLoading('Loading the player model, ' + (a / 1048576).toFixed(1) + (t ? ' of ' + (t / 1048576).toFixed(1) : '') + ' MB', t ? a / t : 0.5));
    prepare(assets.player.scene);
    assets.rawClips = assets.player.animations.map(c => c.clone());
    assets.clips = assets.player.animations.map(stripRootMotion);
    await openConcept(manifest.concepts[0]);
  } catch (err) {
    setLoading('Could not load the showcase: ' + err.message, 0);
    throw err;
  }
};
})();

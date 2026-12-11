/* Frost Lance "In action" scene: the game's astronaut fires the Frost Lance at a second astronaut,
   who chills, freezes inside the frost bubble, struggles, thaws or shatters out. */
(function () {
'use strict';
const T = THREE;

/* The freeze bubble's ice. The palette has no ice material, so both the scene and the model tab dress it here. */
const shellMat = new T.MeshStandardMaterial({ color: '#bfeeff', emissive: '#3aa9e0', emissiveIntensity: 0.28, roughness: 0.08, transparent: true, opacity: 0.42, flatShading: true, side: T.DoubleSide, depthWrite: false });
const crystalIce = new T.MeshStandardMaterial({ color: '#d4f5ff', emissive: '#56c8f5', emissiveIntensity: 0.4, roughness: 0.2, flatShading: true, transparent: true, opacity: 0.88 });
const rimeMat = new T.MeshStandardMaterial({ color: '#f4fdff', roughness: 0.9, transparent: true, opacity: 0.85, depthWrite: false, polygonOffset: true, polygonOffsetFactor: -2 });
function dressBubble(root) {
  root.traverse(o => {
    if (!o.isMesh) return;
    o.castShadow = false;
    if (/Shell/.test(o.name) || /Shell/.test(o.parent.name)) o.material = shellMat.clone();
    else if (/Rime/.test(o.name) || /Rime/.test(o.parent.name)) { o.material = rimeMat.clone(); o.receiveShadow = true; }
    else o.material = crystalIce.clone();
  });
  return root;
}

Showcase.register('frost-lance', function (ctx) {
const { S, stage, concept, models, frame } = ctx;
const { clamp, rand, outBack } = S;
const K = S.kit;

const CFG = {
  chargeTime: 0.55, equipTime: 0.6, recoilTime: 0.22, ammo: 5, regenDelay: 1, regenEvery: 1.2, lockTime: 1.8,
  boltSpeed: 19, boltSpeedFull: 26, slow: [1, 0.62, 0.32], stackDecay: 3,
  freezeTime: 2.4, struggleEvery: [0.28, 0.4], struggleCut: 0.12, thawTime: 0.7, warmTime: 2.4,
  hitstopFreeze: 0.09, hitstopShatter: 0.14, strafeSpeed: 1.7, lane: 1.6, gripLift: 0.05,
  aimTurn: Math.PI / 2
};
const SHOOTER_AT = new T.Vector3(-3.6, 0, 0), TARGET_X = 3.6;
const ICE = new T.Color('#c4f0ff'), ICE_DEEP = new T.Color('#2f9fd6'), WARM = new T.Color('#ff7a2e'), FLASH = new T.Color(1, 1, 1);
const GLOW_ICE = new T.Color(0.55, 0.88, 1).multiplyScalar(2.4), GLOW_WHITE = new T.Color(2.6, 2.8, 3);
const GLOW_WARM = new T.Color(2.4, 0.9, 0.25), MIST = new T.Color(0.95, 0.98, 1), DRIP = new T.Color(0.45, 0.78, 1);
const { glow, mist } = S.fx;
const v1 = new T.Vector3();

/* ---------- bodies ---------- */
const shooter = S.makePlayer();
shooter.obj.position.copy(SHOOTER_AT);
shooter.obj.rotation.y = Math.PI / 2;
const target = S.makePlayer({ ownMaterials: true });
target.obj.position.set(TARGET_X, 0, 0);
target.obj.rotation.y = -Math.PI / 2;
stage.add(shooter.obj, target.obj);
const targetTint = K.tinter(target);
const targetSpine = target.bone('mixamorigSpine1'), targetHead = target.bone('mixamorigHead');

/* ---------- the gun, mounted in the shooter's right hand ---------- */
const gun = S.cloneDeep(models.frost_lance.scene);
const part = n => gun.getObjectByName(n);
const coils = [0, 1, 2].map(i => part('Mesh_FrostLance_Coil' + i));
const cores = [0, 1, 2, 3, 4].map(i => part('Mesh_FrostLance_VialCore' + i));
const crystal = part('Mesh_FrostLance_Crystal'), gauge = part('Mesh_FrostLance_Gauge'), muzzle = part('Marker_Muzzle');
const coilMats = coils.map(c => K.matsOf(c)[0]), crystalMat = K.matsOf(crystal)[0], gaugeMat = K.matsOf(gauge)[0];
const whiteMats = K.matsOf(gun).filter(m => /White/.test(m.name));
const whiteBase = whiteMats.map(m => m.color.clone());
const { kick } = K.hold(shooter, gun, { size: concept.holdSize, pose: 'Aim', lift: CFG.gripLift });
target.play('Idle', 0);

/* Two lights live for the whole scene; adding lights mid-play would recompile every shader. */
const muzzleLight = new T.PointLight('#8fe3ff', 0, 5, 2);
const boltLight = new T.PointLight('#8fe3ff', 0, 6, 2);
stage.add(muzzleLight, boltLight);

/* ---------- frost bubble pieces ---------- */
const node = K.node;
const chillRime = node(dressBubble(S.cloneDeep(models.frost_bubble.scene)), 'Rime');
chillRime.removeFromParent();
chillRime.scale.setScalar(0.001);
stage.add(chillRime);
const shellBox = new T.Box3().setFromObject(node(models.frost_bubble.scene, 'Shell'));
const SHELL_C = shellBox.getCenter(new T.Vector3()), SHELL_R = shellBox.getSize(new T.Vector3()).multiplyScalar(0.5);

function crackLines() {
  const pts = [];
  for (let c = 0; c < 8; c++) {
    const d = new T.Vector3(rand(-1, 1), rand(-0.5, 0.7), rand(-1, 1)).normalize();
    let prev = null;
    for (let k = 0; k < 9; k++) {
      d.add(new T.Vector3(rand(-0.28, 0.28), rand(-0.28, 0.28), rand(-0.28, 0.28))).normalize();
      const p = new T.Vector3(d.x * SHELL_R.x, d.y * SHELL_R.y, d.z * SHELL_R.z).multiplyScalar(1.07).add(SHELL_C);
      if (prev) pts.push(prev, p);
      prev = p;
    }
  }
  const g = new T.BufferGeometry().setFromPoints(pts);
  g.setDrawRange(0, 0);
  const m = new T.LineBasicMaterial({ color: new T.Color(2.2, 2.6, 2.9), toneMapped: false, transparent: true, opacity: 0.95 });
  const lines = new T.LineSegments(g, m);
  lines.userData.total = pts.length;
  return lines;
}
/* ---------- weapon state ---------- */
const W = { state: 'equip', t: 0, charge: 0, ammo: CFG.ammo, regen: 0, since: 9, kick: 0, dry: 0, ready: false, vented: false, buffered: false, aimHold: 0 };
let hum = null, pressing = false, bolts = [], spikes = [];
const sfx = {
  fire(full) { S.tone(full ? 2200 : 1500, 300, 0.2, 'triangle', 0.16); S.noise(0.12, 4500, 1, 0.14); if (full) S.tone(900, 2400, 0.12, 'sine', 0.08); },
  ready() { S.tone(2400, 2400, 0.12, 'sine', 0.07); S.tone(3200, 3200, 0.1, 'sine', 0.05, 0.06); },
  hit(n) { S.tone(700 + n * 260, 500 + n * 200, 0.09, 'square', 0.05); S.noise(0.1, 6000, 2, 0.1); },
  freeze() { S.noise(0.35, 1800, 0.7, 0.3, 'lowpass'); S.tone(190, 70, 0.3, 'sine', 0.25); S.tone(1800, 2600, 0.3, 'sine', 0.07, 0.05); },
  shatter() { S.noise(0.45, 5200, 0.4, 0.32); for (let i = 0; i < 7; i++) S.tone(rand(1900, 4600), rand(1500, 3600), 0.14, 'triangle', 0.05, i * 0.03); S.tone(120, 50, 0.3, 'sine', 0.2); },
  crack() { S.noise(0.06, 3200, 3, 0.12); S.tone(1300, 900, 0.04, 'square', 0.03); },
  thaw() { for (let i = 0; i < 3; i++) S.tone(1300 - i * 150, 500, 0.08, 'sine', 0.07, i * 0.13); S.noise(0.4, 7000, 0.4, 0.06, 'highpass'); },
  fizzle() { S.noise(0.35, 3400, 0.6, 0.16, 'highpass'); },
  dry() { S.tone(220, 180, 0.04, 'square', 0.07); S.noise(0.03, 8000, 2, 0.08); },
  lock() { S.noise(0.5, 1400, 0.8, 0.2, 'lowpass'); for (let i = 0; i < 4; i++) S.tone(rand(2000, 3000), rand(1500, 2000), 0.1, 'triangle', 0.03, i * 0.08); },
  vent() { S.noise(0.7, 7000, 0.3, 0.2, 'highpass'); },
  tink() { S.tone(2700, 2700, 0.13, 'sine', 0.06); },
  equip() { S.tone(300, 900, 0.18, 'triangle', 0.07); for (let i = 0; i < 5; i++) S.tone(1500 + i * 180, 1500 + i * 180, 0.06, 'sine', 0.04, 0.3 + i * 0.05); }
};
const muzzlePos = () => muzzle.getWorldPosition(new T.Vector3());
function setW(s) {
  W.state = s; W.t = 0;
  if (s === 'lock') { W.vented = false; sfx.lock(); growSpikes(); }
}
function startCharge() {
  if (W.state === 'lock' || W.ammo <= 0) { dryFire(); return; }
  if (W.state === 'equip' || W.state === 'recoil') { W.buffered = true; return; }
  if (W.state !== 'idle') return;
  setW('charging'); W.charge = 0; W.ready = false; W.aimHold = 1;
  hum = S.hum();
}
function release() { W.buffered = false; if (W.state === 'charging') fire(); }
function stopHum() { if (hum) { hum.stop(); hum = null; } }
function fire() {
  const full = W.charge >= 1, from = muzzlePos();
  stopHum();
  const aimAt = target.obj.position.clone().add(new T.Vector3(0, 1.7, 0));
  const speed = full ? CFG.boltSpeedFull : CFG.boltSpeed;
  aimAt.z += Tg.vz * from.distanceTo(aimAt) / speed;
  const dir = aimAt.sub(from).normalize();
  const mesh = new T.Mesh(new T.OctahedronGeometry(0.1, 0), new T.MeshStandardMaterial({ color: '#e8fbff', emissive: '#7fdcff', emissiveIntensity: 3, flatShading: true }));
  mesh.scale.set(full ? 0.95 : 0.7, full ? 0.95 : 0.7, full ? 3.2 : 2.6);
  const halo = new T.Sprite(new T.SpriteMaterial({ map: S.spriteTex, color: GLOW_ICE, blending: T.AdditiveBlending, depthWrite: false, toneMapped: false }));
  halo.scale.setScalar(full ? 1.3 : 0.9);
  const bolt = new T.Group();
  bolt.add(mesh, halo);
  bolt.position.copy(from);
  bolt.lookAt(from.clone().add(dir));
  stage.add(bolt);
  bolts.push({ obj: bolt, mesh, dir, speed, power: full ? 2 : 1, life: 1.4 });
  W.ammo--; W.since = 0; W.regen = 0; W.kick = 1; W.aimHold = 0.9;
  setW('recoil');
  glow.burst(from, full ? 26 : 16, { speed: 3.5, life: 0.28, size: 0.12, color: GLOW_ICE, drag: 3 });
  glow.emit({ x: from.x, y: from.y, z: from.z, life: 0.09, size: full ? 1.4 : 1, color: GLOW_WHITE });
  muzzleLight.intensity = 6;
  S.shake(full ? 0.07 : 0.035);
  sfx.fire(full);
}
function dryFire() {
  W.dry = 0.3; sfx.dry();
  const p = muzzlePos();
  for (let i = 0; i < 6; i++) mist.emit({ x: p.x, y: p.y, z: p.z, vx: rand(-0.3, 0.3), vy: rand(0, 0.5), vz: rand(-0.3, 0.3), life: 0.6, size: 0.12, grow: 1.5, alpha: 0.7, color: MIST, drag: 2 });
}
function growSpikes() {
  gun.updateMatrixWorld(true);
  const verts = [];
  gun.traverse(o => {
    if (!o.isMesh || cores.includes(o) || coils.includes(o)) return;
    const p = o.geometry.attributes.position;
    for (let i = 0; i < p.count; i += 7) verts.push(gun.worldToLocal(v1.fromBufferAttribute(p, i).applyMatrix4(o.matrixWorld).clone()));
  });
  const geo = new T.ConeGeometry(0.012, 0.055, 6);
  geo.translate(0, 0.0275, 0);
  for (let i = 0; i < 14; i++) {
    const at = verts[Math.floor(Math.random() * verts.length)];
    const out = new T.Vector3(at.x, at.y - 0.048, 0).normalize();
    if (out.lengthSq() < 0.5) out.set(0, 1, 0);
    const spike = new T.Mesh(geo, crystalIce);
    spike.position.copy(at);
    spike.quaternion.setFromUnitVectors(new T.Vector3(0, 1, 0), out.add(new T.Vector3(rand(-0.3, 0.3), rand(-0.3, 0.3), rand(-0.3, 0.3))).normalize());
    spike.scale.setScalar(0.001);
    spike.userData.delay = rand(0, 0.3);
    spike.userData.size = rand(0.7, 1.4);
    gun.add(spike);
    spikes.push(spike);
  }
}
function vent() {
  W.vented = true; sfx.vent();
  for (const s of spikes) {
    stage.attach(s);
    S.addShard(s, { v: new T.Vector3(rand(-1.5, 1.5), rand(0.5, 2.5), rand(-1.5, 1.5)), spin: new T.Vector3(rand(-9, 9), rand(-9, 9), rand(-9, 9)), life: rand(0.8, 1.2) });
  }
  spikes = [];
  const p = muzzlePos();
  for (let i = 0; i < 26; i++) mist.emit({ x: p.x + rand(-0.4, 0.1), y: p.y + rand(-0.1, 0.1), z: p.z + rand(-0.2, 0.2), vx: rand(-1, 1), vy: rand(0.4, 1.6), vz: rand(-1, 1), life: rand(0.7, 1.2), size: rand(0.15, 0.3), grow: 2, alpha: 0.75, color: MIST, drag: 1.5 });
}
function updateWeapon(dt) {
  W.t += dt; W.since += dt; W.kick = Math.max(0, W.kick - dt * 5); W.dry = Math.max(0, W.dry - dt); W.aimHold -= dt;
  const s = W.state, mz = muzzlePos();
  if (s === 'equip' && W.t >= CFG.equipTime) { setW('idle'); if (W.buffered && pressing) startCharge(); W.buffered = false; }
  if (s === 'charging') {
    W.charge = clamp(W.charge + dt / CFG.chargeTime);
    if (hum) hum.set(W.charge);
    if (Math.random() < dt * (30 + W.charge * 60)) {
      const off = new T.Vector3(rand(-1, 1), rand(-1, 1), rand(-1, 1)).normalize().multiplyScalar(rand(0.35, 0.6));
      glow.emit({ x: mz.x + off.x, y: mz.y + off.y, z: mz.z + off.z, vx: -off.x / 0.3, vy: -off.y / 0.3, vz: -off.z / 0.3, life: 0.3, size: 0.05, color: GLOW_ICE });
    }
    if (W.charge >= 1 && !W.ready) { W.ready = true; sfx.ready(); glow.burst(mz, 18, { speed: 2.2, life: 0.3, size: 0.07, color: GLOW_WHITE, drag: 4 }); }
    W.aimHold = 0.6;
  }
  if (s === 'recoil' && W.t >= CFG.recoilTime) {
    if (W.ammo <= 0) setW('lock');
    else { setW('idle'); if (W.buffered && pressing) startCharge(); }
    W.buffered = false;
  }
  if (s === 'lock') {
    spikes.forEach(k => { const g = clamp((W.t / CFG.lockTime - k.userData.delay) / 0.15); k.scale.setScalar(Math.max(0.001, outBack(g) * k.userData.size)); });
    if (!W.vented && W.t >= CFG.lockTime * 0.72) vent();
    if (W.t >= CFG.lockTime) { W.ammo = CFG.ammo; setW('idle'); }
  }
  if (W.state === 'idle' && Math.random() < dt * 5) mist.emit({ x: mz.x, y: mz.y, z: mz.z, vx: rand(-0.05, 0.05), vy: rand(0.1, 0.3), vz: rand(-0.05, 0.05), life: rand(0.9, 1.4), size: 0.05, grow: 2.5, alpha: 0.45, color: MIST, drag: 1 });
  if (W.state !== 'lock' && W.ammo < CFG.ammo && W.since > CFG.regenDelay) {
    W.regen += dt;
    if (W.regen >= CFG.regenEvery) {
      const c = cores[W.ammo].getWorldPosition(new T.Vector3());
      W.regen = 0; W.ammo++; sfx.tink();
      glow.burst(c, 10, { speed: 0.8, life: 0.4, size: 0.035, color: GLOW_ICE, drag: 3 });
    }
  }
  /* --- how the model shows it --- */
  const t = W.t, lp = W.state === 'lock' ? t / CFG.lockTime : 0;
  const eq = W.state === 'equip' ? outBack(clamp(t / CFG.equipTime)) : 1;
  kick.scale.setScalar(Math.max(0.001, eq));
  kick.rotation.set(W.kick * 0.32 - W.dry * 0.25, 0, (1 - eq) * -2.4);
  kick.position.set(0, 0, W.kick * 0.07);
  if (W.state === 'charging') kick.position.add(new T.Vector3(rand(-1, 1), rand(-1, 1), 0).multiplyScalar(0.004 * W.charge));
  coilMats.forEach((m, i) => {
    m.emissiveIntensity = W.state === 'charging' ? 0.4 + 5 * clamp(W.charge * 3 - i)
      : W.state === 'recoil' ? 5 * (1 - t / CFG.recoilTime)
      : W.state === 'lock' ? 0.15 : 0.6 + 0.35 * Math.sin(performance.now() / 300 + i);
  });
  crystal.rotation.z += dt * (1.2 + (W.state === 'charging' ? W.charge * 14 : 0));
  crystal.scale.setScalar(1 + (W.state === 'charging' ? W.charge * 0.5 + (W.ready ? Math.sin(performance.now() / 40) * 0.05 : 0) : 0) - (W.state === 'recoil' ? (1 - t / CFG.recoilTime) * 0.3 : 0));
  crystalMat.emissiveIntensity = W.state === 'charging' ? 2.5 + W.charge * 5 : W.state === 'lock' ? 0.3 : 2.2;
  gauge.scale.z = Math.max(0.02, W.state === 'charging' ? W.charge : W.ammo / CFG.ammo);
  gaugeMat.emissiveIntensity = W.state === 'charging' && W.ready ? 6 : 2.5;
  cores.forEach((c, i) => {
    let f;
    if (W.state === 'lock') f = W.vented ? clamp((lp - 0.75) / 0.25 * 5 - i) : 0;
    else {
      f = i < W.ammo ? 1 : i === W.ammo && W.since > CFG.regenDelay ? W.regen / CFG.regenEvery : 0;
      if (W.state === 'recoil' && i === W.ammo) f = Math.max(f, 1 - t / CFG.recoilTime);
    }
    if (W.state === 'equip') f *= clamp((t / CFG.equipTime - 0.45 - i * 0.08) / 0.1);
    c.scale.y = Math.max(0.001, f);
  });
  const iceK = W.state === 'lock' ? (W.vented ? clamp(1 - (lp - 0.72) / 0.2) : clamp(lp / 0.25)) * 0.65 : 0;
  whiteMats.forEach((m, i) => m.color.copy(whiteBase[i]).lerp(ICE, iceK));
  muzzleLight.position.copy(mz);
  muzzleLight.intensity = Math.max(W.state === 'charging' ? W.charge * 3 : 0, muzzleLight.intensity - dt * 30);
}

/* ---------- target state ---------- */
const Tg = { state: 'normal', stacks: 0, decay: 0, frozenT: 0, age: 0, pulse: 0, st: 0, hold: 0, vz: 0, dirZ: 1, flinch: 0, flash: 0, tint: 0, jolt: 0, breath: 0, stumble: 0, moving: true };
let bubble = null;
function makeBubble() {
  const root = dressBubble(S.cloneDeep(models.frost_bubble.scene));
  root.position.set(target.obj.position.x, 0, target.obj.position.z);
  root.rotation.y = rand(0, Math.PI * 2);
  const shell = node(root, 'Shell'), crystals = node(root, 'Crystals'), rime = node(root, 'Rime');
  const edges = new T.LineSegments(new T.EdgesGeometry(shell.geometry, 25), new T.LineBasicMaterial({ color: '#f2fdff', transparent: true, opacity: 0.55 }));
  shell.add(edges);
  const cracks = crackLines();
  root.add(cracks);
  stage.add(root);
  return { root, shell, crystals, rime, edges, cracks, mats: K.matsOf(root) };
}
function removeBubble() { if (bubble) { bubble.root.removeFromParent(); bubble = null; } }
function chillLabel() { return ['', 'Chill I', 'Chill II'][Tg.stacks]; }
function hitTarget(b) {
  const at = b.obj.position.clone();
  if (Tg.state === 'warm' || Tg.state === 'thaw') { fizzle(at); return; }
  if (Tg.state === 'frozen') { shatter(); return; }
  glow.burst(at, 22, { speed: 4, life: 0.4, size: 0.08, color: GLOW_ICE, drag: 3, g: 4 });
  mist.burst(at, 6, { speed: 1, life: 0.6, size: 0.18, grow: 1.5, alpha: 0.6, color: MIST, drag: 2 });
  K.ring(target.obj.position, 1 + b.power * 0.4, '#9fe6ff');
  Tg.flinch = 1; Tg.flash = 0.09;
  Tg.stacks = Math.min(3, Tg.stacks + b.power); Tg.decay = CFG.stackDecay;
  if (Tg.stacks >= 3) freeze(); else sfx.hit(Tg.stacks);
}
function freeze() {
  Tg.state = 'frozen'; Tg.age = 0; Tg.frozenT = CFG.freezeTime; Tg.pulse = 0.45; Tg.stacks = 3; Tg.vz = 0;
  target.mixer.timeScale = 0;
  removeBubble();
  bubble = makeBubble();
  S.hitstop(CFG.hitstopFreeze); S.shake(0.12); S.flash(0.35);
  const c = target.obj.position.clone().add(new T.Vector3(0, 1.6, 0));
  glow.burst(c, 40, { speed: 6, life: 0.6, size: 0.1, color: GLOW_ICE, drag: 2.5, g: 3 });
  mist.burst(new T.Vector3(c.x, 0.3, c.z), 14, { speed: 2.5, life: 0.9, size: 0.4, grow: 1.5, alpha: 0.6, color: MIST, drag: 2.5 });
  K.ring(target.obj.position, 2.6, '#c8f3ff');
  sfx.freeze();
}
function shatter() {
  const pos = target.obj.position.clone();
  if (bubble) {
    bubble.shell.traverse(o => { if (o.isMesh) K.shatter(o, 34, 9); });
    bubble.crystals.traverse(o => { if (o.isMesh) K.shatter(o, 14, 6); });
    stage.attach(bubble.rime);
    K.fade(bubble.rime, 0.9);
    removeBubble();
  }
  Tg.state = 'warm'; Tg.st = 0; Tg.stacks = 0; Tg.stumble = 1.2;
  target.mixer.timeScale = 1;
  target.play('Stumble', 0.1, true);
  S.hitstop(CFG.hitstopShatter); S.shake(0.22); S.flash(0.55);
  const c = pos.clone().add(new T.Vector3(0, 1.6, 0));
  glow.burst(c, 70, { speed: 9, life: 0.7, size: 0.12, color: GLOW_WHITE, drag: 2.2, g: 5 });
  mist.burst(c, 18, { speed: 3, life: 1, size: 0.5, grow: 1.6, alpha: 0.55, color: MIST, drag: 2.5 });
  K.ring(pos, 4, '#e9fbff');
  K.ring(pos, 2.4, '#7fd6ff');
  sfx.shatter();
}
function thaw() { Tg.state = 'thaw'; Tg.st = 0; Tg.stacks = 0; sfx.thaw(); }
function fizzle(at) {
  for (let i = 0; i < 14; i++) mist.emit({ x: at.x, y: at.y, z: at.z, vx: rand(-1, 1), vy: rand(0.5, 2), vz: rand(-1, 1), life: rand(0.6, 1), size: rand(0.15, 0.3), grow: 2, alpha: 0.7, color: MIST, drag: 2 });
  glow.burst(at, 12, { speed: 3, life: 0.35, size: 0.06, color: GLOW_WARM, drag: 3, g: 4 });
  sfx.fizzle();
}
function updateTarget(dt) {
  const st = Tg.state, p = target.obj.position;
  Tg.flinch = Math.max(0, Tg.flinch - dt * 5); Tg.flash -= dt; Tg.hold -= dt; Tg.stumble -= dt;
  if (st === 'normal' || st === 'warm') {
    const slow = st === 'warm' ? 1 : CFG.slow[Tg.stacks];
    const walking = Tg.moving && Tg.hold <= 0 && Tg.stumble <= 0;
    if (walking) {
      if (Math.abs(p.z) > CFG.lane) Tg.dirZ = -Math.sign(p.z);
      else if (Math.random() < dt * 0.4) Tg.dirZ *= -1;
      Tg.vz = Tg.dirZ * CFG.strafeSpeed * slow;
      p.z += Tg.vz * dt;
      target.play(Tg.vz > 0 ? 'StrafeLeft' : 'StrafeRight', 0.25);
    } else {
      Tg.vz = 0;
      if (Tg.stumble <= 0) target.play('Idle', 0.3);
    }
    target.mixer.timeScale = slow;
  }
  if (st === 'normal' && Tg.stacks > 0) {
    Tg.decay -= dt;
    if (Tg.decay <= 0) {
      Tg.stacks--; Tg.decay = CFG.stackDecay;
      for (let i = 0; i < 10; i++) mist.emit({ x: p.x + rand(-0.6, 0.6), y: rand(0.4, 2.4), z: p.z + rand(-0.6, 0.6), vy: -2, g: 6, life: 0.6, size: 0.05, alpha: 0.9, color: DRIP });
    }
    if (Math.random() < dt * Tg.stacks * 14) glow.emit({ x: p.x + rand(-0.6, 0.6), y: rand(0.05, 0.8), z: p.z + rand(-0.6, 0.6), vy: rand(0.1, 0.4), life: rand(0.5, 0.9), size: 0.04, color: GLOW_ICE });
    if (Tg.stacks === 2 && (Tg.breath -= dt) <= 0) {
      Tg.breath = 0.8;
      const h = targetHead.getWorldPosition(new T.Vector3());
      mist.emit({ x: h.x - 0.35, y: h.y, z: h.z, vx: -0.4, vy: 0.1, life: 0.9, size: 0.12, grow: 2.2, alpha: 0.6, color: MIST, drag: 1.5 });
    }
  }
  if (st === 'frozen') {
    Tg.age += dt; Tg.frozenT -= dt; Tg.pulse -= dt;
    if (Tg.pulse <= 0 && Tg.age > 0.4) {
      Tg.pulse = rand(...CFG.struggleEvery); Tg.frozenT -= CFG.struggleCut; Tg.jolt = 1; sfx.crack();
      const at = p.clone().add(new T.Vector3(rand(-0.8, 0.8), rand(0.6, 2.8), rand(-0.8, 0.8)));
      glow.burst(at, 8, { speed: 2.5, life: 0.4, size: 0.05, color: GLOW_ICE, g: 6 });
    }
    if (Tg.frozenT <= 0) thaw();
  }
  if (st === 'thaw') {
    Tg.st += dt;
    if (Math.random() < dt * 40) mist.emit({ x: p.x + rand(-1.1, 1.1), y: rand(0.5, 3), z: p.z + rand(-1.1, 1.1), vy: -1, g: 8, life: 0.7, size: 0.05, alpha: 0.9, color: DRIP });
    if (Tg.st >= CFG.thawTime) { removeBubble(); Tg.state = 'warm'; Tg.st = 0; target.mixer.timeScale = 1; }
  }
  if (st === 'warm') {
    Tg.st += dt;
    if (Math.random() < dt * 22) glow.emit({ x: p.x + rand(-0.6, 0.6), y: rand(0.2, 2.6), z: p.z + rand(-0.6, 0.6), vx: rand(-0.1, 0.1), vy: rand(0.5, 1.2), life: rand(0.5, 0.9), size: 0.05, color: GLOW_WARM });
    if (Tg.st >= CFG.warmTime) Tg.state = 'normal';
  }
  /* --- how the body shows it --- */
  const want = Tg.state === 'frozen' ? 0.55 : Tg.state === 'thaw' ? 0.4 * (1 - Tg.st / CFG.thawTime) : [0, 0.2, 0.4, 0.55][Tg.stacks];
  Tg.tint += (want - Tg.tint) * Math.min(1, dt * 10);
  const warmPulse = Tg.state === 'warm' ? 0.35 + 0.25 * Math.sin(performance.now() / 90) : 0;
  if (Tg.flash > 0) targetTint.apply(ICE, Tg.tint, FLASH, 0.9);
  else if (warmPulse) targetTint.apply(ICE, Tg.tint, WARM, warmPulse);
  else targetTint.apply(ICE, Tg.tint, ICE_DEEP.clone().multiplyScalar(Tg.tint), 1);
  const rimeK = Tg.state === 'normal' ? [0, 0.38, 0.62][Tg.stacks] : 0;
  chillRime.position.set(p.x, 0, p.z);
  chillRime.scale.setScalar(Math.max(0.001, chillRime.scale.x + (rimeK - chillRime.scale.x) * Math.min(1, dt * 8)));
  if (bubble) {
    const b = bubble;
    b.root.position.set(p.x, 0, p.z);
    if (Tg.state === 'frozen') {
      Tg.jolt = Math.max(0, Tg.jolt - dt * 6);
      b.shell.scale.setScalar(Math.max(0.001, outBack(clamp(Tg.age / 0.22))));
      b.crystals.scale.setScalar(Math.max(0.001, outBack(clamp((Tg.age - 0.08) / 0.3))));
      b.rime.scale.setScalar(Math.max(0.001, clamp(Tg.age / 0.3)));
      b.root.rotation.z = Math.sin(performance.now() / 25) * 0.03 * Tg.jolt;
      const crack = clamp(1 - Tg.frozenT / CFG.freezeTime);
      b.cracks.geometry.setDrawRange(0, Math.floor(crack * b.cracks.userData.total / 2) * 2);
    } else if (Tg.state === 'thaw') {
      const k = Tg.st / CFG.thawTime;
      b.mats.forEach(m => { m.opacity = Math.max(0, (m.userData.o0 ??= m.opacity) * (1 - k)); m.transparent = true; });
      b.edges.material.opacity = 0.55 * (1 - k);
      b.cracks.material.opacity = 1 - k;
      b.shell.scale.set(1, 1 - k * 0.12, 1);
      b.crystals.position.y = -k * 0.5;
    }
  }
}
function updateBodies(dt, rawDt) {
  shooter.mixer.update(dt);
  target.mixer.update(dt);
  /* procedural layers on top of the clips: flinch, struggle, shiver */
  if (targetSpine) targetSpine.rotation.x -= Tg.flinch * 0.35;
  if (Tg.state === 'frozen' && targetSpine) targetSpine.rotation.z += Math.sin(performance.now() / 25) * 0.06 * Tg.jolt;
  target.obj.position.x = TARGET_X + (Tg.state === 'normal' && Tg.stacks === 2 ? rand(-0.015, 0.015) : 0);
  /* the shooter turns to the target and raises the lance while using it */
  const aiming = W.aimHold > 0 || W.state === 'charging';
  /* the aim clip points to the side, so the shooter stands side-on to bring the arm onto the target */
  K.face(shooter, target.obj.position, aiming ? CFG.aimTurn : 0, rawDt);
  shooter.play(aiming ? 'Aim' : 'Idle', 0.15);
}
function updateBolts(dt) {
  bolts = bolts.filter(b => {
    b.life -= dt;
    b.obj.position.addScaledVector(b.dir, b.speed * dt);
    b.mesh.rotation.z += dt * 20;
    const p = b.obj.position;
    if (Math.random() < dt * 90) glow.emit({ x: p.x + rand(-0.05, 0.05), y: p.y + rand(-0.05, 0.05), z: p.z + rand(-0.05, 0.05), vx: rand(-0.3, 0.3), vy: rand(-0.3, 0.3), vz: rand(-0.3, 0.3), life: rand(0.2, 0.45), size: rand(0.03, 0.07), color: GLOW_ICE });
    const tp = target.obj.position;
    const hit = Math.hypot(p.x - tp.x, p.z - tp.z) < (Tg.state === 'frozen' ? 1.25 : 0.7) && p.y > 0.2 && p.y < 3.2;
    if (hit) hitTarget(b);
    if (hit || b.life <= 0 || p.y < 0) { b.obj.removeFromParent(); return false; }
    return true;
  });
  const lead = bolts[0];
  boltLight.intensity = lead ? 4 : 0;
  if (lead) boltLight.position.copy(lead.obj.position);
}
/* ---------- scripted demos ---------- */
const script = K.timeline(), run = script.run;
function readyWeapon() { if (W.state !== 'idle') { stopHum(); setW('idle'); clearSpikes(); } W.buffered = false; W.ammo = Math.max(W.ammo, 3); }
function clearSpikes() { spikes.forEach(s => s.removeFromParent()); spikes = []; }
function readyTarget(stacks) {
  removeBubble();
  Tg.state = 'normal'; Tg.stacks = stacks; Tg.decay = CFG.stackDecay; Tg.hold = 2.6; Tg.stumble = 0;
  target.mixer.timeScale = 1;
}
function shoot(power) { readyWeapon(); W.aimHold = 0.8; W.state = 'charging'; W.charge = power > 1 ? 1 : 0; fire(); }
const demos = {
  equip() { stopHum(); clearSpikes(); setW('equip'); sfx.equip(); },
  charge() { readyWeapon(); readyTarget(0); run([[0.02, startCharge], [CFG.chargeTime + 0.45, release]]); },
  tap() { readyWeapon(); readyTarget(0); run([[0.02, startCharge], [0.08, release]]); },
  recharge() { readyWeapon(); setW('idle'); W.ammo = 2; W.since = CFG.regenDelay; W.regen = 0; },
  lock() { readyWeapon(); readyTarget(0); W.ammo = 1; run([[0.05, () => { W.ammo = 1; W.state = 'charging'; W.charge = 0; fire(); }]]); },
  dry() { stopHum(); clearSpikes(); W.ammo = 0; setW('lock'); run([[0.4, dryFire], [0.8, dryFire]]); },
  chill1() { readyTarget(0); run([[0.05, () => shoot(1)]]); },
  chill2() { readyTarget(1); run([[0.05, () => shoot(1)]]); },
  freeze() { readyTarget(2); run([[0.05, () => shoot(1)]]); },
  thaw() { readyTarget(0); freeze(); Tg.frozenT = 0.9; },
  shatter() { readyTarget(2); W.ammo = Math.max(W.ammo, 3); run([[0.05, () => shoot(1)], [1.0, () => shoot(2)]]); },
  immune() { readyTarget(0); Tg.state = 'warm'; Tg.st = 0; run([[0.3, () => shoot(1)]]); },
  decay() { readyTarget(2); Tg.decay = 0.6; Tg.hold = 2; },
  sequence() {
    readyTarget(0); W.ammo = CFG.ammo; stopHum(); clearSpikes(); setW('equip'); sfx.equip();
    run([[1.0, () => shoot(1)], [1.9, () => shoot(1)], [2.8, () => shoot(1)], [4.2, () => shoot(2)], [5.6, () => shoot(1)]]);
    Tg.hold = 6;
  }
};
const live = {
  w: s => () => W.state === s,
  t: s => () => (s === 'chill1' ? Tg.state === 'normal' && Tg.stacks === 1 : s === 'chill2' ? Tg.state === 'normal' && Tg.stacks === 2 : Tg.state === s)
};

frame(new T.Vector3(0, 1.5, 0), 3.5, new T.Vector3(0.12, 0.2, 1));
demos.sequence();

return {
  hint: 'Drag to orbit, scroll to zoom. Hold Space or the charge button to fire.',
  groups: [
    { title: 'Use it', buttons: [
      { label: 'Hold to charge', sub: 'release to fire', press() { pressing = true; startCharge(); }, release() { pressing = false; release(); } },
      { label: 'Play the full sequence', sub: 'equip, freeze, shatter', run: demos.sequence },
      { label: 'Target moves', toggle: true, on: true, run: on => { Tg.moving = on; } }
    ] },
    { title: 'Weapon states', buttons: [
      { label: 'Equip', sub: 'swings in, vials fill', run: demos.equip, live: live.w('equip') },
      { label: 'Charge + fire', sub: 'coils light 1-2-3', run: demos.charge, live: live.w('charging') },
      { label: 'Tap fire', sub: 'quick bolt', run: demos.tap, live: live.w('recoil') },
      { label: 'Recharge', sub: 'a vial refills', run: demos.recharge },
      { label: 'Frost-lock', sub: 'empty: ices over, vents', run: demos.lock, live: live.w('lock') },
      { label: 'Dry fire', sub: 'trigger while locked', run: demos.dry }
    ] },
    { title: 'Target states', buttons: [
      { label: 'Chill I', sub: 'tinted, slowed', run: demos.chill1, live: live.t('chill1') },
      { label: 'Chill II', sub: 'shivering, breath fogs', run: demos.chill2, live: live.t('chill2') },
      { label: 'Freeze + struggle', sub: 'bubble slams shut, cracks', run: demos.freeze, live: live.t('frozen') },
      { label: 'Thaw', sub: 'bubble melts away', run: demos.thaw, live: live.t('thaw') },
      { label: 'Shatter', sub: 'hit the bubble', run: demos.shatter },
      { label: 'Thaw-warm', sub: 'immune, bolts fizzle', run: demos.immune, live: live.t('warm') },
      { label: 'Stack melt', sub: 'chill wears off', run: demos.decay }
    ] }
  ].map(g => ({ title: g.title, buttons: g.buttons.map(b => Object.assign({}, b, { run: b.run || (() => {}) })) })),
  press() { pressing = true; startCharge(); },
  release() { pressing = false; release(); },
  update(dt, realDt) {
    script.update(dt);
    updateWeapon(dt);
    updateTarget(dt);
    updateBodies(dt, realDt);
    updateBolts(dt);
    const head = targetHead.getWorldPosition(new T.Vector3()).add(new T.Vector3(0, 0.75, 0));
    /* while the bubble stands the label floats over its crown, not inside the ice */
    if (bubble) head.y = Math.max(head.y, new T.Box3().setFromObject(bubble.root).max.y + 0.3);
    const label = Tg.state === 'frozen' ? 'Frozen' : Tg.state === 'thaw' ? 'Thawing' : Tg.state === 'warm' ? 'Thaw-warm' : chillLabel();
    S.tag(label ? head : null, { label, pips: Tg.state === 'frozen' ? 3 : Tg.stacks });
  },
  hud() {
    const ws = { equip: 'Equipping', idle: 'Ready', charging: W.ready ? 'Full charge' : 'Charging ' + Math.round(W.charge * 100) + '%', recoil: 'Fired', lock: W.vented ? 'Venting' : 'Frost-locked' }[W.state];
    return ['Frost Lance <b>' + S.esc(ws) + '</b>', 'Vials <b>' + W.ammo + '/' + CFG.ammo + '</b>'];
  },
  dispose() { stopHum(); }
};
}, { frost_bubble: dressBubble });
})();

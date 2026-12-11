/* Conductor's Bracer "In action" scene: rune bands on the astronaut's forearm outline the arena's
   geysers. The one the wearer looks at, if it is in range, can be woken: a rune circle opens at the
   palm, the vent rumbles for a moment (long enough to step off it), then erupts and throws whoever
   stands on it into the air. */
(function () {
'use strict';
const T = THREE;

/* The hazard outline: the geyser drawn again with its back faces pushed out along smoothed normals
   (flat-shaded faces would split apart), in flat violet. Width is in metres, so it reads the same on a
   flat mound as on a tall rock. */
const OUTLINE = { idle: 0.75, focus: 1, cooling: 0.3 };
const OUTLINE_VS = 'attribute vec3 smoothNormal; uniform float width;\n' +
  'void main() { gl_Position = projectionMatrix * modelViewMatrix * vec4(position + smoothNormal * width, 1.0); }';
const OUTLINE_FS = 'uniform vec3 color; uniform float opacity;\nvoid main() { gl_FragColor = vec4(color, opacity); }';
function smoothNormals(geo) {
  const pos = geo.attributes.position, nor = geo.attributes.normal, sums = new Map();
  const key = i => pos.getX(i).toFixed(4) + ',' + pos.getY(i).toFixed(4) + ',' + pos.getZ(i).toFixed(4);
  for (let i = 0; i < pos.count; i++) {
    const k = key(i);
    if (!sums.has(k)) sums.set(k, new T.Vector3());
    sums.get(k).add(new T.Vector3().fromBufferAttribute(nor, i));
  }
  const out = new Float32Array(pos.count * 3);
  for (let i = 0; i < pos.count; i++) sums.get(key(i)).clone().normalize().toArray(out, i * 3);
  geo.setAttribute('smoothNormal', new T.BufferAttribute(out, 3));
}
function outlineOf(root, color, width) {
  const hull = root.clone(true);
  const mat = new T.ShaderMaterial({ uniforms: { color: { value: color.clone() }, opacity: { value: OUTLINE.idle }, width: { value: width } },
    vertexShader: OUTLINE_VS, fragmentShader: OUTLINE_FS, side: T.BackSide, transparent: true, depthWrite: false });
  hull.traverse(o => {
    if (!o.isMesh) return;
    o.geometry = o.geometry.clone();
    smoothNormals(o.geometry);
    o.material = mat;
    o.castShadow = o.receiveShadow = false;
  });
  hull.userData.mat = mat;
  return hull;
}

Showcase.register('conductor-bracer', function (ctx) {
const { S, stage, concept, models, frame } = ctx;
const { clamp, rand, outBack } = S;
const K = S.kit;

const CFG = {
  range: 9, lookCone: 0.2, turnRate: 3, scanHold: 1.6, equipTime: 0.8,
  telegraph: 0.7, eruptTime: 1.6, columnHeight: 6.5, cooldown: 4, castHold: 0.5,
  outlineWidth: 0.08, outlineFocus: 0.14, launch: 11, gravity: 14, landTime: 1.2, hazardDamage: 25,
  stepOff: 2.2, stepSpeed: 2.4, bracerAlong: -0.3, aimTurn: Math.PI / 2, circleSize: 0.9
};
const WIELDER_AT = new T.Vector3(-4, 0, 0.5);
const VENTS = [new T.Vector3(0, 0, -1.8), new T.Vector3(3.2, 0, 2.2), new T.Vector3(9.2, 0, -0.8)];
const VIOLET = new T.Color('#8a4dff'), RUNE = new T.Color('#9b5cff'), GLOW_V = new T.Color(1.4, 0.6, 3), STEAM = new T.Color(0.96, 0.97, 1), SPRAY = new T.Color('#cfeaff');
const MUTED = new T.Color('#7b6f8f');
const { glow, mist } = S.fx;

/* ---------- bodies ---------- */
const wielder = S.makePlayer();
wielder.obj.position.copy(WIELDER_AT);
wielder.obj.rotation.y = Math.PI / 2;
const victim = S.makePlayer();
stage.add(wielder.obj, victim.obj);
victim.play('Idle', 0);

/* ---------- the bracer on the right forearm, runes on the back of the arm ---------- */
const bracer = S.cloneDeep(models.conductor_bracer.scene);
const glowMat = K.matsOf(K.node(bracer, 'Glow'))[0];
const { kick } = K.hold(wielder, bracer, { size: concept.holdSize, forward: 'forearm', up: '-palm', along: CFG.bracerAlong });
const hand = wielder.bone('mixamorigRightHand');

/* ---------- geysers, each with its outline, ground ring and state ---------- */
const ringGeo = new T.RingGeometry(1.95, 2.05, 64);
const geysers = VENTS.map(at => {
  const root = S.cloneDeep(models.geyser_vent.scene);
  root.position.copy(at);
  root.rotation.y = rand(0, Math.PI * 2);
  const hull = outlineOf(root, VIOLET, CFG.outlineWidth);
  const ring = new T.Mesh(ringGeo, new T.MeshBasicMaterial({ color: VIOLET, transparent: true, opacity: OUTLINE.idle, depthWrite: false, toneMapped: false }));
  ring.rotation.x = -Math.PI / 2;
  ring.position.set(at.x, 0.04, at.z);
  stage.add(root, hull, ring);
  const throat = K.matsOf(K.node(root, 'Throat'))[0];
  const vent = K.node(root, 'Marker_Vent').getWorldPosition(new T.Vector3());
  return { at, root, hull, ring, throat, vent, state: 'idle', t: 0, cool: 0, column: null };
});
const distTo = g => Math.hypot(g.at.x - wielder.obj.position.x, g.at.z - wielder.obj.position.z);
const bearing = at => Math.atan2(at.x - wielder.obj.position.x, at.z - wielder.obj.position.z);

/* ---------- the rune circle at the palm, drawn once on a canvas ---------- */
function runeTexture() {
  const c = document.createElement('canvas');
  c.width = c.height = 256;
  const g = c.getContext('2d');
  g.strokeStyle = '#fff';
  g.translate(128, 128);
  [118, 100, 60].forEach((r, i) => { g.lineWidth = i === 1 ? 2 : 4; g.beginPath(); g.arc(0, 0, r, 0, Math.PI * 2); g.stroke(); });
  for (let i = 0; i < 24; i++) {
    g.save(); g.rotate(i / 24 * Math.PI * 2);
    g.lineWidth = 3; g.beginPath(); g.moveTo(0, -100); g.lineTo(0, i % 2 ? -108 : -116); g.stroke();
    if (i % 3 === 0) { g.lineWidth = 2; g.beginPath(); g.moveTo(-6, -86); g.lineTo(0, -74); g.lineTo(6, -86); g.stroke(); }
    g.restore();
  }
  g.lineWidth = 3;
  for (let k = 0; k < 2; k++) {
    g.beginPath();
    for (let i = 0; i <= 3; i++) { const a = (i / 3 + k / 6) * Math.PI * 2 - Math.PI / 2; g[i ? 'lineTo' : 'moveTo'](Math.cos(a) * 60, Math.sin(a) * 60); }
    g.stroke();
  }
  return new T.CanvasTexture(c);
}
const circle = new T.Mesh(new T.PlaneGeometry(1, 1), new T.MeshBasicMaterial({ map: runeTexture(), color: RUNE, transparent: true, depthWrite: false, side: T.DoubleSide, toneMapped: false }));
circle.visible = false;
stage.add(circle);
/* the tether from palm to vent while it rumbles */
const tether = new T.Mesh(new T.CylinderGeometry(0.02, 0.02, 1, 6, 1, true), new T.MeshBasicMaterial({ color: RUNE, transparent: true, opacity: 0.85, depthWrite: false, toneMapped: false }));
tether.visible = false;
stage.add(tether);
/* the eruption column: a tapering water sleeve whose streaks run upward */
function streaks() {
  const c = document.createElement('canvas');
  c.width = 64; c.height = 128;
  const g = c.getContext('2d');
  g.fillStyle = 'rgba(255,255,255,0.55)';
  g.fillRect(0, 0, 64, 128);
  for (let i = 0; i < 40; i++) { g.fillStyle = 'rgba(255,255,255,' + rand(0.3, 1) + ')'; g.fillRect(rand(0, 64), rand(0, 128), rand(1, 3), rand(10, 40)); }
  const t = new T.CanvasTexture(c);
  t.wrapS = t.wrapT = T.RepeatWrapping;
  return t;
}
const streakTex = streaks();
const columnGeo = new T.CylinderGeometry(0.42, 0.75, 1, 16, 1, true).translate(0, 0.5, 0);
const ventLight = new T.PointLight('#b58cff', 0, 6, 2);
const palmLight = new T.PointLight('#b58cff', 0, 4, 2);
stage.add(ventLight, palmLight);

/* ---------- wielder ---------- */
const P = { state: 'equip', t: 0, yaw: Math.PI / 2, look: 0, scanAt: 0, scanning: true, cast: null };
const sfx = {
  equip() { for (let i = 0; i < 5; i++) S.tone(500 + i * 160, 500 + i * 160, 0.08, 'sine', 0.04, i * 0.09); },
  focus() { S.tone(1700, 1700, 0.05, 'sine', 0.03); },
  cast() { S.tone(300, 1200, 0.35, 'triangle', 0.08); S.noise(0.3, 2500, 1, 0.06); },
  rumble() { S.noise(0.7, 120, 0.7, 0.35, 'lowpass'); S.tone(55, 40, 0.7, 'sine', 0.2); },
  erupt() { S.noise(1.4, 900, 0.3, 0.32); S.noise(0.4, 200, 0.6, 0.3, 'lowpass'); },
  denied() { S.tone(260, 200, 0.08, 'square', 0.06); S.tone(200, 160, 0.08, 'square', 0.05, 0.09); },
  land() { S.noise(0.3, 300, 0.6, 0.3, 'lowpass'); S.tone(110, 50, 0.2, 'sine', 0.22); }
};
function setP(s) { P.state = s; P.t = 0; }
/* the geyser the wearer is looking at: nearest to the line of sight, inside the look cone */
function focused() {
  let best = null, bestA = CFG.lookCone;
  geysers.forEach(g => {
    const off = bearing(g.at) - P.yaw;
    const a = Math.abs(Math.atan2(Math.sin(off), Math.cos(off)));
    if (a < bestA) { bestA = a; best = g; }
  });
  return best;
}
let lastFocus = null, flicker = 0;
function press() {
  const g = focused();
  if (!g || P.state !== 'idle') return;
  if (distTo(g) > CFG.range) { S.floatText(g.vent.clone().add(new T.Vector3(0, 1.4, 0)), 'Out of range', '#d9c8ff'); sfx.denied(); flicker = 1; return; }
  if (g.state !== 'idle') { S.floatText(g.vent.clone().add(new T.Vector3(0, 1.4, 0)), 'Recharging', '#d9c8ff'); sfx.denied(); return; }
  setP('cast'); P.cast = g;
  g.state = 'telegraph'; g.t = 0;
  circle.visible = true; tether.visible = true;
  sfx.cast(); sfx.rumble();
}
function updateWielder(dt) {
  P.t += dt; flicker = Math.max(0, flicker - dt * 3);
  if (P.state === 'equip' && P.t >= CFG.equipTime) setP('idle');
  if (P.state === 'cast' && P.cast.state !== 'telegraph' && P.t >= CFG.telegraph + CFG.castHold) { setP('idle'); P.cast = null; circle.visible = false; }
  /* where the wearer looks: the cast target, or a slow scan across the vents */
  if (P.scanning && P.state === 'idle' && (P.scanAt -= dt) <= 0) { P.look = (P.look + 1) % geysers.length; P.scanAt = CFG.scanHold; }
  const lookAt = P.cast ? P.cast.at : geysers[P.look].at;
  let d = bearing(lookAt) - P.yaw;
  d = Math.atan2(Math.sin(d), Math.cos(d));
  P.yaw += clamp(d, -CFG.turnRate * dt, CFG.turnRate * dt);
  const casting = P.state === 'cast';
  wielder.obj.rotation.y = P.yaw + (casting ? CFG.aimTurn : 0);
  wielder.play(casting ? 'Aim' : 'Idle', 0.2);
  const g = focused();
  if (g !== lastFocus && g) sfx.focus();
  lastFocus = g;
  /* --- the bracer and the rune circle --- */
  const eq = P.state === 'equip' ? clamp(P.t / CFG.equipTime) : 1;
  kick.scale.setScalar(Math.max(0.001, outBack(eq)));
  const pulse = 0.5 + 0.5 * Math.sin(performance.now() / 300);
  glowMat.emissiveIntensity = (P.state === 'equip' ? 6 * eq : casting ? 5 + 2 * Math.sin(P.t * 30) : 1.4 + pulse * (g ? 1.6 : 0.4)) * (flicker > 0 && Math.sin(P.t * 60) > 0 ? 0.2 : 1);
  const palm = hand.getWorldPosition(new T.Vector3());
  palmLight.position.copy(palm);
  palmLight.intensity = casting ? 2.5 : 0;
  if (circle.visible && P.cast) {
    const dir = P.cast.vent.clone().sub(palm).normalize();
    circle.position.copy(palm).addScaledVector(dir, 0.3);
    circle.lookAt(P.cast.vent);
    circle.rotateZ(P.t * 2.5);
    const open = P.cast.state === 'telegraph' ? outBack(clamp(P.t / 0.25)) : clamp(1 - (P.t - CFG.telegraph) / CFG.castHold);
    circle.scale.setScalar(Math.max(0.001, open * CFG.circleSize));
    if (tether.visible) {
      const len = palm.distanceTo(P.cast.vent);
      tether.position.copy(palm).lerp(P.cast.vent, 0.5);
      tether.quaternion.setFromUnitVectors(new T.Vector3(0, 1, 0), dir);
      tether.scale.set(1 + rand(-0.4, 0.4), len, 1 + rand(-0.4, 0.4));
    }
  }
}

/* ---------- geysers ---------- */
function erupt(g) {
  g.state = 'erupt'; g.t = 0;
  tether.visible = false;
  const col = new T.Group();
  [[1, 0.75, '#8fcaf0'], [0.55, 0.95, '#e8f6ff']].forEach(([w, o, c]) => {
    const m = new T.Mesh(columnGeo, new T.MeshBasicMaterial({ color: c, map: streakTex, transparent: true, opacity: o, depthWrite: false }));
    m.scale.set(w, 1, w);
    col.add(m);
  });
  col.position.copy(g.vent);
  col.scale.set(1, 0.001, 1);
  stage.add(col);
  g.column = col;
  S.shake(0.14);
  K.ring(g.at, 3.2, '#ffffff', 0.6);
  mist.burst(g.vent, 20, { speed: 3, life: 1.2, size: 0.5, grow: 1.6, alpha: 0.6, color: STEAM, drag: 2, lift: 2 });
  sfx.erupt();
  if (Math.hypot(victim.obj.position.x - g.at.x, victim.obj.position.z - g.at.z) < 1.3 && V.state === 'stand') launch();
}
function updateGeysers(dt) {
  let lit = 0;
  const f = focused();
  geysers.forEach(g => {
    g.t += dt;
    if (g.state === 'telegraph') {
      const k = g.t / CFG.telegraph;
      S.shake(0.02 * k);
      if (Math.random() < dt * 30) mist.emit({ x: g.vent.x + rand(-0.4, 0.4), y: g.vent.y, z: g.vent.z + rand(-0.4, 0.4), vy: rand(0.6, 1.6), life: 0.9, size: 0.25, grow: 1.8, alpha: 0.5, color: STEAM, drag: 1 });
      if (Math.random() < dt * 20) glow.emit({ x: g.vent.x + rand(-1.4, 1.4), y: 0.08, z: g.vent.z + rand(-1.4, 1.4), vy: rand(0.2, 0.6), life: 0.5, size: 0.06, color: GLOW_V });
      g.throat.emissive.copy(GLOW_V);
      g.throat.emissiveIntensity = k * 1.5;
      lit = Math.max(lit, k);
      ventLight.position.copy(g.vent).y += 0.4;
      if (g.t >= CFG.telegraph) erupt(g);
    } else if (g.state === 'erupt') {
      const k = g.t / CFG.eruptTime;
      const rise = clamp(g.t / 0.2), fall = clamp((k - 0.75) / 0.25);
      g.column.scale.set(1 + Math.sin(g.t * 40) * 0.05, Math.max(0.001, CFG.columnHeight * rise * (1 - fall * 0.9)), 1 + Math.sin(g.t * 40) * 0.05);
      streakTex.offset.y -= dt * 3;
      if (Math.random() < dt * 70) {
        const top = g.vent.y + g.column.scale.y;
        mist.emit({ x: g.vent.x + rand(-0.4, 0.4), y: top * rand(0.6, 1), z: g.vent.z + rand(-0.4, 0.4), vx: rand(-1.4, 1.4), vy: rand(0, 2), vz: rand(-1.4, 1.4), life: rand(0.8, 1.4), size: rand(0.35, 0.7), grow: 1.6, alpha: 0.55, color: STEAM, drag: 1.2 });
        mist.emit({ x: g.vent.x, y: top, z: g.vent.z, vx: rand(-3, 3), vy: rand(1, 4), vz: rand(-3, 3), g: 12, life: 1.2, size: 0.06, alpha: 0.9, color: SPRAY });
      }
      g.throat.emissiveIntensity = 1.5 * (1 - k);
      if (k >= 1) { g.column.removeFromParent(); g.column = null; g.state = 'cool'; g.t = 0; }
    } else if (g.state === 'cool') {
      g.throat.emissiveIntensity = 0;
      if (g.t >= CFG.cooldown) { g.state = 'idle'; g.t = 0; K.ring(g.at, 2.2, '#a46bff', 0.5); }
    } else if (Math.random() < dt * 2) mist.emit({ x: g.vent.x + rand(-0.2, 0.2), y: g.vent.y, z: g.vent.z + rand(-0.2, 0.2), vy: rand(0.3, 0.7), life: 1.4, size: 0.18, grow: 2, alpha: 0.35, color: STEAM, drag: 0.6 });
    /* --- how the outline reads it: dim while recharging, bright and swelling when looked at in range --- */
    const isFocus = g === f && P.state !== 'equip';
    const inRange = distTo(g) <= CFG.range;
    const op = g.state === 'cool' ? OUTLINE.cooling : isFocus ? OUTLINE.focus * (inRange ? 0.75 + 0.25 * Math.sin(performance.now() / 120) : 0.45) : OUTLINE.idle;
    const u = g.hull.userData.mat.uniforms;
    u.opacity.value = op;
    u.color.value.copy(g.state === 'cool' || (isFocus && !inRange) ? MUTED : VIOLET);
    u.width.value = isFocus && inRange ? CFG.outlineFocus : CFG.outlineWidth;
    g.ring.material.opacity = op * 0.8;
    g.ring.material.color.copy(u.color.value);
  });
  ventLight.intensity = lit * 3;
}

/* ---------- the one standing on the middle vent ---------- */
const V = { state: 'stand', t: 0, vy: 0, stepping: false };
function placeVictim() {
  V.state = 'stand'; V.vy = 0; V.stepping = false;
  victim.obj.position.set(geysers[1].at.x, 0, geysers[1].at.z);
  victim.obj.rotation.y = -Math.PI / 2;
  victim.rest();
  victim.play('Idle', 0);
}
function launch() {
  V.state = 'air'; V.t = 0; V.vy = CFG.launch;
  victim.play('Jump', 0.05, true);
  S.floatText(victim.obj.position.clone().add(new T.Vector3(0, 3.2, 0)), '-' + CFG.hazardDamage, '#ffd27a');
}
function updateVictim(dt) {
  V.t += dt;
  const p = victim.obj.position;
  if (V.stepping && V.state === 'stand') {
    const to = geysers[1].at.clone().add(new T.Vector3(0, 0, CFG.stepOff));
    const d = to.clone().sub(p).setY(0);
    if (d.length() > 0.05) { p.addScaledVector(d.normalize(), Math.min(d.length(), CFG.stepSpeed * dt)); victim.play('StrafeLeft', 0.15); }
    else { V.stepping = false; victim.play('Idle', 0.3); }
  }
  if (V.state === 'air') {
    V.vy -= CFG.gravity * dt;
    p.y += V.vy * dt;
    if (V.t > 0.3) victim.play('Float', 0.3);
    victim.obj.rotation.y += dt * 2;
    if (p.y <= 0 && V.vy < 0) {
      p.y = 0; V.state = 'land'; V.t = 0;
      victim.play('Land', 0.1, true);
      K.ring(p, 1.6, '#d9b38f');
      S.shake(0.06);
      sfx.land();
    }
  }
  if (V.state === 'land' && V.t >= CFG.landTime) { V.state = 'stand'; victim.play('Idle', 0.4); }
}

/* ---------- scripted demos ---------- */
const script = K.timeline(), run = script.run;
function lookAtVent(i) { P.look = i; P.scanAt = 99; }
function reset() {
  run([]);
  geysers.forEach(g => { if (g.column) g.column.removeFromParent(); g.column = null; g.state = 'idle'; g.t = 0; g.throat.emissiveIntensity = 0; });
  circle.visible = tether.visible = false;
  P.cast = null;
  if (P.state !== 'equip') setP('idle');
  placeVictim();
}
const demos = {
  equip() { reset(); setP('equip'); sfx.equip(); },
  outline() { reset(); P.scanning = true; P.scanAt = 0; },
  erupt() { reset(); lookAtVent(0); run([[0.9, press]]); },
  launch() { reset(); lookAtVent(1); run([[1.1, press]]); },
  dodge() { reset(); lookAtVent(1); run([[1.1, press], [1.25, () => { V.stepping = true; }]]); },
  far() { reset(); lookAtVent(2); run([[1.6, press]]); },
  cooldown() { reset(); lookAtVent(0); run([[0.9, press], [0.9 + CFG.telegraph + CFG.eruptTime + 0.4, press]]); },
  sequence() {
    reset(); setP('equip'); sfx.equip();
    run([[1.0, () => lookAtVent(2)], [2.4, press], [3.0, () => lookAtVent(0)], [4.0, press], [6.6, () => lookAtVent(1)], [7.6, press], [11, () => { P.scanning = true; P.scanAt = 0; }]]);
  }
};

frame(new T.Vector3(1.6, 1.4, 0), 6.4, new T.Vector3(-0.2, 0.5, 1));
demos.sequence();

return {
  hint: 'Drag to orbit, scroll to zoom. Press Space to wake the geyser in view.',
  groups: [
    { title: 'Use it', buttons: [
      { label: 'Wake the geyser in view', sub: 'only inside the range', run: press },
      { label: 'Play the full sequence', sub: 'too far, erupt, launch', run: demos.sequence },
      { label: 'Look along the vents', toggle: true, on: true, run: on => { P.scanning = on; P.scanAt = 0; } }
    ] },
    { title: 'Bracer states', buttons: [
      { label: 'Equip', sub: 'runes light up the arm', run: demos.equip, live: () => P.state === 'equip' },
      { label: 'Outlines', sub: 'every hazard, the one in view brightest', run: demos.outline },
      { label: 'Too far', sub: 'muted outline, refused', run: demos.far },
      { label: 'Cast', sub: 'rune circle at the palm, tether', run: demos.erupt, live: () => P.state === 'cast' }
    ] },
    { title: 'Geyser states', buttons: [
      { label: 'Rumble + erupt', sub: 'a telegraph, then the column', run: demos.erupt, live: () => geysers.some(g => g.state === 'telegraph' || g.state === 'erupt') },
      { label: 'Launch a player', sub: 'whoever stands on it flies', run: demos.launch, live: () => V.state !== 'stand' },
      { label: 'Step off in time', sub: 'the rumble is the warning', run: demos.dodge },
      { label: 'Recharging', sub: 'dim outline, refuses a second wake', run: demos.cooldown, live: () => geysers.some(g => g.state === 'cool') }
    ] }
  ],
  press,
  update(dt) {
    script.update(dt);
    wielder.mixer.update(dt);
    victim.mixer.update(dt);
    updateWielder(dt);
    updateGeysers(dt);
    updateVictim(dt);
    const g = focused();
    if (g && P.state !== 'equip') {
      const far = distTo(g) > CFG.range;
      const label = g.state === 'cool' ? 'Recharging' : far ? 'Out of range, ' + distTo(g).toFixed(0) + ' m' : g.state === 'idle' ? 'Erupt  [Space]' : 'Erupting';
      S.tag(g.vent.clone().add(new T.Vector3(0, 1.2, 0)), { label, bar: g.state === 'cool' ? g.t / CFG.cooldown : null });
    } else S.tag(null);
  },
  hud() {
    const g = focused();
    const st = { equip: 'Waking', idle: g ? 'Looking at a geyser' : 'Looking', cast: 'Casting' }[P.state];
    return ['Conductor\'s Bracer <b>' + S.esc(st) + '</b>', 'Range <b>' + CFG.range + ' m</b>', 'Ready <b>' + geysers.filter(x => x.state === 'idle').length + '/' + geysers.length + '</b>'];
  }
};
});
})();

/* Levity Revolver "In action" scene: the game's astronaut fires a soap-film bubble that wraps a
   second astronaut and floats them up for ten seconds until it pops; an ally can shoot the
   bubble (50 HP) to drop them sooner. */
(function () {
'use strict';
const T = THREE;

/* The bubble's film: thin-film colour that slides with the view angle, a bright rim, a wobble
   that the scene drives (harder when hit, or about to pop) and a white flash on each hit. The
   palette has no iridescent film, so the scene and the model tab both dress it here. */
const FILM = {
  vertexShader: `
    uniform float time, wobble;
    varying vec3 vN, vV, vP;
    void main() {
      vec3 p = position;
      float w = sin(p.x * 2.1 + time * 2.3) * sin(p.y * 1.7 + time * 1.9) * sin(p.z * 2.4 + time * 2.7);
      p += normal * w * wobble;
      vec4 mv = modelViewMatrix * vec4(p, 1.0);
      vN = normalize(normalMatrix * normal);
      vV = normalize(-mv.xyz);
      vP = p;
      gl_Position = projectionMatrix * mv;
    }`,
  fragmentShader: `
    uniform float time, flash, opacity;
    uniform vec3 tint;
    varying vec3 vN, vV, vP;
    vec3 film(float t) { return 0.5 + 0.5 * cos(6.2831 * (t + vec3(0.0, 0.33, 0.67))); }
    void main() {
      vec3 n = normalize(gl_FrontFacing ? vN : -vN);
      float edge = 1.0 - abs(dot(n, normalize(vV)));
      float rim = pow(edge, 2.4);
      vec3 colour = mix(tint, film(edge * 1.4 + vP.y * 0.12 + time * 0.07), 0.45) * (0.4 + 1.7 * rim);
      float glint = pow(max(dot(reflect(-normalize(vV), n), normalize(vec3(0.4, 0.8, 0.3))), 0.0), 48.0);
      gl_FragColor = vec4(colour + glint * 2.0 + flash, (0.16 + 0.7 * rim) * opacity + glint + flash * 0.35);
    }`
};
function filmMaterial() {
  return new T.ShaderMaterial({
    uniforms: { time: { value: 0 }, wobble: { value: 0.03 }, flash: { value: 0 }, opacity: { value: 1 }, tint: { value: new T.Color('#b46cff') } },
    vertexShader: FILM.vertexShader, fragmentShader: FILM.fragmentShader,
    transparent: true, depthWrite: false, side: T.DoubleSide
  });
}
/* The film keeps its own clock, so it shimmers wherever it is shown. */
function dressBubble(root) {
  root.traverse(o => {
    if (!o.isMesh) return;
    o.material = filmMaterial();
    o.castShadow = false;
    o.renderOrder = 2;
    o.onBeforeRender = () => { o.material.uniforms.time.value = performance.now() / 1000; };
  });
  return root;
}
const filmOf = root => { let f = null; root.traverse(o => { if (!f && o.isMesh) f = o; }); return f; };

Showcase.register('levity-revolver', function (ctx) {
const { S, stage, concept, models, frame } = ctx;
const { clamp, rand, outBack } = S;
const K = S.kit;

const CFG = {
  equipTime: 0.6, recoilTime: 0.38, reloadTime: 1.1, chambers: 6, shotSpeed: 11, shotSize: 0.34, shotBob: 0.05,
  wrapTime: 0.35, floatTime: 10, floatHeight: 4.6, riseTau: 2.6, bob: 0.18, spin: 0.5, warnTime: 2,
  bubbleHp: 50, allyDamage: 10, allyEvery: 0.24, tracerWidth: 0.025, gravity: 14, landTime: 1.2, strafeSpeed: 1.7,
  lane: 1.6, gripLift: 0.05, raiseTime: 0.2, aimTurn: Math.PI / 2, chestY: 1.5, drumStep: Math.PI / 3
};
const SHOOTER_AT = new T.Vector3(-3.6, 0, 0), TARGET_X = 3.6, ALLY_AT = new T.Vector3(6.4, 0, -2.4);
const VIOLET = new T.Color(1.6, 0.6, 3), PINK = new T.Color(2.4, 0.9, 2.2), WHITE = new T.Color(2.6, 2.4, 3);
const DROP = new T.Color('#e8c8ff'), TRACER = new T.Color(3, 2.2, 1.2), DUST = new T.Color('#d9c2a6');
const { glow, mist } = S.fx;

/* ---------- bodies ---------- */
const shooter = S.makePlayer();
shooter.obj.position.copy(SHOOTER_AT);
shooter.obj.rotation.y = Math.PI / 2;
const target = S.makePlayer({ ownMaterials: true });
target.obj.position.set(TARGET_X, 0, 0);
target.obj.rotation.y = -Math.PI / 2;
const ally = S.makePlayer();
ally.obj.position.copy(ALLY_AT);
stage.add(shooter.obj, target.obj, ally.obj);
target.play('Idle', 0);
ally.play('Idle', 0);
const targetTint = K.tinter(target);
const allyHand = ally.bone('mixamorigRightHand');

/* ---------- the revolver ---------- */
const gun = S.cloneDeep(models.levity_revolver.scene);
const drum = K.node(gun, 'Drum'), muzzle = K.node(gun, 'Marker_Muzzle');
const violetMats = K.matsOf(gun).filter(m => /Violet/.test(m.name));
const { kick } = K.hold(shooter, gun, { size: concept.holdSize, pose: 'Aim', lift: CFG.gripLift });
const muzzlePos = () => muzzle.getWorldPosition(new T.Vector3());

/* Two lights live for the whole scene; adding lights mid-play would recompile every shader. */
const muzzleLight = new T.PointLight('#c08aff', 0, 5, 2);
const bubbleLight = new T.PointLight('#c08aff', 0, 6, 2);
stage.add(muzzleLight, bubbleLight);

/* ---------- weapon ---------- */
const W = { state: 'equip', t: 0, ammo: CFG.chambers, kick: 0, dry: 0, aimHold: 0, drumAt: 0, drumTo: 0, raising: 0 };
let shots = [];
const sfx = {
  fire() { S.tone(520, 180, 0.22, 'sine', 0.2); S.noise(0.14, 1400, 1.2, 0.16); S.tone(1600, 2600, 0.16, 'triangle', 0.05, 0.03); },
  click() { S.tone(2400, 2000, 0.03, 'square', 0.05); },
  dry() { S.tone(260, 220, 0.05, 'square', 0.07); },
  reload() { for (let i = 0; i < CFG.chambers; i++) S.tone(1300 + i * 120, 1300 + i * 120, 0.05, 'sine', 0.05, 0.15 + i * CFG.reloadTime / 8); },
  equip() { S.tone(300, 1100, 0.2, 'triangle', 0.06); S.noise(0.2, 3000, 1, 0.05, 'bandpass', 0.1); },
  wrap() { S.tone(300, 900, 0.3, 'sine', 0.14); S.noise(0.3, 900, 0.8, 0.08); },
  pop() { S.noise(0.08, 5000, 0.8, 0.3, 'highpass'); S.tone(900, 180, 0.12, 'sine', 0.2); },
  hit() { S.tone(1800, 1400, 0.05, 'triangle', 0.06); S.noise(0.05, 3000, 2, 0.08); },
  tracer() { S.noise(0.05, 2400, 2, 0.1); S.tone(900, 500, 0.05, 'square', 0.03); },
  land() { S.noise(0.3, 300, 0.6, 0.3, 'lowpass'); S.tone(110, 50, 0.2, 'sine', 0.22); }
};
function setW(s) { W.state = s; W.t = 0; }
/* A press from the hip raises the arm at once and fires when it is up, so the bubble leaves the muzzle. */
function fire() {
  if (W.state === 'reload' || W.raising > 0) return;
  if (W.ammo <= 0) { W.dry = 0.3; sfx.dry(); return; }
  if (W.state !== 'idle') return;
  if (W.aimHold <= 0) { W.aimHold = 1; W.raising = CFG.raiseTime; return; }
  shoot();
}
function shoot() {
  const from = muzzlePos();
  const aimAt = target.obj.position.clone().add(new T.Vector3(0, CFG.chestY, 0));
  aimAt.z += Tg.vz * from.distanceTo(aimAt) / CFG.shotSpeed;
  const dir = aimAt.sub(from).normalize();
  const ball = dressBubble(S.cloneDeep(models.levity_bubble.scene));
  const film = filmOf(ball);
  film.material.uniforms.wobble.value = 0.25;
  ball.scale.setScalar(CFG.shotSize / BUBBLE_R);
  ball.position.copy(from);
  const halo = new T.Sprite(new T.SpriteMaterial({ map: S.spriteTex, color: VIOLET, blending: T.AdditiveBlending, depthWrite: false, toneMapped: false, opacity: 0.6 }));
  halo.scale.setScalar(BUBBLE_R * 1.6);
  ball.add(halo);
  stage.add(ball);
  shots.push({ obj: ball, path: from.clone(), dir, life: 1.6 });
  W.ammo--; W.kick = 1; W.aimHold = 1; W.drumTo += CFG.drumStep;
  setW('recoil');
  glow.burst(from, 18, { speed: 2.6, life: 0.35, size: 0.07, color: VIOLET, drag: 3 });
  glow.emit({ x: from.x, y: from.y, z: from.z, life: 0.1, size: 1.1, color: PINK });
  mist.burst(from, 6, { speed: 0.8, life: 0.7, size: 0.09, grow: 1, alpha: 0.6, color: DROP, drag: 2 });
  muzzleLight.intensity = 5;
  S.shake(0.04);
  sfx.fire();
}
function reload() {
  if (W.state === 'reload' || W.ammo === CFG.chambers) return;
  setW('reload');
  W.drumTo += Math.PI * 4;
  sfx.reload();
}
function updateWeapon(dt) {
  W.t += dt; W.kick = Math.max(0, W.kick - dt * 4); W.dry = Math.max(0, W.dry - dt); W.aimHold -= dt;
  if (W.raising > 0 && (W.raising -= dt) <= 0) shoot();
  if (W.state === 'equip' && W.t >= CFG.equipTime) setW('idle');
  if (W.state === 'recoil' && W.t >= CFG.recoilTime) { setW('idle'); sfx.click(); if (W.ammo === 0) reload(); }
  if (W.state === 'reload') {
    W.ammo = Math.min(CFG.chambers, Math.floor(W.t / CFG.reloadTime * (CFG.chambers + 1)));
    if (W.t >= CFG.reloadTime) { W.ammo = CFG.chambers; setW('idle'); }
  }
  const eq = W.state === 'equip' ? outBack(clamp(W.t / CFG.equipTime)) : 1;
  kick.scale.setScalar(Math.max(0.001, eq));
  kick.rotation.set(W.kick * 0.6 - W.dry * 0.2, 0, (1 - eq) * 3);
  kick.position.set(0, 0, W.kick * 0.05);
  W.drumAt += (W.drumTo - W.drumAt) * Math.min(1, dt * (W.state === 'reload' ? 5 : 18));
  drum.rotation.z = W.drumAt;
  violetMats.forEach(m => { m.emissiveIntensity = 1.4 + 2.6 * W.kick + (W.state === 'reload' ? Math.sin(W.t * 30) : 0) + (W.ammo === 0 ? -1.2 : 0); });
  const mz = muzzlePos();
  muzzleLight.position.copy(mz);
  muzzleLight.intensity = Math.max(0, muzzleLight.intensity - dt * 25);
  if (W.state === 'idle' && Math.random() < dt * 3) glow.emit({ x: mz.x, y: mz.y, z: mz.z, vy: rand(0.1, 0.3), life: 0.8, size: 0.03, color: VIOLET });
}

/* ---------- the bubble on the target ---------- */
const BUBBLE_R = new T.Box3().setFromObject(models.levity_bubble.scene).getSize(new T.Vector3()).y / 2;
const Tg = { state: 'free', t: 0, vz: 0, dirZ: 1, moving: true, hp: CFG.bubbleHp, vy: 0, hold: 0 };
let bubble = null, allyShots = 0, allyClock = 0;
function wrap(at) {
  removeBubble();
  const root = dressBubble(S.cloneDeep(models.levity_bubble.scene));
  root.rotation.set(rand(0, 6), rand(0, 6), 0);
  stage.add(root);
  bubble = { root, film: filmOf(root), flash: 0, jolt: 0 };
  Tg.state = 'caught'; Tg.t = 0; Tg.hp = CFG.bubbleHp; Tg.vz = 0;
  target.play('Float', 0.25);
  glow.burst(at, 30, { speed: 4, life: 0.5, size: 0.08, color: PINK, drag: 3 });
  mist.burst(at, 10, { speed: 2, life: 0.8, size: 0.12, grow: 1, alpha: 0.6, color: DROP, drag: 2.5 });
  S.shake(0.06);
  sfx.wrap();
}
function removeBubble() { if (bubble) { bubble.root.removeFromParent(); bubble = null; } }
function pop() {
  if (!bubble) return;
  const c = bubble.root.position.clone();
  for (let i = 0; i < 60; i++) {
    const d = new T.Vector3(rand(-1, 1), rand(-1, 1), rand(-1, 1)).normalize();
    const p = c.clone().addScaledVector(d, BUBBLE_R);
    mist.emit({ x: p.x, y: p.y, z: p.z, vx: d.x * rand(1, 3), vy: d.y * rand(1, 3) + 1, vz: d.z * rand(1, 3), g: 9, life: rand(0.6, 1), size: rand(0.04, 0.09), alpha: 0.9, color: DROP, drag: 1 });
  }
  glow.burst(c, 50, { speed: 6, life: 0.5, size: 0.08, color: PINK, drag: 3 });
  glow.emit({ x: c.x, y: c.y, z: c.z, life: 0.15, size: 2.4, color: WHITE });
  K.ring(c, 3.2, '#d6a8ff', 0.4, c.y);
  removeBubble();
  Tg.state = 'fall'; Tg.t = 0; Tg.vy = 0;
  allyShots = 0;
  S.hitstop(0.06); S.flash(0.2); S.shake(0.08);
  sfx.pop();
}
function hitBubble(at, damage) {
  if (!bubble) return;
  Tg.hp = Math.max(0, Tg.hp - damage);
  bubble.flash = 1;
  bubble.jolt = 1;
  S.floatText(at, '-' + damage, '#ffd27a');
  glow.burst(at, 8, { speed: 2, life: 0.3, size: 0.05, color: TRACER, drag: 3 });
  sfx.hit();
  if (Tg.hp <= 0) pop();
}
function land() {
  Tg.state = 'land'; Tg.t = 0;
  target.obj.position.y = 0;
  target.play('Land', 0.1, true);
  K.ring(target.obj.position, 1.6, '#d9b38f');
  mist.burst(new T.Vector3(target.obj.position.x, 0.15, target.obj.position.z), 12, { speed: 2, life: 0.8, size: 0.35, grow: 1.5, alpha: 0.5, color: DUST, drag: 3 });
  S.shake(0.07);
  sfx.land();
}
function updateTarget(dt) {
  Tg.t += dt; Tg.hold -= dt;
  const p = target.obj.position;
  if (Tg.state === 'free') {
    if (Tg.moving && Tg.hold <= 0) {
      if (Math.abs(p.z) > CFG.lane) Tg.dirZ = -Math.sign(p.z);
      else if (Math.random() < dt * 0.4) Tg.dirZ *= -1;
      Tg.vz = Tg.dirZ * CFG.strafeSpeed;
      p.z += Tg.vz * dt;
      target.play(Tg.vz > 0 ? 'StrafeLeft' : 'StrafeRight', 0.25);
    } else { Tg.vz = 0; target.play('Idle', 0.3); }
  }
  if (Tg.state === 'caught' && Tg.t >= CFG.wrapTime) { Tg.state = 'float'; Tg.t = 0; }
  if (Tg.state === 'float') {
    const lift = CFG.floatHeight * (1 - Math.exp(-Tg.t / CFG.riseTau));
    p.y = lift + Math.sin(Tg.t * 2.2) * CFG.bob * clamp(Tg.t);
    target.obj.rotation.y += dt * CFG.spin;
    if (Tg.t >= CFG.floatTime) pop();
  }
  if (Tg.state === 'fall') {
    Tg.vy -= CFG.gravity * dt;
    p.y += Tg.vy * dt;
    target.obj.rotation.y += (-Math.PI / 2 - target.obj.rotation.y) * Math.min(1, dt * 3);
    if (p.y <= 0) land();
  }
  if (Tg.state === 'land' && Tg.t >= CFG.landTime) { Tg.state = 'free'; Tg.t = 0; target.obj.rotation.y = -Math.PI / 2; }
  const glowK = bubble ? 0.35 : 0;
  targetTint.apply(new T.Color('#d9b8ff'), glowK, new T.Color(0.5, 0.2, 0.9), glowK);
  /* --- how the bubble shows it --- */
  if (!bubble) { bubbleLight.intensity = 0; return; }
  const b = bubble, u = b.film.material.uniforms;
  b.flash = Math.max(0, b.flash - dt * 8);
  b.jolt = Math.max(0, b.jolt - dt * 4);
  const grow = Tg.state === 'caught' ? outBack(clamp(Tg.t / CFG.wrapTime)) : 1;
  const left = CFG.floatTime - (Tg.state === 'float' ? Tg.t : 0);
  const warn = clamp(1 - left / CFG.warnTime);
  b.root.scale.setScalar(Math.max(0.001, grow) * (1 + Math.sin(performance.now() / 70) * 0.02 * warn));
  b.root.position.set(p.x, p.y + CFG.chestY, p.z);
  b.root.rotation.y += dt * 0.3;
  u.wobble.value = 0.03 + 0.12 * b.jolt + 0.1 * warn;
  u.flash.value = b.flash * 0.8 + (warn > 0 && Math.sin(performance.now() / 60) > 0.6 ? 0.25 * warn : 0);
  bubbleLight.position.copy(b.root.position);
  bubbleLight.intensity = 2.2;
  if (Math.random() < dt * 14) {
    const d = new T.Vector3(rand(-1, 1), rand(-1, 1), rand(-1, 1)).normalize().multiplyScalar(BUBBLE_R * rand(0.4, 0.95));
    const q = b.root.position.clone().add(d);
    glow.emit({ x: q.x, y: q.y, z: q.z, vy: rand(0.1, 0.5), life: rand(0.5, 1), size: 0.04, color: VIOLET });
  }
}
function updateShots(dt) {
  shots = shots.filter(s => {
    s.life -= dt;
    /* it flies straight and bobs about that line, the way a blown bubble drifts */
    s.path.addScaledVector(s.dir, CFG.shotSpeed * dt);
    s.obj.position.copy(s.path).y += Math.sin(s.life * 20) * CFG.shotBob;
    const p = s.obj.position;
    if (Math.random() < dt * 60) glow.emit({ x: p.x, y: p.y, z: p.z, vx: rand(-0.3, 0.3), vy: rand(-0.3, 0.3), vz: rand(-0.3, 0.3), life: rand(0.2, 0.4), size: rand(0.04, 0.08), color: VIOLET });
    if (Math.random() < dt * 40) mist.emit({ x: p.x, y: p.y, z: p.z, vx: rand(-0.2, 0.2), vy: rand(-0.1, 0.3), vz: rand(-0.2, 0.2), life: 0.6, size: rand(0.03, 0.06), alpha: 0.6, color: DROP, drag: 2 });
    const tp = target.obj.position;
    const free = Tg.state === 'free' || Tg.state === 'land';
    const hit = free && Math.hypot(p.x - tp.x, p.z - tp.z) < 0.7 && p.y > 0.2 && p.y < 3.2;
    const glance = bubble && p.distanceTo(bubble.root.position) < BUBBLE_R;
    if (hit) wrap(p.clone());
    else if (glance) { bubble.jolt = 1; glow.burst(p, 10, { speed: 2, life: 0.3, size: 0.05, color: PINK, drag: 3 }); }
    if (hit || glance || s.life <= 0) { s.obj.removeFromParent(); return false; }
    return true;
  });
}
/* the ally's shots: a short tracer from the hand to the film, 10 HP each */
let tracers = [];
const tracerGeo = new T.CylinderGeometry(CFG.tracerWidth, CFG.tracerWidth, 1, 6, 1, true);
function allyShoot() {
  if (!bubble) return;
  const from = allyHand.getWorldPosition(new T.Vector3());
  const c = bubble.root.position;
  const toward = from.clone().sub(c).normalize();
  const at = c.clone().addScaledVector(toward, BUBBLE_R * 0.95).add(new T.Vector3(rand(-0.3, 0.3), rand(-0.3, 0.3), rand(-0.3, 0.3)));
  const line = new T.Mesh(tracerGeo, new T.MeshBasicMaterial({ color: TRACER, transparent: true, blending: T.AdditiveBlending, depthWrite: false, toneMapped: false }));
  line.position.copy(from).lerp(at, 0.5);
  line.quaternion.setFromUnitVectors(new T.Vector3(0, 1, 0), at.clone().sub(from).normalize());
  line.scale.y = from.distanceTo(at);
  stage.add(line);
  tracers.push({ line, life: 0.09 });
  glow.emit({ x: from.x, y: from.y, z: from.z, life: 0.08, size: 0.5, color: TRACER });
  sfx.tracer();
  hitBubble(at, CFG.allyDamage);
}
function updateAlly(dt) {
  const aiming = allyShots > 0 && bubble;
  K.face(ally, bubble ? bubble.root.position : target.obj.position, aiming ? CFG.aimTurn : 0, dt);
  ally.play(aiming ? 'Aim' : 'Idle', 0.15);
  if (aiming && (allyClock -= dt) <= 0) { allyClock = CFG.allyEvery; allyShots--; allyShoot(); }
  tracers = tracers.filter(t => { t.life -= dt; t.line.material.opacity = Math.max(0, t.life / 0.09); if (t.life <= 0) { t.line.removeFromParent(); return false; } return true; });
}
function freeThem() { allyShots = Math.ceil(Tg.hp / CFG.allyDamage); allyClock = 0.4; }

/* ---------- scripted demos ---------- */
const script = K.timeline(), run = script.run;
function readyWeapon() { if (W.state !== 'idle') setW('idle'); W.raising = 0; W.ammo = Math.max(W.ammo, 2); }
function resetTarget() {
  removeBubble(); allyShots = 0;
  Tg.state = 'free'; Tg.t = 0; Tg.hold = 2.5;
  target.obj.position.set(TARGET_X, 0, target.obj.position.z);
  target.obj.rotation.y = -Math.PI / 2;
  target.rest();
  target.play('Idle', 0);
}
function floatNow(elapsed) {
  resetTarget();
  wrap(target.obj.position.clone().add(new T.Vector3(0, CFG.chestY, 0)));
  Tg.state = 'float'; Tg.t = elapsed;
}
const demos = {
  equip() { run([]); setW('equip'); W.ammo = CFG.chambers; sfx.equip(); },
  fire() { readyWeapon(); resetTarget(); run([[0.05, fire]]); },
  reload() { readyWeapon(); W.ammo = 1; run([[0.05, fire]]); },
  dry() { run([]); setW('idle'); W.ammo = 0; run([[0.1, fire], [0.5, fire], [0.9, reload]]); },
  float() { readyWeapon(); run([]); floatNow(0); },
  timeout() { readyWeapon(); run([]); floatNow(CFG.floatTime - CFG.warnTime - 0.8); },
  free() { readyWeapon(); floatNow(1.5); run([[0.6, freeThem]]); },
  sequence() {
    resetTarget(); W.ammo = CFG.chambers; setW('equip'); sfx.equip();
    run([[1.0, fire], [4.6, freeThem]]);
    Tg.hold = 4;
  }
};
const live = {
  w: s => () => W.state === s,
  t: (...s) => () => s.includes(Tg.state)
};

frame(new T.Vector3(0.8, 3, 0), 5.2, new T.Vector3(0.12, 0.16, 1));
demos.sequence();

return {
  hint: 'Drag to orbit, scroll to zoom. Press Space to fire.',
  groups: [
    { title: 'Use it', buttons: [
      { label: 'Fire', sub: 'one bubble per chamber', run: () => { readyWeapon(); fire(); } },
      { label: 'Play the full sequence', sub: 'catch, float, shot free', run: demos.sequence },
      { label: 'Target moves', toggle: true, on: true, run: on => { Tg.moving = on; } }
    ] },
    { title: 'Revolver states', buttons: [
      { label: 'Equip', sub: 'spins in, chambers light', run: demos.equip, live: live.w('equip') },
      { label: 'Fire', sub: 'kick, the drum indexes', run: demos.fire, live: live.w('recoil') },
      { label: 'Reload', sub: 'drum spins, chambers relight', run: demos.reload, live: live.w('reload') },
      { label: 'Dry fire', sub: 'empty chambers click', run: demos.dry }
    ] },
    { title: 'Target states', buttons: [
      { label: 'Caught', sub: 'the film wraps them', run: demos.fire, live: live.t('caught') },
      { label: 'Floating', sub: 'rises and bobs for 10 s', run: demos.float, live: live.t('float') },
      { label: 'Pops on its own', sub: 'flickers, then drops them', run: demos.timeout },
      { label: 'Shot free', sub: 'an ally breaks the 50 HP film', run: demos.free },
      { label: 'Fall + land', sub: 'from wherever it popped', run: demos.timeout, live: live.t('fall', 'land') }
    ] }
  ].map(g => ({ title: g.title, buttons: g.buttons.map(b => Object.assign({}, b, { run: b.run || (() => {}) })) })),
  press() { fire(); },
  update(dt, realDt) {
    script.update(dt);
    shooter.mixer.update(dt);
    target.mixer.update(dt);
    ally.mixer.update(dt);
    updateWeapon(dt);
    updateTarget(dt);
    updateShots(dt);
    updateAlly(dt);
    const aiming = W.aimHold > 0;
    K.face(shooter, target.obj.position, aiming ? CFG.aimTurn : 0, realDt);
    shooter.play(aiming ? 'Aim' : 'Idle', 0.15);
    if (bubble) {
      const left = Tg.state === 'float' ? CFG.floatTime - Tg.t : CFG.floatTime;
      const top = bubble.root.position.clone().add(new T.Vector3(0, BUBBLE_R + 0.3, 0));
      S.tag(top, { label: 'Levitated ' + left.toFixed(1) + ' s', bar: Tg.hp / CFG.bubbleHp });
    } else S.tag(null);
  },
  hud() {
    const ws = { equip: 'Equipping', idle: W.ammo ? 'Ready' : 'Empty', recoil: 'Fired', reload: 'Reloading' }[W.state];
    const ts = { free: 'Free', caught: 'Caught', float: 'Floating', fall: 'Falling', land: 'Landing' }[Tg.state];
    return ['Levity Revolver <b>' + S.esc(ws) + '</b>', 'Chambers <b>' + W.ammo + '/' + CFG.chambers + '</b>', 'Target <b>' + ts + '</b>'];
  }
};
}, { levity_bubble: dressBubble });
})();

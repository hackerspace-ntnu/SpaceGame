/* Gyre "In action" scene: a light core hovers before the astronaut's palm inside two tumbling
   rings. Holding fire locks the rings square and charges a beam; while it charges and fires, the
   wielder moves and turns at a crawl, so a strafing target can slip out of it. */
(function () {
'use strict';
const T = THREE;

Showcase.register('gyre', function (ctx) {
const { S, stage, concept, models, frame } = ctx;
const { clamp, rand, outBack } = S;
const K = S.kit;

const CFG = {
  equipTime: 0.7, chargeTime: 1.0, beamMax: 2.2, cooldownTime: 1.6, lockRate: 9,
  tick: 0.25, tickDamage: 20, targetHp: 150, downTime: 2.4, hitReact: 0.5,
  moveSpeed: 1.7, moveSlow: 0.25, lookRate: 2.0, lookSlow: 0.1, strafeSpeed: 3.2, lane: 1.8, targetLane: 2.6,
  beamRange: 20, beamWidth: 0.07, hitRadius: 0.45, chestY: 1.6, holdAlong: 3.4, holdLift: 0.02,
  aimTurn: Math.PI / 2, hover: 0.012
};
const SHOOTER_AT = new T.Vector3(-3.6, 0, 0), TARGET_X = 3.6;
const PALE = new T.Color(1.5, 1.7, 2), BLUE = new T.Color(0.3, 0.8, 1.8), HOT = new T.Color(3, 1.2, 0.3), STEAM = new T.Color(0.95, 0.95, 1);
const BEAM_CORE = new T.Color(1.3, 1.45, 1.7), BEAM_SLEEVE = new T.Color(0.25, 0.5, 0.9);
const FLESH = new T.Color('#ffffff'), HURT = new T.Color(1.6, 1.2, 0.8);
const { glow, mist } = S.fx;

/* ---------- bodies ---------- */
const shooter = S.makePlayer();
shooter.obj.position.copy(SHOOTER_AT);
shooter.obj.rotation.y = Math.PI / 2;
const target = S.makePlayer({ ownMaterials: true });
target.obj.position.set(TARGET_X, 0, 0);
target.obj.rotation.y = -Math.PI / 2;
stage.add(shooter.obj, target.obj);
target.play('Idle', 0);
const targetTint = K.tinter(target);

/* ---------- the orb, hovering past the fingertips ---------- */
const orb = S.cloneDeep(models.gyre_orb.scene);
const rings = [K.node(orb, 'RingInner'), K.node(orb, 'RingOuter')];
const core = K.node(orb, 'Core'), muzzle = K.node(orb, 'Marker_Muzzle');
const coreMat = K.matsOf(core)[0], runeMats = K.matsOf(rings[0]).filter(m => /Portal/.test(m.name));
const metalMats = K.matsOf(orb).filter(m => /Metal/.test(m.name));
const { kick } = K.hold(shooter, orb, { size: concept.holdSize, pose: 'Aim', along: CFG.holdAlong, lift: CFG.holdLift });
const muzzlePos = () => muzzle.getWorldPosition(new T.Vector3());
/* each ring's square pose: both planes hold the beam axis, one upright, one flat */
const LOCK = [new T.Quaternion().setFromAxisAngle(new T.Vector3(0, 1, 0), Math.PI / 2), new T.Quaternion().setFromAxisAngle(new T.Vector3(1, 0, 0), Math.PI / 2)];
rings.forEach(r => { r.userData.spin = 0; });
const TUMBLE = [new T.Vector3(1.3, 0.7, 0.2), new T.Vector3(-0.5, 1.1, 0.4)];

/* Two lights live for the whole scene; adding lights mid-play would recompile every shader. */
const orbLight = new T.PointLight('#cfe6ff', 0, 5, 2);
const hitLight = new T.PointLight('#cfe6ff', 0, 5, 2);
stage.add(orbLight, hitLight);

/* ---------- the beam: a bright core in a soft sleeve, both with bands that run toward the target ---------- */
function bands() {
  const c = document.createElement('canvas');
  c.width = 4; c.height = 64;
  const g = c.getContext('2d');
  for (let y = 0; y < 64; y++) { const k = 0.55 + 0.45 * Math.sin(y / 64 * Math.PI * 6); g.fillStyle = 'rgba(255,255,255,' + k + ')'; g.fillRect(0, y, 4, 1); }
  const t = new T.CanvasTexture(c);
  t.wrapS = t.wrapT = T.RepeatWrapping;
  return t;
}
const bandTex = bands();
const beamMat = (color, opacity) => new T.MeshBasicMaterial({ color, map: bandTex, transparent: true, opacity, blending: T.AdditiveBlending, depthWrite: false, toneMapped: false, side: T.DoubleSide });
const beam = new T.Group();
const beamCore = new T.Mesh(new T.CylinderGeometry(CFG.beamWidth, CFG.beamWidth, 1, 10, 1, true), beamMat(BEAM_CORE, 1));
const beamSleeve = new T.Mesh(new T.CylinderGeometry(CFG.beamWidth * 3.2, CFG.beamWidth * 2.2, 1, 14, 1, true), beamMat(BEAM_SLEEVE, 0.35));
beam.add(beamCore, beamSleeve);
beam.visible = false;
stage.add(beam);

/* ---------- weapon ---------- */
const W = { state: 'equip', t: 0, charge: 0, pressing: false, aimYaw: 0, tick: 0, heat: 0, flare: 0 };
const M = { z: 0, dirZ: 1, moving: true };
let hum = null;
const sfx = {
  equip() { S.tone(200, 900, 0.4, 'sine', 0.06); for (let i = 0; i < 4; i++) S.tone(1200 + i * 300, 1200 + i * 300, 0.05, 'triangle', 0.03, 0.2 + i * 0.07); },
  lock() { S.tone(1400, 1400, 0.05, 'square', 0.05); S.tone(2100, 2100, 0.05, 'square', 0.05, 0.08); },
  fire() { S.noise(0.3, 1800, 0.6, 0.25); S.tone(1200, 300, 0.4, 'sawtooth', 0.08); },
  tick() { S.noise(0.05, 4000, 2, 0.06); },
  vent() { S.noise(0.8, 6000, 0.3, 0.16, 'highpass'); S.tone(700, 200, 0.5, 'sine', 0.06); },
  fizzle() { S.tone(900, 300, 0.25, 'triangle', 0.06); },
  dry() { S.tone(240, 200, 0.05, 'square', 0.06); },
  down() { S.tone(300, 80, 0.4, 'sine', 0.2); S.noise(0.3, 600, 0.6, 0.2, 'lowpass'); }
};
function setW(s) { W.state = s; W.t = 0; }
function stopHum() { if (hum) { hum.stop(); hum = null; } }
function press() {
  W.pressing = true;
  if (W.state === 'cooldown') { sfx.dry(); return; }
  if (W.state !== 'idle') return;
  setW('charging'); W.charge = 0;
  hum = S.hum();
  sfx.lock();
}
function release() {
  W.pressing = false;
  if (W.state === 'charging') { stopHum(); setW('idle'); sfx.fizzle(); glow.burst(muzzlePos(), 12, { speed: 1.5, life: 0.3, size: 0.04, color: BLUE, drag: 3 }); }
  if (W.state === 'beam') endBeam();
}
function startBeam() { setW('beam'); W.tick = 0; W.flare = 1; S.shake(0.06); sfx.fire(); }
function endBeam() {
  stopHum();
  setW('cooldown');
  beam.visible = false;
  W.heat = 1;
  sfx.vent();
}
/* where the beam goes: the aim yaw turns at the look rate, the pitch drops to the target's chest */
function beamRay() {
  const o = muzzlePos();
  const dir = new T.Vector3(Math.sin(W.aimYaw), 0, Math.cos(W.aimYaw));
  const tp = target.obj.position, flat = Math.hypot(tp.x - o.x, tp.z - o.z);
  dir.y = (CFG.chestY - o.y) / Math.max(1, flat);
  return { o, d: dir.normalize() };
}
/* the target is a standing capsule; the beam hits where it passes nearest its axis */
function beamHit({ o, d }) {
  const tp = target.obj.position;
  const along = (tp.x - o.x) * d.x + (tp.z - o.z) * d.z;
  const flatLen = Math.hypot(d.x, d.z);
  const s = along / (flatLen * flatLen);
  if (s <= 0 || Tg.state === 'down') return null;
  const p = o.clone().addScaledVector(d, s);
  const off = Math.hypot(p.x - tp.x, p.z - tp.z);
  return off < CFG.hitRadius && p.y > 0.3 && p.y < 2.9 ? p : null;
}
function updateWeapon(dt) {
  W.t += dt; W.flare = Math.max(0, W.flare - dt * 3); W.heat = Math.max(0, W.heat - dt / CFG.cooldownTime);
  if (W.state === 'equip' && W.t >= CFG.equipTime) { setW('idle'); if (W.pressing) press(); }
  if (W.state === 'charging') {
    W.charge = clamp(W.t / CFG.chargeTime);
    if (hum) hum.set(W.charge);
    const c = core.getWorldPosition(new T.Vector3());
    if (Math.random() < dt * (20 + 60 * W.charge)) {
      const off = new T.Vector3(rand(-1, 1), rand(-1, 1), rand(-1, 1)).normalize().multiplyScalar(rand(0.4, 0.8));
      glow.emit({ x: c.x + off.x, y: c.y + off.y, z: c.z + off.z, vx: -off.x / 0.3, vy: -off.y / 0.3, vz: -off.z / 0.3, life: 0.3, size: 0.04, color: W.charge > 0.5 ? PALE : BLUE });
    }
    if (W.charge >= 1) startBeam();
  }
  if (W.state === 'beam') {
    const ray = beamRay(), hit = beamHit(ray);
    const len = hit ? ray.o.distanceTo(hit) : CFG.beamRange;
    beam.visible = true;
    beam.position.copy(ray.o).addScaledVector(ray.d, len / 2);
    beam.quaternion.setFromUnitVectors(new T.Vector3(0, 1, 0), ray.d);
    beam.scale.set(1 + Math.sin(W.t * 60) * 0.12 + W.flare, len, 1 + Math.sin(W.t * 60) * 0.12 + W.flare);
    bandTex.offset.y -= dt * 6;
    bandTex.repeat.y = len / 2;
    const end = hit || ray.o.clone().addScaledVector(ray.d, len);
    hitLight.position.copy(end);
    hitLight.intensity = hit ? 1.5 : 0;
    if (hit) {
      if (Math.random() < dt * 40) glow.burst(hit, 2, { speed: 3, life: 0.25, size: 0.05, color: PALE, drag: 3, g: 6 });
      if ((W.tick -= dt) <= 0) { W.tick = CFG.tick; damage(hit); }
    } else if (end.y < 0.1 && Math.random() < dt * 30) mist.emit({ x: end.x, y: 0.1, z: end.z, vy: 0.6, life: 0.7, size: 0.2, grow: 1.5, alpha: 0.4, color: STEAM, drag: 2 });
    if (W.t >= CFG.beamMax) endBeam();
  } else hitLight.intensity = 0;
  if (W.state === 'cooldown') {
    const mz = muzzlePos();
    if (Math.random() < dt * 25 * W.heat) mist.emit({ x: mz.x + rand(-0.1, 0.1), y: mz.y, z: mz.z + rand(-0.1, 0.1), vx: rand(-0.2, 0.2), vy: rand(0.4, 1), vz: rand(-0.2, 0.2), life: 0.9, size: 0.1, grow: 2, alpha: 0.6, color: STEAM, drag: 1.5 });
    if (W.t >= CFG.cooldownTime) { setW('idle'); if (W.pressing) press(); }
  }
  /* --- how the orb shows it --- */
  const eq = W.state === 'equip' ? outBack(clamp(W.t / CFG.equipTime)) : 1;
  kick.scale.setScalar(Math.max(0.001, eq));
  kick.position.y = Math.sin(performance.now() / 500) * CFG.hover;
  const locked = W.state === 'charging' || W.state === 'beam';
  const spin = W.state === 'beam' ? 18 : W.state === 'charging' ? 2 + 10 * W.charge : 0;
  rings.forEach((r, i) => {
    if (locked) {
      const want = new T.Quaternion().setFromAxisAngle(new T.Vector3(0, 0, 1), (r.userData.spin += spin * dt * (i ? -1 : 1))).multiply(LOCK[i]);
      r.quaternion.slerp(want, Math.min(1, dt * CFG.lockRate));
    } else {
      const rate = (W.state === 'equip' ? 6 : W.state === 'cooldown' ? 0.3 + 2 * W.heat : 1) * dt;
      r.quaternion.multiply(new T.Quaternion().setFromEuler(new T.Euler(TUMBLE[i].x * rate, TUMBLE[i].y * rate, TUMBLE[i].z * rate)));
      r.userData.spin = 0;
    }
  });
  const power = W.state === 'charging' ? W.charge : W.state === 'beam' ? 1 : 0;
  core.scale.setScalar(1 + power * 0.35 + (W.state === 'beam' ? Math.sin(W.t * 50) * 0.06 : 0));
  coreMat.emissiveIntensity = 1.6 + power * 5 + W.flare * 4;
  runeMats.forEach(m => { m.emissiveIntensity = 1.2 + power * 6; });
  metalMats.forEach(m => { m.emissive.copy(HOT).multiplyScalar(0.25 * W.heat); });
  orbLight.position.copy(core.getWorldPosition(new T.Vector3()));
  orbLight.intensity = 0.4 + power * 2;
}

/* ---------- the shooter: slowed and stiff while the Gyre charges or fires ---------- */
const burdened = () => W.state === 'charging' || W.state === 'beam';
function updateShooter(dt) {
  const slow = burdened();
  const p = shooter.obj.position;
  if (M.moving) {
    if (Math.abs(p.z) > CFG.lane) M.dirZ = -Math.sign(p.z);
    p.z += M.dirZ * CFG.moveSpeed * (slow ? CFG.moveSlow : 1) * dt;
  }
  const tp = target.obj.position;
  const want = Math.atan2(tp.x - p.x, tp.z - p.z);
  let diff = want - W.aimYaw;
  diff = Math.atan2(Math.sin(diff), Math.cos(diff));
  const rate = CFG.lookRate * (slow ? CFG.lookSlow : 1) * dt;
  W.aimYaw += clamp(diff, -rate, rate);
  const aiming = slow || W.state === 'cooldown';
  shooter.obj.rotation.y = W.aimYaw + (aiming ? CFG.aimTurn : 0);
  shooter.play(aiming ? 'Aim' : M.moving ? (M.dirZ > 0 ? 'StrafeLeft' : 'StrafeRight') : 'Idle', 0.2);
  shooter.mixer.timeScale = M.moving && slow ? CFG.moveSlow : 1;
}

/* ---------- target ---------- */
const Tg = { state: 'free', t: 0, hp: CFG.targetHp, dirZ: 1, moving: false, flash: 0, react: 0 };
function damage(at) {
  Tg.hp = Math.max(0, Tg.hp - CFG.tickDamage);
  Tg.flash = 0.08;
  S.floatText(at, '-' + CFG.tickDamage, '#fff2b0');
  sfx.tick();
  if (Tg.react <= 0) { target.play('Hit', 0.08, true); Tg.react = CFG.hitReact; }
  if (Tg.hp <= 0) down();
}
function down() {
  Tg.state = 'down'; Tg.t = 0;
  target.play('Stumble', 0.1, true);
  K.ring(target.obj.position, 2, '#cfe6ff');
  S.hitstop(0.08); S.shake(0.1);
  sfx.down();
}
function updateTarget(dt) {
  Tg.t += dt; Tg.flash -= dt; Tg.react -= dt;
  const p = target.obj.position;
  if (Tg.state === 'down' && Tg.t >= CFG.downTime) { Tg.state = 'free'; Tg.hp = CFG.targetHp; }
  if (Tg.state === 'free' && Tg.react <= 0) {
    if (Tg.moving) {
      if (Math.abs(p.z) > CFG.targetLane) Tg.dirZ = -Math.sign(p.z);
      p.z += Tg.dirZ * CFG.strafeSpeed * dt;
      target.play(Tg.dirZ > 0 ? 'StrafeLeft' : 'StrafeRight', 0.25);
    } else target.play('Idle', 0.3);
  }
  targetTint.apply(FLESH, 0, Tg.flash > 0 ? HURT : null, Tg.flash > 0 ? 0.5 : 0);
}

/* ---------- scripted demos ---------- */
const script = K.timeline(), run = script.run;
function ready() { stopHum(); beam.visible = false; setW('idle'); W.heat = 0; W.pressing = false; }
function targetIs(moving) { Tg.state = 'free'; Tg.hp = CFG.targetHp; Tg.moving = moving; Tg.react = 0; }
const hold = secs => [[0.05, press], [0.05 + secs, release]];
const demos = {
  equip() { ready(); run([]); setW('equip'); sfx.equip(); },
  charge() { ready(); targetIs(false); run(hold(CFG.chargeTime * 0.7)); },
  still() { ready(); targetIs(false); run(hold(CFG.chargeTime + CFG.beamMax)); },
  strafer() { ready(); targetIs(true); target.obj.position.z = 0; Tg.dirZ = 1; run(hold(CFG.chargeTime + CFG.beamMax)); },
  cooldown() { ready(); run([[0.05, () => { setW('beam'); endBeam(); }], [0.4, press]]); },
  sequence() {
    ready(); targetIs(false); setW('equip'); sfx.equip();
    run([[1.2, press], [1.2 + CFG.chargeTime + 1.6, release], [5.2, () => { targetIs(true); }], [5.6, press], [5.6 + CFG.chargeTime + CFG.beamMax, release]]);
  }
};
const live = s => () => W.state === s;

W.aimYaw = Math.PI / 2;
frame(new T.Vector3(0, 1.6, 0), 3.8, new T.Vector3(0.05, 0.2, 1));
demos.sequence();

return {
  hint: 'Drag to orbit, scroll to zoom. Hold Space to charge; keep holding to fire.',
  groups: [
    { title: 'Use it', buttons: [
      { label: 'Hold to charge + fire', sub: 'release to stop', press, release },
      { label: 'Play the full sequence', sub: 'hit a still target, lose a strafer', run: demos.sequence },
      { label: 'Wielder moves', toggle: true, on: true, run: on => { M.moving = on; } }
    ] },
    { title: 'Gyre states', buttons: [
      { label: 'Equip', sub: 'rings spin up', run: demos.equip, live: live('equip') },
      { label: 'Charge', sub: 'rings lock square, let go to cancel', run: demos.charge, live: live('charging') },
      { label: 'Beam on a still target', sub: 'damage ticks, hit react', run: demos.still, live: live('beam') },
      { label: 'Beam on a strafer', sub: 'the slowed aim falls behind', run: demos.strafer },
      { label: 'Cooldown', sub: 'rings glow hot, steam vents', run: demos.cooldown, live: live('cooldown') }
    ] }
  ].map(g => ({ title: g.title, buttons: g.buttons.map(b => Object.assign({}, b, { run: b.run || (() => {}) })) })),
  press, release,
  update(dt) {
    script.update(dt);
    updateShooter(dt);
    updateWeapon(dt);
    updateTarget(dt);
    shooter.mixer.update(dt);
    target.mixer.update(dt);
    const head = target.bone('mixamorigHead').getWorldPosition(new T.Vector3()).add(new T.Vector3(0, 0.75, 0));
    S.tag(head, { label: Tg.state === 'down' ? 'Down' : 'Target', bar: Tg.hp / CFG.targetHp, barColor: '#ffe08a' });
  },
  hud() {
    const ws = { equip: 'Equipping', idle: 'Ready', charging: 'Charging ' + Math.round(W.charge * 100) + '%', beam: 'Firing', cooldown: 'Cooling' }[W.state];
    const slow = burdened();
    return ['Gyre <b>' + S.esc(ws) + '</b>', 'Move <b>' + Math.round((slow ? CFG.moveSlow : 1) * 100) + '%</b>', 'Look <b>' + Math.round((slow ? CFG.lookSlow : 1) * 100) + '%</b>'];
  },
  dispose() { stopHum(); }
};
});
})();

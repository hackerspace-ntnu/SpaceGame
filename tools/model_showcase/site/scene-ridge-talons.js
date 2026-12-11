/* Ridge Talons "In action" scene: the game's astronaut climbs a cliff on a pair of hooked daggers,
   biting each pick into the rock as the hand reaches its top, hangs, and mantles over the edge. */
(function () {
'use strict';
const T = THREE;

Showcase.register('ridge-talons', function (ctx) {
const { S, stage, camera, controls, concept, models, frame } = ctx;
const { clamp, rand, outBack } = S;
const K = S.kit;

const CFG = {
  wallHeight: 6.4, wallWidth: 9, wallDepth: 4, wallZ: -1.2, startGap: 2.4,
  climbRate: 1.35, biteDepth: 0.06, equipTime: 0.7, leapTime: 0.55, leapArc: 0.5,
  mantleFade: 0.3, standFade: 0.5, scarLife: 7, glowLife: 1.2, dropGravity: 14, landTime: 1.1,
  chips: 7, flareDecay: 4, lean: 0.16, leanRate: 5, scarOut: 0.11, samples: 24, grabFade: 0.2, stepIn: 0.4, carryRoll: 1.4, carryRate: 6, gripAlong: 0.5, reachDrop: 0.04, reachRise: 0.12, followRate: 3, viewAbove: 1.6
};
const EDGE = new T.Color('#5dff7a'), SPARK = new T.Color(2.2, 1.4, 0.5), GREEN = new T.Color(0.6, 2.6, 0.9);
const DUST = new T.Color('#b48a6a'), ROCK = ['#8d5a3f', '#a56a48', '#7a4b34', '#b37a55'];
const { glow, mist } = S.fx;
const FACE = Math.PI; /* the climber faces -Z, into the wall */
const forward = new T.Vector3(0, 0, -1);

/* ---------- the cliff: a box whose face is jittered into facets, banded like strata ---------- */
function cliff() {
  const w = CFG.wallWidth, h = CFG.wallHeight, d = CFG.wallDepth;
  const g = new T.BoxGeometry(w, h, d, 14, 11, 1);
  const p = g.attributes.position, eps = 1e-3;
  for (let i = 0; i < p.count; i++) {
    const x = p.getX(i), y = p.getY(i), z = p.getZ(i);
    const inside = Math.abs(x) < w / 2 - eps && Math.abs(y) < h / 2 - eps;
    if (z > d / 2 - eps && inside) p.setZ(i, z + rand(-0.14, 0.1));
  }
  const flat = g.toNonIndexed(), fp = flat.attributes.position, cols = [];
  for (let i = 0; i < fp.count; i += 3) {
    const y = (fp.getY(i) + fp.getY(i + 1) + fp.getY(i + 2)) / 3 + h / 2;
    /* vertex colours are read as linear, so the hex swatches are converted first */
    const c = new T.Color(ROCK[Math.floor(y / 0.8) % ROCK.length]).convertSRGBToLinear().multiplyScalar(rand(0.85, 1.08));
    for (let k = 0; k < 3; k++) cols.push(c.r, c.g, c.b);
  }
  flat.setAttribute('color', new T.Float32BufferAttribute(cols, 3));
  flat.computeVertexNormals();
  const m = new T.Mesh(flat, new T.MeshStandardMaterial({ vertexColors: true, flatShading: true, roughness: 0.95 }));
  m.position.set(0, h / 2, CFG.wallZ - d / 2);
  m.castShadow = m.receiveShadow = true;
  return m;
}
const wall = cliff();
stage.add(wall);
const rockMat = new T.MeshStandardMaterial({ color: ROCK[1], flatShading: true, roughness: 0.95 });
const chipGeo = new T.IcosahedronGeometry(0.05, 0);
const scarGeo = new T.PlaneGeometry(0.07, 0.26);

/* ---------- the climber, a talon in each hand ---------- */
const body = S.makePlayer();
body.obj.rotation.order = 'YXZ'; /* yaw to the wall, then lean back off it */
stage.add(body.obj);
const rise = K.inPlace(body, 'Climb', 'ClimbInPlace', Math.PI) * CFG.climbRate;
K.withRoot(body, 'Mantle', 'MantleRoot');
/* Each talon is fitted at the top of its own hand's reach, the pick level into the rock and the
   shaft upright: the ladder clip grips with the palms facing each other, so no hand axis points
   at the wall. The body leans back off the face as it will while climbing. */
const climbDur = body.actions.ClimbInPlace.getClip().duration;
body.obj.rotation.set(-CFG.lean, 0, 0);
function reachTop(side) {
  let best = { y: -1, t: 0 };
  for (let i = 0; i < CFG.samples; i++) {
    const t = climbDur * i / CFG.samples;
    K.pose(body, 'ClimbInPlace', t);
    const y = body.bone('mixamorig' + side + 'Hand').getWorldPosition(new T.Vector3()).y;
    if (y > best.y) best = { y, t };
  }
  return best;
}
const talons = ['Right', 'Left'].map(side => {
  const top = reachTop(side);
  const model = S.cloneDeep(models.ridge_talon.scene);
  const held = K.hold(body, model, { side, size: concept.holdSize, pose: () => K.pose(body, 'ClimbInPlace', top.t), forward: new T.Vector3(0, 0, 1), up: new T.Vector3(0, 1, 0), along: CFG.gripAlong });
  const edgeMat = K.matsOf(K.node(model, 'Edge'))[0];
  return { side, top, model, kick: held.kick, tip: K.node(model, 'Marker_Tip'), hand: held.hand, edgeMat, flare: 0, carry: 1, peak: 0, low: 0, rising: false };
});
const tipAt = t => t.tip.getWorldPosition(new T.Vector3());
const handY = t => body.obj.worldToLocal(t.hand.getWorldPosition(new T.Vector3())).y;

/* Measure the clips once, in the body's own frame, so the cliff and the clips agree: how far in
   front the picks bite at the top of a reach, how high the hands are there and at the start of
   the mantle, and where the feet end up after it. */
const measure = (() => {
  const bites = talons.map(t => { K.pose(body, 'ClimbInPlace', t.top.t); return tipAt(t).z; });
  body.obj.rotation.x = 0;
  K.pose(body, 'MantleRoot', 0);
  const mantleHand = talons[0].hand.getWorldPosition(new T.Vector3()).y;
  K.pose(body, 'MantleRoot', body.actions.MantleRoot.getClip().duration);
  const foot = body.bone('mixamorigRightFoot').getWorldPosition(new T.Vector3());
  K.pose(body, 'Idle', 0);
  const idleFoot = body.bone('mixamorigRightFoot').getWorldPosition(new T.Vector3()).y;
  body.rest();
  return {
    standoff: Math.min(...bites) - CFG.biteDepth,
    mantleLift: talons[0].top.y - mantleHand,
    ledge: foot.y - idleFoot,
    over: foot.z
  };
})();
/* the body's z while it hangs on the wall, and the heights where the climb hands over to the mantle */
const WALL_BODY_Z = CFG.wallZ + measure.standoff;
const CLIMB_TOP = CFG.wallHeight - measure.ledge - measure.mantleLift;
const BASE = new T.Vector3(0, 0, CFG.wallZ + CFG.startGap);

/* ---------- climber state ---------- */
const C = { state: 'equip', t: 0, want: false, bites: 0, vy: 0, glide: null, seated: false };
let scars = [];
const sfx = {
  bite() { S.noise(0.08, 2600, 1.4, 0.2); S.tone(1900, 900, 0.06, 'square', 0.035); S.tone(150, 60, 0.12, 'sine', 0.16); },
  equip() { for (let i = 0; i < 2; i++) { S.noise(0.16, 5000, 0.8, 0.08, 'highpass', i * 0.12); S.tone(600, 1500, 0.12, 'triangle', 0.05, i * 0.12); } S.tone(1500, 1500, 0.2, 'sine', 0.04, 0.3); },
  leap() { S.noise(0.3, 900, 0.6, 0.16); },
  mantle() { S.noise(0.5, 500, 0.5, 0.18, 'lowpass'); for (let i = 0; i < 5; i++) S.tone(rand(300, 600), 120, 0.08, 'square', 0.03, 0.1 + i * 0.07); },
  release() { S.tone(1200, 700, 0.1, 'triangle', 0.05); S.noise(0.4, 1400, 0.5, 0.1); },
  land() { S.noise(0.3, 300, 0.6, 0.3, 'lowpass'); S.tone(110, 50, 0.2, 'sine', 0.22); }
};
function setC(s) { C.state = s; C.t = 0; }
/* Move the body from where it is to `to` over `dur`, along an arc: the crossfade between two
   clips whose roots disagree happens over the same time, so the pose never pops. */
function glide(to, dur, arc = 0) { C.glide = { from: body.obj.position.clone(), to: to.clone(), t: 0, dur, arc }; }
function updateGlide(dt) {
  const g = C.glide;
  if (!g) return;
  g.t += dt;
  const k = clamp(g.t / g.dur), e = k * k * (3 - 2 * k);
  body.obj.position.lerpVectors(g.from, g.to, e).y += g.arc * Math.sin(Math.PI * k);
  if (k >= 1) C.glide = null;
}

function bite(t) {
  const p = tipAt(t);
  p.z = Math.max(p.z, CFG.wallZ);
  t.flare = 1;
  C.bites++;
  glow.burst(p, 16, { speed: 3.2, life: 0.35, size: 0.05, color: SPARK, drag: 3, g: 9 });
  glow.burst(p, 8, { speed: 1.4, life: 0.4, size: 0.08, color: GREEN, drag: 4 });
  mist.burst(p, 4, { speed: 0.6, life: 0.8, size: 0.14, grow: 1.6, alpha: 0.5, color: DUST, drag: 2, g: 1 });
  for (let i = 0; i < CFG.chips; i++) {
    const chip = new T.Mesh(chipGeo, rockMat);
    chip.position.copy(p).add(new T.Vector3(0, 0, 0.05));
    chip.scale.setScalar(rand(0.5, 1.2));
    chip.castShadow = true;
    S.addShard(chip, { v: new T.Vector3(rand(-1.2, 1.2), rand(0, 2), rand(1, 2.6)), spin: new T.Vector3(rand(-9, 9), rand(-9, 9), rand(-9, 9)), life: rand(0.9, 1.4) });
  }
  scar(p);
  S.shake(0.025);
  sfx.bite();
}
/* where a pick went in: a dark notch that lingers and a green afterglow that fades fast */
function scar(p) {
  const tilt = rand(-0.4, 0.4);
  const notch = new T.Mesh(scarGeo, new T.MeshBasicMaterial({ color: '#2a160d', transparent: true, depthWrite: false, polygonOffset: true, polygonOffsetFactor: -2 }));
  const burn = new T.Mesh(scarGeo, new T.MeshBasicMaterial({ color: GREEN, transparent: true, blending: T.AdditiveBlending, depthWrite: false, toneMapped: false }));
  [notch, burn].forEach((m, i) => { m.position.set(p.x, p.y, CFG.wallZ + CFG.scarOut + i * 0.01); m.rotation.z = tilt; stage.add(m); });
  burn.scale.setScalar(1.3);
  K.fade(notch, CFG.scarLife);
  K.fade(burn, CFG.glowLife);
  scars.push(notch, burn);
}
function clearScars() { scars.forEach(s => s.removeFromParent()); scars = []; }

/* ---------- moves ---------- */
function toBase() {
  C.glide = null;
  body.obj.position.copy(BASE);
  body.obj.rotation.set(0, FACE, 0);
  body.mixer.timeScale = 1;
  body.rest();
  body.play('Idle', 0);
  setC('ready');
}
function equip() { toBase(); C.bites = 0; setC('equip'); sfx.equip(); }
function leap() {
  if (C.state !== 'ready') return;
  setC('leap');
  body.play('Jump', 0.1, true);
  glide(new T.Vector3(0, 0, WALL_BODY_Z), CFG.leapTime, CFG.leapArc);
  mist.burst(new T.Vector3(BASE.x, 0.1, BASE.z), 8, { speed: 1.4, life: 0.7, size: 0.3, grow: 1.4, alpha: 0.5, color: DUST, drag: 3 });
  sfx.leap();
}
function grab() {
  setC('climb');
  C.seated = false;
  body.play('ClimbInPlace', CFG.grabFade);
  body.actions.ClimbInPlace.timeScale = CFG.climbRate;
}
function hang() { if (C.state === 'climb') { setC('hang'); body.actions.ClimbInPlace.timeScale = 0; } }
function resume() { if (C.state === 'hang') { setC('climb'); body.actions.ClimbInPlace.timeScale = CFG.climbRate; } }
function mantle() {
  setC('mantle');
  body.play('MantleRoot', CFG.mantleFade, true);
  glide(body.obj.position.clone().add(new T.Vector3(0, measure.mantleLift, 0)), CFG.mantleFade);
  const edge = new T.Vector3(0, CFG.wallHeight, CFG.wallZ);
  for (let i = 0; i < 5; i++) {
    const chip = new T.Mesh(chipGeo, rockMat);
    chip.position.copy(edge).add(new T.Vector3(rand(-0.6, 0.6), 0, 0.05));
    S.addShard(chip, { v: new T.Vector3(rand(-0.5, 0.5), rand(0, 1), rand(0.3, 1)), spin: new T.Vector3(rand(-6, 6), rand(-6, 6), rand(-6, 6)), life: 1.6 });
  }
  mist.burst(edge, 8, { speed: 0.8, life: 1, size: 0.25, grow: 1.5, alpha: 0.45, color: DUST, drag: 2 });
  sfx.mantle();
}
function stand() {
  setC('top');
  const at = body.obj.position.clone().addScaledVector(forward, measure.over + CFG.stepIn).add(new T.Vector3(0, measure.ledge, 0));
  body.play('Idle', CFG.standFade);
  glide(at, CFG.standFade);
}
function letGo() {
  if (C.state !== 'climb' && C.state !== 'hang') return;
  setC('drop');
  C.vy = 0;
  body.play('Float', 0.2);
  sfx.release();
  talons.forEach(t => { t.flare = 0.6; });
}
function land() {
  setC('land');
  body.obj.position.y = 0;
  body.play('Land', 0.1, true);
  K.ring(body.obj.position, 1.6, '#d9b38f');
  mist.burst(new T.Vector3(body.obj.position.x, 0.15, body.obj.position.z), 12, { speed: 2, life: 0.8, size: 0.35, grow: 1.5, alpha: 0.5, color: DUST, drag: 3 });
  S.shake(0.06);
  sfx.land();
}

function updateClimber(dt) {
  C.t += dt;
  updateGlide(dt);
  const s = C.state, p = body.obj.position;
  if (s === 'equip' && C.t >= CFG.equipTime) { setC('ready'); if (C.want) leap(); }
  if (s === 'ready' && C.want) leap();
  if (s === 'leap' && C.t >= CFG.leapTime * 0.6 && C.state === 'leap') grab();
  if (s === 'climb') {
    p.y += rise * dt;
    /* once the grab's crossfade is done the higher pick sets first; after that a pick bites
       when its hand turns down from the top of a reach, with margins so the hand's small
       wobbles do not count as reaches */
    if (!C.seated) {
      if (C.t >= CFG.grabFade) {
        C.seated = true;
        talons.forEach(t => { t.peak = t.low = handY(t); t.rising = false; });
        bite(handY(talons[0]) > handY(talons[1]) ? talons[0] : talons[1]);
      }
    } else talons.forEach(t => {
      const y = handY(t);
      if (t.rising) {
        t.peak = Math.max(t.peak, y);
        if (y < t.peak - CFG.reachDrop) { bite(t); t.rising = false; t.low = y; }
      } else {
        t.low = Math.min(t.low, y);
        if (y > t.low + CFG.reachRise) { t.rising = true; t.peak = y; }
      }
    });
    if (!C.want) hang();
    if (p.y >= CLIMB_TOP) mantle();
  }
  if (s === 'hang') {
    if (C.want) resume();
    if (Math.random() < dt * 3) { const t = talons[Math.floor(rand(0, 2))], tp = tipAt(t); mist.emit({ x: tp.x, y: tp.y, z: tp.z + 0.05, vy: -0.3, g: 3, life: 0.9, size: 0.05, alpha: 0.7, color: DUST }); }
  }
  if (s === 'mantle' && C.t >= body.actions.MantleRoot.getClip().duration) stand();
  if (s === 'drop') {
    C.vy -= CFG.dropGravity * dt;
    p.y += C.vy * dt;
    p.z += (BASE.z - p.z) * Math.min(1, dt * 1.5);
    if (p.y <= 0) land();
  }
  if (s === 'land' && C.t >= CFG.landTime) { body.play('Idle', 0.4); setC('ready'); }
  const lean = C.state === 'leap' || C.state === 'climb' || C.state === 'hang' ? CFG.lean : 0;
  body.obj.rotation.x += (-lean - body.obj.rotation.x) * Math.min(1, dt * CFG.leanRate);
}
function updateTalons(dt) {
  const eq = C.state === 'equip' ? clamp(C.t / CFG.equipTime) : 1;
  const climbing = C.state === 'climb' || C.state === 'hang';
  /* fitted for the wall; on the ground each talon rolls about its pick so the shaft stands up in the fist */
  const carrying = !(climbing || C.state === 'leap' || C.state === 'mantle');
  talons.forEach((t, i) => {
    const side = i ? -1 : 1;
    t.flare = Math.max(0, t.flare - dt * CFG.flareDecay);
    t.carry += ((carrying ? 1 : 0) - t.carry) * Math.min(1, dt * CFG.carryRate);
    const k = clamp(eq * 1.25 - i * 0.25);
    t.kick.scale.setScalar(Math.max(0.001, outBack(k)));
    t.kick.rotation.z = side * ((k - 1) * 3 + t.carry * CFG.carryRoll);
    const idle = 1.4 + 0.5 * Math.sin(performance.now() / 380 + i * 2);
    t.edgeMat.emissiveIntensity = (C.state === 'equip' ? 6 * k * (1 - k) * 4 + idle * k : climbing ? 2.6 : idle) + t.flare * 7;
    if (C.state === 'equip' && Math.random() < dt * 30 * (1 - k)) {
      const tp = tipAt(t);
      glow.emit({ x: tp.x, y: tp.y, z: tp.z, vx: rand(-0.5, 0.5), vy: rand(-0.2, 0.6), vz: rand(-0.5, 0.5), life: 0.4, size: 0.04, color: GREEN });
    }
  });
}

/* The camera rises with the climber; moving target and camera together keeps the viewer's orbit. */
function follow(dt) {
  const want = Math.max(CFG.viewAbove, body.obj.position.y + CFG.viewAbove);
  const dy = (want - controls.target.y) * Math.min(1, dt * CFG.followRate);
  controls.target.y += dy;
  camera.position.y += dy;
}

/* ---------- scripted demos ---------- */
const script = K.timeline(), run = script.run;
function onWall(y, state) {
  toBase();
  body.obj.position.set(0, y, WALL_BODY_Z);
  body.obj.rotation.x = -CFG.lean;
  grab();
  body.play('ClimbInPlace', 0);
  if (state === 'hang') hang();
}
const demos = {
  equip() { C.want = false; run([]); clearScars(); equip(); },
  leap() { C.want = true; clearScars(); toBase(); run([[1.4, () => { C.want = false; }]]); },
  climb() { C.want = true; run([]); onWall(0.6, 'climb'); },
  hang() { C.want = false; run([]); onWall(1.8, 'hang'); },
  mantle() { C.want = true; run([]); onWall(CLIMB_TOP - 0.5, 'climb'); },
  drop() { C.want = false; run([[0.6, letGo]]); onWall(2.2, 'hang'); },
  sequence() {
    C.want = false; clearScars(); equip();
    run([[1.1, () => { C.want = true; }], [3.4, () => { C.want = false; }], [4.6, () => { C.want = true; }]]);
  }
};
const live = s => () => C.state === s;

frame(new T.Vector3(0, CFG.viewAbove, CFG.wallZ + 0.8), 2.6, new T.Vector3(0.9, 0.15, 1));
demos.sequence();

return {
  hint: 'Drag to orbit, scroll to zoom. Hold Space to climb, let go to hang.',
  groups: [
    { title: 'Use it', buttons: [
      { label: 'Hold to climb', sub: 'release to hang', press() { C.want = true; }, release() { C.want = false; } },
      { label: 'Play the full sequence', sub: 'leap, climb, hang, mantle', run: demos.sequence },
      { label: 'Let go', sub: 'drop off the wall', run: letGo },
      { label: 'Back to the foot', sub: 'start again', run: () => { C.want = false; run([]); clearScars(); toBase(); } }
    ] },
    { title: 'Climber states', buttons: [
      { label: 'Equip', sub: 'talons flip out, edges light', run: demos.equip, live: live('equip') },
      { label: 'Leap + first bite', sub: 'jump onto the face', run: demos.leap, live: live('leap') },
      { label: 'Climb', sub: 'each pick bites at the top of its reach', run: demos.climb, live: live('climb') },
      { label: 'Hang', sub: 'both picks set, grit trickles', run: demos.hang, live: live('hang') },
      { label: 'Mantle', sub: 'over the top, edge crumbles', run: demos.mantle, live: () => C.state === 'mantle' || C.state === 'top' },
      { label: 'Let go', sub: 'fall and land', run: demos.drop, live: () => C.state === 'drop' || C.state === 'land' }
    ] }
  ].map(g => ({ title: g.title, buttons: g.buttons.map(b => Object.assign({}, b, { run: b.run || (() => {}) })) })),
  press() { C.want = true; if (C.state === 'top') toBase(); },
  release() { C.want = false; },
  update(dt) {
    script.update(dt);
    body.mixer.update(dt);
    updateClimber(dt);
    updateTalons(dt);
    follow(dt);
  },
  hud() {
    const st = { equip: 'Equipping', ready: 'Ready', leap: 'Leaping', climb: 'Climbing', hang: 'Hanging', mantle: 'Mantling', top: 'On top', drop: 'Falling', land: 'Landing' }[C.state];
    const height = C.state === 'top' ? CFG.wallHeight : Math.max(0, body.obj.position.y);
    return ['Ridge Talons <b>' + S.esc(st) + '</b>', 'Height <b>' + height.toFixed(1) + ' m</b>', 'Bites <b>' + C.bites + '</b>'];
  }
};
});
})();

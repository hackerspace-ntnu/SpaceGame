/* Scene kit: what several "In action" scenes share. Holding a model in a hand, turning a body to
   face something, ground rings, breaking a mesh into shards, fading things out, a demo timeline,
   tinting a body, and in-place variants of clips that climb. Loaded after showcase.js. */
(function () {
'use strict';
const T = THREE, S = Showcase;
const v1 = new T.Vector3(), v2 = new T.Vector3(), v3 = new T.Vector3();
const K = {};
S.kit = K;

K.matsOf = root => { const out = []; root.traverse(o => { if (o.isMesh) out.push(...[].concat(o.material)); }); return out; };
K.node = (root, key) => { let f = null; root.traverse(o => { if (!f && o.name.includes(key)) f = o; }); return f; };

/* Mount `model` in a hand: hand bone -> mount (fit) -> kick (for the scene to animate) -> model.
   The fit is taken once, in a fitting `pose`: a clip name (its pose after 0.4 s), a function that
   poses the body (say, K.pose at the top of a climbing reach), or none.
   `forward` is where the model's front (glTF -Z, Blender +Y) points and `up` where its top
   (glTF +Y, Blender +Z) points in that pose: a world direction (Vector3), or one of 'forearm'
   (elbow to fingers), 'palm' (out of the palm), 'knuckles' (pinky toward index), 'world'
   (straight up), any of them reversed by a leading '-'. A gun: forward 'forearm', up 'world'.
   `size` is the model's longest side once held; `along` slides the grip from the wrist toward
   the knuckles; `lift` moves it along the model's up, in the model's own metres. */
K.hold = (body, model, opts) => {
  const o = Object.assign({ side: 'Right', size: 0.9, pose: null, forward: 'forearm', up: 'world', along: 0.55, lift: 0 }, opts);
  const bone = n => body.bone('mixamorig' + o.side + n);
  const at = n => bone(n).getWorldPosition(new T.Vector3());
  const hand = bone('Hand');
  const mount = new T.Group(), kick = new T.Group();
  mount.add(kick);
  kick.add(model);
  hand.add(mount);
  const dims = new T.Box3().setFromObject(model).getSize(new T.Vector3());
  const length = Math.max(dims.x, dims.y, dims.z);
  let restore = null;
  if (typeof o.pose === 'function') { o.pose(); restore = () => body.rest(); }
  else {
    const clip = o.pose ? body.play(o.pose, 0) : null;
    body.mixer.update(0.4);
    if (clip) restore = () => { clip.stop(); body.play('Idle', 0); };
  }
  body.obj.updateMatrixWorld(true);
  const handP = at('Hand');
  const forearm = handP.clone().sub(at('ForeArm')).normalize();
  const knuckles = at('HandIndex1').sub(at('HandPinky1')).normalize();
  const palm = o.side === 'Right' ? knuckles.clone().cross(forearm) : forearm.clone().cross(knuckles);
  const axes = { forearm, knuckles, palm: palm.normalize(), world: new T.Vector3(0, 1, 0) };
  const axis = a => a.isVector3 ? a.clone().normalize() : a[0] === '-' ? axes[a.slice(1)].clone().negate() : axes[a].clone();
  const z = axis(o.forward).negate();
  const x = axis(o.up).cross(z).normalize(), y = z.clone().cross(x);
  const worldQ = new T.Quaternion().setFromRotationMatrix(new T.Matrix4().makeBasis(x, y, z));
  const handQ = hand.getWorldQuaternion(new T.Quaternion()), handS = hand.getWorldScale(new T.Vector3());
  const scale = o.size / length;
  mount.quaternion.copy(handQ.invert().multiply(worldQ));
  mount.scale.setScalar(scale / handS.x);
  const grip = handP.clone().lerp(at('HandMiddle1'), o.along).addScaledVector(y, o.lift * scale);
  mount.position.copy(hand.worldToLocal(grip));
  if (restore) restore();
  return { mount, kick, scale, hand };
};

/* Put a body in one clip's pose at time t, alone, so a scene can measure it (where the hands are
   at the start of a mantle, how far forward they reach on a climb). Call body.rest() after. */
K.pose = (body, name, t) => {
  body.rest();
  const a = body.actions[name];
  a.reset().play();
  a.time = t;
  body.mixer.update(0);
  body.obj.updateMatrixWorld(true);
};

/* Turn a body about Y toward a point, eased, with an extra yaw (the side-on aim stance). */
K.face = (body, at, extraYaw, dt, rate = 8) => {
  const d = at.clone().sub(body.obj.position);
  const want = Math.atan2(d.x, d.z) + extraYaw;
  let diff = want - body.obj.rotation.y;
  diff = Math.atan2(Math.sin(diff), Math.cos(diff));
  body.obj.rotation.y += diff * Math.min(1, dt * rate);
};

/* ---------- ground rings and fades, ticked by the core while the stage lives ---------- */
let rings = [], fading = [];
K.ring = (at, radius, color, life = 0.5, y = 0.06) => {
  const m = new T.Mesh(new T.RingGeometry(0.8, 1, 48), new T.MeshBasicMaterial({ color, transparent: true, opacity: 0.9, blending: T.AdditiveBlending, depthWrite: false, side: T.DoubleSide, toneMapped: false }));
  m.rotation.x = -Math.PI / 2;
  m.position.set(at.x, y, at.z);
  S.stage.add(m);
  rings.push({ m, age: 0, life, radius });
};
K.fade = (obj, life) => {
  const mats = K.matsOf(obj);
  mats.forEach(m => { m.transparent = true; m.userData.o0 ??= m.opacity; });
  fading.push({ obj, mats, age: 0, life });
};
S.addTicker({
  update(dt) {
    rings = rings.filter(r => {
      r.age += dt;
      const k = r.age / r.life;
      r.m.scale.setScalar(0.2 + r.radius * (1 - (1 - k) ** 3));
      r.m.material.opacity = 0.9 * (1 - k);
      if (k >= 1) { r.m.removeFromParent(); return false; }
      return true;
    });
    fading = fading.filter(f => {
      f.age += dt;
      f.mats.forEach(m => { m.opacity = m.userData.o0 * Math.max(0, 1 - f.age / f.life); });
      if (f.age >= f.life) { f.obj.removeFromParent(); return false; }
      return true;
    });
  },
  clear() { rings = []; fading = []; }
});

/* Break a mesh into flying chunks by grouping its triangles around random directions. */
K.shatter = (mesh, pieces, speed, opacity = 0.85) => {
  mesh.updateMatrixWorld(true);
  const g = mesh.geometry.index ? mesh.geometry.toNonIndexed() : mesh.geometry;
  const pos = g.attributes.position, centre = new T.Box3().setFromBufferAttribute(pos).getCenter(new T.Vector3());
  const dirs = Array.from({ length: pieces }, () => new T.Vector3(S.rand(-1, 1), S.rand(-1, 1), S.rand(-1, 1)).normalize());
  const buckets = dirs.map(() => []);
  for (let i = 0; i < pos.count; i += 3) {
    const c = v1.fromBufferAttribute(pos, i).add(v2.fromBufferAttribute(pos, i + 1)).add(v3.fromBufferAttribute(pos, i + 2)).divideScalar(3);
    const dir = c.clone().sub(centre).normalize();
    let best = 0, bd = -2;
    dirs.forEach((d, k) => { const dot = d.dot(dir); if (dot > bd) { bd = dot; best = k; } });
    buckets[best].push(i);
  }
  const mat = [].concat(mesh.material)[0].clone();
  mat.opacity = Math.min(opacity, mat.opacity + 0.3);
  const worldQ = mesh.getWorldQuaternion(new T.Quaternion()), worldS = mesh.getWorldScale(new T.Vector3());
  buckets.forEach((tris, k) => {
    if (!tris.length) return;
    const arr = [], mid = new T.Vector3();
    tris.forEach(i => { for (let j = 0; j < 3; j++) { v1.fromBufferAttribute(pos, i + j); arr.push(v1.x, v1.y, v1.z); mid.add(v1); } });
    mid.divideScalar(tris.length * 3);
    for (let i = 0; i < arr.length; i += 3) { arr[i] -= mid.x; arr[i + 1] -= mid.y; arr[i + 2] -= mid.z; }
    const geo = new T.BufferGeometry();
    geo.setAttribute('position', new T.Float32BufferAttribute(arr, 3));
    geo.computeVertexNormals();
    const piece = new T.Mesh(geo, mat);
    piece.castShadow = true;
    piece.quaternion.copy(worldQ);
    piece.scale.copy(worldS);
    piece.position.copy(mesh.localToWorld(mid.clone()));
    const out = dirs[k].clone().applyQuaternion(worldQ);
    S.addShard(piece, { v: out.multiplyScalar(S.rand(speed * 0.55, speed)).add(new T.Vector3(0, S.rand(2, 5), 0)), spin: new T.Vector3(S.rand(-8, 8), S.rand(-8, 8), S.rand(-8, 8)), life: S.rand(1.2, 1.9) });
  });
};

/* A demo's script: [[delay, fn], ...] from now. `run` replaces what was queued, `then` adds. */
K.timeline = () => {
  let clock = 0, queue = [];
  const at = steps => steps.map(([d, fn]) => ({ at: clock + d, fn }));
  return {
    run(steps) { queue = at(steps); },
    then(steps) { queue.push(...at(steps)); },
    update(dt) {
      clock += dt;
      const due = queue.filter(q => clock >= q.at);
      queue = queue.filter(q => clock < q.at);
      due.forEach(q => q.fn());
    }
  };
};

/* Recolour a body that owns its materials: lerp toward `color` by k, with an optional glow. */
K.tinter = body => {
  const mats = body.materials().map(m => ({ m, color: m.color.clone(), emissive: m.emissive.clone(), ei: m.emissiveIntensity }));
  return {
    apply(color, k, glow = null, glowK = 0) {
      for (const o of mats) {
        o.m.color.copy(o.color).lerp(color, k);
        if (glow) { o.m.emissive.copy(glow); o.m.emissiveIntensity = glowK; }
        else { o.m.emissive.copy(o.emissive); o.m.emissiveIntensity = o.ei; }
      }
    }
  };
};

/* A move that should travel (a mantle onto a ledge): `name` is `src` with its full forward and
   upward root motion and only the sideways drift pinned. The scene bakes the travel into the
   body's position when it ends. */
K.withRoot = (body, src, name) => {
  const clip = S.assets.rawClips.find(c => c.name === src).clone();
  const tr = clip.tracks.find(t => /Hips\.position$/.test(t.name)), v = tr.values;
  for (let i = 0; i < v.length; i += 3) v[i] = v[0];
  body.useClip(name, clip);
};

/* A clip that climbs (ladder, wall) moves the hips up each loop and snaps back at the wrap, and
   may start off to one side. This makes `name`, a copy of `src` with the hips pinned over the
   idle stance and turned `turn` radians about the up axis (the ladder clip faces backward), and
   returns how fast the original rose in body metres per second, so the scene moves the body
   itself, without a snap. Rise and turn go through the hips' parent, whose axes are not the
   world's (in this rig, up is -z). */
K.inPlace = (body, src, name, turn = 0) => {
  const clip = S.assets.clips.find(c => c.name === src).clone();
  const raw = S.assets.rawClips.find(c => c.name === src);
  const stance = S.assets.rawClips.find(c => c.name === 'Idle');
  const hips = tr => /Hips\.position$/.test(tr.name);
  const tr = clip.tracks.find(hips), v = tr.values;
  const rv = raw.tracks.find(hips).values, sv = stance.tracks.find(hips).values;
  for (let i = 0; i < v.length; i += 3) { v[i] = sv[0]; v[i + 1] = sv[1]; v[i + 2] = rv[2]; }
  body.obj.updateMatrixWorld(true);
  const toBody = new T.Matrix3().setFromMatrix4(body.bone('mixamorigHips').parent.matrixWorld);
  const travel = new T.Vector3(0, 0, rv[rv.length - 1] - rv[2]).applyMatrix3(toBody);
  if (turn) {
    const up = new T.Vector3(0, 1, 0).applyMatrix3(toBody.clone().invert()).normalize();
    const r = new T.Quaternion().setFromAxisAngle(up, turn), q = new T.Quaternion();
    const qv = clip.tracks.find(t => /Hips\.quaternion$/.test(t.name)).values;
    for (let i = 0; i < qv.length; i += 4) q.fromArray(qv, i).premultiply(r).toArray(qv, i);
  }
  body.useClip(name, clip);
  return travel.y / body.obj.getWorldScale(new T.Vector3()).y / clip.duration;
};
})();

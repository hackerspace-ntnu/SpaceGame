---
system: ModelShowcase
layer: pipeline
summary: A browser gallery of concept models built headless in Blender, shown in action on the real player
paths:
  - tools/model_showcase
symptoms:
  - "the showcase coils, vials or crystal do not glow although their material is Mat_Emissive_*"
  - "palette glass renders near-black in the showcase but clear in Blender"
  - "the shooter charges with the gun at its hip or pointing at the camera, not the target"
  - "the freeze bubble is dull grey on its own tab but icy in the action scene"
  - "the GLBs are missing from the published artifact: publish_files refuses .glb"
  - "a held model is buried in the wall or points back at the body during the climb"
  - "the climbing body rises, then snaps back down at the end of every loop"
  - "the cliff (any vertex-coloured mesh) looks washed out next to the palette models"
  - "a shot leaves from the hip although the arm then raises to aim"
  - "a held item is invisible on the forearm: it is inside the suit sleeve"
reads_with: [ArtPipeline, Artifacts]
updated: 2026-12-09
---

# Model Showcase

A place to look at models that *could* go into the game before any of them does. Each concept is
built by a Blender script out of the shipped palette, exported as GLB, and shown in a three.js page
twice over: an **In action** scene that plays every state of the item on the game's own astronaut,
and a turntable tab per model with wireframe and triangle counts.

**Nothing here ships.** No file under `tools/model_showcase` is read by Unity. A concept that is
adopted moves its `.blend` into the library and goes through [ArtPipeline.md](ArtPipeline.md) like
any other model; its build script is deleted then, as the library's generators were.

## Model

| Part | File | Does |
| --- | --- | --- |
| Paths | [showcase_paths.py](tools/model_showcase/showcase_paths.py) | `REPO_ROOT`, `LIBRARY` (`_Source~`), `SITE_MODELS`, `CONCEPTS` |
| Concept lifecycle | [conceptlib.py](tools/model_showcase/conceptlib.py) | `begin()` resets the file; `marker()` adds a named empty (kept as a glTF node); `crystal()` builds a faceted ice spike; `sweep()` lofts sections along a path (blades, bands); `proposed_material()` makes a colour the palette lacks, flagged `palette_proposal`; `finish(name)` saves `concepts/<name>.blend`, exports `site/models/<name>.glb` and lists the proposals |
| Concept builds | [concepts/build_*.py](tools/model_showcase/concepts) | One script per model. Geometry from `_buildlib`, materials **linked from `palette.blend`** |
| Player export | [export_player.py](tools/model_showcase/export_player.py) | Opens `astronaut.blend` read-only, imports the Mixamo FBX clips in `CLIPS` as NLA tracks, writes `astronaut.glb` (22 MB) |
| Gallery | [site/manifest.json](tools/model_showcase/site/manifest.json) | The player, and per concept: `scene`, `holdSize`, summary, models (`id`, `file`, `build`) |
| Core | [site/showcase.js](tools/model_showcase/site/showcase.js) | Stage, bloom, particles, shards, shake/flash/hitstop, sound, loading, tabs, turntable |
| Kit | [site/kit.js](tools/model_showcase/site/kit.js) | What several scenes share: `hold`, `pose`, `face`, `ring`, `fade`, `shatter`, `timeline`, `tinter`, `withRoot`, `inPlace` |
| Scenes | [site/scene-*.js](tools/model_showcase/site) | `Showcase.register(id, factory, looks)`: one In action view each — frost-lance, ridge-talons, levity-revolver, gyre, conductor-bracer |

A concept whose manifest `scene` is `"turntable"` needs no JavaScript: it gets model tabs only.

## Key types

- **`Showcase.register(id, factory, looks)`.** `factory(ctx)` builds the scene into `ctx.stage` and
  returns `{ groups, hint, update(dt, realDt), press, release, hud, dispose }`. `looks` maps a model
  id to a function that restyles a clone for that model's tab, so the tab shows the scene's look.
- **`prepare()`** (showcase.js) normalises every loaded GLB: shadows on; `Mat_Emissive_*` glow in
  their own colour; transmission off (alpha blending instead); transparent materials stop writing depth.
- **`K.hold(body, model, {side, size, pose, forward, up, along, lift})`** hangs a model under the hand
  bone → `mount` (the fit, taken once) → `kick` (for the scene to animate). `pose` is a clip name, a
  function that poses the body, or null; `forward`/`up` are world vectors or `'forearm'`, `'palm'`,
  `'knuckles'`, `'world'`, `-` reversing. `size` is the held model's longest side (`holdSize`).
- **`K.inPlace(body, src, name, turn)`** pins a climbing clip's hips over the idle stance, turns it,
  and returns the rise rate so the scene moves the body; **`K.withRoot`** keeps a mantle's travel.
- **Showcase extras:** `body.rest()` stops every action (before `K.pose`); `S.tag(world, {label,
  pips, bar})` labels a point; `S.floatText` raises damage numbers; `S.view` is `{camera, controls}`
  for camera checks scripted from the browser console. The stage has a PMREM env map for metals.

## Flows

**Build a concept model:**
`blender -b --python tools/model_showcase/concepts/build_<name>.py` → `concepts/<name>.blend` +
`site/models/<name>.glb`. Re-running overwrites both; the script is the source until adoption.

**Rebuild the player:** `blender -b Assets/Game/Art/Models/_Source~/models/characters/astronaut/astronaut.blend --python tools/model_showcase/export_player.py`.

**View locally:** `python -m http.server` in `tools/model_showcase/site`. The page fetches its
files, so `file://` does not work.

**Publish:** the artifact server refuses `.glb` as a page file. Publish the four text files,
declare the `assets` capability, `upload_asset` the GLBs, then publish a copy of `manifest.json`
whose `file` fields are the returned `/_blob/<id>` URLs. Keep the repo manifest on `models/…`.

## Multiplayer

N/A — a standalone web page; nothing runs in the game.

## Persistence

N/A — the page keeps no state. GLBs under `site/models/` are build output and git-ignored.

## Gotchas

- **`palette.blend`'s `Mat_Emissive_*` have emission strength 0 in Blender.** Unity lights them, so the
  glTF arrives with a black emissive. `prepare()` restores the glow by name; a scene that only sets
  `emissiveIntensity` on a material with black `emissive` changes nothing.
- **Palette glass (`Mat_Glass_*`) exports with transmission 1**, which three.js renders near-black
  here. `prepare()` turns transmission off; the alpha the material already has does the job.
- **Link palette materials after `begin()`.** `begin()` factory-resets the file, so materials linked
  earlier are freed: `ReferenceError: StructRNA of type Material has been removed`.
- **The game's aim clips point sideways.** `Point Right Level` raises the right arm to the
  character's right, not forward; there is no forward aim clip for this rig. The scene turns the
  shooter `aimTurn` (90°) side-on while aiming so the arm, and the barrel, line up on the target.
- **Root motion:** clips are stripped of Hips x/y only. The hips' parent space is not the world's
  (up is **-z** there), so rise and turn go through its matrix — `K.inPlace` does this.
- **The ladder clip faces backward and grips palms-in.** Use it with `turn` π, and fit a held model
  at the top of the reach with world vectors: a palm-relative fit buries the blade in the wall.
- **Vertex colours need `convertSRGBToLinear()`** (r147, legacy colour management); without it a
  vertex-coloured mesh looks washed out beside the palette.
- **Per-frame offsets scale with `dt`, from a stored base.** A bob added to the position every
  frame drifts; keep a `path` position and add the bob to it.
- **Fire only once the aim pose has risen.** Firing on the press frame sends the shot from the hip;
  raise first (`raiseTime`), and acknowledge the press at once with sound and the arm moving.
- **The suit sleeve is thick.** A forearm item sized to the bone sits inside it and only its glow
  pokes out; size it to clear the sleeve (Conductor's Bracer `holdSize` 0.39).
- **Additive effects vanish on the light stage.** Rune circles and tethers use normal blending in
  a saturated colour; keep additive for things seen against shadow or bloom.
- **The palette has no ice.** The freeze bubble ships palette glass and is re-dressed in JS
  (`dressBubble`, passed as the `frost_bubble` look); a real Unity version needs its own ice shader.
- **three.js is pinned to 0.147.0**, the last release with `examples/js` UMD builds; later versions
  are ES modules only, which this page's plain `<script>` tags cannot load.
- **A demo button must reset the weapon from any state.** A demo that charged while the gun was
  still recovering buffered the press and then dropped it, so "Charge + fire" did nothing.

## Extending

1. New concept → `concepts/build_<name>.py` using `conceptlib` + `_buildlib`, palette materials
   only, named empties for anything the scene must find (muzzle, grip). Build it and render-check it.
2. Add a manifest entry. `"scene": "turntable"` is enough to see the model.
3. For an In action view, add `site/scene-<id>.js` calling `Showcase.register`, and its `<script>`
   tag in `index.html` after `kit.js`. Use the kit before writing a helper; a helper a second scene
   needs moves into `kit.js`. Shape: a `CFG` of tunables, a state machine per actor, demo buttons
   that reset state, `live()` highlighting.
4. A new player clip → add it to `CLIPS` in `export_player.py` and rebuild the player GLB.

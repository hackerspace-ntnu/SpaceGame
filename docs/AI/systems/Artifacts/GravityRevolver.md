---
artifact: GravityRevolver
status: implemented
authority: Server
continuous: false
uses: [StatusEffects, Arena]
symptoms:
  - "a gravity bubble lands but the body never rises, or rises and never comes down"
  - "a player inside a gravity bubble takes no fall damage when it pops"
  - "shooting a floating player does no damage at all"
  - "two gravity revolvers keep a player in the air for the whole round"
updated: 2026-12-11
---

# Gravity Revolver

Read [../Artifacts.md](../Artifacts.md) first. Status rules: [StatusEffects.md](StatusEffects.md).
Called the Levity Revolver in the model showcase; renamed when it was built.

A six-shot arena revolver. Each round is a slow violet bubble. Whatever it touches is wrapped and
floated about 4.6 m up for ten seconds, then dropped. **The round deals no damage.** The drop does,
priced by the player's own fall table (about 32 raw from the full height).

## What it does

- **Hit a body** → `Floating` (10 s, never refreshed). The body rises over 2.6 s, bobs at the top,
  and falls when the bubble ends. A creature is helpless (`Suppresses`). A player keeps looking and
  shooting but cannot move, jump or dash.
- **The bubble takes the hits.** Damage to the body is soaked into the bubble (50). When the soak
  runs out the bubble bursts and the rest of that hit lands. A teammate can pop a friend down early
  and an enemy can drop them sooner, so the counterplay is shooting the bubble
  (GDC-L1-DESIGN-0002, GDC-L1-BAL-0004).
- **The last quarter flickers** (the stasis shader's `_FlickerBelow`): 2.5 s of warning before the
  drop (GDC-L1-UX-0003).
- **Hit anything else** → a violet splash, nothing more.

## Numbers

Gun and shot: [GravityRevolverBuilder.cs](Assets/Game/Editor/Items/MagazineGuns/GravityRevolverBuilder.cs).
Lift and soak: `FloatingStatus` (`bubbleHealth`, `Lift` struct) on every `StatusReceiver`.

| | |
| --- | --- |
| Magazine | 6 rounds, no trickle, 1.1 s reload once empty; drum turns one chamber per shot |
| Refire | 0.38 s |
| Shot | 16 m/s, 0.3 m radius, 2.6 s life (~42 m): slow enough to step out of |
| Lift | 4.6 m over 2.6 s, bob 0.18 m every 2.4 s |
| Arena weight | 3 |

## How it is built

**`MagazineGun`** ([MagazineGun.cs](Assets/Game/Scripts/Items/Artifacts/MagazineGun.cs)) is the shared
base for both arena guns:

- `OnRequestUse` (owner): refire gate, then `ShotMagazine.TryFire`. Aims from the muzzle at what the
  crosshair hits: `P` = muzzle, `R` = aim, `B` = shot or dry.
- `Use` (authority): refuses a dry press or one faster than half the refire, then launches the
  real `StraightShot`. `Present` (every machine): sound, muzzle burst, light, recoil kick, and a
  cosmetic shot on any machine that does not simulate the shooter.
- [ShotMagazine](Assets/Game/Scripts/Items/Artifacts/ShotMagazine.cs) is pure time functions
  (rounds, trickle, reload), so a peer mirrors it from presses alone.
- Glow: renderers in `glowParts`, slots drawn with `glowMaterial`, emission driven by property
  block. It breathes around 0.6 at rest, flares to 2.5 on a shot, and dims to 0.08 while reloading.

The revolver's own part ([GravityRevolverArtifact](Assets/Game/Scripts/Items/Artifacts/GravityRevolver/GravityRevolverArtifact.cs))
is the drum. [GravityShot](Assets/Game/Scripts/Items/Artifacts/GravityRevolver/GravityShot.cs) is a
`StraightShot` that wobbles. The status side:

- `FloatingStatus` adds `GravityBubbleShell` (the film: `Resources/Status/GravityBubble`, a sphere
  drawn with `GravityBubbleFilm.mat`, the stasis shader in violet) and `GravityLift`.
- `GravityLift` drives the body on whichever machine owns its motion: a player on their own machine
  (`SetFloating` + `CarriedBody.SuspendGravity`), a creature on the server (`RequestTow`), a prop by
  its Rigidbody.

Built by *Tools ▸ SpaceGame ▸ Items ▸ Build Gravity Revolver*.

## Multiplayer

- The flag is server-decided; the film and the lift are rebuilt on each machine from it.
- **The soak is billed where damage is decided** (`IDamageFilter`, added on `Decides` only).
- A player's lift runs on the owner, because player movement is owner-authoritative. A server-side
  push would be overwritten within a tick.

## Persistence

Rounds and reload in `ItemState`. `Floating` is not saved: a body saved mid-air loads on the ground.

## Gotchas

- **The burst clears from `OnTick`, not from inside the filter.** Clearing in `Filter` removes the
  filter from `HealthComponent`'s list mid-hit, and the next filter (the arena's damage scale) is
  skipped for the rest of that hit.
- **Fall damage is skipped while floating and taken on landing.** `PlayerMovement.SetFloating(true)`
  puts the player on the passenger branch (no gravity, no fall check). When the lift lets go the player
  falls normally and the landing is priced by impact speed.
- **The film's colour must stay below 1 per channel after flare**, or the additive shader clips it
  to pink-white. The same goes for `GravityRevolverGlow.mat`'s emission.
- **`useSound` stays empty on both guns.** `PlayUse` plays it on every press, dry clicks included;
  the report is `fireSound`, played in `Present` only for a real shot.

---
artifact: FrostLance
status: implemented
authority: Server
continuous: false
uses: [StatusEffects, Arena]
symptoms:
  - "frost lance bolts hit but nothing gets slower, or the third hit never freezes"
  - "a body in the frost lance's ice can be frozen again the moment it breaks out"
  - "the frozen body is held but no ice dome is drawn, and the console says No GameObject at Resources/Status/FrostBubble"
updated: 2026-12-11
---

# Frost Lance

Read [../Artifacts.md](../Artifacts.md) first. Status rules: [StatusEffects.md](StatusEffects.md).

An arena rifle that fires straight ice bolts. Each hit slows the target; the third locks them in a
dome of ice that any hit shatters. Pick it up off an arena weapon pad.

## What it does

| Hit on | Result |
| --- | --- |
| A free body | 8 damage, +1 `Chilled` stack (3 s, refreshed by each hit). Speed ×0.62 at one stack, ×0.32 at two |
| The third stack | `Chilled` is cleared, `IceLocked` applied: 3 s inside a dome, helpless, pose held (`BodyHold.TakeStanding`) |
| A locked body | 35 damage (`shatterDamage`), and the hit breaks the ice at once: shards, a crack |
| A body in its warm window | 8 damage, no chill. 2.4 s after the ice goes, thawed or shattered, nothing chills or locks it |
| Nothing | The bolt expires after 1.6 s (~60 m) with a frost puff |

**Tap-fire, not charge.** The showcase concept charged a shot on hold. That was dropped because
`EquipmentController` sends a release tick on unequip (`EndHold(send: true)` before `OnUnequipped`),
so a release could not be told from putting the gun away. Every press is one bolt.

## Numbers

All live in [FrostLanceBuilder.cs](Assets/Game/Editor/Items/MagazineGuns/FrostLanceBuilder.cs)
(gun, bolt), and in `ChilledStatus` / `IceLockedStatus` as serialized fields on every `StatusReceiver`.

| | |
| --- | --- |
| Magazine | 5 rounds; one back every 1.2 s after 1 s of rest; 1.8 s reload once empty |
| Refire | 0.22 s, gated owner-side and again on the server (half that) |
| Bolt | 38 m/s, 0.12 m radius sphere-cast, 1.6 s life |
| Arena weight | 3 in [NomadArenaWeapons.asset](Assets/Game/ScriptableObjects/Arena/NomadArenaWeapons.asset) |

## How it is built

- [FrostLanceArtifact](Assets/Game/Scripts/Items/Artifacts/FrostLance/FrostLanceArtifact.cs) is a
  `MagazineGun` (see [GravityRevolver.md](GravityRevolver.md) for the shared base). Its own part is
  the model: five vial cores that empty and refill with the magazine, a gauge, and a crystal that
  spins faster after each shot.
- [FrostBolt](Assets/Game/Scripts/Items/Artifacts/FrostLance/FrostBolt.cs) is a `StraightShot`.
  Every machine flies one; only the authority's copy (`!Cosmetic`) deals damage and applies status.
- The ice is `FrostBubbleShell` (a `StatusShell`). It is added by `IceLockedStatus.OnApplied` on every
  machine and loads `Resources/Status/FrostBubble`, `FrostShatter` and `FrostThaw`. It ends one of
  two ways, read off the condition: cleared with time left means shattered; run down means thawed.
- Built by *Tools ▸ SpaceGame ▸ Items ▸ Build Frost Lance*. That builds the prefab, the bolt, the
  three Resources prefabs, `FrostLanceGlow.mat`, `FrostBubbleIce.mat`, the item, the icon, the
  network registration and the arena entry. Re-running replaces the prefabs; do not hand-edit them.

## Multiplayer

- The owner sends the muzzle in `P` and the aim in `R`; `B` says shot or dry click.
- Status is server-decided and replicated through `StatusSet`. The dome, the slow and the hold are
  rebuilt on each machine from the flag. A player's slow is read by their own movement
  (`MoveSpeed.For`), which is owner-authoritative.

## Persistence

Rounds and a reload in progress are saved in the slot's `ItemState` (`ShotMagazine.Capture`).
Chill and ice are deliberately not saved, like every status.

## Gotchas

- **The lock must not chain.** `IceLocked` refuses a refresh, and for `warmSeconds` after it ends
  neither chill nor lock takes (`IceLockedStatus.IsWarm`). Without that, two lances keep a body
  frozen for good (GDC-L1-BAL-0004, GDC-L1-MP-0002). Pinned by `MagazineGunTests`.
- **The shatter is the hit's own damage.** `IceLockedStatus` is a `DamageWatchingStatus`, so the bolt
  only deals `shatterDamage`. Calling `Clear` from the bolt as well would be a second path.
- **Glow parts are slot-aware.** The lance's coils, crystal, gauge and vials carry
  `FrostLanceGlow.mat`. `MagazineGun` lights only the slots drawn with `glowMaterial`.

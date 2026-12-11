"""Export the in-game player (astronaut.blend) with a few Mixamo clips as a GLB for the showcase.

Run headless; the library file is opened and NEVER saved:

    blender -b Assets/Game/Art/Models/_Source~/models/characters/astronaut/astronaut.blend \
        --python tools/model_showcase/export_player.py

The astronaut carries no actions of its own. Its clips are the Mixamo FBX the game imports
(Assets/Game/Art/Animations/Player); they share the astronaut's rig (same `mixamorig:` bone names,
same 90-degree X rotation and 0.01 scale on the armature object), so each imported action plays on
`Armature.002` unchanged. Every clip becomes one NLA track, which the glTF exporter writes as one
named animation.
"""

import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from showcase_paths import REPO_ROOT, SITE_MODELS  # noqa: E402

ANIM_DIR = os.path.join(REPO_ROOT, "Assets", "Game", "Art", "Animations")
RIG = "Armature.002"

# showcase name -> Mixamo FBX under Assets/Game/Art/Animations
CLIPS = {
    "Idle": "Player/idle 1.fbx",
    "Aim": "Player/Point Right Level.fbx",
    "StrafeLeft": "Player/Left Strafe Walking.fbx",
    "StrafeRight": "Player/Right Strafe Walking.fbx",
    "Hit": "Humanoid/Reacting.fbx",
    "Stumble": "Humanoid/Stumble Backwards.fbx",
    "Climb": "Humanoid/Climbing Ladder.fbx",
    "Mantle": "Humanoid/Ledge Climb High.fbx",
    "Jump": "Player/jumping up.fbx",
    "Float": "Player/falling idle.fbx",
    "Land": "Player/Land Defualt.fbx",
}


def import_clip(name, fbx):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(ANIM_DIR, fbx))
    imported = [o for o in bpy.data.objects if o not in before]
    rig = next(o for o in imported if o.type == "ARMATURE")
    action = rig.animation_data.action
    action.name = name
    action.use_fake_user = True
    for o in imported:
        bpy.data.objects.remove(o, do_unlink=True)
    return action


def main():
    rig = bpy.data.objects[RIG]
    if rig.animation_data is None:
        rig.animation_data_create()
    for name, fbx in CLIPS.items():
        action = import_clip(name, fbx)
        track = rig.animation_data.nla_tracks.new()
        track.name = name
        strip = track.strips.new(name, int(action.frame_range[0]), action)
        strip.action_slot = action.slots[0]
        track.mute = True
    rig.animation_data.action = None

    os.makedirs(SITE_MODELS, exist_ok=True)
    out = os.path.join(SITE_MODELS, "astronaut.glb")
    bpy.ops.export_scene.gltf(
        filepath=out,
        export_format="GLB",
        export_animations=True,
        export_animation_mode="NLA_TRACKS",
        export_force_sampling=True,
        export_def_bones=True,
        export_yup=True,
        export_apply=False,
    )
    print("Wrote %s (%d KB)" % (out, os.path.getsize(out) // 1024))


main()

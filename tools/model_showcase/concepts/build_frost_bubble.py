"""Frost bubble: the ice shell a frozen player is locked inside. Concept for the model showcase.

    blender -b --python tools/model_showcase/concepts/build_frost_bubble.py

Sized to the in-game player, measured off astronaut.blend: 2.98 m tall to the top of the helmet,
arms reaching about 1.0 m forward in the aim pose. Origin on the ground at the player's feet.

    Mesh_FrostBubble_Shell     faceted ice shell; the showcase cracks it and breaks it into shards
    Mesh_FrostBubble_Crystals  crystal clusters grown around the base and on the crown
    Mesh_FrostBubble_Rime      flat frost star on the ground
"""

import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from conceptlib import _buildlib, begin, crystal, finish  # noqa: E402

Part = _buildlib.Part
PALETTE = ["Mat_Glass_Dew_Clear", "Mat_Paint_White_Arctic"]
GLASS, FROST = range(2)

PLAYER_HEIGHT = 2.98
SHELL_RADIUS = 1.25          # clears the aim pose's forward reach
SHELL_HEIGHT = PLAYER_HEIGHT + 0.45
SHELL_THICKNESS = 0.06
SEED = 7


def shell(coll, mats, rng):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
    for v in bm.verts:
        v.co *= 1.0 + rng.uniform(-0.05, 0.05)
    bmesh.ops.scale(bm, vec=(SHELL_RADIUS, SHELL_RADIUS, SHELL_HEIGHT / 2), verts=bm.verts)
    bmesh.ops.translate(bm, vec=(0, 0, SHELL_HEIGHT / 2 - 0.08), verts=bm.verts)
    for f in bm.faces:
        f.smooth = False
    mesh = bpy.data.meshes.new("Mesh_FrostBubble_Shell")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mats[GLASS])
    obj = bpy.data.objects.new("Mesh_FrostBubble_Shell", mesh)
    coll.objects.link(obj)
    solid = obj.modifiers.new("Thickness", 'SOLIDIFY')
    solid.thickness = SHELL_THICKNESS
    solid.offset = -1.0
    return obj


def crystals(coll, mats, rng):
    part = Part(mats)
    count = 18
    for i in range(count):
        a = 2 * math.pi * (i + rng.uniform(-0.3, 0.3)) / count
        r = SHELL_RADIUS * rng.uniform(0.92, 1.08)
        base = (math.cos(a) * r, math.sin(a) * r, -0.05)
        tilt = math.radians(rng.uniform(18, 42))
        rot = Matrix.Rotation(a, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'Y')
        length = rng.uniform(0.3, 0.95)
        crystal(part, base, rng.uniform(0.09, 0.18), length, length * 0.45, rot,
                GLASS if i % 3 else FROST)
    for i in range(5):
        a = 2 * math.pi * i / 5 + rng.uniform(-0.2, 0.2)
        base = (math.cos(a) * 0.32, math.sin(a) * 0.32, SHELL_HEIGHT - 0.22)
        rot = Matrix.Rotation(a, 4, 'Z') @ Matrix.Rotation(math.radians(rng.uniform(20, 35)), 4, 'Y')
        length = rng.uniform(0.12, 0.28)
        crystal(part, base, rng.uniform(0.05, 0.08), length, length * 0.5, rot, GLASS)
    return part.finish("Mesh_FrostBubble_Crystals", coll)


def rime(coll, mats, rng):
    part = Part(mats)
    points = 28
    star = []
    for i in range(points):
        a = 2 * math.pi * i / points
        r = (1.95 if i % 2 else 1.35) * rng.uniform(0.85, 1.1)
        star.append((math.cos(a) * r, math.sin(a) * r))
    part.prism(star, 0.012, axis='Z', mat=FROST, offset=(0, 0, 0.006))
    return part.finish("Mesh_FrostBubble_Rime", coll)


def main():
    begin()
    mats = _buildlib.link_materials(PALETTE)
    rng = random.Random(SEED)
    coll = _buildlib.collection("Coll_FrostBubble")
    shell(coll, mats, rng)
    crystals(coll, mats, rng)
    rime(coll, mats, rng)
    finish("frost_bubble")


main()

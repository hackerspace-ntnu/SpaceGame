"""Levity bubble: the soap-film sphere the Levity Revolver wraps a player in. Concept for the showcase.

    blender -b --python tools/model_showcase/concepts/build_levity_bubble.py

Sized to hold the game's 2.98 m astronaut, origin at its centre. The film is a single shell with a
few soft lobes so it never reads as a perfect sphere; its colour and wobble are a shader's job, so
the showcase dresses it (the palette has no iridescent film) and Unity will need its own.
"""

import math
import os
import random
import sys

import bmesh
import bpy

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from conceptlib import _buildlib, begin, finish  # noqa: E402

PALETTE = ["Mat_Glass_Dew_Clear"]
RADIUS = 1.75           # holds the 2.98 m astronaut with a hand's width to spare
LOBES = 0.06            # how far the soft lobes push out, as a fraction of the radius
SEED = 11


def shell(coll, mats):
    rng = random.Random(SEED)
    phase = [rng.uniform(0, 2 * math.pi) for _ in range(3)]
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=4, radius=1.0)
    for v in bm.verts:
        d = v.co.normalized()
        lobe = (math.sin(3 * d.x + phase[0]) * math.sin(2 * d.y + phase[1]) * math.cos(3 * d.z + phase[2]))
        v.co = d * RADIUS * (1 + LOBES * lobe)
    for f in bm.faces:
        f.smooth = True
    mesh = bpy.data.meshes.new("Mesh_LevityBubble_Film")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mats[0])
    obj = bpy.data.objects.new("Mesh_LevityBubble_Film", mesh)
    coll.objects.link(obj)
    return obj


def main():
    begin()
    mats = _buildlib.link_materials(PALETTE)
    coll = _buildlib.collection("Coll_LevityBubble")
    shell(coll, mats)
    finish("levity_bubble")


main()

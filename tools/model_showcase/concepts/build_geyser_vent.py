"""Geyser vent: an arena hazard the Conductor's Bracer can wake. Concept for the model showcase.

    blender -b --python tools/model_showcase/concepts/build_geyser_vent.py

A low rock mound with a pale sinter crater, set into the desert floor. Origin on the ground at the
vent's centre, +Z up. The eruption itself is an effect, not geometry.

    Mesh_Geyser_Mound   the rock slope
    Mesh_Geyser_Crust   sinter crater lip, terraces and sulfur crystals
    Mesh_Geyser_Throat  the dark hole, darkened further by the showcase while it rumbles
    Marker_Vent         where the column leaves the ground
"""

import math
import os
import random
import sys

import bmesh
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from conceptlib import _buildlib, begin, crystal, finish, marker  # noqa: E402

Part = _buildlib.Part
ROCK, BASALT, CRUST, SULFUR, HOLE = range(5)
PALETTE = ["Mat_Stone_Redrock_Umber", "Mat_Stone_Basalt_Charcoal", "Mat_Stone_Limestone_Chalk",
           "Mat_Stone_Pastel_Butter", "Mat_Neutral_Black_Matte"]
MATS = []   # linked in main(), after begin() has reset the file

SIDES = 16
SEED = 21
# (height, radius) round the mound, from the foot up the slope, over the lip and into the crater
SLOPE = [(0.0, 1.40), (0.07, 1.24), (0.16, 1.04), (0.27, 0.84), (0.38, 0.65), (0.50, 0.46)]
CRATER = [(0.50, 0.46), (0.54, 0.38), (0.44, 0.29), (0.20, 0.24)]
THROAT_Z = 0.21


def slope_height(dist):
    """Height of the mound's surface `dist` from the vent, read off the slope profile."""
    for (z0, r0), (z1, r1) in zip(SLOPE, SLOPE[1:]):
        if r1 <= dist <= r0:
            return z0 + (z1 - z0) * (r0 - dist) / (r0 - r1)
    return 0.0 if dist > SLOPE[0][1] else SLOPE[-1][0]


def rough_ring(rng, radius, wobble):
    return [(radius * (1 + rng.uniform(-wobble, wobble)) * math.cos(2 * math.pi * i / SIDES),
             radius * (1 + rng.uniform(-wobble, wobble)) * math.sin(2 * math.pi * i / SIDES))
            for i in range(SIDES)]


def mound(coll, rng):
    rings = [rough_ring(rng, r, 0.08) for _, r in SLOPE[:-1]] + [rough_ring(rng, SLOPE[-1][1], 0.04)]
    part = Part(MATS)
    faces = part.loft([(z, ring) for (z, _), ring in zip(SLOPE, rings)], axis='Z', mat=ROCK, cap=False)
    part.shade(faces, smooth=False)
    part.finish("Mesh_Geyser_Mound", coll)
    return rings[-1]


def boulder(part, rng, centre, size, mat):
    bm2 = bmesh.new()
    bmesh.ops.create_icosphere(bm2, subdivisions=1, radius=1.0)
    for v in bm2.verts:
        v.co *= rng.uniform(0.8, 1.15)
    m = (Matrix.Translation(Vector(centre)) @ Matrix.Rotation(rng.uniform(0, 6.3), 4, 'Z')
         @ Matrix.Diagonal(Vector(size)).to_4x4())
    bmesh.ops.transform(bm2, matrix=m, verts=bm2.verts)
    part.shade(part._absorb(bm2, mat), smooth=False)


def crust(coll, rng, lip):
    part = Part(MATS)
    # the lip continues the slope's top ring, so the two meshes meet without a seam
    rings = [lip] + [rough_ring(rng, r, 0.05) for _, r in CRATER[1:]]
    faces = part.loft([(z, ring) for (z, _), ring in zip(CRATER, rings)], axis='Z', mat=CRUST, cap=False)
    part.shade(faces, smooth=False)
    # sinter terraces stepping down the slope on one side, where the overflow runs
    for k in range(5):
        a = rng.uniform(-0.5, 0.5)
        dist = 0.62 + 0.2 * k
        outline = rough_ring(rng, rng.uniform(0.16, 0.24), 0.2)
        z = slope_height(dist) + 0.012
        part.prism([(u * 1.5, v) for u, v in outline], 0.035, axis='Z', mat=CRUST,
                   offset=(dist * math.cos(a), dist * math.sin(a), z))
    # sulfur crystals crusting the lip
    for k in range(9):
        a = 2 * math.pi * k / 9 + rng.uniform(-0.2, 0.2)
        base = Vector((0.40 * math.cos(a), 0.40 * math.sin(a), 0.50))
        lean = Vector((math.cos(a), math.sin(a), 2.2)).normalized()
        rot = Vector((0, 0, 1)).rotation_difference(lean).to_matrix().to_4x4()
        crystal(part, base, rng.uniform(0.04, 0.06), rng.uniform(0.05, 0.1), 0.07, rot, SULFUR, sides=5)
    for k in range(7):
        a = 2 * math.pi * k / 7 + rng.uniform(-0.3, 0.3)
        d = rng.uniform(1.25, 1.75)
        s = rng.uniform(0.16, 0.32)
        boulder(part, rng, (d * math.cos(a), d * math.sin(a), s * 0.35), (s * 1.3, s, s * 0.8),
                BASALT if k % 2 else ROCK)
    part.finish("Mesh_Geyser_Crust", coll)


def throat(coll):
    part = Part(MATS)
    part.cyl((0, 0, THROAT_Z), 0.25, 0.02, axis='Z', seg=SIDES, mat=HOLE)
    part.finish("Mesh_Geyser_Throat", coll)


def main():
    begin()
    MATS[:] = _buildlib.link_materials(PALETTE)
    rng = random.Random(SEED)
    coll = _buildlib.collection("Coll_GeyserVent")
    lip = mound(coll, rng)
    crust(coll, rng, lip)
    throat(coll)
    marker("Marker_Vent", (0, 0, THROAT_Z + 0.02), coll)
    finish("geyser_vent")


main()

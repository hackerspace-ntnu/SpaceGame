"""Levity Revolver: an anti-gravity sidearm that fires a soap-film bubble. Concept for the showcase.

    blender -b --python tools/model_showcase/concepts/build_levity_revolver.py

Dark gunmetal with gold filigree and violet chambers. +Y forward, +Z up, origin on the grip.

    Mesh_Levity_Drum   the cylinder, pivot on its axis so the showcase can index it per shot
    Marker_Muzzle      where the bubble leaves
The violet glow is a palette proposal (Mat_Emissive_Arcane_Violet): the palette has no violet light.
"""

import math
import os
import sys

from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from conceptlib import _buildlib, begin, finish, marker, proposed_material, sweep  # noqa: E402

Part = _buildlib.Part
STEEL, GOLD, MATTE, WORN, GLOW = range(5)
PALETTE = ["Mat_Metal_Steel_Dark", "Mat_Metal_Gold_Leaf", "Mat_Neutral_Black_Matte", "Mat_Metal_Steel_Worn"]
VIOLET = ("Mat_Emissive_Arcane_Violet", (0.42, 0.10, 1.0))
MATS = []   # linked in main(), after begin() has reset the file

AXIS_Z = 0.065          # the drum's axis
BARREL_Z = 0.090        # the bore
FRAME_HALF = 0.013      # half the frame's width


def round_profile(r, n=6):
    return [(r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n)) for i in range(n)]


def curl(part, x, centre, size, turns, flip, mat):
    """A gold filigree scroll on the plane x = const: a spiral winding in from a tail."""
    cy, cz = centre
    n = 22
    path = []
    for i in range(n):
        t = i / (n - 1)
        a = flip * (turns * 2 * math.pi * t)
        r = size * (1.0 - 0.82 * t)
        path.append(Vector((x, cy + r * math.cos(a), cz + r * math.sin(a))))
    wire = [round_profile(0.0022 * (1 - 0.5 * i / (n - 1)), 5) for i in range(n)]
    sweep(part, path, wire, mat, up=(1.0, 0.0, 0.0), smooth=True)


def frame(coll):
    part = Part(MATS)
    w = 2 * FRAME_HALF
    part.slab((-FRAME_HALF, -0.052, 0.098), (FRAME_HALF, 0.062, 0.110), mat=STEEL)   # top strap
    part.slab((-FRAME_HALF, -0.040, 0.026), (FRAME_HALF, 0.054, 0.036), mat=STEEL)   # bottom strap
    part.slab((-FRAME_HALF, -0.058, 0.026), (FRAME_HALF, -0.040, 0.110), mat=STEEL)  # recoil shield
    part.slab((-FRAME_HALF, 0.046, 0.030), (FRAME_HALF, 0.060, 0.108), mat=STEEL)    # front plate
    for side in (-1, 1):
        part.slab((side * FRAME_HALF - 0.0012, -0.050, 0.100), (side * FRAME_HALF + 0.0012, 0.060, 0.103), mat=GOLD)
        x = side * (FRAME_HALF + 0.0012)
        curl(part, x, (-0.049, 0.088), 0.014, 1.4, side, GOLD)
        curl(part, x, (-0.049, 0.048), 0.012, 1.3, -side, GOLD)
        part.cyl((side * (FRAME_HALF + 0.001), -0.049, 0.068), 0.0075, 0.004, axis='X', seg=10, mat=GLOW)
    # hammer, raked back
    part.box((0, -0.062, 0.110), (0.009, 0.014, 0.030), mat=STEEL, rot=Matrix.Rotation(math.radians(-25), 4, 'X'))
    part.box((0, -0.071, 0.124), (0.012, 0.010, 0.006), mat=GOLD, rot=Matrix.Rotation(math.radians(-25), 4, 'X'))
    # trigger guard, a gold loop under the frame, and the trigger
    n = 12
    guard = [Vector((0.0, 0.020 + 0.026 * math.cos(a), 0.028 - 0.030 * math.sin(a)))
             for a in (math.pi * i / (n - 1) for i in range(n))]
    sweep(part, guard, [round_profile(0.0028)] * n, GOLD, up=(1.0, 0.0, 0.0), smooth=True)
    part.box((0, 0.014, 0.014), (0.005, 0.006, 0.024), mat=STEEL, rot=Matrix.Rotation(math.radians(15), 4, 'X'))
    part.bevel(width=0.0015, segments=1)
    part.finish("Mesh_Levity_Frame", coll)


def barrel(coll):
    part = Part(MATS)
    part.cyl((0, 0.138, BARREL_Z), 0.0165, 0.160, axis='Y', seg=14, mat=STEEL)
    part.cyl((0, 0.120, 0.060), 0.013, 0.124, axis='Y', seg=12, mat=WORN)
    part.slab((-0.006, 0.060, 0.060), (0.006, 0.182, 0.090), mat=STEEL)
    part.box((0, 0.205, BARREL_Z + 0.019), (0.004, 0.012, 0.008), mat=GOLD)
    for y in (0.085, 0.150):
        part.torus((0, y, BARREL_Z), 0.0168, 0.0028, axis='Y', maj_seg=16, min_seg=6, mat=GOLD)
    part.torus((0, 0.216, BARREL_Z), 0.0150, 0.0040, axis='Y', maj_seg=16, min_seg=6, mat=GLOW)
    part.torus((0, 0.182, 0.060), 0.0120, 0.0028, axis='Y', maj_seg=14, min_seg=6, mat=GOLD)
    part.cyl((0, 0.217, BARREL_Z), 0.0105, 0.004, axis='Y', seg=12, mat=MATTE)
    for side in (-1, 1):
        x = side * 0.0172      # raised filigree on the bore's flanks, proud of the barrel
        curl(part, x, (0.104, BARREL_Z), 0.0085, 1.3, side, GOLD)
        curl(part, x, (0.132, BARREL_Z), 0.0085, 1.3, -side, GOLD)
        curl(part, x, (0.172, BARREL_Z), 0.0080, 1.2, side, GOLD)
    part.finish("Mesh_Levity_Barrel", coll)


def drum(coll):
    part = Part(MATS)
    centre = Vector((0, 0.003, AXIS_Z))
    part.cyl(centre, 0.034, 0.078, axis='Y', seg=18, mat=STEEL)
    for k in range(6):
        a = 2 * math.pi * k / 6
        off = Vector((0.0215 * math.cos(a), 0, 0.0215 * math.sin(a)))
        part.cyl(centre + off + Vector((0, 0.039, 0)), 0.0068, 0.003, axis='Y', seg=8, mat=GLOW)
        flute = centre + Vector((0.0335 * math.cos(a + math.pi / 6), 0, 0.0335 * math.sin(a + math.pi / 6)))
        part.box(flute, (0.008, 0.050, 0.008), mat=MATTE,
                 rot=Matrix.Rotation(-(a + math.pi / 6), 4, 'Y'))
    for y in (-0.036, 0.042):
        part.torus(centre + Vector((0, y, 0)), 0.0335, 0.0025, axis='Y', maj_seg=20, min_seg=5, mat=GOLD)
    part.finish("Mesh_Levity_Drum", coll, origin=tuple(centre))


def grip(coll):
    part = Part(MATS)
    profile = [(-0.040, 0.034), (0.004, 0.034), (-0.010, -0.010), (-0.026, -0.064),
               (-0.050, -0.086), (-0.072, -0.080), (-0.072, -0.048), (-0.058, -0.004)]
    part.prism(profile, 0.028, axis='X', mat=MATTE)
    for side in (-1, 1):
        x = side * 0.0145
        part.cyl((x, -0.040, -0.030), 0.011, 0.003, axis='X', seg=12, mat=GOLD)
        part.cyl((x + side * 0.0012, -0.040, -0.030), 0.0065, 0.003, axis='X', seg=10, mat=GLOW)
        curl(part, x, (-0.030, 0.012), 0.012, 1.3, side, GOLD)
    part.cyl((0, -0.062, -0.086), 0.010, 0.030, axis='X', seg=10, mat=GOLD)
    part.bevel(width=0.002, segments=1)
    part.finish("Mesh_Levity_Grip", coll)


def main():
    begin()
    MATS[:] = _buildlib.link_materials(PALETTE) + [proposed_material(VIOLET[0], VIOLET[1], roughness=0.25)]
    coll = _buildlib.collection("Coll_LevityRevolver")
    frame(coll)
    barrel(coll)
    drum(coll)
    grip(coll)
    marker("Marker_Grip", (0, 0, 0), coll)
    marker("Marker_Muzzle", (0, 0.222, BARREL_Z), coll)
    finish("levity_revolver")


main()

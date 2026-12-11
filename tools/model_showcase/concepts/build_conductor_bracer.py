"""Conductor's Bracer: a pair of rune bands worn on the forearm that wake arena hazards at a glance.
Concept for the model showcase.

    blender -b --python tools/model_showcase/concepts/build_conductor_bracer.py

Built along +Y, the forearm's direction (the hand is toward +Y), origin on the wrist band's centre.

    Mesh_Bracer_Bands  dark steel bands, chrome trims and the dark rune glyphs
    Mesh_Bracer_Glow   the violet light behind the runes and in the hex cells, pulsed by the showcase
The violet is the same palette proposal as the Levity Revolver's (Mat_Emissive_Arcane_Violet).
"""

import math
import os
import random
import sys

from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from conceptlib import _buildlib, begin, finish, marker, proposed_material  # noqa: E402

Part = _buildlib.Part
STEEL, CHROME, GLOW = range(3)
PALETTE = ["Mat_Metal_Steel_Dark", "Mat_Metal_Chrome_Scuffed"]
VIOLET = ("Mat_Emissive_Arcane_Violet", (0.42, 0.10, 1.0))
MATS = []   # linked in main(), after begin() has reset the file

WRIST = dict(y=0.0, r=0.062, depth=0.046)      # rune band
FORE = dict(y=-0.078, r=0.068, depth=0.042)    # hex band, further up the arm
GLYPHS = 14
SEED = 3


def on_band(r, a, y, tangent_off=0.0):
    """A point on a band's surface: angle `a` round the arm, `y` along it."""
    radial = Vector((math.cos(a), 0, math.sin(a)))
    tangent = Vector((-math.sin(a), 0, math.cos(a)))
    return radial * r + tangent * tangent_off + Vector((0, y, 0))


def facing(a, spin=0.0):
    """Box rotation: local X out of the arm, local Z round it, then `spin` about the radial."""
    return Matrix.Rotation(-a, 4, 'Y') @ Matrix.Rotation(spin, 4, 'X')


def band(part, glow, spec):
    y, r, d = spec["y"], spec["r"], spec["depth"]
    part.tube((0, y, 0), r, 0.016, d, axis='Y', seg=32, mat=STEEL)
    for edge in (-1, 1):
        part.torus((0, y + edge * d / 2, 0), r + 0.002, 0.004, axis='Y', maj_seg=32, min_seg=5, mat=CHROME)
    glow.tube((0, y, 0), r + 0.0012, 0.004, d * 0.55, axis='Y', seg=32, mat=GLOW)


def rune_glyphs(part, spec):
    """Dark strokes standing over the light: each glyph a stave with two or three branches."""
    rng = random.Random(SEED)
    y, r = spec["y"], spec["r"] + 0.0028
    for k in range(GLYPHS):
        a = 2 * math.pi * k / GLYPHS
        part.box(on_band(r, a, y), (0.003, 0.020, 0.0028), mat=STEEL, rot=facing(a))
        for _ in range(rng.choice((2, 3))):
            dy = rng.uniform(-0.007, 0.007)
            off = rng.choice((-1, 1)) * 0.004
            part.box(on_band(r, a, y + dy, off), (0.003, 0.010, 0.0025), mat=STEEL,
                     rot=facing(a, rng.choice((-1, 1)) * math.radians(rng.uniform(35, 55))))


def hex_cells(glow, spec):
    y, r = spec["y"], spec["r"] + 0.008
    for row, dy in enumerate((-0.009, 0.009)):
        for k in range(16):
            a = 2 * math.pi * (k + 0.5 * row) / 16
            centre = on_band(r - 0.004, a, y + dy)
            glow.cyl(centre, 0.0075, 0.006, axis='X', seg=6, mat=GLOW,
                     rot=Matrix.Rotation(-a, 4, 'Y'))


def main():
    begin()
    MATS[:] = _buildlib.link_materials(PALETTE) + [proposed_material(VIOLET[0], VIOLET[1], roughness=0.25)]
    coll = _buildlib.collection("Coll_ConductorBracer")
    bands, glow = Part(MATS), Part(MATS)
    band(bands, glow, WRIST)
    band(bands, glow, FORE)
    rune_glyphs(bands, WRIST)
    hex_cells(glow, FORE)
    bands.finish("Mesh_Bracer_Bands", coll)
    glow.finish("Mesh_Bracer_Glow", coll)
    marker("Marker_Wrist", (0, 0, 0), coll)
    finish("conductor_bracer")


main()

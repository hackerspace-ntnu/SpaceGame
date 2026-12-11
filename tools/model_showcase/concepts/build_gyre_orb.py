"""Gyre: a light core held in two free-spinning rings; it fires a beam once the rings lock square.
Concept for the model showcase.

    blender -b --python tools/model_showcase/concepts/build_gyre_orb.py

It hovers in front of the palm, so there is no grip. Origin at the core, +Y forward (the beam),
+Z up. Each ring is its own object with its pivot on the core, rest plane XZ (axis along +Y), so
the showcase can tumble them freely and snap them perpendicular when charging.

    Mesh_Gyre_Core        faceted light core, swelled and brightened by the charge
    Mesh_Gyre_Shell       glass shell round the core
    Mesh_Gyre_RingInner   chrome band with rune slots
    Mesh_Gyre_RingOuter   gold band with teeth and glyph plates
    Marker_Muzzle         where the beam leaves the shell
"""

import math
import os
import sys

import bmesh
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from conceptlib import _buildlib, begin, crystal, finish, marker  # noqa: E402

Part = _buildlib.Part
CORE, RUNE, GLASS, CHROME, GOLD, BRASS = range(6)
PALETTE = ["Mat_Emissive_Spirit_Pale", "Mat_Emissive_Portal_Blue", "Mat_Glass_Dew_Clear",
           "Mat_Metal_Chrome_Scuffed", "Mat_Metal_Gold_Leaf", "Mat_Metal_Brass_Tarnished"]
MATS = []   # linked in main(), after begin() has reset the file

CORE_R, SHELL_R = 0.058, 0.088
INNER_R, OUTER_R = 0.145, 0.205


def ico(part, radius, subdivisions, mat, smooth):
    bm2 = bmesh.new()
    bmesh.ops.create_icosphere(bm2, subdivisions=subdivisions, radius=radius)
    faces = part._absorb(bm2, mat)
    return part.shade(faces, smooth=smooth)


def about_y(angle):
    return Matrix.Rotation(angle, 4, 'Y')


def core(coll):
    part = Part(MATS)
    ico(part, CORE_R, 2, CORE, smooth=False)
    part.finish("Mesh_Gyre_Core", coll)
    shell = Part(MATS)
    ico(shell, SHELL_R, 3, GLASS, smooth=True)
    shell.finish("Mesh_Gyre_Shell", coll)


def inner_ring(coll):
    part = Part(MATS)
    part.tube((0, 0, 0), INNER_R, 0.012, 0.026, axis='Y', seg=36, mat=CHROME)
    for k in range(8):
        a = 2 * math.pi * (k + 0.5) / 8
        at = Vector((INNER_R * math.cos(a), 0, INNER_R * math.sin(a)))
        part.box(at, (0.006, 0.018, 0.040), mat=RUNE, rot=about_y(-a))
        part.box(at * 1.01, (0.003, 0.006, 0.012), mat=CHROME, rot=about_y(-a))
    part.finish("Mesh_Gyre_RingInner", coll)


def outer_ring(coll):
    part = Part(MATS)
    part.tube((0, 0, 0), OUTER_R, 0.014, 0.030, axis='Y', seg=44, mat=GOLD)
    for y in (-0.016, 0.016):
        part.torus((0, y, 0), OUTER_R + 0.002, 0.0035, axis='Y', maj_seg=44, min_seg=5, mat=BRASS)
    for k in range(16):
        a = 2 * math.pi * k / 16
        out = Vector((math.cos(a), 0, math.sin(a)))
        rot = Vector((0, 0, 1)).rotation_difference(out).to_matrix().to_4x4()
        if k % 4 == 0:
            part.box(out * (OUTER_R + 0.009), (0.005, 0.034, 0.026), mat=BRASS, rot=about_y(-a))
            part.box(out * (OUTER_R + 0.0115), (0.002, 0.020, 0.014), mat=RUNE, rot=about_y(-a))
        else:
            crystal(part, out * (OUTER_R + 0.006), 0.009, 0.006, 0.022 + 0.012 * (k % 2), rot, GOLD, sides=4)
    part.finish("Mesh_Gyre_RingOuter", coll)


def main():
    begin()
    MATS[:] = _buildlib.link_materials(PALETTE)
    coll = _buildlib.collection("Coll_Gyre")
    core(coll)
    inner_ring(coll)
    outer_ring(coll)
    marker("Marker_Muzzle", (0, SHELL_R, 0), coll)
    finish("gyre_orb")


main()

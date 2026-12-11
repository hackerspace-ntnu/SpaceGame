"""Ridge Talon: one of a pair of climbing daggers. Concept for the model showcase.

    blender -b --python tools/model_showcase/concepts/build_ridge_talon.py

A pick-like hooked blade over a knuckle-guarded grip, built for the right hand; the showcase
mirrors it for the left. +Y forward, +Z up, origin on the grip. The blade's hooked (inner) edge
faces back toward the knuckles, so a downward pull drives it into rock like an ice-axe pick.

    Mesh_RidgeTalon_Edge    the glowing cutting edge and gems, flared by the showcase on a bite
    Marker_Grip, Marker_Tip where the hand holds it and where it bites the wall
"""

import math
import os
import sys

from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from conceptlib import _buildlib, begin, crystal, finish, marker, sweep  # noqa: E402

Part = _buildlib.Part
STEEL, WORN, RUBBER, CHROME, GLOW = range(5)
PALETTE = ["Mat_Metal_Steel_Dark", "Mat_Metal_Steel_Worn", "Mat_Plastic_Rubber_Black",
           "Mat_Metal_Chrome_Scuffed", "Mat_Emissive_Green_CRT"]
MATS = []   # linked in main(), after begin() has reset the file

GRIP_HALF = 0.065       # half the grip's length
ARC_C = Vector((0.0, 0.0, -0.08))   # centre of the blade's curve, in the YZ plane
ARC_R = 0.18
ARC_FROM, ARC_TO = 90.0, 2.0        # degrees: from straight up over the knuckles to the tip
STATIONS = 20


def blade_path():
    out = []
    for i in range(STATIONS):
        a = math.radians(ARC_FROM + (ARC_TO - ARC_FROM) * i / (STATIONS - 1))
        out.append(ARC_C + Vector((0.0, math.cos(a), math.sin(a))) * ARC_R)
    return out


def blade_width(t):
    """Radial width of the blade, toward the curve's centre: a swell a third of the way out,
    tapering to the point."""
    return max(0.0005, 0.046 * (1 - t) ** 0.8 * (1 + 0.3 * math.sin(math.pi * t)))


def blade_thickness(t):
    return 0.013 * (1 - 0.7 * t)


def blade(coll):
    part = Part(MATS)
    path = blade_path()
    ts = [i / (STATIONS - 1) for i in range(STATIONS)]
    # a wedge section: thick at the spine, sharp at the hooked inner edge
    sections = [[(-0.004, 0.0), (0.35 * blade_width(t), blade_thickness(t) / 2),
                 (blade_width(t), 0.0), (0.35 * blade_width(t), -blade_thickness(t) / 2)] for t in ts]
    sweep(part, path, sections, WORN, up=(0.0, 0.0, -1.0))
    # spine teeth over the first half, raked back toward the grip
    for k in range(5):
        i = 2 + k * 2
        t = ts[i]
        inward = (ARC_C - path[i]).normalized()
        tangent = (path[i + 1] - path[i - 1]).normalized()
        out = (-inward - 0.35 * tangent).normalized()
        rot = Vector((0, 0, 1)).rotation_difference(out).to_matrix().to_4x4()
        crystal(part, path[i] - inward * 0.002, 0.0055, 0.004, 0.016 + 0.004 * (k % 2), rot, CHROME, sides=4)
    # the socket that seats the blade on the grip
    part.box((0, 0.006, 0.088), (0.030, 0.046, 0.034), mat=STEEL)
    part.bevel(width=0.002, segments=1)
    part.finish("Mesh_RidgeTalon_Blade", coll)


def edge(coll):
    part = Part(MATS)
    path = blade_path()
    ts = [i / (STATIONS - 1) for i in range(STATIONS)]
    sections = [[(0.72 * blade_width(t), 0.0), (0.86 * blade_width(t), 0.28 * blade_thickness(t)),
                 (1.04 * blade_width(t), 0.0), (0.86 * blade_width(t), -0.28 * blade_thickness(t))] for t in ts]
    sweep(part, path, sections, GLOW, up=(0.0, 0.0, -1.0))
    for side in (-1, 1):
        part.cyl((side * 0.0155, 0.010, 0.090), 0.0085, 0.004, axis='X', seg=10, mat=GLOW)
    part.finish("Mesh_RidgeTalon_Edge", coll)


def grip(coll):
    part = Part(MATS)
    part.cyl((0, 0, 0), 0.017, 2 * GRIP_HALF, axis='Z', seg=8, mat=RUBBER)
    for z in (-GRIP_HALF, 0.0, GRIP_HALF):
        part.cyl((0, 0, z), 0.0195, 0.012, axis='Z', seg=8, mat=STEEL)
    # knuckle guard: a D-ring in front of the fingers, from the socket down to the pommel
    ry, rz, n = 0.060, 0.072, 16
    path = [Vector((0.0, 0.010 + ry * math.cos(a), rz * math.sin(a)))
            for a in (math.radians(90 - 180 * i / (n - 1)) for i in range(n))]
    square = [(-0.004, -0.006), (0.004, -0.006), (0.004, 0.006), (-0.004, 0.006)]
    sweep(part, path, [square] * n, STEEL, up=(0.0, 0.0, -1.0))
    # gear teeth round the outside of the guard
    for i in range(3, n - 3):
        outward = Vector((0.0, path[i].y - 0.010, path[i].z)).normalized()
        rot = Vector((0, 0, 1)).rotation_difference(outward).to_matrix().to_4x4()
        crystal(part, path[i] + outward * 0.003, 0.0055, 0.006, 0.002, rot, CHROME, sides=4)
    crystal(part, (0, 0, -GRIP_HALF - 0.006), 0.012, 0.010, 0.028, Matrix.Rotation(math.pi, 4, 'X'), STEEL)
    part.bevel(width=0.0015, segments=1)
    part.finish("Mesh_RidgeTalon_Grip", coll)


def main():
    begin()
    MATS[:] = _buildlib.link_materials(PALETTE)
    coll = _buildlib.collection("Coll_RidgeTalon")
    blade(coll)
    edge(coll)
    grip(coll)
    marker("Marker_Grip", (0, 0, 0), coll)
    tip = blade_path()[-1]
    marker("Marker_Tip", tuple(tip), coll)
    finish("ridge_talon")


main()

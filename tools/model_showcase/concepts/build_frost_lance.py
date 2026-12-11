"""Frost Lance: a charge-and-release ice-bolt artifact. Concept for the model showcase.

    blender -b --python tools/model_showcase/concepts/build_frost_lance.py

Built at the scale of the library's hand gear (the cryo sprayer is 0.25 m), +Y forward, +Z up,
origin on the grip. The parts the showcase animates are separate objects with their pivot where
the animation needs it:

    Mesh_FrostLance_Coil0..2      emissive rings, lit in turn while charging
    Mesh_FrostLance_Crystal       the emitter crystal, spun and swelled by the charge
    Mesh_FrostLance_VialCore0..4  coolant cores, pivot at the bottom so a Z scale is the fill level
    Mesh_FrostLance_Gauge         side charge gauge, pivot at its rear so a Y scale is the charge
    Marker_Muzzle, Marker_Grip    where bolts leave and where the hand holds it
"""

import math
import os
import sys

from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
from conceptlib import _buildlib, begin, crystal, finish, marker  # noqa: E402

Part = _buildlib.Part
WHITE, STEEL, RUBBER, BLUE, GLOW, GLASS, CHROME, PANEL = range(8)
PALETTE = ["Mat_Paint_White_Arctic", "Mat_Metal_Steel_Dark", "Mat_Plastic_Rubber_Black",
           "Mat_Paint_Blue_Station", "Mat_Emissive_Portal_Blue", "Mat_Glass_Dew_Clear",
           "Mat_Metal_Chrome_Scuffed", "Mat_Neutral_Panel_Grey"]
MATS = []   # linked in main(), after begin() has reset the file

AXIS_Z = 0.048          # height of the barrel's centreline above the grip
VIAL_Y = [-0.095 + i * 0.036 for i in range(5)]


def rounded_rect(w, h, zc, n=20, p=4.0):
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n
        c, s = math.cos(a), math.sin(a)
        pts.append((w / 2 * math.copysign(abs(c) ** (2 / p), c),
                    zc + h / 2 * math.copysign(abs(s) ** (2 / p), s)))
    return pts


def body(coll):
    part = Part(MATS)
    stations = [(-0.175, 0.060, 0.062), (-0.150, 0.074, 0.080), (-0.020, 0.084, 0.092),
                (0.070, 0.078, 0.084), (0.105, 0.066, 0.070)]
    part.loft([(y, rounded_rect(w, h, AXIS_Z)) for y, w, h in stations], axis='Y', mat=WHITE)
    part.loft([(y, rounded_rect(0.087, 0.095, AXIS_Z)) for y in (-0.045, -0.015)], axis='Y', mat=BLUE)
    for side in (-1, 1):
        part.box((side * 0.043, 0.030, AXIS_Z), (0.006, 0.060, 0.034), mat=PANEL)
        for y in (-0.150, -0.135, -0.120):
            part.box((side * 0.038, y, AXIS_Z), (0.010, 0.007, 0.042), mat=STEEL)
    part.cyl((0, -0.182, AXIS_Z), 0.026, 0.018, axis='Y', seg=16, mat=CHROME)
    part.bevel(width=0.002, segments=1)
    return part.finish("Mesh_FrostLance_Body", coll)


def grip(coll):
    part = Part(MATS)
    profile = [(-0.035, 0.012), (0.025, 0.012), (0.004, -0.060), (-0.020, -0.110),
               (-0.068, -0.116), (-0.064, -0.096)]
    part.prism(profile, 0.040, axis='X', mat=RUBBER)
    part.slab((-0.022, -0.074, -0.122), (0.022, -0.016, -0.110), mat=STEEL)
    part.slab((-0.005, 0.018, -0.040), (0.005, 0.078, -0.032), mat=STEEL)
    part.slab((-0.005, 0.068, -0.040), (0.005, 0.078, 0.010), mat=STEEL)
    part.box((0, 0.040, -0.012), (0.008, 0.009, 0.030), mat=CHROME,
             rot=Matrix.Rotation(math.radians(-12), 4, 'X'))
    part.bevel(width=0.004, segments=2)
    return part.finish("Mesh_FrostLance_Grip", coll)


def barrel(coll):
    part = Part(MATS)
    part.cyl((0, 0.190, AXIS_Z), 0.021, 0.170, axis='Y', seg=16, mat=STEEL)
    part.cyl((0, 0.112, AXIS_Z), 0.034, 0.018, axis='Y', seg=20, mat=CHROME)
    part.cyl((0, 0.278, AXIS_Z), 0.030, 0.014, axis='Y', seg=20, mat=STEEL)
    tilt = math.radians(16)
    for k in range(3):
        a = math.radians(90 + k * 120)
        radial = Vector((math.cos(a), 0, math.sin(a)))
        align = Matrix.Rotation(math.radians(90) - a, 4, 'Y')
        lean = Matrix.Rotation(tilt, 4, radial.cross(Vector((0, 1, 0))))
        centre = Vector((0, 0.310, AXIS_Z)) + radial * 0.025
        part.box(centre, (0.016, 0.062, 0.010), mat=WHITE, rot=lean @ align)
    part.segment((0, 0.072, 0.125), (0, 0.112, 0.074), [(0, 0.008, 0.008), (1, 0.008, 0.008)],
                 mat=STEEL, ring=10)
    part.bevel(width=0.002, segments=1)
    return part.finish("Mesh_FrostLance_Barrel", coll)


def coils(coll):
    for i, y in enumerate((0.150, 0.192, 0.234)):
        part = Part(MATS)
        part.torus((0, 0, 0), 0.031, 0.008, axis='Y', maj_seg=20, min_seg=8, mat=GLOW)
        part.finish("Mesh_FrostLance_Coil%d" % i, coll).location = (0, y, AXIS_Z)


def emitter_crystal(coll):
    part = Part(MATS)
    crystal(part, (0, -0.032, 0), 0.021, 0.034, 0.048, Matrix.Rotation(math.radians(-90), 4, 'X'), GLOW)
    part.finish("Mesh_FrostLance_Crystal", coll).location = (0, 0.322, AXIS_Z)


def tank(coll):
    part = Part(MATS)
    part.slab((-0.028, -0.130, 0.088), (0.028, 0.076, 0.098), mat=STEEL)
    for y0, y1 in ((-0.130, -0.117), (0.063, 0.076)):
        part.slab((-0.026, y0, 0.088), (0.026, y1, 0.158), mat=STEEL)
    part.slab((-0.020, -0.130, 0.148), (0.020, 0.076, 0.160), mat=WHITE)
    part.slab((-0.021, -0.040, 0.149), (0.021, -0.020, 0.161), mat=BLUE)
    for y in VIAL_Y:
        part.cyl((0, y, 0.123), 0.013, 0.050, axis='Z', seg=12, mat=GLASS)
    part.bevel(width=0.002, segments=1)
    part.finish("Mesh_FrostLance_Tank", coll)
    for i, y in enumerate(VIAL_Y):
        core = Part(MATS)
        core.cyl((0, 0, 0.0225), 0.0085, 0.045, axis='Z', seg=10, mat=GLOW)
        core.finish("Mesh_FrostLance_VialCore%d" % i, coll).location = (0, y, 0.1005)


def gauge(coll):
    part = Part(MATS)
    part.box((0, 0.025, 0), (0.003, 0.050, 0.010), mat=GLOW)
    part.finish("Mesh_FrostLance_Gauge", coll).location = (-0.0475, 0.005, AXIS_Z)


def main():
    begin()
    MATS[:] = _buildlib.link_materials(PALETTE)
    coll = _buildlib.collection("Coll_FrostLance")
    body(coll)
    grip(coll)
    barrel(coll)
    coils(coll)
    emitter_crystal(coll)
    tank(coll)
    gauge(coll)
    marker("Marker_Grip", (0, 0, 0), coll)
    marker("Marker_Muzzle", (0, 0.372, AXIS_Z), coll)
    finish("frost_lance")


main()

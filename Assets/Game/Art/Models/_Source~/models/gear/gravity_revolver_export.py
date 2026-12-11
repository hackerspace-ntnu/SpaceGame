"""Export the Gravity Revolver, the arena's bubble-shooting six-gun.

    blender --background --python gravity_revolver_export.py

Built as the showcase's "Levity Revolver" concept (renamed on adoption), facing +Y with its origin
on the grip; `face_library_forward` turns it so the barrel lands on Unity +Z. `Mesh_GravityRevolver_Drum`
is its own object, pivot on the cylinder axis, so the artifact can index it a sixth of a turn per
shot. `Marker_Muzzle` ships as an empty.
"""
import os
import sys

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..")))
from _exportlib import describe, export, face_library_forward, unity_path  # noqa: E402

SRC = os.path.join(os.path.dirname(os.path.abspath(__file__)), "gravity_revolver.blend")
DST = unity_path("Items", "gravity_revolver.fbx")

print("gravity_revolver -> %s" % DST)
export(SRC, DST, keep_empties=True, prepare=face_library_forward)
describe()

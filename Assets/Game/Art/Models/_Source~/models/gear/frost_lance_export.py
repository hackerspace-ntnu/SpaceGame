"""Export the Frost Lance, the arena's ice-bolt gun.

    blender --background --python frost_lance_export.py

The model was built as a showcase concept (tools/model_showcase/concepts/build_frost_lance.py) facing
+Y, origin on the grip. The library faces -Y, so `face_library_forward` turns it in memory and the
barrel lands on Unity +Z. Empties ship: `Marker_Muzzle` is where bolts leave, and the coils, crystal,
vial cores and gauge are separate objects the artifact animates (pivots printed by describe()).
"""
import os
import sys

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..")))
from _exportlib import describe, export, face_library_forward, unity_path  # noqa: E402

SRC = os.path.join(os.path.dirname(os.path.abspath(__file__)), "frost_lance.blend")
DST = unity_path("Items", "frost_lance.fbx")

print("frost_lance -> %s" % DST)
export(SRC, DST, keep_empties=True, prepare=face_library_forward)
describe()

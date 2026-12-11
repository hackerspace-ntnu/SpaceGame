"""Export the gravity bubble: the soap film a Gravity Revolver wraps a body in.

    blender --background --python gravity_bubble_export.py

One closed, faceted film (`Mesh_GravityBubble_Film`), origin at its centre. The game draws it with
the stasis shimmer shader in violet and fits it round the body (GravityBubbleShell); the shot in
flight is the same mesh, small.
"""
import os
import sys

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..")))
from _exportlib import describe, export, unity_path  # noqa: E402

SRC = os.path.join(os.path.dirname(os.path.abspath(__file__)), "gravity_bubble.blend")
DST = unity_path("Items", "gravity_bubble.fbx")

print("gravity_bubble -> %s" % DST)
export(SRC, DST)
describe()

"""Export the freeze bubble: the ice a Frost Lance locks a body in.

    blender --background --python frost_bubble_export.py

Three meshes: `Shell` (the faceted dome), `Crystals` (spikes round its foot) and `Rime` (the frost
disc on the ground). Origin at the ground centre. Unity fits it to whatever body it closes over
(FrostBubbleShell), so its true size here is only the proportion between the three.
"""
import os
import sys

sys.path.insert(0, os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..")))
from _exportlib import describe, export, unity_path  # noqa: E402

SRC = os.path.join(os.path.dirname(os.path.abspath(__file__)), "frost_bubble.blend")
DST = unity_path("Items", "frost_bubble.fbx")

print("frost_bubble -> %s" % DST)
export(SRC, DST)
describe()

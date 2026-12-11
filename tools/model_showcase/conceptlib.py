"""Lifecycle for a showcase concept model: build with _buildlib, save the concept .blend, export a GLB.

A concept is a candidate, not a library asset. Its build script may run again and again while
the design is iterated, so `begin` replaces the previous concept .blend instead of refusing like
`_buildlib.start`. Once a concept is adopted, move its .blend into the library; from then on the
.blend is the source of truth and the script is history.

Geometry comes from the library's own `_buildlib.Part` and materials are linked from
`palette.blend`, so a concept reads like the models already in the game.
"""

import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from showcase_paths import CONCEPTS, LIBRARY, SITE_MODELS  # noqa: E402

sys.path.insert(0, LIBRARY)
import _buildlib  # noqa: E402,F401  (re-exported for the build scripts)


def begin():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0
    return scene


def marker(name, location, coll):
    """An empty the showcase reads by name (muzzle, grip): glTF keeps empties as nodes."""
    empty = bpy.data.objects.new(name, None)
    empty.empty_display_size = 0.02
    empty.location = location
    coll.objects.link(empty)
    return empty


def crystal(part, base, radius, length, tip, rot, mat, sides=6):
    """A faceted ice crystal: a slightly flared prism ending in a point, grown from `base` along
    `rot`'s +Z. Flat-shaded, since a crystal reads by its facets."""
    ring = [(math.cos(2 * math.pi * i / sides), math.sin(2 * math.pi * i / sides))
            for i in range(sides)]
    sections = [(0.0, [(u * radius * 0.8, v * radius * 0.8) for u, v in ring]),
                (length, [(u * radius, v * radius) for u, v in ring]),
                (length + tip, [(u * 1e-4, v * 1e-4) for u, v in ring])]
    faces = part.loft(sections, axis='Z', mat=mat)
    verts = list({v for f in faces for v in f.verts})
    bmesh.ops.transform(part.bm, matrix=Matrix.Translation(Vector(base)) @ rot, verts=verts)
    return part.shade(faces, smooth=False)


def sweep(part, path, sections, mat, up=(1.0, 0.0, 0.0), cap=True, smooth=False):
    """Loft a profile along a 3-D path: curved blades, guards, filigree curls.

    `sections[i]` is the profile [(n, b), ...] at `path[i]`, in the path's normal plane: n runs
    along `up` with the tangent taken out (carried station to station, so the frame does not
    twist), b along tangent x n. Every profile has the same number of points."""
    bm2 = bmesh.new()
    pts = [Vector(p) for p in path]
    tangents = [(pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
                for i in range(len(pts))]
    normal = Vector(up)
    rings = []
    for p, t, prof in zip(pts, tangents, sections):
        normal = (normal - normal.dot(t) * t).normalized()
        binormal = t.cross(normal)
        rings.append([bm2.verts.new(p + normal * u + binormal * v) for u, v in prof])
    count = len(rings[0])
    for a, b in zip(rings, rings[1:]):
        for i in range(count):
            j = (i + 1) % count
            bm2.faces.new((a[i], a[j], b[j], b[i]))
    if cap:
        bm2.faces.new(rings[0])
        bm2.faces.new(list(reversed(rings[-1])))
    return part.shade(part._absorb(bm2, mat), smooth=smooth)


def proposed_material(name, color, metallic=0.0, roughness=0.4):
    """A colour the palette lacks, made locally and flagged `palette_proposal`.

    Library models never do this: they link everything from palette.blend. A concept may, so a
    design is not bent to fit the palette before anyone has decided to build it. `finish` lists
    every proposal; adopting the concept means adding them to palette.blend first."""
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    mat["palette_proposal"] = True
    return mat


def finish(name):
    """Save the concept .blend, then export `site/models/<name>.glb` with local material copies."""
    os.makedirs(CONCEPTS, exist_ok=True)
    blend = os.path.join(CONCEPTS, name + ".blend")
    bpy.ops.wm.save_as_mainfile(filepath=blend)
    print("Wrote %s" % blend)
    _buildlib.report()
    for mat in bpy.data.materials:
        if mat.get("palette_proposal") and mat.users:
            print("PALETTE PROPOSAL %s: add it to palette.blend before adopting %s" % (mat.name, name))

    # glTF reads materials from the file; linked palette materials are made local in memory
    # only, after the save, so the concept .blend keeps its links to the palette.
    for mat in list(bpy.data.materials):
        if mat.library is not None:
            mat.make_local()
    os.makedirs(SITE_MODELS, exist_ok=True)
    glb = os.path.join(SITE_MODELS, name + ".glb")
    bpy.ops.export_scene.gltf(filepath=glb, export_format="GLB", export_yup=True,
                              export_apply=True, export_extras=True)
    print("Wrote %s (%d KB)" % (glb, os.path.getsize(glb) // 1024))

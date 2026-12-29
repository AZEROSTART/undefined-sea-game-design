from pathlib import Path
import bpy as b
from mathutils import Vector
from mathutils.bvhtree import BVHTree

before = b.context.scene
poses = {n: before.objects[n].matrix_world.copy() for n in ("Hero", "Survey")}
grids = {}
for i in range(1, 7):
    root = before.objects[f"Warden_{i:02}" if i < 6 else "Invitation"]
    card = next(o for o in root.children if o.name.startswith("Blank_ID"))
    grids[f"RT_Badge_{i:02}"] = [
        card.matrix_world @ Vector((x, 0, z)) for x in (-0.116, 0, 0.116) for z in (-0.06, 0, 0.06)
    ]
exec((Path(__file__).resolve().parent.parent / "portrait/contact.py").read_text())

D = Path(__file__).resolve().parent
src = (D.parent / "runtime/export.py").read_text().split("S.render.engine=")[0]
# Drop flyaway threads at gameplay distance. Preserve multi-material lip boundaries.
src = src.replace("'Rain','Dust'", "'Filament lock','Rain','Dust'")
src = src.replace(
    "indices.extend([mats.index(o.active_material)]*len(mesh.polygons))",
    """for slot in mesh.materials:
            if slot not in mats: mats.append(slot)
        indices.extend(mats.index(mesh.materials[f.material_index]) for f in mesh.polygons)""",
)
exec((D / "preserve.py").read_text())
src = src.replace("raw=path.read_bytes()", "preserve(path)\nraw=path.read_bytes()")
# Sample every other longitudinal ring of the 8-sided sculpted hair locks.
for lock in [o for o in before.objects if o.name.split(".")[0] == "Marcel"]:
    me = lock.data
    assert len(me.vertices) % 8 == 0
    last = len(me.vertices) // 8 - 1
    rows = sorted(set(range(0, last, 2)) | {last})
    vertices = [me.vertices[j * 8 + k].co.copy() for j in rows for k in range(8)]
    quads = [
        (j + k, j + (k + 1) % 8, j + (k + 1) % 8 + 8, j + k + 8)
        for j in range(0, len(vertices) - 8, 8)
        for k in range(8)
    ]
    me.clear_geometry()
    me.from_pydata(vertices, [], quads)
exec(src.replace("D=Path(__file__).resolve().parent", "D=Path(__file__).resolve().parent/'runtime'"))
from bpy_extras.object_utils import world_to_camera_view

graph = b.context.evaluated_depsgraph_get()
S.render.resolution_x = 1600
S.render.resolution_y = 960
fails = []
for n in ["Hero", "Survey"]:
    c = S.objects[n]
    for name in list(sorted(k for k in meta if k.startswith(("RT_Cup", "RT_Badge", "RT_Guest")))):
        q = S.objects[name]
        p = q.matrix_world @ Vector((0, 0, 0.18 if "Cup" in name else 2.03 if "Guest" in name else 0))
        uv = world_to_camera_view(S, c, p)
        hit = S.ray_cast(graph, c.location, (p - c.location).normalized())[4]
        print("PICK", n, name, hit and hit.name)
        if hit != q or not (0 < uv.x < 1 and 0 < uv.y < 1):
            fails.append((n, name, hit and hit.name))
old = json.loads((D.parent.parent / "portrait/runtime/nodes.json").read_text())
assert old["cameras"] == g["cameras"] and meta.keys() == old["nodes"].keys()
for key, item in meta.items():
    for field, value in item.items():
        if key.startswith("RT_Guest") and field in ("min", "max", "parts"):
            continue
        assert old["nodes"][key][field] == value, (key, field)
for n in poses:
    c = S.objects[n]
    assert max(abs(v) for row in c.matrix_world - poses[n] for v in row) < 1.0e-5
    for name, points in grids.items():
        for p in points:
            uv = world_to_camera_view(S, c, p)
            hit = S.ray_cast(graph, c.location, (p - c.location).normalized())[4]
            if hit != S.objects[name] or not (0 < uv.x < 1 and 0 < uv.y < 1):
                fails.append((n, name, hit and hit.name, tuple(p)))


# The two merged objects must still touch at the metal clip, not at the card face.
def subset(name, material):
    obj = S.objects[name]
    me = obj.data
    polys = [f.vertices[:] for f in me.polygons if me.materials[f.material_index].name.startswith(material)]
    assert polys
    return BVHTree.FromPolygons([obj.matrix_world @ v.co for v in me.vertices], polys)


fingers = subset("RT_Guest_05", "Warm linen")
assert fingers.overlap(subset("RT_Badge_06", "Moon gold"))
assert not fingers.overlap(subset("RT_Badge_06", "Crystal"))
assert not fingers.overlap(subset("RT_Badge_06", "Signal"))
print("CONTACT GLB: ring only")
print("MISSES", fails)
assert not fails
assert len(raw) == (D / "sixth.glb").stat().st_size
for name, item in meta.items():
    if item["id"]:
        assert S.objects[name]["engineId"] == item["id"]
for material in g["materials"]:
    if material["name"] == "Smoked quartz":
        assert material["alphaMode"] == "BLEND"
assert not g.get("images") and not g.get("textures")
if "--render" in __import__("sys").argv:
    lighting = (D.parent.parent / "runtime/export.py").read_text().split("S.render.engine=")[1]
    exec("S.render.engine=" + lighting.replace("S.cycles.samples=5", "S.cycles.samples=12"))

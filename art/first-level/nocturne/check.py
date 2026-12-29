from mathutils import Vector
import bpy as b

s = b.context.scene
dg = b.context.evaluated_depsgraph_get()
for n in ("Hero", "Survey"):
    c = s.objects[n]
    for i in range(1, 7):
        r = s.objects[f"Warden_{i:02}"] if i < 6 else s.objects["Invitation"]
        o = next(o for o in r.children if o.name.startswith("Blank_ID"))
        hits = []
        for x in (-0.116, 0, 0.116):
            for z in (-0.06, 0, 0.06):
                d = o.matrix_world @ Vector((x, 0, z)) - c.location
                t = s.ray_cast(dg, c.location, d.normalized())[4]
                hits.append("." if t == o else t.name)
        print(n, i, hits)
        assert hits == ["."] * 9

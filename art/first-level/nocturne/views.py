import bpy as b, sys, os
from pathlib import Path
from mathutils import Vector

D = Path(__file__).resolve().parent
s = b.context.scene
qa = "DRAFT" in os.environ
s.cycles.samples = 4 if qa else 12
s.render.use_stamp = False
s.render.resolution_percentage = 50 if qa else 100
c = s.objects["Hero"].copy()
c.data = c.data.copy()
s.collection.objects.link(c)
for n in sys.argv[sys.argv.index("--") + 1 :]:
    if n in ("Hero", "Survey", "Old"):
        s.camera = s.objects["Hero" if n == "Old" else n]
        s.render.resolution_x = 1600
        s.render.resolution_y = 960
    else:
        i = 5 if n in ("Hand", "Reach") else int(n[-1])
        r = s.objects[f"Warden_{i:02}"]
        s.camera = c
        s.render.resolution_x = 1024
        s.render.resolution_y = 1152
        h = next(o for o in r.children if o.name.startswith("Head"))
        target = h.location + Vector((0, 0.022, -0.287))
        delta = Vector(((1.63, 1.18, 0.43, -1.29, -1.78)[i - 1], 3.24, 0.49))
        if n == "Hand":
            target = Vector((-1.145, 1.85, 1.915))
            delta = Vector((-0.96, 1.51, 0.31))
        if n == "Reach":
            target = Vector((-0.61, 1.04, 2.28))
            delta = Vector((-3.34, 2.47, 0.923))
            s.render.resolution_x = 1280
            s.render.resolution_y = 960
        c.location = r.matrix_world @ (target + delta)
        c.rotation_euler = (r.matrix_world @ target - c.location).to_track_quat("-Z", "Y").to_euler()
        c.data.lens = 46 if n == "Reach" else 62 if n != "Hand" else 82
    s.render.filepath = str(D / (".work" if qa else ".") / (n + ".png"))
    b.ops.render.render(write_still=True)

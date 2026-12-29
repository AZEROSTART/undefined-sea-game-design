"""Build on portrait/sixth.blend. All dimensions below are in station space."""

import bpy as b, gzip, json, random, math
from pathlib import Path
from math import sin, cos, pi, sqrt, radians
from mathutils import Vector

D = Path(__file__).resolve().parent
S = b.context.scene
faces, heads, lips = json.load(gzip.open(D / "faces.json.gz"))
base = lambda o: o.name.split(".")[0]


def choose(*a):
    return a[i - 1]


def mat(name, c, m=0, r=0.55, e=0, a=1, grain=0):
    t = b.data.materials.new(name)
    p = t.node_tree.nodes.get("Principled BSDF")
    for k, v in [
        ("Base Color", (*c, 1)),
        ("Metallic", m),
        ("Roughness", r),
        ("Emission Color", (*c, 1)),
        ("Emission Strength", e),
        ("Alpha", a),
    ]:
        p.inputs[k].default_value = v
    t.diffuse_color = (*c, a)
    if grain:
        nt = t.node_tree
        tex = nt.nodes.new("ShaderNodeTexNoise")
        tex.inputs["Scale"].default_value = grain
        bump = nt.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.24
        bump.inputs["Distance"].default_value = 0.0012
        nt.links.new(tex.outputs["Fac"], bump.inputs["Height"])
        nt.links.new(bump.outputs[0], p.inputs["Normal"])
    return t


ink = mat("01 | Ink wool", (0.009, 0.012, 0.02), r=0.79, grain=160)
coal = mat("02 | Storm cashmere", (0.047, 0.055, 0.068), r=0.86, grain=165)
velvet = mat("03 | Jet brocade", (0.012, 0.009, 0.018), r=0.67, grain=210)
mourning = mat("04 | Mourning", (0.033, 0.023, 0.049), r=0.78, grain=170)
serge = mat("05 | Navy serge", (0.013, 0.02, 0.036), r=0.77, grain=170)
satin = mat("Faille", (0.031, 0.041, 0.058), 0.23, 0.46, grain=290)
leather = mat("Bridle leather", (0.017, 0.019, 0.025), 0.05, 0.49, grain=100)
metal = mat("Parkerized steel", (0.061, 0.073, 0.088), 0.74, 0.4, grain=115)
trim = mat("Palladium", (0.32, 0.335, 0.36), 0.8, 0.36)
gold = mat("Old champagne", (0.52, 0.31, 0.136), 0.83, 0.36)
black = mat("Spinel", (0.003, 0.006, 0.012), 0.48, 0.25)
cyan = mat("Fracture", (0.145, 0.76, 1), 0.12, 0.27, 2.7)
ghost = mat("Afterimage", (0.023, 0.135, 0.175), 0.31, 0.31, 0.48)
smoke = mat("Smoked quartz", (0.009, 0.03, 0.046), 0.29, 0.24, 0, 0.53)
crack = mat("Frost", (0.22, 0.43, 0.54), 0.6, 0.24, 0.28)
liptint = mat("Rosewood", (0.208, 0.067, 0.061), r=0.58)
skin5 = mat("Warm linen", (0.464, 0.298, 0.239), r=0.58, grain=220)


def obj(n, d, m, p):
    o = b.data.objects.new(n, d)
    S.collection.objects.link(o)
    o.parent = p or root
    d.materials.append(m)
    if o.type == "MESH":
        d.polygons.foreach_set("use_smooth", [True] * len(d.polygons))
    return o


def mesh(n, v, f, m, p=None):
    d = b.data.meshes.new(n)
    d.from_pydata(v, [], f)
    return obj(n, d, m, p)


def sheet(n, rows, m, p=None, loop=False):
    w = len(rows[0])
    return mesh(
        n,
        [v for row in rows for v in row],
        [
            (k + j, k + (j + 1) % w, k + (j + 1) % w + w, k + j + w)
            for k in range(0, w * (len(rows) - 1), w)
            for j in range(w if loop else w - 1)
        ],
        m,
        p,
    )


def seq(n):
    return [j / n for j in range(n + 1)]


def angles(n):
    return [2 * pi * j / n for j in range(n)]


def ball(n, c, s, m, p=None, N=12):
    return sheet(
        n,
        [
            [
                (
                    c[0] + s[0] * sin(t * pi) * cos(a),
                    c[1] + s[1] * sin(t * pi) * sin(a),
                    c[2] - s[2] * cos(pi * t),
                )
                for a in angles(N)
            ]
            for t in seq(N // 2)
        ],
        m,
        p,
        True,
    )


def line(n, pts, r, m, p=None, loop=False, taper=0):
    d = b.data.curves.new(n, "CURVE")
    d.dimensions = "3D"
    d.bevel_depth = r
    d.bevel_resolution = 1
    sp = d.splines.new("POLY")
    sp.points.add(len(pts) - 1)
    for v, pt, t in zip(sp.points, pts, seq(len(pts) - 1)):
        v.co = (*pt, 1)
        v.radius = (1 - 0.97 * t) ** taper
    sp.use_cyclic_u = loop
    return obj(n, d, m, p)


def smooth(path, count=3):
    v = list(map(Vector, path))
    ext = [v[0]] + v + [v[-1]]
    pts = []
    for j in range(len(v) - 1):
        a, c, d, e = ext[j : j + 4]
        for k in range(count):
            t = k / count
            pts.append(
                c + 0.5 * t * ((d - a) + t * ((2 * a - 5 * c + 4 * d - e) + t * (-a + 3 * c - 3 * d + e)))
            )
    return pts + [v[-1]]


def tube(n, pts, r, m, p=None, ratio=1, axis=(0, 1, 0), N=10, fold=0):
    pts = list(map(Vector, pts))
    rows = []
    up = Vector(axis)
    for j, (point, w) in enumerate(zip(pts, r)):
        tangent = (pts[min(j + 1, len(pts) - 1)] - pts[max(j - 1, 0)]).normalized()
        right = tangent.cross(up).normalized()
        if right.length < 0.1:
            right = tangent.orthogonal().normalized()
        up = right.cross(tangent).normalized()
        rows.append(
            [
                point
                + w
                * (right * cos(a) - up * ratio * sin(a))
                * (1 + fold * (sin(6 * a + 0.47 * j) + 0.4 * cos(9 * a - j)))
                for a in angles(N)
            ]
        )
    sheet(n, rows, m, p, True)
    return rows


def wire(n, pts, r, m, p=None):
    line(n, smooth(pts), r, m, p)


def visor():
    def pane(a, t, out=0):
        q = abs(a)
        low = -0.068 + 0.044 * max(0, 1 - q / 0.31) + 0.031 * max(0, (q - 0.79) / 0.72)
        if i == 5 and a < 0:
            low += max(0, 1 - abs(q - 0.72) / 0.22) * 0.057 + max(0, 1 - abs(q - 0.99) / 0.09) * 0.025
        high = 0.063 + 0.028 * min(q, 0.92) - 0.023 * max(0, q - 1)
        return (
            (0.267 + out) * sin(a),
            (0.335 + out) * cos(a) + 0.008 * sin(t * pi),
            low + (high - low) * t,
        )

    for side in [-1, 1]:
        arcs = [side * 1.65 * u for u in seq(40)]
        sheet(
            "Shattered lens" if i == 5 else "Eclipse lens",
            [[pane(a, t) for a in arcs] for t in seq(4)],
            smoke if i == 2 else black,
            h,
        )
        for t in (0, 1):
            line("Lens rail", [pane(a, t, 0.001) for a in arcs], 0.005, metal, h)
            if t or i == 3:
                line("Lens rim", [pane(a, t, 0.006) for a in arcs], 0.0018, gold if i == 3 else trim, h)
        bands = choose(
            [(0.075, 0.78), (0.84, 1.27)],
            [(0.19, 0.54), (0.61, 1.37)],
            [(0.055, 0.42), (0.47, 1.08), (1.16, 1.4)],
            [(0.14, 0.95), (0.995, 1.29)],
            [(0.09, 0.42), (0.47, 0.59), (0.95, 1.24)] if side < 0 else [(0.11, 0.77), (0.89, 1.24)],
        )
        for j, (a, z) in enumerate(bands):

            def channel(u, t):
                return pane(side * (a + (z - a) * u), t + 0.086 * u if i == 4 else t, 0.005)

            line("Signal groove", [channel(u, 0.49) for u in seq(16)], 0.009, ghost if i != 2 else metal, h)
            line("Interrupted signal", [channel(u, 0.49) for u in seq(16)], 0.0047, cyan, h)
            if i in (1, 3):
                line("Echo", [channel(u, 0.36) for u in seq(10)], 0.0016, ghost, h)
        for k in range(3):
            line(
                "Calibration",
                [pane(side * (1.37 + k * 0.056), t, 0.007) for t in (0.37, 0.63)],
                0.002,
                trim,
                h,
            )
        for x, w, r, m in [
            (0.259, 0.023, 0.079, metal),
            (0.279, 0.011, 0.059, gold if i in (1, 3) else trim),
            (0.29, 0.009, 0.051, black),
            (0.298, 0.005, 0.02, ghost),
        ]:
            ball("Receiver", (side * x, 0.006, 0.004), (w, r, r), m, h, 16)
        line("Diode", [(side * 0.305, -0.008, 0.004), (side * 0.305, 0.02, 0.004)], 0.0032, cyan, h)
        if i in (3, 4):
            wire(
                "Eardrop",
                [(side * 0.26, -0.016, -0.09), (side * 0.277, 0.004, -0.16), (side * 0.27, 0.025, -0.29)],
                0.003,
                gold,
                h,
            )
            ball("Pear drop", (side * 0.27, 0.025, -0.26), (0.013, 0.013, 0.04), trim, h)
    if i == 5:
        for stroke in [
            [(0.72, 0.03), (0.59, 0.36), (0.76, 0.68), (0.71, 0.82), (0.83, 1)],
            [(0.59, 0.36), (0.43, 0.48), (0.36, 0.74), (0.19, 0.87)],
            [(0.76, 0.68), (1.03, 0.59), (1.22, 0.72)],
            [(0.59, 0.36), (0.88, 0.45), (0.97, 0.29), (1.25, 0.16)],
            [(0.43, 0.48), (0.31, 0.41), (0.24, 0.23)],
        ]:
            line("Stress fracture", [pane(-a, t, 0.013) for a, t in stroke], 0.0026, crack, h, taper=0.43)
        for a, t in [(0.6, 0.4), (0.82, 0.58), (0.96, 0.25)]:
            ball("Arc flash", pane(-a, t, 0.013), (0.006,) * 3, cyan, h, 8)
    if i == 2:
        for j in (-1, 1):
            ball("Closed eye", (j * 0.099, 0.203, 0), (0.049, 0.043, 0.041), skin, h)
            wire(
                "Lashes",
                [(j * 0.038, 0.253, -0.005), (j * 0.102, 0.25, -0.016), (j * 0.154, 0.215, -0.003)],
                0.003,
                ink,
                h,
            )


def hairdo():
    color = choose(
        (0.013, 0.012, 0.017),
        (0.049, 0.036, 0.035),
        (0.68, 0.69, 0.71),
        (0.45, 0.495, 0.58),
        (0.012, 0.016, 0.027),
    )
    hair = mat("Keratin " + str(i), color, 0.025, 0.56, grain=175)
    glint = mat("Overtone " + str(i), tuple(c * 1.33 + 0.016 for c in color), 0.16, 0.42)
    dark = mat("Roots " + str(i), tuple(c * 0.56 for c in color), 0.04, 0.55)

    def cap(a, t, lift=0):
        end = 1.14 + 0.69 * (1 - cos(a)) + 0.21 * sin(a) ** 2 + 0.046 * cos(6 * a)
        q = t * end
        return Vector(
            (
                (0.244 + lift) * sin(q) * sin(a),
                -0.027 + (0.347 + lift) * sin(q) * cos(a),
                0.048 + (0.349 + lift) * cos(q),
            )
        )

    sheet("Hairline", [[cap(a, t) for a in angles(48)] for t in seq(15)], hair, h, True)

    def lock(pts, w, up, m, r=0.38, fine=True):
        ts = seq(len(pts) - 1)
        rows = tube(
            "Marcel",
            pts,
            [0.0003 + w * (0.04 + 0.96 * sin(pi * t) ** 0.43) * (1 - t**3) ** 0.72 for t in ts],
            m,
            h,
            r,
            up,
            8,
        )
        if fine:
            for k in [1, 2, 3, 5, 6, 7]:
                line(
                    "Filament lock",
                    [v[k] for v in rows],
                    0.001 if k in (2, 6) else 0.00067,
                    glint if k in (2, 6) else dark,
                    h,
                    taper=0.52,
                )

    # Swept, overlapping sections with the part displaced across the crown.
    for k, a in enumerate(angles(43)):
        if i in (1, 3):
            continue
        if i == 4 and cos(a) > 0.22:
            end_trim = 0.54 + 0.11 * sin(a * 4)
        else:
            end_trim = 1.0
        length = choose(0.99, 0.975, 1.01, 1.04, 1.11) + rng.uniform(-0.035, 0.043)
        lift = rng.uniform(0.002, 0.019)
        pts = []
        for t in seq(14):
            u = 0.005 + length * t * end_trim
            curl = choose(0.95, -0.65, 0.16, -0.26, -1.12) * (1 - t) ** 1.28
            az = a + curl + 0.078 * sin(4 * t + a)
            pt = cap(az, u, lift + choose(0.048, 0.025, 0.063, 0.017, 0.041) * sin(pi * t) ** 2)
            if i in (3, 4):
                pt.x += 0.036 * sin(2 * pi * t) * sin(a)
            pts.append(pt)
        lock(pts, 0.037 if i != 3 else 0.033, (0, 0, 1), hair if k % 6 else dark, 0.44, k % 2 == 0)
    for s in [-1, 1]:
        if i in (1, 3):
            # Flow continuously from a tapered hairline over the occiput.
            for k in range(24):
                u = k / 23
                a = 1.49 * u
                side = sin(a)
                height = cos(a)
                pts = []
                for t in seq(22):
                    phi = 0.195 + 0.19 * sin(3 * a) - 0.26 * u**2 + t * 3.49 + 0.018 * sin(k * 5)
                    swell = 0.019 * sin(t * pi) + 0.009 * sin(k * 2.2)
                    x = s * (0.251 + swell) * side
                    y = -0.027 + (0.36 + swell) * cos(phi) * height
                    z = 0.043 + (0.381 + swell) * sin(phi) * height
                    if i == 1:
                        x += 0.072 * sin(t * pi * 1.6) * height**2
                        z += 0.002 * sin(t * pi * 1.3) * height
                    else:
                        x += s * 0.022 * sin(1.34 * t * pi) * height
                        z += 0.019 * sin(t * pi) * height
                    pts.append((x, y, z))
                lock(pts, 0.032, (0, 1, 0), hair if k % 7 else dark, 0.53)
        if i == 4:
            for k in range(12):
                t = k / 11
                path = [
                    (0.003 * s, 0.234 - 0.215 * t, 0.274 + 0.136 * t),
                    (0.059 * s, 0.308 - 0.184 * t, 0.218 + 0.189 * t),
                    (0.174 * s, 0.24 - 0.168 * t, 0.15 + 0.196 * t),
                    (0.243 * s, 0.172 - 0.125 * t, 0.09 + 0.159 * t),
                    (0.265 * s, 0.061 - 0.093 * t, -0.054 + 0.225 * t),
                    (0.242 * s, -0.1, -0.17 + 0.212 * t),
                ]
                path = [
                    (x + 0.012 * sin(2 * k + t0 * 3), y + 0.015 * sin(k * 3 + t0 * 3), z + 0.012 * cos(k))
                    for (x, y, z), t0 in zip(path, seq(5))
                ]
                lock(smooth(path, 4), 0.034, (0, 1, 0.8), hair if k % 5 else dark, 0.46)
        if i in (2, 5):
            for k in range(7):
                q = k / 6
                path = [
                    (s * (0.02 + 0.11 * q), 0.05, 0.399 - 0.04 * q),
                    (s * (0.074 + 0.124 * q), 0.216 - 0.11 * q, 0.32),
                    (s * (0.167 + 0.083 * q), 0.262 - 0.16 * q, 0.19),
                    (s * (0.216 + 0.061 * q), 0.204 - 0.16 * q, 0.057 - 0.035 * q),
                    (s * (0.198 + 0.066 * q), 0.212 - 0.18 * q, -0.057 - 0.087 * q + 0.07 * sin(k * 2)),
                ]
                if i == 5 and s > 0:
                    path = [
                        (x - 0.185 * t, y + 0.095 * t, z + 0.056 * t) for (x, y, z), t in zip(path, seq(4))
                    ]
                lock(smooth(path), 0.029, (0, 0.5, 1), hair, 0.41)
        if i in (3, 4):
            length = 0.87 if i == 3 else 1.31
            for k in range(13):
                a = 1.34 + 1.82 * k / 13
                off = rng.uniform(-0.1, 0.11)
                pts = [
                    (
                        s * ((0.25 + 0.135 * t) * sin(a) + 0.054 * sin(8 * t + a) * t),
                        -0.05 + 0.316 * cos(a) - 0.165 * t + 0.048 * sin(t * 7 + a),
                        0.22 - (length + off) * t,
                    )
                    for t in seq(18)
                ]
                lock(pts, 0.065, (sin(a) * s, cos(a), 0), hair if k % 4 else dark, 0.6, k % 3 == 0)
        if i == 4:
            b.context.view_layer.update()
            inv = h.matrix_local.inverted()
            for k in range(10):
                u = k / 9
                pts = [
                    (s * (0.147 + 0.091 * u), 0.057, 0.315),
                    (s * (0.222 + 0.047 * u), 0.185 - 0.13 * u, 0.126),
                    (s * (0.259 + 0.045 * u), 0.188 - 0.112 * u, -0.09),
                    (s * (0.239 + 0.115 * u), 0.278 - 0.16 * u, -0.322),
                    (s * (0.37 + 0.15 * u), 0.342 - 0.177 * u, -0.57),
                    (s * (0.391 + 0.162 * u), 0.393 - 0.197 * u, -0.818),
                    (s * (0.352 + 0.233 * u), 0.371 - 0.087 * u, -1.05 + 0.095 * sin(3 * k)),
                ]
                end = 1.55 + 0.21 * sin(4.3 * k) + 0.16 * u
                if s < 0:
                    pts = pts[:3] + [
                        inv @ Vector(q)
                        for q in [
                            (-0.372 - 0.12 * u, 0.34 - 0.056 * u, 2.35),
                            (-0.369 - 0.156 * u, 0.474 - 0.066 * u, 2.127),
                            (-0.46 - 0.135 * u, 0.446 - 0.014 * u, 1.91),
                            (-0.452 - 0.146 * u + 0.059 * sin(k), 0.406 + 0.068 * u, end),
                        ]
                    ]
                else:
                    pts = pts[:3] + [
                        inv @ Vector(q)
                        for q in [
                            (0.218 + 0.08 * u, 0.21 - 0.06 * u, 2.39),
                            (0.365 + 0.142 * u, 0.166 - 0.099 * u, 2.22),
                            (0.485 + 0.131 * u, 0.052, 1.98),
                            (0.501 + 0.131 * u, 0.09, end),
                        ]
                    ]
                lock(smooth(pts, 4), 0.033 + 0.009 * sin(k), (0, 1, 0), hair if k % 4 else glint, 0.54)
    if i == 3:
        for k in range(-2, 3):
            lock(
                [
                    (
                        k * 0.014,
                        -0.028 + 0.376 * cos(0.403 + t * 3.15),
                        0.05 + 0.405 * sin(0.403 + t * 3.15),
                    )
                    for t in seq(22)
                ],
                0.026,
                (0, 1, 0),
                hair,
            )
        for s in (-1, 1):
            for k in (0, 1):
                path = [
                    (s * 0.281 * sin(a), 0.352 * cos(a) - 0.022, 0.117 + 0.037 * sin(a * 2) + k * 0.012)
                    for a in [t * 1.54 for t in seq(30)]
                ]
                line("Brow circlet", path, 0.005 if k == 0 else 0.002, gold, h)
            for j in range(3):
                x = s * (0.21 + 0.029 * j)
                pts = [
                    (s * 0.247, -0.022, 0.047),
                    (s * 0.279, -0.064, 0.19),
                    (x, -0.089, 0.305),
                    (x + s * 0.024, -0.125, 0.469 - 0.053 * j),
                ]
                tube(
                    "Diadem", smooth(pts), [0.017 * (1 - t**3) + 0.0004 for t in seq(9)], gold, h, 0.52, N=8
                )
                line(
                    "Diadem inset",
                    smooth([(x, y + 0.014, z) for x, y, z in pts]),
                    0.004,
                    black,
                    h,
                    taper=0.6,
                )
    if i in (2, 5):
        for k in range(10):
            u = k / 9
            pts = [
                (-0.16 + 0.222 * u, 0.056, 0.374),
                (-0.14 + 0.26 * u, 0.227, 0.318),
                (-0.076 + 0.263 * u, 0.32 - 0.069 * u, 0.209),
                (0.018 + 0.213 * u, 0.347 - 0.136 * u, 0.11),
                (0.094 + 0.159 * u, 0.33 - 0.186 * u, 0.031 + 0.1 * sin(5 * u)),
            ]
            lock(smooth(pts), 0.023, (0, 0, 1), hair, 0.44)


def dress():
    X, Y, Z = h.location
    cx, cy = choose((0, 0.044), (0.044, 0.073), (0, 0.039), (-0.043, 0.064), (-0.175, 0.326))
    top = choose(2.247, 2.25, 2.423, 2.27, 2.314)
    width = choose(0.622, 0.648, 0.684, 0.609, 0.624)

    # Narrow throat and stand with stepped facing.
    def neck(t, a, r):
        return (
            cx + (X - cx) * t + r * sin(a),
            cy + (Y - 0.042 - cy) * t + r * 1.05 * cos(a),
            top - 0.174 + (Z - top + 0.074) * t,
        )

    sheet(
        "Neck",
        [[neck(t, a, 0.135 + 0.033 * (1 - t) ** 3) for a in angles(28)] for t in seq(6)],
        skin,
        root,
        True,
    )

    def collar(t, a):
        q = cos(a)
        w = 0.165 + 0.031 * t + 0.018 * sin(pi * t)
        return (
            cx * 0.35 + X * 0.65 + w * sin(a),
            cy * 0.32 + (Y - 0.054) * 0.68 + w * 1.04 * q,
            top
            - 0.045
            + t * choose(0.286, 0.239, 0.263, 0.21, 0.248)
            - max(0, q) ** 4 * (0.051 + 0.08 * t)
            + 0.039 * t * (1 - q),
        )

    for lower, upper, m in [(0, 1, leather), (0.21, 0.66, metal if i in [1, 3] else satin)]:
        rows = [[collar(lower + (upper - lower) * u, a) for a in angles(40)] for u in seq(6)]
        if lower:
            rows = [
                [(x + 0.006 * sin(a), y + 0.006 * cos(a), z) for (x, y, z), a in zip(row, angles(40))]
                for row in rows
            ]
        sheet("Throat guard", rows, m, root, True)
        for row in (rows[-1],):
            line("Binding", row, 0.005, gold if i == 3 else metal, loop=True)
    if i == 3:
        for t in (0.61, 0.8, 0.94):
            line(
                "Torque",
                [
                    (x + 0.009 * sin(a), y + 0.009 * cos(a), z)
                    for a in angles(44)
                    for x, y, z in [collar(t, a)]
                ],
                0.012 if t < 0.7 else 0.007,
                gold,
                loop=True,
            )
        for k in range(-8, 9):
            x, y, z = collar(0.72, 0.147 * k)
            ball(
                "Torque stud",
                (x + 0.015 * sin(0.147 * k), y + 0.015 * cos(0.147 * k), z),
                (0.007, 0.009, 0.019),
                trim,
                N=8,
            )
    # Replace the upper edge of the old coat. Keep lower lap and floor folds.
    coat = next(o for o in root.children if base(o) == "Long coat")
    for v in coat.data.vertices:
        if v.co.z > 1.76:
            u = min(1, (v.co.z - 1.76) / 0.44)
            v.co.y -= u * 0.045
            v.co.z = min(v.co.z, top - 0.068)

    def mantle(t, a):
        l, q = sin(a), cos(a)
        u = abs(l)
        # Bias-cut cloth with longitudinal pleats spreading away from the collar.
        fall = choose(0.379, 0.884, 0.438, 0.771, 0.355)
        scallop = 0.027 * sin(12 * a + t + 0.5) + 0.014 * sin(23 * a - 1.5 * t) + 0.018 * sin(7 * a + t)
        fullness = choose(0.47, 1, 0.54, 1.16, 0.54)
        drape = (t**1.32) * fullness * scallop
        if i in (2, 4):
            drape += 0.023 * sin(18 * a + t * 3) * sin(pi * t) ** 2
        blend = sin(1.65 * min(1, t * 1.87))
        w = 0.194 + (width - 0.194) * blend + (0.054 if i in (2, 4) else -0.004) * t**3 + drape
        depth = 0.192 + 0.176 * blend + 0.016 * t + drape
        if q > 0:
            depth -= 0.072 * max(0, l) * t
        depth += 0.08 * u * u * blend
        z = (
            top
            + 0.075
            - fall * t**1.41
            - 0.097 * t
            - 0.025 * sin(2 * a) * t
            - 0.113 * max(q, 0) ** 6 * t
            - 0.038 * t * sin(5 * a)
        )
        z += choose(0.065 * l, 0.071 * l, 0.12 * u**6, -0.07 * l, 0.19 * max(0, -l) ** 3) * t
        if i in (2, 4):
            z += 0.24 * max(q, 0) ** 2 * t
        x = cx * 0.8 + 0.2 * X + w * l
        y = cy * 0.8 + (Y - 0.04) * 0.2 + depth * q
        if i == 5:
            y += 0.09 * t * max(-l, 0)
            x += 0.034 * t
        # Ease the drape under the blank card and its hanging loop.
        y -= max(0, q) ** 2 * (0.077 + 0.024 * l) * min(1, t * 3)
        return Vector((x, y, z))

    rows = [[mantle(t, a) for a in angles(80)] for t in seq(16)]
    shell = sheet("Shoulder drape", rows, cloth, root, True)
    if i == 2:
        for j in range(2):
            cowl = []
            for t in seq(7):
                band = []
                for u in seq(38):
                    a = 2.35 * (u - 0.5)
                    v = 0.086 + 0.119 * t + 0.084 * j + 0.185 * cos(a) ** 3 + 0.1 * sin(a)
                    band.append(
                        mantle(v, a)
                        + Vector((sin(a) * 0.027, cos(a) * (0.029 + 0.016 * sin(pi * t)), 0.041))
                    )
                cowl.append(band)
            sheet("Cowl", cowl, coal if j == 0 else satin)
            line("Selvedge", cowl[-1], 0.004, metal)
    if i == 4:
        for k in (0, 1):
            thread = [
                mantle(0.11 + 0.23 * (1 - u * u) + 0.059 * k, u * 0.59) + Vector((0, 0.026, 0.012))
                for u in [2 * t - 1 for t in seq(24)]
            ]
            line("Locket chain", thread, 0.003, trim)
        x, y, z = thread[12]
        ball("Locket", (x, y, z - 0.034), (0.023, 0.012, 0.052), metal)
        ball("Locket stone", (x, y + 0.012, z - 0.034), (0.012, 0.007, 0.034), ghost)
    line("Corded hem", rows[-1], 0.008, metal if i != 3 else gold, loop=True)
    line(
        "Understitch",
        [mantle(0.964, a) for a in angles(80)],
        0.003,
        trim if i in (3, 4) else satin,
        loop=True,
    )
    for j in (-1, 1):

        def outer(t, a, offset=0.009):
            return mantle(t, a) + Vector((sin(a) * offset, cos(a) * offset, 0.009 * (1 - t)))

        # Contrasting lapels folded over the shoulder.
        edge = choose(0.94, 0.57, 0.92, 0.71, 0.82)

        def facing(t, u):
            a = j * ((0.36 + 0.45 * u) * (1 - t) + (0.042 + edge * u) * t + 0.22 * sin(pi * t))
            return outer(t * (1 - 0.175 * u), a, 0.014 + 0.016 * sin(u * pi))

        front = [[facing(t, u) for u in seq(10)] for t in seq(20)]
        sheet("Shawl facing", front, satin if i != 3 else leather)
        for k in [0, 10]:
            line("Lapel welt", [row[k] for row in front], 0.006, gold if i == 3 else metal)
        if i in (1, 3, 5):
            for tier in range(3 if i == 3 else 2):

                def pauldron(t, u):
                    a = j * (0.872 + 1.32 * u)
                    v = (0.188 + 0.167 * tier) + t * 0.248
                    pt = outer(v, a, 0.028 + 0.022 * t + 0.012 * tier)
                    pt.z += 0.017 + 0.049 * sin(pi * u) + (0.034 if i == 3 else 0.017) * sin(t * pi)
                    return pt

                panel = [[pauldron(t, u) for u in seq(17)] for t in seq(6)]
                pad = sheet("Articulated epaulet", panel, metal if tier == 0 else leather)
                lining = pad.modifiers.new("Welt", "SOLIDIFY")
                lining.thickness = 0.009
                lining.offset = 0
                bridge = [pt - Vector((0.08 * j, 0.021, 0.1)) for pt in panel[0]]
                sheet("Backing", [panel[0], bridge], leather)
                for k in (0, -1):
                    side = [row[k] for row in panel]
                    sheet(
                        "Epaulet fold", [side, [pt - Vector((0.035 * j, 0, 0.073)) for pt in side]], leather
                    )
                line("Shoulder edge", panel[-1], 0.006, gold if i == 3 else trim)
                for u in (0.12, 0.83):
                    ball("Fastener", pauldron(0.85, u), (0.014,) * 3, gold if i == 3 else trim, N=8)
        if i == 3:
            for n in range(3):
                pts = []
                for u in seq(24):
                    a = j * (0.18 + 0.716 * u)
                    t = 0.323 + 0.105 * n + (0.35 - 0.055 * n) * sin(pi * u)
                    pt = outer(t, a, 0.058)
                    pt.z += 0.044
                    pts.append(pt)
                for pt in [pts[0], pts[-1]]:
                    ball("Clasp", pt, (0.012,) * 3, gold, N=8)
                line("Festoon", pts, 0.0036, gold if i == 3 else metal)
                if i == 3:
                    for pt in pts[1:-1:3]:
                        ball("Chain bead", pt, (0.006, 0.006, 0.01), gold, N=6)
        for k in range(3 if j > 0 else 0):
            ball(
                "Lapel stud",
                facing(0.61 + k * 0.078, 0.24),
                (0.011, 0.011, 0.011),
                gold if i == 3 else trim,
                N=8,
            )
    # Seat number engraved as a row of short metal ticks on the left tab.
    tab = mantle(0.71, -0.44) + Vector((-0.017, 0.039, 0.021))
    for k in range(i):
        p = tab + Vector((-0.016 * k, 0.021 - 0.006 * k, 0))
        line("Rank", [p, p + Vector((-0.021, 0.002, 0.046))], 0.004, gold if i == 3 else trim)
    if i == 3:
        x, y, z = mantle(0.62, 0)
        for m, r in [(gold, 0.064), (black, 0.053), (ghost, 0.036)]:
            y += 0.012
            ball("Onyx", (x, y, z), (r, 0.016, r * 1.55), m, N=12)
        line("Shard", [(x, y + 0.02, z - 0.025), (x, y + 0.02, z + 0.029)], 0.004, cyan)
    # Badge suspension runs behind the existing pickable ring.
    tag = next(o for o in root.children if base(o) == "Blank_ID").location
    f = tag + Vector((0, -0.017, 0.246))
    wire("Badge keeper", [f, f + Vector((0.008, -0.032, 0.061)), mantle(0.18, 0.79)], 0.009, leather)
    if i != 5:
        arms(cx, cy, top)
    else:
        ball("Wrist lining", (-1.115, 1.586, 2.018), (0.076, 0.065, 0.064), leather)


def sleeve(pts, radius, mechanical=False):
    path = smooth(pts, 4)
    rs = [v.x for v in smooth([(r, 0, 0) for r in radius], 4)]
    rows = tube(
        "Bias sleeve",
        path,
        [r * (1 + 0.046 * sin(j * 2.34)) for j, r in enumerate(rs)],
        cloth,
        axis=(0, 0, 1),
        N=20,
        fold=0.046,
    )
    for k in (2, 8, 14):
        line("Sleeve seam", [row[k] for row in rows[1:-2]], 0.0028, satin)
    for k in (-5, -4, -2):
        line("Sleeve tab", rows[k], 0.006, metal if k != -4 else gold if i == 3 else trim, loop=True)
    sheet(
        "Gauntlet",
        [[p.lerp(c, -0.055) for p in row] for row, c in zip(rows[-5:-1], path[-5:-1])],
        metal if mechanical else leather,
        root,
        True,
    )


def arms(cx, cy, top):
    for j in [-1, 1]:
        shoulder = (cx + j * 0.399, cy, top - 0.162)
        if i in (1, 2) and j == 1:
            wrist = (0.676, 0.394, 2.063) if i == 1 else (0.559, 0.415, 2.33)
            pts = [
                shoulder,
                (0.56, 0.106, 1.903),
                (0.722, 0.167, 1.728),
                (0.774, 0.217, 1.706),
                (0.768, 0.296, 1.812),
                (0.727, 0.356, 1.941),
                wrist,
            ]
            if i == 2:
                pts = [
                    shoulder,
                    (0.642, 0.116, 1.922),
                    (0.705, 0.217, 1.766),
                    (0.735, 0.313, 1.816),
                    (0.706, 0.355, 2.019),
                    (0.639, 0.376, 2.205),
                    wrist,
                ]
            sleeve(pts, [0.148, 0.168, 0.151, 0.145, 0.133, 0.104, 0.072], i == 1)
            if i == 1:
                hand(wrist, (-0.105, 0.015, 0.16), (0.87, 0.22, 0.48), True)
            else:
                hand(wrist, (-0.098, -0.044, 0.165), (-0.47, 0.89, -0.1), False)
        elif i == 4 and j == -1:
            sleeve(
                [
                    shoulder,
                    (-0.602, 0.13, 1.866),
                    (-0.633, 0.235, 1.618),
                    (-0.56, 0.378, 1.566),
                    (-0.443, 0.467, 1.703),
                    (-0.34, 0.488, 1.832),
                    (-0.266, 0.48, 1.92),
                ],
                [0.15, 0.163, 0.149, 0.146, 0.134, 0.108, 0.073],
            )
            hand((-0.266, 0.48, 1.92), (0.121, 0.001, 0.139), (-0.72, 0, 0.72), False)
        else:
            pts = [
                shoulder,
                (cx + j * 0.56, 0.122, top - 0.314),
                (j * 0.583, 0.196, 1.62),
                (j * 0.549, 0.255, 1.493),
                (j * 0.43, 0.426, 1.426),
                (j * 0.315, 0.553, 1.38),
                (j * 0.22, 0.625, 1.346),
            ]
            sleeve(pts, [0.14, 0.166, 0.159, 0.148, 0.132, 0.113, 0.071])
            ball("Gloved palm", (j * 0.158, 0.664, 1.337), (0.11, 0.078, 0.046), leather)
            for k in range(4):
                y = 0.607 + 0.036 * k
                tube(
                    "Gloved finger",
                    [
                        (j * 0.164, y, 1.34),
                        (j * 0.088, y + 0.014, 1.33),
                        (j * 0.043, y + 0.018, 1.309),
                        (j * (0.022 + 0.008 * abs(k - 2)), y + 0.016, 1.29),
                    ],
                    [0.019, 0.017, 0.014, 0.004],
                    leather,
                    N=8,
                )
            tube(
                "Thumb",
                [(j * 0.18, 0.695, 1.346), (j * 0.121, 0.756, 1.332), (j * 0.098, 0.754, 1.308)],
                [0.026, 0.022, 0.004],
                leather,
            )


def hand(origin, direction, across, mech):
    start = Vector(origin)
    v = Vector(direction).normalized()
    u = Vector(across)
    u = (u - v * u.dot(v)).normalized()
    n = v.cross(u)
    if n.y < 0:
        n = -n
    if i == 2 and n.x < 0:
        n = -n

    def loc(x, t, z):
        return start + x * u + t * v + n * z

    m = metal if mech else skin
    tube(
        "Carpus",
        [loc(0, t, 0) for t in (-0.062, 0, 0.064, 0.123, 0.164, 0.177)],
        [0.052, 0.058, 0.079, 0.08, 0.069, 0.021],
        leather if mech else skin,
        ratio=0.57,
        axis=n,
        N=16,
    )
    if mech:
        for k in range(4):
            x = (k - 1.5) * 0.036
            tube(
                "Metacarpal plate",
                [loc(x * 0.63, 0.022, 0.029), loc(x, 0.082, 0.042), loc(x, 0.149, 0.031)],
                [0.012, 0.021, 0.014],
                metal,
                ratio=0.46,
                axis=n,
                N=8,
            )
            line(
                "Tendon",
                [loc(x * 0.63, 0.026, 0.036), loc(x, 0.082, 0.052), loc(x, 0.149, 0.039)],
                0.0026,
                trim,
            )
        line("Wrist status", [loc(-0.039, 0.022, 0.036), loc(0.025, 0.022, 0.036)], 0.004, cyan)
    for k in range(5):
        x = (k - 1.5) * 0.039
        length = [0.148, 0.162, 0.146, 0.111, 0.102][k]
        bend = choose(0.06 + 0.013 * k, 0.062, 0.054, 0.036, 0.044)
        if k == 4:
            pts = [
                loc(-0.044, 0.042, 0),
                loc(-0.085, 0.073, -0.022),
                loc(-0.11, 0.113, -0.046),
                loc(-0.11, 0.15, -0.072),
            ]
        else:
            pts = [loc(x * (1 + t * 0.64), 0.143 + length * t, -bend * t * t) for t in (0, 0.43, 0.76, 1)]
        if mech:
            for a, z in zip(pts, pts[1:]):
                ball("Gimbal", a, (0.018,) * 3, gold, N=10)
                tube(
                    "Ceramic digit",
                    [a.lerp(z, t) for t in (0.09, 0.21, 0.77, 0.9)],
                    [0.013, 0.018, 0.016, 0.012],
                    metal,
                    axis=n,
                    N=8,
                )
                line("Servo", [a + n * 0.018, z + n * 0.014], 0.003, trim)
            ball("End pad", pts[-1], (0.015,) * 3, leather, N=8)
        else:
            points = smooth(pts, 2)
            tube("Finger", points, [0.023, 0.021, 0.019, 0.017, 0.016, 0.013, 0.004], skin, axis=n, N=10)
            line("Nail", [pts[-2].lerp(pts[-1], t) + n * 0.012 for t in (0.22, 0.72)], 0.006, liptint)


for i in range(1, 6):
    rng = random.Random(1024 + i)
    root = S.objects[f"Warden_{i:02}"]
    h = next(o for o in root.children if base(o) == "Head")
    retain = ["Head", "Blank_ID", "ID edge", "Clip", "Seal", "Invitation", "Long coat", "Draped lap"]
    if i == 5:
        retain += ["Rest palm", "Rest digit", "Cut sleeve", "Welt", "Crease"]
    for o in list(h.children_recursive)[::-1]:
        b.data.objects.remove(o, do_unlink=True)
    for o in list(root.children):
        if base(o) not in retain:
            for child in list(o.children_recursive)[::-1]:
                b.data.objects.remove(child, do_unlink=True)
            b.data.objects.remove(o, do_unlink=True)
    cloth = choose(ink, coal, velvet, mourning, serge)
    for o in root.children_recursive:
        if base(o) in ("Draped lap", "Long coat", "Cut sleeve"):
            o.active_material = cloth
        elif base(o) in ("Rest palm", "Rest digit", "Phalanx", "Opposition", "Offering palm"):
            o.active_material = skin5
        elif base(o) in ("Welt",):
            o.active_material = metal
    h.location = choose(
        (0.038, 0.174, 2.684),
        (0.132, 0.235, 2.656),
        (0, 0.1, 2.89),
        (-0.107, 0.195, 2.702),
        (-0.227, 0.492, 2.749),
    )
    h.rotation_euler = choose(
        (-0.063, -0.05, -0.421),
        (-0.31, 0.18, 0.112),
        (0.026, -0.019, 0.041),
        (-0.335, -0.22, -0.257),
        (-0.315, 0.104, 0.455),
    )
    h.scale = (0.935,) * 3
    skin = (
        skin5
        if i == 5
        else mat(
            "Complexion " + str(i),
            choose(
                (0.325, 0.177, 0.115),
                (0.364, 0.225, 0.19),
                (0.52, 0.344, 0.299),
                (0.503, 0.334, 0.307),
                None,
            ),
            r=0.59,
            grain=175,
        )
    )
    face = mesh("Anatomy", heads[i - 1], faces, skin, h)
    face.data.materials.append(liptint)
    for j in lips:
        face.data.polygons[j].material_index = 1
    sub = face.modifiers.new("Finishing", "SUBSURF")
    sub.levels = 0
    sub.render_levels = 1
    visor()
    hairdo()
    dress()
b.context.view_layer.update()
b.context.preferences.filepaths.save_version = 0
S.render.filepath = "//"
b.ops.outliner.orphans_purge(do_recursive=True)
b.ops.wm.save_as_mainfile(filepath=str(D / "sixth.blend"), compress=False)

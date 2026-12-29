"""Optional. Rebuild the fitted heads from MPFB's CC0 data folder."""

from pathlib import Path
import gzip, json, sys

data = Path(sys.argv[1])
base = (data / "3dobjs/base.obj").read_text()
assert "CC0" in base[:500]
V = [list(map(float, row.split()[1:])) for row in base.splitlines() if row.startswith("v ")]
F = [
    [int(i.split("/")[0]) - 1 for i in row.split()[1:]]
    for row in base.split("g body\n")[1].split("\ng ")[0].splitlines()
    if row.startswith("f ")
]
F = [f for f in F if min(V[i][1] for i in f) > 5.94]
ids = sorted(set(sum(F, [])))
index = {j: i for i, j in enumerate(ids)}
faces = [[index[j] for j in f] for f in F]
heads = []
for seat in range(5):

    def vary(*args):
        return args[seat]

    vs = [p[:] for p in V]

    def morph(path, w):
        with gzip.open(data / ("targets/" + path + ".target.gz"), "rt") as src:
            for line in src:
                i, *delta = line.split()
                for j, val in enumerate(delta):
                    vs[int(i)][j] += float(val) * w

    for sex, w in [
        ("male", vary(0.93, 0.68, 0.33, 0.04, 0.57)),
        ("female", vary(0.07, 0.32, 0.67, 0.96, 0.43)),
    ]:
        for origin, amount in [
            ("asian", vary(0.42, 0.18, 0.34, 0.52, 0.64)),
            ("caucasian", vary(0.58, 0.82, 0.66, 0.48, 0.36)),
        ]:
            age = vary(0.22, 0.46, 0.33, 0.1, 0.04)
            for label, mix in [("young", 1 - age), ("old", age)]:
                morph(f"macrodetails/{origin}-{sex}-{label}", amount * w * mix)
    morph("chin/chin-width-incr", vary(0.42, 0.14, 0.06, -0.14, 0.13))
    morph("chin/chin-bones-incr", vary(0.4, 0.17, 0.32, -0.22, 0.06))
    morph("nose/nose-curve-convex", vary(0.18, 0.53, 0.24, -0.22, -0.11))
    morph("mouth/mouth-angles-down", vary(0.22, 0.55, 0.05, 0.78, 0.09))
    for side in ("l", "r"):
        morph(f"cheek/{side}-cheek-bones-incr", vary(0.33, 0.55, 0.58, 0.28, 0.25))
        morph(f"cheek/{side}-cheek-volume-decr", vary(0.26, 0.48, 0.31, 0.07, 0.17))
    for side in ("left", "right"):
        morph("expression/units/caucasian/eye-" + side + "-closure", vary(0.12, 0.94, 0.1, 0.78, 0.15))
    morph("expression/units/caucasian/mouth-compression", vary(0.51, 0.05, 0.21, 0.09, 0))
    morph("expression/units/caucasian/mouth-open", vary(0, 0.04, 0, 0.04, 0.14))
    tip = max(ids, key=lambda j: vs[j][2])
    z0 = vs[tip][2]
    chin = min((j for j in ids if V[j][2] > 1.13), key=lambda j: vs[j][1])
    h = max(vs[j][1] for j in ids) - vs[chin][1]
    k = vary(0.675, 0.681, 0.69, 0.672, 0.666) / h
    anchor = sum(vs[j][1] for j in (0, 6784)) / 2
    pts = [
        tuple(round(q, 5) for q in (-vs[j][0] * k, (vs[j][2] - z0) * k + 0.326, (vs[j][1] - anchor) * k))
        for j in ids
    ]
    print(
        seat,
        len(pts),
        k,
        [(min(q), max(q)) for q in zip(*pts)],
        pts[index[tip]],
        pts[index[chin]],
        pts[index[0]],
    )
    heads.append(pts)
# Tag vermilion and mouth cavity in the unposed topology
lips = []
for i, f in enumerate(F):
    x, z, y = [sum(q) / len(f) for q in zip(*(V[j] for j in f))]
    if (
        abs(x) < 0.255
        and y > 1.39
        and abs(z - 6.594 + 0.018 * abs(x) / 0.25) < 0.091 * (1 - (x / 0.264) ** 2) ** 0.72
    ):
        lips.append(i)
Path("faces.json.gz").write_bytes(
    gzip.compress(json.dumps([faces, heads, lips], separators=(",", ":")).encode(), mtime=0)
)

"""Sanity checks for the compact KPR2 poses, from unity/SixthSeat. No Blender required."""
import json
import math
import struct
from pathlib import Path

nodes = json.loads(Path("Assets/StreamingAssets/Mixiang/nodes.json").read_text())["nodes"]
with Path("Assets/Resources/KeeperMotion.bytes").open("rb") as f:
    assert f.read(4) == b"KPR2"
    for seat in range(1, 6):
        count, *_ = struct.unpack("<I3f", f.read(16))
        groups = f.read(count)
        assert set(groups) == set(range(6))
        cup = nodes[f"RT_Cup_{seat:02}"]
        # Inverse of the yaw-only cup frame after the glTF handedness conversion.
        a = -2 * math.atan2(cup["rotationXYZW"][1], cup["rotationXYZW"][3])
        c, s = math.cos(a), math.sin(a)
        reach_error = 0
        closest = math.inf
        for group in groups:
            if group < 3:
                continue
            f.read(1)
            for k in range(9):
                u, v, w, *_ = struct.unpack("<6h", f.read(12))
                x, y, z = (c*u-s*w)/10000, (s*u+c*w)/10000, v/10000
                # Approximate envelopes from the authored table and porcelain profiles.
                assert not (math.hypot(x, 3.24-y) < 2.64 and 1.345 < z < 1.57)
                r = math.hypot(x, 1.22-y)
                assert not (r < .358 and 1.56 < z < 1.64)
                height = z - 1.605 - (.385 if k == 8 else 0)
                if 0 < height < .27:
                    assert r >= min(.12 + height*.56, .204 + (height-.15)*.2)
                if group >= 4:
                    if k == 7:
                        grip = (x, y, z+.385)
                        gap = math.hypot(1.22-y, math.hypot(x-.227, height-.16)-.078)-.018
                        closest = min(closest, gap)
                    if k == 8:
                        reach_error = max(reach_error, math.dist(grip, (x,y,z)))
        assert -.001 < closest < .002 and reach_error < .0002
        print(f"seat {seat}: handle gap {closest:.6f}, maximum baked grip drift {reach_error:.6f}")
    assert not f.read(1)

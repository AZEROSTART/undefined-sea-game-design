"""Keep the base GLB's non-character triangles, including its choice of quad diagonals."""

from pathlib import Path
import json
import struct


def read(path):
    raw = bytearray(path.read_bytes())
    length = struct.unpack_from("<I", raw, 12)[0]
    doc = json.loads(raw[20 : 20 + length].decode())
    nodes = {
        node["name"]: doc["meshes"][node["mesh"]]["primitives"]
        for node in doc["nodes"]
        if "mesh" in node and not node["name"].startswith("RT_Guest")
    }

    def span(i):
        a = doc["accessors"][i]
        view = doc["bufferViews"][a["bufferView"]]
        assert "byteStride" not in view and not a.get("byteOffset")
        start = 28 + length + view.get("byteOffset", 0)
        return memoryview(raw)[start : start + view["byteLength"]], (
            a["count"],
            a["type"],
            a["componentType"],
        )

    return raw, doc, nodes, span


def preserve(path):
    _, original, ref, before = read(path.parent.parent.parent / "portrait/runtime/sixth.glb")
    raw, candidate, meshes, after = read(path)
    assert len(ref) == 26 and meshes.keys() == ref.keys()
    for name in ref:
        assert len(ref[name]) == len(meshes[name])
        for old, new in zip(ref[name], meshes[name]):
            assert original["materials"][old["material"]] == candidate["materials"][new["material"]]
            assert old["attributes"].keys() == new["attributes"].keys() == {"POSITION", "NORMAL"}
            assert before(old["attributes"]["POSITION"]) == after(new["attributes"]["POSITION"])
    # One accessor can be shared across multiple meshes, including the seats.
    # Rebuild references rather than overwriting a shared range in place.
    accessors, views, cache = [], [], {}
    binary = bytearray()

    def transfer(is_guest, index):
        key = (is_guest, index)
        if key not in cache:
            doc, source = (candidate, after) if is_guest else (original, before)
            acc = doc["accessors"][index].copy()
            view = doc["bufferViews"][acc["bufferView"]].copy()
            payload, _ = source(index)
            view["byteOffset"] = len(binary)
            acc["bufferView"] = len(views)
            cache[key] = len(accessors)
            binary.extend(payload)
            binary.extend(bytes(-len(binary) % 4))
            views.append(view)
            accessors.append(acc)
        return cache[key]

    for node in candidate["nodes"]:
        if "mesh" not in node:
            continue
        for j, prim in enumerate(candidate["meshes"][node["mesh"]]["primitives"]):
            guest = node["name"].startswith("RT_Guest")
            src = prim if guest else ref[node["name"]][j]
            prim["indices"] = transfer(guest, src["indices"])
            prim["attributes"] = {k: transfer(guest, x) for k, x in src["attributes"].items()}
    candidate.update(accessors=accessors, bufferViews=views, buffers=[dict(byteLength=len(binary))])
    js = json.dumps(candidate, separators=(",", ":")).encode()
    js += b" " * (-len(js) % 4)
    path.write_bytes(
        struct.pack("<4sIII4s", b"glTF", 2, 28 + len(js) + len(binary), len(js), b"JSON")
        + js
        + struct.pack("<I4s", len(binary), b"BIN\0")
        + binary
    )

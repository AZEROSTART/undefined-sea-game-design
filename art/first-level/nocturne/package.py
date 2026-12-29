"""Package from the nocturne folder after rendering and GLB read-back."""

from pathlib import Path
import gzip, json, re, struct, subprocess
from PIL import Image


def geometry(path):
    raw = path.read_bytes()
    length = struct.unpack_from("<I", raw, 12)[0]
    doc = json.loads(raw[20 : 20 + length])
    binary = raw[28 + length :]

    def accessor(i):
        acc = doc["accessors"][i]
        view = doc["bufferViews"][acc["bufferView"]]
        offset = view.get("byteOffset", 0)
        return binary[offset : offset + view["byteLength"]]

    def primitive(p):
        return (
            doc["materials"][p["material"]],
            accessor(p["indices"]),
            {k: accessor(v) for k, v in p["attributes"].items()},
        )

    return {
        node["name"]: [primitive(p) for p in doc["meshes"][node["mesh"]]["primitives"]]
        for node in doc["nodes"]
        if "mesh" in node and not node["name"].startswith("RT_Guest")
    }


reference = geometry(Path("../portrait/runtime/sixth.glb"))
candidate = geometry(Path("runtime/sixth.glb"))
assert len(reference) == 26 and reference.keys() == candidate.keys()
for name in reference:
    assert reference[name] == candidate[name], name
print("26 unchanged meshes and materials verified")


def clean_src():
    path = Path("sixth.blend")
    data = path.read_bytes()
    if data.startswith(b"BLENDER"):
        path.write_bytes(subprocess.check_output(["zstd", "-q", "-c"], input=data))
    else:
        data = subprocess.check_output(["zstd", "-dc", str(path)])
    assert data.startswith(b"BLENDER") and subprocess.check_output(["zstd", "-dc", str(path)]) == data
    return data


def strip(name):
    p = Path(name + ".png")
    with Image.open(p) as im:
        rgb = im.convert("RGB")
        rgb.info.clear()
    rgb.save(p)
    return rgb


if __name__ == "__main__":
    raw = clean_src()
    shots = [strip(f"Seat{i}") for i in range(1, 6)]
    for name in ("Survey", "Reach", "Hand", "runtime/Hero", "runtime/Survey"):
        strip(name)
    pair = Image.new("RGB", (1600, 1920))
    for k, im in enumerate([strip("Old"), strip("Hero")]):
        assert im.size == (1600, 960)
        pair.paste(im, (0, 960 * k))
    pair.save("Comparison.png")
    line = Image.new("RGB", (2400, 540))
    for i, im in enumerate(shots):
        assert im.size == (1024, 1152)
        line.paste(im.resize((480, 540), Image.Resampling.LANCZOS), (480 * i, 0))
    line.save("Five.png")
    pattern = rb"(?i)/(?:users|private|volumes|home|var/folders|tmp|applications)/|[a-z]:\\users\\|ghp_\w{30}|sk-[\w-]{24}|BEGIN [A-Z ]*PRIVATE KEY|@[a-z]+mail\.com"
    for data in [raw, gzip.decompress(Path("faces.json.gz").read_bytes())] + [
        p.read_bytes() for p in [*Path(".").glob("*.png"), *Path("runtime").glob("*")]
    ]:
        assert not re.search(pattern, data)
    for p in [*Path(".").glob("*.png"), *Path("runtime").glob("*.png")]:
        with Image.open(p) as im:
            assert not im.info
            im.verify()
    print("Metadata and zstd checks passed")

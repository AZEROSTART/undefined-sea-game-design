"""Bake from the original nocturne Blender file, without changing the shipping GLB.
Run from unity/SixthSeat. See docs/keeper-motion/README.md for the source revision.
All art coordinates below are in the cup frame (lateral, towards table, up).
"""
import bpy
import json
import struct
import hashlib
from mathutils import Matrix, Vector, Quaternion, kdtree
from pathlib import Path


V = Vector
scene = bpy.context.scene
source = Path("Assets/StreamingAssets/Mixiang/sixth.glb").read_bytes()
assert hashlib.sha256(source).hexdigest() == '2b1bc9b700e124c75a8c430515c67a4d9b098999e3f9dad9a2efdf8f8717857e'
end = 20 + struct.unpack_from('<I', source, 12)[0]
doc = json.loads(source[20:end])
binary = memoryview(source)[end+8:]


def vectors(name, attribute):
    node = next(n for n in doc['nodes'] if n['name'] == name)
    for prim in doc['meshes'][node['mesh']]['primitives']:
        a = doc['accessors'][prim['attributes'][attribute]]
        b = doc['bufferViews'][a['bufferView']]
        offset = a.get('byteOffset', 0) + b.get('byteOffset', 0)
        for i in range(a['count']):
            x, z, y = struct.unpack_from('<3f', binary, offset+i*b.get('byteStride', 12))
            yield V((x, -y, z))


def base(o):
    return o.name.split('.')[0]


# Match the curve evaluation of the static exporter. KD matching handles
# split normals, material boundaries and the longitudinal hair decimation.
for o in scene.objects:
    if o.type != 'CURVE':
        continue
    d = o.data
    d.bevel_resolution = 0
    s = d.splines[0]
    if len(s.points) > 40:
        pts = [tuple(p.co) for p in s.points][::2]
        loop = s.use_cyclic_u
        d.splines.clear()
        s = d.splines.new('POLY')
        s.points.add(len(pts)-1)
        for p, v in zip(s.points, pts):
            p.co = v
        s.use_cyclic_u = loop
bpy.context.view_layer.update()
graph = bpy.context.evaluated_depsgraph_get()


def average(ps):
    return sum(ps, V()) / len(ps)


def bind(i):
    root = scene.objects[f'Warden_{i:02}']
    cup = scene.objects[f'Cup_{i:02}']
    heading = cup.matrix_world.to_3x3()
    inv = heading.transposed()
    origin = root.matrix_world.translation
    head = next(o for o in root.children if base(o) == 'Head')
    neck = inv @ (head.matrix_world.translation - origin) + V((0, -.05, -.26))
    parts, lookup, digits = [], [], []
    for o in root.children_recursive:
        name = base(o)
        if o.type not in ('MESH', 'CURVE') or name in ('Filament lock','Blank_ID','ID edge','Clip','Seal'):
            continue
        ev = o.evaluated_get(graph)
        mesh = ev.to_mesh()
        ps = [inv @ (o.matrix_world @ v.co - origin) for v in mesh.vertices]
        ev.to_mesh_clear()
        if not ps:
            continue
        mid = average(ps)
        side = (root.matrix_world.inverted() @ (origin + heading @ mid)).x
        kind = 'chest'
        if o in head.children_recursive:
            kind = 'head'
        elif name in ('Wrist lining','Offering palm','Opposition','Phalanx','Draped lap'):
            kind = 'static'
        elif name in ('Bias sleeve','Cut sleeve','Gauntlet','Sleeve seam','Sleeve tab','Welt','Crease'):
            if side > 0:
                kind = 'sleeve'
                if name in ('Bias sleeve','Cut sleeve'):
                    n = 24 if i == 5 else 20
                    centers = [average(ps[k:k+n]) for k in range(0, len(ps), n)]
            elif i == 5:
                kind = 'static'
        elif side > 0 and name in ('Gloved palm','Rest palm','Carpus','Metacarpal plate','Tendon','Wrist status'):
            kind = 'palm'
        elif side > 0 and name in ('Gloved finger','Rest digit','Thumb','Ceramic digit','Finger','Nail','Gimbal','End pad','Servo'):
            kind = 'digit'
            if name in ('Finger','Thumb','Rest digit','Gloved finger','Gimbal','End pad'):
                digits.append((o.name, ps))
        lookup.extend((p, len(parts)) for p in ps)
        parts.append((kind, o.name, ps))

    tree = kdtree.KDTree(len(lookup))
    for k, (p, _) in enumerate(lookup):
        tree.insert(p, k)
    tree.balance()
    points, groups, bad = [], [], {}
    for pt in vectors(f'RT_Guest_{i:02}', 'POSITION'):
        q = inv @ pt
        _, idx, dist = tree.find(q)
        kind, name, ps = parts[lookup[idx][1]]
        if dist > .0001:
            bad[name] = bad.get(name, 0) + 1
        points.append(q)
        groups.append((kind, name))
    assert all(name.startswith("Draped lap") for name in bad)
    print('bind', i, len(points), 'unmatched', bad, 'neck', neck, 'sleeve', centers[0], centers[-1])
    return heading, neck, centers, points, groups, digits, parts


def curve(pts, t):
    x = max(0, min(1, t)) * (len(pts)-1)
    j = min(int(x), len(pts)-2)
    u = x-j
    a,b,c,d = [pts[min(max(k,0),len(pts)-1)] for k in range(j-1,j+3)]
    return b + .5*u*((c-a)+u*((2*a-5*b+4*c-d)+u*(3*(b-c)+d-a)))


def frame(u, v):
    y = v.normalized()
    z = u.cross(y).normalized()
    return Matrix((y.cross(z), y, z)).transposed()


def transport(path):
    # Parallel-transport the sleeve sections instead of rotating each about the
    # shoulder. This keeps the seam on the outside through a deep elbow bend.
    out = []
    for j in range(len(path)):
        tangent = (path[min(j+1,len(path)-1)]-path[max(j-1,0)]).normalized()
        q = prev.rotation_difference(tangent) @ out[-1] if j else Quaternion()
        out.append(q)
        prev = tangent
    return out


def bind_sections(parts, centers):
    # A seam follows its actual source ring even where neighbouring rings cross.
    rings = kdtree.KDTree(4096)
    for kind,name,ps in parts:
        if name.split('.')[0] in ('Bias sleeve','Cut sleeve') and kind == 'sleeve':
            for k,p in enumerate(ps):
                rings.insert(p, k*len(centers)//len(ps))
    rings.balance()
    return rings


def bind_digits(digits, i):
    digits.sort()
    if i == 1:
        return [[average(ps) for name,ps in digits[5+j*3:8+j*3]]+[average(digits[j][1])] for j in range(5)]
    paths = []
    for name, ps in digits:
        n = {'Finger':10,'Gloved finger':8,'Rest digit':12,'Thumb':10}[name.split('.')[0]]
        paths.append([average(ps[k:k+n]) for k in range(0,len(ps),n)])
    return paths


def grip(k, p, t, curl, i):
    # Index and middle hook through the clear space inside the handle.
    # The thumb approaches from the opposite side, above the upper fillet.
    if k == 4 and i == 1:
        q = [p, V((.349,1.119,1.788)), V((.329,1.155,1.793)), V((.306,1.1875,1.795))]
    elif k == 4:
        q = [p, V((.341,1.098,1.826)), V((.303,1.145,1.841)), V((.286,1.204,1.83))]
    else:
        h = (1.789,1.752,1.714,1.682)[k]
        x = (.258,.257,.303,.331)[k]
        q = [p, V((.352,1.25,h)), V((x+.033,1.276,h)), V((x,1.211 if k < 2 else 1.248,h-.009))]
    return p.lerp(curve(q,t),curl) + V((0,.123*t*(1-curl),0))


def limb(paths, p, group, rings):
    kind, name = group
    if kind == 'sleeve':
        return (rings.find(p)[1], None)
    if kind == 'palm':
        return (None, None)
    # Closest point on the joint chains assigns a longitudinal parameter.
    best = 10
    for k, line in enumerate(paths):
        for j,(a,b) in enumerate(zip(line,line[1:])):
            d = b-a
            u = max(0,min(1,(p-a).dot(d)/d.length_squared))
            v = a.lerp(b,u)
            if (p-v).length < best:
                best = (p-v).length
                sample = (k, (j+u)/(len(line)-1), v, d)
    return (None, sample)


def key(i, centers, paths, t, lift):
    # Explicit clearances for hands starting on the lap, and for the two
    # already raised hands (brass prosthesis and hand at the temple).
    shoulder, wrist = centers[0], centers[-1]
    elbow = centers[len(centers)//2]
    j = i-1
    base_contact = V(((.363,.363,.3825,.3825,.357)[j], 1.22-(.16 if i<=2 else .094),1.723 if i==1 else 1.764))
    contact = base_contact + V((0,0,lift))
    clear = [(.83,.14,2.04),(.76,.39,2.16),(.52,.282,1.385),(.49,.279,1.39),(.39,.277,1.395)]
    high = [(.655,.66,1.936),(.631,.73,1.97),(.562,.406,1.818),(.565,.402,1.843),(.518,.404,1.84)]
    w = curve([wrist,V(clear[j]),V(high[j]),contact+V((.071,-.205,.075)),contact],t)
    # Travel in a shallow arc around the torso, with the elbow leading the wrist.
    e = curve([elbow, V(((.84,.80,.715,.67,.474)[j],(.01,.20,.19,.20,.264)[j],1.596)),
               V(((.78,.746,.721,.664,.49)[j],.33,1.797)),
               V(((.665,.673,.686,.631,.482)[j],.527,1.839)),
               V(((.575,.582,.61,.597,.456)[j],(.455,.498,.55,.613,.619)[j],1.78+lift*.369))],t)
    s = shoulder+V((.015,(.059,.061,.044,.035,.021)[j],-.015+lift*.05))*t
    def bend(s,e,w):
        arc = [s,s.lerp(e,.36)+V((.047,0,0)),s.lerp(e,.72),e,e.lerp(w,.29),e.lerp(w,.66),w]
        arc[3] = (arc[2]+arc[4]+e*3)/5
        return arc
    rest = bend(shoulder,elbow,wrist)
    # Round the elbow rather than meeting two straight segments at a hard angle.
    target = bend(s,e,w)
    path = []
    for k,c in enumerate(centers):
        u = k/(len(centers)-1)
        offset = c-curve(rest,u)
        path.append(curve(target,u)+offset*(1-t)**2)
    old, new = transport(centers), transport(path)
    swing = (centers[1]-centers[0]).rotation_difference(path[1]-path[0])
    rotations = [b @ swing @ a.inverted() for a,b in zip(old,new)]
    across = paths[3][0]-paths[0][0]
    along = (paths[0][0]+paths[3][0])*.5-wrist
    if i >= 3:
        along = (paths[1][-1]+paths[2][-1])*.5-wrist
    dest = frame(V((0,0,-1 if i<=2 else 1)),V((0,1,0)))
    rot = (dest @ frame(across,along).transposed()).to_quaternion()
    rot = Quaternion().slerp(rot,min(1,t*1.25))
    curl = min(1,max(0,(t-.55)/.45))

    def apply(p, joint, digit):
        if joint is not None:
            r = rotations[joint]
            return path[joint]+r @ (p-centers[joint]), r
        if digit is None:
            return w+rot @ (p-wrist),rot
        k,u,center,d = digit
        if i >= 3 and k<4:
            k = 3-k
        start = w+rot @ (paths[digit[0]][0]-wrist)
        def point(a):
            return grip(k,start-w+base_contact,a,curl,i)+w-base_contact
        v = point(min(1,u+.01))-point(max(0,u-.01))
        twist = (rot @ d).rotation_difference(v)
        r = Quaternion().slerp(twist,min(1,t*1.7)) @ rot
        new = (w+rot @ (center-wrist)).lerp(point(u),min(1,t*1.7))
        return new+r @ (p-center),r
    return apply


def unity(v):
    return v.x,v.z,v.y


def bake(file, i):
    heading, neck, centers, points, groups, digits, parts = bind(i)
    assert len(digits) == (20 if i == 1 else 5)
    rings = bind_sections(parts,centers)
    paths = bind_digits(digits,i)
    keys = [key(i,centers,paths,t/8,0) for t in range(1,9)]+[key(i,centers,paths,1,.385)]
    file.write(struct.pack('<I3f',len(points),*unity(heading @ neck)))
    labels = {'static':0,'chest':1,'head':2,'sleeve':3,'palm':4,'digit':5}
    file.write(bytes(labels[g[0]] for g in groups))
    normals = vectors(f'RT_Guest_{i:02}', 'NORMAL')
    for p,g,normal in zip(points,groups,normals):
        if labels[g[0]] < 3:
            continue
        joint,digit = limb(paths,p,g,rings)
        file.write(struct.pack('<B',round(255*(1-joint/(len(centers)-1))**3) if joint is not None else 0))
        normal = heading.transposed() @ normal
        # The original tightly bent sleeve has inward-facing normals inside
        # the crease. Recover its outside when the arm straightens.
        tube = g[1].split('.')[0] in ('Bias sleeve', 'Cut sleeve')
        if tube:
            radial = (p-centers[joint]).normalized()
        for index,pose in enumerate(keys):
            q,r = pose(p,joint,digit)
            n = normal.lerp(radial, min(1,(index+1)/4)).normalized() if tube else normal
            n = (heading @ (r @ n)).normalized()
            file.write(struct.pack('<6h',*(round(x*10000) for x in unity(heading @ q)),
                                   *(round(x*32767) for x in unity(n))))


with Path('Assets/Resources/KeeperMotion.bytes').open('wb') as f:
    f.write(b'KPR2')
    for i in range(1,6):
        bake(f,i)

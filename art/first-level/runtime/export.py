"""blender -b ../v2/sixth.blend --python-exit-code 1 -P export.py"""
import bpy as b, bmesh, json, struct
from pathlib import Path
from mathutils import Vector, Matrix
D=Path(__file__).resolve().parent
path=D/'sixth.glb'
S=b.context.scene
objects=list(S.objects)
groups={}
origins={}
def base(o): return o.name.split('.')[0]
def classify(o):
    a=o
    while a.parent and not a.name.startswith(('Cup_', 'Seat_', 'Warden_', 'Invitation')):
        a=a.parent
    n=a.name[-2:]
    if base(o) in ('Blank_ID','ID edge','Clip','Seal'):
        return 'Badge_'+('06' if a.name=='Invitation' else n)
    if a.name=='Invitation': return 'Guest_05'
    if a.name.startswith('Station_'): return 'Saucer_'+n
    if a.name.startswith(('Seat_','Cup_','Warden_','Bell')): return a.name.replace('Warden','Guest')
    return 'Table'
for o in objects:
    if o.type not in ('MESH','CURVE') or base(o) in ('Rain','Dust','Falling ember','Mist bank','Abyss','Spark','Vein','Cord'): continue
    key=classify(o)
    groups.setdefault(key,[]).append(o)
    if base(o) in ('Blank_ID','Dais') or o.name.startswith('Saucer_'):
        origins[key]=o.matrix_world.translation.copy()
    if o.type=='CURVE':
        d=o.data
        d.bevel_resolution=1 if base(o) in ('Handle','Tress','Bail') else 0
        sp=d.splines[0]
        if len(sp.points)>40:
            step=4 if base(o) in ('Lotus','Clip','Seal','Scallop','Cuff') else 2
            pts=[tuple(p.co) for p in sp.points][::step]
            loop=sp.use_cyclic_u
            d.splines.clear()
            sp=d.splines.new('POLY')
            sp.points.add(len(pts)-1)
            for p,v in zip(sp.points,pts): p.co=v
            sp.use_cyclic_u=loop
    elif len(o.data.vertices)==610:
        bm=bmesh.new()
        seg=24 if base(o) in ('Face','Hair','Visor','Infusion','Shell') else 12
        bmesh.ops.create_uvsphere(bm,u_segments=seg,v_segments=seg//2,radius=1)
        bm.to_mesh(o.data)
        bm.free()
for m in b.data.materials:
    if not m.node_tree: continue
    p=m.node_tree.nodes.get('Principled BSDF')
    if not p: continue
    p.inputs['Metallic'].default_value=min(p.inputs['Metallic'].default_value,.46)
    p.inputs['Emission Strength'].default_value=min(p.inputs['Emission Strength'].default_value,.85)
    if m.name=='Opal': p.inputs['Alpha'].default_value=1
    if m.name=='Crystal': p.inputs['Alpha'].default_value=.38
b.context.view_layer.update()
dg=b.context.evaluated_depsgraph_get()
meta={}
for key,parts in sorted(groups.items()):
    pivot=origins[key] if key in origins else S.objects[key.replace('Guest','Warden')].matrix_world.translation.copy()
    pose=Matrix.Translation(pivot)
    if key.startswith("Cup_"): pose=S.objects[key].matrix_world.copy()
    verts=[]; faces=[]; mats=[]; indices=[]
    for o in parts:
        ev=o.evaluated_get(dg)
        mesh=ev.to_mesh()
        offset=len(verts)
        transform=pose.inverted() @ o.matrix_world
        verts.extend(transform @ v.co for v in mesh.vertices)
        faces.extend(tuple(offset+i for i in f.vertices) for f in mesh.polygons)
        if o.active_material not in mats: mats.append(o.active_material)
        indices.extend([mats.index(o.active_material)]*len(mesh.polygons))
        ev.to_mesh_clear()
    mesh=b.data.meshes.new(key+'_geo')
    mesh.from_pydata(verts,[],faces)
    for m in mats: mesh.materials.append(m)
    mesh.polygons.foreach_set('material_index',indices)
    mesh.polygons.foreach_set('use_smooth',[True]*len(indices))
    bm=bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.remove_doubles(bm,verts=bm.verts[:],dist=.000001)
    bm.to_mesh(mesh)
    bm.free()
    obj=b.data.objects.new('RT_'+key,mesh)
    S.collection.objects.link(obj)
    obj.matrix_world=pose
    eid={'Table':'banquet.01','Bell':'bell.01'}.get(key,key.lower().replace('_','.'))
    if key.startswith('Saucer'): eid=None
    if eid: obj['engineId']=eid
    meta[obj.name]={'id':eid,'parts':sorted(set(map(base,parts)))}
for o in objects:
    if o.type!='CAMERA': b.data.objects.remove(o,do_unlink=True)
b.ops.export_scene.gltf(filepath=str(path),export_cameras=True,export_extras=True,export_animations=False,export_texcoords=False,export_yup=True)
raw=path.read_bytes()
g=json.loads(raw[20:20+struct.unpack_from('<I',raw,12)[0]])
tris=0
for node in g['nodes']:
    if 'mesh' not in node: continue
    item=meta[node['name']]
    item['position']=node['translation']
    item['rotationXYZW']=node.get('rotation',[0,0,0,1])
    prim=g['meshes'][node['mesh']]['primitives']
    tris+=sum(g['accessors'][p['indices']]['count']//3 for p in prim)
    acc=[g['accessors'][p['attributes']['POSITION']] for p in prim]
    for k,fn in [('min',min),('max',max)]:
        item[k]=[fn(a[k][i] for a in acc) for i in range(3)]
    if node['name'].startswith('RT_Cup'):
        assert set(item['parts'])=={'Bowl','Handle','Lip','Infusion'}
        item['rest']=[item['position'][0],1.605,item['position'][2]]
print('STATS',len(meta),tris,len(raw),g['cameras'])
b.ops.wm.read_factory_settings(use_empty=True)
b.ops.import_scene.gltf(filepath=str(path))
S=b.context.scene
assert len(meta)==31 and set(S.objects.keys())==set(meta)|{'Hero','Survey'}
for name in meta:
    if not name.startswith('RT_Cup'): continue
    cup=S.objects[name]
    before={o.name:o.matrix_world.copy() for o in S.objects}
    cup.location.z+=.4
    b.context.view_layer.update()
    assert [o.name for o in S.objects if o.matrix_world!=before[o.name]]==[name]
    cup.matrix_world=before[name]
    b.context.view_layer.update()
(D/'nodes.json').write_text(json.dumps(dict(bytes=len(raw),triangles=tris,cameras=g['cameras'],nodes=meta),indent=2))
S.render.engine='CYCLES'
S.cycles.samples=5
S.cycles.use_denoising=True
S.render.resolution_x=1000
S.render.resolution_y=600
S.render.resolution_percentage=100
S.world=b.data.worlds.new('Night')
S.world.use_nodes=True
S.world.node_tree.nodes['Background'].inputs[0].default_value=(.018,.033,.067,1)
S.view_settings.look='AgX - Medium High Contrast'
for pos,power,color in [((-4,-3,7),750,(.68,.8,1)),((3,4,6),1350,(.55,.73,1)),((0,-6,4),370,(1,.72,.54))]:
    b.ops.object.light_add(type='AREA',location=pos)
    light=b.context.object
    light.data.energy=power
    light.data.color=color
    light.data.size=5
    light.rotation_euler=(Vector((0,0,1.6))-Vector(pos)).to_track_quat('-Z','Y').to_euler()
for name in ('Hero','Survey'):
    S.camera=S.objects[name]
    S.render.filepath=str(D/(name+'.png'))
    b.ops.render.render(write_still=True)

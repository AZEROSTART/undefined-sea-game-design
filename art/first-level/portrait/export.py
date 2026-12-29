from pathlib import Path
D=Path(__file__).resolve().parent
src=(D.parent/'runtime/export.py').read_text().split("S.render.engine=")[0]
exec(src.replace('D=Path(__file__).resolve().parent',"D=Path(__file__).resolve().parent/'runtime'"))
from bpy_extras.object_utils import world_to_camera_view
graph=b.context.evaluated_depsgraph_get()
S.render.resolution_x=1600;S.render.resolution_y=960
for n in ['Hero','Survey']:
 c=S.objects[n]
 for name in list(sorted(k for k in meta if k.startswith(('RT_Cup','RT_Badge','RT_Guest')))):
  q=S.objects[name]
  p=q.matrix_world @ Vector((0,0,.18 if 'Cup' in name else 2.03 if 'Guest' in name else 0))
  uv=world_to_camera_view(S,c,p)
  hit=S.ray_cast(graph,c.location,(p-c.location).normalized())[4]
  print('PICK',n,name,hit and hit.name)
  assert hit==q and 0<uv.x<1 and 0<uv.y<1
old=json.loads((D.parent.parent/'runtime/nodes.json').read_text())
assert old['cameras']==g['cameras'] and meta.keys()==old['nodes'].keys()
for key,item in meta.items():
 for field,value in item.items():
  if key.startswith('RT_Guest') and field in ('min','max','parts'):continue
  if key=='RT_Badge_06' and field in ('position','rotationXYZW','min','max'):continue
  assert old['nodes'][key][field]==value,(key,field)

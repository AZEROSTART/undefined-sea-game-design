from mathutils import Vector
import bpy as b
from bpy_extras.object_utils import world_to_camera_view
s=b.context.scene
g=b.context.evaluated_depsgraph_get()
for n in ['Hero','Survey']:
 c=s.objects[n]
 for i in range(1,7):
  q=s.objects['Cup_%02d'%i]
  p=q.matrix_world @ Vector((0,0,.18))
  uv=world_to_camera_view(s,c,p)
  o=s.ray_cast(g,c.location,(p-c.location).normalized())[4]
  assert o and o.parent == q and 0 < uv.x < 1 and 0 < uv.y < 1, (n,i,o)
  print(n,i,round(uv.x*1600),round((1-uv.y)*960),o.name,o.parent.name if o.parent else '')
for name,count in [('Seat_',6),('Cup_',6),('Bowl',6),('Saucer_',6),('Warden_',5),('Blank_ID',6),('Glass bell',1)]:
 actual=sum(o.name.startswith(name) for o in s.objects)
 print(name,actual)
 assert actual==count
def bounds(o):
 points=[world_to_camera_view(s,c,o.matrix_world @ v.co) for v in o.data.vertices]
 return (min(p.y for p in points),max(p.y for p in points))
c=s.objects['Survey']
bell=bounds(s.objects['Glass bell'])
for name in ['Saucer_02','Bowl.001']:
 gap=(bounds(s.objects[name])[0]-bell[1])*s.render.resolution_y
 print('Vertical clearance above glass',name,gap)
 assert gap>0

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

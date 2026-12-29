import bpy
from mathutils.bvhtree import BVHTree
graph=bpy.context.evaluated_depsgraph_get()
parts=bpy.data.objects['Invitation'].children
def surface(o):
 obj=o.evaluated_get(graph)
 m=obj.to_mesh()
 tree=BVHTree.FromPolygons([obj.matrix_world@v.co for v in m.vertices],[p.vertices[:] for p in m.polygons])
 obj.to_mesh_clear()
 return tree
ring=surface(next(o for o in parts if o.name.startswith('Clip')))
hits=[o.name for o in parts if o.name.startswith(('Phalanx','Opposition')) and ring.overlap(surface(o))]
print('CONTACT',hits)
assert any(n.startswith('Opposition') for n in hits) and any(n.startswith('Phalanx') for n in hits)

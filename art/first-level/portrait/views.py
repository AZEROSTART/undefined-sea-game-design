import bpy as b,sys
from pathlib import Path
from mathutils import Vector
D=Path(__file__).resolve().parent
s=b.context.scene
r=s.objects['Warden_05']
c=s.objects['Hero']
s.cycles.samples=7
s.render.resolution_percentage=100
s.render.use_stamp=False
s.render.resolution_x=960;s.render.resolution_y=720
for n in sys.argv[sys.argv.index('--')+1:]:
 if n=='Table':s.render.resolution_x=1600;s.render.resolution_y=960
 else:
  c=c.copy();c.data=c.data.copy();s.collection.objects.link(c);s.camera=c
  target,delta,lens={'Hand':((-1.1,1.48,1.55),(-.94,-1.18,.37),55),'Head':((-.17,.4,2.58),(-2.3,.73,.26),45)}.get(n,((-.49,.79,2.17),(-3.5,2.4,.95),45))
  c.location=r.matrix_world@Vector(target)+Vector(delta)
  c.rotation_euler=(-Vector(delta)).to_track_quat('-Z','Y').to_euler();c.data.lens=lens
 s.render.filepath=str(D/(n+'.png'));b.ops.render.render(write_still=True)

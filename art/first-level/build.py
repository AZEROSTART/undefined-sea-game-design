import bpy as b, math, random, os
from math import sin,cos,pi,radians as rad
from mathutils import Vector
b.ops.wm.read_factory_settings(use_empty=True)
S=b.context.scene
D=os.path.dirname(os.path.abspath(__file__))
S.render.engine='CYCLES'
S.cycles.samples=int(os.getenv('SPP','16'))
S.cycles.use_denoising=True
S.cycles.max_bounces=5
S.render.resolution_x=1600
S.render.resolution_y=960
S.render.resolution_percentage=int(os.getenv('SIZE','100'))
S.view_settings.look='AgX - Medium High Contrast'
S.world=b.data.worlds.new('Midnight')
S.world.color=(.024,.041,.077)
b.context.preferences.filepaths.save_version=0
def mat(n,c,m=0,r=.32,e=0,a=1):
 t=b.data.materials.new(n);t.use_nodes=True
 p=t.node_tree.nodes.get('Principled BSDF')
 for k,v in [('Base Color',(*c,1)),('Metallic',m),('Roughness',r),('Emission Color',(*c,1)),('Emission Strength',e),('Alpha',a)]:p.inputs[k].default_value=v
 t.diffuse_color=(*c,a)
 return t
gold=mat('Moon gold',(.78,.51,.28),.8,.22)
pearl=mat('Nacre',(.43,.46,.54),.34,.4)
ice=mat('Opal',(.32,.43,.57),.35,.26,0,.73)
dark=mat('Velvet',(.022,.034,.069),.16,.56)
cape=mat('Mantle',(.093,.126,.2),.41)
mask=mat('Obsidian',(.005,.012,.023),.65,.14)
skin=mat('Porcelain',(.43,.32,.29))
blue=mat('Signal',(.27,.79,1),.2,.2,2.4)
glass=mat('Crystal',(.29,.64,.83),.45,.13,.42,.24)
tea=mat('Amber',(1,.39,.073),.1,.21,5)
rim=mat('Filament',(1,.65,.29),.35,.23,2)
china=mat('Bone china',(.96,.48,.16),.28,.19,.18)
root=None
def put(o,n,p,m=None,parent=None):
 o.name=n;o.parent=parent or root;o.location=p
 if m:
  o.data.materials.append(m)
  if o.type=='MESH':o.data.polygons.foreach_set('use_smooth',[True]*len(o.data.polygons))
 return o
def obj(n,d=None,p=(0,0,0),m=None,parent=None):
 o=b.data.objects.new(n,d);S.collection.objects.link(o);return put(o,n,p,m,parent)
def ball(n,p,s,m,parent=None):
 b.ops.mesh.primitive_uv_sphere_add(segments=32,ring_count=20)
 o=put(b.context.object,n,p,m,parent);o.scale=s;return o
def line(n,pts,w,m,parent=None,loop=False):
 d=b.data.curves.new(n,'CURVE');d.dimensions='3D';d.bevel_depth=w;d.bevel_resolution=3
 sp=d.splines.new('POLY');sp.points.add(len(pts)-1)
 for v,p in zip(sp.points,pts):v.co=(*p,1)
 sp.use_cyclic_u=loop
 return obj(n,d,m=m,parent=parent)
A=[2*pi*i/96 for i in range(96)]
def ring(n,p,r,w,m,parent=None,vertical=False):
 x,y,z=p
 return line(n,[(x+r*cos(a),y if vertical else y+r*sin(a),z+r*sin(a) if vertical else z) for a in A],w,m,parent,True)
def lathe(n,p,profile,m,parent=None):
 d=b.data.meshes.new(n)
 d.from_pydata([(r*cos(a),r*sin(a),z) for r,z in profile for a in A],[],[(i+j,i+(j+1)%96,i+(j+1)%96+96,i+j+96) for i in range(0,96*(len(profile)-1),96) for j in range(96)])
 return obj(n,d,p,m,parent)
def light(p,power,color,size,target=None,parent=None):
 d=b.data.lights.new('Light','AREA' if target else 'POINT');d.energy=power;d.color=color
 o=obj('Light',d,p,parent=parent)
 if target:d.shape='DISK';d.size=size;o.rotation_euler=(Vector(target)-Vector(p)).to_track_quat('-Z','Y').to_euler()
 else:d.shadow_soft_size=size
T=1.56
lathe('Dais',(0,0,T),[(0,-.24),(2.4,-.24),(2.62,-.15),(2.66,-.05),(2.63,0),(0,0)],pearl)
for r in [.45,.49,1.42,1.47,2.52,2.61]:ring('Inlay',(0,0,T),r,.009,gold)
for j in range(36):
 a=j*pi/18
 def polar(r,t,z):return (r*cos(a+t),r*sin(a+t),T+z)
 line('Scallop',[polar(2.62,t/36,-.1-.24*cos(t/2)) for t in [i*pi/32 for i in range(-32,33)]],.025,gold)
 for r,l in [(.93,.46),(2.42,.083)]:
  line('Lotus',[polar(r+l*cos(t),.068*sin(t),.004) for t in A],.009,gold,loop=True)
 ball('Pendant',polar(2.62,0,-.41),(.032,.032,.09),glass)
 ball('Spark',polar(2.62,0,-.48),(.014,)*3,blue)
def badge(p):
 x,y,z=p
 b.ops.mesh.primitive_cube_add(size=1)
 o=put(b.context.object,'Blank_ID',p,glass);o.dimensions=(.34,.035,.215)
 line('ID edge',[(x+.17*i,y,z+.108*j) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]],.009,blue,loop=True)
 ring('Clip',(x,y,z+.15),.044,.012,gold,vertical=True)
def limb(a,c,r,m):
 v=Vector(c)-Vector(a);o=ball('Sleeve',(Vector(a)+Vector(c))/2,(r,r,v.length*.6),m)
 o.rotation_euler=v.to_track_quat('Z','Y').to_euler()
for i,deg in enumerate([-69,-128,180,128,69,0],1):
 root=obj('Station_%02d'%i);root.rotation_euler.z=rad(deg)
 chair=obj('Seat_%02d'%i,p=(0,-3.21,.87))
 ball('Cushion',(0,0,0),(.74,.64,.16),ice,chair)
 for j in [-1,0,1]:
  h=.72 if j==0 else .59
  if i==6:h*=.65
  petal=obj('Petal',p=(j*.37,-.49,h*.86),parent=chair);petal.rotation_euler.y=j*.47
  ball('Shell',(0,0,0),(.37,.112,h),ice,petal)
  line('Gilt',[(.37*cos(t),0,h*sin(t)) for t in A],.027,gold,petal,True)
  for k in [-1,1]:line('Vein',[(k*.18*cos(t),-.102,h*sin(t)) for t in A],.007,pearl,petal,True)
 for j in [-1,1]:ball('Foot',(j*.45,-.25,-.31),(.082,.082,.35),gold,chair)
 p=(0,-2.02,T+.012)
 lathe('Saucer_%02d'%i,p,[(0,0),(.21,0),(.35,.052),(.35,.072),(.2,.032),(0,.032)],china)
 ring('Lip', (0,p[1],T+.08),.35,.012,gold)
 cup=obj('Cup_%02d'%i,p=(0,p[1],T+(.43 if i==6 else .045)))
 if i==6:cup.rotation_euler=(.17,-.39,0)
 lathe('Bowl',(0,0,0),[(0,0),(.12,0),(.12,.034),(.16,.061),(.204,.15),(.225,.26),(.205,.26),(.186,.16),(.14,.08),(0,.06)],china,cup)
 ring('Handle',(.227,0,.16),.078,.018,gold,cup,True)
 ring('Lip',(0,0,.26),.217,.012,rim,cup)
 ball('Infusion',(0,0,.229),(.202,.202,.013),tea,cup)
 light((0,0,.31),8,(1,.4,.09),.18,parent=cup)
 prev=root;root=None
 if i==6:break
 root=obj('Warden_%02d'%i,p=(0,-3.24,0),parent=prev)
 root.rotation_euler.z=rad((180-deg)*.34 if deg>0 else (-180-deg)*.34)
 ball('Coat',(0,0,1.57),(.51,.347,.82),dark)
 ball('Yoke',(0,0,2.045),(.648,.375,.24),cape)
 ball('Collar',(0,0,2.26),(.313,.31,.31),dark)
 for j in [-1,1]:
  line('Piping',[(j*.29,.14,2.39),(j*.21,.31,2.24),(0,.39,2.02),(-j*.13,.344,1.7)],.009,blue)
  limb((j*.21,0,1.1),(j*.26,.78,.99),.217,dark)
  limb((j*.26,.78,1),(j*.26,.89,.19),.168,dark)
  offer=i==5 and j==-1
  elbow=(-1.18,1.02,1.78) if offer else (j*.61,.19,1.62)
  hand=(-1.46,2.02,1.56) if offer else (j*.34,.59,1.28)
  limb((j*.47,0,2.08),elbow,.191,dark);limb(elbow,hand,.148,cape)
  ball('Glove',hand,(.115,.135,.078),skin)
  if offer:
   arm=root;root=obj("Invitation",p=(-1.46,2.02,1.31),parent=arm);root.rotation_euler.z=rad(72);badge((0,0,0));root=arm
 badge((.272,.375,1.87))
 ring('Seal',(.272,.375,2.12),.065,.013,blue,vertical=True)
 head=obj('Head',p=(0,.082,2.67));head.rotation_euler.x=-.19
 ball('Face',(0,0,0),(.328,.329,.427),skin,head)
 ball('Hair',(0,-.097,.099),(.39,.39,.409),dark,head)
 if i in [2,4]:ball('Knot',(0,-.24,.447),(.208,.21,.18),cape,head)
 for j in range(-5,6):
  o=ball('Lock',(j*.065,.123,.332-.006*j*j),(.085,.227,.14),dark,head);o.rotation_euler.y=.6
 ball('Visor',(0,.029,.025),(.377,.37,.166),mask,head)
 for j in [-1,1]:line('Broken signal',[(j*.38*sin(t),.029+.373*cos(t),.028) for t in [.23+k*.049 for k in range(27)]],.012,blue,head)
 root=None
root=obj('Bell',p=(-1.10,-.33,3.53))
lathe('Glass bell',(0,0,0),[(.48,0),(.39,.13),(.34,.54),(.29,.65),(.2,.73),(0,.78)],glass)
for r,z in [(.48,0),(.445,.05),(.343,.52),(.115,.76)]:ring('Bell trim',(0,0,z),r,.012,rim if z==0 else gold)
ring('Bail',(0,0,.89),.115,.022,gold,vertical=True)
line('Cord',[(0,0,9),(0,0,1)],.006,gold)
line('Stem',[(0,0,.73),(0,0,-.03)],.017,gold)
ball('Clapper',(0,0,-.04),(.074,.074,.112),rim)
root=None
water=mat('Pool',(.011,.026,.048),.65,.22)
b.ops.mesh.primitive_plane_add(size=180);put(b.context.object,'Pool',(0,0,0),water)
for r in [3.98,4.03,4.21,5.2,5.23]:ring('Ripple',(0,0,0),r,.009,water)
random.seed(9)
for j in range(180):
 x,y,z=random.uniform(-9,9),random.uniform(4,12),random.uniform(0,7)
 line('Rain',[(x,y,z),(x,y,z+random.random()*3)],.003,glass)
 ball('Dust',(x,y,z),(.009,)*3,blue)
light((-4,-3,7),580,(.68,.8,1),5,(0,0,1))
light((3,4,6),1150,(.55,.73,1),4,(0,0,2))
light((0,-6,4),270,(1,.72,.54),4,(0,0,2))
fog=b.data.materials.new('Drifting mist');fog.use_nodes=True
nt=fog.node_tree;nt.nodes.clear()
out=nt.nodes.new('ShaderNodeOutputMaterial')
v=nt.nodes.new('ShaderNodeVolumePrincipled')
v.inputs['Color'].default_value=(.42,.61,.89,1)
noise=nt.nodes.new('ShaderNodeTexNoise');noise.inputs['Scale'].default_value=6
noise.inputs['Detail'].default_value=5
ramp=nt.nodes.new('ShaderNodeValToRGB')
ramp.color_ramp.elements[0].position=.41
ramp.color_ramp.elements[1].position=.75
ramp.color_ramp.elements[1].color=(.19,.19,.19,1)
nt.links.new(noise.outputs['Fac'],ramp.inputs[0])
nt.links.new(ramp.outputs[0],v.inputs['Density'])
nt.links.new(v.outputs[0],out.inputs['Volume'])
b.ops.mesh.primitive_cube_add(size=2)
o=put(b.context.object,'Mist bank',(0,7,2),fog);o.scale=(16,3,3.7);o.display_type='WIRE'
light((-5,6,2),280,(.38,.59,1),1.8)
light((5,6,2),280,(.38,.59,1),1.8)
def cam(n,p,z,lens):
 d=b.data.cameras.new(n);d.lens=lens
 o=obj(n,d,p);o.rotation_euler=(Vector((0,0,z))-Vector(p)).to_track_quat('-Z','Y').to_euler();return o
main=cam('Hero',(0,-14,6.1),1.79,49)
high=cam('Survey',(2,-6,16),1.36,39)
S.camera=main
for name,count in [('Seat_',6),('Cup_',6),('Saucer_',6),('Warden_',5),('Blank_ID',6)]:
 assert sum(o.name.startswith(name) for o in S.objects)==count
b.ops.wm.save_as_mainfile(filepath=D+'/sixth.blend')
for c in [main,high]:
 S.camera=c;S.render.filepath=D+'/'+c.name+'.png';b.ops.render.render(write_still=True)

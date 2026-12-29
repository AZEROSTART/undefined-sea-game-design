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
S.world.color=(.007,.012,.023)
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
dark=mat('Velvet',(.022,.034,.069),.02,.82)
cape=mat('Mantle',(.093,.126,.2),.04,.72)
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
for r in [2.52,2.61]:ring('Inlay',(0,0,T),r,.009,gold)
for j in range(36):
 a=j*pi/18
 def polar(r,t,z):return (r*cos(a+t),r*sin(a+t),T+z)
 line('Scallop',[polar(2.62,t/36,-.1-.24*cos(t/2)) for t in [i*pi/32 for i in range(-32,33)]],.025,gold)
 for r,l in [(2.42,.083)]:
  line('Lotus',[polar(r+l*cos(t),.068*sin(t),.004) for t in A],.009,gold,loop=True)
 ball('Pendant',polar(2.62,0,-.41),(.032,.032,.09),glass)
 ball('Spark',polar(2.62,0,-.48),(.014,)*3,blue)
def badge(p):
 x,y,z=p
 b.ops.mesh.primitive_cube_add(size=1)
 o=put(b.context.object,'Blank_ID',p,glass);o.dimensions=(.34,.035,.215)
 line('ID edge',[(x+.17*i,y,z+.108*j) for i,j in [(-1,-1),(1,-1),(1,1),(-1,1)]],.009,blue,loop=True)
 ring('Clip',(x,y,z+.15),.044,.012,gold,vertical=True)
slate=mat('Smoked enamel',(.021,.032,.054),.08,.73)
lathe('Quiet field',(0,0,T+.002),[(1.58,0),(0,0)],slate)
ring('Border',(0,0,T+.004),1.58,.009,gold)
hair=[mat('Silk',c,.08,.43) for c in [(.02,.018,.033),(.073,.045,.039),(.235,.26,.32),(.032,.021,.029),(.011,.017,.032)]]
def cloth(n,rows,m,fold=.035,trim=False):
 verts=[]
 for x,y,z,w,d in rows:
  for t in A:
   f=1+fold*(sin(12*t+.8*z)+.44*cos(19*t))
   verts.append((x+w*f*cos(t),y+d*f*sin(t),z+fold*.45*cos(6*t)))
 mesh=b.data.meshes.new(n)
 mesh.from_pydata(verts,[],[(k+j,k+(j+1)%96,k+(j+1)%96+96,k+j+96) for k in range(0,len(verts)-96,96) for j in range(96)])
 o=obj(n,mesh,m=m)
 if trim:line('Embroidery',verts[:96],.009,gold,loop=True)
 return o
def sleeve(a,bp,r,end):
 v=Vector(bp)-Vector(a)
 o=lathe('Tailored sleeve',a,[(0,-.04),(r*.81,-.035),(r,0),(r*.96,v.length*.35),(end,v.length*.93),(end*.97,v.length),(0,v.length)],dark)
 o.rotation_euler=v.to_track_quat('Z','Y').to_euler()
 ring('Cuff',(0,0,v.length*.91),end,.009,gold,o)
def lock(pts,w,m,head):
 o=line('Tress',pts,w,m,head)
 for k,v in enumerate(o.data.splines[0].points):v.radius=(1-k/(len(pts)-.8))**.7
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
 w=[.92,1.06,1,.88,1.04][i-1]
 h=[-.07,.06,.12,.025,.02][i-1]
 dx,dy=(-.17,.32) if i==5 else (0,.04)
 ball('Draped lap',(0,.27,1.117),(.483,.599,.205),dark)
 cloth('Long coat',[(0,.84,-.2,.51,.27),(0,.83,.48,.49,.25),(0,.72,1.09,.47,.32),(0,.54,1.245,.44,.32),(0,.12,1.32,.415,.34),(dx*.52,dy*.48,1.58,.36*w,.29),(dx,dy,2.04+h,.49*w,.31),(dx,dy,2.24+h,.23,.2)],dark,.05,True)
 cloth('Capelet',[(dx,dy-.02,1.91+h,.647*w,.41),(dx,dy,2.1+h,.61*w,.39),(dx,dy,2.19+h,.46*w,.325),(dx,dy,2.275+h,.27,.26)],cape,.042,True)
 cloth('High collar',[(dx,dy,2.16+h,.32,.29),(dx,dy,2.41+h,.29,.29)],dark,.012)
 for j in [-1,1]:
  line('Piping',[(dx+j*.27,dy+.13,2.4+h),(dx+j*.21,dy+.29,2.23+h),(dx,dy+.419,1.94+h),(dx*.6-.09,dy*.65+.32,1.66)],.008,blue)
  offer=i==5 and j==-1
  shoulder=(dx+j*.47*w,dy,2.04+h)
  elbow=(-1.09,.66,1.72) if offer else (j*.552,.195,1.54)
  hand=(-1.10,1.29,1.7) if offer else (j*.18,.664,1.322)
  sleeve(shoulder,elbow,.168,.147);sleeve(elbow,hand,.156,.108)
  ball('Elbow',elbow,(.146,)*3,dark)
  if offer:
   ball('Palm',(-1.10,1.36,1.69),(.09,.144,.061),skin)
   arm=root;root=obj('Invitation',p=(-1.10,1.48,1.446),parent=arm);root.rotation_euler.z=rad(55)
   badge((0,0,0))
   for k in range(4):
    line('Finger',[(.132,.035*k-.046,.25),(.056,.037*k-.051,.258-k*.009),(-.006+k*.01,.035*k-.047,.229-k*.009),(-.012+k*.01,.034*k-.046,.185)],.018,skin)
   line('Thumb',[(.13,.074,.222),(.081,.052,.178),(.006,.028,.176)],.025,skin)
   root=arm
  else:
   ball('Palm',hand,(.127,.094,.052),skin)
   for k in range(4):line('Finger',[(j*.18,.6+.036*k,1.33),(j*.039,.61+.036*k,1.302)],.018,skin)
 badge((dx+.235,dy+.396,1.862+h))
 ring('Seal',(dx+.235,dy+.396,2.11+h),.056,.011,blue,vertical=True)
 head=obj('Head',p=(dx,dy+.082,2.65+h));head.rotation_euler.x=-.26 if i==5 else -.17
 head.scale=(.89,.92,.97)
 ball('Face',(0,0,0),(.328,.329,.427),skin,head)
 silk=hair[i-1]
 ball('Hair',(0,-.097,.113),(.377,.365,.391),silk,head)
 if i==1:
  for j in [-1,1]:
   ball('Bob',(j*.292,-.112,.007),(.138,.295,.392),silk,head)
   for k in range(7):lock([(j*(.24+.17*sin(t)),.24-.05*k-.15*t,.41-.77*t) for t in [l/16 for l in range(17)]],.045,silk,head)
 if i in (3,4):
  ball('Chignon',(0,-.309,.41 if i==4 else .16),(.216,.202,.19),silk,head)
  for j in [-1,1]:lock([(j*(.33+.046*sin(8*t)),.118+.054*cos(7*t),.34-.76*t) for t in [l/20 for l in range(21)]],.042,silk,head)
 for k in range(14):
  u=k/13
  def strand(t):
   a=(u-.5)*2.6+(.52 if i in (2,3) else -.35)*(1-t)
   r=.39*sin(t*1.39)
   return (r*sin(a),-.055+r*cos(a),.447-.28*t*t+.042*sin(k*2)*t+(.086 if i==5 else 0)*t)
  lock([strand(l/14) for l in range(15)],.079 if i!=5 else .06,silk,head)
 ball('Visor',(0,.029,.025),(.377,.37,.166),mask,head)
 for j in [-1,1]:line('Broken signal',[(j*.38*sin(t),.029+.373*cos(t),.028) for t in [.23+k*.049 for k in range(27)]],.012,blue,head)
 root=None
root=obj('Bell',p=(-1.03,-.49,3.53))
lathe('Glass bell',(0,0,0),[(.48,0),(.39,.13),(.34,.54),(.29,.65),(.2,.73),(0,.78)],glass)
for r,z in [(.48,0),(.445,.05),(.343,.52),(.115,.76)]:ring('Bell trim',(0,0,z),r,.012,rim if z==0 else gold)
ring('Bail',(0,0,.89),.115,.022,gold,vertical=True)
line('Cord',[(0,0,9),(0,0,1)],.006,gold)
line('Stem',[(0,0,.73),(0,0,-.03)],.017,gold)
ball('Clapper',(0,0,-.04),(.074,.074,.112),rim)
root=None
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
v.inputs['Color'].default_value=(.21,.34,.59,1)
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
b.ops.mesh.primitive_cube_add(size=2)
lower=fog.copy()
lower.node_tree.nodes.get('Principled Volume').inputs['Color'].default_value=(.09,.16,.31,1)
lower.node_tree.nodes.get('Color Ramp').color_ramp.elements[0].position=.49
o=put(b.context.object,'Abyss',(0,0,-2.4),lower);o.scale=(14,13,2.7);o.display_type='WIRE'
light((-4,-1,-1),220,(.29,.48,.87),1.3)
light((4,-1,-1),220,(.29,.48,.87),1.3)
for k in range(105):
 x,y,z=random.uniform(-7,7),random.uniform(-4,4),random.uniform(-3,.18)
 r=random.uniform(.003,.014)
 ball('Falling ember',(x,y,z),(r,r,r*1.6),glass if k%4 else blue)
def cam(n,p,z,lens):
 d=b.data.cameras.new(n);d.lens=lens
 o=obj(n,d,p);o.rotation_euler=(Vector((0,0,z))-Vector(p)).to_track_quat('-Z','Y').to_euler();return o
main=cam('Hero',(0,-14,6.1),1.79,49)
high=cam('Survey',(1,-5,16),1.36,39)
S.camera=main
for name,count in [('Seat_',6),('Cup_',6),('Saucer_',6),('Warden_',5),('Blank_ID',6)]:
 assert sum(o.name.startswith(name) for o in S.objects)==count
b.ops.wm.save_as_mainfile(filepath=D+'/sixth.blend')
for c in [main,high]:
 S.camera=c;S.render.filepath=D+'/'+c.name+'.png';b.ops.render.render(write_still=True)

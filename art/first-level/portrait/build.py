"""Run with Blender 5.3 on ../source-release/v2/sixth.blend"""
import bpy as b, math, random, os
from pathlib import Path
from math import sin,cos,pi,radians as rad
from mathutils import Vector
D=Path(__file__).resolve().parent
S=b.context.scene
src=(D.parent/'v2/build.py').read_text()
exec(src[src.index('def mat'):src.index('gold=mat')]+src[src.index('root=None'):src.index('def ring')])
root=S.objects['Warden_05']
card=S.objects['Invitation']
head=next(o for o in root.children if o.name.startswith('Head'))
dark,cape,gold,skin,blue,mask,silk=[b.data.materials[n] for n in ['Velvet','Mantle','Moon gold','Porcelain','Signal','Obsidian','Silk.004']]
for o in list(root.children_recursive)[::-1]:
 if o==head or o==card or o.name.split('.')[0] in ['Draped lap','Long coat','Blank_ID','ID edge','Clip','Seal']:continue
 b.data.objects.remove(o,do_unlink=True)
def mesh(n,v,f,m,parent):
 d=b.data.meshes.new(n);d.from_pydata(v,[],f);return obj(n,d,m=m,parent=parent)
def sheet(n,rows,m,parent=root,loop=True):
 N=len(rows[0])
 return mesh(n,sum(rows,[]),[(i+j,i+(j+1)%N,i+(j+1)%N+N,i+j+N) for i in range(0,(len(rows)-1)*N,N) for j in range(N if loop else N-1)],m,parent)
def angles(N):return [2*pi*j/N for j in range(N)]
def tube(n,path,radii,m,parent=root,aspect=1,N=12,axis=(0,0,1),fold=0):
 pts=list(map(Vector,path));rows=[]
 for i,(p,r) in enumerate(zip(pts,radii)):
  t=(pts[min(i+1,len(pts)-1)]-pts[max(0,i-1)]).normalized()
  u=t.cross(Vector(axis)).normalized();v=t.cross(u)
  rows.append([p+r*(u*cos(a)+v*aspect*sin(a))*(1+fold*sin(5*a+i*.55)) for a in angles(N)])
 sheet(n,rows,m,parent)
 return rows
def loft(n,profiles,m,parent):
 return sheet(n,[[(x+w*cos(a),y+d*sin(a),z) for a in angles(40)] for z,x,y,w,d in profiles],m,parent)
loft('Neck',[(2.15,-.17,.32,.18,.15),(2.37,-.17,.34,.146,.152),(2.57,-.17,.39,.154,.17)],skin,root)
head.rotation_euler=(-.32,0,.29)
loft('Jaw',[(z,0,y,w,d) for z,y,w,d in [(-.37,.165,.003,.003),(-.36,.16,.07,.082),(-.33,.139,.119,.134),(-.27,.077,.19,.21),(-.21,.039,.239,.262),(-.12,.019,.276,.3),(-.055,0,.298,.327),(.08,0,.31,.33),(.25,0,.28,.29),(.39,0,.12,.14)]],skin,head)
loft('Bridge',[(z,0,y,w,d) for z,y,w,d in [(-.177,.302,.004,.004),(-.158,.318,.042,.028),(-.135,.333,.035,.039),(-.11,.326,.032,.04),(.002,.306,.033,.034)]],skin,head)
lip=mat('Ash rose',(.19,.087,.082),r=.61)
tube('Quiet mouth',[(x,.303-.016*(x/.07)**2,-.221+.004*cos(70*x)) for x in [i*.01 for i in range(-7,8)]],[.008*sin(i*pi/14) for i in range(15)],lip,head)
smoke=mat('Polarized',(.023,.09,.127),.55,.17,.08,.52)
def band(z,a,k=1):return (.334*k*sin(a),.006+.353*k*cos(a),z+.018*cos(2*a))
for low,high,k,m in [(-.101,.125,1,mask),(-.114,.137,1.023,smoke)]:
 sheet('Lens',[[band(z,a*.049,k) for a in range(-38,39)] for z in (high,0,low)],m,head,False)
for j in (-1,1):
 ball('Ear',(j*.295,-.025,-.079),(.05,.058,.098),skin,head)
 for start,end,w in [(.17,.76,.005),(.81,1.2,.003),(1.28,1.42,.007)]:
  line('Split light',[band(-.026,j*(start+(end-start)*i/16),1.029) for i in range(17)],w,blue,head)
 for z in (-.105,.109):line('Bezel',[band(z,j*a*.05,1.026) for a in range(35)],.005,mask,head)
 ball('Hinge',(j*.342,-.014,0),(.016,.065,.065),gold,head)
 ball('Core',(j*.357,-.014,0),(.009,.036,.036),mask,head)
ball('Hair',(0,-.086,.157),(.343,.334,.322),silk,head)
rng=random.Random(51)
sheen=mat('Indigo silk',(.032,.043,.071),.16,.38)
for i in range(55):
 a=i*2*pi/55
 end=1.58+.51*(1-cos(a))+rng.uniform(-.15,.18)
 pts=[]
 for l in range(13):
  t=l/12;u=t*end;v=a-.76*(1-t)+.12*sin(5*t+a)
  r=(.35+.037*sin(pi*t)+.023*cos(i*4))*sin(u)
  pts.append((r*sin(v)+.048*(1-t),-.036+r*cos(v),.166+.346*cos(u)+.025*sin(i)*t))
 tube('Sweep',pts,[.001+.052*sin(pi*(l+1)/14)**.65*(1-l/12)**.45 for l in range(13)],sheen if i%5==0 else silk,head,.47,8,axis=(sin(a),cos(a),.25))
# Asymmetric shoulder yoke
for level,m in [(0,cape),(1,dark)]:
 rows=[]
 for i in range(9):
  t=i/8;w=.21+.59*t;d=.203+.213*t
  rows.append([(-.17+w*sin(a),.32+(d+.09*t*sin(a)**2)*cos(a),2.36-.29*t-.17*t**3+.10*t*sin(a*2+.5)+.016*t*cos(9*a)-level*.055) for a in angles(64)])
 sheet('Bias mantle',rows,m)
 line('Bound hem',rows[-1],.006,gold if not level else cape,loop=True)
for j in (-1,1):
 rows=[]
 for i in range(7):
  t=i/6
  rows.append([(-.17+j*(.212+.06*t)*sin(a),.32+(.19+.143*t)*cos(a),2.457-.274*t-.19*cos(a)**5-.06*(1-t)*cos(a)) for a in [l*.06 for l in range(54)]])
 sheet('Standing collar',rows,dark,root,False)
 line('Collar welt',rows[0],.006,blue)
 line('Dart',[(-.17,.653,1.993),(-.23,.747,1.947),(-.24,.68,1.83),(-.22,.602,1.72),(-.18,.51,1.58)],.005,blue)
def arm(path):
 rows=tube('Cut sleeve',path,[.09,.175,.169,.147,.163,.15,.165,.139,.143,.127,.132,.115,.111,.095,.065],dark,aspect=.97,N=24,fold=.045)
 for i,m in [(10,cape),(11,gold),(12,cape)]:line('Welt',rows[i],.005,m,loop=True)
 for j in [3,8,15]:line('Crease',[r[j] for r in rows[2:11]],.0025,cape)
arm([(-.53,.32,2.09),(-.63,.37,2.033),(-.728,.439,1.97),(-.82,.51,1.884),(-.868,.555,1.844),(-.91,.614,1.817),(-.958,.70,1.79),(-.986,.774,1.78),(-1.012,.842,1.775),(-1.05,.971,1.758),(-1.067,1.048,1.744),(-1.081,1.116,1.73),(-1.09,1.173,1.718),(-1.095,1.225,1.71),(-1.10,1.278,1.7)])
arm([(.24,.32,2.08),(.32,.31,2.01),(.39,.27,1.91),(.45,.24,1.79),(.49,.23,1.72),(.507,.23,1.64),(.51,.24,1.55),(.48,.29,1.49),(.456,.33,1.47),(.407,.392,1.43),(.373,.446,1.411),(.34,.498,1.388),(.311,.54,1.367),(.282,.583,1.35),(.249,.62,1.335)])
tube('Rest palm',[(.28,.585,1.35),(.206,.653,1.335),(.141,.689,1.32),(.115,.695,1.31)],[.049,.081,.071,.03],skin,aspect=.55)
for i in range(5):
 y=.61+.031*i
 tube('Rest digit',[(.18,y,1.33),(.111,y+.025,1.312),(.05,y+.041,1.298),(.029,y+.047,1.286)],[.019,.017,.014,.002],skin)
tube('Offering palm',[(-.209,-.148,.261),(-.157,-.11,.254),(-.113,-.078,.25),(-.077,-.055,.245),(-.052,-.042,.234),(-.037,-.033,.222)],[.062,.058,.073,.073,.049,.001],skin,card,.61,20)
for i in range(4):
 x=-.091+.021*i;y=.002-.032*i
 path=[(x-.029,y-.016,.244),(x,y,.245),(x+.032,y+.01,.244-.009*i),(x+.054,y+.004,.222-.01*i),(x+.062,y-.006,.206-.01*i),(x+.063,y-.006,.199-.01*i)]
 tube('Phalanx',path,[.019,.019,.017,.016,.013,.003],skin,card,1,12,axis=(0,1,0))
tube('Opposition',[(-.147,-.07,.239),(-.116,-.019,.213),(-.078,.023,.185),(-.047,.03,.173),(-.021,.026,.171),(-.012,.024,.172)],[.029,.031,.025,.022,.015,.002],skin,card)
b.context.view_layer.update()
b.context.preferences.filepaths.save_version=0
b.ops.wm.save_as_mainfile(filepath=str(D/'sixth.blend'),compress=False)

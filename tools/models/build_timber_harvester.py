"""Blender 4.3. Run blender -b -t 4 -P tools/models/build_timber_harvester.py -- OUTPUT_DIR
Build a jointed, presentation-only tier two walker. Blender -Y is forward.
"""
from math import sin, cos, pi, radians
from pathlib import Path
import sys
import bpy
import bmesh
import numpy as np
from mathutils import Vector as V, Matrix

out = Path(sys.argv[sys.argv.index("--")+1])
out.mkdir(exist_ok=True, parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
iron, steel, rim, black = "353942", "78818a", "bdc5c8", "17191b"
rolled, brass, copper, hazard = "827567", "b78a4f", "985035", "e3a83e"
team, lamp = "team_enamel", "lamp"
X,Y,Z = V((1,0,0)),V((0,1,0)),V((0,0,1))
parts = {}
joints = {}


def joint(name, pos=(0,0,0), parent=None):
    global current
    current = name
    parts[name] = []
    joints[name] = (V(pos),parent)


def solid(bm, color, center, bevel=0, basis=None):
    if bevel:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1,
                        affect='EDGES', clamp_overlap=True)
    if len(bm.faces)>1:
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.verts.index_update()
    verts = [(basis @ p.co if basis else p.co.copy())+V(center) for p in bm.verts]
    parts[current].append((color,verts, [tuple(v.index for v in f.verts) for f in bm.faces]))
    bm.free()


def box(c,p,size,b=.024,angle=0):
    bm=bmesh.new()
    bmesh.ops.create_cube(bm,size=1)
    bmesh.ops.scale(bm,vec=size,verts=list(bm.verts))
    solid(bm,c,p,b,Matrix.Rotation(angle,3,'X'))


def rod(c,a,b,r,n=12,bevel=.01):
    a,b=V(a),V(b)
    bm=bmesh.new()
    if r < .1: n=min(n,8)
    bmesh.ops.create_cone(bm,cap_ends=True,cap_tris=False,segments=n,radius1=r,radius2=r,depth=(a-b).length)
    solid(bm,c,(a+b)/2,bevel if r>=.15 else 0,(b-a).to_track_quat('Z','Y').to_matrix())


def wheel(c,p,r,h,axis=X,n=12,b=.012):
    rod(c,V(p)-axis*h/2,V(p)+axis*h/2,r,n,b)


def bar(c,a,b,w,d=None,bevel=.022):
    a,b=V(a),V(b)
    bm=bmesh.new()
    bmesh.ops.create_cube(bm,size=1)
    bmesh.ops.scale(bm,vec=(w,d or w,(b-a).length),verts=list(bm.verts))
    solid(bm,c,(a+b)/2,bevel,(b-a).to_track_quat('Z','Y').to_matrix())


def plate(c,x,profile,width,bevel=.018):
    # Extrude a silhouette in the YZ plane.
    bm=bmesh.new()
    sides=[[bm.verts.new((x+t*width/2,y,z)) for y,z in profile] for t in (-1,1)]
    for side in sides:
        bm.faces.new(side)
    l,r=sides
    for i in range(len(l)):
        bm.faces.new([l[i-1],l[i],r[i],r[i-1]])
    solid(bm,c,(0,0,0),bevel)


def pipe(c,r,*pts):
    for a,b in zip(pts,pts[1:]):
        rod(c,a,b,r,8,.005)
    for p in pts[1:-1]:
        bm=bmesh.new()
        bmesh.ops.create_uvsphere(bm,u_segments=8,v_segments=5,radius=r*1.04)
        solid(bm,c,p)


def piston(a,b,r):
    a,b=V(a),V(b)
    rod(rim,a,b,r*.61)
    rod(steel,a,a.lerp(b,.59),r)
    for k in (.08,.58):
        rod(brass,a.lerp(b,k-.04),a.lerp(b,k+.04),r*1.13)


def axle(p,r,w):
    wheel(black,p,r,w)
    wheel(steel,p,r*.84,w+.042)
    wheel(brass,p,r*.55,w+.071,n=8)
    wheel(iron,p,r*.31,w+.093,n=6)


def stripes(x,y,z,w,h):
    box(black,(x,y,z),(.042,w,h),.008)
    for k in (-.28,0,.28):
        a=y+w*k
        plate(hazard,x+.024,[(a-w*.135,z-h/2),(a,z-h/2),(a+w*.135,z+h/2),(a,z+h/2)],.016,0)


def undercarriage():
    joint('Chassis',(0,0,1.21))
    box(black,(0,0,1.11),(1.62,2.45,.47),.17)
    box(iron,(0,0,1.3),(1.86,2.6,.41),.12)
    box(steel,(0,-1.26,1.24),(1.52,.29,.45),.084)
    for x in (-.54,.54):
        wheel(iron,(x,-1.42,1.29),.158,.16,Y)
        wheel(brass,(x,-1.51,1.29),.133,.065,Y)
        wheel(lamp,(x,-1.55,1.29),.108,.041,Y)
        bar(iron,(x,-1.58,1.18),(x,-1.58,1.4),.032)
    for i in range(4):
        box(black,(-.21+.14*i,-1.413,1.23),(.072,.05,.23),.012)
    for s in (-1,1):
        wheel(black,(s*.88,0,1.22),.192,2.52,Y)
        for i in (-1,0,1):
            leg(s,i)
    joint('Turntable',(0,0,1.55),'Chassis')
    for z,r,h,c in [(1.51,.868,.136,black),(1.6,.81,.12,brass),(1.7,.928,.13,iron)]:
        wheel(c,(0,0,z),r,h,Z,20)
    for i in range(12):
        a=i*pi/6
        bar(iron,(.77*cos(a),.77*sin(a),1.6),(.87*cos(a),.87*sin(a),1.6),.105,.18)


def leg(s,i):
    # Opposed crank and rocker triangles, with the foot on the long outer link.
    y=i*1.02
    def q(x,z,t=0):
        return V((s*x,y+i*(x-.82)*.48+t,z))
    A,B,C,D,E,F=[q(x,z) for x,z in ((.8,1.24),(1.13,1.02),(1.59,1.63),(1.94,.94),(1.46,.64),(1.95,.115))]
    label=('Port' if s<0 else 'Starboard')+('Front','Mid','Rear')[i+1]
    def link(a,b):
        bar(iron,a,b,.195,.195,.034)
        for face in (-1,1):
            bar(steel,a+Y*.096*face,b+Y*.096*face,.049,.111,0)

    def bearing(p):
        wheel(iron,p,.145,.34,Y,10)
        wheel(black,p,.117,.374,Y,10)
        wheel(brass,p,.089,.405,Y,8)
        wheel(steel,p,.059,.431,Y,6)

    joint(label,A,'Chassis')
    for a,b in ((A,C),(C,D),(A,B),(B,D)):
        link(a,b)
    bar(black,B+Y*.125,C+Y*.125,.135)
    piston(A-Y*.145,D-Y*.145,.068)
    for point in (A,B,C):
        bearing(point)
    joint(label+'Knee',D,label)
    for a,b in ((D,E),(D,F),(E,F)):
        link(a,b)
    piston(D+Y*.122,F+Y*.122,.07)
    bearing(D)
    bearing(E)
    joint(label+'Foot',F,label+'Knee')
    bearing(F)
    box(black,(F.x,F.y,.044),(.58,.57,.087),.035)
    box(steel,(F.x,F.y,.104),(.54,.52,.084),.032)
    for j in (-1,1):
        bar(iron,F+Z*.165,F+X*.192*j,.116,.175)


def engine():
    joint('PowerPack',(0,.9,1.8),'Turntable')
    box(iron,(0,.87,2.03),(1.99,1.27,.65),.115)
    box(black,(0,1.485,2.19),(1.71,.21,.81),.075)
    for j in range(6):
        box(steel,(0,1.603,1.94+j*.096),(1.42,.06,.042),.009)
    for s in (-1,1):
        x=s*.91
        wheel(iron,(x,.865,2.14),.285,1.29,Y)
        wheel(steel,(x,.88,2.14),.27,1.34,Y)
        for y in (.41,1.19):
            wheel(black,(x,y,2.14),.307,.087,Y)
            wheel(brass,(x,y,2.14),.314,.043,Y)
        for i in range(3):
            y=.42+i*.298
            box(iron,(s*.48,y,2.54),(.5,.278,.38),.048)
            box(brass,(s*.48,y,2.712),(.428,.25,.06),.016)
            pipe(copper,.047,(s*.665,y,2.624),(s*.736,y,2.6),(s*.77,y,2.4))
        rod(copper,(s*.79,.22,2.445),(s*.79,1.38,2.445),.061)
        p=V((s*.751,1.327,2.45))
        wheel(iron,p+Z*.208,.157,.57,Z)
        for h in (.01,.42):
            wheel(brass,p+Z*h,.17,.07,Z)
        pipe(black,.091,p+Z*.46,p+Z*.785,p+Z*.925+Y*.168)
        rod(steel,p+Z*.879+Y*.116,p+Z*.93+Y*.18,.104)
        rod(black,p+Z*.925+Y*.177,p+Z*.942+Y*.197,.075)
        pipe(copper,.036,(s*1.105,.24,2.23),(s*1.18,.34,2.28),(s*1.18,1.25,2.28),(s*1.081,1.41,2.19))
    wheel(brass,(0,.905,2.69),.239,1.22,Y,16)
    for y in (.42,1.275):
        wheel(copper,(0,y,2.69),.258,.074,Y,16)
    wheel(iron,(0,1.12,3.02),.075,.24,Z)
    wheel(brass,(0,1.12,3.145),.116,.07,Z)

    # Alternate banks front to rear. Rods stay inside their guides at top dead centre.
    for i in range(6):
        x,y=(-.48 if i%2==0 else .48),.42+(i//2)*.298
        joint(f'Piston{i+1}',(x,y,2.796),'PowerPack')
        box(steel,(x,y,2.796),(.417,.242,.107),.023)
        box(iron,(x,y,2.725),(.335,.192,.064),.014)
        for dx in (-.096,.096):
            wheel(rim,(x+dx,y,2.558),.069,.327,Z)
            wheel(iron,(x+dx,y,2.852),.045,.036,Z,6)


def cab():
    joint('Cab',(-.69,-.71,1.82),'Turntable')
    x=-.724
    box(iron,(0,-.399,1.96),(2.105,1.21,.47),.148)
    box(rolled,(x,-.753,2.044),(.965,1.1,.49),.043)
    for side in (-1,1):
        box(iron,(x+side*.403,-1.302,2.059),(.135,.089,.377),.016)
        for h in (1.944,2.17):
            wheel(steel,(x+side*.403,-1.36,h),.047,.048,Y,6)
    box(iron,(x,-.762,2.26),(.938,1.126,.095))
    # Raked armoured cab. Leave a recessed sight slit between the two plates.
    plate(black,x,[(-1.235,2.265),(-.932,3.095),(-.235,3.095),(-.235,2.265)],.776)
    plate(steel,x,[(-1.362,2.27),(-1.184,2.74),(-.204,2.74),(-.204,2.27)],.942,.034)
    plate(steel,x,[(-1.173,2.838),(-1.053,3.104),(-.204,3.104),(-.204,2.838)],.942,.027)
    for side in (-1,1):
        u=x+side*.431
        plate(steel,u,[(-1.193,2.715),(-1.134,2.873),(-.21,2.873),(-.21,2.715)],.08,.01)
        box(iron,(u+side*.045,-.75,2.79),(.04,.553,.092),.012)
        box(black,(u+side*.066,-.75,2.79),(.018,.48,.056),.006)
        box(steel,(u,-.803,2.073),(.102,.585,.298),.038)
        box(brass,(u+side*.05,-.61,2.126),(.067,.17,.055))
    box(iron,(x,-1.165,2.859),(.833,.111,.056),.013,-.36)
    box(iron,(x,-.641,3.105),(.985,.941,.099),.03)
    box(team,(x,-.641,3.159),(.963,.922,.06),.018)
    box(steel,(x,-.641,3.193),(.844,.802,.084),.026)
    box(iron,(x,-.605,3.242),(.542,.444,.045),.019)
    box(steel,(x,-.605,3.266),(.485,.39,.045),.018)
    for side in (-1,1):
        box(iron,(x+side*.147,-.413,3.283),(.106,.077,.067),.014)
    box(iron,(x,-1.32,2.089),(.623,.057,.22))
    for i in range(5):
        box(steel,(x-.24+i*.12,-1.36,2.09),(.051,.036,.162),.009)


def grapple():
    origin=(1,-.595,2.226)
    joint('GrappleShoulder',origin,'Turntable')
    profile=[(-1.24,1.885),(-1.24,2.407),(-.843,2.846),(.174,2.846),(.269,2.02),(-.14,1.804)]
    plate(rolled,.762,profile,.853,.042)
    # Bolted reinforcement under the shoulder cap.
    box(iron,(.766,-1.25,2.385),(.85,.086,.118),.017)
    for u in (.439,1.09):
        wheel(steel,(u,-1.304,2.385),.053,.047,Y,6)
    plate(steel,.778,[(-1.191,2.53),(-.864,2.909),(.125,2.909),(.145,2.454),(-.88,2.454)],.852,.045)
    # A single painted band wraps over the shoulder and its sloping nose.
    plate(team,1.062,[(-1.2,2.544),(-.871,2.923),(.12,2.923),(.12,2.87),(-.85,2.87),(-1.16,2.515)],.086,.009)
    for y in (-.77,-.084):
        for z in (2.53,2.805):
            wheel(steel,(1.215,y,z),.044,.044,X,6)
    box(iron,(.689,-.261,2.929),(.518,.536,.051))
    for i in range(3):
        box(steel,(.693,-.433+i*.156,2.968),(.384,.073,.049),.012)
    for i in range(3):
        box(black,(.768+i*.115,-1.245,2.16),(.064,.055,.23),.009)
    a=V((1.32,-.637,2.312))
    b=V((1.51,-1.47,2.146))
    c=V((1.54,-2.32,1.875))
    axle(a,.318,.55)
    bar(iron,a,b,.405,.417,.056)
    bar(rolled,a+X*.19,b+X*.19,.125,.355,.025)
    for t in (.19,.81):
        wheel(steel,a.lerp(b,t)+X*.258,.067,.062,X,6)
    piston(a+Z*.246,b+Z*.221,.123)
    axle(b,.261,.565)
    joint('GrappleForearm',b,'GrappleShoulder')
    bar(iron,b,c,.461,.432,.062)
    plate(steel,1.752,[(-1.49,2.304),(-2.257,2.051),(-2.261,1.732),(-1.48,1.952)],.097,.034)
    stripes(1.81,-1.866,2.011,.538,.141)
    for side in (-1,1):
        offset=X*side*.128+Z*.243
        piston(b+offset,c+offset,.104)
        pipe(black,.046,a+X*.18+Y*.139,a+X*.32+Z*.215,
             b+X*.332+Z*(.205+side*.067),c+X*.314+Z*(.144+side*.075),c+X*.254)
    # Through-pin with oil seals. Two outer hooks close around the central shoe.
    wheel(iron,c,.241,.994)
    for side in (-1,1):
        end=c+X*side*.49
        wheel(black,end,.202,.073)
        wheel(brass,end+X*side*.04,.151,.065)
        wheel(steel,end+X*side*.088,.103,.06,n=6)
    for sign,name in ((1,'JawUpper'),(-1,'JawLower')):
        joint(name,c,'GrappleForearm')
        # Concave machined bearing faces seat a log running parallel to the hinge.
        profile=[(.01,.044),(.304,.191),(.45,.353),(.686,.413),
                 (.911,.351),(1.121,.153),(1.172,.222),(.988,.506),
                 (.721,.638),(.388,.604),(.079,.391)]
        for dx in ((-.35,.35) if sign==1 else (0,)):
            x=c.x+dx
            width=.232 if sign==1 else .408
            def cheek(color,at,shape,depth,bevel=.019):
                plate(color,at,[(c.y-d,c.z+sign*h) for d,h in shape],depth,bevel)
            cheek(steel,x,profile,width,.031)
            for side in (-1,1):
                face=x+side*width/2
                cheek(iron,face,[(.101,.153),(.474,.416),(.758,.489),
                      (.976,.418),(.735,.579),(.397,.54),(.113,.354)],.044,.012)
                for d,h in ((.298,.364),(.676,.525)):
                    wheel(brass,(face+side*.022,c.y-d,c.z+sign*h),.048,.042,n=6)
            cheek(rim,x,[(.916,.358),(1.12,.136),(1.179,.22),(1.053,.404)],width+.024)
            for d,h in ((.49,.37),(.862,.36)):
                cheek(black,x,[(d-.074,h+.051),(d,h-.035),(d+.065,h+.045)],width+.017,.008)
        if sign==1:
            wheel(iron,c-Y*.35+Z*.442,.092,.729)
            wheel(steel,c-Y*.35+Z*.442,.065,.964)


def boom():
    a,b,c=V((-.012,-.817,2.193)),V((-.012,-2.0,2.794)),V((-.012,-2.782,1.155))
    joint('Lift',a,'Turntable')
    axle(a,.299,.753)
    plate(rolled,a.x,[(-.705,2.374),(-1.72,2.98),(-2.115,2.976),(-2.205,2.668),(-1.098,2.064),(-.78,2)],.416,.034)
    piston(a-Z*.233,b-Z*.183,.117)
    for s in (-1,1):
        bar(steel,a+s*X*.207,b+s*X*.207,.068,.148)
        piston(a+Y*.04+Z*.326+s*X*.125,b+Z*.24+s*X*.125,.081)
    # Nested, rigid telescoping sleeves. Both retract inside the upper arm.
    direction=(b-a).normalized()
    joint('Extension',b,'Lift')
    bar(steel,b-direction*.98,b,.295,.265,.035)
    for k in (.11,.23):
        rod(brass,b-direction*k,b-direction*(k+.059),.206)
    # Keep the inner ram coaxial with the sleeve as the forearm pivots.
    joint('InnerRam',b,'Extension')
    bar(iron,b-direction*.96,b,.218,.177,.027)
    for side in (-1,1):
        start=b+X*.109*side
        rod(rim,start-direction*.954,start,.043,8)

    joint('Elbow',b,'InnerRam')
    axle(b,.243,.604)
    plate(rolled,b.x,[(-1.845,2.804),(-2.136,3.07),(-2.34,2.955),(-2.946,1.172),(-2.662,1.047)],.334,.029)
    for s in (-1,1):
        piston(b+s*X*.221,c+s*X*.221,.086)
    pipe(black,.048,b+X*.26,b+X*.303-Z*.34,c+X*.243+Y*.28,c)
    axle(c,.207,.54)
    # Reinforcing straps sit on the forearm and move with the elbow.
    for t in (.235,.786):
        center=b.lerp(c,t)-Y*.046
        box(iron,center,(.387,.383,.13),.017,-.329)
        wheel(steel,center-Y*.19+Z*.064,.055,.058,V((0,-.946,.323)),6)
    # Paint the sloping front face, leaving the moving rams clear.
    def face_pt(x,t):
        return V((x,-2.946-.007+.606*t,1.172+1.783*t))
    for i in range(6):
        corners=[face_pt(x,.168+.062*(i+j)+.047*k)
                 for x,k,j in [(-.023,0,0),(.219,1,0),(.219,1,1),(-.023,0,1)]]
        bm=bmesh.new()
        bm.faces.new([bm.verts.new(v) for v in corners])
        solid(bm,black if i%2 else hazard,(0,0,0))
    # Pitch cancels the lift angle at the wrist. Roll turns the complete saw cartridge.
    joint('Wrist',c,'Elbow')
    wheel(iron,c-Y*.155,.197,.37,Y)
    wheel(brass,c-Y*.288,.206,.094,Y)
    joint('Roll',c,'Wrist')
    p=V((-.012,-3.492,1.155))
    bar(iron,c-Y*.25,p-X*.235,.212,.24)
    bar(rolled,c-Y*.261-Z*.075,p-X*.242-Z*.076,.232,.115)
    wheel(black,p-X*.227,.266,.293)
    wheel(brass,p-X*.289,.237,.088)
    wheel(steel,p,.135,.683)
    wheel(brass,p-X*.362,.161,.05,X,8)
    wheel(iron,p-X*.401,.117,.051,X,6)
    # A short safety shroud leaves the forward teeth exposed.
    def arc(r,i):
        t=-.51+i*.178
        return (p.y+r*sin(t),p.z+r*cos(t))
    for i in range(10):
        plate(rolled,p.x,[arc(.945,i),arc(.945,i+1),arc(.835,i+1),arc(.835,i)],.46,0)
        for s in (-1,1):
            plate(iron if i%2 else hazard,p.x+s*.186,
                  [arc(.85,i),arc(.85,i+1),arc(.682,i+1),arc(.682,i)],.064,0)
    bar(steel,p-X*.245,p-X*.19+Z*.868+Y*.216,.105,.169)
    joint('Blade',p,'Roll')
    wheel(rim,p,.708,.082,X,48)
    for s in (-1,1):
        wheel(steel,p+X*s*.041,.612,.026,X,32,.005)
        wheel(rim,p+X*s*.057,.509,.017,X,32,.005)
        wheel(iron,p+X*s*.112,.207,.106,X,16)
        wheel(brass,p+X*s*.161,.14,.07,X,8)
        for i in range(3):
            t=i*2*pi/3
            wheel(iron,p+X*s*.069+Y*.392*cos(t)+Z*.392*sin(t),.054,.034,X,8)
    for i in range(16):
        def tooth(offset,r):
            t=(i+offset)*pi/8
            return (p.y+r*cos(t),p.z+r*sin(t))
        plate(rim,p.x,[tooth(0,.682),tooth(.43,.817),tooth(.72,.817),tooth(.63,.682)],.103,.008)


undercarriage()
engine()
cab()
grapple()
boom()


def rgb(code):
    return np.array([int(code[i:i+2],16)/255 for i in (0,2,4)])**2.2


def patina():
    # Tileable, seeded oxidation. One embedded atlas for every non-enamel plate.
    rng=np.random.default_rng(481)
    def octave(n):
        f=np.arange(256)*n/256
        i=f.astype(int)
        t=f-i
        a=rng.normal(size=(n,n))
        a=a[i]*(1-t[:,None])+a[(i+1)%n]*t[:,None]
        return a[:,i]*(1-t)+a[:,(i+1)%n]*t
    oxide=octave(12)*.49+octave(35)*.52+octave(98)*.46+octave(256)*.36
    rust=np.clip((oxide-1.05)*2.6,0,1)[:,:,None]
    value=(.94+octave(13)*.09+octave(76)*.045+octave(256)*.055)[:,:,None]
    oil=np.clip((octave(4)+.48*octave(12)+.12*octave(65)-.28)*1.35,0,1)
    polish=np.clip(.7*octave(11)+.4*octave(180)-1.22,0,1)
    finish=bpy.data.images.new('Oil and steel',1024,1024,alpha=False,is_data=True)
    packed=np.ones((1024,1024,4),dtype=np.float32)
    image=bpy.data.images.new('Worn enamel',1024,1024,alpha=False)
    pixels=np.ones((1024,1024,4),dtype=np.float32)
    for k,c in enumerate(colors):
        y,x=divmod(k,4)
        region=np.s_[y*256:y*256+256,x*256:x*256+256]
        metal=c in (rolled,steel,iron,black,rim,brass,copper)
        film=oil*(.84 if c in (rolled,iron,steel,black,copper) else .44 if metal else .32)
        scratches=polish*(.48 if metal else .22)
        tint=rgb(c)*(1-rust)+rust*rgb("853818")
        tint=tint*(1-film[:,:,None])+film[:,:,None]*rgb("211b14")
        tint=tint*(1-scratches[:,:,None])+scratches[:,:,None]*rgb(rim)
        pixels[region][:,:,:3]=np.clip(tint*value,0,1)**(1/2.2)
        packed[region][:,:,1]=np.clip((.54 if metal else .67)-film*.16+rust[:,:,0]*.23,.45,.8)
        packed[region][:,:,2]=np.clip((.87 if metal else .42)-rust[:,:,0]*.48-film*.24,.18,.89)
    finish.pixels.foreach_set(packed.ravel())
    finish.pack()
    image.pixels.foreach_set(pixels.ravel())
    image.pack()
    # Preserve the team tint while breaking up the clear coat near panel edges.
    coat=bpy.data.images.new('Enamel film',256,256,alpha=False)
    rgba=np.ones((256,256,4),dtype=np.float32)
    rgba[:,:,:3]=np.clip(value**.5-.39*rust-.19*oil[:,:,None],.27,1)
    coat.pixels.foreach_set(rgba.ravel())
    coat.pack()
    return image,finish,coat


colors=sorted({c for group in parts.values() for c,_,_ in group if c not in (team,lamp)})
assert len(colors)<=16,colors
atlas,finish,coat=patina()
materials={}
for name,code,metal,rough in [('Cladding','ffffff',.67,.56),(team,'356bb3',.33,.55),
                              (lamp,'ffcb69',.1,.45)]:
    m=bpy.data.materials.new(name)
    m.use_nodes=True
    bs=m.node_tree.nodes.get("Principled BSDF")
    bs.inputs['Base Color'].default_value=(*rgb(code),1)
    bs.inputs['Metallic'].default_value=metal
    bs.inputs['Roughness'].default_value=rough
    if name=='Cladding':
        node=m.node_tree.nodes.new('ShaderNodeTexImage')
        node.image=atlas
        m.node_tree.links.new(node.outputs[0],bs.inputs['Base Color'])
        maps=m.node_tree.nodes.new('ShaderNodeTexImage')
        maps.image=finish
        split=m.node_tree.nodes.new('ShaderNodeSeparateColor')
        m.node_tree.links.new(maps.outputs[0],split.inputs[0])
        for channel,prop in ((1,'Roughness'),(2,'Metallic')):
            m.node_tree.links.new(split.outputs[channel],bs.inputs[prop])
    if name==team:
        tex=m.node_tree.nodes.new('ShaderNodeTexImage')
        tex.image=coat
        mix=m.node_tree.nodes.new('ShaderNodeMix')
        mix.data_type='RGBA'
        mix.blend_type='MULTIPLY'
        mix.inputs[0].default_value=1
        mix.inputs[6].default_value=(*rgb(code),1)
        m.node_tree.links.new(tex.outputs[0],mix.inputs[7])
        m.node_tree.links.new(mix.outputs[2],bs.inputs['Base Color'])
    if name==lamp:
        bs.inputs['Emission Color'].default_value=(*rgb(code),1)
        bs.inputs['Emission Strength'].default_value=3
    materials[name]=m

objects={}
for name,group in parts.items():
    center,parent=joints[name]
    verts,faces,paints=[],[],[]
    for c,vs,fs in group:
        faces.extend(tuple(i+len(verts) for i in f) for f in fs)
        verts.extend(v-center for v in vs)
        paints.extend([c]*len(fs))
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],faces)
    mesh.update()
    uv=mesh.uv_layers.new()
    slots={}
    for f,c in zip(mesh.polygons,paints):
        label=c if c in materials else 'Cladding'
        if label not in slots:
            slots[label]=len(slots)
            mesh.materials.append(materials[label])
        f.material_index=slots[label]
        if label not in ('Cladding',team):
            continue
        y,x=divmod(colors.index(c),4) if c!=team else (0,0)
        normal=max(range(3),key=lambda i:abs(f.normal[i]))
        a,b=(normal+1)%3,(normal+2)%3
        for loop in f.loop_indices:
            v=verts[mesh.loops[loop].vertex_index]-f.center
            uv.data[loop].uv=(.5+v[a]*.68,.5+v[b]*.68) if c==team else ((x+.5+v[a]*.42+.035*sin(f.index))/4,(y+.5+v[b]*.42+.035*cos(f.index))/4)
    ob=bpy.data.objects.new(name,mesh)
    objects[name]=ob
    scene.collection.objects.link(ob)
    if parent:
        ob.parent=objects[parent]
        center=center-joints[parent][0]
    ob.location=center


def pose(site):
    objects['JawUpper'].rotation_euler.x=radians(-10)
    objects['JawLower'].rotation_euler.x=radians(10)
    objects['Lift'].rotation_euler.x=radians(19 if site else 0)
    objects['Wrist'].rotation_euler.x=-objects['Lift'].rotation_euler.x
    objects['Roll'].rotation_euler.y=pi/2 if site else 0
    objects['Turntable'].rotation_euler.z=radians(-12 if site else 0)
    bpy.context.view_layer.update()


for site,suffix in [(False,'Mobile'),(True,'Site')]:
    pose(site)
    bpy.ops.export_scene.gltf(filepath=str(out/('Timber'+suffix+'.glb')),export_format='GLB',
                              export_animations=False, export_yup=True)
pose(False)
bpy.ops.wm.save_as_mainfile(filepath=str(out/'TimberHarvester.blend'))

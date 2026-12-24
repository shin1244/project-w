"""Blender 4.3: blender -b -t 4 --python-exit-code 1 -P tools/models/build_workshop.py -- /tmp/works
Then run tools/models/build_workshop.gd to bake the three meshes used by Workshop.tscn.
Model coordinates: +Y faces the exit, +Z up, +X screen left.
"""
import sys
from math import cos, sin, tau, pi
from pathlib import Path
from random import Random

import bmesh
import bpy
from mathutils import Vector as V

out = Path(sys.argv[sys.argv.index("--")+1])
out.mkdir(exist_ok=True, parents=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
X, Y, Z = V((1,0,0)), V((0,1,0)), V((0,0,1))
iron, coal, steel, edge = '424248', '221f23', '777477', 'a8a6a0'
gunmetal = '595650'
bronze, gold, rust, wood = 'a3542e', 'd09143', '784333', '734c38'
stone, paint, heat = 'aca18c', 'team_enamel', 'fire'
SCALE = 1.10  # Baked into mesh and pivot coordinates, not the scene root.
PORTAL_OFFSET = .235
WHEEL_X = 1.55
rng = Random(90)
materials = {}
for name in ('Mill', paint, heat):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (1,1,1,1)
    materials[name] = m
groups = {name: ([], [], [], []) for name in ('Workshop','WorkshopFlywheel','WorkshopPress')}


def part(bm, color, center, bevel=0, direction=Z, *, uniform=False):
    if bevel:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=1, affect='EDGES')
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    vertices, faces, shades, surfaces = groups[group]
    bm.verts.index_update()
    rot = V(direction).to_track_quat('Z','Y')
    base = len(vertices)
    mat = 1 if color == paint else 2 if color == heat else 0
    code = ('ffffff' if mat == 1 else 'ff7c26' if mat == 2 else color)
    tint = [(int(code[k:k+2],16)/255) for k in (0,2,4)]
    patina = rng.uniform(.8,1.07)
    for v in bm.verts:
        vertices.append(rot @ v.co + V(center))
        value = patina * rng.uniform(.82,1.15) if mat != 2 and not uniform else 1
        shades.append((*[min(1.0,x*value) for x in tint],1))
    for f in bm.faces:
        faces.append([base + v.index for v in f.verts])
        surfaces.append(mat)
    bm.free()


def box(c,p,size,b=.015,axis=Z,*,uniform=False):
    bm=bmesh.new()
    bmesh.ops.create_cube(bm,size=1)
    bmesh.ops.scale(bm,vec=V(size),verts=list(bm.verts))
    part(bm,c,p,min(min(size)*.26,b),axis,uniform=uniform)


def beam(c,a,b,w,d=None,bev=.009):
    a,b=V(a),V(b)
    box(c,(a+b)/2,(w,d or w,(a-b).length),bev,b-a)


def cyl(c,p,r,h,axis=Z,n=12,top=None):
    bm=bmesh.new()
    bmesh.ops.create_cone(bm,cap_ends=True,cap_tris=False,segments=n,radius1=r,radius2=top or r,depth=h)
    part(bm,c,p,min(.016,h*.18) if r>.14 else 0,axis)


def rod(c,a,b,r,n=10):
    a,b=V(a),V(b)
    cyl(c,(a+b)/2,r,(a-b).length,b-a,n)


def pipe(c,r,*points):
    for a,b in zip(points,points[1:]):
        rod(c,a,b,r)
    for a,b,d in zip(points,points[1:],points[2:]):
        cyl(c,b,r*1.16,r*1.75,V(d)-V(a),10)


def ring(c,p,outer,inner,h,n=24):
    bm=bmesh.new()
    loops=[[bm.verts.new((r*cos(i*tau/n),r*sin(i*tau/n),z)) for i in range(n)]
           for r,z in [(outer,-h/2),(outer,h/2),(inner,h/2),(inner,-h/2)]]
    for a,b in zip(loops,loops[1:]+loops[:1]):
        for i in range(n):
            bm.faces.new([a[i-1],a[i],b[i],b[i-1]])
    part(bm,c,p,min(.009,h*.18))


def foundation():
    # A quiet iron apron separates the three machines. Keep both aisles clear.
    for c,z,r,h in [(iron,.05,2.18,.10),(stone,.138,2.15,.145),(coal,.22,2.13,.067),
                    (steel,.258,2.10,.045),(iron,.289,2.06,.046)]:
        cyl(c,(0,0,z),r,h,n=16)
    for i in range(8):
        a=tau*(i+.5)/8
        d=V((cos(a),sin(a),0))
        beam(coal,d*.95+Z*.31,d*2.02+Z*.31,.038,.012,0)
    # Recessed timber runway, with long uninterrupted steel rails.
    for j in range(5):
        box(wood,(0,.50+j*.333,.339),(1.08,.315,.054))
    for side in [-1,1]:
        x=side*.37
        box(coal,(x,1.08,.373),(.14,1.88,.063))
        box(edge,(x,1.08,.415),(.084,1.88,.047))
    # Low furnace on two saddles. The daylight above it opens up the portal.
    box(coal,(0,-1.24,.745),(1.95,.81,.87),.09)
    for i in range(-2,3):
        box(heat,(i*.15,-.83,.78),(.082,.045,.44))
    for side in (-1,1):
        box(iron,(side*.824,-1.30,.763),(.28,.95,.91),.05)


def boiler():
    # Transverse pressure vessel and staggered exhaust stacks.
    y=-1.30
    cyl(iron,(0,y,1.47),.52,2.30,X,24)
    cyl(gunmetal,(0,y,1.47),.539,2.15,X,24)
    for x in (-1.06,1.06):
        cyl(iron,(x,y,1.47),.568,.09,X,24)
    for x in (-.56,.56):
        cyl(paint,(x,y,1.47),.568,.155,X,24)
    for side,h in [(1,3.24),(-1,2.78)]:
        for r,x,c in [(.465,1.16,steel),(.36,1.205,coal),(.27,1.25,bronze)]:
            cyl(c,(side*x,y,1.47),r,.085,X,16)
        x=side*.845
        cyl(iron,(x,y,1.994),.267,.46,Z,16,.19)
        cyl(coal,(x,y,(h+2.08)/2),.176,h-2.08,Z,16,.145)
        cyl(bronze,(x,y,2.17),.21,.091)
        cyl(steel,(x,y,h-.321),.173,.06)
        ring(gold,(x,y,h-.062),.202,.116,.123,16)
        cyl(coal,(x,y,h-.14),.135,.023)
    # One broad steam main. The split to the lifting cylinder is inside the arch.
    pipe(bronze,.102,(0,y,1.96),(0,y,2.126),(0,-1.105,2.30),
         (0,-.454+PORTAL_OFFSET,2.30),(0,-.145+PORTAL_OFFSET,2.14))
    for py in (-1.04,-.33):
        cyl(gold,(0,py,2.30),.127,.073,Y)


def gantry():
    # Splayed portal with cast ribs, runners and a pressure dial.
    for s in (-1,1):
        x=s*.694
        box(iron,(x,.235,1.21),(.286,.515,1.81),.038)
        box(gunmetal,(x,.507,1.27),(.198,.06,1.29))
        cyl(edge,(s*.504,.281,1.37),.061,1.51)
        for z in (.565,1.86):
            box(steel,(x,.245,z),(.331,.586,.144))
            cyl(gold,(x,.553,z),.054,.063,Y,6)
        beam(iron,(x,.976,.349),(x,.38,1.69),.145,.16)
        box(steel,(x,.976,.396),(.247,.298,.152))
        box(iron,(x,.342,2.134),(.36,.724,.374),.051)
        box(gunmetal,(x,.342,2.332),(.38,.759,.087))
        box(paint,(s*.534,.612,1.916),(.174,.117,.082),uniform=True)
    box(iron,(0,.182,2.09),(1.58,.836,.288),.043)
    box(steel,(0,.18,2.233),(1.54,.877,.097))
    cyl(iron,(0,.222,2.39),.48,.383,n=16)
    # Six front facets between the bronze rims, split around the pressure dial.
    # The two rims close the sleeve, so it needs no end caps or overlaid decals.
    for c,panels in [(paint,(0,1,2,5,6,7)),(gunmetal,(3,4,*range(8,16)))]:
        bm=bmesh.new()
        for i in panels:
            # part() maps local -Y to the front for vertical parts.
            a,b=pi+i*tau/16,pi+(i+1)*tau/16
            bm.faces.new([bm.verts.new((.497*cos(t),.497*sin(t),z))
                          for t,z in [(a,2.34),(b,2.34),(b,2.60),(a,2.60)]])
        part(bm,c,(0,.222,0))
    for z in (2.317,2.62):
        cyl(bronze,(0,.222,z),.52,.066,n=16)
    ring(iron,(0,.222,2.68),.469,.367,.09)
    cyl(coal,(0,.222,2.669),.37,.065,n=24)
    for i in range(-2,3):
        box(heat,(i*.118,.222,2.707),(.071,.565-abs(i)*.093,.028),.005)
    for c,y,r in [(iron,.69,.224),(gold,.739,.18),(stone,.774,.141)]:
        cyl(c,(0,y,2.235),r,.061,Y,16)
    beam(coal,(0,.814,2.231),(-.079,.814,2.31),.035)
    cyl(coal,(0,.818,2.235),.037,.026,Y)


def carriage():
    box(coal,(0,.788,.494),(1.014,.886,.132))
    box(steel,(0,.788,.574),(1.048,.844,.074))
    cyl(iron,(0,.727,.708),.379,.196,n=12)
    cyl(steel,(0,.727,.818),.407,.075,n=12)
    cyl(iron,(0,.727,.865),.309,.07,n=12)
    cyl(coal,(0,.727,.915),.247,.056)
    for s in (-1,1):
        for y,finish in ((.495,bronze),(.953,paint)):
            cyl(finish,(s*.372,y,.746),.112,.198,X)
            cyl(iron,(s*.468,y,.746),.074,.057,X)
            beam(steel,(s*.468,y,.746),(s*.508,y+.124,.521),.108)
        cyl(heat,(s*.319,1.237,.51),.05,.046,Y)


def drive():
    # Bearing and gearbox. The wheel spins in its own local XY plane.
    x=WHEEL_X
    box(iron,(x,-.187,.764),(.572,.811,.906),.064)
    box(gunmetal,(x,-.187,1.226),(.593,.815,.125),.04)
    cyl(steel,(x,.22,.984),.242,.316,Y,16)
    # One exposed return line runs from the end cap into the gearbox.
    pipe(bronze,.082,(1.26,-1.30,1.47),(x,-1.30,1.47),
         (x,-1.12,1.47),(x,-.56,1.47),(x,-.375,1.29),(x,-.375,1.214))
    cyl(gold,(x,-.78,1.47),.105,.085,Y)
    for i in (-1,0,1):
        box(coal,(x+.287,-.194,.782+i*.132),(.033,.458,.062))



def flywheel():
    ring(iron,(0,0,0),.551,.394,.207,32)
    ring(gold,(0,0,.105),.537,.462,.066,32)
    ring(bronze,(0,0,.105),.444,.394,.052,32)
    for i in range(6):
        a=tau*i/6
        d=V((cos(a),sin(a),0))
        beam(steel,d*.09,d*.426,.103,.095)
    cyl(iron,(0,0,.039),.178,.277)
    cyl(gold,(0,0,.172),.121,.117,n=8)
    cyl(coal,(0,0,.24),.076,.048,n=6)
    cyl(bronze,(.237,0,.065),.095,.134)


def press():
    # The rod remains inside the head over the full 0.42 stroke.
    cyl(edge,(0,0,.73),.166,.909,n=16)
    cyl(bronze,(0,0,.291),.259,.151)
    box(iron,(0,0,.153),(.798,.517,.226),.038)
    box(steel,(0,0,.052),(.716,.431,.101))
    # These two end caps travel with the ram, clear of the diagonal stripes.
    for side in (-1,1):
        box(paint,(side*.405,.185,.153),(.085,.19,.204))
    for i in range(-2,3):
        beam(gold,(i*.143-.044,.265,.081),(i*.143+.044,.265,.224),.072,.042)


def crane():
    # High, raked derrick on the starboard apron. Two open steel trusses,
    # a head sheave, back stays and a twin-fall tackle over the loading pallet.
    x=-1.715
    box(iron,(x,-.088,.442),(.591,.78,.26),.048)
    cyl(bronze,(x,-.088,.602),.286,.111)
    cyl(iron,(x,-.088,.848),.226,.415)
    box(gunmetal,(x,-.088,1.124),(.465,.54,.304),.04)
    pivot=V((x,.038,1.30))
    head=V((x,-.57,3.32))
    tip=V((-1.565,1.056,2.59))
    for side in (-1,1):
        d=X*(side*.144)
        heel=pivot+d
        nose=tip+d
        tower=head+d
        beam(iron,(heel.x,-.186,1.17),tower,.12,.105)
        beam(steel,heel,tower,.087)
        beam(iron,heel,nose,.115,.096)
        beam(steel,heel+Z*.303,nose+Z*.239,.083)
        for k in range(4):
            a=heel.lerp(nose,k/4)+Z*(.285 if k%2 else 0)
            b=heel.lerp(nose,(k+1)/4)+Z*(0 if k%2 else .265)
            beam(bronze,a,b,.056)
        rod(coal,tower+Z*.087,nose+Z*.191,.024)
        rod(coal,tower,(heel.x,-.31,.51),.028)
        cyl(bronze,heel,.166,.135,X)
        cyl(gold,heel+side*X*.075,.09,.078,X,6)
        cyl(bronze,tower,.135,.09,X)
        cyl(iron,nose+Z*.105,.155,.087,X)
        cyl(gold,nose+Z*.105+side*X*.055,.085,.055,X,6)
        rod(coal,nose-side*X*.086,(tip.x+side*.058,tip.y,1.735),.021)
        rod(steel,(tip.x,tip.y,1.735),(tip.x+side*.217,tip.y,1.405),.024)
    for j in range(3):
        a=pivot.lerp(head,j/3)-X*.144
        b=pivot.lerp(head,(j+1)/3)+X*.144
        beam(steel,a if j%2==0 else a+X*.288,b if j%2==0 else b-X*.288,.068)
    cyl(steel,head,.061,.447,X)
    box(iron,head-Z*.235,(.41,.292,.24),.033)
    cyl(coal,tip+Z*.103,.084,.395,X)
    box(iron,tip+Z*.271,(.438,.165,.094))
    cyl(heat,tip+Z*.372,.061,.112)
    cyl(bronze,(tip.x,tip.y,1.724),.103,.167,X)
    box(iron,(tip.x,tip.y,1.229),(.538,.133,.386))
    box(steel,(tip.x,tip.y+.073,1.229),(.452,.042,.249))
    for side in (-1,1):
        box(steel,(tip.x+side*.185,tip.y+.109,1.229),(.046,.046,.351))


def assemble(name,data):
    vertices,faces,shades,surfaces=data
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata([v*SCALE for v in vertices],[],faces)
    for mat in materials.values():
        mesh.materials.append(mat)
    mesh.polygons.foreach_set('material_index',surfaces)
    colors=mesh.color_attributes.new(name='Color',type='FLOAT_COLOR',domain='POINT')
    colors.data.foreach_set('color',[k for v in shades for k in v])
    mesh.update()
    # Box projection in metre units so corrosion stays at a consistent scale.
    uv=mesh.uv_layers.new(name="PlateUV")
    for face in mesh.polygons:
        axis=max(range(3),key=lambda k:abs(face.normal[k]))
        for i in face.loop_indices:
            co=vertices[mesh.loops[i].vertex_index]
            uv.data[i].uv=(co[(axis+1)%3],co[(axis+2)%3])
    obj=bpy.data.objects.new(name,mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


group='Workshop'
foundation()
boiler()
# Move the press bay and its carriage forward as one assembly.
portal_start=len(groups[group][0])
gantry()
carriage()
for point in groups[group][0][portal_start:]:
    point.y+=PORTAL_OFFSET
drive()
crane()
group='WorkshopFlywheel'
flywheel()
group='WorkshopPress'
press()
objects={name:assemble(name,data) for name,data in groups.items()}
objects['WorkshopFlywheel'].location=V((WHEEL_X,.46,.984))*SCALE
objects['WorkshopFlywheel'].rotation_euler.x=-pi/2
objects['WorkshopPress'].location=V((0,.564+PORTAL_OFFSET,.952))*SCALE
bpy.ops.export_scene.gltf(filepath=str(out/'Workshop.glb'),export_format='GLB',
                          export_vertex_color='ACTIVE',export_normals=True)

# Preview the stored colour channels in Blender. Godot handles paint replacement,
# weathering and the fire material when importing the neutral GLB above.
for name,m in materials.items():
    m.use_nodes=True
    tree=m.node_tree
    shader=tree.nodes.get('Principled BSDF')
    shader.inputs['Metallic'].default_value=.41
    shader.inputs['Roughness'].default_value=.59
    if name==paint:
        shader.inputs['Base Color'].default_value=(.036,.134,.41,1)
    elif name==heat:
        shader.inputs['Emission Color'].default_value=(1,.24,.015,1)
        shader.inputs['Emission Strength'].default_value=1.3
    else:
        vertex=tree.nodes.new('ShaderNodeVertexColor')
        vertex.layer_name='Color'
        gamma=tree.nodes.new('ShaderNodeGamma')
        gamma.inputs['Gamma'].default_value=2.2
        vertex.location=(-600,260)
        gamma.location=(-380,260)
        tree.links.new(vertex.outputs['Color'],gamma.inputs['Color'])
        tree.links.new(gamma.outputs['Color'],shader.inputs['Base Color'])
for area in bpy.context.screen.areas:
    if area.type=='VIEW_3D':
        area.spaces.active.shading.type='MATERIAL'
        area.spaces.active.region_3d.view_location=(0,0,1.4)
        area.spaces.active.region_3d.view_distance=7
        area.spaces.active.region_3d.view_rotation=V((-6,-9,-7)).to_track_quat('-Z','Y')
bpy.ops.wm.save_as_mainfile(filepath=str(out/'Workshop.blend'))

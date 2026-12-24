"""Blender 4.3: blender -b -t 2 --python tools/build_heavy_foundry.py [-- file.blend]
Godot joint-local coordinates. Keep live modifiers in the source; bake one mesh per socket.
"""
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector
from mathutils.noise import noise

OUT = Path(__file__).resolve().parents[1] / "units/models/foundry"
OUT.mkdir(exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
iron, edge, brass, copper, black, bone, yellow, team = (
    "454954", "898679", "bc8845", "954b32", "242632", "c9bda2", "d29736", "team_enamel")
groups = {}


def v(p):
    return Vector((p[0], -p[2], p[1]))


def paint(o, color, bevel=0):
    o["paint"] = color
    o.color = (*linear("3867a2" if color == team else color), 1)
    groups[current].append(o)
    if bevel:
        mod = o.modifiers.new("Rolled edge", 'BEVEL')
        mod.width, mod.segments, mod.angle_limit = bevel, 1, .60
    return o


def linear(code):
    return [(int(code[i:i+2], 16)/255)**2.2 for i in (0,2,4)]


def box(c, p, dims, b=.024, slope=0):
    bpy.ops.mesh.primitive_cube_add(size=1, location=v(p))
    o = bpy.context.object
    for pt in o.data.vertices:
        pt.co *= Vector((dims[0],dims[2],dims[1]))
    o.rotation_euler.x = slope
    return paint(o,c,b)


def pin(c,p,r,h,axis='x',n=12,b=.012):
    bpy.ops.mesh.primitive_cylinder_add(vertices=n, radius=r, depth=h, location=v(p))
    o = bpy.context.object
    o.rotation_euler.y = math.pi/2 if axis=='x' else 0
    o.rotation_euler.x = math.pi/2 if axis=='z' else 0
    return paint(o,c,b)


def pipe(c, path, radius):
    curve = bpy.data.curves.new("Bent line", 'CURVE')
    curve.dimensions = '3D'
    curve.resolution_u, curve.bevel_resolution, curve.bevel_depth = 3, 1, radius
    line = curve.splines.new('BEZIER')
    line.bezier_points.add(len(path)-1)
    for pt, pos in zip(line.bezier_points,path):
        pt.co = v(pos)
        pt.handle_left_type = pt.handle_right_type = 'AUTO'
    o = bpy.data.objects.new("Manifold",curve)
    scene.collection.objects.link(o)
    return paint(o,c)


def shell(c,p,r,w,angle,thickness,axis='x'):
    # Curved plate cut from a cylindrical blank, centred around the upper surface.
    points = []
    for i in range(11):
        a = angle*(i/5-1)
        for d in [-w/2,w/2]:
            u = r*math.sin(a)
            points.append(v(p)+v((d,r*math.cos(a),u) if axis=='x' else (u,r*math.cos(a),d)))
    mesh = bpy.data.meshes.new("Pressing")
    mesh.from_pydata(points,[],[(i,i+1,i+3,i+2) for i in range(0,20,2)])
    o = bpy.data.objects.new("Mantle",mesh)
    scene.collection.objects.link(o)
    mod = o.modifiers.new("Cast wall",'SOLIDIFY')
    mod.thickness, mod.offset = thickness, 0
    return paint(o,c,min(.018,thickness*.31))


def row(o,count,dx):
    mod = o.modifiers.new("Repeating louvres",'ARRAY')
    mod.use_relative_offset, mod.use_constant_offset = False, True
    mod.constant_offset_displace = v(dx)
    mod.count = count


def start(name):
    global current
    current = name
    groups[name] = []


def rammer():
    start("RammerMantle")
    # Deep radiator surround and a pair of oil return lines below the driver's sight.
    box(iron,(0,1.04,-1.04),(1.38,1.12,.32),.14)
    box(black,(0,1.05,-1.225),(1.10,.83,.14),.065)
    row(box(edge,(-.4,1.04,-1.315),(.097,.65,.095),.025),5,(.2,0,0))
    for h in [.62,1.47]:
        box(brass,(0,h,-1.274),(1.15,.075,.116))
    for s in [-1,1]:
        pipe(copper,[(s*.64,1.51,-.95),(s*.715,1.34,-1.19),(s*.72,.69,-1.19),
                     (s*.48,.38,-1.12),(s*.32,.34,-.8)],.067)
        for h in [.82,1.29]:
            pin(brass,(s*.72,h,-1.19),.091,.099,'y')
        box(iron,(s*.62,1.94,-1.02),(.18,.46,.205),.046)
    start("RammerWinch")
    shell(team,(.25,1.057,.01),.615,1.03,1.24,.107)
    for x in [-.26,.77]:
        shell(brass,(x,1.057,.01),.63,.09,1.27,.13)
    shell(iron,(.25,1.057,.01),.68,.34,1.25,.064)
    row(box(brass,(.25,1.66,-.33),(.19,.07,.09)),3,(0,.021,.22))
    pin(iron,(.862,.687,-.12),.32,.15)
    pin(brass,(.954,.687,-.12),.231,.06)
    pin(black,(.995,.687,-.12),.141,.064,n=8)
    start("RammerProw")
    box(iron,(0,.05,-1.197),(1.89,.49,.31),.095)
    box(brass,(0,.18,-1.363),(1.58,.068,.064))
    row(box(edge,(-.66,-.068,-1.35),(.21,.287,.093),.034),5,(.33,0,0))


def taka():
    start("TakaCowl")
    for s in [-1,1]:
        # Recessed sockets and layered, flared shoulder castings.
        shell(iron,(s*.606,.835,.008),.31,.504,1.36,.07)
        shell(team,(s*.59,.835,.008),.351,.397,1.2,.055)
        shell(brass,(s*.83,.835,.008),.348,.05,1.38,.075)
        pin(black,(s*.843,.835,.008),.209,.099)
        pin(brass,(s*.901,.835,.008),.161,.054)
        pin(iron,(s*.943,.835,.008),.102,.057,n=8)
        pipe(copper,[(s*.43,.99,.23),(s*.516,.72,.372),(s*.46,.435,.29),(s*.29,.364,.16)],.043)
    start("TakaRail")
    for s in [-1,1]:
        box(iron,(s*.207,-.015,-.756),(.135,.218,1.135),.045)
        box(brass,(s*.221,.096,-.766),(.092,.048,.985),.015)
        pin(copper,(s*.283,-.019,-.748),.053,.98,'z')
        for z in [-.33,-1.14]:
            pin(brass,(s*.283,-.019,z),.076,.091,'z')
    start("TakaVisor")
    box(team,(0,.541,-.18),(.633,.092,.414),.038)
    box(brass,(0,.52,-.385),(.633,.063,.052),.017)
    for s in [-1,1]:
        box(iron,(s*.275,.371,-.18),(.068,.295,.387),.031)
        row(box(edge,(s*.308,.315,-.188),(.043,.038,.244),.011),3,(0,.072,0))


def ash():
    start("AshSaddle")
    for s in [-1,1]:
        pin(black,(s*.506,.20,-.19),.176,.155)
        pin(brass,(s*.593,.20,-.19),.121,.048,n=10)
        pin(copper,(s*.633,.20,-.19),.077,.047,n=8)
        box(team,(s*.469,.176,-.403),(.09,.165,.24))
    start("AshBasket")
    box(iron,(0,-.046,-.013),(.68,.109,.553),.039)
    for s in [-1,1]:
        box(iron,(s*.283,.031,-.027),(.061,.082,.49),.022)
        pipe(iron,[(s*.281,.132,.17),(s*.306,.336,.124),(s*.306,.336,-.23),(s*.28,.108,-.25)],.029)
    box(team,(0,.078,-.268),(.551,.196,.075))
    box(brass,(0,.177,-.277),(.588,.044,.065),.013)
    start("AshHoist")
    for s in [-1,1]:
        pin(iron,(s*.166,0,0),.145,.103)
        pin(brass,(s*.223,0,0),.094,.038,n=8)
        box(yellow,(s*.145,0,-1.83),(.05,.302,.215))
        pin(iron,(s*.178,0,-1.83),.059,.053,n=8)
        pin(black,(s*.065,0,-1.922),.115,.072)
    box(team,(0,.175,.436),(.613,.092,.432),.028)


def mortar():
    start("DrumBands")
    for z in [-.256,.316]:
        pin(iron,(0,0,z),.556,.143,'z',20)
        for d in [-.066,.066]:
            pin(brass,(0,0,z+d),.57,.042,'z',20)
    for step in range(8):
        a = math.pi*step/4
        pin(copper,(.509*math.sin(a),.509*math.cos(a),.032),.045,.544,'z',8)
    start("MortarJacket")
    for z in [-.579,-.21]:
        pin(iron,(0,0,z),.368,.137,'z',16)
        pin(brass,(0,0,z-.062),.377,.047,'z',16)
    for s in [-1,1]:
        pin(copper,(s*.323,.127,-.373),.052,.425,'z')
    shell(team,(0,0,-.38),.376,.312,.84,.052,'z')
    start("MortarCab")
    box(iron,(0,.835,0),(.65,.117,.751),.04)
    box(team,(0,.914,0),(.607,.073,.691),.031)
    for s in [-1,1]:
        pipe(brass,[(s*.289,.726,.243),(s*.289,1,.188),(s*.289,1,-.24),(s*.289,.726,-.315)],.031)
    row(box(iron,(0,.963,.147),(.363,.05,.055),.016),4,(0,0,-.107))


def finish(name, parts, graph):
    verts, faces, shades, slots = [], [], [], []
    for part in parts:
        obj = part.evaluated_get(graph)
        mesh = obj.to_mesh()
        first = len(verts)
        verts.extend(obj.matrix_world @ pt.co for pt in mesh.vertices)
        enamel = part["paint"] == team
        base = [1]*3 if enamel else linear(part["paint"])
        for face in mesh.polygons:
            ids = tuple(first+i for i in face.vertices)
            faces.append(ids)
            slots.append(int(enamel))
            wear = .14 if max(map(abs,face.normal)) < .94 and not enamel else 0
            for i in ids:
                grime = noise(verts[i]*8)
                rust = max(0, noise(verts[i]*23)-.28) if not enamel else 0
                shades.append([min(1,c*(.88+.32*grime)+wear*t+rust*r)
                               for c,t,r in zip(base,(1,.8,.55),(.38,.075,.01))]+[1])
        obj.to_mesh_clear()
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts,[],faces)
    colors = mesh.color_attributes.new(name="Color",type="FLOAT_COLOR",domain="CORNER")
    for pt, shade in zip(colors.data,shades):
        pt.color = shade
    for mat in materials:
        mesh.materials.append(mat)
    for poly, slot in zip(mesh.polygons,slots):
        poly.material_index = slot
    baked = bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(baked)
    bpy.ops.object.select_all(action='DESELECT')
    baked.select_set(True)
    bpy.context.view_layer.objects.active = baked
    bpy.ops.export_scene.gltf(filepath=str(OUT/(name+'.glb')),export_format='GLB',
                              use_selection=True,export_vertex_color='ACTIVE',export_yup=True)
    bpy.data.objects.remove(baked,do_unlink=True)


rammer()
taka()
ash()
mortar()
materials = []
for label in ("Foundry",team):
    mat = bpy.data.materials.new(label)
    mat.use_nodes = True
    socket = mat.node_tree.nodes["Principled BSDF"].inputs
    socket["Base Color"].default_value = (.04,.16,.42,1) if label==team else (1,1,1,1)
    socket["Roughness"].default_value = .56
    socket["Metallic"].default_value = .78
    materials.append(mat)
graph = bpy.context.evaluated_depsgraph_get()
for name,parts in groups.items():
    finish(name,parts,graph)
if "--" in sys.argv:
    for i,(name,parts) in enumerate(groups.items()):
        root = bpy.data.objects.new(name,None)
        scene.collection.objects.link(root)
        root.location = ((i%3)*4,-(i//3)*5,0)
        for part in parts:
            part.parent = root
    for area in bpy.context.screen.areas:
        if area.type == 'VIEW_3D':
            area.spaces.active.shading.color_type = 'OBJECT'
            area.spaces.active.region_3d.view_location = (4,-7,0)
            area.spaces.active.region_3d.view_distance = 21
    bpy.ops.wm.save_as_mainfile(filepath=sys.argv[sys.argv.index("--")+1])

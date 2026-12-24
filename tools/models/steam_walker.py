"""1티어 증기 자동기계(램머·타카)를 만드는 스크립트가 함께 쓰는 재료와 부품.

축은 오른쪽 x, 앞 y, 위 z다(Godot에서는 x, -z, y). 움직이는 부품마다 node()로 빈 노드 하나를 두고, 그 뒤에 만든
조각은 모두 그 노드에 붙는다. export()가 노드마다 메시 하나로 합쳐 GLB로 내보낸다.
"""

import bmesh
import bpy
import math
import os
import sys
from mathutils import Matrix, Vector

bpy.ops.wm.read_factory_settings(use_empty=True)
COL = bpy.context.scene.collection


def mat(n, hexc, m=0.0, r=0.7, em=0):
    c = [int(hexc[i : i + 2], 16) / 255 for i in (0, 2, 4)]
    c = [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c]
    M = bpy.data.materials.new(n)
    M.use_nodes = True
    b = M.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*c, 1)
    b.inputs["Metallic"].default_value = m
    b.inputs["Roughness"].default_value = r
    if em:
        b.inputs["Emission Color"].default_value = (*c, 1)
        b.inputs["Emission Strength"].default_value = em
    return M


# team_enamel만 진영색을 받는다(visuals/TeamMaterials.cs).
IRON = mat("iron", "3f4246", 0.72, 0.58)
DARK = mat("dark", "27282b", 0.7, 0.62)
BRASS = mat("brass", "b08a3a", 0.8, 0.5)
COPPER = mat("copper", "a8683f", 0.78, 0.5)
STEEL = mat("steel", "9a9f9f", 0.7, 0.5)
TEAM = mat("team_enamel", "2c66d2", 0.25, 0.52)
EMBER = mat("ember", "ff4a0c", 0, 0.6, 0.75)
COAL = mat("coal", "17171a", 0, 0.9)
SUIT = mat("suit", "4d4a38", 0, 0.9)
SKIN = mat("skin", "c08a68", 0, 0.9)
RUST = mat("rust", "743f2a", 0.35, 0.75)
IRON2 = mat("iron2", "4c4b49", 0.7, 0.62)
CANVAS = mat("canvas", "b9a784", 0, 0.9)
SOOT = mat("soot", "1f1f21", 0.2, 0.85)
LEATHER = mat("leather", "5a3423", 0, 0.8)
GAUGE = mat("gauge", "e6dcc0", 0, 0.6)
PARENT = [None]


def group(name, loc=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    COL.objects.link(e)
    e.location = loc
    return e


def add(me, m, M, bevel=0, smooth=False):
    o = bpy.data.objects.new(me.name, me)
    COL.objects.link(o)
    o.data.materials.append(m)
    o.matrix_world = M
    if bevel:
        b = o.modifiers.new("b", "BEVEL")
        b.width = bevel
        b.segments = 2
        b.limit_method = "ANGLE"
    if smooth:
        for p in me.polygons:
            p.use_smooth = len(p.vertices) == 4
    if PARENT[0]:
        o.parent = PARENT[0]
        o.matrix_parent_inverse = Matrix.Translation(PARENT[0].location).inverted()
    return o


def me(fn, name):
    bm = bmesh.new()
    fn(bm)
    m = bpy.data.meshes.new(name)
    bm.to_mesh(m)
    bm.free()
    return m


def axis(d):
    return Vector(d).normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()


def cyl(a, b, r, m, r2=None, n=20, bevel=0.02, name="cyl"):
    a, b = (Vector(a), Vector(b))
    L = (b - a).length
    k = me(
        lambda bm: bmesh.ops.create_cone(bm, cap_ends=True, segments=n, radius1=r, radius2=r if r2 is None else r2, depth=L), name
    )
    return add(k, m, Matrix.Translation((a + b) / 2) @ axis(b - a), bevel, n > 10)


def box(c, s, m, rot=None, bevel=0.03, name="box"):
    k = me(lambda bm: bmesh.ops.create_cube(bm, size=1), name)
    for v in k.vertices:
        v.co = Vector((v.co.x * s[0], v.co.y * s[1], v.co.z * s[2]))
    return add(k, m, Matrix.Translation(c) @ (rot or Matrix()), bevel)


def beam(a, b, w, h, m, bevel=0.03):
    a, b = (Vector(a), Vector(b))
    d = b - a
    q = d.normalized().to_track_quat("Y", "Z").to_matrix().to_4x4()
    return box((a + b) / 2, (w, d.length, h), m, q, bevel, "beam")


def lathe(c, prof, m, n=28, d=(0, 0, 1), name="lathe", a0=0, a1=2 * math.pi, smooth=True):
    full = abs(a1 - a0 - 2 * math.pi) < 1e-06

    def f(bm):
        cnt = n if full else n + 1
        rings = [
            [bm.verts.new((r * math.cos(a0 + (a1 - a0) * i / n), r * math.sin(a0 + (a1 - a0) * i / n), z)) for i in range(cnt)]
            for r, z in prof
        ]
        for A, B in zip(rings, rings[1:]):
            for i in range(n):
                j = (i + 1) % cnt
                bm.faces.new((A[i], A[j], B[j], B[i]))
        if not full:
            bm.faces.new([r[0] for r in rings])
            bm.faces.new([r[-1] for r in reversed(rings)])
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-05)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    o = add(me(f, name), m, Matrix.Translation(c) @ axis(d), 0, smooth)
    e = o.modifiers.new("e", "EDGE_SPLIT")
    e.split_angle = 0.6
    return o


def ring(c, r0, r1, h, m, d=(0, 0, 1), n=28, **k):
    return lathe(c, [(r0, -h / 2), (r1, -h / 2), (r1, h / 2), (r0, h / 2), (r0, -h / 2)], m, n, d, **k)


def gear(c, r, h, teeth, m, d=(0, 0, 1), inner=0.72, tooth=0.16, name="gear"):
    A = axis(d)
    T = Matrix.Translation(c) @ A
    ring(c, r * inner, r * 0.9, h, m, d, n=teeth * 2, name=name)
    for i in range(teeth):
        a = 2 * math.pi * i / teeth
        k = me(lambda bm: bmesh.ops.create_cube(bm, size=1), name + "T")
        w = 2 * math.pi * r / teeth * 0.5
        for v in k.vertices:
            t = 0.75 if v.co.x > 0 else 1
            v.co = Vector((v.co.x * r * tooth * 1.4, v.co.y * w * t, v.co.z * h * 0.92))
        add(k, m, T @ Matrix.Rotation(a, 4, "Z") @ Matrix.Translation((r * 0.93, 0, 0)), 0.012)


Z = Vector((0, 0, 1))


def coal(p, r=0.25):
    lathe(p, [(0, 0.18), (r * 0.6, 0.1), (r, 0), (0, 0)], COAL, 8, smooth=False)


def stack(a, b, r, rim=True):
    a, b = (Vector(a), Vector(b))
    cyl(a, b, r, SOOT, r * 0.9)
    if rim:
        lathe(
            b, [(r * 0.65, -0.1), (r * 1.4, -0.02), (r * 1.4, 0.15), (r * 0.9, 0.15), (r * 0.6, -0.05)], BRASS, 16, smooth=False
        )


def rot(z=0, x=0, y=0):
    return Matrix.Rotation(z, 4, "Z") @ Matrix.Rotation(x, 4, "X") @ Matrix.Rotation(y, 4, "Y")


def cab(p, yaw=0, s=1.0, side=TEAM, w=0.74, l=0.92, stay=()):
    """Open crew station: tub, seat, levers, gauges and a hoop behind the head. p is the floor centre; the top stays open for the camera."""
    M = Matrix.Translation(p) @ rot(yaw)
    q = lambda *v: M @ (Vector(v) * s)
    R = rot(yaw)
    W, L = (w * s, l * s)

    def B(c, d, m, r=None, b=0.015):
        box(q(*c), tuple((x * s for x in d)), m, R @ (r or Matrix()), b)

    B((0, 0, 0), (w, l, 0.09), DARK)
    for i in (-1, 1):
        B((i * (w / 2 - 0.03), 0.0, 0.17), (0.07, l, 0.3), side)
        B((i * (w / 2 - 0.03), 0.0, 0.34), (0.1, l + 0.04, 0.06), BRASS)
    B((0, l / 2 - 0.03, 0.2), (w, 0.07, 0.36), side)
    B((0, -l / 2 + 0.03, 0.2), (w, 0.07, 0.36), RUST)
    B((0, -0.17, 0.15), (0.44, 0.4, 0.16), LEATHER, None, 0.03)
    B((0, -0.38, 0.45), (0.44, 0.1, 0.56), LEATHER, rot(0, 0.14), 0.03)
    B((0, l / 2 - 0.06, 0.45), (w * 0.86, 0.09, 0.26), DARK, rot(0, 0.7))
    for i in (-1, 1):
        c = q(i * 0.17, l / 2 - 0.1, 0.5)
        a = R @ Vector((0, -0.64, 0.77))
        lathe(
            c,
            [(0, 0), (0.1 * s, 0), (0.1 * s, 0.05 * s), (0.075 * s, 0.05 * s), (0.075 * s, 0.03 * s), (0, 0.03 * s)],
            BRASS,
            12,
            a,
            smooth=False,
        )
        lathe(c + a * 0.035 * s, [(0, 0), (0.07 * s, 0), (0, 0.01)], GAUGE, 10, a)
    h = [
        (-0.33, -0.4, 0.3),
        (-0.33, -0.44, 0.95),
        (-0.2, -0.45, 1.08),
        (0.2, -0.45, 1.08),
        (0.33, -0.44, 0.95),
        (0.33, -0.4, 0.3),
    ]
    for a, b in zip(h, h[1:]):
        cyl(q(*a), q(*b), 0.045 * s, BRASS, n=8, bevel=0)
    B((0, -0.17, 0.42), (0.3, 0.22, 0.4), SUIT, None, 0.04)
    for i in (-1, 1):
        beam(q(i * 0.1, -0.1, 0.27), q(i * 0.12, 0.16, 0.27), 0.13 * s, 0.13 * s, SUIT, 0)
        beam(q(i * 0.12, 0.16, 0.27), q(i * 0.12, 0.24, 0.06), 0.12 * s, 0.12 * s, LEATHER, 0)
        beam(q(i * 0.18, -0.15, 0.54), q(i * 0.23, 0.1, 0.42), 0.1 * s, 0.1 * s, SUIT, 0)
        beam(q(i * 0.23, 0.1, 0.42), q(i * 0.2, 0.2, 0.5), 0.09 * s, 0.09 * s, SKIN, 0)
        cyl(q(i * 0.2, 0.26, 0.05), q(i * 0.2, 0.2, 0.52), 0.03 * s, STEEL, n=6, bevel=0)
        lathe(q(i * 0.2, 0.2, 0.54), [(0, -0.06 * s), (0.06 * s, 0), (0, 0.06 * s)], RUST, 8)
    lathe(q(0, -0.15, 0.73), [(0, -0.14 * s), (0.11 * s, -0.08 * s), (0.13 * s, 0), (0.1 * s, 0.1 * s), (0, 0.13 * s)], SKIN, 12)
    B((0, -0.03, 0.74), (0.2, 0.05, 0.08), DARK, None, 0)
    lathe(q(0, -0.16, 0.79), [(0.2 * s, 0), (0.15 * s, 0.05 * s), (0.12 * s, 0.13 * s), (0, 0.16 * s)], CANVAS, 12)
    for a, b in stay:
        beam(a, b, 0.1, 0.14, IRON2, 0.01)


def spoked(c, r, h, teeth, m, d, spokes=5, hub=DARK, inner=0.74, tooth=0.17, phase=0):
    """Gear wheel with real spokes and a hub, readable from above."""
    gear(c, r, h, teeth, m, d, inner=inner, tooth=tooth)
    A = axis(d).to_3x3()
    c = Vector(c)
    for i in range(spokes):
        a = phase + 2 * math.pi * i / spokes
        e = A @ Vector((math.cos(a), math.sin(a), 0))
        beam(c, c + e * r * (inner + 0.05), r * 0.17, h * 0.7, m, 0)
    n = Vector(d).normalized()
    cyl(c - n * h * 0.7, c + n * h * 0.9, r * 0.26, hub, n=10, bevel=0)
    cyl(c + n * h * 0.8, c + n * h * 1.2, r * 0.1, STEEL, n=6, bevel=0)


def tube(pts, r, m, n=8, smooth=True):
    """Bent pipe swept through the given points."""
    P = [Vector(p) for p in pts]
    N = len(P)
    T = [(P[min(i + 1, N - 1)] - P[max(i - 1, 0)]).normalized() for i in range(N)]
    u = T[0].orthogonal().normalized()
    V = []
    for i in range(N):
        u = (u - T[i] * u.dot(T[i])).normalized()
        w = T[i].cross(u)
        V += [P[i] + (u * math.cos(2 * math.pi * k / n) + w * math.sin(2 * math.pi * k / n)) * r for k in range(n)]
    F = [
        (i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(N - 1) for k in range(n)
    ]
    F += [tuple(range(n))[::-1], tuple((N - 1) * n + k for k in range(n))]
    k = bpy.data.meshes.new("tube")
    k.from_pydata(V, [], F)
    k.update()
    return add(k, m, Matrix(), 0, smooth)


def curve(ctrl, seg=6):
    """Catmull-Rom through control points."""
    c = [Vector(p) for p in ctrl]
    c = [c[0] * 2 - c[1]] + c + [c[-1] * 2 - c[-2]]
    out = []
    for i in range(1, len(c) - 2):
        a, b, d, e = c[i - 1 : i + 3]
        for k in range(seg):
            t = k / seg
            out.append(((b * 2) + (d - a) * t + (a * 2 - b * 5 + d * 4 - e) * t * t + (b * 3 - a - d * 3 + e) * t**3) * 0.5)
    return out + [c[-2]]


def coil(c, r0, r1, z0, z1, turns, r, m, a0=0, step=18):
    N = int(turns * step)
    points = []
    for i in range(N + 1):
        a = a0 + 2 * math.pi * i / step
        R = r0 + (r1 - r0) * i / N
        points.append(Vector(c) + Vector((R * math.cos(a), R * math.sin(a), z0 + (z1 - z0) * i / N)))
    return tube(points, r, m, 7)


def flange(p, d, r, m=DARK):
    n = Vector(d).normalized() * 0.045
    cyl(Vector(p) - n, Vector(p) + n, r, m, n=8, bevel=0)


def dial(c, r, d, m=BRASS):
    c = Vector(c)
    n = Vector(d).normalized()
    cyl(c - n * 0.06, c, r, m, n=14, bevel=0)
    cyl(c, c + n * 0.015, r * 0.76, GAUGE, n=12, bevel=0)
    beam(c + n * 0.03, c + n * 0.03 + axis(d).to_3x3() @ Vector((0.6 * r, 0.35 * r, 0)), r * 0.16, 0.02, RUST, 0)


def valve(c, r, d, m):
    c = Vector(c)
    n = Vector(d).normalized()
    cyl(c - n * 0.16, c, 0.035, STEEL, n=6, bevel=0)
    ring(c, r * 0.72, r, 0.05, m, d, n=12)
    A = axis(d).to_3x3()
    for a in (0, math.pi / 2):
        e = A @ Vector((math.cos(a), math.sin(a), 0))
        beam(c - e * r * 0.8, c + e * r * 0.8, 0.04, 0.04, m, 0)


def node(n, p):
    PARENT[0] = group(n, Vector(p))


def export(name, instanced=()):
    """Joins every node's pieces into one mesh and writes units/models/<name>, or the path after `--`.

    instanced lists origin-built nodes whose bare mesh the game draws many times, so their mesh object keeps no transform."""
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(root, "units/models", name)
    PARENT[0] = None
    bpy.context.view_layer.update()
    for g in [o for o in bpy.data.objects if o.type == "EMPTY"]:
        ch = [o for o in g.children if o.type == "MESH"]
        if not ch:
            continue
        bpy.ops.object.select_all(action="DESELECT")
        for o in ch:
            o.select_set(True)
        bpy.context.view_layer.objects.active = ch[0]
        bpy.ops.object.convert(target="MESH")
        bpy.ops.object.join()
        joined = bpy.context.view_layer.objects.active
        joined.name = g.name + "Mesh"
        if g.name in instanced:
            joined.data.transform(joined.matrix_world)
            joined.matrix_world = Matrix()
    bpy.ops.export_scene.gltf(filepath=out, export_apply=True, export_yup=True)

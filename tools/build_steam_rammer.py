"""램머(units/models/SteamRammer.glb)를 Blender에서 만든다.

    blender -b -t 2 --python-exit-code 1 --python tools/build_steam_rammer.py [-- 출력.glb]

축은 오른쪽 x, 앞 y, 위 z다(Godot에서는 x, -z, y). 움직이는 부품마다 빈 노드 하나와 합친 메시 하나를 두고,
자세는 units/RammerRig.cs가 맞춘다. 노드 이름과 원점을 바꾸면 그 파일도 함께 고친다.
"""

import bmesh
import bpy
import math
import os
import sys
from mathutils import Matrix, Vector

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(ROOT, "units/models/SteamRammer.glb")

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


# 몸통 높이, 다리 굵기, 발에서 말뚝까지 거리.
H = 1.3
t = 1.95
PILE = 0.6


def node(n, p):
    PARENT[0] = group(n, Vector(p))


# ---- 다리 넷: 허벅지·무릎·톱니·정강이·발·말뚝
for sx_, sy_, nm in ((-1, 1, "LF"), (1, 1, "RF"), (-1, -1, "LB"), (1, -1, "RB")):
    u = Vector((sx_ * 0.74, sy_ * 0.67, 0)).normalized()
    side = u.cross(Z)
    hip = u * 0.85 + Z * H
    knee = u * 1.6 + Z * 1.85
    foot = u * 2.0 + Z * 0.2
    node("Thigh" + nm, hip)
    for k in (-1, 1):
        beam(hip + side * k * 0.15 * t, knee + side * k * 0.15 * t, 0.1 * t, 0.32 * t, IRON2, 0.02)
    beam(hip.lerp(knee, 0.1), hip.lerp(knee, 0.9), 0.2 * t, 0.2 * t, DARK, 0.01)
    e = (knee - hip).normalized()
    c = hip.lerp(knee, 0.5)
    beam(c - e * 0.12, c + e * 0.12, 0.66, 0.74, DARK, 0.02)
    cyl(hip + u * 0.15 - Z * 0.25 * t, hip.lerp(knee, 0.5) - Z * 0.32 * t, 0.12 * t, DARK, n=10, bevel=0)
    node("Knee" + nm, knee)
    cyl(knee - side * 0.27 * t, knee + side * 0.27 * t, 0.27 * t, DARK, n=14)
    cyl(knee - side * 0.31 * t, knee + side * 0.31 * t, 0.12 * t, BRASS, n=8)
    s = side if side.dot(Vector((0, 1, 0))) * u.y > 0 else -side
    node("Cog" + nm, knee)
    spoked(knee + s * 0.62, 0.5, 0.12, 10, BRASS, s, 3, inner=0.6, tooth=0.2)
    node("Shin" + nm, knee)
    beam(knee, foot + Z * 0.1, 0.34 * t, 0.36 * t, IRON, 0.04)
    d = (foot - knee).normalized()
    q = (foot - knee).to_track_quat("Y", "Z").to_matrix().to_4x4()
    m = knee.lerp(foot, 0.45)
    box(m + u * 0.15 * t + Z * 0.05, (0.36 * t, 0.4, 0.08), RUST if sx_ * sy_ > 0 else IRON2, q, 0.02)
    m = knee.lerp(foot, 0.5) + u * 0.36 + Z * 0.1
    box(m, (0.62, 0.62, 0.12), IRON2, q, 0.03)
    for i in (-1, 1):
        for j in (-1, 1):
            cyl(
                m + side * 0.23 * i + d * 0.22 * j,
                m + side * 0.23 * i + d * 0.22 * j + u * 0.1 + Z * 0.06,
                0.05,
                BRASS,
                n=6,
                bevel=0,
            )
    for i in (-1, 1):
        cyl(
            knee - u * 0.3 + side * 0.24 * i - Z * 0.1,
            knee.lerp(foot, 0.72) - u * 0.34 + side * 0.24 * i,
            0.09,
            STEEL,
            n=8,
            bevel=0,
        )
    node("Foot" + nm, foot)
    cyl(foot - Z * 0.06, foot + Z * 0.42, 0.56, IRON2, 0.4, n=10, bevel=0.03)
    ring(foot + Z * 0.4, 0.3, 0.47, 0.12, DARK, n=10)
    for a in (-0.75, 0, 0.75):
        w = Matrix.Rotation(a, 3, "Z") @ u
        beam(foot - Z * 0.07, foot + w * 0.66 - Z * 0.12, 0.2 * t, 0.17, DARK, 0.02)
    beam(foot - Z * 0.07, foot - u * 0.28 * t - Z * 0.12, 0.2 * t, 0.17, DARK, 0.02)
    p = foot + u * PILE
    ring(p + Z * 0.2, 0.2, 0.32, 0.34, DARK, n=10)
    beam(foot + Z * 0.2, p + Z * 0.2, 0.36, 0.24, DARK, 0.01)
    node("Pile" + nm, p)
    g = Vector((p.x, p.y, 0))
    cyl(g - Z * 0.5, g + Z * 0.95, 0.19, STEEL, n=8)
    cyl(g - Z * 0.8, g - Z * 0.5, 0.02, STEEL, 0.19, n=8, bevel=0)
    box(g + Z * 1.0, (0.62, 0.62, 0.18), BRASS, Matrix.Rotation(math.atan2(u.y, u.x), 4, "Z"), 0.03)

# ---- 몸통: 앞뒤로 누운 보일러와 화실, 굴뚝, 윈치 어깨(오른쪽), 석탄통과 탑승석(왼쪽)
node("Body", (0, 0, H))
box((0, 0, H - 0.02), (1.5, 1.7, 0.36), DARK, bevel=0.1)
cyl((0, 0, H - 0.5), (0, 0, H - 0.15), 0.3, COPPER, n=14)
z = H + 0.18
gear((0, 0, z + 0.1), 1.32, 0.2, 16, BRASS, inner=0.74, tooth=0.14)
box((0, -0.05, z + 0.35), (1.3, 1.7, 0.4), IRON, bevel=0.08)
bz = z + 1.05
R = 0.82
lathe(
    (0, -1.15, bz),
    [(0, -0.12), (0.45, -0.1), (0.72, 0), (R, 0.12), (R, 2.0), (R * 0.96, 2.08), (0, 2.08)],
    IRON,
    24,
    (0, 1, 0),
    smooth=False,
)
for y in (-1.0, -0.12, 0.78):
    ring((0, y, bz), R * 0.9, R + 0.07, 0.12, IRON2, (0, 1, 0), n=24)
lathe((0, -0.9, bz), [(R + 0.0, 0), (R + 0.06, 0.02), (R + 0.06, 0.66), (R, 0.68), (R, 0)], TEAM, 24, (0, 1, 0), smooth=False)
Rt = Matrix.Rotation(math.radians(28), 4, "X")
f = Vector((0, 0.98, bz))
ring(f, 0.42, 0.74, 0.16, DARK, (0, 0.88, 0.47), n=20)
lathe(f, [(0, 0), (0.46, 0), (0.46, 0.05), (0, 0.05)], EMBER, 18, (0, 0.88, 0.47))
lathe(f - Vector((0, 0.12, 0.06)), [(0, 0), (0.72, 0), (0.72, 0.12), (0, 0.12)], IRON, 20, (0, 0.88, 0.47))
for i in (-1.5, -0.5, 0.5, 1.5):
    box(f + Vector((i * 0.21, 0.09, 0.05)), (0.09, 0.07, 0.86), IRON2, Rt, 0.01)
box((0, 0.33, bz + R - 0.02), (0.62, 0.66, 0.16), BRASS, bevel=0.03)
box((0, 0.33, bz + R + 0.055), (0.46, 0.5, 0.04), EMBER, bevel=0)
for i in (-1, 0, 1):
    box((0, 0.33 + i * 0.17, bz + R + 0.09), (0.56, 0.07, 0.07), DARK, bevel=0.01)
stack((-0.42, -0.95, bz + 0.5), (-0.52, -1.1, bz + 1.65), 0.25)
stack((0.08, -1.0, bz + 0.6), (0.08, -1.05, bz + 1.25), 0.13)
sx = 1.28
sz = z + 1.0
cyl((0.7, 0.1, sz), (sx + 0.42, 0.1, sz), 0.5, DARK, n=18)
ring((sx - 0.28, 0.1, sz), 0.4, 0.62, 0.1, BRASS, (1, 0, 0), n=20)
box((sx + 0.05, -0.42, sz + 0.3), (0.86, 0.5, 0.5), TEAM, Matrix.Rotation(-0.5, 4, "X"), 0.06)
box((-1.2, -0.25, z + 0.72), (0.72, 1.15, 0.66), RUST, Matrix.Rotation(0.1, 4, "Y"), 0.05)
box((-1.2, -0.25, z + 1.03), (0.8, 1.22, 0.08), IRON2, Matrix.Rotation(0.1, 4, "Y"), 0.02)
coal((-1.22, -0.45, z + 1.05), 0.34)
cab(
    (-1.3, 0.68, z + 0.82),
    0,
    1.12,
    stay=[((-0.6, 0.45, z + 0.6), (-1.3, 0.5, z + 0.76)), ((-0.6, 0.85, z + 0.5), (-1.3, 0.9, z + 0.76))],
)
cyl((-0.6, 0.55, z + 0.75), (-1.15, 0.6, z + 0.75), 0.24, BRASS, n=14)
beam((-1.12, 0.6, z + 0.75), (-1.2, 1.25, z + 0.45), 0.3, 0.32, DARK, 0.04)
for d in (-0.13, 0.13):
    beam((-1.2 + d, 1.2, z + 0.45), (-1.2 + d * 1.5, 1.62, z + 0.2), 0.12, 0.2, STEEL, 0.02)


def at(a, y, h):
    return Vector((math.sin(a) * (R + h), y, bz + math.cos(a) * (R + h)))


def nr(a):
    return (math.sin(a), 0, math.cos(a))


# ---- 도는 부품: 보일러 톱니열, 화실 톱니 테, 윈치
A1 = math.radians(-34)
c1 = at(A1, 0.1, 0.17)
c2 = at(A1, 0.8, 0.17)
n1 = Vector(nr(A1))
cyl(at(A1, 0.1, -0.1), at(A1, 0.1, 0.16), 0.14, DARK, n=10)
cyl(at(A1, 0.8, -0.1), at(A1, 0.8, 0.16), 0.1, DARK, n=10)
for y in (-0.86, -0.2):
    ring((0, y, bz), R + 0.05, R + 0.2, 0.05, IRON2, (0, 1, 0), n=24)
for i in (-1, 1):
    beam((sx + 0.26 * i, 0.1, sz - 0.1), (sx + 0.26 * i, 0.1, z + 0.45), 0.1, 0.5, IRON, 0.02)
node("GearA", c1)
spoked(c1, 0.5, 0.13, 13, BRASS, n1, 5)
node("GearB", c2)
spoked(c2, 0.24, 0.13, 7, STEEL, n1, 4)
n_ = Vector((0, 0.88, 0.47))
f = Vector((0, 0.98, bz))
node("FireRing", f + n_ * 0.03)
gear(f + n_ * 0.03, 0.84, 0.13, 18, BRASS, n_, inner=0.84, tooth=0.12)
W = Vector((sx, 0.1, sz))
node("Winch", W)
cyl(W - Vector((0.24, 0, 0)), W + Vector((0.28, 0, 0)), 0.5, IRON2, n=16)
spoked(W + Vector((0.4, 0, 0)), 0.74, 0.15, 12, BRASS, (1, 0, 0), 5, inner=0.66, tooth=0.18)
for i in (-1, 1):
    ring(W + Vector((0.27 * i, 0, 0)), 0.45, 0.68, 0.06, DARK, (1, 0, 0), n=18)
for i in range(6):
    a = i * math.pi / 3
    cyl(
        W + Vector((-0.34, 0.56 * math.cos(a), 0.56 * math.sin(a))),
        W + Vector((0.32, 0.56 * math.cos(a), 0.56 * math.sin(a))),
        0.05,
        STEEL,
        n=6,
        bevel=0,
    )
# ---- 붐과 쇠공: 원점에서 +y로 만들고 자리는 RammerRig가 정한다
O = Vector((0, 0, 0))
node("UpperOut", O)
beam(O, (0, 0.86, 0), 0.46, 0.5, IRON, 0.04)
beam((0, 0.8, 0), (0, 0.9, 0), 0.54, 0.58, DARK, 0.02)
cyl((-0.3, 0, 0), (0.3, 0, 0), 0.34, DARK, n=14)
node("UpperIn", O)
beam((0, -1.0, 0), (0, 0, 0), 0.36, 0.38, IRON2, 0.03)
node("Elbow", O)
cyl((-0.36, 0, 0), (0.36, 0, 0), 0.32, BRASS, n=14)
cyl((-0.42, 0, 0), (0.42, 0, 0), 0.13, DARK, n=8)
node("ForeOut", O)
beam(O, (0, 0.93, 0), 0.44, 0.46, DARK, 0.04)
beam((0, 0.86, 0), (0, 0.95, 0), 0.52, 0.54, BRASS, 0.02)
node("ForeMid", O)
beam((0, -1.0, 0), O, 0.33, 0.35, IRON, 0.03)
beam((0, -0.05, 0), (0, 0.02, 0), 0.4, 0.42, BRASS, 0.02)
node("ForeTip", O)
beam((0, -1.0, 0), O, 0.22, 0.24, STEEL, 0.02)
node("Pulley", O)
cyl((-0.3, 0, 0), (0.3, 0, 0), 0.2, DARK, n=10)
[ring((0.2 * i, 0, 0), 0.1, 0.36, 0.1, BRASS, (1, 0, 0), n=16) for i in (-1, 1)]
[beam((0.0, 0, 0), (0, 0.3 * math.cos(a), 0.3 * math.sin(a)), 0.5, 0.07, BRASS, 0) for a in (0, 2.09, 4.19)]
node("RamOut", O)
cyl(O, (0, 0.75, 0), 0.13, DARK, n=10)
node("RamIn", O)
cyl((0, -1.3, 0), O, 0.08, STEEL, n=8, bevel=0)
node("Ball", O)
lathe(O, [(0.6 * math.sin(math.pi * i / 8), -0.6 * math.cos(math.pi * i / 8)) for i in range(9)], DARK, 16, smooth=False)
ring(O, 0.54, 0.67, 0.17, RUST, n=16)
ring(O, 0.54, 0.655, 0.14, IRON2, (1, 0, 0), n=16)
for i in range(6):
    a = math.pi * i / 3 + 0.4
    e = Vector((math.cos(a), math.sin(a), 0))
    cyl(e * 0.6, e * 0.79, 0.11, STEEL, 0.05, n=6, bevel=0)
cyl(Z * 0.5, Z * 0.68, 0.17, BRASS, n=10)
# ---- 움직이는 부품마다 한 메시로 합친다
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
    bpy.context.view_layer.objects.active.name = g.name + "Mesh"
bpy.ops.export_scene.gltf(filepath=OUT, export_apply=True, export_yup=True)

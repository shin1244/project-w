"""ASH(units/models/SteamAsh.glb)를 Blender에서 만든다.

    blender -b -t 2 --python-exit-code 1 --python tools/models/build_steam_ash.py [-- 출력.glb]

축은 오른쪽 x, 앞 y, 위 z다(Godot에서는 x, -z, y). 재료와 부품 함수는 steam_walker.py에 있고, 자세는
units/AshRig.cs가 맞춘다. 노드 이름과 원점을 바꾸면 그 파일도 함께 고친다.
"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from steam_walker import *  # noqa: E402,F403

IVORY = mat("ivory", "ddd2b8", 0.05, 0.7)
MINT = mat("mint", "2fb79a", 0, 0.35, 0.5)
# 수리용 전선. 구리관 위에서 갈라져 보이게 어두운 민트색 피복을 입힌다.
WIRE = mat("wire", "2f8f78", 0.05, 0.6)

# 몸통 높이와 다리 굵기.
H = 1.25
t = 1.25
O = Vector((0, 0, 0))


def wrap(a, b, R, turns, r=0.05, m=WIRE, phase=0.0, step=14):
    """Cable wound tightly round the pipe from a to b."""
    a, b = Vector(a), Vector(b)
    A = axis(b - a).to_3x3()
    N = int(turns * step)
    pts = []
    for i in range(N + 1):
        w = phase + 2 * math.pi * i / step
        pts.append(a.lerp(b, i / N) + A @ Vector((R * math.cos(w), R * math.sin(w), 0)))
    return tube(pts, r, m, 6)


def lash(c, R, tilts, r=0.05, m=WIRE):
    """Crossed bands of cable tied over a joint."""
    for d in tilts:
        A = axis(d).to_3x3()
        pts = [Vector(c) + A @ Vector((R * math.cos(k * math.pi / 9), R * math.sin(k * math.pi / 9), 0)) for k in range(19)]
        tube(pts, r, m, 6)


def truss(L, w0, w1, h0, h1, bays, chord, m, brace=DARK, th=0.06):
    """Square lattice boom from the origin along +y."""
    at = lambda k, sx, sz: Vector((sx * (w0 + (w1 - w0) * k), L * k, sz * (h0 + (h1 - h0) * k)))
    for sx in (-1, 1):
        for sz in (-1, 1):
            beam(at(0, sx, sz), at(1, sx, sz), chord, chord, m, 0.01)
    for i in range(bays):
        a, b, s = i / bays, (i + 1) / bays, 1 if i % 2 else -1
        for sz in (-1, 1):
            beam(at(a, s, sz), at(b, -s, sz), th, th, brace, 0)
        for sx in (-1, 1):
            beam(at(a, sx, s), at(b, sx, -s), th, th, brace, 0)


# ---- 다리 넷: 허벅지·무릎·정강이 통·늘어나는 막대·발·미끄러져 내려오는 받침판
for sx_, sy_, nm in ((-1, 1, "LF"), (1, 1, "RF"), (-1, -1, "LB"), (1, -1, "RB")):
    u = Vector((sx_ * 0.76, sy_ * 0.65, 0)).normalized()
    side = u.cross(Z)
    hip = u * 0.6 + Z * H
    knee = u * 1.3 + Z * 1.84
    foot = u * 1.72 + Z * 0.2
    d = (foot - knee).normalized()
    q = (foot - knee).to_track_quat("Y", "Z").to_matrix().to_4x4()

    node("Thigh" + nm, hip)
    for k in (-1, 1):
        beam(hip + side * k * 0.15 * t, knee + side * k * 0.15 * t, 0.1 * t, 0.32 * t, IRON2, 0.02)
    beam(hip.lerp(knee, 0.1), hip.lerp(knee, 0.9), 0.2 * t, 0.2 * t, DARK, 0.01)
    cyl(hip + u * 0.12 - Z * 0.28, hip.lerp(knee, 0.55) - Z * 0.34, 0.12, DARK, n=10, bevel=0)

    node("Knee" + nm, knee)
    cyl(knee - side * 0.29 * t, knee + side * 0.29 * t, 0.28 * t, IVORY, n=16)
    cyl(knee - side * 0.34 * t, knee + side * 0.34 * t, 0.13 * t, BRASS, n=8)

    node("Shin" + nm, knee)
    e = knee + d * 0.98
    beam(knee, e, 0.36 * t, 0.38 * t, IVORY, 0.05)
    beam(e - d * 0.12, e + d * 0.03, 0.44 * t, 0.46 * t, DARK, 0.02)
    m = knee.lerp(e, 0.58) + u * 0.27
    box(m, (0.42, 0.42, 0.08), RUST if sx_ * sy_ > 0 else IRON2, q, 0.02)
    for i in (-1, 1):
        rivet = m + side * 0.14 * i
        cyl(rivet, rivet + u * 0.08, 0.045, BRASS, n=6, bevel=0)

    node("Rod" + nm, foot)
    beam(foot - d * 1.06, foot - d * 0.05, 0.23 * t, 0.25 * t, STEEL, 0.02)

    node("Foot" + nm, foot)
    cyl(foot - Z * 0.06, foot + Z * 0.3, 0.34, IRON2, 0.24, n=10, bevel=0.03)
    for a in (-0.8, 0, 0.8):
        beam(foot - Z * 0.07, foot + Matrix.Rotation(a, 3, "Z") @ u * 0.46 - Z * 0.12, 0.25, 0.17, DARK, 0.02)
    beam(foot - Z * 0.07, foot - u * 0.34 - Z * 0.12, 0.25, 0.17, DARK, 0.02)

    node("Pad" + nm, foot)
    p = Vector((foot.x, foot.y, 0))
    lathe(p, [(0.3, 0.0), (0.64, 0.0), (0.64, 0.09), (0.5, 0.17), (0.34, 0.22), (0.3, 0.0)], IVORY, 16, smooth=False)
    ring(p + Z * 0.2, 0.3, 0.42, 0.1, BRASS, n=14)
    for i in range(6):
        a = i * math.pi / 3 + 0.3
        s = p + Vector((math.cos(a), math.sin(a), 0)) * 0.55
        cyl(s - Z * 0.02, s + Z * 0.17, 0.055, STEEL, n=6, bevel=0)

# ---- 하체: 다리가 붙는 쟁반과 상체가 도는 큰 톱니
node("Hull", (0, 0, H))
lathe((0, 0, H), [(0, -0.28), (0.4, -0.28), (0.68, -0.08), (0.7, 0.1), (0, 0.1)], DARK, 20)
cyl((0, 0, H - 0.48), (0, 0, H - 0.2), 0.24, BRASS, n=14)
z = H + 0.1
gear((0, 0, z + 0.08), 0.95, 0.17, 16, BRASS, inner=0.7, tooth=0.14)

# ---- 상체: 상아색 보일러, 약품통, 탑승석(왼쪽), 수리 팔 받침(오른쪽), 크레인 기둥 틀(뒤)
node("Body", (0, 0, H))
barrel = [(0, 0), (0.64, 0), (0.68, 0.06), (0.68, 0.86), (0.58, 1.0), (0.42, 1.05), (0, 1.05)]
lathe((0, 0, z + 0.16), barrel, IVORY, 22, smooth=False)
for h in (0.26, 0.94):
    ring((0, 0, z + h), 0.58, 0.745, 0.1, BRASS, n=22)
shell = [(0.68, 0.24), (0.8, 0.26), (0.8, 0.66), (0.68, 0.7), (0.68, 0.24)]
lathe((0, 0, z + 0.14), shell, TEAM, 18, a0=math.radians(105), a1=math.radians(395), smooth=False)
patch = [(0.68, 0.6), (0.78, 0.6), (0.78, 0.78), (0.68, 0.78), (0.68, 0.6)]
lathe((0, 0, z + 0.14), patch, RUST, 5, a0=math.radians(200), a1=math.radians(235), smooth=False)
box((-0.05, 0.74, z + 0.5), (0.56, 0.14, 0.48), DARK)
box((-0.05, 0.82, z + 0.48), (0.4, 0.04, 0.28), EMBER, bevel=0)
for i in (-1, 0, 1):
    box((-0.05 + i * 0.13, 0.85, z + 0.48), (0.06, 0.05, 0.34), IRON2, bevel=0.01)
# 약품통: 놋쇠 테를 두른 민트색 유리
for cx, cy, s in ((-0.86, -0.42, 1.0), (0.9, -0.34, 0.95)):
    c = Vector((cx, cy, z + 0.3))
    cyl(c, c + Z * 0.62 * s, 0.23, MINT, n=14, bevel=0)
    for h in (0, 0.31, 0.62):
        cyl(c + Z * (h * s - 0.05), c + Z * (h * s + 0.05), 0.275, BRASS if h != 0.31 else DARK, n=14)
    cyl(c + Z * 0.6 * s, c + Z * 0.78 * s, 0.09, COPPER, n=8)
    beam((cx * 0.6, cy * 0.6, z + 0.36), c + Z * 0.05, 0.3, 0.12, DARK, 0.02)
stack((0.44, -0.42, z + 0.85), (0.5, -0.5, z + 1.72), 0.14)
stay = [((-0.6, y, z + 0.5), (-1.12, y, z + 0.94)) for y in (0.02, 0.36)]
cab((-1.14, 0.2, z + 0.98), side=IVORY, stay=stay)
dial((0.12, 0.66, z + 1.08), 0.16, (0.1, 0.7, 0.75))
# 수리 팔 받침: 무릎보다 높은 오른쪽 어깨
S = Vector((0.74, 0.4, z + 1.02))
beam((0.5, 0.26, z + 0.62), S - Z * 0.2, 0.44, 0.3, DARK, 0.03)
cyl(S - Z * 0.36, S - Z * 0.1, 0.27, BRASS, n=16)
# 약품통에서 어깨로 오는 전선. 받침에도 칭칭 감아 묶는다
pipe = [(0.9, -0.34, z + 1.04), (0.98, -0.2, z + 1.2), (1.06, 0.08, z + 1.08), (1.04, 0.3, z + 0.86), (0.96, 0.46, z + 0.74)]
tube(curve(pipe), 0.055, WIRE)
wrap(S - Z * 0.36, S - Z * 0.2, 0.3, 2.2, 0.045)
# 크레인 기둥 틀
M = Vector((0, -0.95, z))
box(M + Z * 0.16, (0.74, 0.62, 0.22), DARK, bevel=0.03)
beam((0, -0.5, z + 0.22), M + Z * 0.16, 0.6, 0.26, DARK, 0.02)
for sx in (-1, 1):
    for sy in (-1, 1):
        beam(M + Vector((sx * 0.25, sy * 0.25, 0.2)), M + Vector((sx * 0.25, sy * 0.25, 1.12)), 0.1, 0.1, IVORY, 0.01)
for k in range(3):
    s, a = (1 if k % 2 else -1), 0.24 + 0.28 * k
    for f in (-1, 1):
        beam(M + Vector((s * 0.25, f * 0.25, a)), M + Vector((-s * 0.25, f * 0.25, a + 0.28)), 0.06, 0.06, DARK, 0)
        beam(M + Vector((f * 0.25, s * 0.25, a)), M + Vector((f * 0.25, -s * 0.25, a + 0.28)), 0.06, 0.06, DARK, 0)
for sx in (-1, 1):
    box(M + Vector((sx * 0.27, 0, 1.1)), (0.09, 0.62, 0.14), BRASS, bevel=0.01)
    box(M + Vector((0, sx * 0.27, 1.1)), (0.62, 0.09, 0.14), BRASS, bevel=0.01)

# ---- 보일러 위에 누운 시계태엽 톱니 셋
c = Vector((-0.06, 0.02, z + 1.3))
node("TopGear", c)
lathe(c - Z * 0.07, [(0, 0), (0.42, 0), (0.42, 0.05), (0, 0.05)], TEAM, 18)
spoked(c, 0.54, 0.11, 16, BRASS, Z, 6, inner=0.8, tooth=0.13)
c = Vector((0.5, 0.4, z + 1.3))
node("SideGear", c)
spoked(c, 0.23, 0.1, 8, COPPER, Z, 4, tooth=0.22)
cyl(c - Z * 0.3, c, 0.07, DARK, n=8)

# ---- 수리 팔: 구리관 두 마디와 용접 부리. 원점에서 +y로 만들고 자리는 AshRig가 정한다
# 관절마다 전선을 칭칭 감아 묶고, 마디 가운데는 관 위에 붙여 눕힌다
UPPER, FORE = 1.05, 1.0
node("ArmBase", O)
cyl(Z * -0.12, Z * 0.02, 0.24, DARK, n=14)
for k in (-1, 1):
    box((k * 0.21, 0, 0.0), (0.09, 0.34, 0.36), BRASS, bevel=0.02)
node("ArmUpper", O)
cyl((-0.28, 0, 0), (0.28, 0, 0), 0.16, DARK, n=12)
cyl(O, (0, UPPER, 0), 0.145, COPPER, n=14)
for y in (0.4, 0.66):
    flange((0, y, 0), (0, 1, 0), 0.2, BRASS)
wrap((0, 0.14, 0), (0, 0.27, 0), 0.175, 2.2, 0.042)
tube(curve([(0.06, 0.26, -0.17), (0.1, 0.42, -0.19), (0.1, 0.66, -0.19), (0.06, 0.8, -0.17)]), 0.038, WIRE)
wrap((0, 0.79, 0), (0, 0.92, 0), 0.175, 2.2, 0.042)
lathe((0, UPPER, 0), [(0, -0.19), (0.13, -0.14), (0.19, 0), (0.13, 0.14), (0, 0.19)], COPPER, 14, (1, 0, 0))
cyl((-0.27, UPPER, 0), (0.27, UPPER, 0), 0.09, BRASS, n=8)
lash((0, UPPER, 0), 0.215, ((0.5, 1, 0.35), (-0.5, 1, -0.35), (0.5, -1, 0.35)), 0.042)
node("ArmFore", O)
cyl(O, (0, FORE, 0), 0.125, COPPER, n=14)
flange((0, 0.52, 0), (0, 1, 0), 0.18, BRASS)
wrap((0, 0.17, 0), (0, 0.29, 0), 0.155, 2.2, 0.04)
tube(curve([(0.05, 0.28, -0.15), (0.08, 0.42, -0.17), (0.08, 0.62, -0.17), (0.05, 0.76, -0.15)]), 0.036, WIRE)
wrap((0, 0.75, 0), (0, 0.87, 0), 0.155, 2.2, 0.04)
lathe((0, FORE, 0), [(0, -0.16), (0.11, -0.12), (0.16, 0), (0.11, 0.12), (0, 0.16)], COPPER, 12, (1, 0, 0))
lash((0, FORE, 0), 0.18, ((0.5, 1, 0.35), (-0.5, 1, -0.35)), 0.04)
node("ArmTool", O)
cyl(O, (0, 0.26, 0), 0.1, BRASS, n=12)
wrap((0, 0.12, 0), (0, 0.24, 0), 0.125, 2, 0.042)
cyl((0, 0.26, 0), (0, 0.5, 0), 0.13, DARK, 0.06, n=12)
lathe((0, 0.52, 0), [(0, -0.06), (0.075, 0), (0, 0.1)], MINT, 10, (0, 1, 0))

# ---- 크레인: 뽑혀 오르는 기둥 둘, 도는 머리, 네 단 붐, 갈고리
node("MastMid", O)
for sx in (-1, 1):
    for sy in (-1, 1):
        beam((sx * 0.16, sy * 0.16, -1.0), (sx * 0.16, sy * 0.16, 0), 0.08, 0.08, IVORY, 0.01)
for k in range(3):
    s, a = (1 if k % 2 else -1), -0.95 + 0.3 * k
    for f in (-1, 1):
        beam((s * 0.16, f * 0.16, a), (-s * 0.16, f * 0.16, a + 0.3), 0.05, 0.05, DARK, 0)
        beam((f * 0.16, s * 0.16, a), (f * 0.16, -s * 0.16, a + 0.3), 0.05, 0.05, DARK, 0)
box((0, 0, -0.04), (0.44, 0.44, 0.1), BRASS, bevel=0.02)
node("MastTop", O)
cyl(Z * -1.0, O, 0.12, STEEL, n=12)
# 머리: 회전 톱니, 붐 굴대를 잡는 볼, 뒤쪽 평형추와 감는 통
node("Head", O)
gear(Z * 0.06, 0.4, 0.13, 12, BRASS, Z, inner=0.4, tooth=0.17)
cyl(Z * 0.0, Z * 0.2, 0.26, DARK, n=12)
for k in (-1, 1):
    box((k * 0.33, 0, 0.3), (0.09, 0.4, 0.5), IVORY, bevel=0.02)
    beam((k * 0.26, 0, 0.22), (k * 0.26, -0.62, 0.16), 0.1, 0.16, IRON2, 0.01)
cyl((-0.42, 0, 0.36), (0.42, 0, 0.36), 0.1, DARK, n=8)
box((0, -0.78, 0.16), (0.72, 0.36, 0.42), TEAM, bevel=0.04)
box((0, -0.78, 0.39), (0.5, 0.24, 0.07), RUST, bevel=0.01)
cyl((-0.24, -0.4, 0.38), (0.24, -0.4, 0.38), 0.17, STEEL, n=12)
node("BoomGear", O)
gear(O, 0.32, 0.1, 10, BRASS, (1, 0, 0), inner=0.4, tooth=0.2)
node("Boom1", O)
truss(1.75, 0.24, 0.21, 0.2, 0.18, 4, 0.1, IVORY)
box((0, 0.06, 0), (0.56, 0.22, 0.46), BRASS, bevel=0.02)
for k in (-1, 1):
    box((k * 0.24, 1.72, 0), (0.07, 0.12, 0.48), BRASS, bevel=0.01)
    box((0, 1.72, k * 0.21), (0.5, 0.12, 0.07), BRASS, bevel=0.01)
node("Boom2", O)
truss(1.72, 0.15, 0.13, 0.13, 0.11, 5, 0.075, IVORY, IRON2, 0.045)
for k in (-1, 1):
    box((k * 0.15, 1.7, 0), (0.06, 0.1, 0.34), BRASS, bevel=0.01)
    box((0, 1.7, k * 0.13), (0.34, 0.1, 0.06), BRASS, bevel=0.01)
node("Boom3", O)
beam(O, (0, 1.72, 0), 0.17, 0.15, IRON2, 0.02)
box((0, 1.7, 0), (0.24, 0.1, 0.22), BRASS, bevel=0.01)
node("Boom4", O)
beam(O, (0, 1.72, 0), 0.1, 0.09, STEEL, 0.01)
for k in (-1, 1):
    beam((k * 0.12, 1.6, 0), (k * 0.12, 1.86, 0), 0.05, 0.26, IVORY, 0.01)
cyl((-0.17, 1.8, 0), (0.17, 1.8, 0), 0.17, BRASS, n=14)
# 갈고리: 약품을 뿌리는 등과 용접 부리 셋. 원점이 줄 끝이다
node("Hook", O)
box((0, 0, -0.14), (0.34, 0.24, 0.28), DARK, bevel=0.03)
cyl((-0.2, 0, -0.1), (0.2, 0, -0.1), 0.12, BRASS, n=12)
ring(Z * -0.36, 0.2, 0.36, 0.12, BRASS, n=16)
cyl(Z * -0.4, Z * -0.26, 0.24, IVORY, n=14)
lathe(Z * -0.52, [(0, -0.16), (0.15, -0.08), (0.2, 0.06), (0.14, 0.14), (0, 0.14)], MINT, 14)
for k in range(3):
    w = k * 2.094 + 0.5
    e = Vector((math.cos(w), math.sin(w), 0))
    cyl(e * 0.32 + Z * -0.36, e * 0.22 + Z * -0.62, 0.05, COPPER, 0.03, n=8, bevel=0)
node("Cable", O)
for k in (-1, 1):
    cyl((k * 0.07, 0, -1), (k * 0.07, 0, 0), 0.032, STEEL, n=6, bevel=0)
# 크레인을 따라가는 약품 호스 한 마디. AshRig가 여러 개로 늘려 쓴다
node("Rib", O)
cyl((0, -0.075, 0), (0, 0.075, 0), 0.055, WIRE, n=8, bevel=0)

export("SteamAsh.glb", instanced=("Rib",))

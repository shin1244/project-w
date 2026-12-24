"""램머(units/models/SteamRammer.glb)를 Blender에서 만든다.

    blender -b -t 2 --python-exit-code 1 --python tools/models/build_steam_rammer.py [-- 출력.glb]

축은 오른쪽 x, 앞 y, 위 z다(Godot에서는 x, -z, y). 재료와 부품 함수는 steam_walker.py에 있고, 자세는
units/RammerRig.cs가 맞춘다. 노드 이름과 원점을 바꾸면 그 파일도 함께 고친다.
"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from steam_walker import *  # noqa: E402,F403

# 몸통 높이, 다리 굵기, 발에서 말뚝까지 거리.
H = 1.3
t = 1.95
PILE = 0.6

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
export("SteamRammer.glb")

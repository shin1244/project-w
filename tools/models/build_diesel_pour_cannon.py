"""타설포(units/models/DieselPourCannon.glb)를 Blender에서 만든다.

    blender -b -t 2 --python-exit-code 1 --python tools/models/build_diesel_pour_cannon.py [-- 출력.glb]

축은 오른쪽 x, 앞 y, 위 z다(Godot에서는 x, -z, y). 재료와 부품 함수는 steam_walker.py, 다리는 jansen_walker.py에 있고, 자세는
units/PourCannonRig.cs가 맞춘다. 노드 이름과 원점, 아래 상수를 바꾸면 그 파일도 함께 고친다.
다리·받침·유압 기둥처럼 여러 번 쓰는 부품은 원점에서 +y로 뻗게 하나만 만들고 Rig가 늘려 쓴다.
"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from jansen_walker import *  # noqa: E402,F403

HULL = mat("hull", "504b3f", 0.6, 0.62)
CONCRETE = mat("concrete", "8f8a7f", 0, 0.95)
WET = mat("wet_concrete", "64615a", 0.1, 0.7)
CHROME = mat("chrome", "c3c8ca", 0.75, 0.45)
HOT = mat("hot_iron", "4f3a30", 0.5, 0.7)

jansen_legs(HULL)

# ---- 하체: 두꺼운 주물 차대, 앞의 옛 구리 보일러(이제는 물탱크), 회전대 톱니
node("Hull", (0, 0, H))
box((0, 0, H + 0.02), (1.44, 2.9, 0.56), HULL, bevel=0.08)
box((0, 0, H - 0.3), (1.0, 2.3, 0.2), CAST, bevel=0.04)
for y in (-0.95, 0.95):
    cyl((-0.84, y, H), (0.84, y, H), 0.3, CAST, n=16)
for s in (-1, 1):
    beam((s * 0.74, -1.3, H + 0.27), (s * 0.74, 1.3, H + 0.27), 0.16, 0.14, CAST)
    beam((s * 0.5, 1.3, H - 0.05), (s * 0.5, 1.8, H - 0.28), 0.2, 0.14, CAST)
T = Vector((0, 1.74, H))
cyl(T - Vector((0.74, 0, 0)), T + Vector((0.74, 0, 0)), 0.36, COPPER, n=20)
for x in (-0.56, 0, 0.56):
    ring(T + Vector((x, 0, 0)), 0.3, 0.41, 0.12, DARK, X, n=20)
for s in (-1, 1):
    lathe(T + Vector((s * 0.74, 0, 0)), [(0.34, 0), (0.26, 0.09), (0, 0.13)], COPPER, 18, (s, 0, 0))
cyl(T + Vector((0.3, 0, 0.3)), T + Vector((0.3, 0, 0.5)), 0.13, BRASS, n=12)
dial(T + Vector((-0.3, 0.12, 0.39)), 0.15, (0, 0.5, 0.86))
spoked((0, 0, H + 0.38), 1.08, 0.16, 20, BRASS, Z, spokes=4, inner=0.7, tooth=0.12)

# ---- 유압 받침: 통과 봉은 +y로, 신은 바닥이 원점에서 0.34 아래
node("JackSleeve", O)
cyl((0, -0.1, 0), (0, 0.6, 0), 0.19, HULL, n=12)
ring((0, 0.6, 0), 0.1, 0.22, 0.1, BRASS, (0, 1, 0), n=12)
node("JackRam", O)
cyl((0, -0.95, 0), O, 0.12, CHROME, n=12, bevel=0)
node("JackShoe", O)
cyl(Z * -0.34, Z * -0.17, 0.42, CAST, 0.36, n=12)
cyl(Z * -0.19, Z * 0.06, 0.17, IRON2, n=10)

# ---- 상체: 회전대 위에서 포·드럼·엔진·탑승석이 굴착기처럼 함께 돈다
node("House", (0, 0, D))
box((0, -0.62, D + 0.06), (1.96, 2.6, 0.2), HULL, bevel=0.05)
box((0, 0.86, D + 0.04), (1.96, 0.6, 0.18), HULL, bevel=0.05)
for s in (-1, 1):
    beam((s * 0.94, -1.88, D + 0.06), (s * 0.94, 0.62, D + 0.06), 0.14, 0.3, CAST)
box((0, -2.0, D + 0.12), (1.96, 0.3, 0.5), CAST, bevel=0.08)
# 드럼을 받치는 A자 틀
DY, DZ = -0.62, D + 1.12
for s in (-1, 1):
    for k in (-1, 1):
        beam((s * 0.98, DY + k * 0.42, D + 0.1), (s * 0.98, DY + k * 0.08, DZ), 0.17, 0.2, CAST, 0.02)
# 디젤 엔진: 크랭크실, 냉각 테를 두른 실린더 셋, 배기관, 굴뚝
EY, EZ = -1.74, D + 0.26
EX = (-0.58, 0.07, 0.72)
box((0.06, EY, EZ + 0.12), (2.0, 0.86, 0.6), CAST, bevel=0.07)
for x in EX:
    cyl((x, EY, EZ + 0.36), (x, EY, EZ + 1.12), 0.26, CAST, n=14, bevel=0)
    for h in range(3):
        ring((x, EY, EZ + 0.52 + 0.22 * h), 0.2, 0.325, 0.11, IRON, n=14)
    cyl((x, EY, EZ + 1.08), (x, EY, EZ + 1.22), 0.3, BRASS, n=14)
    pipe = [(x, EY - 0.16, EZ + 0.98), (x, EY - 0.42, EZ + 1.0), (x + 0.08, EY - 0.5, EZ + 0.8)]
    tube(curve(pipe, 4), 0.11, HOT)
cyl((-0.62, EY - 0.5, EZ + 0.76), (1.04, EY - 0.5, EZ + 0.76), 0.17, HOT, n=12)
F = Vector((1.04, EY - 0.5, EZ + 0.72))
cyl(F, F + Vector((0.02, 0, 0.5)), 0.24, HOT)
top = F + Vector((0.12, -0.14, 1.5))
cyl(F + Vector((0.02, 0, 0.44)), top, 0.27, SOOT, 0.23)
rim = [(0.17, -0.1), (0.33, -0.03), (0.33, 0.14), (0.24, 0.14), (0.17, -0.05)]
lathe(top, rim, HOT, 16, smooth=False)
# 포가
GX, GY, GZ = 0.3, 0.32, D + 0.62
for s in (-1, 1):
    beam((GX + s * 0.52, GY - 0.36, D + 0.1), (GX + s * 0.52, GY, GZ + 0.05), 0.17, 0.4, CAST, 0.03)
    beam((GX + s * 0.52, GY + 0.36, D + 0.1), (GX + s * 0.52, GY, GZ + 0.05), 0.17, 0.3, CAST, 0.03)
    cyl((GX + s * 0.42, GY, GZ), (GX + s * 0.66, GY, GZ), 0.2, BRASS, n=14)
# 콘크리트 슈트의 고정된 윗부분
beam((1.08, DY, DZ - 0.12), (1.22, DY + 0.06, DZ - 0.36), 0.4, 0.16, WET, 0.05)
a, b = Vector((1.24, DY - 0.2, DZ - 0.4)), Vector((1.08, DY + 0.52, DZ - 0.5))
beam(a, b, 0.5, 0.07, BRASS, 0.01)
beam(a + Z * 0.06, b + Z * 0.06, 0.34, 0.1, WET, 0.02)
cab((-0.8, 0.62, D + 0.3), s=1.05)
for i in range(2):
    h = D + 0.24 + 0.13 * i
    pipe = [(-0.95, -1.35, h + 0.06), (-1.06, -0.7, h + 0.02), (-0.98, -0.1, h), (-0.4, 0.05, h - 0.04), (-0.2, 0.3, D + 0.2)]
    tube(curve(pipe), 0.05, COPPER if i else DARK)
# 아래 끝이 깔때기를 따라가는 슈트(+y로 길이 1)
node("ChuteTip", O)
beam(O, (0, 1, 0), 0.5, 0.07, BRASS, 0.01)
beam((0, 0, 0.06), (0, 1, 0.06), 0.34, 0.1, WET, 0.02)
node("Lump", O)
lathe(O, [(0, -0.05), (0.1, 0), (0.07, 0.07), (0, 0.09)], CONCRETE, 7, smooth=False)

# ---- 엔진에서 움직이는 것: 피스톤 머리 셋, 플라이휠
for i, x in enumerate(EX):
    p = Vector((x, EY, EZ + 1.24))
    node(f"Piston{i}", p)
    cyl(p - Z * 0.44, p, 0.15, CHROME, n=12, bevel=0)
    box(p, (0.5, 0.28, 0.17), STEEL, bevel=0.03)
    for k in (-1, 1):
        cyl(p + Vector((k * 0.19, 0, -0.46)), p + Vector((k * 0.19, 0, 0)), 0.045, PIN, n=6, bevel=0)
p = Vector((-1.12, EY + 0.08, D + 0.72))
node("Flywheel", p)
spoked(p, 0.52, 0.17, 12, CAST, X, spokes=4, inner=0.68)
plain()

# ---- 드럼: 플라이휠이 왼쪽 톱니를 돌리고, 오른쪽 입구에서 콘크리트가 쏟아진다
C = Vector((0, DY, DZ))
node("Drum", C)
lathe(C, [(0, -1.02), (0.3, -1.02), (0.4, -0.98), (0.62, -0.5)], HULL, 24, X)
lathe(C, [(0.62, -0.5), (0.74, -0.12), (0.74, 0.16), (0.58, 0.62)], TEAM, 24, X)
lathe(C, [(0.58, 0.62), (0.42, 1.0), (0.42, 1.14), (0.32, 1.14), (0.3, 0.9), (0, 0.88)], CONCRETE, 24, X, smooth=False)
for x, r in ((-0.5, 0.62), (0.62, 0.58)):
    ring(C + Vector((x, 0, 0)), r - 0.06, r + 0.05, 0.12, CAST, X, n=24)
lathe(C + Vector((1.04, 0, 0)), [(0.31, 0), (0.2, 0.07), (0, 0.1)], WET, 12, X, smooth=False)


def drum_radius(x):
    prof = [(0.4, -0.98), (0.62, -0.5), (0.74, -0.12), (0.74, 0.16), (0.58, 0.62), (0.42, 1.0)]
    for (r0, x0), (r1, x1) in zip(prof, prof[1:]):
        if x0 <= x <= x1:
            return r0 + (r1 - r0) * (x - x0) / (x1 - x0)


band = []
for i in range(31):
    x, a = -0.72 + 1.3 * i / 30, 2 * math.pi * 1.35 * i / 30
    r = drum_radius(x) + 0.02
    band.append(C + Vector((x, r * math.cos(a), r * math.sin(a))))
tube(band, 0.075, CAST, 6)
gear(C - Vector((0.86, 0, 0)), 0.62, 0.17, 14, BRASS, X, inner=0.62, tooth=0.17)

# ---- 포: 들리는 포몸(Barrel)과 그 안에서 밀려 나오는 포신(Tube)
P = Vector((GX, GY, GZ))
Y = (0, 1, 0)


def at(x, y, z):
    return P + Vector((x, y, z))


node("Barrel", P)
cyl(at(0, -0.42, 0), at(0, 0.95, 0), 0.41, CAST, n=20)
box(at(0, -0.42, 0), (0.84, 0.34, 0.8), HULL, bevel=0.08)
box(at(0, 0.42, 0.36), (0.6, 0.72, 0.16), TEAM, bevel=0.04)
for y in (0.02, 0.86):
    ring(at(0, y, 0), 0.38, 0.47, 0.14, BRASS, Y, n=20)
for s in (-1, 1):
    cyl(at(s * 0.24, -0.3, 0.42), at(s * 0.24, 0.66, 0.42), 0.1, IRON2, n=10)
    cyl(at(s * 0.37, 0.8, 0), at(s * 0.67, 0.8, 0), 0.13, BRASS, n=10)
lathe(at(0, -0.36, 0.4), [(0.14, 0), (0.2, 0), (0.36, 0.26), (0.3, 0.26), (0.14, 0.05)], BRASS, 14, smooth=False)
node("Tube", P)
cyl(at(0, -0.1, 0), at(0, 1.75, 0), 0.31, IRON2, n=18)
ring(at(0, 1.12, 0), 0.28, 0.4, 0.14, CAST, Y, n=18)
box(at(0, 1.12, 0.38), (0.62, 0.14, 0.2), CAST, bevel=0.02)
muzzle = [(0.31, -0.12), (0.43, -0.06), (0.43, 0.2), (0.27, 0.2), (0.25, -0.1), (0, -0.1)]
lathe(at(0, 1.75, 0), muzzle, STEEL, 18, Y, smooth=False)
lathe(at(0, 1.72, 0), [(0, 0), (0.26, 0), (0, 0.01)], COAL, 14, Y)
for s in (-1, 1):
    cyl(at(s * 0.24, -0.35, 0.42), at(s * 0.24, 1.1, 0.42), 0.055, CHROME, n=8, bevel=0)
node("LiftSleeve", O)
cyl(O, (0, 0.4, 0), 0.16, HULL, n=12)
node("LiftRod", O)
cyl((0, -0.72, 0), O, 0.1, CHROME, n=10, bevel=0)

export("DieselPourCannon.glb", instanced=PARTS + (
    "JackSleeve", "JackRam", "JackShoe", "ChuteTip", "Lump", "LiftSleeve", "LiftRod"))

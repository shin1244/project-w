"""타카(units/models/SteamTaka.glb)를 Blender에서 만든다.

    blender -b -t 2 --python-exit-code 1 --python tools/models/build_steam_taka.py [-- 출력.glb]

축은 오른쪽 x, 앞 y, 위 z다(Godot에서는 x, -z, y). 재료와 부품 함수는 steam_walker.py에 있고, 자세는
units/TakaRig.cs가 맞춘다. 노드 이름과 원점을 바꾸면 그 파일도 함께 고친다.
"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from steam_walker import *  # noqa: E402,F403

# 몸통 높이와 다리 굵기.
H = 1.25
t = 1.35
O = Vector((0, 0, 0))

# ---- 다리 넷: 허벅지·무릎·정강이 통·늘어나는 막대·발·철근 말뚝 한 쌍
for sx_, sy_, nm in ((-1, 1, "LF"), (1, 1, "RF"), (-1, -1, "LB"), (1, -1, "RB")):
    u = Vector((sx_ * 0.76, sy_ * 0.65, 0)).normalized()
    side = u.cross(Z)
    hip = u * 0.62 + Z * H
    knee = u * 1.34 + Z * 1.88
    foot = u * 1.78 + Z * 0.2
    d = (foot - knee).normalized()
    q = (foot - knee).to_track_quat("Y", "Z").to_matrix().to_4x4()

    node("Thigh" + nm, hip)
    for k in (-1, 1):
        beam(hip + side * k * 0.15 * t, knee + side * k * 0.15 * t, 0.1 * t, 0.32 * t, IRON2, 0.02)
    beam(hip.lerp(knee, 0.1), hip.lerp(knee, 0.9), 0.2 * t, 0.2 * t, DARK, 0.01)
    cyl(hip + u * 0.12 - Z * 0.3, hip.lerp(knee, 0.55) - Z * 0.36, 0.13, DARK, n=10, bevel=0)
    pipe = [
        hip + u * 0.2 + side * 0.3 + Z * 0.14,
        hip.lerp(knee, 0.5) + side * 0.32 + Z * 0.3,
        knee + side * 0.24 + Z * 0.42,
        knee + u * 0.1 + side * 0.2 + Z * 0.42,
    ]
    tube(curve(pipe), 0.065, COPPER)

    node("Knee" + nm, knee)
    cyl(knee - side * 0.3 * t, knee + side * 0.3 * t, 0.28 * t, COPPER, n=16)
    cyl(knee - side * 0.35 * t, knee + side * 0.35 * t, 0.13 * t, DARK, n=8)
    for k in (-1, 1):
        ring(knee + side * 0.2 * k * t, 0.2, 0.31 * t, 0.07, DARK, side, n=16)

    node("Shin" + nm, knee)
    e = knee + d * 1.0
    beam(knee, e, 0.34 * t, 0.36 * t, IRON, 0.04)
    beam(e - d * 0.12, e + d * 0.03, 0.42 * t, 0.44 * t, DARK, 0.02)
    m = knee.lerp(e, 0.6) + u * 0.27
    box(m, (0.46, 0.5, 0.09), RUST if sx_ * sy_ > 0 else IRON2, q, 0.02)
    for i in (-1, 1):
        for j in (-1, 1):
            rivet = m + side * 0.17 * i + d * 0.17 * j
            cyl(rivet, rivet + u * 0.09, 0.045, COPPER, n=6, bevel=0)
    pipe = [
        knee + u * 0.36 + side * 0.16 + Z * 0.18,
        knee + d * 0.3 + u * 0.36 + side * 0.2,
        knee + d * 0.75 + u * 0.34 + side * 0.2,
        knee + d * 0.95 + u * 0.26 + side * 0.14,
    ]
    tube(curve(pipe), 0.06, COPPER)

    node("Rod" + nm, foot)
    beam(foot - d * 1.08, foot - d * 0.05, 0.23 * t, 0.25 * t, STEEL, 0.02)
    ring(foot - d * 0.2, 0.1, 0.24, 0.12, COPPER, d, n=12)

    node("Foot" + nm, foot)
    cyl(foot - Z * 0.06, foot + Z * 0.3, 0.36, IRON2, 0.26, n=10, bevel=0.03)
    ring(foot + Z * 0.3, 0.16, 0.3, 0.1, COPPER, n=12)
    for a in (-0.8, 0, 0.8):
        beam(foot - Z * 0.07, foot + Matrix.Rotation(a, 3, "Z") @ u * 0.5 - Z * 0.12, 0.26, 0.17, DARK, 0.02)
    beam(foot - Z * 0.07, foot - u * 0.36 - Z * 0.12, 0.26, 0.17, DARK, 0.02)
    p = foot + u * 0.44
    beam(p - side * 0.36 + Z * 0.1, p + side * 0.36 + Z * 0.1, 0.24, 0.2, DARK, 0.02)
    for k in (-1, 1):
        ring(p + side * 0.23 * k + Z * 0.16, 0.06, 0.13, 0.2, COPPER, n=10)

    node("Pins" + nm, p)
    for k in (-1, 1):
        g = p + side * 0.23 * k
        g.z = 0
        cyl(g - Z * 0.45, g + Z * 0.85, 0.075, STEEL, n=6, bevel=0)
        cyl(g - Z * 0.7, g - Z * 0.45, 0.01, STEEL, 0.075, n=6, bevel=0)
        cyl(g + Z * 0.82, g + Z * 0.94, 0.13, BRASS, n=8, bevel=0)
        for h in (0.35, 0.5, 0.65):
            ring(g + Z * h, 0.05, 0.095, 0.04, STEEL, n=6)

# ---- 몸통: 선 보일러와 위로 열린 화실, 구리 코일, 굴뚝, 석탄통과 탑승석(왼쪽), 총 받침(오른쪽)
node("Body", (0, 0, H))
lathe((0, 0, H), [(0, -0.28), (0.4, -0.28), (0.7, -0.08), (0.72, 0.1), (0, 0.1)], DARK, 20)
cyl((0, 0, H - 0.5), (0, 0, H - 0.2), 0.24, COPPER, n=14)
z = H + 0.1
tube([Vector((0.93 * math.cos(a * math.pi / 12), 0.93 * math.sin(a * math.pi / 12), z + 0.08)) for a in range(25)], 0.1, COPPER)
for i in range(8):
    a = i * math.pi / 4 + 0.39
    flange((0.93 * math.cos(a), 0.93 * math.sin(a), z + 0.08), (-math.sin(a), math.cos(a), 0), 0.15)
barrel = [(0, 0), (0.66, 0), (0.7, 0.06), (0.7, 0.98), (0.62, 1.12), (0.46, 1.2), (0, 1.2)]
lathe((0, 0, z + 0.12), barrel, IRON, 24, smooth=False)
for h in (0.2, 0.7, 1.08):
    ring((0, 0, z + h), 0.6, 0.765 if h < 1 else 0.74, 0.1, DARK, n=24)
for i in range(12):
    a = 2 * math.pi * i / 12
    box((0.77 * math.cos(a), 0.77 * math.sin(a), z + 0.7), (0.05, 0.05, 0.06), STEEL, Matrix.Rotation(a, 4, "Z"), 0)
# 위로 열린 석탄불과 앞 화실문
ring((0, 0, z + 1.35), 0.33, 0.44, 0.16, DARK, n=20)
lathe((0, 0, z + 1.3), [(0, 0), (0.35, 0), (0.35, 0.04), (0, 0.08)], EMBER, 16)
for i in (-1, 0, 1):
    box((i * 0.2, 0, z + 1.44), (0.08, 0.8, 0.08), DARK, bevel=0.01)
box((0, 0, z + 1.45), (0.8, 0.08, 0.07), DARK, bevel=0.01)
box((-0.08, 0.79, z + 0.5), (0.62, 0.14, 0.5), DARK)
box((-0.08, 0.87, z + 0.48), (0.44, 0.04, 0.3), EMBER, bevel=0)
for i in (-1, 0, 1):
    box((-0.08 + i * 0.14, 0.9, z + 0.48), (0.06, 0.05, 0.36), IRON2, bevel=0.01)
# 뒤와 왼쪽을 감싼 진영색 덮개, 덧댄 녹슨 판
shell = [(0.71, 0.18), (0.84, 0.2), (0.84, 0.98), (0.71, 1.02), (0.71, 0.18)]
lathe((0, 0, z + 0.12), shell, TEAM, 14, a0=math.radians(128), a1=math.radians(300), smooth=False)
patch = [(0.71, 0.62), (0.82, 0.64), (0.82, 0.9), (0.71, 0.92), (0.71, 0.62)]
lathe((0, 0, z + 0.12), patch, RUST, 5, a0=math.radians(180), a1=math.radians(205), smooth=False)
# 굴뚝은 사출기가 넘어오는 뒤쪽을 비켜 왼쪽에 선다
cyl((-0.6, -0.42, z + 0.35), (-0.62, -0.46, z + 1.3), 0.2, SOOT)
cyl((-0.62, -0.46, z + 1.28), (-0.74, -0.58, z + 2.0), 0.19, SOOT, 0.17)
rim = [(0.13, -0.1), (0.27, -0.02), (0.27, 0.14), (0.18, 0.14), (0.12, -0.05)]
lathe((-0.74, -0.58, z + 2.0), rim, COPPER, 16, smooth=False)
# 석탄통과 탑승석: 탑승석은 들어 올린 앞다리보다 높다
box((-0.98, -0.1, z + 0.42), (0.5, 0.9, 0.5), RUST, Matrix.Rotation(0.12, 4, "Y"), 0.04)
lathe((-1.0, -0.3, z + 0.64), [(0, 0.16), (0.16, 0.08), (0.25, 0), (0, 0)], COAL, 8, smooth=False)
stay = [((-0.62, y, z + 0.5), (-1.2, y, z + 0.94)) for y in (0.0, 0.36)]
cab((-1.2, 0.18, z + 0.98), stay=stay)
# 보일러 위 과열 코일, 총으로 가는 증기관 넷
coil((0, 0, 0), 0.76, 0.52, z + 1.14, z + 1.38, 2.4, 0.08, COPPER, a0=-0.9)
pipe = [(0.52, -0.75, 0.98), (0.62, -0.62, 1.12), (0.8, -0.4, 1.12), (0.92, -0.25, 1.0), (1.0, -0.15, 1.16)]
tube(curve([(a, b, z + c) for a, b, c in pipe]), 0.075, COPPER)
for i in range(3):
    y = 0.04 + 0.2 * i
    pipe = [(0.5, y * 0.8, 1.24), (0.62, y, 1.82 - 0.03 * i), (0.95, y + 0.02, 1.94 - 0.03 * i), (1.1, y + 0.04, 1.58)]
    tube(curve([(a, b, z + c) for a, b, c in pipe]), 0.06, COPPER)
    flange((1.1, y + 0.04, z + 1.66), (0, 0, 1), 0.1, BRASS)
# 총 받침: 총은 무릎보다 높은 오른쪽 어깨 위에 놓인다
gx = 1.1
gz = z + 1.4
cyl((0.7, 0.1, gz), (gx - 0.24, 0.1, gz), 0.26, BRASS, n=16)
beam((0.62, 0.1, z + 0.72), (0.9, 0.1, gz - 0.02), 0.62, 0.2, DARK, 0.03)
beam((0.7, 0.1, z + 0.5), (1.0, 0.1, gz - 0.24), 0.34, 0.16, IRON2, 0.02)
dial((-0.3, 0.62, z + 1.12), 0.17, (-0.2, 0.7, 0.75))
valve((0.36, 0.66, z + 1.14), 0.15, (0.2, 0.6, 0.8), RUST)
# 사출기 기둥이 서는 뒤쪽 받침과 증기 호스가 나오는 구멍
M = Vector((0.04, -1.02, z + 0.5))
beam((M.x, -0.6, z + 0.3), (M.x, M.y, z + 0.34), 0.7, 0.34, DARK, 0.04)
cyl(M - Z * 0.3, M, 0.34, IRON2, n=14)
cyl((0.52, -0.42, z + 1.0), (0.62, -0.6, z + 1.12), 0.16, DARK, n=10)

# ---- 오른쪽 어깨 철근총: 총몸, 도는 톱니, 밀리는 총열, 물린 철근
P = Vector((gx, 0.1, gz))
node("Gun", P)
beam((gx, -0.8, gz), (gx, 0.75, gz), 0.4, 0.46, TEAM, 0.05)
for y in (0.5, -0.45):
    box((gx, y, gz + 0.02), (0.46, 0.12, 0.52), BRASS, bevel=0.02)
box((gx, -0.98, gz + 0.12), (0.52, 0.44, 0.2), IRON2, bevel=0.02)
box((gx, -1.02, gz + 0.37), (0.6, 0.42, 0.07), TEAM, bevel=0.02)
for i in range(4):
    x = gx - 0.18 + 0.12 * i
    cyl((x, -1.45, gz + 0.27), (x, -0.3, gz + 0.27), 0.055, STEEL, n=6, bevel=0)
c = P + Vector((0.3, 0, 0))
node("GunGear", c)
gear(c, 0.46, 0.13, 10, BRASS, (1, 0, 0), inner=0.62, tooth=0.2)
cyl(P + Vector((0.18, 0, 0)), P + Vector((0.42, 0, 0)), 0.14, DARK, n=8)
for a in range(3):
    beam(c, c + Vector((0, math.cos(a * 2.094), math.sin(a * 2.094))) * 0.32, 0.1, 0.08, BRASS, 0)
node("Barrel", P)
beam((gx, 0.45, gz), (gx, 1.4, gz), 0.32, 0.34, DARK, 0.03)
ring((gx, 1.46, gz), 0.1, 0.24, 0.16, BRASS, (0, 1, 0), n=14)
for k in range(3):
    ring((gx, 0.93 + 0.14 * k, gz), 0.17, 0.27, 0.08, COPPER, (0, 1, 0), n=14)
pipe = [(-0.2, 0.5, 0.16), (-0.3, 0.8, 0.18), (-0.27, 1.15, 0.14), (-0.13, 1.38, 0.12)]
tube(curve([(gx + a, b, gz + c) for a, b, c in pipe]), 0.05, COPPER)
node("Spike", P)
cyl((gx, 0.9, gz), (gx, 2.1, gz), 0.095, STEEL, n=8)
cyl((gx, 2.1, gz), (gx, 2.4, gz), 0.095, STEEL, 0.01, n=8, bevel=0)
for k in range(4):
    ring((gx, 1.62 + 0.13 * k, gz), 0.07, 0.115, 0.04, STEEL, (0, 1, 0), n=8)

# ---- 사출기: 회전대, 뽑혀 오르는 기둥, 4×3 철근 상자. 원점에서 +y로 만들고 자리는 TakaRig가 정한다
node("Turntable", M)
gear(M + Z * 0.08, 0.52, 0.14, 14, BRASS, Z, inner=0.5, tooth=0.16)
cyl(M, M + Z * 0.16, 0.28, DARK, n=12)
node("MastLow", O)
cyl(O, Z * 0.42, 0.23, DARK, n=12)
ring(Z * 0.4, 0.14, 0.28, 0.1, COPPER, n=14)
node("MastHigh", O)
cyl(Z * -1.0, O, 0.15, STEEL, n=10)
box((0, 0, -0.42), (1.04, 0.32, 0.14), DARK, bevel=0.02)
for i in (-1, 1):
    beam((i * 0.5, 0, -0.46), (i * 0.5, 0, 0.08), 0.1, 0.3, DARK, 0.01)
node("Box", O)
for i in (-1, 1):
    cyl((i * 0.38, 0, 0), (i * 0.6, 0, 0), 0.18, BRASS, n=12)
    box((i * 0.41, 0.05, 0), (0.08, 0.62, 0.58), TEAM, bevel=0.02)
    box((0, 0, i * 0.33), (0.86, 0.86, 0.1), TEAM, bevel=0.02)
    beam((0, -0.52, i * 0.33), (0, 0.46, i * 0.4), 0.14, 0.05, BRASS, 0)
box((0, 0.52, 0), (0.94, 0.15, 0.78), COPPER)
box((0, -0.5, 0), (0.9, 0.17, 0.74), COPPER)
box((0, -0.66, 0), (0.72, 0.2, 0.56), DARK)
for i in (-1, 1):
    lathe((i * 0.22, -1.0, 0), [(0, 0), (0.14, 0.04), (0.16, 0.1), (0.16, 0.26), (0, 0.3)], COPPER, 10, (0, 1, 0))
for i in range(4):
    for j in range(3):
        x, y = -0.27 + 0.18 * i, -0.2 + 0.2 * j
        cyl((x, 0.56, y), (x, 0.605, y), 0.085, DARK, n=8, bevel=0)
# 철근 한 발(끝이 원점)과 증기 호스 한 마디. TakaRig가 여러 개로 늘려 쓴다
node("Rebar", O)
cyl((0, -0.95, 0), O, 0.066, STEEL, n=6, bevel=0)
cyl(O, (0, 0.2, 0), 0.066, STEEL, 0.008, n=6, bevel=0)
for k in range(3):
    ring((0, -0.12 - 0.13 * k, 0), 0.05, 0.085, 0.035, STEEL, (0, 1, 0), n=6)
node("Rib", O)
ring(O, 0.05, 0.1, 0.075, COPPER, (0, 1, 0), n=10)

export("SteamTaka.glb", instanced=("Rebar", "Rib"))

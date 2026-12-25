"""전장 배경에 쓰는 제철소 부품 묶음(maps/models/WorksKit.glb)을 만든다.

바깥 구역의 공장 건물, 성벽 위 기계, 외곽 기계실, 길가 소품을 유닛과 같은 재료(steam_walker.py)로 만든다.
축은 오른쪽 x, 앞 y, 위 z다(Godot에서는 x, -z, y). 부품마다 땅 가운데를 원점으로 하는 메시 하나로 합치고, 재질 대신
꼭짓점 색에 색과 재료를 함께 담는다(rgb는 sRGB 그대로, a는 FINISH). 그래서 부품 하나가 그리기 한 번으로 끝난다
(maps/materials/Works.gdshaderinc).

다시 만들기: blender -b -t 2 --python-exit-code 1 --python tools/models/build_works_kit.py
"""

import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bmesh
import bpy
from mathutils import Matrix, Vector

import steam_walker as sw
from steam_walker import (
    BRASS, COAL, COPPER, DARK, IRON, IRON2, SOOT, STEEL,
    beam, box, coil, curve, cyl, dial, flange, lathe, mat, ring, rot, tube, valve,
)

# 배경에만 있는 재료. 녹은 적 진영색(진홍)과 헷갈리지 않게 유닛보다 갈색으로 죽인다. 벽돌·칠은 건물 색표(docs/art-direction.md#재료와-색)를 그을린 쪽으로 낮춘 값이다.
RUST = mat("works_rust", "5f3b2c", 0.2, 0.8)
BRICK = mat("brick", "684538", 0, 0.92)
BRICK2 = mat("brick2", "52382e", 0, 0.92)
CONCRETE = mat("concrete", "7d7a72", 0, 0.92)
SHEET = mat("sheet", "5b5f61", 0.3, 0.7)
SHEET2 = mat("sheet2", "4a4d50", 0.3, 0.7)
RUSTY = mat("rusty_sheet", "6b4a39", 0.2, 0.8)
IVORY = mat("ivory_enamel", "b9ae96", 0.15, 0.6)
HAZARD = mat("hazard", "b98a2c", 0.15, 0.6)
OCHRE = mat("ochre", "75653f", 0.15, 0.7)
PANE = mat("pane", "2c3a40", 0.15, 0.6)
TIMBER = mat("timber", "5a4232", 0, 0.92)
TIMBER2 = mat("timber2", "6b4a33", 0, 0.92)
ASH = mat("ash", "4a4643", 0, 0.92)
QUARTZ = mat("quartz", "a79f8e", 0, 0.92)
QUARTZ2 = mat("quartz2", "857e71", 0, 0.92)
GOLD = mat("gold", "c4952f", 0.8, 0.5)
CUT = mat("cut", "a08660", 0, 0.92)
GLOW = mat("glow", "ffb65a", 0, 0.9, 1)
FIRE = mat("fire", "ff7a2a", 0, 0.9, 1)

# 꼭짓점 색 a에 담는 재료 구분. Works.gdshaderinc의 같은 이름과 맞춘다.
MATTE, PAINT, CAST, POLISHED, LIT = 1.0, 0.8, 0.6, 0.4, 0.0
FINISH = {
    **{m.name: PAINT for m in (SHEET, SHEET2, RUSTY, IVORY, HAZARD, OCHRE, PANE, RUST)},
    **{m.name: CAST for m in (IRON, IRON2, DARK, SOOT)},
    **{m.name: POLISHED for m in (BRASS, COPPER, STEEL, GOLD)},
    **{m.name: LIT for m in (GLOW, FIRE)},
}
rng = random.Random(41)


def gear(c, r, h, teeth, m, d=(0, 0, 1), inner=0.72):
    """톱니 테. 배경에서는 이빨 모서리를 깎지 않아 조각 수를 줄인다."""
    ring(c, r * inner, r * 0.9, h, m, d, n=teeth, smooth=False)
    T = Matrix.Translation(c) @ sw.axis(d)
    for i in range(teeth):
        R = T @ Matrix.Rotation(2 * math.pi * i / teeth, 4, "Z")
        box(R @ Vector((r * 0.94, 0, 0)), (r * 0.2, math.pi * r / teeth, h * 0.92), m, R.to_3x3().to_4x4(), 0)


def spoked(c, r, h, teeth, m, d, spokes=5):
    gear(c, r, h, teeth, m, d, 0.74)
    A = sw.axis(d).to_3x3()
    c, n = Vector(c), Vector(d).normalized()
    for i in range(spokes):
        a = 2 * math.pi * i / spokes
        beam(c, c + A @ Vector((math.cos(a), math.sin(a), 0)) * r * 0.78, r * 0.17, h * 0.7, m, 0)
    cyl(c - n * h * 0.7, c + n * h * 0.9, r * 0.26, DARK, n=10, bevel=0)


def coal_pile(c, r, h, n=9):
    """석탄 산. 위에서도 부피가 보이게 꼭대기는 재가 앉아 밝고, 밑단은 검다."""
    lathe(c, [(r, 0), (r * 0.74, h * 0.4)], COAL, n, smooth=False)
    lathe(c, [(r * 0.74, h * 0.4), (r * 0.4, h * 0.8)], SOOT, n, smooth=False)
    lathe(c, [(r * 0.4, h * 0.8), (0, h)], ASH, n, smooth=False)


def piece(name):
    sw.node(name, (0, 0, 0))


def corrugated(c, w, l, yaw=0, tilt=0, m=SHEET, step=0.55, patches=0):
    """골함석 판. 골은 경기 줌에서 끊기지 않게 굵고 드물다. w는 골이 늘어서는 폭, l은 골이 흐르는 길이."""
    R = Matrix.Translation(c) @ rot(yaw, tilt)
    box(R @ Vector((0, 0, 0)), (w, l, 0.12), m, R.to_3x3().to_4x4(), 0)
    n = max(2, round(w / step))
    for i in range(n):
        x = (i + 0.5) / n * w - w / 2
        box(R @ Vector((x, 0, 0.09)), (w / n * 0.42, l, 0.1), m, R.to_3x3().to_4x4(), 0)
    for _ in range(patches):
        x, y = rng.uniform(-0.38, 0.38) * w, rng.uniform(-0.3, 0.3) * l
        s = (rng.uniform(0.9, 1.7), rng.uniform(0.8, min(1.6, l * 0.5)), 0.08)
        box(R @ Vector((x, y, 0.15)), s, rng.choice((RUSTY, SHEET2)), R.to_3x3().to_4x4(), 0)


def windows(c, w, h, n, d, lit=0.0):
    """벽에 난 창 n개. d는 벽이 보는 방향(±x 또는 ±y)."""
    d = Vector(d)
    side = Vector((-d.y, d.x, 0))
    for i in range(n):
        p = Vector(c) + side * ((i + 0.5) / n - 0.5) * w
        size = lambda a, t, z: (abs(side.x) * a + abs(d.x) * t, abs(side.y) * a + abs(d.y) * t, z)
        box(p, size(w / n * 0.62, 0.1, h), DARK, None, 0)
        box(p + d * 0.05, size(w / n * 0.46, 0.06, h * 0.8), GLOW if rng.random() < lit else PANE, None, 0)


def stack(x, y, z, h, r, m=BRICK, bands=3, n=12):
    """굴뚝. 위로 갈수록 가늘고 끝은 그을렸으며, 쇠띠가 몸통을 죈다."""
    cyl((x, y, z), (x, y, z + h * 0.78), r, m, r * 0.8, n, 0)
    cyl((x, y, z + h * 0.78), (x, y, z + h), r * 0.8, SOOT, r * 0.74, n, 0)
    lathe((x, y, z + h), [(r * 0.5, -0.5), (r * 0.98, -0.32), (r * 0.98, 0.06), (r * 0.62, 0.06), (r * 0.56, -0.5)], SOOT, n, smooth=False)
    cyl((x, y, z + h - 0.45), (x, y, z + h - 0.4), r * 0.6, COAL, n=n, bevel=0)
    for i in range(bands):
        t = (i + 0.7) / (bands + 0.6) * 0.78
        q = r * (1 - 0.2 * t / 0.78)
        ring((x, y, z + h * t), q * 0.9, q * 1.07, 0.2, IRON, n=n, smooth=False)


def drum(a, b, r, m, straps=3, strap=BRASS, n=16, caps=True):
    """리벳 띠를 두른 가로·세로 압력통."""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    cyl(a, b, r, m, n=n, bevel=0)
    if caps:
        for p, e in ((a, -d), (b, d)):
            lathe(p, [(r, 0), (r * 0.82, r * 0.2), (r * 0.4, r * 0.32), (0, r * 0.35)], m, n, e)
    for i in range(straps):
        p = a.lerp(b, (i + 0.5) / straps)
        cyl(p - d * 0.09, p + d * 0.09, r * 1.06, strap, n=n, bevel=0)


def lattice(a, b, w, m=IRON, legs=0.14, step=1.3):
    """네 기둥 철골. a에서 b로 뻗고 폭은 w."""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    u = d.orthogonal().normalized()
    if abs(d.z) > 0.9:
        u = Vector((1, 0, 0))
    v = d.cross(u).normalized()
    k = [(u * i + v * j) * w / 2 for i, j in ((1, 1), (-1, 1), (-1, -1), (1, -1))]
    for q in k:
        beam(a + q, b + q, legs, legs, m, 0)
    n = max(1, round((b - a).length / step))
    for i in range(n):
        p, q = a.lerp(b, i / n), a.lerp(b, (i + 1) / n)
        for s in range(4):
            A, B = k[s], k[(s + 1) % 4]
            beam(p + (A if i % 2 else B), q + (B if i % 2 else A), legs * 0.7, legs * 0.7, m, 0)


def pipe_run(points, r, m, bands=True):
    tube(curve(points, 5) if len(points) > 2 else points, r, m, 8)
    if bands:
        for a, b in zip(points, points[1:]):
            a, b = Vector(a), Vector(b)
            flange(a.lerp(b, 0.5), b - a, r * 1.35, IRON)


def fan(c, r, d=(0, 0, 1), blades=6, m=IVORY):
    """지붕 환풍기. 위에서 큰 날개가 보인다."""
    c = Vector(c)
    ring(c, r * 0.88, r * 1.06, 0.5, IRON, d, 16, smooth=False)
    cyl(c - Vector(d) * 0.22, c - Vector(d) * 0.18, r * 0.9, COAL, n=16, bevel=0)
    A = sw.axis(d)
    for i in range(blades):
        a = 2 * math.pi * i / blades
        R = A @ Matrix.Rotation(a, 4, "Z")
        box(c + R @ Vector((r * 0.5, 0, 0)), (r * 0.72, r * 0.3, 0.06), m, R.to_3x3().to_4x4() @ rot(0, 0.45), 0)
    cyl(c - Vector(d) * 0.1, c + Vector(d) * 0.16, r * 0.2, BRASS, n=10, bevel=0)


# ── 바깥 구역의 공장 건물 ──


def saw_hall():
    """톱니 지붕 공장. 북쪽을 보는 유리 면에 군데군데 불이 켜졌다."""
    piece("SawHall")
    w, l, h = 15.0, 9.0, 3.0
    box((0, 0, h / 2), (w, l, h), BRICK, None, 0)
    box((0, 0, 0.25), (w + 0.4, l + 0.4, 0.5), CONCRETE, None, 0)
    for s in (-1, 1):
        for i in range(6):
            box((-w / 2 + (i + 0.5) * w / 6 + w / 12, s * l / 2, h / 2), (0.5, 0.35, h), BRICK2, None, 0)
        windows((0, s * (l / 2 + 0.02), 1.7), w - 1.5, 1.4, 6, (0, s, 0), 0.4)
    n = 5
    bay = w / n
    for i in range(n):
        x = -w / 2 + (i + 0.5) * bay
        rise = 1.5
        run = bay * 0.94
        a = math.atan2(rise, run)
        corrugated((x + bay * 0.03, 0, h + rise / 2), l, math.hypot(run, rise), math.pi / 2, a, SHEET if i % 2 else SHEET2, 0.75, 2)
        box((x - run / 2, 0, h + rise / 2), (0.14, l - 0.3, rise), IRON2, None, 0)
        for k in range(4):
            y = -l / 2 + (k + 0.5) * l / 4
            box((x - run / 2 - 0.05, y, h + rise / 2), (0.1, l / 4 * 0.78, rise * 0.72), GLOW if rng.random() < 0.3 else PANE, None, 0)
        box((x, l / 2 - 0.08, h + rise * 0.35), (run, 0.16, rise * 0.7), BRICK2, None, 0)
        box((x, -l / 2 + 0.08, h + rise * 0.35), (run, 0.16, rise * 0.7), BRICK2, None, 0)
    fan((w * 0.2, 1.8, h + 1.45), 0.95)
    pipe_run([(-w / 2 - 0.5, -l / 2 + 0.8, 0.3), (-w / 2 - 0.5, -l / 2 + 0.8, h + 0.4), (-w / 2 - 0.5, l / 2 - 1, h + 0.4), (-w / 2 - 0.5, l / 2 + 0.8, h - 0.6)], 0.26, COPPER)


def shed():
    """긴 압연 공장. 용마루의 열린 솟을지붕 틈으로 화로 불빛이 샌다."""
    piece("RollingShed")
    w, l, h = 7.4, 16.0, 2.7
    box((0, 0, h / 2), (w, l, h), SHEET2, None, 0)
    box((0, 0, 0.4), (w + 0.3, l + 0.3, 0.8), BRICK2, None, 0)
    for s in (-1, 1):
        for i in range(8):
            box((s * w / 2, -l / 2 + (i + 0.5) * l / 8, h / 2), (0.24, 0.34, h), IRON, None, 0)
        windows((s * (w / 2 + 0.02), 0, 1.75), l - 2, 0.9, 7, (s, 0, 0), 0.35)
        corrugated((s * w * 0.27, 0, h + 0.62), l + 0.5, w * 0.54, math.pi / 2 * s, -0.3 * 1, SHEET, 0.8, 3)
    box((0, 0, h + 0.95), (1.9, l - 2.6, 0.7), FIRE, None, 0)
    for i in range(7):
        box((0, -l / 2 + 1.5 + i * (l - 3) / 6, h + 0.98), (2.06, 0.3, 0.86), IRON, None, 0)
    corrugated((0, 0, h + 1.5), l - 2, 2.5, math.pi / 2, 0, RUSTY, 0.8, 0)
    box((0, -l / 2 - 0.05, 1.2), (3.0, 0.2, 2.4), DARK, None, 0)
    box((0, -l / 2 - 0.12, 0.7), (2.0, 0.12, 1.4), FIRE, None, 0)
    for i in range(3):
        fan((-w * 0.29, -4.6 + i * 4.6, h + 0.95), 0.62)


def boiler_house():
    """보일러 셋을 옆으로 눕힌 동력실과 굴뚝 두 대."""
    piece("BoilerHouse")
    box((-3.0, 0, 1.6), (5.2, 9.0, 3.2), BRICK, None, 0)
    box((-3.0, 0, 3.35), (5.6, 9.4, 0.4), CONCRETE, None, 0)
    box((-3.0, 0, 3.6), (4.6, 8.4, 0.2), SOOT, None, 0)
    windows((-3.0, -4.55, 1.8), 4.6, 1.5, 3, (0, -1, 0), 0.7)
    windows((-5.65, 0, 1.8), 8, 1.5, 5, (-1, 0, 0), 0.4)
    box((-3.0, 2.2, 3.95), (2.8, 2.4, 0.7), SHEET2, None, 0)
    for y in (-3.1, 0, 3.1):
        drum((0.2, y, 1.75), (5.6, y, 1.75), 1.25, IRON, 3, BRASS if y else COPPER)
        for x in (1.2, 4.6):
            box((x, y, 0.35), (0.7, 2.3, 0.9), BRICK2, None, 0)
        cyl((3.0, y, 2.9), (3.0, y, 3.7), 0.42, COPPER, n=10, bevel=0)
    pipe_run([(3.0, -4.6, 3.75), (3.0, 4.6, 3.75)], 0.34, COPPER)
    stack(-3.6, -2.6, 3.4, 5.6, 0.85, BRICK, 2)
    stack(-3.6, 0.4, 3.4, 6.2, 0.85, BRICK, 2)


def chimney():
    piece("Chimney")
    box((0, 0, 0.9), (3.6, 3.6, 1.8), BRICK2, None, 0)
    box((0, 0, 1.9), (3.9, 3.9, 0.3), CONCRETE, None, 0)
    stack(0, 0, 1.9, 8.2, 1.25, BRICK, 4, 14)
    for a in (0.6, 2.7, 4.8):
        beam((math.cos(a) * 1.15, math.sin(a) * 1.15, 6.6), (math.cos(a) * 3.6, math.sin(a) * 3.6, 0.1), 0.09, 0.09, IRON, 0)


def gasholder():
    """가스 저장조. 철골 안내 틀 안에서 통이 오르내린다."""
    piece("Gasholder")
    r = 4.4
    cyl((0, 0, 0), (0, 0, 0.7), r * 1.12, CONCRETE, n=24, bevel=0)
    cyl((0, 0, 0.7), (0, 0, 3.6), r, SHEET, n=24, bevel=0)
    lathe((0, 0, 3.6), [(r, 0), (r * 0.7, 0.55), (r * 0.3, 0.85), (0, 0.9)], SHEET2, 24)
    for z in (1.3, 2.4, 3.5):
        ring((0, 0, z), r * 0.95, r * 1.03, 0.16, IRON, n=24, smooth=False)
    for i in range(12):
        a = 2 * math.pi * i / 12
        e = Vector((math.cos(a), math.sin(a), 0))
        beam(e * r * 0.25 + Vector((0, 0, 4.45)), e * r * 0.98 + Vector((0, 0, 3.68)), 0.14, 0.1, IRON, 0)
        if i % 2 == 0:
            beam(e * r * 1.14, e * r * 1.14 + Vector((0, 0, 5.4)), 0.24, 0.24, IRON2, 0)
    for z in (3.3, 5.3):
        ring((0, 0, z), r * 1.11, r * 1.18, 0.2, IRON2, n=24, smooth=False)
    cyl((0, 0, 4.3), (0, 0, 4.8), 0.4, BRASS, n=10, bevel=0)
    pipe_run([(r * 1.1, 0, 0.5), (r * 1.1 + 2.6, 0, 0.5)], 0.32, COPPER)


def blast_furnace():
    """고로. 비스듬한 장입 궤도와 뜨거운 바람을 데우는 통 셋, 발치의 쇳물 홈."""
    piece("BlastFurnace")
    lathe(
        (0, 0, 0),
        [(2.7, 0), (2.7, 0.9), (2.2, 1.5), (2.55, 3.3), (1.75, 6.6), (1.75, 7.2), (1.25, 7.7), (1.25, 8.4), (0.75, 8.8), (0.75, 9.1), (0, 9.1)],
        IRON2, 18, smooth=False,
    )
    for z, r in ((1.0, 2.75), (2.4, 2.45), (3.4, 2.6), (5.0, 2.18), (6.7, 1.85)):
        ring((0, 0, z), r * 0.9, r * 1.04, 0.24, RUST, n=18, smooth=False)
    ring((0, 0, 1.7), 2.6, 3.1, 0.5, COPPER, n=18, smooth=False)
    ring((0, 0, 6.95), 1.6, 2.7, 0.14, IRON, n=12, smooth=False)
    for i in range(6):
        a = 2 * math.pi * i / 6 + 0.3
        cyl((math.cos(a) * 2.9, math.sin(a) * 2.9, 1.6), (math.cos(a) * 2.2, math.sin(a) * 2.2, 0.9), 0.16, COPPER, n=6, bevel=0)
    box((0, -2.7, 0.55), (1.3, 0.7, 0.9), DARK, None, 0)
    box((0, -3.02, 0.5), (0.8, 0.2, 0.6), FIRE, None, 0)
    beam((0, -3.1, 0.12), (0, -7.4, 0.06), 0.7, 0.1, FIRE, 0)
    for s in (-1, 1):
        beam((s * 0.55, -3.1, 0.18), (s * 0.55, -7.4, 0.14), 0.3, 0.3, CONCRETE, 0)
    # 장입 궤도
    a, b = Vector((0, 11.0, 0.3)), Vector((0, 1.0, 8.6))
    for s in (-0.6, 0.6):
        beam(a + Vector((s, 0, 0)), b + Vector((s, 0, 0)), 0.24, 0.42, IRON, 0)
    for i in range(12):
        p = a.lerp(b, (i + 0.5) / 12)
        box(p, (1.5, 0.22, 0.14), TIMBER, None, 0)
    p = a.lerp(b, 0.55)
    box(p + Vector((0, 0, 0.55)), (1.1, 1.4, 0.8), RUSTY, rot(0, -0.69), 0)
    lattice((0, 5.6, 0), (0, 5.6, 4.4), 1.5, IRON2)
    # 열풍로
    for i, x in enumerate((4.6, 7.3, 10.0)):
        cyl((x, 0.4, 0), (x, 0.4, 5.6), 1.12, RUSTY if i == 1 else SHEET2, n=14, bevel=0)
        lathe((x, 0.4, 5.6), [(1.12, 0), (0.95, 0.55), (0.5, 0.92), (0, 1.0)], IRON2, 14)
        for z in (1.6, 3.6, 5.5):
            ring((x, 0.4, z), 1.02, 1.2, 0.18, IRON, n=14, smooth=False)
    pipe_run([(1.6, 0.4, 6.9), (4.6, 0.4, 7.2), (10.0, 0.4, 7.2)], 0.42, COPPER, False)


def gantry():
    """철로 위에 걸친 문형 크레인."""
    piece("Gantry")
    for x in (-5.0, 5.0):
        for y in (-1.5, 1.5):
            beam((x * 1.08, y * 1.25, 0), (x, y * 0.6, 5.0), 0.36, 0.36, IRON, 0)
        beam((x * 1.06, -1.8, 0.8), (x * 1.06, 1.8, 0.8), 0.24, 0.24, IRON2, 0)
        box((x * 1.08, 0, 0.18), (0.6, 4.6, 0.36), DARK, None, 0)
    for y in (-0.95, 0.95):
        box((0, y, 5.2), (12.2, 0.34, 0.8), OCHRE, None, 0)
    # 사다리로 보이지 않게 가로대 대신 지그재그 가새를 댄다.
    for i in range(5):
        x, s = -5.75 + i * 2.3, 1 if i % 2 else -1
        beam((x, -0.95 * s, 5.55), (x + 2.3, 0.95 * s, 5.55), 0.16, 0.14, IRON, 0)
    # 권양기는 가장 바깥 철로 위에 서고, 버킷은 그 화차의 석탄보다 높이 매달린다.
    box((2.5, 0, 5.95), (2.2, 2.5, 1.0), SHEET2, None, 0)
    drum((1.7, -0.9, 6.75), (3.3, -0.9, 6.75), 0.4, IRON, 2)
    for s in (-0.35, 0.35):
        cyl((2.5 + s, 0, 5.2), (2.5 + s, 0, 3.8), 0.06, DARK, n=6, bevel=0)
    lathe((2.5, 0, 2.75), [(0.5, 0), (1.05, 0.6), (1.05, 1.1), (0.9, 1.1), (0.4, 0.3), (0, 0.3)], RUSTY, 10, smooth=False)


def coal_bunker():
    """석탄 벙커와 벨트 갤러리."""
    piece("CoalBunker")
    for x in (-3.9, 3.9):
        box((x, 0, 1.0), (0.5, 9.4, 2.0), CONCRETE, None, 0)
    box((0, 4.5, 1.0), (8.2, 0.5, 2.0), CONCRETE, None, 0)
    for i, (x, y, r) in enumerate(((-1.4, 2.0, 2.8), (1.5, 0.4, 2.7), (-0.8, -1.8, 2.4))):
        lathe((x, y, 0), [(r, 0), (r * 0.72, 0.8), (r * 0.36, 1.65), (0, 2.0)], COAL, 11, smooth=False)
    a, b = Vector((8.5, -6.5, 0.6)), Vector((-0.4, 1.2, 5.6))
    beam(a, b, 1.25, 1.0, RUSTY, 0)
    d = (b - a).normalized()
    up = Vector((0, 0, 1)) - d * d.z
    up.normalize()
    beam(a + up * 0.56, b + up * 0.56, 1.5, 0.14, SHEET, 0)
    for t in (0.35, 0.7):
        p = a.lerp(b, t)
        lattice((p.x, p.y, 0), (p.x, p.y, p.z - 0.4), 1.0, IRON2)
    box(b + Vector((-0.2, 0.2, 0.1)), (1.9, 1.9, 1.7), SHEET2, None, 0)


def water_tower():
    piece("WaterTower")
    for i, j in ((1, 1), (-1, 1), (-1, -1), (1, -1)):
        beam((i * 1.75, j * 1.75, 0), (i * 1.2, j * 1.2, 4.6), 0.26, 0.26, IRON, 0)
    for z, s in ((1.6, 1.56), (3.2, 1.37)):
        for a, b in (((-s, -s), (s, -s)), ((s, -s), (s, s)), ((s, s), (-s, s)), ((-s, s), (-s, -s))):
            beam((*a, z), (*b, z), 0.16, 0.16, IRON2, 0)
    cyl((0, 0, 4.6), (0, 0, 7.4), 2.1, RUSTY, n=16, bevel=0)
    for z in (4.9, 6.0, 7.1):
        ring((0, 0, z), 1.95, 2.2, 0.2, IRON, n=16, smooth=False)
    lathe((0, 0, 7.4), [(2.3, 0), (1.1, 0.8), (0, 1.2)], SHEET2, 16, smooth=False)
    pipe_run([(0, 0, 0.2), (0, 0, 4.6)], 0.3, COPPER)


def pipe_rack():
    """구역 사이를 잇는 배관 선반, 길이 12."""
    piece("PipeRack")
    for x in (-4.5, 0, 4.5):
        for y in (-0.95, 0.95):
            beam((x, y, 0), (x, y, 2.6), 0.2, 0.2, IRON, 0)
        beam((x, -1.2, 2.5), (x, 1.2, 2.5), 0.22, 0.22, IRON, 0)
    for y, r, m in ((-0.72, 0.34, COPPER), (0.05, 0.26, IVORY), (0.72, 0.36, RUST)):
        cyl((-6, y, 2.6 + r), (6, y, 2.6 + r), r, m, n=8, bevel=0)
        for x in (-5.2, -2.2, 2.2, 5.2):
            cyl((x - 0.1, y, 2.6 + r), (x + 0.1, y, 2.6 + r), r * 1.3, IRON, n=8, bevel=0)


def loco():
    """입환 기관차. 앞이 +y."""
    piece("Loco")
    box((0, 0, 0.62), (1.7, 6.0, 0.34), DARK, None, 0)
    drum((0, -0.6, 1.55), (0, 2.6, 1.55), 0.78, IRON, 4)
    box((0, -1.9, 1.75), (1.8, 1.9, 1.9), SOOT, None, 0)
    box((0, -1.95, 2.8), (2.1, 2.3, 0.2), RUST, None, 0)
    cyl((0, 2.1, 2.1), (0, 2.1, 3.1), 0.27, SOOT, 0.36, 10, 0)
    lathe((0, 0.6, 2.25), [(0.4, 0), (0.4, 0.25), (0.2, 0.5), (0, 0.55)], BRASS, 12)
    box((0, 3.05, 0.6), (1.9, 0.24, 0.5), HAZARD, None, 0)
    for s in (-1, 1):
        for y in (-1.9, -0.4, 1.1, 2.4):
            cyl((s * 0.86, y, 0.45), (s * 1.0, y, 0.45), 0.45, IRON2, n=12, bevel=0)
        beam((s * 1.06, -2.1, 0.45), (s * 1.06, 1.3, 0.45), 0.1, 0.16, STEEL, 0)


def wagon():
    """석탄 호퍼 화차."""
    piece("Wagon")
    box((0, 0, 0.62), (1.6, 4.4, 0.3), DARK, None, 0)
    for s in (-1, 1):
        box((s * 0.86, 0, 1.35), (0.14, 4.3, 1.2), RUSTY, rot(0, 0, s * 0.16), 0)
        box((0, s * 2.1, 1.35), (1.7, 0.14, 1.2), RUSTY, None, 0)
        for y in (-1.4, 0, 1.4):
            box((s * 0.98, y, 1.35), (0.14, 0.2, 1.2), IRON, rot(0, 0, s * 0.16), 0)
        for y in (-1.45, 1.45):
            cyl((s * 0.72, y, 0.4), (s * 0.86, y, 0.4), 0.4, IRON2, n=10, bevel=0)
    for y, k in ((-1.1, 0.8), (0.1, 1.0), (1.2, 0.82)):
        lathe((0, y, 1.4), [(0.85, 0), (0.6, 0.35 * k), (0.2, 0.6 * k), (0, 0.66 * k)], COAL, 8, smooth=False)


# ── 성벽 위와 외곽의 기계 (경기장 안에서 가까이 보인다) ──


def derrick_crane():
    """성벽의 증기 기중기. 앞(+y)이 경기장 쪽이며, 팔은 비스듬히 바깥 하늘로 든다."""
    piece("RampartCrane")
    cyl((0, 0, 0), (0, 0, 0.32), 1.25, IRON, n=16)
    gear((0, 0, 0.42), 1.22, 0.24, 18, BRASS)
    box((0, -0.1, 0.78), (1.7, 2.1, 0.45), DARK)
    drum((-0.3, -1.0, 1.55), (-0.3, 0.35, 1.55), 0.52, IRON, 3)
    cyl((-0.3, -0.75, 1.9), (-0.3, -0.75, 3.0), 0.17, SOOT, 0.21, 10)
    box((0.55, -0.55, 1.35), (0.62, 0.9, 0.8), IVORY)
    box((0.55, -0.55, 1.82), (0.78, 1.06, 0.12), RUSTY)
    spoked((0.95, 0.25, 1.2), 0.52, 0.12, 12, BRASS, (1, 0, 0))
    cyl((-0.15, 0.62, 1.2), (0.75, 0.62, 1.2), 0.24, COPPER, n=12)
    foot, tip = Vector((0.1, 0.75, 1.0)), Vector((0.1, 3.0, 4.3))
    for s in (-0.3, 0.3):
        beam(foot + Vector((s, 0, 0)), tip + Vector((s * 0.35, 0, 0)), 0.14, 0.2, HAZARD, 0.02)
    for i in range(6):
        p, q = foot.lerp(tip, i / 6), foot.lerp(tip, (i + 1) / 6)
        a, b = 0.3 * (1 - i / 9), 0.3 * (1 - (i + 1) / 9)
        beam(p + Vector((a if i % 2 else -a, 0, 0)), q + Vector((-b if i % 2 else b, 0, 0)), 0.08, 0.08, IRON, 0)
    cyl(tip + Vector((-0.24, 0, 0)), tip + Vector((0.24, 0, 0)), 0.24, IRON, n=12)
    beam((0.1, -0.9, 2.2), tip, 0.06, 0.06, DARK, 0)
    beam((0.1, -0.9, 0.9), (0.1, -0.9, 2.25), 0.16, 0.16, IRON)
    cyl(tip, tip - Vector((0, 0, 1.7)), 0.045, DARK, n=6, bevel=0)
    box(tip - Vector((0, 0, 1.85)), (0.34, 0.2, 0.36), IRON)
    ring(tip - Vector((0, 0, 2.2)), 0.12, 0.2, 0.1, STEEL, (0, 1, 0), 10)


def accumulator():
    """성벽 위 증기 저장통. x 방향으로 놓이고 압력계와 밸브가 달렸다."""
    piece("RampartDrum")
    drum((-1.35, 0, 0.82), (1.35, 0, 0.82), 0.6, IRON, 4)
    for x in (-0.95, 0.95):
        box((x, 0, 0.18), (0.32, 1.1, 0.4), DARK)
    cyl((0, 0, 1.36), (0, 0, 1.72), 0.2, COPPER, n=10)
    dial((0.55, -0.3, 1.5), 0.24, (0, -0.6, 0.8))
    valve((-0.55, 0, 1.75), 0.26, (0, 0, 1), RUST)
    pipe_run([(0, 0, 1.68), (0.5, 0.1, 1.95), (1.5, 0.15, 1.6), (1.9, 0.15, 0.5), (1.9, 0.15, 0)], 0.13, COPPER, False)


def vent_stack():
    """성벽을 뚫고 나온 쌍둥이 배기관."""
    piece("RampartStack")
    box((0, 0, 0.3), (1.7, 1.0, 0.6), BRICK2)
    for x, h in ((-0.42, 2.3), (0.42, 1.8)):
        cyl((x, 0, 0.5), (x, 0, h), 0.32, SOOT, 0.27, 12)
        for z in (0.9, h - 0.35):
            ring((x, 0, z), 0.24, 0.36, 0.12, BRASS, n=12, smooth=False)
        lathe((x, 0, h), [(0.16, -0.2), (0.38, -0.04), (0.38, 0.1), (0.22, 0.1), (0.18, -0.2)], IRON, 12, smooth=False)
    box((0, -0.52, 0.32), (0.7, 0.1, 0.3), FIRE, None, 0)
    for x in (-0.2, 0, 0.2):
        box((x, -0.58, 0.32), (0.07, 0.06, 0.34), DARK, None, 0)


def fan_house():
    """성벽 위 대형 환풍기."""
    piece("RampartFan")
    box((0, 0, 0.35), (2.0, 1.7, 0.7), SHEET2)
    fan((0, 0, 0.9), 0.78, blades=5)
    box((0, -0.87, 0.35), (1.3, 0.08, 0.36), DARK, None, 0)
    for s in (-1, 1):
        box((s * 0.9, 0, 0.74), (0.12, 1.72, 0.1), HAZARD, None, 0)


def engine_hall():
    """외곽 기계실(10×4). 지붕을 걷어 낸 철골 아래에서 큰 가로 증기기관과 플라이휠이 보인다."""
    piece("EngineHall")
    box((0, 0, 0.1), (9.7, 3.7, 0.2), CONCRETE)
    for i in range(5):
        x = -4.6 + i * 2.3
        for y in (-1.72, 1.72):
            box((x, y, 1.2), (0.22, 0.22, 2.2), IRON)
        beam((x, -1.8, 2.3), (x, 0, 2.95), 0.16, 0.2, IRON, 0.02)
        beam((x, 1.8, 2.3), (x, 0, 2.95), 0.16, 0.2, IRON, 0.02)
    for y, z in ((-1.72, 2.3), (1.72, 2.3), (0, 2.98)):
        beam((-4.7, y, z), (4.7, y, z), 0.16, 0.16, IRON2, 0.02)
    corrugated((-3.45, 0.92, 2.74), 2.3, 2.0, 0, -0.33, RUSTY, 0.6)
    corrugated((3.45, 0.92, 2.74), 2.3, 2.0, 0, -0.33, SHEET, 0.6)
    corrugated((3.45, -0.92, 2.74), 2.3, 2.0, 0, 0.33, SHEET2, 0.6)
    drum((-4.2, 0, 1.15), (-1.3, 0, 1.15), 0.86, IRON, 4)
    box((-4.35, 0, 0.9), (0.4, 1.1, 0.9), DARK)
    box((-4.58, 0, 0.8), (0.1, 0.7, 0.45), FIRE, None, 0)
    cyl((-3.6, 0, 1.9), (-3.6, 0, 4.1), 0.34, SOOT, 0.3, 12)
    lathe((-3.6, 0, 4.1), [(0.2, -0.25), (0.44, -0.05), (0.44, 0.12), (0.26, 0.12), (0.2, -0.25)], BRASS, 12, smooth=False)
    box((0.6, -0.55, 0.55), (2.6, 0.9, 0.7), DARK)
    drum((-0.3, -0.55, 1.15), (1.0, -0.55, 1.15), 0.4, COPPER, 3)
    cyl((1.0, -0.55, 1.15), (2.3, -0.55, 1.15), 0.1, STEEL, n=8)
    spoked((2.5, 0.3, 1.15), 1.25, 0.26, 20, BRASS, (0, 1, 0), 6)
    beam((2.3, -0.55, 1.15), (2.9, -0.2, 1.75), 0.16, 0.2, IRON2)
    pipe_run([(-1.6, 0, 2.0), (-1.0, -0.2, 2.35), (0.2, -0.55, 2.2), (0.3, -0.55, 1.5)], 0.15, COPPER, False)
    coil((4.1, -0.6, 0), 0.42, 0.42, 0.3, 1.5, 4, 0.09, COPPER)
    cyl((4.1, -0.6, 0.2), (4.1, -0.6, 1.7), 0.26, IVORY, n=12)


def dead_boiler():
    """받침대에 얹은 기관차 보일러(6×4)."""
    piece("YardBoiler")
    box((0, 0, 0.1), (5.7, 3.7, 0.2), CONCRETE)
    for x in (-1.7, 0, 1.7):
        box((x, 0, 0.45), (0.45, 1.9, 0.7), BRICK2)
    drum((-2.3, 0, 1.5), (1.5, 0, 1.5), 0.95, IRON, 5)
    box((2.05, 0, 1.35), (1.1, 1.9, 1.7), DARK)
    box((2.63, 0, 1.1), (0.1, 1.0, 0.6), FIRE, None, 0)
    box((2.05, 0, 2.25), (1.3, 2.1, 0.14), RUST)
    cyl((-1.8, 0, 2.3), (-1.8, 0, 3.8), 0.36, SOOT, 0.32, 12)
    lathe((-1.8, 0, 3.8), [(0.22, -0.25), (0.48, -0.05), (0.48, 0.12), (0.28, 0.12), (0.22, -0.25)], BRASS, 12, smooth=False)
    lathe((-0.3, 0, 2.38), [(0.46, 0), (0.46, 0.3), (0.26, 0.58), (0, 0.66)], BRASS, 14)
    valve((0.75, 0, 2.75), 0.3, (0, 0, 1), RUST)
    pipe_run([(-0.3, 0.4, 2.5), (-0.3, 1.2, 2.2), (-0.3, 1.45, 0.8), (-0.3, 1.45, 0.2)], 0.15, COPPER, False)
    lathe((2.2, -1.35, 0.2), [(0.6, 0), (0.42, 0.24), (0.14, 0.42), (0, 0.45)], COAL, 8, smooth=False)


# ── 옹벽에 붙는 부품. 원점은 옹벽 밑동의 땅이고 앞(-y)이 바깥쪽이다. 높이는 WorksDistrict.gd의 옹벽(15.5)에 맞춘다 ──


def wall_pier():
    """옹벽을 받치는 리벳 철골 부벽."""
    piece("WallPier")
    box((0, -0.5, 0.9), (2.6, 2.4, 1.8), CONCRETE, None, 0)
    box((0, -0.2, 7.6), (1.5, 1.0, 12.2), IRON, None, 0)
    for s in (-1, 1):
        box((s * 0.72, -0.66, 7.6), (0.32, 0.34, 12.2), IRON2, None, 0)
    for i in range(5):
        z = 2.6 + i * 2.5
        beam((-0.6, -0.72, z), (0.6, -0.72, z + 2.0), 0.16, 0.14, IRON2, 0)
        box((0, -0.62, z - 0.3), (1.8, 0.5, 0.36), RUSTY if i % 2 else IRON2, None, 0)
    beam((0, -0.6, 11.6), (0, -1.7, 14.0), 0.5, 0.4, IRON2, 0)
    box((0, -0.8, 14.2), (1.9, 2.2, 0.4), DARK, None, 0)


def wall_arch():
    """옹벽 밑의 화구. 벽돌 아치 안에서 불빛이 샌다."""
    piece("WallArch")
    for s in (-1, 1):
        box((s * 1.95, -0.3, 1.9), (0.9, 1.4, 3.8), BRICK, None, 0)
    for i in range(9):
        a = math.pi * (i + 0.5) / 9
        box((math.cos(a) * 1.95, -0.35, 3.8 + math.sin(a) * 1.95), (0.86, 1.5, 0.74), BRICK2 if i % 2 else BRICK, Matrix.Rotation(-a, 4, "Y"), 0)
    box((0, 0.35, 2.5), (3.4, 0.3, 5.0), COAL, None, 0)
    box((0, 0.05, 1.5), (2.4, 0.3, 1.7), FIRE, None, 0)
    for x in (-0.8, 0, 0.8):
        box((x, -0.18, 1.7), (0.16, 0.16, 2.4), DARK, None, 0)
    box((0, -0.18, 2.5), (3.0, 0.2, 0.3), DARK, None, 0)
    box((0, -0.5, 6.5), (5.4, 0.9, 0.5), CONCRETE, None, 0)
    coal_pile((1.0, -1.9, 0), 1.3, 1.05)


def wall_chute():
    """성벽 위에서 화차로 석탄을 쏟는 활송로. 받을 화차가 없을 때 흘린 석탄이 밑에 쌓여 있다."""
    piece("WallChute")
    a, b = Vector((0, 0.2, 13.2)), Vector((0, -4.0, 4.6))
    beam(a, b, 1.7, 0.16, RUSTY, 0)
    d = (b - a).normalized()
    n = Vector((0, d.z, -d.y))
    if n.z < 0:
        n = -n
    for s in (-0.85, 0.85):
        beam(a + n * 0.35 + Vector((s, 0, 0)), b + n * 0.35 + Vector((s, 0, 0)), 0.14, 0.8, SHEET2, 0)
    beam(a + n * 0.16, b.lerp(a, 0.25) + n * 0.16, 1.3, 0.16, COAL, 0)
    box((0, 0.1, 13.6), (2.6, 1.6, 1.5), SHEET, None, 0)
    box((0, -0.75, 13.7), (1.8, 0.14, 0.8), HAZARD, None, 0)
    lattice((0, -2.6, 0), (0, -2.6, 7.0), 1.5, IRON, 0.2, 1.8)
    coal_pile((0, -4.1, 0), 1.6, 1.5)


def wall_pipes():
    """옹벽을 타고 내려오는 배수·증기 본관 세 줄."""
    piece("WallPipes")
    for x, r, m, h in ((-0.95, 0.42, COPPER, 13.4), (0.1, 0.3, IVORY, 12.4), (0.95, 0.36, RUST, 14.0)):
        cyl((x, -0.45, 0.5), (x, -0.45, h), r, m, n=10, bevel=0)
        for z in (1.0, 4.6, 8.2, 11.8):
            cyl((x, -0.45, z), (x, -0.45, z + 0.24), r * 1.32, IRON, n=10, bevel=0)
        cyl((x, -0.45, h - 0.1), (x, 0.6, h - 0.1), r * 1.1, m, n=10, bevel=0)
    for z in (3.2, 6.8, 10.4):
        box((0, -0.1, z), (3.0, 0.3, 0.26), DARK, None, 0)
    valve((-0.95, -1.0, 2.6), 0.55, (0, -1, 0.3), RUST)
    box((0, -0.5, 0.3), (3.2, 1.4, 0.6), CONCRETE, None, 0)


# ── 길가 소품 ──


def lamp():
    """가스등. 옆과 위에서 모두 불꽃이 보이게 황동판 사이에 불빛 덩이를 둔다."""
    piece("Lamp")
    cyl((0, 0, 0), (0, 0, 0.42), 0.34, IRON, 0.26, 10)
    cyl((0, 0, 0.4), (0, 0, 3.5), 0.13, DARK, 0.1, 8)
    ring((0, 0, 1.0), 0.08, 0.19, 0.12, BRASS, n=10, smooth=False)
    beam((0, 0, 3.4), (0.86, 0, 3.4), 0.12, 0.14, DARK, 0.02)
    beam((0.05, 0, 2.7), (0.6, 0, 3.36), 0.08, 0.08, IRON, 0)
    box((0.86, 0, 3.32), (0.46, 0.46, 0.1), BRASS)
    box((0.86, 0, 2.72), (0.5, 0.5, 0.1), BRASS)
    box((0.86, 0, 3.02), (0.38, 0.38, 0.46), GLOW, None, 0)
    for i, j in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
        beam((0.86 + i * 0.22, j * 0.22, 2.72), (0.86 + i * 0.26, j * 0.26, 3.32), 0.07, 0.07, IRON, 0)
    lathe((0.86, 0, 3.36), [(0.36, 0), (0.16, 0.22), (0.16, 0.36), (0, 0.4)], DARK, 8, smooth=False)


def coal_heap():
    piece("CoalHeap")
    coal_pile((0, 0, 0), 1.25, 0.95)
    coal_pile((0.95, 0.55, 0), 0.7, 0.5, 7)
    for i in range(7):
        a = i * 0.9 + 0.3
        r = 1.05 + (i % 3) * 0.22
        box((math.cos(a) * r, math.sin(a) * r, 0.12), (0.3, 0.24, 0.24), SOOT if i % 2 else COAL, rot(a * 2, 0.3), 0.03)
    beam((-0.55, -0.85, 0.05), (-0.1, -0.35, 1.05), 0.08, 0.08, TIMBER2, 0)
    box((-0.03, -0.28, 1.08), (0.36, 0.1, 0.3), STEEL, rot(0.7, 0.4), 0.02)


def crates():
    piece("Crates")
    for x, y, z, s, a in ((0, 0, 0, 1.0, 0.1), (1.12, 0.12, 0, 0.94, -0.15), (0.5, 0.05, 1.0, 0.8, 0.5)):
        R = rot(a)
        p = Vector((x, y, z + s / 2))
        box(p, (s * 0.94, s * 0.94, s * 0.94), TIMBER, R, 0)
        for i in (-1, 1):
            box(p + Vector((0, 0, i * s * 0.42)), (s, s, s * 0.13), IRON, R, 0.02)
        box(p + Vector((0, 0, s * 0.48)), (s * 0.2, s * 0.96, s * 0.08), TIMBER2, R, 0)


def drums():
    piece("Drums")
    for x, y, m in ((0, 0, RUST), (0.84, 0.18, SHEET2), (0.34, 0.8, RUST)):
        cyl((x, y, 0), (x, y, 1.1), 0.39, m, n=12)
        for z in (0.12, 0.55, 1.02):
            ring((x, y, z), 0.34, 0.43, 0.1, IRON, n=12, smooth=False)
    cyl((-0.95, -0.35, 0.4), (-0.6, 0.65, 0.4), 0.39, RUST, n=12)
    cyl((-0.83, -0.02, 0.4), (-0.78, 0.12, 0.4), 0.43, IRON, n=12, bevel=0)
    cyl((-1.15, -0.75, 0.0), (-1.15, -0.75, 0.03), 0.5, COAL, n=10, bevel=0)


def logs():
    piece("Logs")
    for i, (y, z) in enumerate(((-0.56, 0.27), (0, 0.27), (0.56, 0.27), (-0.28, 0.73), (0.28, 0.73), (0, 1.19))):
        d = 0.1 * ((i * 7) % 5 - 2)
        cyl((-1.5 + d, y, z), (1.5 + d, y, z), 0.27, TIMBER2 if i % 2 else TIMBER, n=8, bevel=0)
        cyl((-1.53 + d, y, z), (1.53 + d, y, z), 0.21, CUT, n=8, bevel=0)
    for x in (-0.8, 0.8):
        beam((x, -0.95, 0), (x, -0.8, 0.85), 0.14, 0.14, IRON, 0)
        beam((x, 0.95, 0), (x, 0.8, 0.85), 0.14, 0.14, IRON, 0)


def cart():
    """바퀴가 빠져 주저앉은 석탄 수레."""
    piece("Cart")
    T = rot(0, 0.18, 0.1)
    box((0, 0, 0.72), (2.0, 1.2, 0.72), RUSTY, T)
    for x in (-0.7, 0, 0.7):
        box((x, 0, 0.74), (0.14, 1.28, 0.8), IRON, T, 0.02)
    lathe((0.1, 0, 1.0), [(0.62, 0), (0.4, 0.25), (0, 0.36)], COAL, 8, smooth=False)
    for x, y in ((-0.65, -0.72), (0.65, -0.72), (0.65, 0.72)):
        ring((x, y, 0.42), 0.28, 0.42, 0.12, IRON, (0, 1, 0), 12, smooth=False)
        box((x, y, 0.42), (0.66, 0.08, 0.1), IRON2, None, 0)
        box((x, y, 0.42), (0.1, 0.08, 0.66), IRON2, None, 0)
    ring((-1.35, 1.0, 0.08), 0.28, 0.42, 0.12, IRON, (0, 0.2, 1), 12, smooth=False)


def scrap_gears():
    """갈아 낸 톱니와 보일러 판을 쌓아 둔 고철 더미."""
    piece("ScrapGears")
    spoked((0, 0, 0.18), 0.95, 0.2, 14, IRON2, (0.1, 0.15, 1), 5)
    spoked((0.75, 0.65, 0.42), 0.62, 0.18, 11, BRASS, (-0.35, -0.25, 1), 5)
    spoked((-0.75, 0.55, 0.72), 0.7, 0.18, 12, RUST, (0.8, -0.35, 0.8), 5)
    box((0.3, -0.75, 0.2), (1.3, 0.8, 0.12), RUSTY, rot(0.5, 0.18), 0.02)
    cyl((-1.1, -0.75, 0.18), (0.2, -1.1, 0.24), 0.18, COPPER, n=10)


def pipe_stack():
    """놓지 못한 배관 토막 더미."""
    piece("PipeStack")
    for i, (y, z) in enumerate(((-0.62, 0.32), (0, 0.32), (0.62, 0.32), (-0.31, 0.86), (0.31, 0.86))):
        m = (IRON2, COPPER, IRON2, RUST, IRON2)[i]
        d = 0.12 * ((i * 3) % 4 - 1.5)
        lathe((-1.45 + d, y, z), [(0.22, 0), (0.31, 0), (0.31, 2.9), (0.22, 2.9), (0.22, 0)], m, 10, (1, 0, 0))
        cyl((-1.38 + d, y, z), (-1.3 + d, y, z), 0.23, COAL, n=10, bevel=0)
        cyl((1.3 + d, y, z), (1.38 + d, y, z), 0.23, COAL, n=10, bevel=0)
    for x in (-0.9, 0.9):
        box((x, 0, 0.05), (0.2, 2.1, 0.12), TIMBER, None, 0)


def signal():
    """철로 신호기. 팔에는 진영색과 겹치지 않는 노랑·검정을 쓴다."""
    piece("Signal")
    box((0, 0, 0.15), (0.7, 0.7, 0.3), CONCRETE)
    lattice((0, 0, 0.3), (0, 0, 3.7), 0.32, IRON, 0.1, 0.7)
    beam((0.05, 0, 3.55), (1.35, 0, 3.95), 0.1, 0.3, HAZARD, 0.02)
    beam((0.75, -0.01, 3.77), (1.0, -0.01, 3.85), 0.13, 0.33, DARK, 0)
    box((-0.25, 0, 3.5), (0.34, 0.3, 0.4), BRASS)
    lathe((0, 0, 3.75), [(0.2, 0), (0.1, 0.2), (0, 0.4)], BRASS, 8, smooth=False)
    box((0.32, -0.2, 0.7), (0.4, 0.4, 0.8), DARK)
    beam((0.32, -0.4, 0.9), (0.55, -0.75, 1.45), 0.07, 0.07, STEEL, 0)


def standpipe():
    """길가 급수·증기 밸브대."""
    piece("Standpipe")
    cyl((0, 0, 0), (0, 0, 0.2), 0.55, IRON, n=12)
    cyl((0, 0, 0.2), (0, 0, 1.5), 0.24, COPPER, n=10)
    for z in (0.4, 1.35):
        cyl((0, 0, z), (0, 0, z + 0.14), 0.36, IRON, n=10, bevel=0)
    pipe_run([(0, 0, 1.4), (0.05, 0, 1.95), (0.6, 0, 2.15), (1.05, 0, 1.75), (1.1, 0, 1.2)], 0.17, COPPER, False)
    valve((0, -0.36, 1.0), 0.32, (0, -0.7, 0.7), RUST)
    dial((-0.3, -0.12, 1.75), 0.24, (0, -0.6, 0.8))
    box((-0.75, 0.25, 0.35), (0.6, 0.6, 0.7), DARK)


# ── 중앙 광장의 화물 틀 ──


def ore_cradle():
    """마석을 받친 틀. 병기로 보이지 않게 톱니나 압력통 없이 낮은 콘크리트 받침과 쇠 꺾쇠만 둔다."""
    piece("OreCradle")
    cyl((0, 0, 0), (0, 0, 0.26), 1.5, CONCRETE, 1.42, 8, 0)
    ring((0, 0, 0.26), 1.0, 1.24, 0.12, IRON, n=16, smooth=False)
    for i in range(4):
        a = math.pi / 4 + i * math.pi / 2
        e = Vector((math.cos(a), math.sin(a), 0))
        z = lambda r, h: e * r + Vector((0, 0, h))
        box(z(1.24, 0.32), (0.44, 0.34, 0.2), DARK, rot(a), 0)
        beam(z(1.24, 0.3), z(1.02, 0.95), 0.2, 0.2, IRON, 0)


def boulder(c, r, size, seed, m, tilt=0.0):
    """모난 바윗돌. 면이 스무 개뿐이라 경기 줌에서도 각이 보인다."""
    def shape(bm):
        q = random.Random(seed)
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=r)
        for v in bm.verts:
            v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2])) * q.uniform(0.78, 1.16)
    sw.add(sw.me(shape, "boulder"), m, Matrix.Translation(c) @ rot(seed * 1.7, tilt), 0, False)


def ore():
    """마석. 쪼개진 석영 바위 틈마다 금덩이가 박혀 있다. 검고 붉은 기체 사이에서도 밝은 덩어리 하나로 읽힌다. 원점은 땅이다."""
    piece("Ore")
    for x, y, z, r, size, seed, m, tilt in (
        (-0.24, 0.16, 0.95, 0.98, (0.95, 0.85, 1.15), 5, QUARTZ, 0.25), (0.55, -0.02, 0.72, 0.8, (0.9, 1.0, 1.0), 3, QUARTZ2, -0.3),
        (-0.36, -0.58, 0.5, 0.66, (1.1, 0.85, 0.85), 8, QUARTZ2, 0.2), (0.42, 0.68, 0.5, 0.62, (1.0, 0.9, 0.9), 12, QUARTZ, 0.1),
        (0.42, -0.74, 0.34, 0.48, (1.0, 0.9, 0.9), 15, QUARTZ, 0.4), (-0.98, 0.1, 0.4, 0.5, (0.8, 1.1, 0.9), 21, QUARTZ2, 0.0),
    ):
        boulder((x, y, z), r, size, seed, m, tilt)
    for x, y, z, r, seed in ((0.26, 0.2, 1.42, 0.42, 4), (0.12, -0.5, 1.02, 0.4, 9), (-0.72, -0.3, 0.98, 0.34, 14), (0.98, 0.42, 0.72, 0.34, 17), (0.0, -1.0, 0.46, 0.26, 23)):
        boulder((x, y, z), r, (1.1, 0.95, 0.9), seed, GOLD, 0.3)


for build in (
    saw_hall, shed, boiler_house, chimney, gasholder, blast_furnace, gantry, coal_bunker, water_tower, pipe_rack, loco, wagon,
    derrick_crane, accumulator, vent_stack, fan_house, engine_hall, dead_boiler, wall_pier, wall_arch, wall_chute, wall_pipes,
    lamp, coal_heap, crates, drums, logs, cart, scrap_gears, pipe_stack, signal, standpipe, ore_cradle, ore,
):
    build()


def srgb(M):
    node = M.node_tree.nodes["Principled BSDF"]
    c = node.inputs["Base Color"].default_value
    return [12.92 * x if x <= 0.0031308 else 1.055 * x ** (1 / 2.4) - 0.055 for x in c[:3]]


def export(path):
    sw.PARENT[0] = None
    bpy.context.view_layer.update()
    works = bpy.data.materials.new("works")
    total = 0
    for g in [o for o in bpy.data.objects if o.type == "EMPTY"]:
        parts = [o for o in g.children if o.type == "MESH"]
        for o in parts:
            for mod in o.modifiers:
                if mod.type == "BEVEL":
                    mod.segments = 1
        bpy.ops.object.select_all(action="DESELECT")
        for o in parts:
            o.select_set(True)
        bpy.context.view_layer.objects.active = parts[0]
        bpy.ops.object.convert(target="MESH")
        bpy.ops.object.join()
        o = bpy.context.view_layer.objects.active
        name = g.name
        bpy.data.objects.remove(g)
        o.name = name
        me = o.data
        me.name = o.name
        bpy.context.view_layer.update()
        me.transform(o.matrix_world)
        o.matrix_world = Matrix()
        colors = me.color_attributes.new("Works", "FLOAT_COLOR", "CORNER")
        table = [(*srgb(m), FINISH.get(m.name, MATTE)) for m in me.materials]
        for p in me.polygons:
            for k in p.loop_indices:
                colors.data[k].color = table[p.material_index]
        me.color_attributes.active_color = colors
        me.materials.clear()
        me.materials.append(works)
        for p in me.polygons:
            p.material_index = 0
        me.calc_loop_triangles()
        total += len(me.loop_triangles)
        bpy.context.view_layer.update()
        print(f"KIT {o.name}: {len(me.loop_triangles)} triangles, size {tuple(round(x, 1) for x in o.dimensions)}")
    print("KIT total", total)
    bpy.ops.export_scene.gltf(filepath=path, export_apply=True, export_yup=True, export_texcoords=False)


if __name__ == "__main__":
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    export(sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else os.path.join(root, "maps/models/WorksKit.glb"))

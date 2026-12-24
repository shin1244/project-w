"""2티어 디젤 기체(타설포·벌목기)가 함께 쓰는 얀센 링크 여덟 다리의 부품.

비율은 units/JansenLinkage.cs와 같고, 게임에서는 units/JansenLegs.cs가 하나씩 만든 부품을 늘려 쓴다.
노드 이름과 원점, 아래 상수를 바꾸면 그 파일도 함께 고친다. 두께의 가운데가 x=0이다.
"""

from steam_walker import *  # noqa: F401,F403

CAST = mat("cast", "303236", 0.7, 0.6)
PIN = mat("pin", "74787a", 0.7, 0.55)

O = Vector((0, 0, 0))
X = (1, 0, 0)
# 크랭크 축 높이(이동 모드로 섰을 때), 상체 바닥, 얀센 링크 한 눈금의 크기.
H = 1.396
D = H + 0.5
S = 0.0145
W = 0.34


def plate(corners, m, grow=12):
    """첫 핀이 원점, 둘째 핀이 +y에 있는 세모 주물판. 핀 둘레에 살을 붙인다."""
    c = sum(corners, Vector((0, 0))) / 3
    flat = [(p + (p - c).normalized() * grow) * S for p in corners]
    k = bpy.data.meshes.new("plate")
    faces = [(0, 1, 2), (5, 4, 3)] + [(i, i + 3, (i + 1) % 3 + 3, (i + 1) % 3) for i in range(3)]
    k.from_pydata([(x, p.x, p.y) for x in (-W / 2, W / 2) for p in flat], [], faces)
    b = bmesh.new()
    b.from_mesh(k)
    bmesh.ops.recalc_face_normals(b, faces=b.faces)
    b.to_mesh(k)
    b.free()
    add(k, m, Matrix(), 0.03)


def pin(p, r=0.1):
    p = Vector((0, p[0], p[1])) * S
    cyl(p - Vector((W / 2 + 0.04, 0, 0)), p + Vector((W / 2 + 0.04, 0, 0)), r, PIN, n=8, bevel=0)


def apex(base, a, b, sign):
    """밑변 base에서 두 변의 길이가 a(첫 핀), b(둘째 핀)인 꼭짓점."""
    y = (a * a - b * b + base * base) / (2 * base)
    return Vector((y, sign * math.sqrt(a * a - y * y)))


def plain():
    """작은 이빨까지 모서리를 깎으면 삼각형만 늘어나는 톱니바퀴."""
    for o in PARENT[0].children:
        for m in [m for m in o.modifiers if m.type == "BEVEL"]:
            o.modifiers.remove(m)


def bar(length, w, h, m, x=0.0):
    beam((x, 0, 0), (x, length * S, 0), w, h, m, 0.02)


PARTS = ("UpperPlate", "LowerPlate", "RodJ", "RodK", "RodC", "RodF", "Pad", "CrankFront", "CrankRear")


def jansen_legs(hull):
    """다리와 크랭크 부품을 하나씩 만든다. hull은 위 판과 뒤 막대에 칠할 차체 재질이다."""
    # 고정 핀-위 핀-뒤 핀(D 40.1, E 55.8), 아래 핀-무릎 핀-발(I 49, H 65.7)
    node("UpperPlate", O)
    back = apex(41.5, 40.1, 55.8, -1)
    plate([Vector((0, 0)), Vector((41.5, 0)), back], hull)
    for p in ((0, 0), (41.5, 0), back):
        pin(p)
    node("LowerPlate", O)
    toe = apex(36.7, 49, 65.7, -1)
    plate([Vector((0, 0)), Vector((36.7, 0)), toe * 0.96], CAST)
    for p in ((0, 0), (36.7, 0)):
        pin(p)
    for name, length, w, h, m, x in (
        ("RodJ", 50, 0.15, 0.2, IRON2, 0.08), ("RodK", 61.9, 0.15, 0.2, IRON2, -0.08),
        ("RodC", 39.3, 0.36, 0.22, CAST, 0), ("RodF", 39.4, 0.38, 0.27, hull, 0),
    ):
        node(name, O)
        bar(length, w, h, m, x)
    node("Pad", O)
    cyl(O, Z * 0.24, 0.28, IRON2, 0.2, n=10)
    box((0, 0, -0.02), (0.58, 0.66, 0.2), CAST, bevel=0.05)
    for k in (-1, 1):
        box((0, 0.35 * k, -0.05), (0.44, 0.16, 0.14), IRON2, bevel=0.02)
    # 바깥(+x)으로 뻗은 크랭크: 톱니, 축, 두 다리를 함께 미는 핀(원점에서 +y로 15눈금)
    for name, m in (("CrankFront", BRASS), ("CrankRear", CAST)):
        node(name, O)
        spoked((0.02, 0, 0), 0.36, 0.12, 12, m, X, spokes=4)
        cyl((-0.3, 0, 0), (0.9, 0, 0), 0.12, PIN, n=10)
        cyl((0.02, 15 * S, 0), (0.9, 15 * S, 0), 0.09, STEEL, n=8, bevel=0)
        plain()

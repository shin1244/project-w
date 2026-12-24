#!/usr/bin/env python3
"""
ASH (After-Sales Heavy) 4-legged spider-crane walker GLB generator.

Generates `units/models/AshWalker.glb` directly with embedded PBR textures,
clean UV coordinates, and articulated node hierarchy for both Mobile Mode
(rear-folded upright jib, legs gathered) and Site Mode (4 outrigger legs splayed,
chassis lowered, tall truss crane erected and extended forward).

Usage:
    python3 tools/build_ash_walker.py
"""

from __future__ import annotations

import io
import json
import math
import os
import random
import struct
from typing import Dict, List, Optional, Tuple

from PIL import Image, ImageDraw

Vec3 = Tuple[float, float, float]
Vec2 = Tuple[float, float]


# ---------------------------------------------------------------------------
# Vector & Matrix Math (Right-handed Y-up, -Z forward — glTF / Godot standard)
# ---------------------------------------------------------------------------

def v_add(a: Vec3, b: Vec3) -> Vec3:
    return (a[0] + b[0], a[1] + b[1], a[2] + b[2])


def v_sub(a: Vec3, b: Vec3) -> Vec3:
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def v_scale(a: Vec3, s: float) -> Vec3:
    return (a[0] * s, a[1] * s, a[2] * s)


def v_dot(a: Vec3, b: Vec3) -> float:
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def v_cross(a: Vec3, b: Vec3) -> Vec3:
    return (
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    )


def v_len(a: Vec3) -> float:
    return math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2])


def v_norm(a: Vec3) -> Vec3:
    l = v_len(a)
    if l < 1e-8:
        return (0.0, 1.0, 0.0)
    return (a[0] / l, a[1] / l, a[2] / l)


def mat3_identity() -> Tuple[Vec3, Vec3, Vec3]:
    return ((1.0, 0.0, 0.0), (0.0, 1.0, 0.0), (0.0, 0.0, 1.0))


def mat3_rot_x(rad: float) -> Tuple[Vec3, Vec3, Vec3]:
    c, s = math.cos(rad), math.sin(rad)
    return ((1.0, 0.0, 0.0), (0.0, c, s), (0.0, -s, c))


def mat3_rot_y(rad: float) -> Tuple[Vec3, Vec3, Vec3]:
    c, s = math.cos(rad), math.sin(rad)
    return ((c, 0.0, -s), (0.0, 1.0, 0.0), (s, 0.0, c))


def mat3_rot_z(rad: float) -> Tuple[Vec3, Vec3, Vec3]:
    c, s = math.cos(rad), math.sin(rad)
    return ((c, s, 0.0), (-s, c, 0.0), (0.0, 0.0, 1.0))


def mat3_mul(a: Tuple[Vec3, Vec3, Vec3], b: Tuple[Vec3, Vec3, Vec3]) -> Tuple[Vec3, Vec3, Vec3]:
    cols = []
    for col in b:
        cols.append((
            a[0][0] * col[0] + a[1][0] * col[1] + a[2][0] * col[2],
            a[0][1] * col[0] + a[1][1] * col[1] + a[2][1] * col[2],
            a[0][2] * col[0] + a[1][2] * col[1] + a[2][2] * col[2],
        ))
    return (cols[0], cols[1], cols[2])


def mat3_vec(m: Tuple[Vec3, Vec3, Vec3], v: Vec3) -> Vec3:
    return (
        m[0][0] * v[0] + m[1][0] * v[1] + m[2][0] * v[2],
        m[0][1] * v[0] + m[1][1] * v[1] + m[2][1] * v[2],
        m[0][2] * v[0] + m[1][2] * v[1] + m[2][2] * v[2],
    )


def basis_from_y(axis_y: Vec3) -> Tuple[Vec3, Vec3, Vec3]:
    y = v_norm(axis_y)
    ref = (1.0, 0.0, 0.0) if abs(y[1]) > 0.92 else (0.0, 1.0, 0.0)
    x = v_norm(v_cross(ref, y))
    z = v_cross(x, y)
    return (x, y, z)


def euler_xyz_to_quat(rx: float, ry: float, rz: float) -> Tuple[float, float, float, float]:
    """Convert Euler XYZ radians to glTF quaternion (x, y, z, w)."""
    cx, sx = math.cos(rx * 0.5), math.sin(rx * 0.5)
    cy, sy = math.cos(ry * 0.5), math.sin(ry * 0.5)
    cz, sz = math.cos(rz * 0.5), math.sin(rz * 0.5)
    w = cx * cy * cz + sx * sy * sz
    x = sx * cy * cz - cx * sy * sz
    y = cx * sy * cz + sx * cy * sz
    z = cx * cy * sz - sx * sy * cz
    return (x, y, z, w)


# ---------------------------------------------------------------------------
# Procedural PBR Textures (Embedded PNGs)
# ---------------------------------------------------------------------------

def _value_noise(w: int, h: int, cell: int, seed: int) -> List[List[float]]:
    rng = random.Random(seed)
    gw = max(2, w // cell)
    gh = max(2, h // cell)
    grid = [[rng.random() for _ in range(gw)] for _ in range(gh)]

    def smooth(t: float) -> float:
        return t * t * (3.0 - 2.0 * t)

    out = [[0.0] * w for _ in range(h)]
    for y in range(h):
        fy = (y / h) * gh
        y0 = int(fy) % gh
        y1 = (y0 + 1) % gh
        ty = smooth(fy - int(fy))
        for x in range(w):
            fx = (x / w) * gw
            x0 = int(fx) % gw
            x1 = (x0 + 1) % gw
            tx = smooth(fx - int(fx))
            a = grid[y0][x0] * (1 - tx) + grid[y0][x1] * tx
            b = grid[y1][x0] * (1 - tx) + grid[y1][x1] * tx
            out[y][x] = a * (1 - ty) + b * ty
    return out


def _fbm(w: int, h: int, seed: int) -> List[List[float]]:
    n1 = _value_noise(w, h, 32, seed)
    n2 = _value_noise(w, h, 16, seed + 17)
    n3 = _value_noise(w, h, 8, seed + 43)
    out = [[0.0] * w for _ in range(h)]
    for y in range(h):
        for x in range(w):
            out[y][x] = n1[y][x] * 0.55 + n2[y][x] * 0.30 + n3[y][x] * 0.15
    return out


def _png_bytes(img: Image.Image) -> bytes:
    buf = io.BytesIO()
    img.save(buf, format="PNG", optimize=True)
    return buf.getvalue()


def generate_textures() -> Dict[str, bytes]:
    """Generate clean weathered PBR textures matching Burn Quarter art direction."""
    size = 256
    noise = _fbm(size, size, 101)
    grit = _fbm(size, size, 211)

    # 1. Chipped Ivory Paint (brightest barracks walker tone, subtle dark brown/soot chips—no red clash)
    patina = random.Random(103)
    ivory_img = Image.new("RGB", (size, size))
    iv_px = ivory_img.load()
    for y in range(size):
        for x in range(size):
            n = noise[y][x]
            g = grit[y][x]
            # Base warm ivory (#E2D7B8)
            r, gr, b = 203.0, 205.0, 187.0
            # Subtle grime streaks & chipped dark iron specks (keep <15% area)
            chip = n + 0.19 * g + 0.16 * patina.random() > 0.878
            soot = max(0.0, (n - 0.56) * 1.4)
            shade = 1.0 - 0.18 * soot - 0.08 * (g - 0.5)
            r *= shade
            gr *= shade
            b *= shade
            if chip:
                # Dark weathered iron/brown undertone
                r = r * 0.25 + 110 * 0.75
                gr = gr * 0.25 + 54 * 0.75
                b = b * 0.25 + 26 * 0.75
            iv_px[x, y] = (int(max(0, min(255, r))), int(max(0, min(255, gr))), int(max(0, min(255, b))))

    # 2. Safety Yellow & Black Hazard Stripes (bold diagonal bands for crane boom)
    haz_img = Image.new("RGB", (size, size))
    hz_px = haz_img.load()
    for y in range(size):
        for x in range(size):
            stripe = ((x + y) // 32) % 2 == 0
            n = noise[y][x]
            g = grit[y][x]
            if stripe:
                r, gr, b = 233.0, 180.0, 58.0  # #E9B43A safety yellow
            else:
                r, gr, b = 45.0, 41.0, 37.0    # #2D2925 hazard charcoal
            wear = 0.86 + 0.22 * g - 0.16 * max(0.0, n - 0.55)
            hz_px[x, y] = (
                int(max(0, min(255, r * wear))),
                int(max(0, min(255, gr * wear))),
                int(max(0, min(255, b * wear))),
            )

    # 3. Team Enamel Neutral Texture (multiplied by TeamMaterials AlbedoColor!)
    # Must stay near white (0.78..1.0) so cobalt/crimson stay vibrant while carrying subtle chips/wear.
    team_img = Image.new("RGB", (size, size))
    tm_px = team_img.load()
    for y in range(size):
        for x in range(size):
            n = noise[y][x]
            g = grit[y][x]
            v = 0.94 + 0.08 * (g - 0.5) - 0.22 * max(0.0, n - 0.62)
            if n > 0.76 and g > 0.62:
                v *= 0.62
            c = int(max(130, min(255, v * 255)))
            tm_px[x, y] = (c, c, c)

    # 4. Shared Metal Weathering (grayscale albedo modulation + ORM map)
    metal_img = Image.new("RGB", (size, size))
    orm_img = Image.new("RGB", (size, size))
    mt_px = metal_img.load()
    or_px = orm_img.load()
    for y in range(size):
        for x in range(size):
            n = noise[y][x]
            g = grit[y][x]
            soot = max(0.0, (n - 0.52) * 1.5)
            v = max(0.62, min(1.0, 0.92 + 0.12 * (g - 0.5) - 0.28 * soot))
            c = int(v * 255)
            mt_px[x, y] = (c, c, c)
            # glTF metallicRoughnessTexture: G = roughness (0.48..0.74), B = metallic (0.68..0.92)
            rough = int(max(0.48, min(0.76, 0.52 + 0.20 * soot + 0.06 * g)) * 255)
            metal = int(max(0.62, min(0.95, 0.88 - 0.22 * soot)) * 255)
            ao = int(max(0.75, min(1.0, 0.95 - 0.15 * soot)) * 255)
            or_px[x, y] = (ao, rough, metal)

    return {
        "ivory": _png_bytes(ivory_img),
        "hazard": _png_bytes(haz_img),
        "team": _png_bytes(team_img),
        "metal_albedo": _png_bytes(metal_img),
        "metal_orm": _png_bytes(orm_img),
    }


# ---------------------------------------------------------------------------
# Geometry Builder (Multi-material mesh accumulator per rig part)
# ---------------------------------------------------------------------------

class PartMesh:
    def __init__(self, name: str):
        self.name = name
        self.buckets: Dict[str, Tuple[List[Vec3], List[Vec3], List[Vec2], List[int]]] = {}

    def _bucket(self, mat: str):
        if mat not in self.buckets:
            self.buckets[mat] = ([], [], [], [])
        return self.buckets[mat]

    def add_tri(self, mat: str, p0: Vec3, p1: Vec3, p2: Vec3, n0: Vec3, n1: Vec3, n2: Vec3,
                uv0: Vec2, uv1: Vec2, uv2: Vec2) -> None:
        pos, nrm, uvs, idx = self._bucket(mat)
        base = len(pos)
        pos.extend((p0, p1, p2))
        nrm.extend((n0, n1, n2))
        uvs.extend((uv0, uv1, uv2))
        idx.extend((base, base + 1, base + 2))

    def add_quad(self, mat: str, p0: Vec3, p1: Vec3, p2: Vec3, p3: Vec3,
                 n: Optional[Vec3] = None, uv_scale: float = 0.75) -> None:
        if n is None:
            n = v_norm(v_cross(v_sub(p1, p0), v_sub(p2, p0)))
        # Box-projected UVs based on dominant normal axis
        ax, ay, az = abs(n[0]), abs(n[1]), abs(n[2])

        def proj(p: Vec3) -> Vec2:
            if ax >= ay and ax >= az:
                return (p[2] * uv_scale, p[1] * uv_scale)
            elif ay >= ax and ay >= az:
                return (p[0] * uv_scale, p[2] * uv_scale)
            else:
                return (p[0] * uv_scale, p[1] * uv_scale)

        u0, u1, u2, u3 = proj(p0), proj(p1), proj(p2), proj(p3)
        self.add_tri(mat, p0, p1, p2, n, n, n, u0, u1, u2)
        self.add_tri(mat, p0, p2, p3, n, n, n, u0, u2, u3)

    def box(self, mat: str, center: Vec3, size: Vec3,
            basis: Optional[Tuple[Vec3, Vec3, Vec3]] = None, uv_scale: float = 0.75) -> None:
        if basis is None:
            basis = mat3_identity()
        hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
        corners = [
            (-hx, -hy, -hz), (hx, -hy, -hz), (hx, hy, -hz), (-hx, hy, -hz),
            (-hx, -hy, hz), (hx, -hy, hz), (hx, hy, hz), (-hx, hy, hz),
        ]
        pts = [v_add(center, mat3_vec(basis, c)) for c in corners]
        faces = [
            (4, 5, 6, 7),  # +Z
            (1, 0, 3, 2),  # -Z
            (5, 1, 2, 6),  # +X
            (0, 4, 7, 3),  # -X
            (3, 7, 6, 2),  # +Y
            (0, 1, 5, 4),  # -Y
        ]
        for a, b, c, d in faces:
            self.add_quad(mat, pts[a], pts[b], pts[c], pts[d], uv_scale=uv_scale)

    def chamfered_box(self, mat: str, center: Vec3, bottom_xz: Vec2, top_xz: Vec2, height: float,
                      basis: Optional[Tuple[Vec3, Vec3, Vec3]] = None, bevel: float = 0.06) -> None:
        """Octagonal-profile chamfered prism (reads clean & heavy with crisp highlights)."""
        if basis is None:
            basis = mat3_identity()
        hy = height * 0.5

        def ring(w: float, d: float, y: float) -> List[Vec3]:
            hx, hz = w * 0.5, d * 0.5
            bv = min(bevel, hx * 0.4, hz * 0.4)
            pts2 = [
                (hx - bv, hz), (hx, hz - bv),
                (hx, -hz + bv), (hx - bv, -hz),
                (-hx + bv, -hz), (-hx, -hz + bv),
                (-hx, hz - bv), (-hx + bv, hz),
            ]
            return [v_add(center, mat3_vec(basis, (px, y, pz))) for px, pz in pts2]

        bot = ring(bottom_xz[0], bottom_xz[1], -hy)
        top = ring(top_xz[0], top_xz[1], hy)
        n = len(bot)
        for i in range(n):
            j = (i + 1) % n
            self.add_quad(mat, bot[i], bot[j], top[j], top[i])
        # Caps
        c_top = v_add(center, mat3_vec(basis, (0.0, hy, 0.0)))
        c_bot = v_add(center, mat3_vec(basis, (0.0, -hy, 0.0)))
        nt = v_norm(mat3_vec(basis, (0.0, 1.0, 0.0)))
        nb = v_norm(mat3_vec(basis, (0.0, -1.0, 0.0)))
        for i in range(n):
            j = (i + 1) % n
            self.add_tri(mat, c_top, top[i], top[j], nt, nt, nt, (0.5, 0.5), (0.8, 0.5), (0.5, 0.8))
            self.add_tri(mat, c_bot, bot[j], bot[i], nb, nb, nb, (0.5, 0.5), (0.5, 0.8), (0.8, 0.5))

    def cylinder(self, mat: str, center: Vec3, r_bot: float, r_top: float, height: float,
                 sides: int = 14, basis: Optional[Tuple[Vec3, Vec3, Vec3]] = None) -> None:
        if basis is None:
            basis = mat3_identity()
        hy = height * 0.5
        bot_pts, top_pts, side_nrms = [], [], []
        slope = (r_bot - r_top) / max(height, 1e-4)
        for i in range(sides):
            a = (i / sides) * math.tau
            ca, sa = math.cos(a), math.sin(a)
            bot_pts.append(v_add(center, mat3_vec(basis, (ca * r_bot, -hy, sa * r_bot))))
            top_pts.append(v_add(center, mat3_vec(basis, (ca * r_top, hy, sa * r_top))))
            side_nrms.append(v_norm(mat3_vec(basis, (ca, slope, sa))))
        for i in range(sides):
            j = (i + 1) % sides
            u0, u1 = i / sides, (i + 1) / sides
            self.add_tri(mat, bot_pts[i], top_pts[i], top_pts[j],
                         side_nrms[i], side_nrms[i], side_nrms[j],
                         (u0, 0.0), (u0, 1.0), (u1, 1.0))
            self.add_tri(mat, bot_pts[i], top_pts[j], bot_pts[j],
                         side_nrms[i], side_nrms[j], side_nrms[j],
                         (u0, 0.0), (u1, 1.0), (u1, 0.0))
        c_top = v_add(center, mat3_vec(basis, (0.0, hy, 0.0)))
        c_bot = v_add(center, mat3_vec(basis, (0.0, -hy, 0.0)))
        nt = v_norm(mat3_vec(basis, (0.0, 1.0, 0.0)))
        nb = v_norm(mat3_vec(basis, (0.0, -1.0, 0.0)))
        for i in range(sides):
            j = (i + 1) % sides
            self.add_tri(mat, c_top, top_pts[j], top_pts[i], nt, nt, nt, (0.5, 0.5), (0.8, 0.5), (0.5, 0.8))
            self.add_tri(mat, c_bot, bot_pts[i], bot_pts[j], nb, nb, nb, (0.5, 0.5), (0.5, 0.8), (0.8, 0.5))

    def rod(self, mat: str, a: Vec3, b: Vec3, radius: float, sides: int = 10) -> None:
        diff = v_sub(b, a)
        h = v_len(diff)
        if h < 1e-5:
            return
        mid = v_scale(v_add(a, b), 0.5)
        self.cylinder(mat, mid, radius, radius, h, sides=sides, basis=basis_from_y(diff))

    def beam(self, mat: str, a: Vec3, b: Vec3, w: float, d: float, uv_scale: float = 0.75) -> None:
        diff = v_sub(b, a)
        h = v_len(diff)
        if h < 1e-5:
            return
        mid = v_scale(v_add(a, b), 0.5)
        self.box(mat, mid, (w, h, d), basis=basis_from_y(diff), uv_scale=uv_scale)

    def gear(self, mat: str, center: Vec3, axis: Vec3, radius: float, width: float, teeth: int = 10) -> None:
        basis = basis_from_y(axis)
        self.cylinder(mat, center, radius * 0.84, radius * 0.84, width, sides=12, basis=basis)
        self.cylinder("cast_iron", center, radius * 0.36, radius * 0.36, width * 1.25, sides=10, basis=basis)
        tooth_w = max(0.035, (math.tau * radius / teeth) * 0.42)
        tooth_r = radius * 0.24
        for i in range(teeth):
            a = (i / teeth) * math.tau
            tb = mat3_mul(basis, mat3_rot_y(a))
            tc = v_add(center, mat3_vec(tb, (radius * 0.88, 0.0, 0.0)))
            self.box(mat, tc, (tooth_r, width * 0.88, tooth_w), basis=tb)

    def spoked_gear(self, mat: str, center: Vec3, axis: Vec3, radius: float, width: float,
                    teeth: int = 12, spokes: int = 4) -> None:
        """Chunky spoked brass flywheel-gear whose rotation reads clearly at RTS zoom."""
        basis = basis_from_y(axis)
        self.torus(mat, center, radius * 0.74, width * 0.46, major_seg=14, minor_seg=6, basis=basis)
        self.cylinder("cast_iron", center, radius * 0.28, radius * 0.28, width * 1.15, sides=10, basis=basis)
        self.cylinder("bronze", center, radius * 0.16, radius * 0.16, width * 1.38, sides=8, basis=basis)
        for i in range(spokes):
            a = (i / spokes) * math.tau
            sb = mat3_mul(basis, mat3_rot_y(a))
            sc = v_add(center, mat3_vec(sb, (radius * 0.42, 0.0, 0.0)))
            self.box("cast_iron", sc, (radius * 0.56, width * 0.52, max(0.032, radius * 0.17)), basis=sb)
        tooth_w = max(0.036, (math.tau * radius / teeth) * 0.44)
        tooth_r = radius * 0.24
        for i in range(teeth):
            a = (i / teeth) * math.tau
            tb = mat3_mul(basis, mat3_rot_y(a))
            tc = v_add(center, mat3_vec(tb, (radius * 0.88, 0.0, 0.0)))
            self.box(mat, tc, (tooth_r, width * 0.86, tooth_w), basis=tb)

    def torus(self, mat: str, center: Vec3, major_r: float, minor_r: float,
              major_seg: int = 16, minor_seg: int = 8,
              basis: Optional[Tuple[Vec3, Vec3, Vec3]] = None) -> None:
        if basis is None:
            basis = mat3_identity()
        rings = []
        nrms = []
        for i in range(major_seg):
            u = (i / major_seg) * math.tau
            cu, su = math.cos(u), math.sin(u)
            ring_p, ring_n = [], []
            for j in range(minor_seg):
                v = (j / minor_seg) * math.tau
                cv, sv = math.cos(v), math.sin(v)
                r = major_r + minor_r * cv
                lp = (r * cu, minor_r * sv, r * su)
                ln = (cv * cu, sv, cv * su)
                ring_p.append(v_add(center, mat3_vec(basis, lp)))
                ring_n.append(v_norm(mat3_vec(basis, ln)))
            rings.append(ring_p)
            nrms.append(ring_n)
        for i in range(major_seg):
            ni = (i + 1) % major_seg
            for j in range(minor_seg):
                nj = (j + 1) % minor_seg
                self.add_tri(mat, rings[i][j], rings[ni][nj], rings[ni][j],
                             nrms[i][j], nrms[ni][nj], nrms[ni][j], (0, 0), (1, 1), (1, 0))
                self.add_tri(mat, rings[i][j], rings[i][nj], rings[ni][nj],
                             nrms[i][j], nrms[i][nj], nrms[ni][nj], (0, 0), (0, 1), (1, 1))

    def sphere(self, mat: str, center: Vec3, radius: float, segs: int = 12, rings: int = 8) -> None:
        pts = []
        nrms = []
        for r in range(rings + 1):
            phi = math.pi * (r / rings)
            sp, cp = math.sin(phi), math.cos(phi)
            row_p, row_n = [], []
            for s in range(segs):
                th = math.tau * (s / segs)
                nx, ny, nz = sp * math.cos(th), cp, sp * math.sin(th)
                row_p.append((center[0] + nx * radius, center[1] + ny * radius, center[2] + nz * radius))
                row_n.append((nx, ny, nz))
            pts.append(row_p)
            nrms.append(row_n)
        for r in range(rings):
            for s in range(segs):
                ns = (s + 1) % segs
                if r > 0:
                    self.add_tri(mat, pts[r][s], pts[r][ns], pts[r + 1][s],
                                 nrms[r][s], nrms[r][ns], nrms[r + 1][s], (0, 0), (1, 0), (0, 1))
                if r < rings - 1:
                    self.add_tri(mat, pts[r][ns], pts[r + 1][ns], pts[r + 1][s],
                                 nrms[r][ns], nrms[r + 1][ns], nrms[r + 1][s], (1, 0), (1, 1), (0, 1))


# ---------------------------------------------------------------------------
# Scene Graph & GLB Exporter
# ---------------------------------------------------------------------------

class SceneNode:
    def __init__(self, name: str, pos: Vec3 = (0.0, 0.0, 0.0),
                 rot_deg: Vec3 = (0.0, 0.0, 0.0), mesh: Optional[PartMesh] = None):
        self.name = name
        self.pos = pos
        self.rot_deg = rot_deg
        self.mesh = mesh
        self.children: List[SceneNode] = []

    def add(self, child: SceneNode) -> SceneNode:
        self.children.append(child)
        return child


def export_glb(root_nodes: List[SceneNode], out_path: str) -> None:
    textures = generate_textures()

    bin_buf = bytearray()
    buffer_views = []
    accessors = []
    images = []
    gltf_textures = []
    samplers = [{"magFilter": 9729, "minFilter": 9987, "wrapS": 10497, "wrapT": 10497}]

    def append_bytes(data: bytes, target: Optional[int] = None) -> int:
        while len(bin_buf) % 4 != 0:
            bin_buf.append(0)
        offset = len(bin_buf)
        bin_buf.extend(data)
        bv = {"buffer": 0, "byteOffset": offset, "byteLength": len(data)}
        if target is not None:
            bv["target"] = target
        idx = len(buffer_views)
        buffer_views.append(bv)
        return idx

    tex_idx: Dict[str, int] = {}
    for key, png in textures.items():
        bv = append_bytes(png)
        img_i = len(images)
        images.append({"bufferView": bv, "mimeType": "image/png", "name": f"Ash_{key}"})
        t_i = len(gltf_textures)
        gltf_textures.append({"sampler": 0, "source": img_i})
        tex_idx[key] = t_i

    # Material definitions (roughness >= 0.45 on metals to avoid match-zoom shimmer)
    mat_defs = [
        ("ivory_paint", {
            "pbrMetallicRoughness": {
                "baseColorTexture": {"index": tex_idx["ivory"]},
                "baseColorFactor": [1.0, 1.0, 1.0, 1.0],
                "metallicFactor": 0.08,
                "roughnessFactor": 0.78,
            },
        }),
        ("hazard_stripe", {
            "pbrMetallicRoughness": {
                "baseColorTexture": {"index": tex_idx["hazard"]},
                "baseColorFactor": [1.0, 1.0, 1.0, 1.0],
                "metallicFactor": 0.14,
                "roughnessFactor": 0.68,
            },
        }),
        ("team_enamel", {
            "pbrMetallicRoughness": {
                "baseColorTexture": {"index": tex_idx["team"]},
                "baseColorFactor": [0.039, 0.125, 0.375, 1.0],  # #3F7AD6 Friendly cobalt default
                "metallicFactor": 0.35,
                "roughnessFactor": 0.56,
            },
        }),
        ("cast_iron", {
            "pbrMetallicRoughness": {
                "baseColorTexture": {"index": tex_idx["metal_albedo"]},
                "baseColorFactor": [0.049, 0.042, 0.038, 1.0],
                "metallicRoughnessTexture": {"index": tex_idx["metal_orm"]},
                "metallicFactor": 0.76,
                "roughnessFactor": 0.65,
            },
        }),
        ("steel", {
            "pbrMetallicRoughness": {
                "baseColorTexture": {"index": tex_idx["metal_albedo"]},
                "baseColorFactor": [0.60, 0.63, 0.65, 1.0],
                "metallicRoughnessTexture": {"index": tex_idx["metal_orm"]},
                "metallicFactor": 0.82,
                "roughnessFactor": 0.50,
            },
        }),
        ("brass", {
            "pbrMetallicRoughness": {
                "baseColorTexture": {"index": tex_idx["metal_albedo"]},
                "baseColorFactor": [0.38, 0.183, 0.052, 1.0],
                "metallicRoughnessTexture": {"index": tex_idx["metal_orm"]},
                "metallicFactor": 0.80,
                "roughnessFactor": 0.48,
            },
        }),
        ("bronze", {
            "pbrMetallicRoughness": {
                "baseColorTexture": {"index": tex_idx["metal_albedo"]},
                "baseColorFactor": [0.32, 0.139, 0.064, 1.0],
                "metallicRoughnessTexture": {"index": tex_idx["metal_orm"]},
                "metallicFactor": 0.78,
                "roughnessFactor": 0.54,
            },
        }),
        ("soot", {
            "pbrMetallicRoughness": {
                "baseColorFactor": [0.17, 0.16, 0.15, 1.0],
                "metallicFactor": 0.15,
                "roughnessFactor": 0.84,
            },
        }),
        ("mint_glass", {
            "pbrMetallicRoughness": {
                "baseColorFactor": [0.025, 0.43, 0.28, 1.0],
                "metallicFactor": 0.05,
                "roughnessFactor": 0.25,
            },
            "emissiveFactor": [0.025, 0.62, 0.36],
        }),
        ("amber_beacon", {
            "pbrMetallicRoughness": {
                "baseColorFactor": [1.0, 0.72, 0.25, 1.0],
                "metallicFactor": 0.05,
                "roughnessFactor": 0.25,
            },
            "emissiveFactor": [0.95, 0.62, 0.14],
        }),
        ("furnace_ember", {
            "pbrMetallicRoughness": {
                "baseColorFactor": [1.0, 0.44, 0.14, 1.0],
                "metallicFactor": 0.02,
                "roughnessFactor": 0.35,
            },
            "emissiveFactor": [1.0, 0.48, 0.14],
        }),
        ("pilot_skin", {
            "pbrMetallicRoughness": {
                "baseColorFactor": [0.57, 0.29, 0.16, 1.0],
                "metallicFactor": 0.0,
                "roughnessFactor": 0.85,
            },
        }),
        ("pilot_suit", {
            "pbrMetallicRoughness": {
                "baseColorFactor": [0.21, 0.094, 0.045, 1.0],
                "metallicFactor": 0.0,
                "roughnessFactor": 0.88,
            },
        }),
        ("pilot_hat", {
            "pbrMetallicRoughness": {
                "baseColorFactor": [0.61, 0.32, 0.031, 1.0],
                "metallicFactor": 0.08,
                "roughnessFactor": 0.55,
            },
        }),
    ]
    mat_index = {name: i for i, (name, _) in enumerate(mat_defs)}
    gltf_materials = [{"name": name, **props} for name, props in mat_defs]

    gltf_meshes = []
    gltf_nodes = []

    def add_accessor_vec3(data: List[Vec3], compute_minmax: bool = False) -> int:
        raw = bytearray()
        for x, y, z in data:
            raw.extend(struct.pack("<fff", x, y, z))
        bv = append_bytes(bytes(raw), target=34962)
        acc = {
            "bufferView": bv,
            "componentType": 5126,
            "count": len(data),
            "type": "VEC3",
        }
        if compute_minmax and data:
            acc["min"] = [min(p[0] for p in data), min(p[1] for p in data), min(p[2] for p in data)]
            acc["max"] = [max(p[0] for p in data), max(p[1] for p in data), max(p[2] for p in data)]
        i = len(accessors)
        accessors.append(acc)
        return i

    def add_accessor_vec2(data: List[Vec2]) -> int:
        raw = bytearray()
        for u, v in data:
            raw.extend(struct.pack("<ff", u, v))
        bv = append_bytes(bytes(raw), target=34962)
        acc = {"bufferView": bv, "componentType": 5126, "count": len(data), "type": "VEC2"}
        i = len(accessors)
        accessors.append(acc)
        return i

    def add_accessor_idx(data: List[int]) -> int:
        raw = bytearray()
        for v in data:
            raw.extend(struct.pack("<I", v))
        bv = append_bytes(bytes(raw), target=34963)
        acc = {"bufferView": bv, "componentType": 5125, "count": len(data), "type": "SCALAR"}
        i = len(accessors)
        accessors.append(acc)
        return i

    def build_node(sn: SceneNode) -> int:
        node_dict: Dict[str, object] = {"name": sn.name}
        if sn.pos != (0.0, 0.0, 0.0):
            node_dict["translation"] = [round(sn.pos[0], 5), round(sn.pos[1], 5), round(sn.pos[2], 5)]
        if sn.rot_deg != (0.0, 0.0, 0.0):
            q = euler_xyz_to_quat(
                math.radians(sn.rot_deg[0]),
                math.radians(sn.rot_deg[1]),
                math.radians(sn.rot_deg[2]),
            )
            node_dict["rotation"] = [round(c, 6) for c in q]
        if sn.mesh is not None and sn.mesh.buckets:
            prims = []
            for mname, (pos, nrm, uvs, idx) in sn.mesh.buckets.items():
                if not idx:
                    continue
                prims.append({
                    "attributes": {
                        "POSITION": add_accessor_vec3(pos, compute_minmax=True),
                        "NORMAL": add_accessor_vec3(nrm, compute_minmax=False),
                        "TEXCOORD_0": add_accessor_vec2(uvs),
                    },
                    "indices": add_accessor_idx(idx),
                    "material": mat_index[mname],
                })
            if prims:
                mi = len(gltf_meshes)
                gltf_meshes.append({"name": sn.mesh.name, "primitives": prims})
                node_dict["mesh"] = mi

        ni = len(gltf_nodes)
        gltf_nodes.append(node_dict)
        if sn.children:
            node_dict["children"] = [build_node(c) for c in sn.children]
        return ni

    scene_roots = [build_node(r) for r in root_nodes]

    while len(bin_buf) % 4 != 0:
        bin_buf.append(0)

    gltf = {
        "asset": {"version": "2.0", "generator": "Burn Quarter ASH Walker Builder"},
        "scene": 0,
        "scenes": [{"name": "AshWalker", "nodes": scene_roots}],
        "nodes": gltf_nodes,
        "meshes": gltf_meshes,
        "materials": gltf_materials,
        "textures": gltf_textures,
        "images": images,
        "samplers": samplers,
        "accessors": accessors,
        "bufferViews": buffer_views,
        "buffers": [{"byteLength": len(bin_buf)}],
    }
    json_bytes = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
    while len(json_bytes) % 4 != 0:
        json_bytes += b" "

    total_len = 12 + 8 + len(json_bytes) + 8 + len(bin_buf)
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    with open(out_path, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, total_len))
        f.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
        f.write(json_bytes)
        f.write(struct.pack("<II", len(bin_buf), 0x004E4942))
        f.write(bin_buf)

    tri_count = sum(len(b[3]) // 3 for sn in _iter_nodes(root_nodes) if sn.mesh for b in sn.mesh.buckets.values())
    print(f"Wrote {out_path} ({total_len / 1024:.1f} KB, {len(gltf_nodes)} nodes, {len(gltf_meshes)} meshes, {tri_count} tris)")


def _iter_nodes(nodes: List[SceneNode]):
    for n in nodes:
        yield n
        yield from _iter_nodes(n.children)


# ---------------------------------------------------------------------------
# ASH 4-Legged Spider-Crane Walker Geometry
# ---------------------------------------------------------------------------

# Leg geometry constants (shared with AshAnimation.cs for exact 2-joint IK!)
BODY_MOBILE_Y = 0.96
LEG_HIP_OFFSET_X = 0.42
LEG_HIP_OFFSET_Z = 0.36
LEG_THIGH_LEN = 0.58
LEG_SHIN_LEN = 0.68


def build_truss_section(pm: PartMesh, length: float, width: float, depth: float, bays: int = 4) -> None:
    """Build a chunky yellow/black steel truss column extending along +Y from 0 to length."""
    hw, hd = width * 0.5, depth * 0.5
    post = 0.055  # >= 0.03 art-direction anti-aliasing floor
    # 4 corner chords (hazard striped)
    for sx in (-1, 1):
        for sz in (-1, 1):
            pm.box("hazard_stripe", (sx * hw, length * 0.5, sz * hd), (post, length, post), uv_scale=.72)
    # Cross braces & end collars
    bay_h = length / bays
    for i in range(bays + 1):
        y = i * bay_h
        pm.box("cast_iron", (0.0, y, hd), (width + post, 0.045, 0.045))
        pm.box("cast_iron", (0.0, y, -hd), (width + post, 0.045, 0.045))
        pm.box("cast_iron", (hw, y, 0.0), (0.045, 0.045, depth + post))
        pm.box("cast_iron", (-hw, y, 0.0), (0.045, 0.045, depth + post))
    for i in range(bays):
        y0 = i * bay_h
        y1 = (i + 1) * bay_h
        d = 1 if i % 2 == 0 else -1
        # Diagonal braces on all 4 faces
        pm.beam("hazard_stripe", (-hw * d, y0, hd), (hw * d, y1, hd), 0.042, 0.036, uv_scale=.72)
        pm.beam("hazard_stripe", (hw * d, y0, -hd), (-hw * d, y1, -hd), 0.042, 0.036, uv_scale=.72)
        pm.beam("hazard_stripe", (hw, y0, -hd * d), (hw, y1, hd * d), 0.055, 0.055, uv_scale=.95)
        pm.beam("hazard_stripe", (-hw, y0, hd * d), (-hw, y1, -hd * d), 0.055, 0.055, uv_scale=.95)


def build_leg(name: str, sign_x: int, sign_z: int) -> SceneNode:
    """
    Build one articulated spider-crane leg.
    Thigh and Knee extend along local -Z (matching RammerAnimation LookAt IK convention).
    """
    hip_node = SceneNode(name, pos=(sign_x * LEG_HIP_OFFSET_X, -0.06, sign_z * LEG_HIP_OFFSET_Z))

    # Thigh (0 -> -LEG_THIGH_LEN along -Z)
    tm = PartMesh(f"{name}Thigh")
    ax_x = basis_from_y((1.0, 0.0, 0.0))
    # Hip drum & brass axle
    tm.cylinder("cast_iron", (0.0, 0.0, 0.0), 0.145, 0.145, 0.22, sides=12, basis=ax_x)
    tm.cylinder("brass", (0.0, 0.0, 0.0), 0.095, 0.095, 0.26, sides=10, basis=ax_x)
    # Main upper strut + chipped ivory armor plate
    tm.box("cast_iron", (0.0, 0.0, -LEG_THIGH_LEN * 0.5), (0.22, 0.22, LEG_THIGH_LEN))
    tm.box("ivory_paint", (0.0, 0.04, -LEG_THIGH_LEN * 0.48), (0.245, 0.19, LEG_THIGH_LEN * 0.66))
    # Hydraulic piston on top
    tm.rod("steel", (0.0, 0.13, -0.08), (0.0, 0.11, -LEG_THIGH_LEN + 0.08), 0.038, sides=8)
    tm.rod("bronze", (0.0, 0.13, -0.08), (0.0, 0.12, -LEG_THIGH_LEN * 0.52), 0.056, sides=8)
    thigh_node = SceneNode(f"{name}Thigh", mesh=tm)

    # Knee / Shin (0 -> -LEG_SHIN_LEN along -Z)
    km = PartMesh(f"{name}Knee")
    # Heavy brass/cast-iron knee joint housing
    km.cylinder("cast_iron", (0.0, 0.0, 0.0), 0.17, 0.17, 0.30, sides=12, basis=ax_x)
    km.cylinder("brass", (0.0, 0.0, 0.0), 0.117, 0.117, 0.34, sides=10, basis=ax_x)
    # Shin beam + ivory shin guard + team stripe + hazard ankle band
    km.box("cast_iron", (0.0, 0.0, -LEG_SHIN_LEN * 0.5), (0.21, 0.21, LEG_SHIN_LEN))
    km.box("ivory_paint", (0.0, 0.03, -LEG_SHIN_LEN * 0.46), (0.303, 0.26, LEG_SHIN_LEN * 0.60))
    km.box("team_enamel", (0.0, 0.035, -LEG_SHIN_LEN * 0.34), (0.315, 0.274, 0.104))
    km.box("hazard_stripe", (0.0, 0.035, -LEG_SHIN_LEN * 0.68), (0.314, 0.273, 0.096), uv_scale=2.0)
    km.cylinder("bronze", (0, 0, 0), .078, .078, .374, sides=8, basis=ax_x)
    km.cylinder("brass", (0, 0, -LEG_SHIN_LEN + .045), .071, .071, .33, sides=8, basis=ax_x)
    # Side hydraulic rod
    km.rod("steel", (sign_x * 0.09, -0.07, -0.08), (sign_x * 0.08, -0.05, -LEG_SHIN_LEN + 0.08), 0.034, sides=8)
    knee_node = SceneNode(f"{name}Knee", pos=(0.0, 0.0, -LEG_THIGH_LEN), mesh=km)

    # Footpad (splayed industrial outrigger foot)
    fm = PartMesh(f"{name}Foot")
    fm.cylinder("brass", (0.0, 0.05, 0.0), 0.098, 0.098, 0.32, sides=10, basis=ax_x)
    fm.chamfered_box("cast_iron", (0.0, 0.05, 0.0), (0.413, 0.41), (0.285, 0.28), 0.10, bevel=0.05)
    # Two front stabilizing claws + rear heel
    fm.box("soot", (-0.11, 0.035, -0.17), (0.10, 0.07, 0.14))
    fm.box("soot", (0.11, 0.035, -0.17), (0.10, 0.07, 0.14))
    fm.box("soot", (0.0, 0.035, 0.16), (0.14, 0.07, 0.12))
    foot_node = SceneNode(f"{name}Foot", pos=(0.0, 0.0, -LEG_SHIN_LEN), mesh=fm)

    knee_node.add(foot_node)
    thigh_node.add(knee_node)
    hip_node.add(thigh_node)
    return hip_node


def build_body_mesh() -> PartMesh:
    pm = PartMesh("Body")
    # Lower cast-iron octagonal undercarriage + yellow/black hazard bumper skirt
    pm.chamfered_box("cast_iron", (0.0, -0.08, 0.0), (0.86, 0.78), (0.94, 0.86), 0.24, bevel=0.12)
    pm.box("hazard_stripe", (0.0, -0.13, -0.40), (0.72, 0.11, 0.08), uv_scale=1.8)
    pm.box("hazard_stripe", (0.0, -0.13, 0.40), (0.72, 0.11, 0.08), uv_scale=1.8)

    # Upper chipped-ivory armored hull (brightest silhouette from above!)
    pm.chamfered_box("ivory_paint", (0.0, 0.25, 0.02), (1.01, 0.96), (0.98, 0.87), 0.48, bevel=0.14)
    # Team-colored shoulder plates & rear collar (clearly readable from top-down camera)
    pm.chamfered_box("team_enamel", (0.0, 0.49, 0.04), (0.76, 0.70), (0.64, 0.60), 0.09, bevel=0.10)
    for sx in (-1, 1):
        # Side gearbox bearing housing (spinning spoked gears attach as separate child nodes)
        pm.cylinder("cast_iron", (sx * 0.48, 0.25, 0.04), 0.13, 0.13, 0.10, sides=10,
                    basis=basis_from_y((sx * 1.0, 0.0, 0.0)))
        pm.cylinder("cast_iron", (sx * 0.48, 0.24, -0.16), 0.12, 0.12, 0.16, sides=10,
                    basis=basis_from_y((sx * 1.0, 0.0, 0.0)))
        pm.box("team_enamel", (sx * 0.48, 0.22, -0.22), (0.09, 0.24, 0.18))
        # Copper steam feed pipe from rear boiler into flank gearbox
        pm.rod("bronze", (sx * 0.34, 0.20, 0.44), (sx * 0.49, 0.25, 0.16), 0.036, sides=8)
        # Top-deck gear collar boss (hosts TopGearL / TopGearR)
        pm.cylinder("cast_iron", (sx * 0.38, 0.49, -0.18), 0.085, 0.095, 0.05, sides=10)
        # Structural support struts to front operator basket
        pm.beam("cast_iron", (sx * 0.24, 0.02, -0.34), (sx * 0.24, -0.02, -0.58), 0.08, 0.08)

    # Central brass turntable ring on top deck where CraneTurret mounts
    pm.cylinder("brass", (0.0, 0.50, 0.12), 0.29, 0.26, 0.10, sides=16)
    pm.cylinder("cast_iron", (0.0, 0.55, 0.12), 0.22, 0.22, 0.06, sides=14)

    # Rear external-combustion brass steam boiler drum & glowing coal firebox grate (clears folded crane at Z >= 0.65)
    ax_x = basis_from_y((1.0, 0.0, 0.0))
    pm.cylinder("brass", (0.0, 0.19, 0.44), 0.165, 0.165, 0.64, sides=14, basis=ax_x)
    for bx in (-0.31, 0.31):
        pm.cylinder("cast_iron", (bx, 0.19, 0.44), 0.172, 0.172, 0.06, sides=14, basis=ax_x)
    for bx in (-0.17, 0.17):
        pm.cylinder("bronze", (bx, 0.19, 0.44), 0.174, 0.174, 0.045, sides=14, basis=ax_x)
    # Recessed furnace-orange (#FF8A3D) coal firebox grate on rear boiler face (exposed in Site Mode)
    pm.box("cast_iron", (0.0, 0.16, 0.585), (0.34, 0.20, 0.06))
    pm.box("furnace_ember", (0.0, 0.16, 0.602), (0.27, 0.14, 0.03))
    for gx in (-0.09, -0.03, 0.03, 0.09):
        pm.box("soot", (gx, 0.16, 0.618), (0.022, 0.15, 0.024))
    # Top-deck recessed boiler furnace vent grate between TopGearL/R (always readable from RTS top-down view)
    pm.box("cast_iron", (0.0, 0.505, -0.24), (0.38, 0.05, 0.22))
    pm.box("furnace_ember", (0.0, 0.522, -0.24), (0.30, 0.024, 0.14))
    for gx in (-0.10, -0.033, 0.033, 0.10):
        pm.box("soot", (gx, 0.536, -0.24), (0.022, 0.02, 0.15))
    # Brass steam dome + relief valve on rear-right boiler shoulder
    pm.cylinder("brass", (0.24, 0.37, 0.44), 0.085, 0.095, 0.13, sides=12)
    pm.sphere("brass", (0.24, 0.435, 0.44), 0.085, segs=10, rings=6)

    # Rear-left alchemical mint-teal vapor tank (symmetric Z=0.39 with Overtime tank to clear spinning flank gear)
    tx, ty, tz = -0.50, 0.38, 0.39
    pm.box("cast_iron", (tx, ty - 0.22, tz), (0.30, 0.10, 0.30))
    pm.cylinder("mint_glass", (tx, ty + 0.10, tz), 0.155, 0.155, 0.50, sides=14)
    # Brass cage rings & bars around the glowing tank
    for ry in (-0.12, 0.10, 0.32):
        pm.cylinder("brass", (tx, ty + ry, tz), 0.178, 0.178, 0.045, sides=14)
    for k in range(4):
        a = k * (math.pi * 0.5) + math.pi * 0.25
        pm.rod("cast_iron", (tx + math.cos(a) * 0.165, ty - 0.14, tz + math.sin(a) * 0.165),
               (tx + math.cos(a) * 0.165, ty + 0.34, tz + math.sin(a) * 0.165), 0.024, sides=6)
    pm.cylinder("bronze", (tx, ty + 0.37, tz), 0.12, 0.16, 0.08, sides=12)
    # Pipe from vapor tank into hull + tall riveted brass-banded steam chimney & whistle
    pm.rod("bronze", (tx, ty + 0.36, tz), (-0.16, ty + 0.32, 0.34), 0.042, sides=8)
    pm.cylinder("cast_iron", (0.36, 0.44, 0.43), 0.105, 0.092, 0.14, sides=12)
    pm.cylinder("bronze", (0.36, 0.78, 0.43), 0.068, 0.086, 0.62, sides=12)
    for cy in (0.58, 0.88):
        pm.cylinder("brass", (0.36, cy, 0.43), 0.088, 0.088, 0.055, sides=12)
    pm.cylinder("soot", (0.36, 1.11, 0.43), 0.108, 0.084, 0.09, sides=12)
    # Small brass steam whistle beside chimney
    pm.cylinder("brass", (0.28, 0.86, 0.44), 0.026, 0.026, 0.24, sides=8)
    pm.sphere("brass", (0.28, 0.99, 0.44), 0.032, segs=8, rings=6)
    # Pressure gauge on tank
    pm.cylinder("brass", (tx + 0.10, ty + 0.28, tz - 0.12), 0.068, 0.068, 0.05, sides=12,
                basis=basis_from_y((0.0, 0.0, -1.0)))
    pm.cylinder("ivory_paint", (tx + 0.10, ty + 0.28, tz - 0.145), 0.052, 0.052, 0.02, sides=12,
                basis=basis_from_y((0.0, 0.0, -1.0)))

    return pm


def build_basket_and_pilot() -> SceneNode:
    """Open iron-railed front operator basket with hard-hatted mechanic."""
    bm = PartMesh("Basket")
    # Platform floor & front team plate
    bm.box("cast_iron", (0.0, -0.04, 0.0), (0.56, 0.08, 0.46))
    bm.box("team_enamel", (0.0, 0.05, -0.22), (0.54, 0.14, 0.05))
    # Thick iron safety rails (>= 0.036)
    for sx in (-1, 1):
        bm.rod("soot", (sx * 0.26, 0.0, -0.21), (sx * 0.26, 0.30, -0.21), 0.024, sides=6)
        bm.rod("soot", (sx * 0.26, 0.0, 0.18), (sx * 0.26, 0.30, 0.18), 0.024, sides=6)
        bm.rod("soot", (sx * 0.26, 0.30, -0.21), (sx * 0.26, 0.30, 0.18), 0.024, sides=6)
    bm.rod("soot", (-0.26, 0.30, -0.21), (0.26, 0.30, -0.21), 0.024, sides=6)
    # Control levers
    for sx in (-1, 1):
        bm.rod("steel", (sx * 0.14, 0.02, -0.14), (sx * 0.16, 0.28, -0.16), 0.018, sides=6)
        bm.sphere("brass", (sx * 0.16, 0.30, -0.16), 0.032, segs=8, rings=6)
    # Seat
    bm.box("pilot_suit", (0.0, 0.10, 0.12), (0.34, 0.24, 0.14))

    basket_node = SceneNode("Basket", pos=(0.0, 0.04, -0.67), mesh=bm)

    # Mechanic pilot
    pm = PartMesh("Pilot")
    pm.box("pilot_suit", (0.0, 0.14, 0.02), (0.24, 0.28, 0.16))  # Torso/overalls
    pm.box("ivory_paint", (0.0, 0.20, 0.02), (0.25, 0.12, 0.17))  # Shirt top
    # Arms reaching to levers
    for sx in (-1, 1):
        pm.beam("pilot_suit", (sx * 0.15, 0.24, 0.0), (sx * 0.16, 0.16, -0.16), 0.075, 0.075)
        pm.sphere("pilot_skin", (sx * 0.16, 0.16, -0.18), 0.042, segs=8, rings=6)
    # Head + glowing teal goggles + yellow construction hard hat
    pm.sphere("pilot_skin", (0.0, 0.38, -0.01), 0.105, segs=10, rings=8)
    pm.cylinder("pilot_hat", (0.0, 0.45, -0.01), 0.125, 0.095, 0.11, sides=12)
    pm.cylinder("pilot_hat", (0.0, 0.41, -0.03), 0.14, 0.14, 0.028, sides=12)
    # Goggles
    for sx in (-1, 1):
        pm.cylinder("brass", (sx * 0.045, 0.379, -0.116), 0.036, 0.036, 0.035, sides=8,
                    basis=basis_from_y((0.0, 0.0, -1.0)))
        pm.cylinder("mint_glass", (sx * 0.045, 0.379, -0.134), 0.031, 0.031, 0.022, sides=8,
                    basis=basis_from_y((0.0, 0.0, -1.0)))

    pilot_node = SceneNode("Pilot", pos=(0.0, 0.143, 0.0), mesh=pm)

    # Wrench (kept for QuackDoctorAnimation compatibility)
    wm = PartMesh("Wrench")
    wm.box("steel", (0.0, 0.09, 0.0), (0.035, 0.18, 0.025))
    wm.box("brass", (0.0, 0.19, 0.0), (0.08, 0.06, 0.03))
    pilot_node.add(SceneNode("Wrench", pos=(0.16, 0.18, -0.16), mesh=wm))

    basket_node.add(pilot_node)
    return basket_node


def build_repair_arms() -> Tuple[SceneNode, SceneNode]:
    """Close-range repair torch arm (RightArm) & utility clamp arm (LeftArm)."""
    # RightArm -> Forearm -> Tool -> BeamOrigin (exact path checked by SupportUpdateChecks & HealingBeam!)
    ru = PartMesh("RightArm")
    ru.cylinder("brass", (0.0, 0.0, 0.0), 0.095, 0.095, 0.14, sides=10, basis=basis_from_y((1, 0, 0)))
    ru.box("hazard_stripe", (0.0, -0.02, -0.18), (0.12, 0.12, 0.30), uv_scale=2.0)
    right_arm = SceneNode("RightArm", pos=(-0.44, 0.06, -0.32), mesh=ru)

    rf = PartMesh("Forearm")
    rf.cylinder("cast_iron", (0.0, 0.0, 0.0), 0.08, 0.08, 0.13, sides=10, basis=basis_from_y((1, 0, 0)))
    rf.cylinder("bronze", (0.0, 0.0, -0.22), 0.09, 0.065, 0.36, sides=12, basis=basis_from_y((0, 0, -1)))
    rf.cylinder("brass", (0.0, 0.0, -0.36), 0.085, 0.085, 0.05, sides=12, basis=basis_from_y((0, 0, -1)))
    rf.cylinder("mint_glass", (0.0, 0.0, -0.42), 0.055, 0.045, 0.06, sides=10, basis=basis_from_y((0, 0, -1)))
    forearm = SceneNode("Forearm", pos=(0.0, -0.02, -0.30), mesh=rf)

    tool = SceneNode("Tool", pos=(0.0, 0.0, -0.44))
    beam_origin = SceneNode("BeamOrigin", pos=(0.0, 0.0, -0.02))
    # Tiny spark cluster node (toggled by animation)
    sm = PartMesh("Sparks")
    for a in (0.0, 2.09, 4.18):
        sm.beam("mint_glass", (0.0, 0.0, 0.0), (math.cos(a) * 0.12, math.sin(a) * 0.12, -0.06), 0.028, 0.028)
    beam_origin.add(SceneNode("Sparks", mesh=sm))
    tool.add(beam_origin)
    forearm.add(tool)
    right_arm.add(forearm)

    # LeftArm (compact mechanical wrench/clamp arm)
    lu = PartMesh("LeftArm")
    lu.cylinder("brass", (0.0, 0.0, 0.0), 0.095, 0.095, 0.14, sides=10, basis=basis_from_y((1, 0, 0)))
    lu.box("cast_iron", (0.0, -0.02, -0.22), (0.11, 0.11, 0.34))
    lu.box("steel", (-0.05, -0.02, -0.42), (0.04, 0.09, 0.14))
    lu.box("steel", (0.05, -0.02, -0.42), (0.04, 0.09, 0.14))
    left_arm = SceneNode("LeftArm", pos=(0.44, 0.06, -0.30), mesh=lu)

    return right_arm, left_arm


def build_folding_crane() -> SceneNode:
    """
    Build the deployable truss jib crane mounted on top-back of Body.
    - Mobile Mode: rear-folded mast and upright jib.
    - Site Mode (deployed): CraneMast upright (0 deg), CraneJib extended forward (0 deg), Hook lowered!
    """
    turret_m = PartMesh("CraneTurret")
    turret_m.cylinder("cast_iron", (0.0, 0.05, 0.0), 0.24, 0.22, 0.12, sides=14)
    turret_m.box("cast_iron", (0.0, 0.14, 0.0), (0.34, 0.14, 0.30))
    turret_m.cylinder("brass", (0.0, 0.16, 0.0), 0.11, 0.11, 0.40, sides=10, basis=basis_from_y((1, 0, 0)))
    turret = SceneNode("CraneTurret", pos=(0.0, 0.54, 0.12), mesh=turret_m)

    # Rigid nested stages. Each .47 rail retains .03 overlap at full travel.
    mast = SceneNode("CraneMast", pos=(0.0, 0.16, 0.0))
    for name, width in (("Sleeve", .36), ("Slide", .23), ("Lift", .10)):
        stage = PartMesh(name)
        if name == "Lift":
            stage.box("steel", (0, .235, 0), (.15, .47, .15))
            stage.box("hazard_stripe", (0, .35, 0), (.158, .14, .158))
        else:
            build_truss_section(stage, .47, width, width, bays=2)
        mast.add(SceneNode(name, pos=(0, -.14, 0), mesh=stage))

    # The speaker rides on the pivot, clear of the outer sleeve when retracted.
    head = PartMesh("Headstock")
    head.box("cast_iron", (0, -.01, 0), (.34, .16, .34))
    head.cylinder("brass", (0, 0, 0), .12, .12, .42, sides=12, basis=basis_from_y((1, 0, 0)))
    head.rod("cast_iron", (-.15, -.03, 0), (-.275, -.19, -.05), .035, sides=8)
    axis = basis_from_y((0, -.18, -1))
    head.cylinder("brass", (-.275, -.21, -.15), .045, .125, .21, sides=12, basis=axis)
    head.cylinder("soot", (-.275, -.229, -.254), .098, .098, .012, sides=12, basis=axis)
    mast.add(SceneNode("Headstock", pos=(0, .36, 0), mesh=head))

    # Horizontal Jib Boom (extends forward to -Z = -1.77, counterweight tail to +Z = +0.52)
    jib_m = PartMesh("CraneJib")
    # Forward truss boom (rotated -90 deg X so +Y becomes -Z)
    fwd_len = 1.77
    # Build forward boom along -Z directly
    hw, hh = 0.12, 0.12
    post = 0.062
    for sx in (-1, 1):
        for sy in (-1, 1):
            jib_m.box("hazard_stripe", (sx * hw, sy * hh, -fwd_len * 0.5), (post, post, fwd_len), uv_scale=.72)
    bays = 7
    bay_z = fwd_len / bays
    for i in range(bays + 1):
        z = -i * bay_z
        jib_m.box("cast_iron", (0.0, hh, z), (hw * 2 + post, 0.042, 0.042))
        jib_m.box("cast_iron", (0.0, -hh, z), (hw * 2 + post, 0.042, 0.042))
        jib_m.box("cast_iron", (hw, 0.0, z), (0.042, hh * 2 + post, 0.042))
        jib_m.box("cast_iron", (-hw, 0.0, z), (0.042, hh * 2 + post, 0.042))
    for i in range(bays):
        z0 = -i * bay_z
        z1 = -(i + 1) * bay_z
        d = 1 if i % 2 == 0 else -1
        jib_m.beam("pilot_hat", (hw, -hh * d, z0), (hw, hh * d, z1), 0.055, 0.055, uv_scale=.95)
        jib_m.beam("pilot_hat", (-hw, hh * d, z0), (-hw, -hh * d, z1), 0.055, 0.055, uv_scale=.95)
        jib_m.beam("pilot_hat", (-hw * d, hh, z0), (hw * d, hh, z1), 0.042, 0.036, uv_scale=.72)
    # Tip pulley head + glowing amber warning beacon
    jib_m.box("cast_iron", (0.0, 0.0, -fwd_len - 0.06), (0.28, 0.26, 0.16))
    jib_m.cylinder("steel", (0.0, -0.06, -fwd_len - 0.06), 0.11, 0.11, 0.12, sides=12, basis=basis_from_y((1, 0, 0)))
    jib_m.cylinder("cast_iron", (0.0, 0.16, -fwd_len - 0.04), 0.08, 0.09, 0.06, sides=10)
    jib_m.cylinder("amber_beacon", (0.0, 0.25, -fwd_len - 0.04), 0.075, 0.055, 0.14, sides=12)

    # Rear counterweight arm + BIG TEAM-COLORED COUNTERWEIGHT BLOCK (primary top-down team landmark!)
    jib_m.box("cast_iron", (0.0, 0.0, 0.24), (0.24, 0.18, 0.44))
    jib_m.chamfered_box("team_enamel", (0.0, 0.04, 0.44), (0.602, 0.42), (0.56, 0.39), 0.34, bevel=0.05)
    jib_m.box("brass", (0.0, 0.04, 0.44), (0.48, 0.05, 0.36))
    # Tension cable from counterweight apex to tip
    jib_m.rod("soot", (0.0, 0.24, 0.38), (0.0, 0.18, -fwd_len), 0.022, sides=6)

    # Neutral pose. QuackDoctorAnimation sets the travel and deployed angles.
    jib = SceneNode("CraneJib", pos=(0.0, 0.36, 0.0), rot_deg=(-4.0, 0.0, 0.0), mesh=jib_m)

    # Hanging Hook & Pulley Block (at jib tip; animated to hang vertically and drop in Site Mode)
    hm = PartMesh("Hook")
    cable = PartMesh("Cable")
    cable.rod("soot", (-0.05, 0.0, 0.0), (-0.05, -0.62, 0.0), 0.022, sides=6)
    cable.rod("soot", (0.05, 0.0, 0.0), (0.05, -0.62, 0.0), 0.022, sides=6)
    # Pulley block
    hm.chamfered_box("bronze", (0.0, -0.68, 0.0), (0.18, 0.14), (0.14, 0.12), 0.22, bevel=0.03)
    hm.cylinder("brass", (0.0, -0.68, 0.0), 0.06, 0.06, 0.20, sides=10, basis=basis_from_y((1, 0, 0)))
    # Heavy steel crane hook (curved C-shape from thick segments)
    hm.rod("steel", (0.0, -0.78, 0.0), (0.0, -0.88, 0.0), 0.042, sides=8)
    hm.rod("steel", (0.0, -0.88, 0.0), (0.0, -0.96, -0.09), 0.040, sides=8)
    hm.rod("steel", (0.0, -0.96, -0.09), (0.0, -1.04, -0.04), 0.038, sides=8)
    hm.rod("steel", (0.0, -1.04, -0.04), (0.0, -1.02, 0.07), 0.035, sides=8)
    hm.rod("steel", (0.0, -1.02, 0.07), (0.0, -0.94, 0.09), 0.030, sides=8)
    hook = SceneNode("Hook", pos=(0.0, -0.08, -fwd_len - 0.06), mesh=hm)
    hook.add(SceneNode("CraneBeamOrigin", pos=(0.0, -0.96, 0.0)))

    jib.add(SceneNode("Cable", pos=hook.pos, mesh=cable))
    jib.add(hook)
    mast.add(jib)
    turret.add(mast)

    # Exposed spoked brass crane winch gear on right end of turret axle (spins during deploy & tether)
    wg = PartMesh("WinchGear")
    wg.spoked_gear("brass", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), 0.175, 0.06, teeth=10, spokes=4)
    turret.add(SceneNode("WinchGear", pos=(0.22, 0.16, 0.0), mesh=wg))
    return turret


def build_overtime_pack() -> SceneNode:
    """Permanent back-left gas tank. Keep the original node name."""
    om = PartMesh("Overtime")
    tx, ty, tz = 0.52, 0.38, 0.39
    om.box("cast_iron", (tx, ty - 0.22, tz), (0.28, 0.10, 0.28))
    om.cylinder("mint_glass", (tx, ty + 0.10, tz), 0.135, 0.135, 0.44, sides=12)
    for ry in (-0.10, 0.10, 0.30):
        om.cylinder("brass", (tx, ty + ry, tz), 0.156, 0.156, 0.04, sides=12)
    for dx in (-.1, .1):
        for dz in (-.1, .1):
            om.rod("bronze", (tx+dx,ty-.12,tz+dz), (tx+dx,ty+.32,tz+dz), .019)
    om.cylinder("bronze", (tx,ty+.34,tz), .14, .085, .075)
    om.rod("bronze", (tx,ty+.37,tz), (.31,.68,.4), .036)
    om.cylinder("brass", (tx,ty+.26,tz-.15), .076, .076, .082, basis=basis_from_y((0,0,-1)))
    om.cylinder("ivory_paint", (tx,ty+.26,tz-.2), .057, .057, .03, basis=basis_from_y((0,0,-1)))
    return SceneNode("Overtime", mesh=om)


def build_steam_gears() -> List[SceneNode]:
    """Animated external brass flywheels, top-deck turbine cogs, and chimney mouth marker."""
    nodes: List[SceneNode] = []
    for sx, side in ((-1, "L"), (1, "R")):
        fg = PartMesh(f"SteamGear{side}")
        fg.spoked_gear("brass", (0.0, 0.0, 0.0), (sx * 1.0, 0.0, 0.0), 0.19, 0.072, teeth=12, spokes=4)
        nodes.append(SceneNode(f"SteamGear{side}", pos=(sx * 0.55, 0.25, 0.04), mesh=fg))

        tg = PartMesh(f"TopGear{side}")
        tg.spoked_gear("brass", (0.0, 0.0, 0.0), (0.0, 1.0, 0.0), 0.13, 0.052, teeth=10, spokes=4)
        nodes.append(SceneNode(f"TopGear{side}", pos=(sx * 0.38, 0.525, -0.18), mesh=tg))

    # Chimney mouth marker for QuackDoctorAnimation rising white steam particles
    nodes.append(SceneNode("SteamStack", pos=(0.36, 1.16, 0.43)))
    return nodes


def build_ash_walker() -> List[SceneNode]:
    body = SceneNode("Body", pos=(0.0, BODY_MOBILE_Y, 0.0), mesh=build_body_mesh())

    # 4 Spider-Crane Legs (matching WinchRammer naming: LegFL, LegFR, LegRL, LegRR)
    body.add(build_leg("LegFL", -1, -1))
    body.add(build_leg("LegFR", 1, -1))
    body.add(build_leg("LegRL", -1, 1))
    body.add(build_leg("LegRR", 1, 1))

    # Front Open Operator Basket + Mechanic
    body.add(build_basket_and_pilot())

    # Close-range Repair Torch Arm & Utility Arm
    right_arm, left_arm = build_repair_arms()
    body.add(right_arm)
    body.add(left_arm)

    # Deployable Folding Crane (stowed on back in Mobile Mode, erected tall in Site Mode)
    body.add(build_folding_crane())

    # Permanent gas tank
    body.add(build_overtime_pack())

    # Spinning exposed steampunk flywheels, top-deck turbine gears & chimney steam stack marker
    for gear_node in build_steam_gears():
        body.add(gear_node)

    return [body]


def main() -> None:
    repo_root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    out_path = os.path.join(repo_root, "units", "models", "AshWalker.glb")
    nodes = build_ash_walker()
    export_glb(nodes, out_path)


if __name__ == "__main__":
    main()

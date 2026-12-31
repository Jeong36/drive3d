"""Blender: 사실적인 차량 내부를 만들고 주변광 차폐(AO)를 구워 glb로 내보낸다.
blender -b --python build_cabin.py -- <출력 폴더> [--preview]
--preview는 굽지 않고 차체 틈을 검사한 뒤(LEAK total은 0이어야 한다) 점토 렌더를 저장한다.
좌표는 미터. x 오른쪽, y 앞쪽, z 위쪽. 원점은 차 중심 아래의 땅이다.
"""
import math, os, sys
import bpy, bmesh
from mathutils import Euler, Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:]
out, preview = args[0], "--preview" in args
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
MATS = {}
parts = []


def mat(name):
    if name not in MATS:
        m = MATS[name] = bpy.data.materials.new(name)
        m.use_nodes = True
    return MATS[name]


def add(name, mesh, material, bucket=None):
    o = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(o)
    mesh.materials.clear()
    mesh.materials.append(mat(material))
    for p in mesh.polygons:
        p.use_smooth = True
    mesh.set_sharp_from_angle(angle=math.radians(38))
    (parts if bucket is None else bucket).append(o)
    return o


def bake_modifiers(o):
    dg = bpy.context.evaluated_depsgraph_get()
    dg.update()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    mats = list(o.data.materials)
    o.modifiers.clear()
    o.data = me
    me.materials.clear()
    for m in mats:
        me.materials.append(m)


def rbox(center, size, material, bevel=0.012, rot=(0, 0, 0), taper=1.0, bucket=None):
    """모서리를 둥글린 상자. taper는 윗면의 가로 비율."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        s = taper if v.co.z > 0 else 1
        v.co = Vector((v.co.x * size[0] * s, v.co.y * size[1], v.co.z * size[2]))
    me = bpy.data.meshes.new("rbox")
    bm.to_mesh(me)
    bm.free()
    o = add("rbox", me, material, bucket)
    b = o.modifiers.new("b", "BEVEL")
    b.width, b.segments, b.limit_method = min(bevel, min(size) * 0.49), 4, "NONE"
    b.harden_normals = False
    o.modifiers.new("n", "WEIGHTED_NORMAL")
    bake_modifiers(o)
    o.matrix_world = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4()
    return o


def pillow(center, size, material, rot=(0, 0, 0), e=0.35, bucket=None):
    """초타원체 쿠션. e가 작을수록 상자에 가깝다."""
    me = bpy.data.meshes.new("pillow")
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=2)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=15, use_grid_fill=True)
    p = 2 / e
    for v in bm.verts:
        c = Vector([math.sin(x * math.pi / 4) / math.sin(math.pi / 4) for x in v.co])
        n = sum(abs(x) ** p for x in c) ** (1 / p)
        v.co = Vector(c[i] / n * size[i] / 2 for i in range(3))
    bm.to_mesh(me)
    bm.free()
    o = add("pillow", me, material, bucket)
    o.matrix_world = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4()
    return o


def pipe(points, radius, material, closed=False, smooth=True, bucket=None):
    cu = bpy.data.curves.new("pipe", "CURVE")
    cu.dimensions = "3D"
    cu.bevel_depth, cu.bevel_resolution, cu.resolution_u, cu.use_fill_caps = radius, 3, 6, True
    if smooth:
        sp = cu.splines.new("BEZIER")
        sp.bezier_points.add(len(points) - 1)
        for bp, p in zip(sp.bezier_points, points):
            bp.co = p
            bp.handle_left_type = bp.handle_right_type = "AUTO"
    else:
        sp = cu.splines.new("POLY")
        sp.points.add(len(points) - 1)
        for q, p in zip(sp.points, points):
            q.co = (*p, 1)
    sp.use_cyclic_u = closed
    tmp = bpy.data.objects.new("tmp", cu)
    scene.collection.objects.link(tmp)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(tmp.evaluated_get(dg))
    bpy.data.objects.remove(tmp)
    return add("pipe", me, material, bucket)


def beam(p0, p1, width, depth, material, bevel=0.015):
    """두 점을 잇는 기둥."""
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    o = rbox((0, 0, 0), (width, depth, d.length), material, bevel)
    zaxis = d.normalized()
    xaxis = Vector((1, 0, 0))
    yaxis = zaxis.cross(xaxis).normalized()
    xaxis = yaxis.cross(zaxis)
    o.matrix_world = Matrix.Translation((p0 + p1) / 2) @ Matrix((xaxis, yaxis, zaxis)).transposed().to_4x4()
    return o


def cylinder(center, radius, depth, material, axis="Y", bevel=0.003, bucket=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=32, radius1=radius, radius2=radius, depth=depth)
    me = bpy.data.meshes.new("cyl")
    bm.to_mesh(me)
    bm.free()
    o = add("cyl", me, material, bucket)
    b = o.modifiers.new("b", "BEVEL")
    b.width, b.segments, b.limit_method, b.angle_limit = bevel, 2, "ANGLE", 0.8
    o.modifiers.new("n", "WEIGHTED_NORMAL")
    bake_modifiers(o)
    rot = {"Y": (math.pi / 2, 0, 0), "X": (0, math.pi / 2, 0), "Z": (0, 0, 0)}[axis]
    o.matrix_world = Matrix.Translation(center) @ Euler(rot).to_matrix().to_4x4()
    return o


def fuse(shapes, material, voxel=0.012, smooth=6):
    """여러 덩어리를 하나의 매끈한 표면으로 합친다."""
    with bpy.context.temp_override(active_object=shapes[0], object=shapes[0], selected_objects=shapes, selected_editable_objects=shapes):
        bpy.ops.object.join()
    o = shapes[0]
    o.data.transform(o.matrix_world)
    o.matrix_world = Matrix()
    r = o.modifiers.new("r", "REMESH")
    r.mode, r.voxel_size, r.use_smooth_shade = "VOXEL", voxel, True
    s = o.modifiers.new("s", "SMOOTH")
    s.factor, s.iterations = 0.6, smooth
    bake_modifiers(o)
    o.data.materials.clear()
    o.data.materials.append(mat(material))
    for p in o.data.polygons:
        p.use_smooth = True
        p.material_index = 0
    parts.append(o)
    return o

def smoothstep(a, b, x):
    t = min(max((x - a) / (b - a), 0), 1)
    return t * t * (3 - 2 * t)


def plateau(x, half, soft):
    """|x| < half에서 1, 바깥으로 soft만큼 가며 0."""
    return 1 - smoothstep(half, half + soft, abs(x))


def spline(keys, t):
    """(위치, 값) 목록을 지나는 부드러운 곡선. 값은 수나 튜플."""
    if t <= keys[0][0]:
        return keys[0][1]
    for i in range(len(keys) - 1):
        a, b = keys[i], keys[i + 1]
        if t <= b[0]:
            u = (t - a[0]) / (b[0] - a[0])
            p, q = keys[max(i - 1, 0)], keys[min(i + 2, len(keys) - 1)]

            def one(w, x, y, z):
                m0 = (y - w) / max(b[0] - p[0], 1e-6) * (b[0] - a[0])
                m1 = (z - x) / max(q[0] - a[0], 1e-6) * (b[0] - a[0])
                return (2*u**3 - 3*u*u + 1)*x + (u**3 - 2*u*u + u)*m0 + (3*u*u - 2*u**3)*y + (u**3 - u*u)*m1
            if isinstance(a[1], tuple):
                return tuple(one(*v) for v in zip(p[1], a[1], b[1], q[1]))
            return one(p[1], a[1], b[1], q[1])
    return keys[-1][1]


def path(points, n):
    keys = [(i / (len(points) - 1), tuple(p)) for i, p in enumerate(points)]
    return [Vector(spline(keys, i / (n - 1))) for i in range(n)]


def rrect(w, h, r, k=5):
    """둥근 사각형 단면의 꼭짓점."""
    r = min(r, w * 0.499, h * 0.499)
    pts = []
    for cx, cy, a0 in ((1, 1, 0), (-1, 1, 1), (-1, -1, 2), (1, -1, 3)):
        for i in range(k + 1):
            a = (a0 + i / k) * math.pi / 2
            pts.append((cx * (w / 2 - r) + r * math.cos(a), cy * (h / 2 - r) + r * math.sin(a)))
    return pts


def loft(rings, material, bucket=None, closed=False):
    """같은 점 수의 고리들을 이어 붙인 면."""
    bm = bmesh.new()
    vs = [[bm.verts.new(p) for p in r] for r in rings]
    m = len(rings[0])
    pairs = list(zip(vs, vs[1:])) + ([(vs[-1], vs[0])] if closed else [])
    for a, b in pairs:
        for j in range(m):
            bm.faces.new((a[j], a[(j + 1) % m], b[(j + 1) % m], b[j]))
    if not closed:
        bm.faces.new(vs[0])
        bm.faces.new(vs[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new("loft")
    bm.to_mesh(me)
    bm.free()
    return add("loft", me, material, bucket)


def sweep(points, section, material, up=(0, 0, 1), n=32, bucket=None):
    """경로를 따라 단면을 밀어낸다. section은 단면 점 목록이거나 t를 받는 함수."""
    ps = path(points, n)
    rings = []
    for i, p in enumerate(ps):
        d = (ps[min(i + 1, n - 1)] - ps[max(i - 1, 0)]).normalized()
        u = Vector(up)
        u = (u - d * u.dot(d)).normalized()
        s = d.cross(u)
        sec = section(i / (n - 1)) if callable(section) else section
        rings.append([p + s * a + u * b for a, b in sec])
    return loft(rings, material, bucket)


def patch(fn, nu, nv, material, thickness=0.004, bucket=None):
    """fn(u, v)로 정의한 곡면. u와 v는 0..1. 뒷면을 붙여 닫는다."""
    bm = bmesh.new()
    g = [[bm.verts.new(fn(i / nu, j / nv)) for j in range(nv + 1)] for i in range(nu + 1)]
    for i in range(nu):
        for j in range(nv):
            bm.faces.new((g[i][j], g[i + 1][j], g[i + 1][j + 1], g[i][j + 1]))
    me = bpy.data.meshes.new("patch")
    bm.to_mesh(me)
    bm.free()
    o = add("patch", me, material, bucket)
    s = o.modifiers.new("s", "SOLIDIFY")
    s.thickness, s.offset = thickness, 0
    bake_modifiers(o)
    o.data.set_sharp_from_angle(angle=math.radians(38))
    return o


def seam(points, material="gap", r=0.0022, n=24, closed=False):
    """부품이 나뉘는 틈이나 박음질 선."""
    return pipe(points, r, material, closed=closed)


def place(objects, matrix):
    for o in objects if isinstance(objects, (list, tuple)) else [objects]:
        o.matrix_world = matrix @ o.matrix_world


def frame(origin, up):
    """origin에서 위쪽이 up이고 뒷좌석을 바라보는 면의 좌표계. 로컬 -y가 뒤쪽."""
    z = Vector(up).normalized()
    x = Vector((1, 0, 0))
    y = z.cross(x)
    m = Matrix((x, y, z)).transposed().to_4x4()
    m.translation = Vector(origin)
    return m


DRIVER = -0.37
SILL = 1.27  # 옆창 아랫선
ROOF = 1.86  # 천장 가운데 높이
LIFT = 0.04  # 대시보드와 핸들을 창 아랫선에 맞춰 올린 양
EYE = (0.05, -0.54, 1.58)


def side_x(z):
    """옆면. 창틀 위로 갈수록 안쪽으로 기운다."""
    return 0.755 - 0.10 * smoothstep(SILL - 0.05, ROOF + 0.01, z) - 0.02 * smoothstep(SILL, 0.6, z)


def glass(u, v):
    """앞유리. u는 -1..1, v는 아래 0에서 위 1. 가운데가 앞으로 휘어 있다."""
    half = 0.735 + (0.640 - 0.735) * v
    y = (0.905 + (0.530 - 0.905) * v) - (0.115 - 0.045 * v) * abs(u) ** 2.4
    z = 1.125 + (1.815 - 1.125) * v - 0.022 * v * u * u
    return Vector((u * half, y, z))


def round_loop(corners, radius, k=5):
    """모서리를 둥글린 다각형."""
    pts = []
    for i, c in enumerate(corners):
        c, a, b = Vector(c), Vector(corners[i - 1]), Vector(corners[(i + 1) % len(corners)])
        p, q = c + (a - c).normalized() * radius, c + (b - c).normalized() * radius
        pts += [(p * (1 - t) ** 2 + c * 2 * t * (1 - t) + q * t * t).to_tuple() for t in [j / k for j in range(k + 1)]]
    return pts


WINDOWS = [
    round_loop([(0.655, SILL), (0.400, ROOF - 0.070), (-0.222, ROOF - 0.066), (-0.222, SILL)], 0.045),
    round_loop([(-0.368, SILL), (-0.368, ROOF - 0.066), (-0.960, ROOF - 0.074), (-1.085, SILL)], 0.045),
]


def body_side(s):
    """창 구멍만 뚫린 한 장의 옆판. 필러, 문틀, 지붕 옆선이 모두 이 판 위에 놓이므로 틈이 생기지 않는다."""
    from mathutils.geometry import delaunay_2d_cdt, intersect_point_tri_2d
    front = [glass(1, v) for v in (0, 0.2, 0.4, 0.6, 0.8, 1.0)]
    outer = [(-1.50, 0.48), (0.93, 0.48), (0.93, 1.10)] + [(p.y + 0.012, p.z) for p in front] + [(0.46, ROOF + 0.045), (-1.50, ROOF + 0.045)]
    loops = [outer] + WINDOWS

    def inside(p, loop):
        c = False
        for (y0, z0), (y1, z1) in zip(loop, loop[1:] + loop[:1]):
            if (z0 > p[1]) != (z1 > p[1]) and p[0] < (y1 - y0) * (p[1] - z0) / (z1 - z0) + y0:
                c = not c
        return c

    def solid(p):
        return inside(p, outer) and not any(inside(p, w) for w in WINDOWS)
    verts, edges = [], []
    for loop in loops:
        n = len(verts)
        verts += [Vector(p) for p in loop]
        edges += [(n + i, n + (i + 1) % len(loop)) for i in range(len(loop))]
    verts += [Vector(p) for p in ((-1.48 + i * 0.05, 0.50 + j * 0.05) for i in range(49) for j in range(28)) if solid(p)]
    vs, _, fs, *_ = delaunay_2d_cdt(verts, edges, [], 0, 1e-5)
    fs = [f for f in fs if solid(sum((vs[i] for i in f), Vector((0, 0))) / len(f))]
    bm = bmesh.new()
    lay = [[bm.verts.new((s * (side_x(v.y) + d), v.x, v.y)) for v in vs] for d in (0.012, 0.050)]
    rim = {}
    for f in fs:
        for q in lay:
            bm.faces.new([q[i] for i in f])
        for a, b in zip(f, list(f[1:]) + [f[0]]):
            rim[frozenset((a, b))] = rim.get(frozenset((a, b)), 0) + 1
    for e, n in rim.items():
        if n == 1:
            a, b = e
            bm.faces.new((lay[0][a], lay[0][b], lay[1][b], lay[1][a]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new("side")
    bm.to_mesh(me)
    bm.free()
    add("side", me, "trim")
    # 문과 차체가 나뉘는 선
    for loop, (a, b) in zip(WINDOWS, ((0.030, 0.030), (0.030, 0.030))):
        c = sum((Vector(p) for p in loop), Vector((0, 0))) / len(loop)
        pts = [Vector(p) + (Vector(p) - c).normalized() * 0.034 for p in loop]
        pipe([(s * (side_x(p.y) + 0.0115), p.x, p.y) for p in pts if p.y > SILL + 0.02], 0.0026, "gap", smooth=False)


def sweep_loop(points, size, material, s):
    """창 둘레를 한 바퀴 도는 고무. 단면은 (깊이, 폭)."""
    ps = [Vector(p) for p in points]
    c = sum(ps, Vector()) / len(ps)
    rings = []
    for i, p in enumerate(ps):
        d = (ps[(i + 1) % len(ps)] - ps[i - 1]).normalized()
        n = d.cross(Vector((1, 0, 0))).normalized()
        n = n if n.dot(p - c) > 0 else -n
        rings.append([p + Vector((s * a, 0, 0)) + n * b for a, b in rrect(size[0], size[1], 0.005, 3)])
    loft(rings, material, closed=True)


# ── 차체 바깥 ─────────────────────────────────────────────
def hood(u, v):
    x, y = (u * 2 - 1) * 0.80, 0.97 + v * 1.12
    a = abs(x)
    z = 1.060 - 0.040 * v - 0.075 * v ** 3
    z += 0.022 * plateau(x, 0.30 - 0.05 * v, 0.045) * smoothstep(0, 0.12, v)
    z += 0.016 * math.exp(-((a - 0.68) / 0.055) ** 2) - 0.018 * (a / 0.8) ** 2
    z -= 0.16 * smoothstep(0.73, 0.82, a)
    return Vector((x, y, z))


patch(hood, 72, 30, "paint", 0.006)
for s in (-1, 1):
    seam([hood((s * 0.605 / 0.80 + 1) / 2, v / 8) + Vector((0, 0, 0.004)) for v in range(9)], r=0.0035)
    rbox((s * 0.17, 1.13, 1.078), (0.035, 0.022, 0.012), "rubber", 0.004)
    # 앞 펜더 바깥 면과 사이드미러
    rbox((s * 0.80, 1.5, 0.78), (0.10, 1.2, 0.30), "paint", 0.04)
    c = Vector((s * 0.955, 0.620, 1.345))
    R = Euler((0, 0, -s * 0.16)).to_matrix()
    loft([[c + R @ Vector((a * k, d, b * k + 0.004)) for a, b in rrect(0.205, 0.140, 0.032)]
          for d, k in ((0.085, 0.45), (0.075, 0.68), (0.05, 0.86), (0.015, 0.97), (-0.012, 1.0), (-0.018, 0.985))], "plastic")
    loft([[c + R @ Vector((a, d, b + 0.004)) for a, b in rrect(0.180, 0.115, 0.024)] for d in (-0.0165, -0.0195)], "mirror_glass")
    sweep([(s * 0.765, 0.60, 1.310), (s * 0.82, 0.615, 1.312), (s * 0.88, 0.63, 1.320)], lambda t: rrect(0.055 - 0.015 * t, 0.035, 0.012), "plastic", n=10)

# 카울과 와이퍼
patch(lambda u, v: Vector(((u * 2 - 1) * 0.74, 0.90 + v * 0.10 - 0.10 * abs(u * 2 - 1) ** 2.4, 1.095 - 0.03 * v)), 40, 4, "plastic", 0.006)
for k in range(5):
    seam([(x / 10 * 0.70, 0.925 + k * 0.014 - 0.10 * abs(x / 10) ** 2.4, 1.097 - k * 0.004) for x in range(-10, 11, 2)], r=0.002)
for x0, x1 in ((-0.62, -0.06), (0.02, 0.56)):
    pts = [glass((x0 + (x1 - x0) * t) / 0.735, 0.035 + 0.055 * t) + Vector((0, 0.022, 0.006)) for t in (0, 0.33, 0.66, 1)]
    sweep(pts, rrect(0.008, 0.014, 0.003), "rubber", n=18)
    sweep([(x1 - 0.02, 0.965, 1.10), pts[2] + Vector((0.0, 0.02, 0.012)), pts[1] + Vector((0, 0.012, 0.01))], lambda t: rrect(0.016 - 0.008 * t, 0.010, 0.004), "rubber", n=14)

# 지붕 철판과 문짝 바깥. 빛을 막고 그림자를 만든다.
patch(lambda u, v: Vector(((u * 2 - 1) * 0.72, -1.50 + v * (2.06 - 0.06 * (u * 2 - 1) ** 2), ROOF + 0.060 - 0.03 * (u * 2 - 1) ** 2)), 16, 16, "paint", 0.012)
rbox((0, -0.3, 0.50), (1.56, 2.5, 0.05), "carpet", 0.01)
patch(lambda u, v: Vector(((u * 2 - 1) * 0.76, 0.80 + 0.10 * v, 0.50 + v * 0.60)), 6, 6, "carpet", 0.02)
for s in (-1, 1):
    patch(lambda u, v: Vector((s * (0.80 - 0.02 * v), -1.45 + u * 2.10, 0.45 + v * (SILL - 0.47))), 20, 8, "paint", 0.012)


# ── 천장과 앞유리 둘레 ────────────────────────────────────
def headliner(u, v):
    a, y = u * 2 - 1, -1.42 + v * 1.98
    front = smoothstep(0.80, 1.0, v)
    y -= 0.07 * front * abs(a) ** 2.4
    z = ROOF - 0.012 * a * a - 0.040 * smoothstep(0.78, 1.0, abs(a)) - 0.032 * front ** 2 - 0.03 * smoothstep(0.15, 0.0, v)
    return Vector((a * 0.675, y, z))


patch(headliner, 48, 48, "headliner", 0.006)
seam([headliner(0.5 + x / 20 * 0.96, 0.52) - Vector((0, 0, 0.003)) for x in range(-10, 11)], r=0.002)
# 유리 가장자리의 검은 띠와 고무
for v0, v1 in ((0.0, 0.045), (0.945, 1.0)):
    patch(lambda u, v: glass(u * 2 - 1, v0 + (v1 - v0) * v), 40, 2, "frit", 0.002)
for s in (-1, 1):
    patch(lambda u, v: glass(s * (0.945 + 0.055 * u), v), 2, 24, "frit", 0.002)
sweep([glass(u / 8, 0.985) + Vector((0, -0.045, 0.006)) for u in range(-8, 9)], rrect(0.095, 0.034, 0.014), "trim", n=40)

for s in (-1, 1):
    # A필러에서 천장 옆선까지 하나로 이어지는 내장재
    sweep([glass(s, v) + Vector((-s * 0.014, -0.040, 0)) for v in (0.0, 0.3, 0.6, 0.88)]
          + [Vector((s * x, y, z)) for x, y, z in ((0.652, 0.330, ROOF - 0.044), (0.662, 0.05, ROOF - 0.030), (0.666, -0.40, ROOF - 0.028), (0.662, -0.90, ROOF - 0.034), (0.655, -1.40, ROOF - 0.055))],
          lambda t: rrect(0.070 - 0.018 * smoothstep(0.0, 0.42, t), 0.080 - 0.030 * smoothstep(0.05, 0.45, t), 0.018), "trim", up=(0, 1, 0.55), n=64)
    body_side(s)
    for loop in WINDOWS:
        sweep_loop([(s * (side_x(z) + 0.016), y, z) for y, z in loop], (0.030, 0.016), "rubber", s)
    # 앞문 창 앞쪽 구석의 사이드미러 받침판
    tri = round_loop([(0.660, SILL - 0.01), (0.480, SILL - 0.01), (0.562, SILL + 0.185)], 0.018)
    loft([[Vector((s * (side_x(z) + d), y, z)) for y, z in tri] for d in (0.020, 0.004, 0.000)], "plastic")
    # B필러, 벨트
    sweep([(s * (side_x(z) + 0.004), -0.295 - 0.012 * (z - 1.2), z) for z in (0.55, 0.9, SILL, 1.45, 1.65, ROOF - 0.02)],
          lambda t: rrect(0.050, 0.150 - 0.055 * smoothstep(0.35, 0.65, t), 0.018), "trim", up=(0, 1, 0), n=30)
    top = Vector((s * (side_x(1.64) - 0.035), -0.30, 1.64))
    rbox(top + Vector((s * 0.012, 0, 0.0)), (0.012, 0.035, 0.15), "plastic", 0.005)
    rbox(top, (0.020, 0.060, 0.030), "plastic", 0.008)
    if s > 0:
        sweep([top + Vector((-0.004, 0.0, -0.01)), (0.700, -0.27, 1.32), (0.700, -0.20, 0.80), (0.695, -0.10, 0.58)], rrect(0.0025, 0.046, 0.001), "belt", up=(0, 1, 0), n=20)
    # C/D필러
    sweep([(s * (side_x(z) + 0.0), -1.20 - 0.02 * (z - 1.2), z) for z in (0.55, 0.9, SILL, 1.45, 1.65, ROOF - 0.02)],
          lambda t: rrect(0.055, 0.24 - 0.05 * smoothstep(0.35, 0.65, t), 0.022), "trim", up=(0, 1, 0), n=30)
    # 천장 손잡이
    for yc in ((-0.72,) if s < 0 else (0.02, -0.72)):
        hx = 0.640
        sweep([(s * hx, yc + 0.105, ROOF - 0.037), (s * (hx - 0.012), yc + 0.092, ROOF - 0.067), (s * (hx - 0.020), yc + 0.06, ROOF - 0.084), (s * (hx - 0.022), yc, ROOF - 0.088),
               (s * (hx - 0.020), yc - 0.06, ROOF - 0.084), (s * (hx - 0.012), yc - 0.092, ROOF - 0.067), (s * hx, yc - 0.105, ROOF - 0.037)], rrect(0.022, 0.014, 0.006), "vinyl", n=30)
        for e in (-0.105, 0.105):
            rbox((s * (hx + 0.002), yc + e, ROOF - 0.036), (0.032, 0.042, 0.020), "trim", 0.007)
    # 선바이저: 접힌 두 겹 판과 회전축, 고정 고리
    def visor(u, v, drop=0.0):
        a, y = 0.10 + u * 0.50, 0.335 + v * 0.165
        base = headliner(0.5 + s * a / 1.35, (y + 1.42) / 1.98)
        return Vector((s * a, base.y, base.z - 0.012 - drop))
    ring = rrect(1.0, 1.0, 0.16, 6)
    loft([[visor(p + 0.5, q + 0.5, d) + Vector((s * p * -i, q * -i, 0)) for p, q in ring] for d, i in ((0.0, 0.016), (0.003, 0.004), (0.009, 0.0), (0.015, 0.004), (0.018, 0.016))], "visor")
    seam([visor(0.5 + p * 0.94, 0.5 + q * 0.84, 0.0185) for p, q in ring], "stitch", r=0.0012, closed=True)
    pipe([visor(1.02, 0.86, 0.008), visor(1.09, 0.88, 0.0)], 0.005, "plastic")
    rbox(visor(-0.03, 0.86, 0.006), (0.022, 0.020, 0.022), "plastic", 0.006)

# 룸미러와 천장 콘솔
mc = glass(0, 0.90)
rbox(mc + Vector((0, -0.012, 0)), (0.040, 0.012, 0.055), "plastic", 0.005, rot=(-0.38, 0, 0))
pipe([mc + Vector((0, -0.018, -0.005)), mc + Vector((0, -0.045, -0.022)), mc + Vector((0, -0.062, -0.030))], 0.007, "plastic")
MIRROR = Vector((0, 0.500, 1.722))
mirror_m = Matrix.Translation(MIRROR) @ Euler((0.10, 0, 0.10)).to_matrix().to_4x4()


def mirror_ring(w, h, y):
    return [Vector((a * (1 - 0.10 * (0.5 - b / h)), y, b)) for a, b in rrect(w, h, h * 0.36, 7)]


place(loft([mirror_ring(w, h, y) for w, h, y in ((0.13, 0.030, 0.030), (0.20, 0.052, 0.025), (0.246, 0.068, 0.012), (0.254, 0.072, 0.0), (0.254, 0.072, -0.006), (0.248, 0.066, -0.009))], "plastic"), mirror_m)
place(rbox((0, -0.004, -0.040), (0.024, 0.016, 0.012), "plastic", 0.004), mirror_m)


def overhead(w, l, z):
    return [Vector((a, 0.300 + b, z - 0.020 * (b / 0.17))) for a, b in rrect(w, l, 0.035, 6)]


loft([overhead(w, l, z) for w, l, z in ((0.200, 0.300, ROOF - 0.002), (0.196, 0.296, ROOF - 0.022), (0.184, 0.284, ROOF - 0.030), (0.170, 0.270, ROOF - 0.032))], "trim")
for x in (-0.045, 0.045):
    rbox((x, 0.215, ROOF - 0.025), (0.062, 0.070, 0.010), "lens", 0.004, rot=(-0.12, 0, 0))
rbox((0, 0.145 + 0.02, ROOF - 0.021), (0.05, 0.012, 0.012), "plastic", 0.003)
seam([(x, 0.31 + y, ROOF - 0.0355 - 0.12 * y) for x, y in rrect(0.135, 0.095, 0.02)], closed=True)


# ── 대시보드 ──────────────────────────────────────────────
def dash_point(x, t):
    """앞유리 밑에서 무릎 위까지 내려오는 옆모습. 계기판과 가운데 조작부에서 모양이 바뀐다."""
    b = plateau(x - DRIVER, 0.150, 0.055)
    c = plateau(x, 0.128, 0.020)
    keys = [
        (0.00, (0.915, 1.070)), (0.18, (0.750, 1.098 + 0.018 * b)), (0.34, (0.620 - 0.02 * b, 1.103 + 0.055 * b)),
        (0.42, (0.548 - 0.055 * b, 1.092 + 0.066 * b)), (0.455, (0.530 - 0.060 * b, 1.072 + 0.066 * b)), (0.49, (0.541 - 0.045 * b - 0.012 * c, 1.052 + 0.060 * b)),
        (0.55, (0.566 + 0.010 * b - 0.052 * c, 1.036 + 0.020 * b)), (0.68, (0.556 - 0.062 * c, 0.945)), (0.80, (0.530 - 0.066 * c, 0.850)),
        (0.86, (0.548 - 0.070 * c, 0.810)), (1.00, (0.660 - 0.150 * c, 0.600)),
    ]
    y, z = spline(keys, t)
    y += 0.075 * (abs(x) / 0.735) ** 7 * smoothstep(0.9, 0.3, t)
    y -= 0.115 * abs(x / 0.735) ** 2.4 * smoothstep(0.34, 0.0, t)
    return Vector((x, y, z + LIFT))


def dash(t0, t1, nv, material):
    patch(lambda u, v: dash_point((u * 2 - 1) * 0.735, t0 + (t1 - t0) * v), 120, nv, material, 0.005)


dash(0.0, 0.52, 40, "dash")
dash(0.52, 1.0, 34, "plastic")
rear = Vector((0, -0.0035, 0))
seam([dash_point((u / 20 * 2 - 1) * 0.72, 0.52) + rear for u in range(21)], r=0.003)
# 서리 제거 송풍구
for x0, x1 in ((-0.60, -0.10), (0.10, 0.60)):
    for k in range(3):
        seam([dash_point(x0 + (x1 - x0) * i / 8, 0.055 + k * 0.022) + Vector((0, 0, 0.003)) for i in range(9)], r=0.0025)


def dash_seam(corners):
    """대시보드 면을 정확히 따라가는 틈."""
    pts = [dash_point(a + (c - a) * i / 14, b + (d - b) * i / 14) for (a, b), (c, d) in zip(corners, corners[1:]) for i in range(15)]
    pipe([p + Vector((0, -0.0030, 0)) for p in pts], 0.0024, "gap", smooth=False)


def on_dash(x, t):
    e = dash_point(x, t - 0.02) - dash_point(x, t + 0.02)
    return frame(dash_point(x, t), e)


def vent(m, w, h):
    o = [rbox((0, 0.004, 0), (w, 0.022, h), "trim", 0.006), rbox((0, -0.0065, 0), (w - 0.012, 0.004, h - 0.012), "gap", 0.002)]
    n = max(3, round(h / 0.011))
    for k in range(n):
        o.append(rbox((0, -0.0085, (k + 0.5) / n * (h - 0.014) - (h - 0.014) / 2), (w - 0.014, 0.010, 0.0030), "plastic", 0.001, rot=(0.45, 0, 0)))
    o.append(rbox((0, -0.013, 0), (0.008, 0.008, 0.014), "trim", 0.002))
    place(o, m)


def dial(m, r, sweep_to, ticks=9):
    o = [cylinder((0, -0.001, 0), r, 0.006, "dial", bevel=0.001)]
    for k in range(ticks):
        t = math.radians(-130 + k * 260 / (ticks - 1))
        o.append(pipe([Vector((q * math.sin(t), -0.0045, q * math.cos(t))) for q in (r * 0.72, r * 0.92)], 0.0016, "mark", smooth=False))
    o.append(pipe([Vector((0, -0.0065, 0)), Vector((r * 0.76 * math.sin(sweep_to), -0.0065, r * 0.76 * math.cos(sweep_to)))], 0.0021, "needle", smooth=False))
    o.append(cylinder((0, -0.007, 0), r * 0.13, 0.005, "plastic", bevel=0.001))
    place(o, m)


# 가운데 조작부: 송풍구, 오디오, 공조 다이얼
for x in (-0.066, 0.066):
    vent(on_dash(x, 0.585), 0.108, 0.046)
place(rbox((0, -0.004, 0), (0.018, 0.012, 0.022), "needle", 0.003), on_dash(0, 0.585))
m = on_dash(0, 0.675)
radio = [rbox((0, 0, 0), (0.186, 0.016, 0.054), "gap", 0.003), rbox((0, -0.005, 0), (0.180, 0.014, 0.049), "plastic", 0.003),
         rbox((0.004, -0.0125, 0.010), (0.088, 0.003, 0.017), "display", 0.001), rbox((0, -0.0125, -0.007), (0.118, 0.003, 0.004), "gap", 0.001)]
for x in (-0.074, 0.074):
    radio.append(cylinder((x, -0.018, 0.002), 0.0115, 0.018, "plastic", bevel=0.002))
    radio.append(cylinder((x, -0.0275, 0.002), 0.0085, 0.003, "chrome", bevel=0.001))
for k in range(6):
    radio.append(rbox((-0.045 + k * 0.018, -0.013, -0.017), (0.014, 0.005, 0.007), "trim", 0.0015))
place(radio, m)
m = on_dash(0, 0.765)
hvac = [rbox((0, -0.001, 0), (0.200, 0.010, 0.056), "trim", 0.006)]
for x in (-0.064, 0, 0.064):
    hvac += [cylinder((x, -0.007, 0), 0.0235, 0.004, "dial", bevel=0.001), cylinder((x, -0.016, 0), 0.0165, 0.020, "plastic", bevel=0.003),
             rbox((x, -0.027, 0.004), (0.004, 0.006, 0.020), "mark", 0.001)]
place(hvac, m)
dash_seam(((-0.155, 0.54), (-0.155, 0.86)))
dash_seam(((0.155, 0.54), (0.155, 0.86)))
for x in (-0.655, 0.655):
    vent(on_dash(x, 0.61), 0.085, 0.055)
# 조수석: 손잡이, 글러브박스
sweep([dash_point(0.235, 0.60), dash_point(0.250, 0.60) + Vector((0, -0.040, 0)), dash_point(0.30, 0.60) + Vector((0, -0.055, 0)), dash_point(0.40, 0.60) + Vector((0, -0.058, 0)),
       dash_point(0.50, 0.60) + Vector((0, -0.055, 0)), dash_point(0.55, 0.60) + Vector((0, -0.040, 0)), dash_point(0.565, 0.60)], rrect(0.022, 0.026, 0.010), "vinyl", n=36)
dash_seam(((0.19, 0.665), (0.60, 0.665), (0.60, 0.825), (0.19, 0.825), (0.19, 0.665)))
place(rbox((0, -0.004, 0), (0.060, 0.010, 0.018), "plastic", 0.004), on_dash(0.40, 0.705))

# 대시보드 위 보조 계기 (고도계, 경사계, 온도계)
rings = []
for y, w, h, z in ((0.800, 0.160, 0.012, 1.106), (0.760, 0.215, 0.032, 1.114), (0.690, 0.262, 0.060, 1.127), (0.620, 0.280, 0.075, 1.134), (0.586, 0.284, 0.078, 1.135), (0.580, 0.278, 0.072, 1.135)):
    rings.append([Vector((a * (1 + 0.12 * (0.5 - b / h)), y, z + b + LIFT)) for a, b in rrect(w, h, h * 0.42, 6)])
loft(rings, "dash")
loft([[Vector((a, y, 1.134 + LIFT + b)) for a, b in rrect(0.262, 0.062, 0.024, 6)] for y in (0.584, 0.5785)], "gap")
for x, a in ((-0.083, 0.9), (0, -0.25), (0.083, 0.35)):
    dial(frame((x, 0.5775, 1.134 + LIFT), (0, 0.10, 1)), 0.0275, a, 5)

# 운전석 계기판
m = frame((DRIVER, 0.527, 1.092 + LIFT), (0, 0.22, 1))
place(loft([[Vector((a, y, b)) for a, b in rrect(0.300, 0.088, 0.036, 6)] for y in (0.004, -0.001)], "gap"), m)
for x, r, a in ((-0.062, 0.036, -0.5), (0.034, 0.036, -1.1), (-0.122, 0.020, 0.3), (0.096, 0.020, -0.4)):
    dial(m @ Matrix.Translation((x, -0.003, 0)), r, a, 11 if r > 0.03 else 5)

# 핸들 축 덮개와 레버
sweep([(DRIVER, 0.560, 0.965 + LIFT), (DRIVER, 0.470, 1.005 + LIFT), (DRIVER, 0.400, 1.040 + LIFT)], lambda t: rrect(0.105 - 0.02 * t, 0.095 - 0.02 * t, 0.028), "plastic", n=12)
seam([(DRIVER + 0.049, 0.535, 0.978 + LIFT), (DRIVER + 0.046, 0.47, 1.005 + LIFT), (DRIVER + 0.043, 0.405, 1.037 + LIFT)], r=0.002)
for s in (-1, 1):
    sweep([(DRIVER + s * 0.035, 0.435, 1.040 + LIFT), (DRIVER + s * 0.10, 0.425, 1.052 + LIFT), (DRIVER + s * 0.170, 0.405, 1.066 + LIFT)], lambda t: rrect(0.010 + 0.004 * smoothstep(0.55, 0.7, t), 0.012 + 0.006 * smoothstep(0.55, 0.7, t), 0.004), "plastic", n=20)


# ── 가운데 콘솔 ───────────────────────────────────────────
def console(y, w, h, z0=0.52):
    return [Vector((a, y, z0 + h / 2 + b)) for a, b in rrect(w, h, 0.022, 5)]


loft([console(y, w, h) for y, w, h in ((0.56, 0.250, 0.27), (0.46, 0.235, 0.235), (0.36, 0.215, 0.205), (0.12, 0.205, 0.200), (0.06, 0.205, 0.215))], "plastic")
loft([console(y, w, h) for y, w, h in ((0.055, 0.200, 0.300), (0.045, 0.208, 0.308), (-0.255, 0.208, 0.308), (-0.270, 0.196, 0.296))], "trim")
loft([[Vector((a, -0.105 + b, z)) for a, b in rrect(w, l, 0.030, 6)] for w, l, z in ((0.205, 0.320, 0.826), (0.214, 0.330, 0.832), (0.214, 0.330, 0.856), (0.206, 0.322, 0.870), (0.180, 0.296, 0.877))], "leather")
seam([(a, -0.105 + b, 0.8755) for a, b in rrect(0.182, 0.292, 0.028, 5)], "stitch", r=0.0013, closed=True)
rbox((0, 0.050, 0.838), (0.045, 0.014, 0.016), "plastic", 0.004)
m = frame((0, -0.272, 0.735), (0, 0, 1))
vent(m, 0.120, 0.042)
place(rbox((0, 0, -0.085), (0.130, 0.012, 0.060), "plastic", 0.006), m)
for y in (0.135, 0.215):
    cylinder((-0.045, y, 0.7215), 0.037, 0.004, "gap", "Z", 0.001)
    pipe([(-0.045 + 0.039 * math.cos(k * math.tau / 14), y + 0.039 * math.sin(k * math.tau / 14), 0.7225) for k in range(14)], 0.003, "trim", closed=True)
# 핸드브레이크
sweep([(0.062, 0.24, 0.715), (0.062, 0.16, 0.745), (0.062, 0.07, 0.785)], lambda t: rrect(0.018 + 0.012 * smoothstep(0.3, 0.5, t), 0.018 + 0.010 * smoothstep(0.3, 0.5, t), 0.008), "vinyl", n=20)
# 변속 레버와 구동 전환 레버
for x, y, h, k in ((-0.018, 0.335, 0.185, 1.0), (0.062, 0.300, 0.115, 0.75)):
    loft([[Vector((x + a, y + b - 0.10 * (z - 0.72), z)) for a, b in rrect(w * k, w * k, w * k * 0.35, 5)]
          for z, w in ((0.718, 0.115), (0.728, 0.108), (0.738, 0.078), (0.746, 0.080), (0.756, 0.054), (0.763, 0.056), (0.776, 0.026))], "vinyl")
    top = Vector((x, y - 0.035, 0.735 + h))
    pipe([(x, y - 0.004, 0.76), (x, y - 0.015, 0.76 + h * 0.4), top], 0.0055, "chrome")
    loft([[top + Vector((a, b, z)) for a, b in rrect(w * k, w * k * 1.1, w * k * 0.48, 6)] for z, w in ((-0.030, 0.022), (-0.015, 0.032), (0.005, 0.044), (0.020, 0.046), (0.030, 0.038), (0.035, 0.018))], "vinyl")


# ── 문 안쪽 ───────────────────────────────────────────────
def door(s, y0, y1):
    span = y0 - y1

    def card(y, z):
        e = plateau((y - (y0 + y1) / 2) / span, 0.40, 0.08)
        x = 0.752 - 0.030 * plateau(z - 1.075, 0.095, 0.025) * e
        x -= 0.062 * plateau(z - 0.925, 0.020, 0.018) * plateau((y - (y0 + y1) / 2 + 0.03) / span, 0.30, 0.05)
        x -= 0.040 * plateau(z - 0.64, 0.06, 0.030) * e
        x -= 0.016 * smoothstep(1.185, 1.225, z)
        x += 0.050 * smoothstep(SILL - 0.020, SILL + 0.014, z)
        return s * x
    for z0, z1, material in ((0.50, 0.865, "plastic"), (0.865, 0.970, "vinyl"), (0.970, 1.180, "leather"), (1.180, SILL + 0.012, "dash")):
        patch(lambda u, v: Vector((card(y1 + u * span, z0 + v * (z1 - z0)), y1 + u * span, z0 + v * (z1 - z0))), 48, 14, material, 0.006)
        if z0 > 0.6:
            seam([Vector((card(y1 + span * i / 12, z0) - s * 0.004, y1 + span * i / 12, z0)) for i in range(13)], r=0.0022)
    c = (y0 + y1) / 2
    # 창문 스위치, 안쪽 손잡이, 잠금 핀, 스피커
    rbox((s * 0.688, c + span * 0.12, 0.951), (0.045, 0.13, 0.010), "gap", 0.003)
    for k in (-0.03, 0.03):
        rbox((s * 0.688, c + span * 0.12 + k, 0.957), (0.022, 0.032, 0.008), "plastic", 0.003)
    h = Vector((s * 0.716, c + span * 0.27, 1.090))
    rbox(h, (0.010, 0.125, 0.052), "gap", 0.005)
    sweep([h + Vector((-s * 0.004, 0.052, 0)), h + Vector((-s * 0.016, 0.02, 0)), h + Vector((-s * 0.015, -0.045, 0))], rrect(0.007, 0.024, 0.003), "chrome", up=(0, 0, 1), n=14)
    cylinder((s * 0.748, y1 + 0.07, SILL + 0.030), 0.0035, 0.032, "plastic", "Z", 0.002)
    cylinder((s * 0.707, c + span * 0.28, 0.635), 0.072, 0.010, "gap", "X", 0.002)
    for r in (0.018, 0.036, 0.054, 0.070):
        pipe([(s * 0.701, c + span * 0.28 + r * math.cos(k * math.tau / 16), 0.635 + r * math.sin(k * math.tau / 16)) for k in range(16)], 0.0022, "trim", closed=True)


for s in (-1, 1):
    door(s, 0.735, -0.235)
    door(s, -0.355, -1.09)


# ── 시트 ──────────────────────────────────────────────────
def seat_back(m, width, height=0.62, bucket_seat=True):
    """등받이. 어깨에서 좁아지고 허리에서 나오며 옆이 앞으로 감싼다."""
    k, w = height / 0.62, width / 0.50
    wide = [(0.0, 0.43), (0.10, 0.475), (0.30, 0.500), (0.42, 0.492), (0.50, 0.455), (0.565, 0.385), (0.605, 0.295), (0.62, 0.21)]
    back = [(0.0, -0.045), (0.18, -0.066), (0.38, -0.058), (0.52, -0.034), (0.62, 0.004)]
    front = [(0.0, 0.050), (0.15, 0.074), (0.36, 0.044), (0.52, 0.036), (0.62, 0.014)]

    def ring(z, grow=0.0):
        hw = spline(wide, z) * w / 2 + grow
        yb, yf = spline(back, z), spline(front, z)
        pts = []
        n = 22
        for i in range(n):
            u = -1 + 2 * i / (n - 1)
            u = math.copysign(abs(u) ** 0.75, u)
            pts.append((u, -1))
        for i in range(1, n - 1):
            u = 1 - 2 * i / (n - 1)
            u = math.copysign(abs(u) ** 0.75, u)
            pts.append((u, 1))
        mid = yb * 0.45 + yf * 0.55
        res = []
        for u, side in pts:
            f = (1 - abs(u) ** 4.5) ** (1 / 3.0)
            y = mid + ((yb - mid) if side < 0 else (yf - mid)) * f
            y += 0.050 * smoothstep(0.55, 0.95, abs(u)) * smoothstep(0.60, 0.40, z) * (1 if bucket_seat else 0.2)
            res.append(m @ Vector((u * hw, y, z * k)))
        return res
    zs = [0.0, 0.02, 0.05] + [0.05 + 0.45 * i / 14 for i in range(1, 15)] + [0.525, 0.55, 0.57, 0.585, 0.598, 0.609, 0.616, 0.62]
    loft([ring(z) for z in zs], "leather")

    def rear_at(u, z, out=0.0):
        f = (1 - abs(u) ** 4.5) ** (1 / 3.0)
        hw = spline(wide, z) * w / 2
        yb, yf = spline(back, z), spline(front, z)
        mid = yb * 0.45 + yf * 0.55
        y = mid + (yb - mid) * f + 0.050 * smoothstep(0.55, 0.95, abs(u)) * smoothstep(0.60, 0.40, z) * (1 if bucket_seat else 0.2)
        return m @ Vector((u * hw, y - out, z * k))
    return rear_at


def headrest(m, z, width=0.255):
    keys = [(0.0, (0.80, 0.055)), (0.10, (0.91, 0.074)), (0.35, (1.0, 0.092)), (0.65, (0.985, 0.090)), (0.85, (0.90, 0.076)), (0.95, (0.80, 0.056)), (1.0, (0.66, 0.030))]
    rings = []
    for i in range(19):
        t = i / 18
        t = 0.5 - 0.5 * math.cos(math.pi * t)
        a, d = spline(keys, t)
        lean = 0.020 * t
        rings.append([m @ Vector((p, 0.022 + lean + q + 0.010 * (abs(p) / 0.13) ** 2, z + t * 0.152)) for p, q in rrect(width * a, d, d * 0.40, 6)])
    loft(rings, "leather")
    for s in (-1, 1):
        seam([m @ Vector((s * width * 0.36 * spline(keys, t)[0], 0.022 + 0.020 * t - spline(keys, t)[1] / 2 + 0.0095, z + t * 0.152)) for t in (0.06, 0.2, 0.35, 0.5, 0.65, 0.8, 0.94)], "stitch", r=0.0016)
        pipe([m @ Vector((s * 0.062, 0.022, z - 0.075)), m @ Vector((s * 0.062, 0.022, z + 0.02))], 0.0055, "chrome", smooth=False)
        o = loft([[Vector((s * 0.062 + a, 0.020 + b, z - 0.052 + q)) for a, b in rrect(g, g * 0.85, 0.008)] for q, g in ((-0.012, 0.034), (0.004, 0.032), (0.008, 0.024))], "plastic")
        place(o, m)


def cushion(cx, cy, z, width, length, tilt):
    m = Matrix.Translation((cx, cy, z)) @ Euler((tilt, 0, 0)).to_matrix().to_4x4()
    rings = []
    for i in range(17):
        t = i / 16
        e = (1 - abs(2 * t - 1) ** 6) ** 0.35
        y = -length / 2 + t * length
        rr = []
        for a, b in rrect(width * (0.86 + 0.14 * e), 0.15 * (0.45 + 0.55 * e), 0.045, 6):
            rise = 0.035 * smoothstep(0.30, 0.46, abs(a) / width) * (1 if b > 0 else 0) * e
            rr.append(m @ Vector((a, y, b + rise)))
        rings.append(rr)
    loft(rings, "leather")


for sx in (DRIVER, -DRIVER):
    lean = 0.21
    m = Matrix.Translation((sx, 0.015, 0.735)) @ Euler((lean, 0, 0)).to_matrix().to_4x4()
    cushion(sx, 0.255, 0.665, 0.50, 0.50, 0.10)
    loft([[Vector((sx + a, y, 0.560 + b)) for a, b in rrect(0.44, 0.12, 0.02)] for y in (0.02, 0.46)], "plastic")
    at = seat_back(m, 0.50)
    # 등받이 뒤판: 가죽 테두리 안에 단단한 비닐 판, 아래에는 지도 주머니
    patch(lambda u, v: at((u * 2 - 1) * (0.77 - 0.12 * v ** 4), 0.035 + v * 0.475, 0.0085), 24, 28, "vinyl", 0.004)
    loop = [(-0.80, 0.035), (-0.80, 0.20), (-0.79, 0.38), (-0.70, 0.505), (-0.35, 0.512), (0, 0.513), (0.35, 0.512), (0.70, 0.505), (0.79, 0.38), (0.80, 0.20), (0.80, 0.035)]
    seam([at(u * 0.985, z, 0.0095) for u, z in loop], r=0.0026)
    patch(lambda u, v: at((u * 2 - 1) * 0.70, 0.045 + v * (0.250 - 0.020 * (1 - (u * 2 - 1) ** 2)), 0.010 + 0.026 * v * (1 - (u * 2 - 1) ** 6)), 24, 10, "leather_dark", 0.004)
    seam([at(u / 6 * 0.70, 0.295 - 0.020 * (1 - (u / 6) ** 2), 0.0115 + 0.026 * (1 - (u / 6) ** 6)) for u in range(-6, 7)], "vinyl", r=0.0055)
    for s in (-1, 1):
        seam([at(s * 0.90, z, 0.002) for z in (0.04, 0.15, 0.28, 0.40, 0.50)], "stitch", r=0.0014)
        # 등받이 각도 조절부 덮개
        loft([[Vector((sx + s * x, 0.045 + a, 0.690 + b)) for a, b in rrect(q, q * 0.9, 0.03)] for x, q in ((0.232, 0.13), (0.258, 0.125), (0.264, 0.105))], "plastic")
    headrest(m, 0.652)

# 뒷좌석: 6대4로 나뉜 등받이와 머리받침 둘
m = Matrix.Translation((0, -1.150, 0.79)) @ Euler((0.26, 0, 0)).to_matrix().to_4x4()
for cx, w in ((-0.285, 0.80), (0.405, 0.56)):
    q = m @ Matrix.Translation((cx, 0, 0))
    seat_back(q, w, 0.56, False)
    cushion(cx, -0.90, 0.735, w, 0.52, 0.08)
for cx in (-0.42, 0.42):
    headrest(m @ Matrix.Translation((cx, 0, 0)), 0.585, 0.235)
patch(lambda u, v: Vector(((u * 2 - 1) * 0.74, -1.36 - 0.16 * v, 1.10 + 0.0 * v)), 4, 4, "carpet", 0.01)
for x in (-0.66, 0.66):
    sweep([(x, -1.46, 1.05), (x * 0.98, -1.43, 1.45), (x * 0.95, -1.38, ROOF - 0.03)], rrect(0.09, 0.05, 0.02), "trim", up=(0, 1, 0), n=14)
sweep([(-0.66, -1.39, ROOF - 0.045), (0, -1.41, ROOF - 0.035), (0.66, -1.39, ROOF - 0.045)], rrect(0.09, 0.09, 0.02), "trim", n=20)
patch(lambda u, v: Vector(((u * 2 - 1) * 0.78, -1.50 + 0.05 * v, 0.50 + v * 0.68)), 4, 4, "trim", 0.02)

# ── 운전자 ────────────────────────────────────────────────
X = DRIVER
b = []
torso = [(0.78, (0.33, 0.22)), (0.95, (0.36, 0.225)), (1.12, (0.365, 0.225)), (1.24, (0.375, 0.200)), (1.295, (0.345, 0.170)), (1.345, (0.255, 0.145)), (1.385, (0.185, 0.130)), (1.415, (0.140, 0.125))]
rings = []
for i in range(26):
    z = 0.78 + i / 25 * 0.635
    w, d = spline(torso, z)
    rings.append([Vector((X + p, 0.135 - 0.17 * (z - 0.78) / 0.63 + 0.02 * smoothstep(1.25, 1.42, z) + q, z)) for p, q in rrect(w, d, d * 0.48, 6)])
loft(rings, "jacket", bucket=b)
for s in (-1, 1):
    arm = [(X + s * 0.135, 0.010, 1.275), (X + s * 0.185, 0.030, 1.210), (X + s * 0.222, 0.090, 1.085), (X + s * 0.228, 0.165, 1.020), (X + s * 0.205, 0.265, 1.070), (X + s * 0.180, 0.345, 1.115 + LIFT)]
    sweep(arm, lambda t: rrect(0.104 - 0.040 * t, 0.108 - 0.042 * t, 0.032), "jacket", up=(0, 1, 0.2), n=26, bucket=b)
fuse(b, "jacket", 0.011, 5)
# 깃
collar = []
for z, w, d in ((1.372, 0.176, 0.160), (1.392, 0.170, 0.156), (1.418, 0.158, 0.150), (1.436, 0.160, 0.154), (1.434, 0.146, 0.140), (1.40, 0.140, 0.134)):
    collar.append([Vector((X + p, 0.008 + q + 0.10 * (1.40 - z), z - 0.10 * q)) for p, q in rrect(w, d, d * 0.48, 7)])
loft(collar, "jacket")
sweep([(-0.690, -0.295, 1.63), (X - 0.175, -0.060, 1.375), (X - 0.100, 0.085, 1.300), (X + 0.10, 0.155, 0.98)], rrect(0.046, 0.0025, 0.001), "belt", up=(0, 0.6, 1), n=26)
b = []
pillow((X, 0.045, 1.565), (0.150, 0.186, 0.190), "skin", e=1, bucket=b)
pillow((X, 0.078, 1.505), (0.112, 0.128, 0.130), "skin", e=0.95, bucket=b)
pipe([(X, 0.005, 1.37), (X, 0.025, 1.49)], 0.054, "skin", bucket=b)
pillow((X, 0.140, 1.535), (0.024, 0.040, 0.045), "skin", e=1, bucket=b)
for s in (-1, 1):
    pillow((X + s * 0.076, 0.040, 1.545), (0.017, 0.038, 0.060), "skin", rot=(0.15, 0, -s * 0.40), e=1, bucket=b)
fuse(b, "skin", 0.0055, 4)
b = []
pillow((X, 0.024, 1.560), (0.157, 0.166, 0.160), "hair", e=1, bucket=b)
fuse(b, "hair", 0.0065, 2)
CAP = Matrix.Translation((X, 0.040, 1.580)) @ Euler((0.09, 0, 0)).to_matrix().to_4x4()


def crown(a, t):
    r = math.cos(t) ** 0.72
    return CAP @ Vector((0.0835 * math.cos(a) * r, 0.101 * math.sin(a) * r, 0.092 * math.sin(t) ** 0.92))


loft([[crown(k * math.tau / 40, 0.001 + i / 14 * 1.53) for k in range(40)] for i in range(15)], "cap")
seam([crown(k * math.tau / 20, 0.0) for k in range(20)], "cap", r=0.0032, closed=True)
for k in range(6):
    a = k * math.pi / 3 + math.pi / 6
    seam([crown(a, t * 0.25) * 1.0 for t in range(7)], "stitch", r=0.0010)
pillow(CAP @ Vector((0, 0, 0.093)), (0.013, 0.013, 0.008), "cap", e=1)


def brim(u, v):
    a = u * 2 - 1
    r = 0.094 + 0.070 * v * (1 - 0.32 * a * a)
    t = a * 0.98
    return CAP @ Vector((math.sin(t) * (0.0835 + (r - 0.094) * 0.85), math.cos(t) * r, 0.004 - 0.012 * v - 0.022 * a * a * (0.3 + 0.7 * v)))


patch(brim, 24, 8, "cap", 0.004)
for s in (-1, 1):
    b = []
    c = Vector((X + s * 0.172, 0.378, 1.135 + LIFT))
    pillow(c + Vector((s * 0.008, -0.008, 0)), (0.040, 0.075, 0.082), "glove", e=0.8, bucket=b)
    pipe([c + Vector((s * 0.008, -0.045, -0.025)), c + Vector((s * 0.010, -0.015, -0.008))], 0.029, "glove", bucket=b)
    for k in range(4):
        q = Vector((0, 0, 0.030 - k * 0.019))
        pipe([c + q + Vector((s * 0.016, 0.012, 0)), c + q + Vector((s * 0.012, 0.042, 0.002)), c + q + Vector((-s * 0.014, 0.040, 0)), c + q + Vector((-s * 0.020, 0.018, -0.002))], 0.0088, "glove", bucket=b)
    fuse(b, "glove", 0.0045, 3)

# ── 핸들. 돌아가야 하므로 따로 내보낸다. 회전축은 로컬 y ──
wheel = []
R0 = 0.188
rings = []
for k in range(64):
    a = k * math.tau / 64
    grip = 0.0025 * max(plateau(math.remainder(a - g, math.tau), 0.22, 0.10) for g in (0.35, math.pi - 0.35))
    rings.append([Vector(((R0 + p) * math.cos(a), q, (R0 + p) * math.sin(a))) for p, q in rrect(0.027 + 2 * grip, 0.030 + 2 * grip, 0.0125, 4)])
loft(rings, "vinyl", bucket=wheel, closed=True)
for a in (0.16, math.pi - 0.16, -0.95, math.pi + 0.95):
    d = Vector((math.cos(a), 0, math.sin(a)))
    sweep([d * 0.050 + Vector((0, 0.022, 0)), d * 0.105 + Vector((0, 0.018, 0)), d * 0.150 + Vector((0, 0.008, 0)), d * 0.184], lambda t: rrect(0.013, 0.046 - 0.020 * t, 0.005), "plastic",
          up=(-d.z, 0, d.x), n=14, bucket=wheel)


def pad(k, y):
    return [Vector((a * k * (1 - 0.16 * (0.5 - c / 0.135)), y, c * k - 0.006)) for a, c in rrect(0.185, 0.135, 0.040, 7)]


loft([pad(k, y) for k, y in ((0.80, 0.040), (0.97, 0.022), (1.0, 0.004), (0.96, -0.008), (0.84, -0.015), (0.5, -0.018))], "dash", bucket=wheel)
wheel.append(pipe([Vector((a * 0.92, -0.0105, c * 0.92 - 0.006)) for a, c in rrect(0.150, 0.075, 0.03, 4)], 0.0018, "gap", closed=True, bucket=[]))
wheel.append(cylinder((0, -0.0175, -0.004), 0.017, 0.004, "chrome", bevel=0.001, bucket=[]))


def finish(objs, name):
    with bpy.context.temp_override(active_object=objs[0], object=objs[0], selected_objects=objs, selected_editable_objects=objs):
        bpy.ops.object.join()
    o = objs[0]
    o.data.transform(o.matrix_world)
    o.matrix_world = Matrix()
    o.name = name
    me = o.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    uv = me.uv_layers.new(name="meters")
    for p in me.polygons:
        n = p.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for li in p.loop_indices:
            c = me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv = (c.y, c.z) if ax == 0 else (c.x, c.z) if ax == 1 else (c.x, c.y)
    ao = me.uv_layers.new(name="ao")
    me.uv_layers.active = ao
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.0015)
    bpy.ops.object.mode_set(mode="OBJECT")
    o.select_set(False)
    return o



def fill(loop, x_of, material="gap"):
    """(y, z) 고리의 안쪽을 메운다. 틈 검사용 마개."""
    bm = bmesh.new()
    bm.faces.new([bm.verts.new((x_of(z), y, z)) for y, z in loop])
    me = bpy.data.meshes.new("plug")
    bm.to_mesh(me)
    bm.free()
    return add("plug", me, material, [])



def window_plugs():
    ps = [patch(lambda u, v: glass(u * 2 - 1, v), 20, 10, "gap", 0.002, [])]
    for s in (-1, 1):
        ps += [fill(loop, lambda z: s * (side_x(z) + 0.03)) for loop in WINDOWS]
    ps.append(patch(lambda u, v: Vector(((u * 2 - 1) * 0.68, -1.46 + 0.07 * v, 1.10 + (ROOF - 1.13) * v)), 4, 4, "gap", 0.002, []))
    return ps


if preview:
    # 창을 모두 막고 눈 위치에서 사방을 그려, 비어 있는 픽셀(차체의 틈)을 센다.
    import numpy as np
    plugs = window_plugs()
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 900
    total = 0
    for name, yaw, pitch in (("front", 0, 0), ("left", 90, 0), ("right", -90, 0), ("back", 180, 0), ("up", 0, 89), ("down", 0, -60)):
        cam = bpy.data.objects.new("leak", bpy.data.cameras.new("leak"))
        cam.data.angle, cam.data.clip_start = math.radians(95), 0.02
        cam.location = EYE
        cam.rotation_euler = (math.radians(90 + pitch), 0, math.radians(yaw))
        scene.collection.objects.link(cam)
        scene.camera = cam
        scene.render.filepath = os.path.join(out, f"leak_{name}.png")
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(scene.render.filepath)
        a = np.array(im.pixels[:]).reshape(900, 900, 4)[..., 3]
        n = int((a < 0.5).sum())
        total += n
        print(f"LEAK {name} {n}")
        bpy.data.objects.remove(cam)
    print("LEAK total", total)
    for o in plugs:
        o.hide_render = True
    scene.render.film_transparent = False

if preview:
    # 핸들을 제자리에 두고 뒷좌석 시점과 비스듬한 시점을 점토로 그린다.
    w = [o.copy() for o in wheel]
    for o in w:
        scene.collection.objects.link(o)
        o.matrix_world = Matrix.Translation((DRIVER, 0.375, 1.075 + LIFT)) @ Euler((-0.42, 0, 0)).to_matrix().to_4x4() @ o.matrix_world
    for o in wheel:
        o.hide_render = True
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light, sh.color_type, sh.show_cavity, sh.cavity_type = "STUDIO", "MATERIAL", True, "BOTH"
    sh.show_shadows = False
    tone = {"leather": (.62, .36, .2), "vinyl": (.28, .22, .19), "leather_dark": (.38, .22, .14), "dash": (.2, .19, .19), "plastic": (.3, .3, .3), "trim": (.52, .49, .43),
            "headliner": (.8, .76, .66), "paint": (.25, .36, .27), "gap": (.03, .03, .03), "frit": (.03, .03, .03), "chrome": (.8, .8, .8), "jacket": (.3, .4, .55), "skin": (.75, .5, .4),
            "cap": (.4, .42, .3), "display": (.9, .6, .2), "mark": (.95, .95, .9), "needle": (.9, .3, .15), "stitch": (.75, .6, .42), "lens": (.9, .9, .85), "mirror_glass": (.6, .75, .85)}
    for n, m in MATS.items():
        m.diffuse_color = (*tone.get(n, (.15, .15, .15)), 1)
    scene.render.resolution_x, scene.render.resolution_y = 1280, 720
    for name, eye, look, fov in (("rear", EYE, (0.08, 1, EYE[2] - 0.14), 58), ("dash", (0.05, -0.15, 1.45), (0.0, 0.6, 1.02), 62), ("side", (-0.45, -0.95, 1.55), (0.72, -0.1, 1.25), 62)):
        cam = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        cam.data.sensor_fit, cam.data.clip_start, cam.data.angle = "VERTICAL", 0.03, math.radians(fov)
        cam.location = eye
        cam.rotation_euler = (Vector(look) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(cam)
        scene.camera = cam
        scene.render.filepath = os.path.join(out, name + ".png")
        bpy.ops.render.render(write_still=True)
    print("PREVIEW ok")
    sys.exit(0)


cabin = finish(parts, "cabin")
wheel_o = finish(wheel, "wheel")
print("TRIS", sum(len(p.vertices) - 2 for p in cabin.data.polygons))

image = bpy.data.images.new("ao", 2048, 2048)
for m in MATS.values():
    n = m.node_tree.nodes.new("ShaderNodeTexImage")
    n.image = image
    m.node_tree.nodes.active = n
scene.render.engine = "CYCLES"
prefs = bpy.context.preferences.addons["cycles"].preferences
prefs.compute_device_type = "METAL"
prefs.get_devices()
for d in prefs.devices:
    d.use = d.type == "METAL"
scene.cycles.device = "GPU"
scene.cycles.samples = 96
scene.world = bpy.data.worlds.new("w")
scene.world.light_settings.distance = 1.6
wheel_o.hide_render = True
cabin.select_set(True)
bpy.context.view_layer.objects.active = cabin
bpy.ops.object.bake(type="AO", margin=6)
image.filepath_raw = os.path.join(out, "cabin_ao.png")
image.file_format = "PNG"
image.save()

for m in MATS.values():
    for n in [n for n in m.node_tree.nodes if n.type == "TEX_IMAGE"]:
        m.node_tree.nodes.remove(n)
for o, name in ((cabin, "cabin"), (wheel_o, "wheel")):
    for q in scene.objects:
        q.select_set(q is o)
    bpy.ops.export_scene.gltf(filepath=os.path.join(out, name + ".glb"), use_selection=True, export_yup=True)
print("MATS", sorted(MATS))

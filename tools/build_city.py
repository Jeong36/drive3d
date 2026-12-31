"""도심의 간판 글자판과 소품을 만든다. blender -b --python build_city.py -- <출력 폴더>
signs.png  2048x2048. 위쪽 절반은 512x128 가로 간판 32칸, 아래쪽 절반은 128x512 세로 간판 32칸.
car.glb, van.glb, person.glb, koi.glb  앞쪽은 +Y(고도에서는 -Z). 재질 이름을 CityKit이 읽는다."""
import glob, math, os, sys
import bpy
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1]
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

WIDE = """네온시티 24시|야간식당|꿈 거래소|기억 수리점|사이버 약국|전자상가|심야 라멘|신경 접속 카페|KOI ELECTRIC|NEURAL BAR|SYNTH NOODLE|GHOST TAXI
OPEN 24H|HOTEL ORION|電脳街|夜市|未来薬局|中央電気|月光酒場|龍宮ホテル|ラーメン|カラオケ|인공장기 상담|드론 정비|별빛 모텔|한밤 치킨
PIXEL ARCADE|DATA PAWN|ZERO GRAVITY|환승센터|지하 7층|로봇 병원""".replace("\n", "|").split("|")
TALL = """네온호텔|노래방|야시장|전자담배|꿈은행|심야약국|만화방|당구장|국수집|안마의자|기계심장|냉면|電脳|酒場|薬局|拉麺|ホテル|カラオケ|歌舞|未来都市|夜光|寿司|龍|質屋
BAR|HOTEL|NOODLE|CLUB|24H|SYNTH|KOI|GAME""".replace("\n", "|").split("|")
assert len(WIDE) == len(TALL) == 32, (len(WIDE), len(TALL))


def signs():
    font = bpy.data.fonts.load(glob.glob(os.path.join(bpy.utils.system_resource("DATAFILES"), "fonts", "Noto Sans CJK*"))[0])
    objects = []

    def write(text, cx, cy, w, h, bold):
        cu = bpy.data.curves.new("t", "FONT")
        cu.body, cu.font, cu.align_x, cu.align_y, cu.offset, cu.space_line = text, font, "CENTER", "CENTER", bold, 0.70
        cu.fill_mode = "FRONT"
        o = bpy.data.objects.new("t", cu)
        scene.collection.objects.link(o)
        bpy.context.view_layer.update()
        lo, hi = Vector(o.bound_box[0]), Vector(o.bound_box[6])
        s = min(w / (hi.x - lo.x), h / (hi.y - lo.y))
        o.scale = (s, s, s)
        o.location = (cx - (lo.x + hi.x) / 2 * s, cy - (lo.y + hi.y) / 2 * s, 0)
        objects.append(o)
    for i, t in enumerate(WIDE):
        write(t, (i % 4 + 0.5) * 5.12, 20.48 - (i // 4 + 0.5) * 1.28, 4.5, 0.86, 0.007)
    for i, t in enumerate(TALL):
        write("\n".join(t), (i % 16 + 0.5) * 1.28, 10.24 - (i // 16 + 0.5) * 5.12, 0.92, 4.6, 0.007)
    cam = bpy.data.objects.new("c", bpy.data.cameras.new("c"))
    cam.data.type, cam.data.ortho_scale, cam.location = "ORTHO", 20.48, (10.24, 10.24, 10)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light, scene.display.shading.color_type = "FLAT", "SINGLE"
    scene.display.shading.single_color = (1, 1, 1)
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("w")
    scene.world.color = (0, 0, 0)
    scene.render.resolution_x = scene.render.resolution_y = 2048
    scene.render.image_settings.color_mode = "BW"
    scene.render.filepath = os.path.join(out, "signs.png")
    bpy.ops.render.render(write_still=True)
    for o in objects + [cam]:
        bpy.data.objects.remove(o)


parts = []


def mesh(verts, faces, material, bevel=0.0, smooth=False):
    me = bpy.data.meshes.new("m")
    me.from_pydata(verts, [], faces)
    m = bpy.data.materials.get(material) or bpy.data.materials.new(material)
    me.materials.append(m)
    o = bpy.data.objects.new("m", me)
    scene.collection.objects.link(o)
    if bevel:
        b = o.modifiers.new("b", "BEVEL")
        b.width, b.segments, b.limit_method = bevel, 2, "ANGLE"
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    parts.append(o)


def box(x0, y0, z0, x1, y1, z1, material, bevel=0.0):
    v = [(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    mesh(v, [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)], material, bevel)


def prism(profile, width, material, bevel=0.0):
    """옆모습 (y, z)를 좌우로 뽑은 덩어리. width(y, z)는 그 점에서의 반폭."""
    n = len(profile)
    v = [(-width(y, z), y, z) for y, z in profile] + [(width(y, z), y, z) for y, z in profile]
    mesh(v, [tuple(range(n)), tuple(reversed(range(n, 2 * n)))] + [(i, i + n, (i + 1) % n + n, (i + 1) % n) for i in range(n)], material, bevel)


def loft(rings, material, smooth=True):
    n = len(rings[0])
    f = [tuple(range(n)), tuple(range((len(rings) - 1) * n, len(rings) * n))]
    f += [(r * n + i, r * n + (i + 1) % n, (r + 1) * n + (i + 1) % n, (r + 1) * n + i) for r in range(len(rings) - 1) for i in range(n)]
    mesh([p for r in rings for p in r], f, material, smooth=smooth)


def oval(cx, cy, cz, rx, ry, n=10):
    return [(cx + rx * math.cos(math.tau * i / n), cy + ry * math.sin(math.tau * i / n), cz) for i in range(n)]


def wheel(x, y, r=0.34):
    s = 1 if x > 0 else -1
    ring = lambda dx, k: [(x + dx * s, y + r * k * math.cos(math.tau * i / 16), r + r * k * math.sin(math.tau * i / 16)) for i in range(16)]
    loft([ring(-0.2, 1), ring(0.0, 1), ring(0.02, 0.85)], "tyre", False)
    loft([ring(0.02, 0.62), ring(0.03, 0.55)], "rim", False)


def export(name):
    dep = bpy.context.evaluated_depsgraph_get()
    for o in parts:
        me = bpy.data.meshes.new_from_object(o.evaluated_get(dep))
        o.modifiers.clear()
        o.data = me
    import bmesh
    for o in parts:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.to_mesh(o.data)
        bm.free()
    for o in scene.objects:
        o.select_set(o in parts)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    tris = sum(len(p.vertices) - 2 for p in bpy.context.object.data.polygons)
    bpy.ops.export_scene.gltf(filepath=os.path.join(out, name + ".glb"), use_selection=True, export_yup=True)
    bpy.data.objects.remove(bpy.context.object)
    parts.clear()
    print("PROP", name, tris)


def car():
    prism([(-2.25, 0.34), (-2.28, 0.72), (-2.05, 0.92), (-0.9, 0.93), (0.9, 0.84), (2.05, 0.66), (2.25, 0.50), (2.2, 0.24), (-2.1, 0.24)],
          lambda y, z: 0.93 - 0.06 * (abs(y) > 2) - 0.04 * (z > 0.8), "paint", 0.05)
    prism([(-1.75, 0.90), (-1.0, 1.30), (0.05, 1.32), (1.15, 0.82)], lambda y, z: 0.62 if z > 1 else 0.82, "glass", 0.04)
    prism([(-1.05, 1.29), (-0.95, 1.345), (0.0, 1.36), (0.12, 1.31)], lambda y, z: 0.60, "paint", 0.02)
    for s in (-1, 1):
        wheel(s * 0.88, 1.38)
        wheel(s * 0.88, -1.38)
        box(min(s * 0.45, s * 0.86), 2.14, 0.545, max(s * 0.45, s * 0.86), 2.235, 0.60, "head")
        box(min(s * 0.90, s * 0.945), -1.0, 0.25, max(s * 0.90, s * 0.945), 1.0, 0.285, "accent")
        box(min(s * 0.86, s * 1.02), 0.62, 0.86, max(s * 0.86, s * 1.02), 0.78, 0.97, "paint", 0.02)
    box(-0.88, -2.34, 0.66, 0.88, -2.20, 0.80, "tail")
    box(-0.30, -2.30, 0.42, 0.30, -2.24, 0.56, "plate")
    export("car")


def van():
    prism([(-2.5, 0.36), (-2.5, 2.05), (-2.4, 2.15), (0.9, 2.15), (1.6, 1.95), (2.2, 1.15), (2.45, 0.95), (2.45, 0.36)],
          lambda y, z: 0.98 - 0.10 * max(z - 1, 0), "paint", 0.07)
    prism([(1.05, 1.98), (1.60, 1.88), (2.15, 1.18), (1.05, 1.18)], lambda y, z: 1.0 - 0.10 * max(z - 1, 0), "glass", 0.02)
    prism([(1.55, 1.96), (1.63, 1.93), (2.225, 1.17), (2.12, 1.17)], lambda y, z: 0.86 - 0.10 * max(z - 1, 0), "glass")
    for s in (-1, 1):
        wheel(s * 0.92, 1.55, 0.36)
        wheel(s * 0.92, -1.55, 0.36)
        box(min(s * 0.6, s * 0.92), 2.40, 0.72, max(s * 0.6, s * 0.92), 2.47, 0.84, "head")
        box(min(s * 0.80, s * 0.93), -2.54, 0.80, max(s * 0.80, s * 0.93), -2.47, 1.65, "tail")
        box(min(s * 0.93, s * 1.0), -2.2, 0.95, max(s * 0.93, s * 1.0), 0.7, 1.0, "accent")
    box(-0.55, -2.52, 1.2, 0.55, -2.49, 1.9, "glass")
    box(-0.30, -2.53, 0.52, 0.30, -2.49, 0.66, "plate")
    export("van")


def person():
    for s in (-1, 1):
        loft([oval(s * 0.10, 0.03, 0, 0.055, 0.12), oval(s * 0.10, 0, 0.10, 0.055, 0.07), oval(s * 0.095, 0, 0.5, 0.07, 0.075), oval(s * 0.08, 0, 0.85, 0.09, 0.10)], "trousers")
        loft([oval(s * 0.22, 0, 1.44, 0.06, 0.06), oval(s * 0.27, 0.0, 1.15, 0.055, 0.06), oval(s * 0.27, 0.06, 0.86, 0.045, 0.05)], "coat")
    loft([oval(0, 0, 0.62, 0.23, 0.17), oval(0, 0, 0.98, 0.19, 0.14), oval(0, 0, 1.30, 0.23, 0.14), oval(0, 0, 1.47, 0.18, 0.11), oval(0, 0, 1.53, 0.07, 0.07)], "coat")
    loft([oval(0, 0.01, 1.50, 0.05, 0.05), oval(0, 0.02, 1.58, 0.075, 0.085), oval(0, 0.02, 1.68, 0.082, 0.10), oval(0, 0.01, 1.77, 0.05, 0.06)], "skin")
    loft([oval(0, -0.02, 1.60, 0.088, 0.09), oval(0, -0.01, 1.72, 0.095, 0.11), oval(0, 0, 1.80, 0.055, 0.065)], "hair")
    loft([oval(0, 0, 1.475, 0.13, 0.10), oval(0, 0, 1.50, 0.11, 0.09)], "accent")
    export("person")


def koi():
    # 길이 1. 머리가 +Y.
    body = [(0.50, 0.015, 0.012), (0.46, 0.05, 0.05), (0.36, 0.085, 0.09), (0.18, 0.105, 0.12), (0.0, 0.09, 0.105), (-0.18, 0.055, 0.075), (-0.32, 0.028, 0.045), (-0.38, 0.012, 0.045)]
    loft([[(rx * math.cos(math.tau * i / 14), y, rz * math.sin(math.tau * i / 14)) for i in range(14)] for y, rx, rz in body], "koi")

    def fin(points):
        n = len(points)
        mesh(points, [tuple(range(n))], "koi")
    fin([(0, -0.36, 0.0), (0, -0.46, 0.10), (0, -0.66, 0.17), (0, -0.55, 0.02)])
    fin([(0, -0.36, 0.0), (0, -0.55, -0.02), (0, -0.62, -0.15), (0, -0.45, -0.08)])
    fin([(0, 0.20, 0.11), (0, 0.10, 0.19), (0, -0.12, 0.14), (0, -0.10, 0.08)])
    for s in (-1, 1):
        fin([(s * 0.08, 0.28, -0.04), (s * 0.26, 0.16, -0.10), (s * 0.22, 0.08, -0.10), (s * 0.08, 0.18, -0.05)])
        fin([(s * 0.05, -0.06, -0.07), (s * 0.14, -0.16, -0.13), (s * 0.05, -0.15, -0.07)])
    export("koi")


signs()
car()
van()
person()
koi()

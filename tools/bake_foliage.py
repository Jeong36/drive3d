"""Blender: 식생을 게임용 glb와 8방향 임포스터 아틀라스로 변환한다.
blender -b -Y <file.blend> --python bake_foliage.py -- <mode> <출력 폴더>
"""
import math, os, random, sys
import bpy
import numpy as np
from mathutils import Matrix, Vector

mode, out = sys.argv[sys.argv.index("--") + 1:][:2]
FRAME_W, FRAME_H, COLS, ROWS = 512, 1024, 4, 2


def export(objects, name):
    for o in bpy.data.objects:
        o.select_set(False)
    keep = bpy.data.collections.new("export")
    bpy.context.scene.collection.children.link(keep)
    for o in objects:
        if o.name not in keep.objects:
            keep.objects.link(o)
        o.hide_set(False)
        o.hide_viewport = False
        o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=os.path.join(out, name + ".glb"), use_selection=True,
                              export_apply=True, export_image_format="AUTO", export_yup=True)
    bpy.data.collections.remove(keep)


def at_origin(name, scale=1.0):
    src = bpy.data.objects[name]
    o = bpy.data.objects.new(name + "_out", src.data.copy())
    o.data.transform(Matrix.Scale(scale, 4) @ src.matrix_world.to_3x3().to_4x4())
    bpy.context.scene.collection.objects.link(o)
    return o


def impostor(name, out_name):
    scene = bpy.context.scene
    tree = at_origin(name)
    for o in bpy.data.objects:
        o.hide_render = o is not tree
    for c in bpy.data.collections:
        c.hide_render = False
    vs = np.empty(len(tree.data.vertices) * 3)
    tree.data.vertices.foreach_get("co", vs)
    vs = vs.reshape(-1, 3)
    height = float(vs[:, 2].max()) * 1.02
    width = height * FRAME_W / FRAME_H
    reach = float(np.hypot(vs[:, 0], vs[:, 1]).max()) * 2.02
    if reach > width:
        width, height = reach, reach * FRAME_H / FRAME_W

    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = height
    cam.data.clip_end = 200
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "METAL"
    prefs.get_devices()
    for d in prefs.devices:
        d.use = d.type == "METAL"
    scene.cycles.device = "GPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 1
    scene.cycles.transparent_max_bounces = 32
    scene.render.film_transparent = True
    scene.render.resolution_x, scene.render.resolution_y = FRAME_W, FRAME_H
    scene.render.resolution_percentage = 100
    layer = scene.view_layers[0]
    layer.use_pass_diffuse_color = True
    layer.use_pass_normal = True
    s = scene.render.image_settings
    if hasattr(s, "media_type"):
        s.media_type = "MULTI_LAYER_IMAGE"
    s.file_format = "OPEN_EXR_MULTILAYER"
    s.color_depth = "32"

    atlas = np.zeros((FRAME_H * ROWS, FRAME_W * COLS, 4), np.float32)
    normals = np.zeros_like(atlas)
    import OpenImageIO as oiio
    for k in range(COLS * ROWS):
        a = math.tau * k / (COLS * ROWS)
        toward = Vector((math.cos(a), math.sin(a), 0))
        cam.location = toward * 60 + Vector((0, 0, height / 2))
        cam.rotation_euler = (-toward).to_track_quat("-Z", "Y").to_euler()
        path = os.path.join(out, f"_{out_name}_{k}.exr")
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        img = oiio.ImageInput.open(path)
        names, planes, part = [], [], 0
        while img.seek_subimage(part, 0):
            spec = img.spec()
            prefix = spec.getattribute("name") or ""
            names += [n if "." in n and len(n) > 3 else f"{prefix}.{n}" for n in spec.channelnames]
            planes.append(img.read_image(part, 0, 0, spec.nchannels, "float"))
            part += 1
        px = np.concatenate(planes, -1)
        if k == 0:
            print("CHANNELS", names)
        img.close()
        os.remove(path)

        def grab(key, chans):
            return np.stack([px[..., next(i for i, n in enumerate(names) if key in n and n.endswith("." + c))] for c in chans], -1)
        color, normal, alpha = grab("Diffuse Color", "RGB"), grab("Normal", "XYZ"), grab("Combined", "A")
        safe = np.maximum(alpha, 1e-3)
        color = np.clip(color / safe, 0, 1)
        mask = alpha[..., 0] > 0.5
        mean = color[mask].mean(0)
        color = np.where(alpha > 0.04, color, mean)
        right = np.array((-math.sin(a), math.cos(a), 0))
        n = normal / safe
        cam_n = np.stack([n @ right, n[..., 2], n @ np.array(toward)], -1)
        cam_n /= np.maximum(np.linalg.norm(cam_n, axis=-1, keepdims=True), 1e-3)
        cam_n = np.where(alpha > 0.04, cam_n, (0, 0, 1))
        srgb = np.where(color < 0.0031308, color * 12.92, 1.055 * np.power(color, 1 / 2.4) - 0.055)
        r, c = k // COLS, k % COLS
        block = np.s_[r * FRAME_H:(r + 1) * FRAME_H, c * FRAME_W:(c + 1) * FRAME_W]
        atlas[block] = np.concatenate([srgb, alpha], -1)
        normals[block] = np.concatenate([cam_n * 0.5 + 0.5, np.ones_like(alpha)], -1)
    for data, suffix in ((atlas, "albedo"), (normals, "normal")):
        spec = oiio.ImageSpec(FRAME_W * COLS, FRAME_H * ROWS, 4, "uint8")
        spec.attribute("oiio:UnassociatedAlpha", 1)
        w = oiio.ImageOutput.create(os.path.join(out, f"{out_name}_{suffix}.png"))
        w.open(os.path.join(out, f"{out_name}_{suffix}.png"), spec)
        w.write_image(np.ascontiguousarray(data))
        w.close()
    print(f"IMPOSTOR {out_name} width={width:.3f} height={height:.3f}")
    bpy.data.objects.remove(cam)
    bpy.data.objects.remove(tree)


if mode in ("fir_tree_01", "fir_sapling_medium"):
    short = "fir" if mode == "fir_tree_01" else "sapling"
    for v in "abc":
        o = at_origin(f"{mode}_{v}_LOD2")
        export([o], f"{short}_{v}")
        bpy.data.objects.remove(o)
        impostor(f"{mode}_{v}_LOD1", f"{short}_{v}")
elif mode == "tree_small_02":
    impostor("tree_small_02_LOD1", "broadleaf")
elif mode == "shrub_04":
    for v in "abcd":
        o = at_origin(f"shrub_04_{v}_LOD2", 3.5)
        export([o], f"shrub_{v}")
        bpy.data.objects.remove(o)
elif mode == "grass_medium_01":
    clumps = [f"grass_medium_01_geonodes_{s}_LOD2" for s in ("large_a", "large_b", "large_c", "mid_a", "mid_b", "mid_c")]
    rng = random.Random(4)
    for v in "abc":
        parts = []
        for name in rng.sample(clumps, 4):
            o = at_origin(name, rng.uniform(1.5, 2.3))
            o.data.transform(Matrix.Translation((rng.uniform(-.28, .28), rng.uniform(-.28, .28), 0))
                             @ Matrix.Rotation(rng.uniform(0, 6.28), 4, "Z"))
            parts.append(o)
        with bpy.context.temp_override(active_object=parts[0], object=parts[0], selected_objects=parts, selected_editable_objects=parts):
            bpy.ops.object.join()
        export([parts[0]], f"grass_{v}")
        bpy.data.objects.remove(parts[0])

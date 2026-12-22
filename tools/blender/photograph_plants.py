"""Photographs a detailed plant model from many angles, for the game to draw as cards that turn to the camera.

blender --background plant.blend --python photograph_plants.py -- object_name out_folder/name [frame_pixels]

Writes three sheets, each 8 directions across and 4 heights down (5, 28, 52 and 76 degrees, from the top):
name_colour.jpg (colour with soft shade between the leaves), name_alpha.jpg and name_normal.jpg (half size, plant's own axes).
Prints the plant's size, which the game needs.
"""
import math
import os
import sys
import tempfile
import bpy
import numpy as np
import OpenImageIO as oiio
from mathutils import Vector

NAME, OUT = sys.argv[sys.argv.index("--") + 1:][:2]
FRAME = int(sys.argv[sys.argv.index("--") + 3]) if len(sys.argv) > sys.argv.index("--") + 3 else 512
AROUND, HEIGHTS = 8, (5, 28, 52, 76)
scene = bpy.context.scene
plant = bpy.data.objects[NAME]
for ob in list(bpy.data.objects):
    ob.hide_render = ob is not plant
for layer in bpy.context.view_layer.layer_collection.children:
    layer.exclude = False
for c in bpy.data.collections:
    c.hide_render = False
plant.hide_viewport = False

box = [plant.matrix_world @ Vector(c) for c in plant.bound_box]
low = Vector([min(v[i] for v in box) for i in range(3)])
high = Vector([max(v[i] for v in box) for i in range(3)])
middle = (low + high) / 2
size = max(high.z - low.z, math.hypot(high.x - low.x, high.y - low.y) * .92) * 1.03

scene.render.engine = "CYCLES"
scene.cycles.samples = 24
scene.cycles.use_denoising = False
scene.cycles.transparent_max_bounces = 32
try:
    prefs = bpy.context.preferences.addons["cycles"].preferences
    prefs.compute_device_type = "OPTIX"
    prefs.get_devices()
    for d in prefs.devices:
        d.use = d.type == "OPTIX"
    scene.cycles.device = "GPU"
except Exception as problem:
    print("Using the processor:", problem)
scene.render.film_transparent = True
scene.render.resolution_x = scene.render.resolution_y = FRAME
scene.render.resolution_percentage = 100
scene.use_nodes = False
view = bpy.context.view_layer
view.use_pass_diffuse_color = view.use_pass_normal = view.use_pass_ambient_occlusion = view.use_pass_position = True
scene.world = scene.world or bpy.data.worlds.new("World")
scene.world.light_settings.distance = size * .12
lens = bpy.data.cameras.new("Lens")
lens.type = "ORTHO"
lens.ortho_scale = size
lens.clip_end = size * 10
camera = bpy.data.objects.new("Camera", lens)
scene.collection.objects.link(camera)
scene.camera = camera
if hasattr(scene.render.image_settings, "media_type"):
    scene.render.image_settings.media_type = "MULTI_LAYER_IMAGE"
scene.render.image_settings.file_format = "OPEN_EXR_MULTILAYER"
scene.render.image_settings.color_depth = "32"


def passes(path):
    source = oiio.ImageInput.open(path)
    names = source.spec().channelnames
    data = source.read_image("float")
    source.close()

    def get(part, letters):
        return np.stack([data[..., next(i for i, n in enumerate(names) if f".{part}." in f".{n}" and n.endswith("." + c))] for c in letters], -1)
    return get("Combined", "A")[..., 0], get


def spread(colour, alpha):
    """Carries colour out into the empty parts, so no dark rim appears around leaves."""
    c, a = colour * alpha[..., None], alpha.copy()
    levels = []
    while min(a.shape) > 1:
        levels.append((c, a))
        c = c[::2, ::2] + c[1::2, ::2] + c[::2, 1::2] + c[1::2, 1::2]
        a = a[::2, ::2] + a[1::2, ::2] + a[::2, 1::2] + a[1::2, 1::2]
    result = c / np.maximum(a, 1e-6)[..., None]
    for c, a in reversed(levels):
        result = result.repeat(2, 0).repeat(2, 1)
        own = np.clip(a * 4, 0, 1)[..., None]
        result = own * (c / np.maximum(a, 1e-6)[..., None]) + (1 - own) * result
    return result


def save(name, pixels):
    pixels = np.clip(pixels, 0, 1).astype(np.float32)
    spec = oiio.ImageSpec(pixels.shape[1], pixels.shape[0], pixels.shape[2], "uint8")
    spec.attribute("Compression", "jpeg:93")
    out = oiio.ImageOutput.create(name)
    out.open(name, spec)
    out.write_image(pixels.copy(order="C"))
    out.close()


rows = []
for height in HEIGHTS:
    row = []
    for k in range(AROUND):
        turn, up = 2 * math.pi * k / AROUND, math.radians(height)
        towards = Vector((math.cos(turn) * math.cos(up), math.sin(turn) * math.cos(up), math.sin(up)))
        camera.location = middle + towards * size * 3
        camera.rotation_euler = (-towards).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(tempfile.gettempdir(), f"plant_view_{os.getpid()}.exr")
        bpy.ops.render.render(write_still=True)
        alpha, get = passes(scene.render.filepath)
        cover = np.maximum(alpha, 1e-4)[..., None]
        colour = get("Diffuse Color", "RGB") / cover
        shade = np.clip(get("Ambient Occlusion", "RGB")[..., :1] / cover, 0, 1)
        normal = get("Normal", "XYZ") / cover
        place = get("Position", "XYZ") / cover
        # Leaves alone would sparkle, so lean their normals towards the shape of the whole crown.
        crown = place - np.array([middle.x, middle.y, low.z + (high.z - low.z) * .45])
        crown /= np.maximum(np.linalg.norm(crown, axis=2, keepdims=True), 1e-4)
        normal /= np.maximum(np.linalg.norm(normal, axis=2, keepdims=True), 1e-4)
        normal = normal * .45 + crown * .55
        normal /= np.maximum(np.linalg.norm(normal, axis=2, keepdims=True), 1e-4)
        row.append(np.concatenate([spread(np.clip(colour, 0, 1) * (.3 + .7 * shade), alpha), spread(normal, alpha), alpha[..., None]], 2))
    rows.append(np.concatenate(row, 1))
sheet = np.concatenate(rows, 0)
os.makedirs(os.path.dirname(OUT), exist_ok=True)
linear = np.clip(sheet[..., :3], 0, 1)
save(OUT + "_colour.jpg", np.where(linear < .0031308, linear * 12.92, 1.055 * linear ** (1 / 2.4) - .055))
save(OUT + "_alpha.jpg", sheet[..., 6:7])
n = sheet[..., 3:6]
save(OUT + "_normal.jpg", (n[::2, ::2] + n[1::2, ::2] + n[::2, 1::2] + n[1::2, 1::2]) / 8 + .5)
solid = sheet[..., 6] > .5
print("PLANT", os.path.basename(OUT), "card %.2f" % size, "middle %.2f" % (middle.z - low.z), "height %.2f" % (high.z - low.z),
      "width %.2f" % max(high.x - low.x, high.y - low.y), "colour", linear[solid].mean(0).round(3), "filled %.2f" % solid.mean())

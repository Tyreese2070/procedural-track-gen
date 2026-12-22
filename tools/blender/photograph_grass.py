"""Photographs a row of grass from the side, for the game's roadside tufts.

blender --background grass_medium_01.blend --python photograph_grass.py -- out_folder/grass
"""
import os
import random
import sys
import tempfile
import bpy
import numpy as np
import OpenImageIO as oiio

OUT = sys.argv[sys.argv.index("--") + 1]
WIDE, TALL = 1024, 256
random.seed(4)
scene = bpy.context.scene
kinds = [o for o in bpy.data.objects if o.name.endswith("_LOD0") and "geonodes" not in o.name and any(k in o.name for k in ("_mid_", "_large_", "_small_"))]
for ob in bpy.data.objects:
    ob.hide_render = True
for i in range(46):
    source = kinds[i % len(kinds)]
    copy = bpy.data.objects.new(f"blade_{i}", source.data)
    size = .14 / max(.09, max(v.co.z for v in source.data.vertices)) * random.uniform(.55, .95)
    copy.scale = (size,) * 3
    copy.location = (random.uniform(-.24, .24), random.uniform(-.05, .05), 0)
    copy.rotation_euler = (0, 0, random.uniform(0, 6.28))
    scene.collection.objects.link(copy)
scene.render.engine = "CYCLES"
scene.cycles.samples = 64
scene.cycles.use_denoising = False
scene.cycles.transparent_max_bounces = 64
scene.render.film_transparent = True
scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage = WIDE, TALL, 100
scene.use_nodes = False
bpy.context.view_layer.use_pass_diffuse_color = True
lens = bpy.data.cameras.new("Lens")
lens.type, lens.ortho_scale = "ORTHO", .6
camera = bpy.data.objects.new("Camera", lens)
camera.location, camera.rotation_euler = (0, -3, .075), (1.5708, 0, 0)
scene.collection.objects.link(camera)
scene.camera = camera
if hasattr(scene.render.image_settings, "media_type"):
    scene.render.image_settings.media_type = "MULTI_LAYER_IMAGE"
scene.render.image_settings.file_format = "OPEN_EXR_MULTILAYER"
scene.render.filepath = os.path.join(tempfile.gettempdir(), "grass_view.exr")
bpy.ops.render.render(write_still=True)
source = oiio.ImageInput.open(scene.render.filepath)
names = source.spec().channelnames
data = source.read_image("float")
source.close()


def channel(ending):
    return data[..., next(i for i, n in enumerate(names) if n.endswith(ending))]


alpha = np.clip(channel("Combined.A"), 0, 1)
colour = np.stack([channel("Diffuse Color." + c) for c in "RGB"], -1) / np.maximum(alpha, 1e-3)[..., None]
average = (colour * alpha[..., None]).sum((0, 1)) / alpha.sum()
for _ in range(1):
    colour = np.where(alpha[..., None] > .3, colour, average)
print("GRASS average", average.round(3), "filled %.2f" % alpha.mean(), "top row %.2f" % alpha[:8].max())
for name, pixels in (("_colour.jpg", 1.055 * np.clip(colour, 1e-5, 1) ** (1 / 2.4) - .055), ("_alpha.jpg", alpha[..., None])):
    spec = oiio.ImageSpec(WIDE, TALL, pixels.shape[2], "uint8")
    spec.attribute("Compression", "jpeg:94")
    out = oiio.ImageOutput.create(OUT + name)
    out.open(OUT + name, spec)
    out.write_image(np.clip(pixels, 0, 1).astype(np.float32).copy(order="C"))
    out.close()

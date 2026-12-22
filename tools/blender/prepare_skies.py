"""Prepares sky photos: finds the sun, then dims it, because the game's own light stands in for it.

blender --background --python prepare_skies.py -- in_folder out_folder
"""
import glob
import math
import os
import sys
import bpy
import numpy as np

source, target = sys.argv[sys.argv.index("--") + 1:][:2]
os.makedirs(target, exist_ok=True)
for path in sorted(glob.glob(os.path.join(source, "*.hdr"))):
    image = bpy.data.images.load(path)
    w, h = image.size
    p = np.empty(w * h * 4, dtype=np.float32)
    image.pixels.foreach_get(p)
    p = p.reshape(h, w, 4)  # bottom row first
    light = p[..., :3].mean(2)
    elevation = ((np.arange(h) + .5) / h - .5) * math.pi
    weight = np.cos(elevation)[:, None]
    bright = light > light.max() * .2
    rows, cols = np.nonzero(bright)
    share = light[rows, cols]
    row, col = np.average(rows, weights=share), np.average(cols, weights=share)
    limit = 12.0
    keep = np.minimum(1, limit / np.maximum(light, 1e-6))[..., None]
    lost = (p[..., :3] * (1 - keep) * weight[..., None]).sum((0, 1)) * (math.pi / h) * (2 * math.pi / w)
    p[..., :3] *= keep
    up = np.maximum(np.sin(elevation), 0)[:, None] * weight
    sky = (p[..., :3] * up[..., None]).sum((0, 1)) * (math.pi / h) * (2 * math.pi / w)
    horizon = p[int(h * .5):int(h * .53), :, :3].mean((0, 1))
    print("SKY", os.path.basename(path), "sun elevation %.1f" % (((row + .5) / h - .5) * 180), "at u %.4f" % ((col + .5) / w),
          "sun light", lost.round(2), "sky light", sky.round(2), "horizon", horizon.round(3))
    image.pixels.foreach_set(p.ravel())
    image.file_format = "HDR"
    image.filepath_raw = os.path.join(target, os.path.basename(path))
    image.save()

"""Builds a light 3D version of a detailed plant, for the game to draw close to the camera.

blender --background plant.blend --python build_near_plants.py -- photographed_object source_object out_folder/name cards|twigs amount [join]

Wood is the plant's own, simplified. Leaves are either its own twigs, thinned out and enlarged ("twigs", for conifers),
or crossed cards with pictures of real clumps of its leaves ("cards"). Writes name.glb (surface 0 wood, surface 1 leaves),
name_leaves.png (colour and opacity) and name_bark.jpg. Vertex colours hold how much daylight reaches each spot.
"""
import math
import os
import sys
import tempfile
import bpy
import numpy as np
import OpenImageIO as oiio
from mathutils import Matrix, Vector

PHOTOGRAPHED, SOURCE, OUT, HOW, AMOUNT = sys.argv[sys.argv.index("--") + 1:][:5]
AMOUNT = int(AMOUNT)
WOOD = 2600
random = np.random.default_rng(7)
for c in bpy.data.collections:
    c.hide_render = c.hide_viewport = False
for layer in bpy.context.view_layer.layer_collection.children:
    layer.exclude = False
photo = bpy.data.objects[PHOTOGRAPHED]
box = np.array([photo.matrix_world @ Vector(c) for c in photo.bound_box])
low, high = box.min(0), box.max(0)
origin = np.array([(low[0] + high[0]) / 2, (low[1] + high[1]) / 2, low[2]])
height = high[2] - low[2]

graph = bpy.context.evaluated_depsgraph_get()
source = bpy.data.objects[SOURCE]
source.hide_viewport = source.hide_render = False
bpy.context.view_layer.update()
mesh = bpy.data.meshes.new_from_object(source.evaluated_get(bpy.context.evaluated_depsgraph_get()))
mesh.transform(source.matrix_world)
# Detail levels stand next to each other in the file.
corners = np.zeros(len(mesh.vertices) * 3, np.float32)
mesh.vertices.foreach_get("co", corners)
points = corners.reshape(-1, 3)
own_low, own_high = points.min(0), points.max(0)
points = points - np.array([(own_low[0] + own_high[0]) / 2, (own_low[1] + own_high[1]) / 2, own_low[2]])
mesh.vertices.foreach_set("co", points.astype(np.float32).ravel())
mesh.calc_loop_triangles()
n = len(mesh.loop_triangles)
tris, loops, slot = np.zeros(n * 3, np.int32), np.zeros(n * 3, np.int32), np.zeros(n, np.int32)
mesh.loop_triangles.foreach_get("vertices", tris)
mesh.loop_triangles.foreach_get("loops", loops)
mesh.loop_triangles.foreach_get("material_index", slot)
tris, loops = tris.reshape(-1, 3), loops.reshape(-1, 3)
if mesh.uv_layers.active:
    uvs = np.zeros(len(mesh.loops) * 2, np.float32)
    mesh.uv_layers.active.data.foreach_get("uv", uvs)
    uvs = uvs.reshape(-1, 2)
else:
    uvs = np.zeros(len(mesh.loops) * 3, np.float32)
    mesh.attributes["UVMap"].data.foreach_get("vector", uvs)
    uvs = uvs.reshape(-1, 3)[:, :2]
names = [m.name if m else "" for m in mesh.materials]
leafy = np.isin(slot, [i for i, m in enumerate(names) if any(w in m for w in ("leaves", "twig"))])
print("SOURCE", n, "triangles,", leafy.sum(), "leafy", names)


def islands(triangles):
    """A number for each triangle: the same for all that hang together."""
    parent = np.arange(len(points))
    while True:
        smallest = parent[triangles].min(1)
        before = parent.copy()
        for k in range(3):
            np.minimum.at(parent, triangles[:, k], smallest)
        parent = parent[parent]
        if (before == parent).all():
            return parent[triangles[:, 0]]


def daylight(p):
    """Little light reaches the inside and the underside of a crown."""
    r = np.hypot(p[:, 0], p[:, 1])
    bins = np.clip((p[:, 2] / height * 12).astype(int), 0, 11)
    edge = np.array([np.percentile(leaf_r[leaf_bin == b], 95) if (leaf_bin == b).sum() > 20 else 0 for b in range(12)])
    edge = np.maximum(np.maximum(edge, np.roll(edge, 1) * .8), .05 * height)
    out = np.clip(r / edge[bins], 0, 1)
    up = np.clip((p[:, 2] / height - crown_low) / (1 - crown_low), 0, 1)
    return np.clip(.4 + .32 * out ** 1.5 + .26 * up, 0, 1)


leaf_middle = points[tris[leafy]].mean(1)
leaf_r = np.hypot(leaf_middle[:, 0], leaf_middle[:, 1])
leaf_bin = np.clip((leaf_middle[:, 2] / height * 12).astype(int), 0, 11)
crown_low = np.percentile(leaf_middle[:, 2], 2) / height
crown = np.array([0, 0, height * .45])

# --- wood ---
bark_tris, bark_loops = tris[~leafy], loops[~leafy]
if "join" in sys.argv:
    # Some models do not join their faces, and then nothing can be simplified.
    _, first, same = np.unique((points / (height * .0004)).round().astype(int), axis=0, return_index=True, return_inverse=True)
    bark_tris = first[same.ravel()][bark_tris]
    whole = (bark_tris[:, 0] != bark_tris[:, 1]) & (bark_tris[:, 1] != bark_tris[:, 2]) & (bark_tris[:, 0] != bark_tris[:, 2])
    bark_tris, bark_loops = bark_tris[whole], bark_loops[whole]
bark_material = max(range(len(names)), key=lambda i: ((slot == i) & ~leafy).sum() * ("dead" not in names[i]) * (2 if "trunk" in names[i] else 1))
group = islands(bark_tris)
ids, group = np.unique(group, return_inverse=True)
size = np.zeros(len(ids))
for axis in range(3):
    v = points[bark_tris][..., axis]
    top, bottom = np.full(len(ids), -1e9), np.full(len(ids), 1e9)
    np.maximum.at(top, group, v.max(1))
    np.minimum.at(bottom, group, v.min(1))
    size = np.maximum(size, top - bottom)
limit = max(height * .06, np.sort(size)[-min(len(size), WOOD // 14)])  # only the largest branches
keep = (size >= limit)[group]
wood = bpy.data.meshes.new("wood")
used, index = np.unique(bark_tris[keep], return_inverse=True)
wood.from_pydata(points[used].tolist(), [], index.reshape(-1, 3).tolist())
layer = wood.uv_layers.new(name="UVMap")
layer.data.foreach_set("uv", uvs[bark_loops[keep]].ravel())
wood_object = bpy.data.objects.new("wood", wood)
bpy.context.scene.collection.objects.link(wood_object)
print("WOOD", len(ids), "pieces,", keep.sum(), "triangles kept before simplifying")
modifier = wood_object.modifiers.new("simpler", "DECIMATE")
for _ in range(6):
    # One go stops early on some models, so take what it gives and go again.
    now = len(wood_object.data.polygons)
    if now <= WOOD * 1.1:
        break
    modifier.ratio = WOOD / now
    bpy.context.view_layer.update()
    wood_object.data = bpy.data.meshes.new_from_object(wood_object.evaluated_get(bpy.context.evaluated_depsgraph_get()))
wood = wood_object.data
wood.calc_loop_triangles()

parts_p, parts_n, parts_uv, parts_c, parts_t = [], [], [], [], []

# --- leaves ---
if HOW == "twigs":
    t, l = tris[leafy], loops[leafy]
    group = islands(t)
    ids, group = np.unique(group, return_inverse=True)
    share = min(1, AMOUNT / len(t))
    chosen = random.random(len(ids)) < share
    grow = min(1.9, share ** -.5)
    root = np.full(len(ids), 1e9)
    r = np.hypot(points[t][..., 0], points[t][..., 1])
    np.minimum.at(root, group, r.min(1))
    # Enlarge each twig from the point where it grows, which is the one nearest the trunk.
    base = np.zeros((len(ids), 3))
    flat_g, flat_r, flat_p = np.repeat(group, 3), r.ravel(), points[t].reshape(-1, 3)
    order = np.argsort(-flat_r)
    base[flat_g[order]] = flat_p[order]
    pick = chosen[group]
    p = points[t[pick]].reshape(-1, 3)
    b = base[np.repeat(group[pick], 3)]
    p = b + (p - b) * grow
    e = p.reshape(-1, 3, 3)
    face = np.cross(e[:, 1] - e[:, 0], e[:, 2] - e[:, 0])
    face /= np.maximum(np.linalg.norm(face, axis=1, keepdims=True), 1e-9)
    face *= np.where(face[:, 2:] < 0, -1, 1)
    leaf_p, leaf_n, leaf_uv = p, np.repeat(face, 3, 0), uvs[l[pick]].reshape(-1, 2)
    leaf_t = np.arange(len(p)).reshape(-1, 3)
    print("TWIGS", len(ids), "kept", chosen.sum(), "grown", round(grow, 2))
else:
    # Clumps: cells of a grid that hold leaves, as many as asked for.
    area = np.linalg.norm(np.cross(points[tris[leafy]][:, 1] - points[tris[leafy]][:, 0], points[tris[leafy]][:, 2] - points[tris[leafy]][:, 0]), axis=1)
    cell = height / 5
    for _ in range(40):
        key = np.floor(leaf_middle / cell).astype(int)
        ids, group = np.unique(key, axis=0, return_inverse=True)
        group = group.ravel()
        filled = np.bincount(group, area)
        good = filled > np.percentile(filled, 50)
        if good.sum() >= AMOUNT:
            break
        cell *= .94
    centres = np.stack([np.bincount(group, area * leaf_middle[:, k]) / filled for k in range(3)], 1)[good]
    print("CLUMPS", len(centres), "of", round(cell, 2), "m")

    # Pictures of four real clumps, from outside the crown.
    radius = cell * .75
    scene = bpy.context.scene
    for ob in bpy.data.objects:
        ob.hide_render = True
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.cycles.transparent_max_bounces = 32
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 512
    scene.render.resolution_percentage = 100
    view = bpy.context.view_layer
    view.use_pass_diffuse_color = view.use_pass_ambient_occlusion = True
    scene.world = scene.world or bpy.data.worlds.new("World")
    scene.world.light_settings.distance = radius * .5
    lens = bpy.data.cameras.new("Lens")
    lens.type, lens.ortho_scale, lens.clip_end = "ORTHO", radius * 2.06, 500
    camera = bpy.data.objects.new("Camera", lens)
    scene.collection.objects.link(camera)
    scene.camera = camera
    if hasattr(scene.render.image_settings, "media_type"):
        scene.render.image_settings.media_type = "MULTI_LAYER_IMAGE"
    scene.render.image_settings.file_format = "OPEN_EXR_MULTILAYER"
    fullest = centres[np.argsort(-filled[good])[:8]]
    sheet = np.zeros((1024, 1024, 4))
    all_middle = points[tris].mean(1)
    for k in range(4):
        c = fullest[k * len(fullest) // 4]
        near = np.linalg.norm(all_middle - c, axis=1)
        # A ragged edge: whole twigs reach further out than others.
        twig = np.floor(all_middle / (radius * .3)).astype(int) @ np.array([73856093, 19349663, 83492791])
        wobble = 1 - .75 * ((np.sin(twig % 100003 * 12.9898) * 43758.5453) % 1) ** .7
        inside = np.where(near < radius * wobble)[0]
        used, index = np.unique(tris[inside], return_inverse=True)
        chunk = bpy.data.meshes.new("chunk")
        chunk.from_pydata(points[used].tolist(), [], index.reshape(-1, 3).tolist())
        chunk.uv_layers.new(name=mesh.uv_layers.active.name if mesh.uv_layers.active else "UVMap").data.foreach_set("uv", uvs[loops[inside]].ravel())
        for m in mesh.materials:
            chunk.materials.append(m)
        chunk.polygons.foreach_set("material_index", slot[inside])
        ob = bpy.data.objects.new("chunk", chunk)
        scene.collection.objects.link(ob)
        towards = Vector((c[0], c[1], max(.3, c[2] - crown[2]))).normalized()
        camera.location = Vector(c) + towards * radius * 4
        camera.rotation_euler = (-towards).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(tempfile.gettempdir(), f"clump_{os.getpid()}.exr")
        bpy.ops.render.render(write_still=True)
        ob.hide_render = True
        picture = oiio.ImageInput.open(scene.render.filepath)
        channels, data = picture.spec().channelnames, picture.read_image("float")
        picture.close()

        def get(part, letters):
            return np.stack([data[..., next(i for i, m in enumerate(channels) if f".{part}." in f".{m}" and m.endswith("." + x))] for x in letters], -1)
        alpha = get("Combined", "A")
        colour = get("Diffuse Color", "RGB") / np.maximum(alpha, 1e-4)
        shade = np.clip(get("Ambient Occlusion", "R") / np.maximum(alpha, 1e-4), 0, 1)
        y, x = k // 2 * 512, k % 2 * 512
        sheet[y:y + 512, x:x + 512] = np.concatenate([np.clip(colour, 0, 1) * (.45 + .55 * shade), alpha], 2)
        print("CLUMP", k, len(inside), "triangles, covers", round(float((alpha > .5).mean()), 2))

    p, nn, uv, t = [], [], [], []
    for c in centres:
        out = c - crown
        out /= max(np.linalg.norm(out), 1e-6)
        spin = random.random() * math.pi
        for q in range(2):
            # Two cards through one middle, at different angles.
            facing = Vector((math.cos(spin + q * math.pi / 2), math.sin(spin + q * math.pi / 2), random.uniform(-.5, .5))).normalized()
            turn = facing.to_track_quat("Z", "Y").to_matrix() @ Matrix.Rotation(random.uniform(-.6, .6), 3, "Z")
            right, up = np.array(turn.col[0]), np.array(turn.col[1])
            half, k, first = radius * random.uniform(1.1, 1.6), random.integers(4), len(p)
            for (a, b) in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                at = c + (right * a + up * b) * half
                p.append(at)
                lean = at - crown
                nn.append(lean / max(np.linalg.norm(lean), 1e-6))
                uv.append(((k % 2 + (a + 1) / 2) / 2, 1 - (k // 2 + (1 - b) / 2) / 2))
            t += [(first, first + 1, first + 2), (first, first + 2, first + 3)]
    leaf_p, leaf_n, leaf_uv, leaf_t = np.array(p), np.array(nn), np.array(uv), np.array(t)

lean = leaf_p - crown
lean /= np.maximum(np.linalg.norm(lean, axis=1, keepdims=True), 1e-6)
leaf_n = leaf_n * .45 + lean * .55
leaf_n /= np.maximum(np.linalg.norm(leaf_n, axis=1, keepdims=True), 1e-6)


def material_picture(name, words):
    """The first picture of a material whose name has one of these words."""
    for node in bpy.data.materials[name].node_tree.nodes:
        if node.type == "TEX_IMAGE" and node.image and any(w in node.image.name for w in words):
            path = bpy.path.abspath(node.image.filepath)
            picture = oiio.ImageBuf(path)
            return picture.get_pixels("float")
    raise SystemExit(f"No picture {words} in {name}")


def save(name, pixels, quality=None):
    spec = oiio.ImageSpec(pixels.shape[1], pixels.shape[0], pixels.shape[2], "uint8")
    spec.attribute("oiio:UnassociatedAlpha", 1)  # or it would divide the colour by the opacity
    if quality:
        spec.attribute("Compression", f"jpeg:{quality}")
    out = oiio.ImageOutput.create(name)
    out.open(name, spec)
    out.write_image(np.clip(pixels, 0, 1).astype(np.float32).copy(order="C"))
    out.close()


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


os.makedirs(os.path.dirname(OUT), exist_ok=True)
if HOW == "twigs":
    twig = next(m for m in names if "twig" in m)
    colour, alpha = material_picture(twig, ["diff"])[..., :3], material_picture(twig, ["alpha"])[..., 0]
else:
    linear, alpha = sheet[..., :3], sheet[..., 3]
    colour = np.where(linear < .0031308, linear * 12.92, 1.055 * np.maximum(linear, 0) ** (1 / 2.4) - .055)
save(OUT + "_leaves.png", np.concatenate([spread(colour, alpha), alpha[..., None]], 2))
bark = material_picture(names[bark_material], ["diff"])[..., :3]
step = max(1, bark.shape[0] // 512)
save(OUT + "_bark.jpg", bark[:bark.shape[0] // step * step, :bark.shape[1] // step * step].reshape(bark.shape[0] // step, step, bark.shape[1] // step, step, 3).mean((1, 3)), 90)


def average(pixels, cover):
    linear = np.where(pixels <= .04045, pixels / 12.92, ((np.maximum(pixels, 0) + .055) / 1.055) ** 2.4)
    return (linear * cover[..., None]).sum((0, 1)) / cover.sum()


# The cards were photographed with softer light between the leaves. Bring the average colour of the two together.
cards = os.path.join(os.path.dirname(os.path.dirname(OUT)), os.path.basename(OUT))
goal = average(oiio.ImageBuf(cards + "_colour.jpg").get_pixels("float")[..., :3], (oiio.ImageBuf(cards + "_alpha.jpg").get_pixels("float")[..., 0] > .5).astype(float))
# Look the leaves up where they really use the picture, since parts of it hardly show.
corner_p, corner_uv, corner_light = leaf_p[leaf_t], leaf_uv[leaf_t], daylight(leaf_p)[leaf_t]
area = np.linalg.norm(np.cross(corner_p[:, 1] - corner_p[:, 0], corner_p[:, 2] - corner_p[:, 0]), axis=1)
pick = random.choice(len(leaf_t), 60000, p=area / area.sum())
share = random.dirichlet((1, 1, 1), len(pick))
at = (corner_uv[pick] * share[..., None]).sum(1) % 1
row, column = ((1 - at[:, 1]) * alpha.shape[0]).astype(int) % alpha.shape[0], (at[:, 0] * alpha.shape[1]).astype(int) % alpha.shape[1]
seen = (alpha[row, column] > .5) * (corner_light[pick] * share).sum(1)
mean = average(colour[row, column][None], seen[None]) * seen.sum() / (alpha[row, column] > .5).sum()
print("TONE", os.path.basename(OUT), (goal / mean).round(3).tolist())

# --- one mesh with two surfaces ---
wood_n = len(wood.loop_triangles)
wt, wl = np.zeros(wood_n * 3, np.int32), np.zeros(wood_n * 3, np.int32)
wood.loop_triangles.foreach_get("vertices", wt)
wood.loop_triangles.foreach_get("loops", wl)
wp = np.zeros(len(wood.vertices) * 3, np.float32)
wood.vertices.foreach_get("co", wp)
wood_uv = np.zeros(len(wood.loops) * 2, np.float32)
wood.uv_layers.active.data.foreach_get("uv", wood_uv)
wood_p, wood_uv = wp.reshape(-1, 3), wood_uv.reshape(-1, 2)[wl]
step = height * .001
while len(wt) // 3 > WOOD * 2:
    # What still has too many triangles has tangled twigs. Merge points that are close together until few are left.
    step *= 1.15
    _, first, same = np.unique((wood_p / step).round().astype(int), axis=0, return_index=True, return_inverse=True)
    merged = first[same.ravel()][wt].reshape(-1, 3)
    whole = (merged[:, 0] != merged[:, 1]) & (merged[:, 1] != merged[:, 2]) & (merged[:, 0] != merged[:, 2])
    if whole.sum() <= WOOD * 2:
        wt, wood_uv = merged[whole].ravel(), wood_uv[np.repeat(whole, 3)]
        print("WOOD merged within %.2f m" % step)
wood_p = wood_p[wt]
wn = np.zeros(len(wood.vertices) * 3, np.float32)
wood.vertex_normals.foreach_get("vector", wn)
wood_normal = wn.reshape(-1, 3)[wt]

result = bpy.data.meshes.new(os.path.basename(OUT))
faces = np.concatenate([np.arange(len(wood_p)).reshape(-1, 3), leaf_t + len(wood_p)])
result.from_pydata(np.concatenate([wood_p, leaf_p]).tolist(), [], faces.tolist())
corner = faces.ravel()
all_uv, all_n, all_p = np.concatenate([wood_uv, leaf_uv]), np.concatenate([wood_normal, leaf_n]), np.concatenate([wood_p, leaf_p])
result.uv_layers.new(name="UVMap").data.foreach_set("uv", all_uv[corner].astype(np.float32).ravel())
light = daylight(all_p)
result.color_attributes.new("Col", "FLOAT_COLOR", "POINT").data.foreach_set("color", np.stack([light, light, light, np.ones_like(light)], 1).astype(np.float32).ravel())
for part in ("bark", "leaves"):
    result.materials.append(bpy.data.materials.new(part))
result.polygons.foreach_set("material_index", np.concatenate([np.zeros(len(wood_p) // 3, np.int32), np.ones(len(leaf_t), np.int32)]))
result.polygons.foreach_set("use_smooth", np.ones(len(faces), bool))
result.normals_split_custom_set(all_n[corner].tolist())
final = bpy.data.objects.new(os.path.basename(OUT), result)
bpy.context.scene.collection.objects.link(final)
bpy.ops.object.select_all(action="DESELECT")
final.select_set(True)
bpy.context.view_layer.objects.active = final
result.color_attributes.active_color_index = 0
bpy.ops.export_scene.gltf(filepath=OUT + ".glb", use_selection=True, export_materials="PLACEHOLDER", export_vertex_color="ACTIVE", export_animations=False)
print("BUILT", os.path.basename(OUT), "wood", len(wood_p) // 3, "leaves", len(leaf_t), "height %.2f" % height, "top %.2f" % all_p[:, 2].max())

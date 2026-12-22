"""Turns the VANTIS F1 .blend into a game model. The .blend itself is never saved.

blender --background --disable-autoexec f1_vantis.blend --python export_car.py -- out.glb

The livery is a stack of Blender-only effects, so it is baked into textures. The 200 parts become a body, a steering
wheel, and for each corner of the car an upright (steers) and a wheel (steers and turns).
"""
import sys
import bpy
import numpy as np
from mathutils import Matrix, Vector

OUT = sys.argv[sys.argv.index("--") + 1]
SIZE = 4096
STRETCH = 3.6 / 3.405  # the driving physics uses a 3.6 m wheelbase
HUBS = {"FL": (0.81, -1.70, 0.3525), "FR": (-0.81, -1.70, 0.3525), "RL": (0.7625, 1.705, 0.355), "RR": (-0.7625, 1.705, 0.355)}

# base colour, roughness, metallic, clear coat
PLAIN = {
    "Carbon": ((.021, .021, .023), .42, .4, .5), "Accent_Orange": ((1, .115, .004), .32, 0, 1),
    "Tyre": ((.021, .021, .021), .85, 0, 0), "Rim": ((.16, .162, .17), .33, .9, .2),
    "Halo_Black": ((.010, .010, .011), .38, 0, .3), "Matte_Black": ((.0015, .0015, .0015), 1, 0, 0),
    "Metal_Dark": ((.09, .09, .10), .33, 1, 0), "Metal_Titanium": ((.42, .395, .37), .32, 1, 0),
    "Mirror_Glass": ((.92, .93, .95), .03, 1, 0), "Padding": ((.02, .02, .022), .82, 0, 0),
    "Button_Red": ((.8, .02, .02), .38, 0, 0), "Button_Green": ((.02, .6, .1), .38, 0, 0),
    "Button_Yellow": ((.9, .6, .02), .38, 0, 0), "Button_Blue": ((.02, .2, .9), .38, 0, 0),
    "Harness": ((.65, .08, .005), .75, 0, 0), "Plank": ((.065, .046, .032), .7, 0, 0),
    "Exhaust": ((.35, .24, .16), .28, 1, 0), "Tyre_Letter": ((.55, .55, .55), .7, 0, 0),
}


def select(objects):
    bpy.ops.object.select_all(action="DESELECT")
    for ob in objects:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]


def group_of(name):
    if name.startswith("SteeringWheel_") and "Column" not in name:
        return "SteeringWheel"
    for hub in HUBS:
        if f"_{hub}" in name and name.startswith(("Wheel", "Rim", "Hub", "Spoke")):
            return f"Wheel_{hub}"
        if f"_{hub}" in name and name.startswith("Brake"):
            return f"Upright_{hub}"
    return "Body"


def material(name, colour, rough, metal, coat):
    m = bpy.data.materials.new("Game_" + name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*colour, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Coat Weight"].default_value = coat
    b.inputs["Coat Roughness"].default_value = .05
    return m


def bake_paint(ob):
    """Bakes colour, and roughness with metal, of the livery on to a new unwrapped layout."""
    mat = bpy.data.materials["Paint_Body"]
    tree = mat.node_tree
    nodes, links = tree.nodes, tree.links
    principled = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    mix = next(n for n in nodes if n.type == "MIX_SHADER")
    out = next(n for n in nodes if n.type == "OUTPUT_MATERIAL")
    # These two depend on where you look from, or are too fine for a texture.
    for kind, socket, value in (("LAYER_WEIGHT", "Facing", .35), ("TEX_VORONOI", "Color", (.5, .5, .5, 1))):
        node = next(n for n in nodes if n.type == kind)
        for link in list(node.outputs[socket].links):
            to = link.to_socket
            links.remove(link)
            to.default_value = value if to.type != "VECTOR" else value[:3]

    ob.data.uv_layers.new(name="Bake")
    ob.data.uv_layers.active = ob.data.uv_layers["Bake"]
    select([ob])
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.002, area_weight=0.0)
    bpy.ops.object.mode_set(mode="OBJECT")

    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 16
    scene.render.bake.margin = 12
    emit = nodes.new("ShaderNodeEmission")
    links.new(emit.outputs[0], out.inputs[0])
    fade = mix.inputs[0].links[0].from_socket

    def blend(a, b):
        n = nodes.new("ShaderNodeMix")
        n.data_type = "RGBA"
        links.new(fade, n.inputs[0])
        links.new(a, n.inputs[6])
        n.inputs[7].default_value = (*b, 1)
        return n.outputs[2]

    images = {}
    packed = nodes.new("ShaderNodeCombineXYZ")
    links.new(principled.inputs["Roughness"].links[0].from_socket, packed.inputs[1])
    links.new(principled.inputs["Metallic"].links[0].from_socket, packed.inputs[2])
    packed.inputs[0].default_value = 1
    for name, socket, carbon in (
        ("colour", principled.inputs["Base Color"].links[0].from_socket, (.021, .021, .023)),
        ("rough_metal", packed.outputs[0], (1, .42, .4)),
    ):
        image = bpy.data.images.new("paint_" + name, SIZE, SIZE)
        image.colorspace_settings.name = "sRGB" if name == "colour" else "Non-Color"
        target = nodes.new("ShaderNodeTexImage")
        target.image = image
        nodes.active = target
        links.new(blend(socket, carbon), emit.inputs[0])
        bpy.ops.object.bake(type="EMIT")
        image.pack()
        images[name] = image

    done = material("Paint", (1, 1, 1), .3, .7, 1)
    t = done.node_tree
    b = t.nodes["Principled BSDF"]
    colour = t.nodes.new("ShaderNodeTexImage")
    colour.image = images["colour"]
    t.links.new(colour.outputs[0], b.inputs["Base Color"])
    rm = t.nodes.new("ShaderNodeTexImage")
    rm.image = images["rough_metal"]
    split = t.nodes.new("ShaderNodeSeparateColor")
    t.links.new(rm.outputs[0], split.inputs[0])
    t.links.new(split.outputs[1], b.inputs["Roughness"])
    t.links.new(split.outputs[2], b.inputs["Metallic"])
    ob.data.materials[0] = done
    for name in [layer.name for layer in ob.data.uv_layers if layer.name != "Bake"]:
        ob.data.uv_layers.remove(ob.data.uv_layers[name])


# ---- real meshes, with every modifier and transform applied
bpy.ops.object.mode_set(mode="OBJECT") if bpy.context.object and bpy.context.object.mode != "OBJECT" else None
for ob in list(bpy.data.objects):
    if ob.type != "MESH" or ob.hide_render or any(c.name == "Studio" for c in ob.users_collection):
        if ob.type != "EMPTY":
            bpy.data.objects.remove(ob)
parts = [o for o in bpy.data.objects if o.type == "MESH"]
for ob in parts:
    ob.hide_set(False)
    ob.hide_viewport = False
graph = bpy.context.evaluated_depsgraph_get()
fresh = []
for ob in parts:
    mesh = bpy.data.meshes.new_from_object(ob.evaluated_get(graph), preserve_all_data_layers=True, depsgraph=graph)
    if ob.name == "SteeringWheel_Screen":  # the readout spans the screen's own box
        at = np.array([v.co for v in mesh.vertices])
        low, high = at.min(0), at.max(0)
        for loop in mesh.loops:
            q = (at[loop.vertex_index] - low) / np.maximum(high - low, 1e-6)
            mesh.uv_layers[0].data[loop.index].uv = (1 - q[0], q[2])
    mesh.transform(ob.matrix_world)
    if ob.matrix_world.determinant() < 0:
        mesh.flip_normals()
    new = bpy.data.objects.new("P_" + ob.name, mesh)
    bpy.context.scene.collection.objects.link(new)
    fresh.append((group_of(ob.name), new))
for ob in parts:
    bpy.data.objects.remove(ob)

# ---- the livery first, while everything is still where the effects expect it
painted = []
for group, ob in fresh:
    select([ob])
    if len(ob.data.materials) > 1:
        bpy.ops.mesh.separate(type="MATERIAL")
    painted += [(group, o) for o in bpy.context.selected_objects]
sheets = {}
for group, ob in painted:
    used = ob.data.materials[ob.data.polygons[0].material_index] if len(ob.data.polygons) else None
    if used is None:
        bpy.data.objects.remove(ob)
        continue
    ob.data.materials.clear()
    ob.data.materials.append(used)
    for p in ob.data.polygons:
        p.material_index = 0
    sheets.setdefault((group, used.name), []).append(ob)
joined = {}
for key, obs in sheets.items():
    select(obs)
    if len(obs) > 1:
        bpy.ops.object.join()
    joined[key] = bpy.context.view_layer.objects.active
print("PIECES", sorted((g, m, len(o.data.polygons)) for (g, m), o in joined.items()))
for (group, name), ob in joined.items():
    if name == "Paint_Body":
        assert group == "Body", group
        bake_paint(ob)

made = {name: material(name, *look) for name, look in PLAIN.items()}
glow = material("Light_Red", (.6, .004, .004), .3, 0, 1)
glow.node_tree.nodes["Principled BSDF"].inputs["Emission Color"].default_value = (1, .012, .006, 1)
glow.node_tree.nodes["Principled BSDF"].inputs["Emission Strength"].default_value = 1.1
made["Light_Red"] = glow
glass = material("Visor_Tint", (.03, .035, .04), .05, 0, 0)
glass.node_tree.nodes["Principled BSDF"].inputs["Alpha"].default_value = .3
made["Visor_Tint"] = glass
screen = material("Screen", (.004, .004, .005), .12, 0, 0)
picture = screen.node_tree.nodes.new("ShaderNodeTexImage")
picture.image = bpy.data.images["dash.png"]
picture.image.colorspace_settings.name = "sRGB"
b = screen.node_tree.nodes["Principled BSDF"]
screen.node_tree.links.new(picture.outputs[0], b.inputs["Emission Color"])
b.inputs["Emission Strength"].default_value = 1.6
made["Screen"] = screen

groups = {}
for (group, name), ob in joined.items():
    if name != "Paint_Body":
        ob.data.materials[0] = made[name]
    for layer in ob.data.uv_layers:
        layer.name = "UVMap"
        break
    groups.setdefault(group, []).append(ob)

final = []
for group, obs in groups.items():
    select(obs)
    if len(obs) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = ob.data.name = group
    at = Matrix.Identity(4)
    if group == "SteeringWheel":
        # Local z runs along the column, towards the driver, so turning the wheel is a turn about z.
        corners = np.array([v.co for v in ob.data.vertices])
        middle = Vector((0, float(corners[:, 1].min() + corners[:, 1].max()) / 2, float(corners[:, 2].min() + corners[:, 2].max()) / 2))
        at = Matrix.Translation(middle)
    elif group != "Body":
        at = Matrix.Translation(HUBS[group[-2:]])
    ob.data.transform(at.inverted())
    if group == "Body":
        ob.data.transform(Matrix.Diagonal((1, STRETCH, 1, 1)))
    else:
        at.translation.y *= STRETCH
    ob.matrix_world = Matrix.Rotation(np.pi, 4, "Z") @ at
    final.append(ob)
    print("NODE", group, len(ob.data.polygons), [round(v, 3) for v in ob.matrix_world.translation])

select(final)
bpy.ops.export_scene.gltf(filepath=OUT, export_format="GLB", use_selection=True, export_apply=False, export_yup=True,
                          export_animations=False, export_image_format="AUTO", export_tangents=False)
print("DONE", OUT)

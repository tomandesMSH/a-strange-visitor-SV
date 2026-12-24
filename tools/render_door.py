"""Renders the door animation used by the encounter screen. All geometry and materials are procedural.

blender -b --factory-startup -P tools/render_door.py -- <output folder> [samples] [comma-separated frames]
"""
import math, random, sys
import bpy

args = sys.argv[sys.argv.index("--") + 1:]
OUT = args[0]
SAMPLES = int(args[1]) if len(args) > 1 else 128
FRAMES = 60
ONLY = [int(p) for p in args[2].split(",")] if len(args) > 2 else range(FRAMES)

DOOR_W, DOOR_H, DOOR_T = 0.92, 2.06, 0.045
random.seed(4)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def material(name, base, rough, metallic=0.0):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*base, 1)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metallic
    return mat, mat.node_tree, bsdf


def wood(name, dark, light, grain_axis, rough=0.5, bump=0.25, scale=1.0):
    """Wood with long grain, fine pores, and uneven varnish. Object coordinates keep it glued to moving parts."""
    mat, tree, bsdf = material(name, light, rough)
    n, l = tree.nodes, tree.links
    coord = n.new("ShaderNodeTexCoord")
    info = n.new("ShaderNodeObjectInfo")
    shift = n.new("ShaderNodeVectorMath"); shift.operation = "ADD"
    spread = n.new("ShaderNodeVectorMath"); spread.operation = "SCALE"; spread.inputs["Scale"].default_value = 37
    rnd = n.new("ShaderNodeCombineXYZ")
    for axis in "XYZ":
        l.new(info.outputs["Random"], rnd.inputs[axis])
    l.new(rnd.outputs[0], spread.inputs[0])
    l.new(coord.outputs["Object"], shift.inputs[0]); l.new(spread.outputs[0], shift.inputs[1])

    def stretched(freq, along, detail, distortion):
        mapping = n.new("ShaderNodeMapping")
        s = [freq * scale] * 3
        s[grain_axis] = along * scale
        mapping.inputs["Scale"].default_value = s
        l.new(shift.outputs[0], mapping.inputs["Vector"])
        tex = n.new("ShaderNodeTexNoise")
        tex.inputs["Scale"].default_value = 1
        tex.inputs["Detail"].default_value = detail
        tex.inputs["Distortion"].default_value = distortion
        l.new(mapping.outputs[0], tex.inputs["Vector"])
        return tex.outputs[0]

    rings, pores, wear = stretched(16, 1.1, 6, 1.6), stretched(210, 5, 3, 0), stretched(3, 2, 5, 0.4)
    mix = n.new("ShaderNodeMath"); mix.operation = "MULTIPLY_ADD"
    mix.inputs[1].default_value = 0.35
    l.new(pores, mix.inputs[0]); l.new(rings, mix.inputs[2])
    ramp = n.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position, ramp.color_ramp.elements[1].position = 0.5, 0.86
    ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (*dark, 1), (*light, 1)
    l.new(mix.outputs[0], ramp.inputs[0]); l.new(ramp.outputs[0], bsdf.inputs["Base Color"])
    rr = n.new("ShaderNodeMapRange")
    rr.inputs["To Min"].default_value, rr.inputs["To Max"].default_value = rough - 0.18, rough + 0.22
    l.new(wear, rr.inputs["Value"]); l.new(rr.outputs[0], bsdf.inputs["Roughness"])
    b = n.new("ShaderNodeBump")
    b.inputs["Strength"].default_value = bump; b.inputs["Distance"].default_value = 0.004
    l.new(mix.outputs[0], b.inputs["Height"]); l.new(b.outputs[0], bsdf.inputs["Normal"])
    return mat


def plaster():
    mat, tree, bsdf = material("plaster", (0.2, 0.19, 0.17), 0.9)
    n, l = tree.nodes, tree.links
    coord = n.new("ShaderNodeTexCoord")
    big, small = n.new("ShaderNodeTexNoise"), n.new("ShaderNodeTexNoise")
    big.inputs["Scale"].default_value, small.inputs["Scale"].default_value = 1.7, 45
    big.inputs["Detail"].default_value = small.inputs["Detail"].default_value = 8
    l.new(coord.outputs["Object"], big.inputs["Vector"]); l.new(coord.outputs["Object"], small.inputs["Vector"])
    ramp = n.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position, ramp.color_ramp.elements[1].position = 0.35, 0.7
    ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (0.15, 0.138, 0.12, 1), (0.23, 0.215, 0.19, 1)
    l.new(big.outputs[0], ramp.inputs[0]); l.new(ramp.outputs[0], bsdf.inputs["Base Color"])
    b = n.new("ShaderNodeBump"); b.inputs["Strength"].default_value = 0.35; b.inputs["Distance"].default_value = 0.006
    l.new(small.outputs[0], b.inputs["Height"]); l.new(b.outputs[0], bsdf.inputs["Normal"])
    return mat


def box(name, center, size, mat, parent=None, bevel=0.004):
    bpy.ops.mesh.primitive_cube_add(size=1, location=center)
    ob = bpy.context.object
    ob.name = name
    ob.scale = size
    bpy.ops.object.transform_apply(location=False, scale=True)
    if bevel:
        mod = ob.modifiers.new("bevel", "BEVEL"); mod.width = bevel; mod.segments = 3
    ob.data.materials.append(mat)
    if parent:
        ob.parent = parent
    return ob


def cylinder(name, center, radius, depth, rotation, mat, parent=None):
    bpy.ops.mesh.primitive_cylinder_add(radius=radius, depth=depth, location=center, rotation=rotation, vertices=48)
    ob = bpy.context.object
    ob.name = name
    mod = ob.modifiers.new("bevel", "BEVEL"); mod.width = min(radius, depth) * 0.2; mod.segments = 3
    bpy.ops.object.shade_smooth()
    ob.data.materials.append(mat)
    if parent:
        ob.parent = parent
    return ob


oak_v = wood("door upright", (0.035, 0.014, 0.006), (0.19, 0.085, 0.034), 2, 0.42)
oak_h = wood("door rail", (0.035, 0.014, 0.006), (0.18, 0.08, 0.032), 0, 0.42)
trim_v = wood("trim upright", (0.02, 0.009, 0.005), (0.1, 0.046, 0.022), 2, 0.5)
trim_h = wood("trim rail", (0.02, 0.009, 0.005), (0.1, 0.046, 0.022), 0, 0.5)
planks = wood("floor", (0.025, 0.012, 0.006), (0.15, 0.075, 0.036), 1, 0.4, 0.35)
wall = plaster()
brass = material("brass", (0.55, 0.36, 0.13), 0.3, 1)[0]
iron = material("iron", (0.05, 0.045, 0.04), 0.5, 1)[0]
void = material("hall", (0.05, 0.055, 0.065), 0.95)[0]

# room
half = DOOR_W / 2
box("wall left", (-half - 2.02, 0.1, 1.6), (4, 0.2, 3.2), wall, bevel=0)
box("wall right", (half + 2.02, 0.1, 1.6), (4, 0.2, 3.2), wall, bevel=0)
box("wall top", (0, 0.1, DOOR_H + 0.62), (DOOR_W + 0.05, 0.2, 1.2), wall, bevel=0)
x = -4.0
while x < 4:
    w = random.uniform(0.13, 0.17)
    y = random.uniform(-0.8, 0.8)
    for start in (-4.2 + y, -1.4 + y, 1.4 + y, 4.2 + y, 7 + y, 9.8 + y):
        box("plank", (x + w / 2, start, -0.015 + random.uniform(-0.0012, 0.0012)), (w - 0.004, 2.794, 0.03), planks, bevel=0.003)
    x += w
box("under floor", (0, 0, -0.06), (9, 24, 0.04), void, bevel=0)

# casing and skirting
for side in (-1, 1):
    box("jamb", (side * (half + 0.012), 0.1, DOOR_H / 2), (0.024, 0.22, DOOR_H), trim_v)
    box("casing", (side * (half + 0.075), -0.014, DOOR_H / 2 + 0.05), (0.13, 0.028, DOOR_H + 0.1), trim_v, bevel=0.008)
    box("casing edge", (side * (half + 0.13), -0.024, DOOR_H / 2 + 0.05), (0.026, 0.03, DOOR_H + 0.1), trim_v, bevel=0.01)
    box("skirting", (side * (half + 2.14), -0.012, 0.085), (4, 0.024, 0.17), trim_h, bevel=0.008)
box("head", (0, 0.1, DOOR_H + 0.012), (DOOR_W + 0.05, 0.22, 0.024), trim_h)
box("head casing", (0, -0.016, DOOR_H + 0.08), (DOOR_W + 0.3, 0.034, 0.14), trim_h, bevel=0.008)
box("cornice", (0, -0.03, DOOR_H + 0.163), (DOOR_W + 0.36, 0.07, 0.03), trim_h, bevel=0.01)

# hall behind the door
box("hall left", (-0.95, 4.6, 1.4), (0.1, 8.8, 2.9), void, bevel=0)
box("hall right", (0.95, 4.6, 1.4), (0.1, 8.8, 2.9), void, bevel=0)
box("hall ceiling", (0, 4.6, 2.8), (2, 8.8, 0.1), void, bevel=0)
box("hall end", (0, 8.9, 1.4), (2, 0.1, 2.9), void, bevel=0)

# the door hangs on an empty at its hinge, and swings into the room
bpy.ops.object.empty_add(location=(0, 0, 0))
hinge = bpy.context.object
d = hinge
stile, y = 0.125, DOOR_T / 2
box("stile hinge", (stile / 2 + 0.004, y, DOOR_H / 2), (stile, DOOR_T, DOOR_H - 0.012), oak_v, d)
box("stile latch", (DOOR_W - stile / 2 - 0.004, y, DOOR_H / 2), (stile, DOOR_T, DOOR_H - 0.012), oak_v, d)
rails = [(0.13, 0.25), (0.93, 0.17), (1.52, 0.11), (1.985, 0.135)]
for z, h in rails:
    box("rail", (DOOR_W / 2, y, z), (DOOR_W - stile * 2 - 0.008, DOOR_T, h), oak_h, d)
for (z0, h0), (z1, h1) in zip(rails, rails[1:]):
    lo, hi = z0 + h0 / 2, z1 - h1 / 2
    box("muntin", (DOOR_W / 2, y, (lo + hi) / 2), (0.1, DOOR_T, hi - lo), oak_v, d)
    inner = (DOOR_W - stile * 2 - 0.008 - 0.1) / 2
    for side in (-1, 1):
        cx = DOOR_W / 2 + side * (0.05 + inner / 2)
        box("panel", (cx, y, (lo + hi) / 2), (inner + 0.01, 0.014, hi - lo + 0.01), oak_v, d, 0)
        box("raised field", (cx, y, (lo + hi) / 2), (inner - 0.07, 0.034, hi - lo - 0.07), oak_v, d, 0.0095)
for z in (0.25, 1.03, 1.8):
    cylinder("hinge pin", (0.0, -0.006, z), 0.008, 0.1, (0, 0, 0), iron, d)
kx, kz = DOOR_W - 0.068, 0.99
box("key plate", (kx, -0.002, kz - 0.03), (0.046, 0.005, 0.2), brass, d, 0.002)
box("keyhole", (kx, -0.0048, kz - 0.085), (0.007, 0.002, 0.024), iron, d, 0.001)
cylinder("knob neck", (kx, -0.025, kz), 0.01, 0.05, (math.pi / 2, 0, 0), brass, d)
bpy.ops.mesh.primitive_uv_sphere_add(radius=0.029, location=(kx, -0.06, kz), segments=48, ring_count=24)
knob = bpy.context.object
knob.scale = (1, 0.72, 1); bpy.ops.object.shade_smooth(); knob.data.materials.append(brass); knob.parent = d
hinge.location = (-half, 0.0, 0.004)


def light(kind, location, target, energy, color, size):
    data = bpy.data.lights.new("light", kind)
    data.energy, data.color = energy, color
    if kind == "AREA":
        data.shape = "RECTANGLE"; data.size, data.size_y = size
    else:
        data.shadow_soft_size = size
    ob = bpy.data.objects.new("light", data)
    scene.collection.objects.link(ob)
    ob.location = location
    direction = [t - s for t, s in zip(target, location)]
    from mathutils import Vector
    ob.rotation_euler = Vector(direction).to_track_quat("-Z", "Y").to_euler()
    ob.visible_camera = False
    return ob


light("AREA", (0.1, 3.0, 2.7), (0, -1.2, 0), 120, (0.62, 0.76, 1.0), (0.5, 0.3))   # cold light from the hall
light("AREA", (-2.2, -3.2, 2.0), (0.2, 0, 1.0), 60, (1.0, 0.62, 0.34), (0.35, 0.35))      # bedside lamp

# thin haze, so the light from the hall is visible in the air
bpy.ops.mesh.primitive_cube_add(size=1, location=(0, 1.2, 1.4))
haze = bpy.context.object
haze.scale = (8, 13, 3.1)
fog = bpy.data.materials.new("haze"); fog.use_nodes = True
fog.node_tree.nodes.clear()
scatter = fog.node_tree.nodes.new("ShaderNodeVolumeScatter")
scatter.inputs["Density"].default_value = 0.055; scatter.inputs["Anisotropy"].default_value = 0.45
out = fog.node_tree.nodes.new("ShaderNodeOutputMaterial")
fog.node_tree.links.new(scatter.outputs[0], out.inputs["Volume"])
haze.data.materials.append(fog)

scene.world = bpy.data.worlds.new("world")
scene.world.color = (0, 0, 0)

cam = bpy.data.cameras.new("camera")
cam.lens = 27
cam_ob = bpy.data.objects.new("camera", cam)
scene.collection.objects.link(cam_ob)
cam_ob.location = (0.1, -3.7, 1.45)
cam_ob.rotation_euler = (math.radians(81), 0, math.radians(1.2))
scene.camera = cam_ob


def door_angle(t):
    """The door pops off its latch, hesitates, then swings with a little friction."""
    def ease(v):
        v = min(1, max(0, v))
        return v * v * (3 - 2 * v)
    crack = 5.5 * ease((t - 0.05) / 0.1)
    swing = 101 * ease((t - 0.24) / 0.76) ** 1.15
    stick = 0.7 * math.sin(t * 46) * ease((t - 0.24) / 0.1) * (1 - ease((t - 0.6) / 0.3))
    return crack + swing + stick


scene.render.engine = "CYCLES"
prefs = bpy.context.preferences.addons["cycles"].preferences
for backend in ("OPTIX", "CUDA"):
    try:
        prefs.compute_device_type = backend
        prefs.get_devices()
        break
    except TypeError:
        continue
for device in prefs.devices:
    device.use = device.type != "CPU"
scene.cycles.device = "GPU"
scene.cycles.samples = SAMPLES
scene.cycles.use_adaptive_sampling = True
scene.cycles.use_denoising = True
scene.cycles.denoising_use_gpu = True
scene.cycles.max_bounces = 6
scene.cycles.volume_bounces = 1
scene.cycles.sample_clamp_indirect = 3
scene.render.use_persistent_data = True
scene.render.resolution_x, scene.render.resolution_y = 1280, 720
scene.render.image_settings.file_format = "JPEG"
scene.render.image_settings.quality = 88

for frame in ONLY:
    t = frame / (FRAMES - 1)
    # rotating clockwise swings the free edge toward the camera
    hinge.rotation_euler = (0, 0, -math.radians(door_angle(t)))
    knob.rotation_euler = (0, math.radians(35 * max(0, 1 - abs(t - 0.05) / 0.05)), 0)
    scene.render.filepath = f"{OUT}/{frame:02d}.jpg"
    bpy.ops.render.render(write_still=True)

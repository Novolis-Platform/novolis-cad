import bpy, json, sys, os, hashlib, time, shutil
from mathutils import Vector, Matrix

start = time.monotonic()
job, worker = sys.argv[-2:]
folder = os.path.dirname(job)
with open(job, encoding="utf8") as stream:
    request = json.load(stream)
data = request["scene"]
options = request["options"]
indices = request["batches"][int(worker)]
views = data.pop("views")
if [v[0] for v in views] != request["names"]:
    raise ValueError("Unexpected frame names")
cache = request["cache"]
device = request["device"]
bpy.ops.wm.read_factory_settings(use_empty=True)
s = bpy.context.scene
s.render.engine = "CYCLES"
s.cycles.samples = options["Samples"]
s.render.use_persistent_data = True
s.cycles.max_bounces = options["Bounces"]
s.cycles.use_denoising = True
s.cycles.use_adaptive_sampling = options["NoiseThreshold"] > 0
s.cycles.adaptive_threshold = options["NoiseThreshold"]
s.cycles.seed = 0
s.cycles.use_animated_seed = False
prefs = bpy.context.preferences.addons["cycles"].preferences
gpu = False
if device != "Cpu":
    try:
        prefs.compute_device_type = "OPTIX"
        prefs.get_devices()
        gpu = any(d.type == "OPTIX" for d in prefs.devices)
    except TypeError:
        pass
    if not gpu and device != "Auto":
        raise RuntimeError("OptiX requested but unavailable")
if gpu:
    for d in prefs.devices:
        d.use = d.type == "OPTIX" or (device == "Hybrid" and d.type == "CPU")
    s.cycles.device = "GPU"
else:
    s.cycles.device = "CPU"
s.cycles.denoiser = "OPTIX" if gpu and options["GpuDenoise"] else "OPENIMAGEDENOISE"
s.render.resolution_x = options["Width"]
s.render.resolution_y = options["Height"]
print(
    "CAD_DEVICE",
    worker,
    s.cycles.device,
    s.cycles.denoiser,
    [d.name for d in prefs.devices if d.use] if gpu else ["CPU"],
    flush=True,
)


def digest(path):
    with open(path, "rb") as stream:
        return hashlib.sha256(stream.read()).hexdigest()


def key(value):
    return hashlib.sha256(
        json.dumps(value, separators=(",", ":"), sort_keys=True).encode()
    ).hexdigest()


def deliver(i, source, status):
    target = os.path.join(folder, views[i][0] + ".png")
    tmp = target + "." + str(os.getpid()) + ".tmp"
    try:
        shutil.copyfile(source, tmp)
        os.replace(tmp, target)
    finally:
        if os.path.exists(tmp):
            os.remove(tmp)
    print(
        "CAD_READY", i, status, worker, round(time.monotonic() - start, 3), flush=True
    )


pending = []
if cache:
    os.makedirs(cache, exist_ok=True)
    quality = {
        k: v
        for k, v in options.items()
        if k not in ("Workers", "Shard", "Shards", "CacheDirectory")
    }
    textures = {
        path for o in data["objects"] for key, path in o["material"].items()
        if path and (key == "Texture" or key.endswith("Map"))
    }
    fingerprint = key(
        [
            digest(__file__),
            bpy.app.version_string,
            str(bpy.app.build_hash),
            quality,
            s.cycles.device,
            s.cycles.denoiser,
            data,
            {t: digest(os.path.join(folder, t)) for t in textures},
        ]
    )
for i in indices:
    entry = None
    if cache:
        entry = os.path.join(cache, key([fingerprint, views[i][1:]]))
        if os.path.isfile(entry + ".sha256") and os.path.isfile(entry + ".png"):
            with open(entry + ".sha256") as meta:
                if digest(entry + ".png") == meta.read():
                    deliver(i, entry + ".png", "cached")
                    continue
    pending.append((i, entry))

if not pending:
    print("CAD_CACHE_COMPLETE", flush=True)
else:
    s.render.resolution_percentage = 100
    s.render.image_settings.file_format = "PNG"
    s.view_settings.view_transform = "AgX"
    s.view_settings.look = "AgX - Medium High Contrast"
    env = data.pop("environment", None) or {}
    sky = env.get("skyColor") or [0.46, 0.58, 0.74]
    sky_strength = float(env.get("skyStrength") if env.get("skyStrength") is not None else 0.42)
    s.world = bpy.data.worlds.new("World")
    s.world.use_nodes = True
    background = s.world.node_tree.nodes["Background"]
    background.inputs[0].default_value = (float(sky[0]), float(sky[1]), float(sky[2]), 1.0)
    background.inputs[1].default_value = sky_strength
    def link(obj):
        s.collection.objects.link(obj)
        return obj

    sun_dir = env.get("sunDirection") or [0.42, -0.46, 0.78]
    sun = bpy.data.lights.new("Sun", "SUN")
    sun.energy = float(env.get("sunIrradiance") if env.get("sunIrradiance") is not None else 4.2)
    sun.angle = 0.009
    sun_obj = link(bpy.data.objects.new("Sun", sun))
    sun_obj.visible_camera = False
    toward = Vector((float(sun_dir[0]), float(sun_dir[1]), float(sun_dir[2])))
    if toward.length < 1e-6:
        toward = Vector((0.42, -0.46, 0.78))
    sun_obj.rotation_euler = (-toward.normalized()).to_track_quat("-Z", "Y").to_euler()

    materials = {}

    images = {}

    def num(style, key, default=0):
        value = style.get(key, default)
        return default if value is None else value

    def apply_finish(material, bs, style):
        if "Coat Weight" in bs.inputs:
            bs.inputs["Coat Weight"].default_value = num(style, "Coat")
        if "Sheen Weight" in bs.inputs:
            bs.inputs["Sheen Weight"].default_value = num(style, "Sheen")
        transmission = num(style, "Transmission")
        alpha = num(style, "Alpha", 1)
        # Raster alpha is coverage. Cycles glass uses Transmission Weight; keep opacity.
        if transmission > 0.01:
            alpha = 1
        if "Transmission Weight" in bs.inputs:
            bs.inputs["Transmission Weight"].default_value = transmission
        if "IOR" in bs.inputs:
            bs.inputs["IOR"].default_value = num(style, "Ior", 1.5)
        if "Alpha" in bs.inputs:
            bs.inputs["Alpha"].default_value = alpha
        if "Anisotropic" in bs.inputs:
            bs.inputs["Anisotropic"].default_value = num(style, "Anisotropy")
        if transmission > 0.01 or alpha < 0.999:
            material.blend_method = "HASHED"
            material.use_backface_culling = False

    def paint(mesh, rgb, n, style):
        key = (rgb, json.dumps(style, sort_keys=True))
        if not style["Texture"] and key in materials:
            mesh.materials.append(materials[key])
            return
        m = bpy.data.materials.new(style["Surface"] or n)
        if m.node_tree is None:
            m.use_nodes = True
        mesh.materials.append(m)
        bs = m.node_tree.nodes.get("Principled BSDF")
        color = [((rgb >> k & 255) / 255) ** 2.2 for k in (16, 8, 0)] + [1]
        bs.inputs["Base Color"].default_value = color
        bs.inputs["Metallic"].default_value = style["Metallic"]
        bs.inputs["Roughness"].default_value = style["Roughness"]
        bs.inputs["Emission Color"].default_value = color
        bs.inputs["Emission Strength"].default_value = style["Emission"]
        apply_finish(m, bs, style)
        if style["Texture"]:
            nodes = m.node_tree.nodes
            wire = m.node_tree.links.new

            def image(path, linear=False):
                tag = (path, linear)
                if tag not in images:
                    img = bpy.data.images.load(os.path.join(folder, path))
                    if linear:
                        img.colorspace_settings.name = "Non-Color"
                    images[tag] = img
                t = nodes.new("ShaderNodeTexImage")
                t.image = images[tag]
                if style.get("Decal"):
                    t.extension = "CLIP"
                return t

            uv = mesh.uv_layers.new()
            coords = style["UV"]
            per_corner = len(coords) == len(mesh.loops)
            for loop in mesh.loops:
                # Mesh faces reverse CAD winding for Blender. Look-atlas UVs are
                # image-space with V down, while Blender V grows upward.
                source = loop.index
                if per_corner:
                    source = (loop.index // 3) * 3 + (2 - loop.index % 3)
                u, v = coords[source if per_corner else loop.vertex_index]
                if style.get("Decal"):
                    v = 1 - v
                uv.data[loop.index].uv = (u, v)
            t = image(style["Texture"])
            base = t.outputs["Color"]
            if style.get("Decal"):
                mix = nodes.new("ShaderNodeMixRGB")
                wire(t.outputs["Alpha"], mix.inputs[0])
                mix.inputs[1].default_value = color
                wire(base, mix.inputs[2])
                base = mix.outputs[0]
            else:
                bs.inputs["Specular IOR Level"].default_value = 0.09
            wire(base, bs.inputs["Base Color"])
            for prop in ("Metallic", "Roughness"):
                if style.get(prop + "Map"):
                    wire(image(style[prop + "Map"], True).outputs["Color"], bs.inputs[prop])
            if style.get("NormalMap"):
                normal = nodes.new("ShaderNodeNormalMap")
                wire(image(style["NormalMap"], True).outputs["Color"], normal.inputs["Color"])
                wire(normal.outputs[0], bs.inputs["Normal"])
            glow = image(style["EmissionMap"]).outputs["Color"] if style.get("EmissionMap") else base
            wire(glow, bs.inputs["Emission Color"])
        else:
            materials[key] = m
            if style["GrainMm"] > 0:
                nodes = m.node_tree.nodes
                connect = m.node_tree.links.new
                position = nodes.new("ShaderNodeNewGeometry").outputs["Position"]
                noise = nodes.new("ShaderNodeTexNoise")
                noise.inputs["Scale"].default_value = 1000 / style["GrainMm"]
                noise.inputs["Detail"].default_value = 2
                connect(position, noise.inputs["Vector"])
                rough = nodes.new("ShaderNodeMapRange")
                rough.inputs["To Min"].default_value = max(0, style["Roughness"] - 0.12)
                rough.inputs["To Max"].default_value = min(1, style["Roughness"] + 0.12)
                connect(noise.outputs["Fac"], rough.inputs["Value"])
                connect(rough.outputs["Result"], bs.inputs["Roughness"])
                bump = nodes.new("ShaderNodeBump")
                bump.inputs["Strength"].default_value = 0.32
                bump.inputs["Distance"].default_value = style["ReliefMm"] / 1000
                connect(noise.outputs["Fac"], bump.inputs["Height"])
                connect(bump.outputs["Normal"], bs.inputs["Normal"])

    keep = data.pop("keep", None)
    light_keep = data.pop("lightKeep", None)
    built = []
    for e in data.pop("objects"):
        n = e["n"]
        ix = e["ix"]
        style = e["material"]
        mesh = bpy.data.meshes.new(n)
        mesh.from_pydata(
            e["v"], [], [ix[j : j + 3][::-1] for j in range(0, len(ix), 3)]
        )
        o = link(bpy.data.objects.new(n, mesh))
        paint(mesh, e["rgb"], n, style)
        if style["Bevel"]:
            mod = o.modifiers.new("Edge highlights", "BEVEL")
            mod.width = style["Bevel"]
            mod.segments = 4
            mod.limit_method = "ANGLE"
            o.modifiers.new("Normals", "WEIGHTED_NORMAL")
        built.append(o)
    lamps = []
    for pos, target, watts, w, h, tint in data["lights"]:
        name = "Area"
        l = bpy.data.lights.new(name, "AREA")
        l.shape = "RECTANGLE"
        l.size = w
        l.size_y = h
        l.energy = watts
        l.color = tint
        o = link(bpy.data.objects.new(name, l))
        o.location = pos
        o.rotation_euler = (
            (Vector(target) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
        )
        o.visible_camera = False
        lamps.append(o)
    cam = bpy.data.cameras.new("Review")
    s.camera = link(bpy.data.objects.new("Review", cam))
    # Raylib screen-right is cross(worldUp, forward); Blender is right-handed.
    s.camera.scale = (-1, 1, 1)
    cam.clip_start = 0.025
    cam.sensor_fit = "HORIZONTAL"
    cam.sensor_width = 36
    for i, entry in pending:
        entry_view = views[i]
        label, pos, aim, lens, watts = entry_view[:5]
        near = entry_view[5] if len(entry_view) > 5 and entry_view[5] else 0.025
        far = entry_view[6] if len(entry_view) > 6 and entry_view[6] else 0
        up = entry_view[7] if len(entry_view) > 7 else None
        aspect = entry_view[8] if len(entry_view) > 8 else 0
        if keep is not None:
            visible = set(keep[i])
            for j, obj in enumerate(built):
                hidden = j not in visible
                obj.hide_render = hidden
                obj.hide_viewport = hidden
        if light_keep is not None:
            visible = set(light_keep[i])
            for j, obj in enumerate(lamps):
                hidden = j not in visible
                obj.hide_render = hidden
                obj.hide_viewport = hidden
        cam.lens = lens
        cam.clip_start = near
        if far:
            cam.clip_end = far
        if aspect:
            s.render.resolution_x = options["Width"]
            s.render.resolution_y = max(4, int(round(options["Width"] / aspect)))
            if s.render.resolution_y % 2:
                s.render.resolution_y += 1
        else:
            s.render.resolution_x = options["Width"]
            s.render.resolution_y = options["Height"]
        s.camera.location = pos
        # CAD +Y is Blender +Z. Vertical views use CAD +Z (Blender -Y) so the bow stays at the top.
        forward = (Vector(aim) - Vector(pos)).normalized()
        if up:
            world_up = Vector(up)
        elif abs(forward.z) > 0.98:
            world_up = Vector((0.0, -1.0, 0.0))
        else:
            world_up = Vector((0.0, 0.0, 1.0))
        if world_up.length < 1e-8:
            world_up = Vector((0.0, 0.0, 1.0))
        else:
            world_up.normalize()
        right = forward.cross(world_up)
        if right.length < 1e-8:
            world_up = Vector((0.0, -1.0, 0.0))
            right = forward.cross(world_up)
        right.normalize()
        cam_up = right.cross(forward).normalized()
        s.camera.rotation_mode = "QUATERNION"
        basis = Matrix(
            (
                (right.x, cam_up.x, -forward.x, pos[0]),
                (right.y, cam_up.y, -forward.y, pos[1]),
                (right.z, cam_up.z, -forward.z, pos[2]),
                (0.0, 0.0, 0.0, 1.0),
            )
        )
        s.camera.matrix_world = basis
        s.camera.scale = (-1, 1, 1)
        bpy.context.view_layer.update()
        temp = (entry or job) + "." + str(os.getpid())
        s.render.filepath = temp + ".png"
        try:
            bpy.ops.render.render(write_still=True)
            if entry:
                with open(temp + ".sha256", "w") as meta:
                    meta.write(digest(temp + ".png"))
                os.replace(temp + ".png", entry + ".png")
                os.replace(temp + ".sha256", entry + ".sha256")
            deliver(i, (entry or temp) + ".png", "rendered")
        finally:
            for ext in (".png", ".sha256"):
                if os.path.exists(temp + ext):
                    os.remove(temp + ext)

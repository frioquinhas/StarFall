# Turns an AI-generated GLB (TRELLIS.2, ExternalAssets/ai3d/out) into a STARFALL prop:
#   Assets/Starfall/Art/Resources/StarfallArt/Props/<id>/<id>.fbx  (one mesh, material "AI_<id>")
#   <id>_A.png  sRGB albedo (alpha = opacity)
#   <id>_M.png  HDRP mask: R metal, G AO=1, B detail=1, A smoothness
# Unity side: Starfall.Art.AiArt.Prop("<id>") builds the HDRP/Lit material from those two textures.
# run:  blender -b -P Tools/Blender/art/import_ai_glb.py -- <in.glb> <id> [length_m]
import bpy, os, sys
import numpy as np

argv = sys.argv[sys.argv.index("--") + 1:]
src, ident = argv[0], argv[1]
length = float(argv[2]) if len(argv) > 2 else 0.0
root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
out = os.path.join(root, "Assets", "Starfall", "Art", "Resources", "StarfallArt", "Props", ident)
os.makedirs(out, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=src)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in bpy.context.scene.objects: o.select_set(o in meshes)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1: bpy.ops.object.join()
ob = bpy.context.view_layer.objects.active
ob.parent = None
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
ob.name = ident

# drop background slabs: big, paper-thin loose pieces the cutout left behind (e.g. a planet behind the ship)
import bmesh
bm = bmesh.new(); bm.from_mesh(ob.data); bm.verts.ensure_lookup_table()
allc = [v.co for v in bm.verts]
span = max(max(c[i] for c in allc) - min(c[i] for c in allc) for i in range(3))
seen = set(); kill = []
for v0 in bm.verts:
    if v0.index in seen: continue
    isl = []; stack = [v0]; seen.add(v0.index)
    while stack:
        v = stack.pop(); isl.append(v)
        for e in v.link_edges:
            o = e.other_vert(v)
            if o.index not in seen: seen.add(o.index); stack.append(o)
    ext = sorted(max(v.co[i] for v in isl) - min(v.co[i] for v in isl) for i in range(3))
    if ext[2] > .3 * span and ext[0] < .02 * ext[2]: kill += isl
if kill:
    print("removed slab verts", len(kill))
    bmesh.ops.delete(bm, geom=kill, context="VERTS"); bm.to_mesh(ob.data)
bm.free()

# optional rescale so the longest side is `length` metres, then pivot at bottom centre
import mathutils
vs = [ob.matrix_world @ v.co for v in ob.data.vertices]
mn = mathutils.Vector((min(v.x for v in vs), min(v.y for v in vs), min(v.z for v in vs)))
mx = mathutils.Vector((max(v.x for v in vs), max(v.y for v in vs), max(v.z for v in vs)))
s = length / max(mx - mn) if length > 0 else 1.0
c = (mn + mx) / 2; c.z = mn.z
for v in ob.data.vertices: v.co = (v.co - c) * s

# vehicles ("ship" in argv): long axis along Blender -Y (Unity +Z after export), nose = the thinner end
if "ship" in argv:
    from math import pi
    co = np.array([v.co[:] for v in ob.data.vertices])
    if np.ptp(co[:, 0]) > np.ptp(co[:, 1]):
        co = np.stack([-co[:, 1], co[:, 0], co[:, 2]], -1)   # rotate 90° about Z
    y = co[:, 1]; lo, hi = y.min(), y.max(); band = (hi - lo) * .15
    def girth(sel):
        p = co[sel]; return np.ptp(p[:, 0]) * np.ptp(p[:, 2]) if len(p) > 3 else 0
    if girth(y > hi - band) < girth(y < lo + band): co[:, :2] *= -1   # thinner end goes to -Y
    for v, c2 in zip(ob.data.vertices, co): v.co = c2
    mx = mathutils.Vector(tuple(np.ptp(co, 0) / s)); mn = mathutils.Vector((0, 0, 0))
print("size m", tuple(round(x * s, 2) for x in (mx - mn)), "tris", len(ob.data.polygons))

# textures from the glTF material
mat = ob.data.materials[0]
nodes = mat.node_tree.nodes
bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")

def tex_of(sock):
    seen = set(); stack = [l.from_node for l in sock.links]
    while stack:
        n = stack.pop()
        if n in seen: continue
        seen.add(n)
        if n.type == "TEX_IMAGE": return n.image
        for i in n.inputs: stack += [l.from_node for l in i.links]
    return None

def px(img):
    w, h = img.size
    a = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(a)
    return a.reshape(h, w, 4), w, h

def save(arr, w, h, name, colorspace):
    im = bpy.data.images.new(name, w, h, alpha=True, float_buffer=False)
    im.colorspace_settings.name = colorspace
    im.pixels.foreach_set(arr.astype(np.float32).ravel())
    im.filepath_raw = os.path.join(out, name + ".png"); im.file_format = "PNG"; im.save()
    return im

base = tex_of(bsdf.inputs["Base Color"])
a, w, h = px(base)
alpha_img = tex_of(bsdf.inputs["Alpha"])
if alpha_img is not None and alpha_img != base:
    al, _, _ = px(alpha_img); a[..., 3] = al[..., 0]
albedo = save(a, w, h, ident + "_A", "sRGB")

# glow map: the concept art paints engines, lamps and windows as very bright or saturated cyan/orange spots;
# TRELLIS bakes them into the albedo, so lift those pixels into an emissive texture (<id>_E)
rgb = a[..., :3]
lum = rgb @ np.array([.2126, .7152, .0722], np.float32)
mx_, mn_ = rgb.max(-1), rgb.min(-1)
sat = (mx_ - mn_) / np.maximum(mx_, 1e-4)
blue = (rgb[..., 2] > rgb[..., 0] * 1.25) & (rgb[..., 2] > .55) & (sat > .35)
hot = (lum > .78) & (sat > .25)
glow = np.clip((blue | hot).astype(np.float32), 0, 1)
e = np.zeros_like(a); e[..., :3] = rgb * glow[..., None]; e[..., 3] = 1
print("glow coverage %.4f" % glow.mean())
if glow.mean() > .0003: save(e, w, h, ident + "_E", "sRGB")

mr = tex_of(bsdf.inputs["Metallic"]) or tex_of(bsdf.inputs["Roughness"])
if mr is not None:
    m, mw, mh = px(mr)
    # TRELLIS paints almost everything as polished metal, which renders as a black mirror away from bright
    # reflections; tame it to "painted brass" so the albedo carries the look
    mask = np.stack([m[..., 2] * .55, np.ones_like(m[..., 0]), np.ones_like(m[..., 0]), (1 - m[..., 1]) * .7], -1)
else:
    mw, mh = 4, 4
    mask = np.tile(np.array([0, 1, 1, .4], np.float32), (4, 4, 1))
save(mask, mw, mh, ident + "_M", "Non-Color")

# plain material for the FBX (Unity rebuilds it from the textures)
m2 = bpy.data.materials.new("AI_" + ident); m2.use_nodes = True
b2 = m2.node_tree.nodes["Principled BSDF"]
t = m2.node_tree.nodes.new("ShaderNodeTexImage"); t.image = albedo
m2.node_tree.links.new(t.outputs["Color"], b2.inputs["Base Color"])
ob.data.materials.clear(); ob.data.materials.append(m2)

bpy.ops.export_scene.fbx(filepath=os.path.join(out, ident + ".fbx"), use_selection=True,
    apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", path_mode="STRIP",
    mesh_smooth_type="FACE", add_leaf_bones=False)
print("ok", ident, "->", out)

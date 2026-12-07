# STARFALL characters: CC0 Quaternius "Universal" base bodies, outfits, hair and animations, dressed as
# original space-pirate characters with clothing and props made here (frock coats, tricorn and other hats,
# bandanas, sashes, aprons, brass goggles). All characters share one skeleton so every clip plays on all.
#   python build_characters.py <quaternius_dir> <out_dir> [preview]
import math, os, sys
import bpy, bmesh
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

Q = sys.argv[1] if len(sys.argv) > 1 else "/tmp/assets/moorfall"
OUT = sys.argv[2] if len(sys.argv) > 2 else "/tmp/chars_out"
PREVIEW = len(sys.argv) > 3
os.makedirs(OUT, exist_ok=True)

KEEP_CLIPS = {
    "Idle_Loop", "Walk_Loop", "Jog_Fwd_Loop", "Sprint_Loop", "Jump_Start", "Jump_Loop", "Jump_Land", "Roll",
    "Crouch_Idle_Loop", "Crouch_Fwd_Loop", "Swim_Idle_Loop", "Swim_Fwd_Loop", "Driving_Loop", "Interact", "PickUp_Table",
    "Pistol_Idle_Loop", "Pistol_Aim_Neutral", "Pistol_Aim_Up", "Pistol_Aim_Down", "Pistol_Shoot", "Pistol_Reload",
    "Sword_Idle", "Sword_Attack", "Sword_Regular_A", "Sword_Regular_B", "Sword_Regular_C", "Sword_Regular_Combo", "Sword_Block",
    "Punch_Jab", "Punch_Cross", "Melee_Hook", "Hit_Chest", "Hit_Head", "Hit_Knockback", "Death01",
    "Sitting_Enter", "Sitting_Idle_Loop", "Sitting_Exit", "Sitting_Talking_Loop", "Idle_Talking_Loop", "Idle_Torch_Loop",
    "Idle_FoldArms_Loop", "Idle_Rail_Loop", "Idle_Rail_Call", "Idle_Lantern_Loop", "Idle_No_Loop", "Yes", "Dance_Loop",
    "Chest_Open", "ClimbUp_1m_RM", "Consume", "OverhandThrow", "Walk_Carry_Loop", "Fixing_Kneeling", "Push_Loop",
    "Walk_Formal_Loop", "Spell_Simple_Shoot", "NinjaJump_Start", "NinjaJump_Idle_Loop", "NinjaJump_Land",
}

# ------------------------------------------------------------------ helpers
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)

def imp(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    for o in list(new):
        if o.type == 'MESH' and o.name.startswith("Icosphere"):
            bpy.data.objects.remove(o); new.remove(o)
    return new

def gather(parts):
    """Import base + extra glbs; merge everything onto one armature called Armature."""
    main = None; meshes = []
    for p in parts:
        objs = imp(os.path.join(Q, p))
        arm = next(o for o in objs if o.type == 'ARMATURE')
        if main is None:
            main = arm; main.name = "Armature"; main.data.name = "Armature"
        for o in objs:
            if o.type != 'MESH': continue
            mw = o.matrix_world.copy()
            o.parent = main; o.matrix_world = mw
            for m in o.modifiers:
                if m.type == 'ARMATURE': m.object = main
            meshes.append(o)
        if arm is not main:
            bpy.data.objects.remove(arm)
    for a in list(bpy.data.actions): bpy.data.actions.remove(a)
    main.animation_data_clear()
    return main, meshes

def rest_coords(o):
    return [o.matrix_world @ v.co for v in o.data.vertices]

def cull_covered(body, covers, dist=.03):
    """Delete body vertices that sit under clothing (stops skin poking through when animated)."""
    trees = []
    for c in covers:
        bm = bmesh.new(); bm.from_mesh(c.data); bm.transform(c.matrix_world)
        trees.append(BVHTree.FromBMesh(bm)); bm.free()
    mw = body.matrix_world; nm = mw.to_3x3().inverted().transposed()
    kill = []
    for v in body.data.vertices:
        p = mw @ v.co; n = (nm @ v.normal).normalized()
        for t in trees:
            hit = t.ray_cast(p - n * .004, n, dist)
            if hit[0] is not None:
                kill.append(v.index); break
    bm = bmesh.new(); bm.from_mesh(body.data); bm.verts.ensure_lookup_table()
    bmesh.ops.delete(bm, geom=[bm.verts[i] for i in kill], context='VERTS')
    bm.to_mesh(body.data); bm.free()
    return len(kill)

def vg_weight(o, v, names):
    s = 0.0
    for g in v.groups:
        if o.vertex_groups[g.group].name in names: s += g.weight
    return s

def bone_pos(arm, name, tail=False):
    b = arm.data.bones[name]
    return arm.matrix_world @ (b.tail_local if tail else b.head_local)

def new_image(name, arr):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=True)
    a = np.ones((h, w, 4), np.float32); a[..., :3] = arr[..., :3]
    img.pixels.foreach_set(a[::-1].ravel())
    img.pack()
    return img

def noise(size, scale, seed):
    r = np.random.default_rng(seed); acc = np.zeros((size, size), np.float32); amp = 1; tot = 0
    from PIL import Image
    for o in range(4):
        g = r.random((scale * 2 ** o, scale * 2 ** o)).astype(np.float32)
        acc += np.asarray(Image.fromarray((g * 255).astype(np.uint8)).resize((size, size), Image.BICUBIC)).astype(np.float32) / 255 * amp
        tot += amp; amp *= .5
    return acc / tot

def fabric_tex(name, col, seed=1, weave=True, size=512):
    n = noise(size, 8, seed)
    x = np.arange(size)[None, :].repeat(size, 0); y = np.arange(size)[:, None].repeat(size, 1)
    wv = (np.sin(x * np.pi / 1.5) * np.sin(y * np.pi / 1.5)) * .5 + .5 if weave else np.zeros((size, size))
    c = np.array(col, np.float32)[None, None] * (.85 + .25 * n[..., None]) * (1 - .08 * wv[..., None])
    return new_image(name, np.clip(c, 0, 1))

def material(name, col=(1, 1, 1), img=None, metal=0.0, rough=.7, emit=None):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*col, 1)
    b.inputs["Metallic"].default_value = metal; b.inputs["Roughness"].default_value = rough
    if img is not None:
        t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = img
        m.node_tree.links.new(t.outputs[0], b.inputs["Base Color"])
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1); b.inputs["Emission Strength"].default_value = 2
    return m

def tint_material_images(o, mul):
    for slot in o.material_slots:
        m = slot.material
        if not m or not m.use_nodes: continue
        if not any(n.type == 'TEX_IMAGE' for n in m.node_tree.nodes):
            b = m.node_tree.nodes.get("Principled BSDF")
            base = b.inputs["Base Color"].default_value
            col = np.array([base[0] * mul[0], base[1] * mul[1], base[2] * mul[2]], np.float32)
            n_ = noise(64, 4, 3)[..., None]
            img = new_image(m.name + "_tint", np.clip(col[None, None] * (.85 + .3 * n_), 0, 1))
            t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = img
            m.node_tree.links.new(t.outputs[0], b.inputs["Base Color"])
            b.inputs["Roughness"].default_value = .55
            continue
        for n in m.node_tree.nodes:
            if n.type == 'TEX_IMAGE' and n.image:
                img = n.image.copy(); img.name = n.image.name + "_t"
                px = np.array(img.pixels[:], np.float32).reshape(-1, 4)
                px[:, :3] *= np.array(mul, np.float32); img.pixels.foreach_set(px.ravel()); img.pack()
                n.image = img

def rename_materials(objs, prefix_map=None):
    for o in objs:
        for slot in o.material_slots:
            m = slot.material
            if m and not m.name.startswith("SFC_"):
                m.name = "SFC_" + m.name.replace("MI_", "").replace(".", "_")

def skinned_mesh(name, arm, bm, mat, weights):
    """weights: callable(Vector world pos) -> dict bone->weight."""
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(mat)
    for p in o.data.polygons: p.use_smooth = True
    o.parent = arm
    mod = o.modifiers.new("Armature", 'ARMATURE'); mod.object = arm
    groups = {}
    for v in o.data.vertices:
        for bone, w in weights(o.matrix_world @ v.co).items():
            if bone not in groups: groups[bone] = o.vertex_groups.new(name=bone)
            groups[bone].add([v.index], w, 'REPLACE')
    return o

def transfer_weights(src, dst):
    for g in src.vertex_groups:
        if g.name not in dst.vertex_groups: dst.vertex_groups.new(name=g.name)
    mod = dst.modifiers.new("dt", 'DATA_TRANSFER'); mod.object = src
    mod.use_vert_data = True; mod.data_types_verts = {'VGROUP_WEIGHTS'}; mod.vert_mapping = 'POLYINTERP_NEAREST'
    mod.layers_vgroup_select_src = 'ALL'; mod.layers_vgroup_select_dst = 'NAME'
    bpy.context.view_layer.objects.active = dst
    for o in bpy.context.view_layer.objects: o.select_set(False)
    dst.select_set(True)
    bpy.ops.object.datalayer_transfer(data_type='VGROUP_WEIGHTS') if False else None
    bpy.ops.object.modifier_apply(modifier=mod.name)
    if not any(m.type == 'ARMATURE' for m in dst.modifiers):
        a = dst.modifiers.new("Armature", 'ARMATURE'); a.object = src.find_armature()
    # armature modifier must come after nothing else; move to first
    while dst.modifiers[0].type != 'ARMATURE':
        bpy.ops.object.modifier_move_up(modifier=[m for m in dst.modifiers if m.type == 'ARMATURE'][0].name)

# ------------------------------------------------------------------ clothing builders
def body_profile(body, z, ang_n=48):
    """Max radial extent of the body (rest pose) around the vertical axis at height z (Blender z up)."""
    co = np.array([tuple(body.matrix_world @ v.co) for v in body.data.vertices], np.float32)
    sel = co[np.abs(co[:, 2] - z) < .03]
    cx, cy = (sel[:, 0].mean(), sel[:, 1].mean()) if len(sel) else (0, 0)
    prof = np.zeros(ang_n, np.float32)
    if len(sel):
        a = np.arctan2(sel[:, 1] - cy, sel[:, 0] - cx); r = np.hypot(sel[:, 0] - cx, sel[:, 1] - cy)
        idx = ((a + np.pi) / (2 * np.pi) * ang_n).astype(int) % ang_n
        for i in range(ang_n):
            m = r[idx == i]
            prof[i] = m.max() if len(m) else 0
        for _ in range(3):  # fill gaps and smooth
            prof = np.maximum(prof, (np.roll(prof, 1) + np.roll(prof, -1)) / 2 * .98)
        prof = (prof + np.roll(prof, 1) + np.roll(prof, -1)) / 3
    return (cx, cy), prof

def jacket_from_body(arm, body, name, mat, thick=.022, bones=None, z_min=0.0, open_front=False):
    """Duplicate the body's torso/arms area, push it out along the normals: a fitted jacket or shirt."""
    bones = bones or {"spine_01", "spine_02", "spine_03", "clavicle_l", "clavicle_r", "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r",
                      "upperarm_twist_01_l", "upperarm_twist_01_r", "lowerarm_twist_01_l", "lowerarm_twist_01_r", "pelvis"}
    bm = bmesh.new(); bm.from_mesh(body.data); bm.transform(body.matrix_world)
    deform = bm.verts.layers.deform.active
    names = {g.index: g.name for g in body.vertex_groups}
    keep = set()
    for v in bm.verts:
        s = sum(w for gi, w in v[deform].items() if names.get(gi) in bones) if deform else 0
        if s > .55 and v.co.z > z_min: keep.add(v)
    if open_front:
        for v in list(keep):
            if abs(v.co.x) < .045 and v.co.y < 0 and v.co.z < 1.42: keep.discard(v)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if not all(v in keep for v in f.verts)], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.normal_update()
    for v in bm.verts: v.co += v.normal * thick
    # relax the anatomy so cloth reads as cloth, not painted skin
    for _ in range(6):
        bmesh.ops.smooth_vert(bm, verts=[v for v in bm.verts if not v.is_boundary], factor=.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    bm.normal_update()
    # a little rolled hem along the open edges
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    o.data.materials.clear(); o.data.materials.append(mat)
    o.parent = arm
    sol = o.modifiers.new("solid", 'SOLIDIFY'); sol.thickness = .006; sol.offset = 1
    bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier=sol.name)
    for p in o.data.polygons: p.use_smooth = True
    transfer_weights(body, o)
    return o

def coat_skirt(arm, body, name, mat, trim, z_top, z_hem, gap_deg=50, flare=.14, slit_back=True):
    """Long coat tails from waist to hem, open at the front (and slit at the back), weighted to hips and thighs."""
    (cx, cy), prof_top = body_profile(body, z_top)
    _, prof_hip = body_profile(body, z_top - .12)
    prof = np.maximum(prof_top, prof_hip)
    n_a, n_z = 48, 12
    gap = math.radians(gap_deg)
    bm = bmesh.new(); rows = []
    # front is -Y in Blender (glTF +Z forward -> -Y). angle measured from +X; front = -90 deg
    a0 = -math.pi / 2 + gap / 2; a1 = a0 + 2 * math.pi - gap
    for j in range(n_z + 1):
        f = j / n_z; z = z_top + (z_hem - z_top) * f
        row = []
        for i in range(n_a + 1):
            a = a0 + (a1 - a0) * i / n_a
            idx = int(((a + math.pi) % (2 * math.pi)) / (2 * math.pi) * len(prof)) % len(prof)
            r = prof[idx] + .035 + flare * f ** 1.3
            if slit_back:
                back = abs(((a - math.pi / 2 + math.pi) % (2 * math.pi)) - math.pi)   # 0 at the back (+Y)
                if back < .05 and f > .45: r += .0
            row.append(bm.verts.new((cx + math.cos(a) * r, cy + math.sin(a) * r, z)))
        rows.append(row)
    uv = bm.loops.layers.uv.new("UVMap")
    for j in range(n_z):
        for i in range(n_a):
            if slit_back and j > n_z * .45 and i == n_a // 2: continue
            fc = bm.faces.new([rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]])
            for l, (u, v) in zip(fc.loops, [(i / n_a, j / n_z), ((i + 1) / n_a, j / n_z), ((i + 1) / n_a, (j + 1) / n_z), (i / n_a, (j + 1) / n_z)]):
                l[uv].uv = (u * 4, v * 2)
    bm.normal_update()
    for f in bm.faces:
        c = f.calc_center_median(); out = Vector((c.x - cx, c.y - cy, 0))
        if f.normal.dot(out) < 0: f.normal_flip()
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(mat); o.parent = arm
    sol = o.modifiers.new("solid", 'SOLIDIFY'); sol.thickness = .008; sol.offset = -1
    bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier=sol.name)
    for p in o.data.polygons: p.use_smooth = True
    # weights: blend pelvis (top) to thighs (by side) with height; the back tails follow the pelvis more
    o.vertex_groups.new(name="pelvis"); o.vertex_groups.new(name="thigh_l"); o.vertex_groups.new(name="thigh_r")
    for v in o.data.vertices:
        p = v.co
        f = max(0, min(1, (z_top - p.z) / (z_top - z_hem)))
        side = max(-1, min(1, (p.x - cx) / .12))
        backness = max(0, (p.y - cy) / .15)
        leg = f * (1 - .55 * min(1, backness))
        wl = leg * max(0, side) if side > 0 else 0
        wr = leg * max(0, -side) if side < 0 else 0
        mid = leg - wl - wr
        o.vertex_groups["pelvis"].add([v.index], 1 - leg + mid, 'REPLACE')
        o.vertex_groups["thigh_l"].add([v.index], wl, 'REPLACE')   # Blender +X is the character's left (glTF)
        o.vertex_groups["thigh_r"].add([v.index], wr, 'REPLACE')
    a = o.modifiers.new("Armature", 'ARMATURE'); a.object = arm
    # gilded trim along the hem and front edges
    if trim is not None:
        pts_hem = [Vector((cx + math.cos(a0 + (a1 - a0) * i / n_a) * (prof[int(((a0 + (a1 - a0) * i / n_a + math.pi) % (2 * math.pi)) / (2 * math.pi) * len(prof)) % len(prof)] + .035 + flare + .004),
                           cy + math.sin(a0 + (a1 - a0) * i / n_a) * (prof[int(((a0 + (a1 - a0) * i / n_a + math.pi) % (2 * math.pi)) / (2 * math.pi) * len(prof)) % len(prof)] + .035 + flare + .004), z_hem + .01)) for i in range(n_a + 1)]
        t = tube_obj(name + "_trim", pts_hem, .007, trim, arm)
        transfer_weights(o, t)
    return o

def tube_obj(name, pts, r, mat, arm, seg=6):
    bm = bmesh.new(); rings = []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        up = Vector((0, 0, 1)) if abs(t.z) < .9 else Vector((1, 0, 0))
        e1 = t.cross(up).normalized(); e2 = t.cross(e1).normalized()
        rings.append([bm.verts.new(p + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r) for k in range(seg)])
    for i in range(len(rings) - 1):
        for k in range(seg):
            bm.faces.new([rings[i][k], rings[i][(k + 1) % seg], rings[i + 1][(k + 1) % seg], rings[i + 1][k]])
    bm.normal_update()
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(mat); o.parent = arm
    for p in o.data.polygons: p.use_smooth = True
    return o

def rigid_on_bone(o, arm, bone):
    o.parent = arm
    g = o.vertex_groups.new(name=bone); g.add(list(range(len(o.data.vertices))), 1.0, 'REPLACE')
    a = o.modifiers.new("Armature", 'ARMATURE'); a.object = arm
    return o

def hat_tricorn(arm, name, felt, trim, feather=None, scale=1.0):
    head = bone_pos(arm, "Head"); top = head + Vector((0, .01, .2 * scale))
    bm = bmesh.new()
    n_a, n_r = 72, 8
    rc, rb = .1 * scale, .215 * scale
    rows = []
    for j in range(n_r + 1):
        f = j / n_r; r = rc + (rb - rc) * f
        row = []
        for i in range(n_a):
            a = 2 * math.pi * i / n_a
            # three upturned lobes; points at front (-Y) and both back corners
            lobes = .5 + .5 * math.cos(3 * (a + math.pi / 2))
            up = (f ** 1.6) * (.11 * scale) * (1 - lobes) + .01 * scale * f
            pinch = 1 - .14 * lobes * f
            row.append(bm.verts.new(top + Vector((math.cos(a) * r * pinch, math.sin(a) * r * pinch * 1.06, -.035 * scale + up))))
        rows.append(row)
    for j in range(n_r):
        for i in range(n_a):
            bm.faces.new([rows[j][i], rows[j][(i + 1) % n_a], rows[j + 1][(i + 1) % n_a], rows[j + 1][i]])
    # crown: rounded dome
    crow = []
    for j in range(1, 8):
        f = j / 7; r = rc * (1.02 - .25 * f ** 2.5); z = -.035 * scale + .13 * scale * math.sin(f * math.pi / 2)
        crow.append([bm.verts.new(top + Vector((math.cos(2 * math.pi * i / n_a) * r, math.sin(2 * math.pi * i / n_a) * r * 1.06, z))) for i in range(n_a)])
    prev = rows[0]
    for ring in crow:
        for i in range(n_a): bm.faces.new([prev[i], ring[i], ring[(i + 1) % n_a], prev[(i + 1) % n_a]])
        prev = ring
    bm.faces.new(list(reversed(prev)))
    bm.normal_update()
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); o.data.materials.append(felt)
    sol = o.modifiers.new("s", 'SOLIDIFY'); sol.thickness = .006
    bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier=sol.name)
    for p in o.data.polygons: p.use_smooth = True
    rigid_on_bone(o, arm, "Head")
    # gold braid around the brim edge and a band
    edge = [Vector(v.co) for v in []]
    pts = []
    for i in range(n_a + 1):
        a = 2 * math.pi * i / n_a
        lobes = .5 + .5 * math.cos(3 * (a + math.pi / 2)); pinch = 1 - .14 * lobes
        up = .11 * scale * (1 - lobes) + .01 * scale
        pts.append(top + Vector((math.cos(a) * rb * pinch, math.sin(a) * rb * pinch * 1.06, -.035 * scale + up)))
    rigid_on_bone(tube_obj(name + "_braid", pts, .005 * scale, trim, arm), arm, "Head")
    if feather is not None:
        fp = []
        for i in range(14):
            f = i / 13
            fp.append(top + Vector((.06 * scale + .12 * f * scale, .05 * scale + .1 * f * scale, .05 * scale + .12 * math.sin(f * 2.4) * scale)))
        fo = tube_obj(name + "_feather", fp, .014 * scale, feather, arm, seg=4)
        for i, v in enumerate(fo.data.vertices): v.co = v.co   # keep
        rigid_on_bone(fo, arm, "Head")
    return o

def bandana(arm, name, cloth, knot=True):
    head = bone_pos(arm, "Head"); c = head + Vector((0, .012, .135))
    bm = bmesh.new(); n_a, n_z = 40, 6; rows = []
    for j in range(n_z + 1):
        f = j / n_z
        row = []
        for i in range(n_a):
            a = 2 * math.pi * i / n_a
            r = .102 * math.cos(f * math.pi / 2 * .95) + .006
            row.append(bm.verts.new(c + Vector((math.cos(a) * r, math.sin(a) * r * 1.12 + .005, -.02 + .1 * math.sin(f * math.pi / 2)))))
        rows.append(row)
    for j in range(n_z):
        for i in range(n_a): bm.faces.new([rows[j][i], rows[j][(i + 1) % n_a], rows[j + 1][(i + 1) % n_a], rows[j + 1][i]])
    bm.faces.new(list(rows[-1]))
    bm.normal_update()
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); o.data.materials.append(cloth)
    for p in o.data.polygons: p.use_smooth = True
    rigid_on_bone(o, arm, "Head")
    if knot:
        back = c + Vector((0, .12, -.0))
        for s in (-1, 1):
            t = tube_obj(name + f"_tail{s}", [back, back + Vector((s * .03, .04, -.06)), back + Vector((s * .05, .05, -.14))], .016, cloth, arm, seg=5)
            rigid_on_bone(t, arm, "Head")
    return o

def sash(arm, body, name, cloth):
    (cx, cy), prof = body_profile(body, bone_pos(arm, "pelvis").z + .1)
    pts = []
    z = bone_pos(arm, "pelvis").z + .1
    for i in range(49):
        a = 2 * math.pi * i / 48
        idx = int(((a + math.pi) % (2 * math.pi)) / (2 * math.pi) * len(prof)) % len(prof)
        r = prof[idx] + .03
        pts.append(Vector((cx + math.cos(a) * r, cy + math.sin(a) * r, z + .01 * math.sin(a * 2))))
    o = tube_obj(name, pts, .035, cloth, arm, seg=8)
    o.scale = (1, 1, 1)
    me = o.data
    for v in me.vertices:  # flatten into a band
        v.co.z = z + (v.co.z - z) * 1.4
    transfer_weights(body, o)
    # hanging ends at the left hip
    hip = Vector((cx + prof[int(len(prof) * .5)] * 0 + .14, cy - .05, z))
    tails = tube_obj(name + "_ends", [hip, hip + Vector((.02, -.02, -.12)), hip + Vector((.03, -.01, -.26))], .028, cloth, arm, seg=6)
    transfer_weights(body, tails)
    return o

def goggles(arm, name, brass, glass):
    head = bone_pos(arm, "Head"); c = head + Vector((0, -.02, .16))
    objs = []
    for s in (-1, 1):
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, segments=16, radius1=.03, radius2=.032, depth=.03)
        me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
        o = bpy.data.objects.new(f"{name}_{s}", me); bpy.context.scene.collection.objects.link(o); o.data.materials.append(brass)
        o.location = c + Vector((s * .04, -.09, .0)); o.rotation_euler = (math.radians(70), 0, 0)
        bpy.context.view_layer.update(); o.data.transform(o.matrix_world); o.matrix_world = Matrix.Identity(4)
        rigid_on_bone(o, arm, "Head"); objs.append(o)
    return objs

def apron(arm, body, name, cloth):
    pel = bone_pos(arm, "pelvis")
    bm = bmesh.new(); rows = []
    for j in range(9):
        f = j / 8; z = pel.z + .12 - .55 * f
        row = []
        for i in range(9):
            u = i / 8 - .5
            row.append(bm.verts.new(Vector((u * (.3 + .08 * f), pel.y - .16 - .04 * f - .05 * (1 - (2 * u) ** 2) * .4, z))))
        rows.append(row)
    for j in range(8):
        for i in range(8): bm.faces.new([rows[j][i], rows[j][i + 1], rows[j + 1][i + 1], rows[j + 1][i]])
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); o.data.materials.append(cloth)
    o.parent = arm
    sol = o.modifiers.new("s", 'SOLIDIFY'); sol.thickness = .005
    bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier=sol.name)
    transfer_weights(body, o)
    return o

def cap_round(arm, name, mat, brim=True, tall=.09, color_band=None):
    head = bone_pos(arm, "Head"); top = head + Vector((0, .0, .19))
    bm = bmesh.new(); n = 40; rings = []
    prof = [(.0, .108), (tall * .5, .112), (tall, .1), (tall + .012, .0)]
    for (z, r) in prof:
        rings.append([bm.verts.new(top + Vector((math.cos(2 * math.pi * i / n) * r, math.sin(2 * math.pi * i / n) * r * 1.08, z - .03))) for i in range(n)])
    for a, b2 in zip(rings[:-1], rings[1:]):
        for i in range(n): bm.faces.new([a[i], a[(i + 1) % n], b2[(i + 1) % n], b2[i]])
    if brim:
        outer = [bm.verts.new(top + Vector((math.cos(2 * math.pi * i / n) * .19, math.sin(2 * math.pi * i / n) * .2, -.035 + .02 * math.sin(2 * math.pi * i / n) ** 2))) for i in range(n)]
        for i in range(n): bm.faces.new([outer[i], outer[(i + 1) % n], rings[0][(i + 1) % n], rings[0][i]])
    bm.normal_update()
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); o.data.materials.append(mat)
    sol = o.modifiers.new("s", 'SOLIDIFY'); sol.thickness = .005
    bpy.context.view_layer.objects.active = o; bpy.ops.object.modifier_apply(modifier=sol.name)
    for p in o.data.polygons: p.use_smooth = True
    rigid_on_bone(o, arm, "Head")
    if color_band is not None:
        pts = [top + Vector((math.cos(2 * math.pi * i / n) * .114, math.sin(2 * math.pi * i / n) * .123, -.02)) for i in range(n + 1)]
        rigid_on_bone(tube_obj(name + "_band", pts, .01, color_band, arm), arm, "Head")
    return o

def remove_meshes(meshes, *words):
    keep = []
    for o in meshes:
        if any(w in o.name for w in words): bpy.data.objects.remove(o)
        else: keep.append(o)
    return keep

# ------------------------------------------------------------------ characters
TEXOUT = os.environ.get("SFC_TEXOUT", os.path.join(OUT, "..", "Textures", "Characters"))

def bake_albedo(name, meshes):
    """Unique per-character slot names + albedo written as PNG next to the other art textures, so Unity
    never depends on FBX-embedded images (ArtLibrary loads Textures/Characters/<slot>_A)."""
    os.makedirs(TEXOUT, exist_ok=True)
    done = set()
    for o in meshes:
        for slot in o.material_slots:
            m = slot.material
            if not m or m in done: continue
            done.add(m)
            m.name = "SFC_" + name + "_" + m.name[4:]
            img = None; col = (1, 1, 1)
            if m.use_nodes:
                b = m.node_tree.nodes.get("Principled BSDF")
                if b and not b.inputs["Base Color"].is_linked: col = tuple(b.inputs["Base Color"].default_value[:3])
                img = next((n.image for n in m.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image), None)
            if img is not None and img.size[0] > 0:
                w, h = img.size
                px = np.array(img.pixels[:], np.float32).reshape(h, w, 4)
                step = max(1, max(w, h) // 512)
                px = px[::step, ::step].copy()
            else:
                px = np.ones((8, 8, 4), np.float32); px[..., :3] = col
            px[..., 3] = 1
            out = bpy.data.images.new(m.name + "_A", px.shape[1], px.shape[0], alpha=False)
            out.pixels.foreach_set(px.ravel())
            out.filepath_raw = os.path.join(TEXOUT, m.name + "_A.png"); out.file_format = 'PNG'; out.save()

def finish(name, arm):
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']
    rename_materials(meshes)
    bake_albedo(name, meshes)
    for o in meshes:
        for m in o.modifiers:
            if m.type == 'ARMATURE': m.object = arm
    path = os.path.join(OUT, name + ".fbx")
    bpy.ops.object.select_all(action='DESELECT')
    for o in meshes + [arm]: o.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, bake_anim=False, path_mode='COPY', embed_textures=True,
                             mesh_smooth_type='FACE', use_armature_deform_only=False, armature_nodetype='NULL', primary_bone_axis='Y', secondary_bone_axis='X')
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in meshes)
    print(f"[starfall] {name}: {tris} tris, {len(meshes)} meshes -> {path}")
    if PREVIEW: preview(name)

def preview(name):
    sc = bpy.context.scene
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.location = (1.6, -3.4, 1.35); cam.rotation_euler = (math.radians(86), 0, math.radians(25)); cam.data.lens = 50
    for n, e, col, rot in (("k", 4, (1, .85, .65), (50, 0, 30)), ("r", 3, (.6, .5, 1), (70, 0, 200))):
        l = bpy.data.objects.new(n, bpy.data.lights.new(n, 'SUN')); sc.collection.objects.link(l)
        l.data.energy = e; l.data.color = col; l.rotation_euler = [math.radians(a) for a in rot]
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.12, .08, .18, 1)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 32; sc.render.resolution_x, sc.render.resolution_y = 560, 800
    sc.render.filepath = os.path.join(OUT, f"preview_{name}.png"); bpy.ops.render.render(write_still=True)

def pose_preview(arm):
    # relaxed A-pose for the preview: arms down
    for side, s in (("l", 1), ("r", -1)):
        pb = arm.pose.bones.get("upperarm_" + side)
        if pb: pb.rotation_mode = 'XYZ'

def build_pirate(name, base, outfit, hair, coat_col, trim_col, hat="tricorn", extra=(), female=False, beard=True, hair_tint=(.25, .16, .1)):
    reset()
    parts = [f"characters/{base}.glb", f"outfits/{outfit}.glb", f"hair/{hair}.glb"] + ([f"hair/Hair_Beard.glb"] if beard else [])
    arm, meshes = gather(parts)
    meshes = remove_meshes(meshes, "Hood", "Pauldron")
    body = next(o for o in meshes if o.name.startswith("SuperHero") or o.name.startswith("Superhero"))
    for o in meshes:
        if "Hair" in o.name or o.name.startswith("Eyebrows"): tint_material_images(o, hair_tint)
    coat_mat = material("SFC_Coat", (1, 1, 1), fabric_tex("coat_tex", coat_col, 3))
    trim_mat = material("SFC_Brass_Trim", (.95, .7, .3), metal=1, rough=.3)
    felt_mat = material("SFC_Hat", (1, 1, 1), fabric_tex("felt_tex", (.08, .06, .06), 5, weave=False))
    pel = bone_pos(arm, "pelvis")
    clothes = [o for o in meshes if o is not body and "Hair" not in o.name and not o.name.startswith(("Eyes", "Eyebrows"))]
    jacket = jacket_from_body(arm, body, "Coat", coat_mat, thick=.03 if not female else .024, open_front=True, z_min=pel.z - .02)
    skirt = coat_skirt(arm, body, "CoatTails", coat_mat, trim_mat, pel.z + .06, pel.z - (.5 if not female else .42), gap_deg=60)
    n = cull_covered(body, clothes + [jacket], .06)
    for c in clothes:
        if not any(w in c.name for w in ("Belt", "Feet", "Legs")): cull_covered(c, [jacket], .06)
    print("culled", n)
    if hat == "tricorn":
        hat_tricorn(arm, "Tricorn", felt_mat, trim_mat, feather=material("SFC_Feather", (.85, .2, .12), rough=.9) if "feather" in extra else None,
                    scale=.95 if female else 1.0)
    if "sash" in extra:
        sash(arm, body, "Sash", material("SFC_Sash", (1, 1, 1), fabric_tex("sash_tex", (.65, .12, .1), 9)))
    if "goggles" in extra:
        goggles(arm, "Goggles", trim_mat, material("SFC_Glow_Lens", (.3, .7, 1), rough=.1, emit=(.3, .7, 1)))
    finish(name, arm)

def build_crew(name, base, outfit, hair, headwear, cloth_col, extra=(), beard=True, hair_tint=(.2, .13, .08)):
    reset()
    parts = [f"characters/{base}.glb", f"outfits/{outfit}.glb", f"hair/{hair}.glb"] + (["hair/Hair_Beard.glb"] if beard else [])
    arm, meshes = gather(parts)
    meshes = remove_meshes(meshes, "Hood", "Pauldron")
    body = next(o for o in meshes if o.name.startswith(("SuperHero", "Superhero")))
    for o in meshes:
        if "Hair" in o.name or o.name.startswith("Eyebrows"): tint_material_images(o, hair_tint)
    clothes = [o for o in meshes if o is not body and "Hair" not in o.name and not o.name.startswith(("Eyes", "Eyebrows"))]
    cloth = material("SFC_Cloth_" + name, (1, 1, 1), fabric_tex("cloth_" + name, cloth_col, 11))
    trim = material("SFC_Brass_Trim", (.95, .7, .3), metal=1, rough=.3)
    added = []
    if "vest" in extra:
        added.append(jacket_from_body(arm, body, "Vest", cloth, thick=.028, open_front=True, z_min=bone_pos(arm, "pelvis").z,
                                      bones={"spine_01", "spine_02", "spine_03", "clavicle_l", "clavicle_r"}))
    if "trousers" in extra:
        added.append(jacket_from_body(arm, body, "Trousers", material("SFC_Trousers_" + name, (1, 1, 1), fabric_tex("trou_" + name, (.16, .13, .11), 23)),
                                      thick=.012, bones={"thigh_l", "thigh_r", "calf_l", "calf_r", "thigh_twist_01_l", "thigh_twist_01_r", "calf_twist_01_l", "calf_twist_01_r"}, z_min=.25))
    if "navycoat" in extra:
        added.append(jacket_from_body(arm, body, "NavyCoat", cloth, thick=.03, open_front=False, z_min=bone_pos(arm, "pelvis").z - .05))
        coat_skirt(arm, body, "NavyTails", cloth, trim, bone_pos(arm, "pelvis").z + .06, bone_pos(arm, "pelvis").z - .32, gap_deg=40, flare=.08)
    n = cull_covered(body, clothes + added, .06)
    if added:
        for c in clothes:
            if not any(w in c.name for w in ("Belt", "Feet")): cull_covered(c, added, .05)
    if headwear == "bandana":
        bandana(arm, "Bandana", material("SFC_Bandana", (1, 1, 1), fabric_tex("band_tex", (.7, .15, .12), 13)))
    elif headwear == "cap":
        cap_round(arm, "Cap", material("SFC_Hat", (1, 1, 1), fabric_tex("cap_tex", (.12, .14, .3), 15, weave=False)), brim=False, tall=.08, color_band=trim)
    elif headwear == "roundhat":
        cap_round(arm, "RoundHat", material("SFC_Hat", (1, 1, 1), fabric_tex("hat_tex", (.3, .2, .12), 17, weave=False)), brim=True, tall=.11,
                  color_band=material("SFC_Band", (.6, .1, .1)))
    if "sash" in extra:
        sash(arm, body, "Sash", material("SFC_Sash", (1, 1, 1), fabric_tex("sash_tex", (.15, .35, .55), 19)))
    if "apron" in extra:
        apron(arm, body, "Apron", material("SFC_Apron", (1, 1, 1), fabric_tex("apron_tex", (.8, .74, .62), 21)))
    if "goggles" in extra:
        goggles(arm, "Goggles", trim, material("SFC_Glow_Lens", (.3, .7, 1), rough=.1, emit=(.3, .7, 1)))
    finish(name, arm)

def build_anims():
    reset()
    objs = imp(os.path.join(Q, "animations/UAL1.glb"))
    arm = next(o for o in objs if o.type == 'ARMATURE'); arm.name = "Armature"; arm.data.name = "Armature"
    for o in objs:
        if o.type == 'MESH': bpy.data.objects.remove(o)
    objs2 = imp(os.path.join(Q, "animations/UAL2.glb"))
    for o in objs2: bpy.data.objects.remove(o)
    for a in list(bpy.data.actions):
        if a.name not in KEEP_CLIPS:
            bpy.data.actions.remove(a)
    arm.animation_data_create()
    # make every action usable by this armature (Blender 4.4+ action slots)
    track_slot = None
    for a in bpy.data.actions:
        a.use_fake_user = True
        try:
            if a.slots and arm.animation_data:
                arm.animation_data.action = a
                if hasattr(arm.animation_data, "action_slot") and a.slots:
                    arm.animation_data.action_slot = a.slots[0]
        except Exception as e:
            print("slot", a.name, e)
    arm.animation_data.action = None
    print("[starfall] anims:", len(bpy.data.actions))
    path = os.path.join(OUT, "Anims.fbx")
    bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); bpy.context.view_layer.objects.active = arm
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             object_types={'ARMATURE'}, add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True,
                             bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.5,
                             armature_nodetype='NULL', primary_bone_axis='Y', secondary_bone_axis='X')
    print("[starfall] wrote", path)


if __name__ == "__main__":
    which = os.environ.get("SFC_ONLY", "")
    todo = {
        "Pirata": lambda: build_pirate("Pirata", "Superhero_Male", "Male_Ranger", "Hair_Long", (.42, .08, .1), (.9, .7, .3), extra=("sash",)),
        "Pirata_F": lambda: build_pirate("Pirata_F", "Superhero_Female", "Female_Ranger", "Hair_Long", (.1, .16, .32), (.9, .7, .3), extra=("sash",), female=True, beard=False, hair_tint=(.35, .12, .08)),
        "Tripulante": lambda: build_crew("Tripulante", "Superhero_Male", "Male_Peasant", "Hair_Buzzed", "bandana", (.5, .4, .3), extra=("sash", "trousers")),
        "Mecanica": lambda: build_crew("Mecanica", "Superhero_Female", "Female_Peasant", "Hair_Buns", "none", (.35, .25, .18), extra=("goggles", "vest", "trousers"), beard=False, hair_tint=(.15, .1, .07)),
        "Mercador": lambda: build_crew("Mercador", "Superhero_Male", "Male_Peasant", "Hair_SimpleParted", "roundhat", (.25, .3, .2), extra=("vest", "trousers")),
        "Guarda": lambda: build_crew("Guarda", "Superhero_Male", "Male_Ranger", "Hair_Buzzed", "cap", (.12, .18, .42), extra=("navycoat",), beard=False),
        "Taberneiro": lambda: build_crew("Taberneiro", "Superhero_Male", "Male_Peasant", "Hair_Buzzed", "none", (.45, .3, .2), extra=("apron", "trousers")),
        "Anims": build_anims,
    }
    for k, f in todo.items():
        if which and k not in which.split(","): continue
        f()

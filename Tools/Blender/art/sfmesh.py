# Shared mesh toolkit for the STARFALL art scripts (Blender bpy, works with `pip install bpy`).
# Geometry is written in Unity space (x right, y up, z back; ships have the bow at -Z) and converted to
# Blender space on write, so the FBX export with axis_forward='-Z', axis_up='Y' lands the same way in Unity.
import math, os
import bpy, bmesh
from mathutils import Vector, Matrix


def B(p):
    return Vector((p[0], -p[2], p[1]))


def U(b):
    return Vector((b[0], b[2], -b[1]))


def V(*a):
    return Vector(a if len(a) == 3 else a[0])


def frame(axis):
    ax = Vector(axis).normalized()
    up = Vector((0, 1, 0)) if abs(ax.y) < .95 else Vector((1, 0, 0))
    e1 = ax.cross(up).normalized(); e2 = ax.cross(e1).normalized()
    return ax, e1, e2


class Builder:
    """One bmesh with material slots and a UV layer; everything is added in Unity space."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.mats = []
        self.empties = []           # (name, pos, forward, up) in Unity space

    def mi(self, mat):
        if mat not in self.mats: self.mats.append(mat)
        return self.mats.index(mat)

    def face(self, verts, uvs, mat, smooth=True, out=None):
        if out is not None:
            n = Vector((0, 0, 0)); k = len(verts)
            for i in range(k):
                a, b = verts[i].co, verts[(i + 1) % k].co
                n += Vector(((a.y - b.y) * (a.z + b.z), (a.z - b.z) * (a.x + b.x), (a.x - b.x) * (a.y + b.y)))
            if n.dot(B(out)) < 0:
                verts = list(reversed(verts)); uvs = list(reversed(uvs))
        try:
            f = self.bm.faces.new(verts)
        except ValueError:
            return None
        f.material_index = self.mi(mat); f.smooth = smooth
        for loop, uv in zip(f.loops, uvs): loop[self.uv].uv = uv
        return f

    # ---------------------------------------------------------------- primitives
    def grid(self, fn, nu, nv, mat, closed_u=False, closed_v=False, flip=False, uvfn=None, smooth=True, double=False, face_dir=None):
        """fn(u,v) -> Unity point. uvfn(u,v) -> (s,t); default (u,v)."""
        bm = self.bm
        cu = nu if closed_u else nu + 1
        cv = nv if closed_v else nv + 1
        P = [[fn(i / nu, j / nv) for j in range(nv + 1)] for i in range(nu + 1)]
        verts = [[bm.verts.new(B(P[i][j])) for j in range(cv)] for i in range(cu)]
        uvf = uvfn or (lambda u, v: (u, v))
        for i in range(nu):
            for j in range(nv):
                i2 = (i + 1) % cu if closed_u else i + 1
                j2 = (j + 1) % cv if closed_v else j + 1
                q = [verts[i][j], verts[i2][j], verts[i2][j2], verts[i][j2]]
                uv = [uvf(i / nu, j / nv), uvf((i + 1) / nu, j / nv), uvf((i + 1) / nu, (j + 1) / nv), uvf(i / nu, (j + 1) / nv)]
                if flip: q.reverse(); uv.reverse()
                od = None
                if face_dir is not None:
                    cu_, cv_ = (i + .5) / nu, (j + .5) / nv
                    od = face_dir(cu_, cv_, fn(cu_, cv_))
                self.face(q, uv, mat, smooth, od)
                if double:
                    self.face(list(reversed(q)), list(reversed(uv)), mat, smooth)
        return verts

    def tube(self, pts, r, mat, seg=8, cap=True, uv_len=1.0, radii=None, smooth=True):
        pts = [Vector(p) for p in pts]
        n = len(pts)
        if n < 2: return
        rings = []; acc = [0.0]
        for i in range(1, n): acc.append(acc[-1] + (pts[i] - pts[i - 1]).length)
        prev_e1 = None; centers = []
        for i, p in enumerate(pts):
            centers.append(p)
            t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
            if prev_e1 is None:
                _, e1, e2 = frame(t)
            else:  # parallel transport to avoid twisting
                e1 = (prev_e1 - t * prev_e1.dot(t)).normalized(); e2 = t.cross(e1).normalized()
            prev_e1 = e1
            rr = radii[i] if radii else r
            rings.append([self.bm.verts.new(B(p + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * rr)) for k in range(seg)])
        for i in range(n - 1):
            for k in range(seg):
                k2 = (k + 1) % seg
                mid = (U(rings[i][k].co) + U(rings[i + 1][k2].co)) / 2
                self.face([rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]],
                          [(k / seg, acc[i] / uv_len), ((k + 1) / seg, acc[i] / uv_len), ((k + 1) / seg, acc[i + 1] / uv_len), (k / seg, acc[i + 1] / uv_len)], mat, smooth,
                          out=mid - (centers[i] + centers[i + 1]) / 2)
        if cap:
            self.face(list(rings[0]), [(.5 + .5 * math.cos(-2 * math.pi * k / seg), .5 + .5 * math.sin(-2 * math.pi * k / seg)) for k in range(seg)], mat, False, out=pts[0] - pts[1])
            self.face(rings[-1], [(.5 + .5 * math.cos(2 * math.pi * k / seg), .5 + .5 * math.sin(2 * math.pi * k / seg)) for k in range(seg)], mat, False, out=pts[-1] - pts[-2])

    def cyl(self, a, b, r0, r1, mat, seg=12, cap=True, uv_len=1.0):
        self.tube([a, b], r0, mat, seg, cap, uv_len, radii=[r0, r1])

    def lathe(self, center, axis, profile, mat, seg=24, uv_len=1.0, smooth=True, cap0=False, cap1=False, lathe_out=True):
        """profile: list of (along, radius). Surface of revolution around axis through center."""
        c = Vector(center); ax, e1, e2 = frame(axis)
        rings = []
        for (h, r) in profile:
            rings.append([self.bm.verts.new(B(c + ax * h + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r)) for k in range(seg)])
        acc = [0.0]
        for i in range(1, len(profile)):
            acc.append(acc[-1] + math.hypot(profile[i][0] - profile[i - 1][0], profile[i][1] - profile[i - 1][1]))
        for i in range(len(rings) - 1):
            for k in range(seg):
                k2 = (k + 1) % seg
                mid = (U(rings[i][k].co) + U(rings[i + 1][k2].co)) / 2
                axp = c + ax * ((profile[i][0] + profile[i + 1][0]) / 2)
                self.face([rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]],
                          [(k / seg, acc[i] / uv_len), ((k + 1) / seg, acc[i] / uv_len), ((k + 1) / seg, acc[i + 1] / uv_len), (k / seg, acc[i + 1] / uv_len)], mat, smooth,
                          out=(mid - axp) * (1 if lathe_out else -1))
        if cap0: self.face(list(rings[0]), [(0, 0)] * seg, mat, False, out=-ax * (1 if profile[0][0] <= profile[-1][0] else -1))
        if cap1: self.face(rings[-1], [(0, 0)] * seg, mat, False, out=ax * (1 if profile[0][0] <= profile[-1][0] else -1))

    def box(self, center, size, mat, rot=None, uv_scale=1.0, bevel=0.0):
        """Axis-aligned (or rotated by 3x3 Matrix rot) box with world-scaled box UVs."""
        c = Vector(center); hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
        R = rot or Matrix.Identity(3)
        corners = {}
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    local = Vector((sx * hx, sy * hy, sz * hz))
                    corners[(sx, sy, sz)] = self.bm.verts.new(B(c + R @ local))
        F = [((1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1), (size[2], size[1])),
             ((-1, -1, 1), (-1, 1, 1), (-1, 1, -1), (-1, -1, -1), (size[2], size[1])),
             ((-1, 1, -1), (-1, 1, 1), (1, 1, 1), (1, 1, -1), (size[0], size[2])),
             ((-1, -1, 1), (-1, -1, -1), (1, -1, -1), (1, -1, 1), (size[0], size[2])),
             ((-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1), (size[0], size[1])),
             ((1, -1, -1), (-1, -1, -1), (-1, 1, -1), (1, 1, -1), (size[0], size[1]))]
        for a, b, cc, d, (w, h) in F:
            w *= uv_scale; h *= uv_scale
            nrm = R @ Vector([(a[i] + b[i] + cc[i] + d[i]) / 4 for i in range(3)])
            self.face([corners[d], corners[cc], corners[b], corners[a]], [(0, h), (w, h), (w, 0), (0, 0)], mat, False, out=nrm)

    def sphere(self, c, r, mat, seg=16, rings=10, scale=(1, 1, 1)):
        c = Vector(c)
        def fn(u, v):
            th = 2 * math.pi * u; ph = math.pi * v
            return c + Vector((math.cos(th) * math.sin(ph) * r * scale[0], math.cos(ph) * r * scale[1], math.sin(th) * math.sin(ph) * r * scale[2]))
        self.grid(fn, seg, rings, mat, closed_u=True, face_dir=lambda u, v, p: p - c)

    def torus(self, c, axis, R, r, mat, seg=32, rseg=8, arc=2 * math.pi, a0=0.0):
        c = Vector(c); ax, e1, e2 = frame(axis)
        closed = arc >= 2 * math.pi - 1e-4
        def fn(u, v):
            a = a0 + arc * u; p = 2 * math.pi * v
            d = e1 * math.cos(a) + e2 * math.sin(a)
            return c + d * (R + r * math.cos(p)) + ax * (r * math.sin(p))
        def od(u, v, p):
            a = a0 + arc * u; d = e1 * math.cos(a) + e2 * math.sin(a)
            return p - (c + d * R)
        self.grid(fn, seg, rseg, mat, closed_u=closed, closed_v=True, uvfn=lambda u, v: (u * arc * R, v), face_dir=od)

    def disc(self, c, axis, r, mat, seg=24, r_in=0.0):
        c = Vector(c); ax, e1, e2 = frame(axis)
        def fn(u, v):
            a = 2 * math.pi * u; rr = r_in + (r - r_in) * v
            return c + (e1 * math.cos(a) + e2 * math.sin(a)) * rr
        self.grid(fn, seg, 1, mat, closed_u=True, uvfn=lambda u, v: (.5 + .5 * math.cos(2 * math.pi * u) * (r_in + (r - r_in) * v) / r, .5 + .5 * math.sin(2 * math.pi * u) * (r_in + (r - r_in) * v) / r))

    def marker(self, name, pos, forward=(0, 0, 1), up=(0, 1, 0)):
        self.empties.append((name, Vector(pos), Vector(forward), Vector(up)))

    # ---------------------------------------------------------------- output
    def to_object(self, materials):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-6)
        me = bpy.data.meshes.new(self.name)
        self.bm.normal_update()
        self.bm.to_mesh(me); self.bm.free()
        for m in self.mats: me.materials.append(materials[m])
        try:
            me.set_sharp_from_angle(angle=math.radians(42))
        except Exception:
            pass
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.scene.collection.objects.link(ob)
        for (n, p, f, u) in self.empties:
            e = bpy.data.objects.new(n, None); e.empty_display_size = .3; e.empty_display_type = 'ARROWS'
            bpy.context.scene.collection.objects.link(e)
            # Unity basis (x, up, forward) -> Blender
            fz = Vector(f).normalized(); uy = Vector(u).normalized(); rx = uy.cross(fz).normalized(); uy = fz.cross(rx).normalized()
            m = Matrix((B(rx), B(uy), B(fz))).transposed()   # columns: unity x, y, z axes in blender space
            # FBX export with axis_forward=-Z, axis_up=Y maps blender (x, y, z) -> unity (x, z, -y)... the
            # orientation of empties is carried by the export conversion, so store blender-space basis
            e.matrix_world = Matrix.Translation(B(p)) @ m.to_4x4()
            e.parent = ob
            e.matrix_parent_inverse = ob.matrix_world.inverted()
        return ob


# ---------------------------------------------------------------- materials (Cycles previews + FBX slot names)
TEX_DIR = os.environ.get("SFA_TEX", "")

MAT_DEF = {
    # name: (base colour, metallic, roughness, emission colour, emission strength, texture stem, uv scale)
    "SFA_HullWood": ((.55, .34, .19), 0, .55, None, 0, "SFA_HullWood"),
    "SFA_Deck": ((.72, .58, .40), 0, .7, None, 0, "SFA_Deck"),
    "SFA_DarkWood": ((.25, .14, .08), 0, .5, None, 0, "SFA_DarkWood"),
    "SFA_Spar": ((.5, .32, .18), 0, .5, None, 0, "SFA_Spar"),
    "SFA_Paint": ((.16, .30, .52), 0, .4, None, 0, "SFA_Paint"),
    "SFA_Brass": ((.9, .66, .3), 1, .3, None, 0, "SFA_Brass"),
    "SFA_Iron": ((.12, .12, .13), .9, .45, None, 0, "SFA_Iron"),
    "SFA_Rope": ((.35, .25, .15), 0, .9, None, 0, "SFA_Rope"),
    "SFA_SolarSail": ((.95, .88, .74), 0, .6, (1, .72, .38), 1.2, "SFA_SolarSail"),
    "SFA_FinSail": ((.45, .36, .30), 0, .5, (1, .62, .3), .5, "SFA_SolarSail"),
    "SFA_Glass": ((.2, .12, .05), 0, .1, (1, .62, .28), 2.0, None),
    "SFA_Lantern": ((1, .85, .55), 0, .3, (1, .78, .45), 3.0, None),
    "SFA_EngineCore": ((.3, .6, 1), 0, .2, (.45, .75, 1), 4.0, None),
    "SFA_Caulk": ((.05, .035, .025), 0, .8, None, 0, None),
    "SFA_Rock": ((.3, .26, .25), 0, .85, None, 0, "SFA_Rock"),
    "SFA_Leather": ((.36, .2, .11), 0, .6, None, 0, "SFA_Leather"),
    "SFA_Cloth": ((.5, .1, .08), 0, .8, None, 0, None),
}


def make_materials(names=None, tint=None):
    tint = tint or {}
    mats = {}
    for n, (col, met, rough, ecol, estr, stem) in MAT_DEF.items():
        if names and n not in names: continue
        m = bpy.data.materials.get(n) or bpy.data.materials.new(n)
        m.use_nodes = True
        nt = m.node_tree; bsdf = nt.nodes.get("Principled BSDF")
        c = tint.get(n, col)
        bsdf.inputs["Base Color"].default_value = (*c, 1)
        bsdf.inputs["Metallic"].default_value = met
        bsdf.inputs["Roughness"].default_value = rough
        if ecol:
            bsdf.inputs["Emission Color"].default_value = (*ecol, 1)
            bsdf.inputs["Emission Strength"].default_value = estr
        if stem and TEX_DIR and os.path.exists(os.path.join(TEX_DIR, stem + "_A.png")):
            tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = bpy.data.images.load(os.path.join(TEX_DIR, stem + "_A.png"))
            if n in tint or n in ("SFA_Paint",):
                mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
                mix.inputs[0].default_value = 1
                nt.links.new(tex.outputs[0], mix.inputs[6]); mix.inputs[7].default_value = (*c, 1)
                nt.links.new(mix.outputs[2], bsdf.inputs["Base Color"])
            else:
                nt.links.new(tex.outputs[0], bsdf.inputs["Base Color"])
            npath = os.path.join(TEX_DIR, stem + "_N.png")
            if os.path.exists(npath):
                nm = nt.nodes.new("ShaderNodeTexImage"); nm.image = bpy.data.images.load(npath); nm.image.colorspace_settings.name = 'Non-Color'
                nn = nt.nodes.new("ShaderNodeNormalMap"); nn.inputs[0].default_value = .8
                nt.links.new(nm.outputs[0], nn.inputs[1]); nt.links.new(nn.outputs[0], bsdf.inputs["Normal"])
            epath = os.path.join(TEX_DIR, stem + "_E.png")
            if os.path.exists(epath):
                em = nt.nodes.new("ShaderNodeTexImage"); em.image = bpy.data.images.load(epath)
                nt.links.new(em.outputs[0], bsdf.inputs["Emission Color"])
        if n == "SFA_SolarSail":
            try:
                bsdf.inputs["Subsurface Weight"].default_value = 0.0
                bsdf.inputs["Transmission Weight"].default_value = 0.0
            except Exception:
                pass
        mats[n] = m
    return mats


def export_fbx(path, objects):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
        for c in o.children: c.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, mesh_smooth_type='FACE', use_mesh_modifiers=True, add_leaf_bones=False,
                             path_mode='STRIP', object_types={'MESH', 'EMPTY', 'ARMATURE'}, use_tspace=True)
    print("[starfall] wrote", path)

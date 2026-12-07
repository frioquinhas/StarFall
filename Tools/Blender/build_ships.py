# STARFALL ship hulls, built in Blender from code (original designs).
#   blender --background --python Tools/Blender/build_ships.py -- <out_dir>
# or with the pip "bpy" module:  python build_ships.py <out_dir>
# Writes Galeao.fbx (multi-mast ships, with stern castle), Chalupa.fbx (single mast) and Bote.fbx (lifeboat).
# Design units match ShipBuilder.cs: hull length L = 14, bow at -Z, deck at Lift(t), Y up.
# Masts, sails, rigging, guns, the helm and the crystal keel stay procedural in Unity.
# Material slot names (SF_*) are mapped to the game's own HDRP materials at runtime.
import math, sys, os
import bpy, bmesh
from mathutils import Vector

L = 14.0
def W(t): t = max(0.0, t); return 2.1 * math.sqrt(t) * (1 - .35 * t * t)
def D(t): t = max(0.0, t); return 1.7 * (t ** .35) * (1 - .25 * t)
def Lift(t): return .9 * (1 - t) ** 3
def Tz(z): return z / L + .5
DEPTH = 1.5      # the visual hull is deeper than the gameplay one (keep in sync with ShipBuilder.HullDepth)
BULGE = .18      # tumblehome: the hull is widest a little below the deck
def Dm(t):
    # deep belly that sweeps up towards the stern, like a galleon's counter
    s = max(0.0, (t - .74) / .26)
    return D(t) * DEPTH * (1 - .62 * s * s)
def Bulwark(t, boat=False):
    h = .28 if boat else .35
    if not boat and t < .16: h += .5 * ((.16 - t) / .16) ** 1.6     # the rail sweeps up into the bow
    return h

def B(x, y, z):
    """Unity-style (x right, y up, z back) -> Blender (x, -z, y), so the FBX lands bow at -Z in Unity."""
    return Vector((x, -z, y))

MATS = ["SF_Wood", "SF_Deck", "SF_Dark", "SF_Brass", "SF_Iron", "SF_Stripe", "SF_Window", "SF_Lantern", "SF_Caulk"]
COL = {"SF_Wood": (.55, .33, .18), "SF_Deck": (.75, .6, .42), "SF_Dark": (.2, .12, .07), "SF_Brass": (.85, .6, .25),
       "SF_Iron": (.2, .21, .24), "SF_Stripe": (.17, .43, .54), "SF_Window": (1, .62, .25), "SF_Lantern": (1, .82, .48), "SF_Caulk": (.08, .05, .03)}

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for n in MATS:
        m = bpy.data.materials.new(n); m.use_nodes = True
        bsdf = m.node_tree.nodes.get("Principled BSDF")
        c = COL[n]; bsdf.inputs["Base Color"].default_value = (*c, 1)
        if n in ("SF_Brass", "SF_Iron"): bsdf.inputs["Metallic"].default_value = 1; bsdf.inputs["Roughness"].default_value = .35
        if n in ("SF_Window", "SF_Lantern"):
            bsdf.inputs["Emission Color"].default_value = (*c, 1); bsdf.inputs["Emission Strength"].default_value = 6

parts = []
def obj_from_bm(bm, mat, name="part", smooth=True):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    if smooth:
        for p in me.polygons: p.use_smooth = True
    ob = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(ob)
    ob.data.materials.append(bpy.data.materials[mat])
    parts.append(ob); return ob

def grid(fn, nu, nv, mat, closed_v=False, name="grid", flip=False):
    """Surface from fn(u,v) -> Unity-space Vector3, u,v in [0,1]."""
    bm = bmesh.new()
    rows = []
    for i in range(nu + 1):
        row = []
        for j in range(nv + (0 if closed_v else 1)):
            row.append(bm.verts.new(B(*fn(i / nu, j / nv))))
        rows.append(row)
    cols = nv if closed_v else nv
    for i in range(nu):
        for j in range(cols):
            j2 = (j + 1) % (nv) if closed_v else j + 1
            q = [rows[i][j], rows[i + 1][j], rows[i + 1][j2], rows[i][j2]]
            if flip: q.reverse()
            try: bm.faces.new(q)
            except ValueError: pass
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    return obj_from_bm(bm, mat, name)

def add_mod(ob, kind, **kw):
    m = ob.modifiers.new(kind.lower(), kind)
    for k, v in kw.items(): setattr(m, k, v)
    return m

def box(c, size, mat, bevel=0.0, name="box"):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = B(c[0] + v.co.x * size[0], c[1] + v.co.z * size[1], c[2] - v.co.y * size[2])
    ob = obj_from_bm(bm, mat, name, smooth=False)
    if bevel > 0: add_mod(ob, "BEVEL", width=bevel, segments=2, limit_method='ANGLE')
    return ob

def cyl(p0, p1, r0, r1, mat, seg=16, name="cyl", cap=True):
    a, b = Vector(p0), Vector(p1)
    ax = (b - a); length = ax.length; ax.normalize()
    up = Vector((0, 1, 0)) if abs(ax.y) < .9 else Vector((1, 0, 0))
    e1 = ax.cross(up).normalized(); e2 = ax.cross(e1).normalized()
    bm = bmesh.new(); ring0, ring1 = [], []
    for k in range(seg):
        ang = 2 * math.pi * k / seg; d = e1 * math.cos(ang) + e2 * math.sin(ang)
        ring0.append(bm.verts.new(B(*(a + d * r0)))); ring1.append(bm.verts.new(B(*(b + d * r1))))
    for k in range(seg):
        k2 = (k + 1) % seg; bm.faces.new([ring0[k], ring0[k2], ring1[k2], ring1[k]])
    if cap:
        if r0 > 0: bm.faces.new(list(reversed(ring0)))
        if r1 > 0: bm.faces.new(ring1)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return obj_from_bm(bm, mat, name)

def torus(c, axis, R, r, mat, seg=32, rseg=8, arc=2 * math.pi, name="torus"):
    c = Vector(c); ax = Vector(axis).normalized()
    up = Vector((0, 1, 0)) if abs(ax.y) < .9 else Vector((1, 0, 0))
    e1 = ax.cross(up).normalized(); e2 = ax.cross(e1).normalized()
    closed = arc >= 2 * math.pi - 1e-4
    def fn(u, v):
        a = arc * u; p = math.pi * 2 * v
        d = e1 * math.cos(a) + e2 * math.sin(a)
        return c + d * (R + r * math.cos(p)) + ax * (r * math.sin(p))
    return grid(fn, seg, rseg, mat, closed_v=True, name=name)

def tube(points, r, mat, seg=8, name="tube"):
    """Swept circle along a polyline of Unity-space points."""
    pts = [Vector(p) for p in points]
    bm = bmesh.new(); rings = []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        up = Vector((0, 1, 0)) if abs(t.y) < .9 else Vector((1, 0, 0))
        e1 = t.cross(up).normalized(); e2 = t.cross(e1).normalized()
        rings.append([bm.verts.new(B(*(p + (e1 * math.cos(2 * math.pi * k / seg) + e2 * math.sin(2 * math.pi * k / seg)) * r))) for k in range(seg)])
    for i in range(len(rings) - 1):
        for k in range(seg):
            k2 = (k + 1) % seg; bm.faces.new([rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]])
    bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return obj_from_bm(bm, mat, name)

def sphere(c, r, mat, name="sphere"):
    bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=r)
    for v in bm.verts: v.co = B(c[0], c[1], c[2]) + v.co
    return obj_from_bm(bm, mat, name)

def hull_point(t, a, out=0.0):
    t = max(.002, t)
    x, y = W(t) * (math.cos(a) + BULGE * math.sin(2 * a)), -Dm(t) * math.sin(a) + Lift(t)
    if out:
        # push outward along the cross-section normal (numerical)
        e = 1e-3
        x2, y2 = W(t) * (math.cos(a + e) + BULGE * math.sin(2 * (a + e))), -Dm(t) * math.sin(a + e) + Lift(t)
        tx, ty = x2 - x, y2 - y; n = math.hypot(tx, ty) or 1
        nx, ny = ty / n, -tx / n
        if nx * math.cos(a) < 0 and abs(math.cos(a)) > .05: nx, ny = -nx, -ny
        elif abs(math.cos(a)) <= .05 and ny > 0: nx, ny = -nx, -ny
        x += nx * out; y += ny * out
    return Vector((x, y, (t - .5) * L))

# ------------------------------------------------------------------ hull
def build_hull(is_boat):
    # dark caulk shell underneath, then individual planks with small gaps
    grid(lambda u, v: hull_point(u, math.pi * v, -.005), 64, 36, "SF_Caulk", name="caulk")
    strakes = 9 if is_boat else 15
    stripe_band = None if is_boat else (4, 5)
    for side in (0, 1):
        for k in range(strakes):
            a0 = (math.pi / 2) * k / strakes; a1 = (math.pi / 2) * (k + 1) / strakes
            if side: a0, a1 = math.pi - a1, math.pi - a0
            gap = .012
            mat = "SF_Wood"
            if stripe_band and stripe_band[0] <= k <= stripe_band[1]: mat = "SF_Stripe"
            ob = grid(lambda u, v, a0=a0, a1=a1: hull_point(u, a0 + gap + (a1 - a0 - 2 * gap) * v, .0), 64, 2, mat, name="plank", flip=bool(side))
            add_mod(ob, "SOLIDIFY", thickness=.045, offset=1)
    # gold moulding lines between bands and along the waterline of the "sky"
    for a in ([.0, math.pi * .5 * 4 / strakes, math.pi * .5 * 6 / strakes] if not is_boat else [.0]):
        for sd in (1, -1):
            aa = a if sd == 1 else math.pi - a
            pts = [hull_point(i / 60, aa, .05) for i in range(1, 61)]
            tube(pts, .045 if a == 0 else .035, "SF_Brass", name="moulding")
    # keel beam from bow to stern along the bottom
    pts = [hull_point(i / 60, math.pi / 2, .04) for i in range(1, 61)]
    tube(pts, .09, "SF_Dark", name="keelbeam")

def build_deck_and_bulwark(is_boat):
    # deck planks running fore-aft
    n = 10 if is_boat else 18
    for k in range(n):
        v0, v1 = k / n + .004, (k + 1) / n - .004
        ob = grid(lambda u, v, v0=v0, v1=v1: Vector(((1 - 2 * (v0 + (v1 - v0) * v)) * W(max(.004, u)) * .985, Lift(max(.004, u)) - .02, (max(.004, u) - .5) * L)), 48, 1, "SF_Deck", name="deckplank")
        add_mod(ob, "SOLIDIFY", thickness=.03, offset=-1)
    grid(lambda u, v: Vector(((1 - 2 * v) * W(max(.004, u)), Lift(max(.004, u)) - .055, (max(.004, u) - .5) * L)), 48, 1, "SF_Caulk", name="deckbase")
    # bulwark: inner and outer skin from deck to rail, with a capping rail
    h = .28 if is_boat else .35
    for sd in (1, -1):
        def skin(u, v, sd=sd, off=0.0):
            t = max(.004, u); return Vector((sd * (W(t) + off), Lift(t) + Bulwark(t, is_boat) * v, (t - .5) * L))
        ob = grid(lambda u, v: skin(u, v), 60, 2, "SF_Wood", name="bulwark", flip=(sd < 0))
        add_mod(ob, "SOLIDIFY", thickness=.06, offset=0)
        cap = [Vector((sd * W(i / 60), Lift(i / 60) + Bulwark(i / 60, is_boat) + .02, (i / 60 - .5) * L)) for i in range(1, 61)]
        tube(cap, .06, "SF_Dark", name="caprail")
        cap2 = [p + Vector((sd * .02, .05, 0)) for p in cap]
        tube(cap2, .028, "SF_Brass", name="capgold")
        # stanchions on the inside every few steps
        for i in range(3, 58, 4):
            t = i / 60
            hb = Bulwark(t, is_boat)
            box((sd * (W(t) - .05), Lift(t) + hb / 2, (t - .5) * L), (.06, hb, .06), "SF_Dark", bevel=.01, name="stanchion")
    # transom (stern cap) to close the hull end
    t = .995
    ob = grid(lambda u, v: Vector(((1 - 2 * v) * W(t) * (math.cos(math.pi * .5 * u) + BULGE * math.sin(math.pi * u)), Lift(t) - Dm(t) * math.sin(math.pi * .5 * u) + h * (1 - u), (t - .5) * L + .02)), 10, 10, "SF_Wood", name="transom")
    add_mod(ob, "SOLIDIFY", thickness=.05, offset=0)

def build_portholes():
    a = .5
    for sd in (1, -1):
        for i in range(12):
            t = .2 + i * .055
            if t > .86: break
            p = hull_point(t, a if sd == 1 else math.pi - a, .04)
            nrm = (hull_point(t, a if sd == 1 else math.pi - a, .1) - hull_point(t, a if sd == 1 else math.pi - a, 0)).normalized()
            torus(p, nrm, .17, .045, "SF_Brass", seg=18, rseg=6, name="porthole")
            cyl(p - nrm * .05, p + nrm * .005, .15, .15, "SF_Window", seg=16, name="glass")

def build_castle():
    # stern castle: footprint z 4.05..6.75, |x| < 1.25, walkable roof at y = 1.71 (matches DeckHeight)
    z0, z1, hw, top = 4.05, 6.75, 1.25, 1.71
    base = Lift(Tz(z0))
    box((0, (top + base) / 2 - .05, (z0 + z1) / 2), (hw * 2, top - base, z1 - z0), "SF_Wood", bevel=.03, name="castle")
    # panelled front wall with a door and two windows
    box((0, base + .55, z0 - .02), (.6, 1.05, .06), "SF_Dark", bevel=.02, name="door")
    torus((0, base + 1.05, z0 - .05), (0, 0, 1), .3, .04, "SF_Brass", seg=16, rseg=6, arc=math.pi, name="doorarch")
    for sx in (-.75, .75):
        box((sx, base + .95, z0 - .01), (.56, .6, .03), "SF_Brass", name="fwinframe")
        box((sx, base + .95, z0 - .03), (.44, .48, .03), "SF_Window", name="fwin")
    # side windows
    for sd in (1, -1):
        for zz in (4.7, 5.5, 6.25):
            box((sd * (hw + .01), 1.0, zz), (.03, .58, .52), "SF_Brass", name="swinframe")
            box((sd * (hw + .03), 1.0, zz), (.03, .46, .4), "SF_Window", name="swin")
    # bulging stern gallery overhanging the engine: curved glass wall with mullions and a balcony
    gz = z1
    def gallery(u, v):
        a = math.pi * (u - .5) * .95
        return Vector((math.sin(a) * hw * 1.08, .45 + v * 1.0, gz + math.cos(a) * .55))
    ob = grid(gallery, 20, 4, "SF_Window", name="galleryglass")
    for k in range(9):
        u = k / 8; a = math.pi * (u - .5) * .95
        p0 = Vector((math.sin(a) * hw * 1.1, .42, gz + math.cos(a) * .57)); p1 = p0 + Vector((0, 1.06, 0))
        cyl(p0, p1, .035, .035, "SF_Brass", seg=6, name="mullion")
    for y, r in ((.42, .07), (1.46, .07), (.95, .03)):
        pts = []
        for k in range(25):
            a = math.pi * (k / 24 - .5) * .95; pts.append(Vector((math.sin(a) * hw * 1.11, y, gz + math.cos(a) * .58)))
        tube(pts, r, "SF_Brass", name="gallerybar")
    # gallery roof overhang and balcony floor
    for y in (.4, 1.52):
        def plate(u, v, y=y):
            a = math.pi * (u - .5) * .97; rr = v
            return Vector((math.sin(a) * hw * 1.25 * rr + 0, y, gz - .05 + math.cos(a) * .75 * rr))
        ob = grid(plate, 20, 3, "SF_Dark", name="galleryplate")
        add_mod(ob, "SOLIDIFY", thickness=.07, offset=0)
    # roof: planked deck with a railing of balusters so the captain can walk up there
    for k in range(8):
        x0 = -hw + 2 * hw * k / 8 + .01; x1 = -hw + 2 * hw * (k + 1) / 8 - .01
        box(((x0 + x1) / 2, top - .015, (z0 + z1) / 2), (x1 - x0, .03, z1 - z0), "SF_Deck", name="roofplank")
    rail_y = top + .42
    corners = [(-hw, z0 + .25), (-hw, z1), (hw, z1), (hw, z0 + .25)]
    for (xa, za), (xb, zb) in zip(corners, corners[1:]):
        a, b = Vector((xa, rail_y, za)), Vector((xb, rail_y, zb))
        cyl(a, b, .04, .04, "SF_Dark", seg=8, name="roofrail")
        cyl(a + Vector((0, .05, 0)), b + Vector((0, .05, 0)), .02, .02, "SF_Brass", seg=6, name="roofrailgold")
        n = max(2, int((b - a).length / .22))
        for i in range(n + 1):
            p = a.lerp(b, i / n)
            cyl(Vector((p.x, top, p.z)), Vector((p.x, rail_y, p.z)), .022, .03, "SF_Dark", seg=6, name="baluster")
    # gold scrollwork on the corners and two big stern lanterns
    for sd in (1, -1):
        pts = [Vector((sd * (hw + .06), top - .05 - .9 * (k / 16), z1 + .1 * math.sin(k / 16 * math.pi) + .02)) for k in range(17)]
        tube(pts, .06, "SF_Brass", name="cornerscroll")
        torus((sd * (hw + .06), top - .1, z1 + .15), (1, 0, 0), .18, .04, "SF_Brass", seg=14, rseg=6, arc=math.pi * 1.6, name="scroll")
        lp = Vector((sd * (hw + .1), top + .75, z1 + .1))
        cyl(lp - Vector((0, .75, 0)), lp - Vector((0, .25, 0)), .03, .03, "SF_Brass", seg=6, name="lanternpost")
        cyl(lp - Vector((0, .25, 0)), lp + Vector((0, .05, 0)), .08, .08, "SF_Lantern", seg=8, name="lanternglass")
        for k in range(4):
            a = k * math.pi / 2 + math.pi / 4
            cyl(lp + Vector((math.cos(a) * .09, -.27, math.sin(a) * .09)), lp + Vector((math.cos(a) * .09, .07, math.sin(a) * .09)), .012, .012, "SF_Brass", seg=4, name="lanternbar")
        cyl(lp + Vector((0, .05, 0)), lp + Vector((0, .22, 0)), .12, .015, "SF_Brass", seg=8, name="lanterncap")
        cyl(lp - Vector((0, .3, 0)), lp - Vector((0, .25, 0)), .11, .11, "SF_Brass", seg=8, name="lanternbase")
    # stairs from the main deck up to the castle roof (cosmetic, port side)
    for k in range(6):
        y = base + (top - base) * (k + .5) / 6
        box((-hw + .35, y, z0 - .55 + k * .09), (.6, .05, .25), "SF_Dark", name="step")

def build_figurehead():
    # original figurehead: a gilded comet-bird with swept wings at the stem
    stem = Vector((0, .75, -7.15))
    sphere(stem + Vector((0, .1, -.15)), .2, "SF_Brass", name="head")
    pts = [stem + Vector((0, .1 - .5 * (k / 12) ** 1.5, -.15 + .9 * (k / 12))) for k in range(13)]
    tube(pts, .12, "SF_Brass", name="body")
    for sd in (1, -1):
        for f in range(5):
            root = stem + Vector((sd * .08, .12 - f * .07, .0 + f * .13))
            length = .95 - f * .12
            def feather(u, v, root=root, f=f, length=length):
                # swept-back curved feather, widest near the middle
                ang = math.radians(35 + f * 9)
                along = Vector((sd * math.sin(ang), math.cos(ang) * .55 - .1 * f, .55 + .15 * u)) .normalized()
                p = root + along * (length * u) + Vector((0, .18 * math.sin(u * math.pi), 0))
                width = .16 * math.sin(math.pi * min(1, u * 1.15)) + .02
                return p + Vector((0, 0, 1)) * (width * (v - .5))
            ob = grid(feather, 10, 1, "SF_Brass", name="feather")
            add_mod(ob, "SOLIDIFY", thickness=.025, offset=0)
    # stem post rising from the keel to the bowsprit
    pts = [Vector((0, -Dm(.02) + Lift(.02) + .1 + k * .16, -6.9 - .3 * math.sin(k / 13 * math.pi / 2))) for k in range(14)]
    tube(pts, .1, "SF_Dark", name="stem")

def build_engine(is_boat):
    if is_boat:
        c, z0, z1, r0, r1 = Vector((0, -.2, 0)), 6.5, 8.3, .55, .75
    else:
        c, z0, z1, r0, r1 = Vector((0, -.3, 0)), 6.4, 8.6, .8, 1.0
    # drum with segmented iron plates, brass bands and a flared nozzle
    def drum(u, v):
        a = 2 * math.pi * v; z = z0 + (z1 - z0) * u
        r = r0 + (r1 - r0) * u + .03 * math.cos(a * 12) ** 8
        return Vector((math.cos(a) * r, c.y + math.sin(a) * r, z))
    grid(drum, 12, 48, "SF_Iron", closed_v=True, name="drum")
    for k in range(4):
        z = z0 + (z1 - z0) * k / 3
        torus((0, c.y, z), (0, 0, 1), r0 + (r1 - r0) * k / 3 + .02, .07 if is_boat else .1, "SF_Brass", seg=32, rseg=8, name="band")
    def nozzle(u, v):
        a = 2 * math.pi * v; z = z1 + .7 * u * (.6 if is_boat else 1)
        r = r1 * (.95 + .3 * u * u)
        return Vector((math.cos(a) * r, c.y + math.sin(a) * r, z))
    ob = grid(nozzle, 6, 40, "SF_Brass", closed_v=True, name="nozzle")
    add_mod(ob, "SOLIDIFY", thickness=.05, offset=0)
    # glowing inner throat so the flame looks like it comes from inside
    cyl((0, c.y, z1 + .1), (0, c.y, z1 - .3), r1 * .85, r1 * .6, "SF_Lantern", seg=24, name="throat")
    cyl((0, c.y, z0 + .05), (0, c.y, z0 - .1), r0 * .9, r0 * .4, "SF_Iron", seg=24, name="drumcap")
    if not is_boat:
        # four fins around the drum and the two small vents beside it
        for k in range(4):
            a = math.pi / 4 + k * math.pi / 2; d = Vector((math.cos(a), math.sin(a), 0))
            p0 = Vector((0, c.y, z0 + .3)) + d * r0; p1 = Vector((0, c.y, z1 - .1)) + d * (r1 + .45)
            box(((p0 + p1) / 2).to_tuple(), (.06, .06, .06), "SF_Brass", name="finroot")
            ob = grid(lambda u, v, d=d: Vector((0, c.y, z0 + .4 + (z1 - z0 - .4) * u)) + d * (r0 + (r1 - r0) * u + (.1 + .4 * u) * v), 6, 2, "SF_Brass", name="fin")
            add_mod(ob, "SOLIDIFY", thickness=.05, offset=0)
        for sd in (1, -1):
            cyl((sd * 1.15, .35, 6.6), (sd * 1.15, .35, 7.8), .28, .36, "SF_Iron", seg=16, name="vent")
            torus((sd * 1.15, .35, 7.8), (0, 0, 1), .37, .05, "SF_Brass", seg=20, rseg=6, name="ventring")
            cyl((sd * 1.15, .35, 7.82), (sd * 1.15, .35, 7.6), .3, .2, "SF_Lantern", seg=12, name="ventglow")
            box((sd * 1.0, .2, 6.8), (.3, .25, .9), "SF_Dark", bevel=.03, name="ventmount")
        # support struts from the hull to the drum
        for sd in (1, -1):
            cyl((sd * .5, Lift(Tz(6.2)) - .6, 6.2), (sd * .5, c.y + .3, 6.8), .07, .07, "SF_Brass", seg=6, name="strut")

def build_bow_details():
    # catheads, anchor and hawse holes near the bow
    for sd in (1, -1):
        t = .09; p = Vector((sd * (W(t) + .1), Lift(t) + .2, (t - .5) * L))
        box(p.to_tuple(), (.35, .12, .12), "SF_Dark", bevel=.015, name="cathead")
        a = Vector((sd * (W(.13) + .08), Lift(.13) - .5, (.13 - .5) * L))
        cyl(a, a + Vector((0, .6, 0)), .03, .03, "SF_Iron", seg=6, name="anchorshank")
        torus(a + Vector((0, .05, 0)), (sd, 0, 0), .2, .035, "SF_Iron", seg=12, rseg=5, arc=math.pi, name="anchorarms")

def uv_box(ob, scale=.5):
    me = ob.data
    if not me.uv_layers: me.uv_layers.new(name="UVMap")
    uv = me.uv_layers.active.data
    for poly in me.polygons:
        n = poly.normal; ax = max(range(3), key=lambda i: abs(n[i]))
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            if ax == 0: u, v = co.y, co.z
            elif ax == 1: u, v = co.x, co.z
            else: u, v = co.x, co.y
            uv[li].uv = (u * scale, v * scale)

def finish(name, out_dir):
    # apply modifiers, merge everything into one mesh with material slots, auto-smooth, export
    bpy.ops.object.select_all(action='DESELECT')
    for ob in parts:
        ob.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.convert(target='MESH')
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name; ob.data.name = name
    uv_box(ob)
    bm = bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data); bm.free()
    try:
        bpy.ops.object.shade_auto_smooth(angle=math.radians(40))
    except Exception:
        try: bpy.ops.object.shade_smooth_by_angle(angle=math.radians(40))
        except Exception: pass
    path = os.path.join(out_dir, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, mesh_smooth_type='FACE', use_mesh_modifiers=True, add_leaf_bones=False, path_mode='STRIP')
    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    print(f"[starfall] wrote {path}: {tris} triangles, {len(ob.data.materials)} materials")
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out_dir, name + ".blend"))
    return ob

def build(name, is_boat, out_dir, castle=True):
    global parts
    reset(); parts = []
    build_hull(is_boat)
    build_deck_and_bulwark(is_boat)
    build_engine(is_boat)
    if not is_boat:
        build_portholes(); build_figurehead(); build_bow_details()
        if castle: build_castle()
    return finish(name, out_dir)

if __name__ == "__main__":
    argv = sys.argv
    out = argv[argv.index("--") + 1] if "--" in argv else (argv[1] if len(argv) > 1 else ".")
    os.makedirs(out, exist_ok=True)
    build("Galeao", False, out)              # every ship with more than one mast (stern castle)
    build("Chalupa", False, out, castle=False)  # single-mast ships
    build("Bote", True, out)

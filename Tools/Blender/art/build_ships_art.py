# STARFALL ships, full models (hull, castle, masts, solar sails, rigging, wing sails, engine, details).
# Original designs in the warm "sailing ships in space" style. Design units match ShipBuilder.cs:
# hull length L = 14, bow at -Z, Y up, deck at Lift(t), rail half width W(t), castle roof y = 1.71.
#   SFA_TEX=<textures dir> python build_ships_art.py <out_dir> [preview]
import math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from mathutils import Vector, Matrix
import sfmesh
from sfmesh import Builder, make_materials, export_fbx, V

L = 14.0
def W(t): t = max(0.0, t); return 2.1 * math.sqrt(t) * (1 - .35 * t * t)
def D(t): t = max(0.0, t); return 1.7 * (t ** .35) * (1 - .25 * t)
def Lift(t): return .9 * (1 - t) ** 3
def Tz(z): return z / L + .5
def Zt(t): return (t - .5) * L
METRE = 2.5          # design unit -> metres for a corvette (ShipUnit); used for texture density only
TEXM = 2.4           # metres covered by one texture tile

CLASSES = {
    # name: masts [(z, height, sail scale)], guns per side, helm z, castle, style
    "Galeao": dict(masts=[(-3.8, 9, .82), (-.6, 11.5, 1.0), (3.3, 8, .74)], guns=4, helm=2.2, castle=True, boat=False, style="merchant"),
    "Fragata": dict(masts=[(-3.8, 9, .82), (-.6, 11.5, 1.0), (3.3, 8, .74)], guns=5, helm=2.2, castle=True, boat=False, style="navy"),
    "Corveta": dict(masts=[(-3.8, 9, .82), (-.6, 11.5, 1.0), (3.3, 8, .74)], guns=3, helm=2.2, castle=True, boat=False),
    "Chalupa": dict(masts=[(-1.0, 10, 1.0)], guns=1, helm=3.2, castle=False, boat=False),
    "Bote": dict(masts=[(-1.2, 6, .62)], guns=0, helm=4.7, castle=False, boat=True),
}
DAVIT_Z = 3.6

# ------------------------------------------------------------------ hull shape (visual)
BULGE = .2
def Depth(t, boat):
    # deep rounded belly, cut-water bow, the stern sweeps up to a rounded counter under the gallery
    t = max(0.0, min(1.0, t))
    d = 4.1 * (t ** .5) * (1 - .62 * t ** 2.2)
    return d * (.72 if boat else 1.0)

def hull_pt(t, a, boat, out=0.0):
    """a in [0, pi]: 0 = starboard rail, pi/2 = keel, pi = port rail."""
    t = max(.0015, min(1.0, t))
    s, c = math.sin(a), math.cos(a)
    w = W(t)
    x = w * (c + BULGE * math.sin(2 * a))
    # bowl: fuller than an ellipse near the waterline, narrowing to a soft V at the keel
    y = Lift(t) - Depth(t, boat) * (s ** 1.35) * (1 - .06 * s ** 8)
    p = Vector((x, y, Zt(t)))
    if out:
        e = 1e-3
        p2 = hull_pt(t, a + e, boat); tx, ty = p2.x - p.x, p2.y - p.y; n = math.hypot(tx, ty) or 1
        nx, ny = ty / n, -tx / n
        if nx * c < -1e-6 or (abs(c) < 1e-3 and ny > 0): nx, ny = -nx, -ny
        p.x += nx * out; p.y += ny * out
    return p

def girth(t, boat, a0, a1, n=24):
    acc = 0; prev = hull_pt(t, a0, boat)
    for i in range(1, n + 1):
        p = hull_pt(t, a0 + (a1 - a0) * i / n, boat); acc += (p - prev).length; prev = p
    return acc

def bulwark_h(t, boat):
    h = .3 if boat else .42
    if not boat and t < .18: h += .65 * ((.18 - t) / .18) ** 1.5      # rail sweeps up into the bow
    return h


class Ship:
    def __init__(self, name):
        self.name = name; self.cfg = CLASSES[name]; self.boat = self.cfg["boat"]
        self.b = Builder(name)

    # -------------------------------------------------------------- hull
    def hull(self):
        b, boat = self.b, self.boat
        # planked shell, UV: s along the length, t along the girth (both in texture tiles)
        def uv(u, v):
            t = u; a = math.pi * v
            g = girth(max(t, .02), boat, 0, a, 12) if v > 0 else 0
            return ((t * L * METRE) / TEXM, g * METRE / (TEXM * .5))
        b.grid(lambda u, v: hull_pt(u, math.pi * v, boat), 120, 56, "SFA_HullWood", uvfn=uv,
               face_dir=lambda u, v, p: Vector((math.cos(math.pi * v), -math.sin(math.pi * v), 0)))
        # transom (stern plate) closing the hull at t = 1
        tS = 1.0
        b.grid(lambda u, v: Vector((hull_pt(tS, math.pi * u, boat).x * (1 - v), Lift(tS) + (hull_pt(tS, math.pi * u, boat).y - Lift(tS)) * (1 - v), Zt(tS))),
               40, 6, "SFA_DarkWood", face_dir=lambda u, v, p: Vector((0, 0, 1)), uvfn=lambda u, v: (u * 3, v))
        # painted band under the rail, a raised wale above and below it
        a0, a1 = (.05, .16) if not boat else (.04, .13)
        b.grid(lambda u, v: hull_pt(.02 + .975 * u, a0 + (a1 - a0) * (v % 1), boat, .012) if v <= 1 else None, 110, 4, "SFA_Paint",
               uvfn=lambda u, v: (u * L * METRE / TEXM, v * .4), face_dir=lambda u, v, p: Vector((1, -.2, 0)))
        b.grid(lambda u, v: hull_pt(.02 + .975 * u, math.pi - a1 + (a1 - a0) * v, boat, .012), 110, 4, "SFA_Paint",
               uvfn=lambda u, v: (u * L * METRE / TEXM, v * .4), face_dir=lambda u, v, p: Vector((-1, -.2, 0)))
        for side in (0, 1):
            for a, r, mat in ((.012, .05, "SFA_Brass"), (a0 - .006, .035, "SFA_Brass"), (a1 + .008, .035, "SFA_Brass"), (.34, .04, "SFA_DarkWood"), (.62, .035, "SFA_DarkWood")):
                aa = a if side == 0 else math.pi - a
                pts = [hull_pt(t, aa, boat, r * .6) for t in [i / 80 for i in range(1, 81)] if t > .015]
                b.tube(pts, r, mat, seg=6, uv_len=1.2)
        # keel: a dark timber spine with a brass shoe, flowing into the stem at the bow
        keel = [hull_pt(t, math.pi / 2, boat, .05) + Vector((0, -.06, 0)) for t in [i / 60 for i in range(2, 61)]]
        b.tube(keel, .1, "SFA_DarkWood", seg=8, uv_len=2)
        b.tube([p + Vector((0, -.1, 0)) for p in keel], .05, "SFA_Brass", seg=6, uv_len=2)
        if not boat:
            self.portholes(); self.stem_and_bowsprit(); self.wings(); self.figure_lights(); self.fins(); self.bow_ornament()
        else:
            self.wings(.62)

    def portholes(self):
        b = self.b
        rows = (.26, .4) if self.cfg.get("style") == "navy" else (.26,)
        for side in (-1, 1):
          for ar in rows:
            for k in range(12):
                t = .16 + k * .055
                a = ar if side > 0 else math.pi - ar
                p = hull_pt(t, a, False, .01)
                n = (hull_pt(t, a, False, .1) - p).normalized()
                b.torus(p, n, .085, .022, "SFA_Brass", seg=14, rseg=5)
                b.disc(p + n * .004, n, .07, "SFA_Glass", seg=12)

    def stem_and_bowsprit(self):
        b = self.b
        # stem: follows the bow cut-water from the keel up past the rail and rolls into a brass nautilus scroll
        pts = []
        for i in range(26):
            t = .2 * (1 - i / 25) + .0015
            p = hull_pt(t, math.pi / 2, False, .06)
            pts.append(p + Vector((0, 0, -.06)))
        top0 = Vector((0, Lift(0) + bulwark_h(0, False) + .55, Zt(0) - .7))
        for i in range(1, 8):
            pts.append(pts[-1].lerp(top0, i / 7) if i < 7 else top0)
        b.tube(pts, .12, "SFA_DarkWood", seg=10, uv_len=2)
        b.tube([p + Vector((0, 0, -.1)) for p in pts[:26]], .05, "SFA_Brass", seg=6, uv_len=2)
        spiral = []
        for i in range(60):
            th = i / 59 * math.pi * 3.4
            r = .85 * math.exp(-th * .3)
            spiral.append(top0 + Vector((0, .85 - math.cos(th) * r, -math.sin(th) * r)))
        b.tube(spiral, .08, "SFA_Brass", seg=8, radii=[.14 * math.exp(-i / 59 * 1.5) + .025 for i in range(60)])
        # gilded scroll-work on both bows and quarters
        for side in (-1, 1):
            for (t0, a0, sc_, flip) in ((.05, .1, 1.0, 1), (.9, .2, .8, -1)):
                c0 = hull_pt(t0, a0 if side > 0 else math.pi - a0, False, .04)
                pts = []
                for i in range(40):
                    th = i / 39 * math.pi * 2.6
                    r = .7 * sc_ * math.exp(-th * .35)
                    pts.append(c0 + Vector((side * .02 * i / 39, -math.cos(th) * r * .6 + .3 * sc_, flip * (i / 39 * 1.6 * sc_ - math.sin(th) * r * .4))))
                b.tube(pts, .035, "SFA_Brass", seg=6, radii=[.05 * (1 - i / 45) + .012 for i in range(40)])
        # bowsprit + jib boom, angled up like a lance
        base = Vector((0, Lift(.06) + .25, Zt(.06)))
        d = Vector((0, math.sin(math.radians(24)), -math.cos(math.radians(24))))
        tip = base + d * 6.4
        b.cyl(base, tip, .17, .07, "SFA_Spar", seg=12, uv_len=3)
        for f in (.25, .55, .8):
            b.torus(base + d * 6.4 * f, d, .17 - .1 * f + .01, .025, "SFA_Brass", seg=14, rseg=5)
        b.sphere(tip + d * .12, .1, "SFA_Brass", seg=10, rings=6)
        self.bowsprit_tip = tip; self.bowsprit_base = base; self.bow_dir = d
        # spritsail yard across the bowsprit
        m = base + d * 4.0
        b.cyl(m + Vector((-1.6, 0, 0)), m + Vector((1.6, 0, 0)), .05, .05, "SFA_Spar", seg=8)

    def wings(self, wk=1.0):
        """Solar wing sails on brass ribs at the flanks, swept back like fins (they fold in harbour)."""
        b = self.b; boat = self.boat
        for side in (-1, 1):
            t0 = .42 if not boat else .55; root = hull_pt(t0, .3 if side > 0 else math.pi - .3, boat, .05)
            ribs = 5
            tips = []
            for k in range(ribs):
                f = k / (ribs - 1)
                ang = math.radians(12 - 44 * f)       # fan downwards
                swept = (1.0 + 2.6 * f) * wk                 # swept back
                ln = (4.6 - 1.4 * abs(f - .3)) * wk
                tip = root + Vector((side * math.cos(ang) * ln, math.sin(ang) * ln, swept))
                tips.append(tip)
                mid = (root + tip) / 2 + Vector((0, .25, 0))
                pts = [root.lerp(mid, i / 6) if i <= 6 else mid.lerp(tip, (i - 6) / 6) for i in range(13)]
                b.tube(pts, .04, "SFA_Brass", seg=6, radii=[.07 - .045 * i / 12 for i in range(13)])
            # membrane between ribs (billowing a little), solar material, two-sided
            for k in range(ribs - 1):
                A, Bt = tips[k], tips[k + 1]
                def fn(u, v, A=A, Bt=Bt):
                    edge = A.lerp(Bt, u)
                    p = root.lerp(edge, v)
                    bil = math.sin(math.pi * u) * math.sin(math.pi * v) * .18
                    return p + Vector((0, bil, -bil * .3))
                b.grid(fn, 6, 10, "SFA_SolarSail", double=True, uvfn=lambda u, v, k=k: ((k + u) / (ribs - 1), 1 - v))
            b.sphere(root, .14, "SFA_Brass", seg=10, rings=6)

    def fins(self):
        """Ventral keel-sail and a tall stern rudder fin: solar membranes on brass ribs (the film-style silhouette)."""
        b = self.b
        # keel sail under the belly, swept back
        root0, root1 = .32, .72
        def keel(u, v):
            t = root0 + (root1 - root0) * u
            top = hull_pt(t, math.pi / 2, False, .05)
            depth = 2.6 * math.sin(math.pi * u) ** .8 * (1 - .3 * u)
            sweep = 1.4 * v * v
            return top + Vector((0, -depth * v, sweep))
        b.grid(keel, 18, 8, "SFA_SolarSail", double=True, uvfn=lambda u, v: (u, 1 - v))
        b.tube([keel(i / 18, 1) for i in range(19)], .05, "SFA_Brass", seg=6)
        for k in range(5):
            u = (k + .5) / 5
            b.tube([keel(u, j / 6) for j in range(7)], .04, "SFA_Brass", seg=6, radii=[.06 - .03 * j / 6 for j in range(7)])
        # rudder fin rising under the stern gallery
        def rud(u, v):
            t = .9 + .1 * u
            top = Vector((0, Lift(t) - Depth(t, False) * .9, Zt(t)))
            return top + Vector((0, -2.0 * v * (1 - .4 * u), .9 * v + .5 * u * v))
        b.grid(rud, 8, 8, "SFA_DarkWood", double=True, uvfn=lambda u, v: (u * 2, v * 2))
        b.tube([rud(i / 8, 1) for i in range(9)], .06, "SFA_Brass", seg=6)
        b.tube([rud(1, j / 8) for j in range(9)], .06, "SFA_Brass", seg=6)

    def bow_ornament(self):
        """Figurehead: a brass eight-pointed star with swept feather-wings, set on the stem under the bowsprit."""
        b = self.b
        c = Vector((0, Lift(0) + .15, Zt(0) - .45))
        n = Vector((0, .2, -1)).normalized()
        pts = []
        for k in range(17):
            a = k * math.pi / 8; r = .5 if k % 2 == 0 else .2
            pts.append(c + Vector((math.cos(a) * r, math.sin(a) * r, 0)))
        # star as a fan of thin wedges
        for k in range(16):
            a0, a1 = k * math.pi / 8, (k + 1) * math.pi / 8
            r0 = .5 if k % 2 == 0 else .2; r1 = .5 if (k + 1) % 2 == 0 else .2
            p0 = c + Vector((math.cos(a0) * r0, math.sin(a0) * r0, 0)); p1 = c + Vector((math.cos(a1) * r1, math.sin(a1) * r1, 0))
            tip = c + Vector((0, 0, -.12))
            v0 = b.bm.verts.new(sfmesh.B(p0)); v1 = b.bm.verts.new(sfmesh.B(p1)); vt = b.bm.verts.new(sfmesh.B(tip)); vb = b.bm.verts.new(sfmesh.B(c + Vector((0, 0, .06))))
            b.face([v0, v1, vt], [(0, 0), (1, 0), (.5, 1)], "SFA_Brass", False, out=Vector((0, 0, -1)))
            b.face([v1, v0, vb], [(0, 0), (1, 0), (.5, 1)], "SFA_Brass", False, out=Vector((0, 0, 1)))
        b.sphere(c + Vector((0, 0, -.1)), .09, "SFA_Lantern", seg=10, rings=6)
        for side in (-1, 1):
            for f in range(5):
                ln = 1.6 - f * .22
                ang = math.radians(10 + f * 9)
                p0 = c + Vector((side * .25, .05 - f * .06, .1))
                pts = [p0 + Vector((side * math.cos(ang) * ln * i / 8, math.sin(ang) * ln * i / 8 * .6 - .1 * (i / 8) ** 2, .55 * ln * (i / 8) ** 1.4)) for i in range(9)]
                b.tube(pts, .04, "SFA_Brass", seg=6, radii=[.07 * (1 - i / 9) + .012 for i in range(9)])

    def figure_lights(self):
        b = self.b
        # bow lanterns on the cathead, very small and warm
        for side in (-1, 1):
            p = Vector((side * (W(.08) + .15), Lift(.08) + bulwark_h(.08, False) + .15, Zt(.08)))
            b.cyl(p - Vector((0, .35, 0)), p, .03, .03, "SFA_Iron", seg=6)
            b.lathe(p, (0, 1, 0), [(0, .0), (.02, .07), (.18, .07), (.2, .04), (.26, .0)], "SFA_Brass", seg=8, cap0=False)
            b.sphere(p + Vector((0, .1, 0)), .055, "SFA_Lantern", seg=8, rings=6)

    # -------------------------------------------------------------- deck and rails
    def deck(self):
        b, boat = self.b, self.boat
        t0, t1 = .02, .995
        b.grid(lambda u, v: Vector(((1 - 2 * v) * (W(t0 + (t1 - t0) * u) - .01), Lift(t0 + (t1 - t0) * u) - .005, Zt(t0 + (t1 - t0) * u))),
               90, 8, "SFA_Deck", face_dir=lambda u, v, p: Vector((0, 1, 0)),
               uvfn=lambda u, v: (v * 2 * W(t0 + (t1 - t0) * u) * METRE / TEXM, (t0 + (t1 - t0) * u) * L * METRE / TEXM))
        # bulwarks: inner wall, outer is the hull continuing up; capped with a dark rail and brass trim
        for side in (-1, 1):
            def outer(u, v):
                t = t0 + (t1 - t0) * u; h = bulwark_h(t, boat)
                return Vector((side * (W(t) + .02), Lift(t) + h * v, Zt(t)))
            def inner(u, v):
                t = t0 + (t1 - t0) * u; h = bulwark_h(t, boat)
                return Vector((side * (W(t) - .08), Lift(t) + h * v, Zt(t)))
            uvf = lambda u, v: ((t0 + (t1 - t0) * u) * L * METRE / TEXM, v * .3)
            b.grid(outer, 90, 3, "SFA_HullWood", uvfn=uvf, face_dir=lambda u, v, p, s=side: Vector((s, 0, 0)))
            b.grid(inner, 90, 3, "SFA_DarkWood", uvfn=uvf, face_dir=lambda u, v, p, s=side: Vector((-s, 0, 0)))
            cap = [Vector((side * (W(t) - .03), Lift(t) + bulwark_h(t, boat) + .02, Zt(t))) for t in [t0 + (t1 - t0) * i / 90 for i in range(91)]]
            b.tube(cap, .075, "SFA_DarkWood", seg=6, uv_len=1.5)
            b.tube([p + Vector((0, .07, 0)) for p in cap], .03, "SFA_Brass", seg=6, uv_len=1.5)
            # stanchions with little brass knobs every metre or so
            n = 10 if boat else 26
            for k in range(n + 1):
                t = .05 + .92 * k / n
                p = Vector((side * (W(t) - .03), Lift(t), Zt(t)))
                b.box(p + Vector((0, bulwark_h(t, boat) / 2, 0)), (.1, bulwark_h(t, boat), .1), "SFA_DarkWood", uv_scale=.5)
        # stern rail across the transom
        tS = t1; hS = bulwark_h(tS, boat)
        b.box(Vector((0, Lift(tS) + hS / 2, Zt(tS))), (2 * W(tS), hS, .08), "SFA_DarkWood", uv_scale=.5)

    def deck_details(self):
        b, boat, cfg = self.b, self.boat, self.cfg
        if boat:
            # benches and a small binnacle
            for z in (-2.5, -.2, 2.0):
                t = Tz(z); b.box(Vector((0, Lift(t) + .25, z)), (2 * W(t) - .3, .08, .5), "SFA_Deck", uv_scale=.5)
            return
        # main hatch with a grating, capstan, a few barrels and crates (kept clear of walking lanes)
        t = Tz(-2.1); y = Lift(t)
        b.box(Vector((0, y + .12, -2.1)), (1.5, .24, 1.2), "SFA_DarkWood", uv_scale=.5)
        for i in range(7):
            b.box(Vector((0, y + .25, -2.1 - .5 + i * .166)), (1.4, .03, .06), "SFA_Brass")
        t = Tz(1.4); y = Lift(t)
        b.lathe(Vector((0, y, 1.4)), (0, 1, 0), [(0, .32), (.12, .28), (.5, .22), (.62, .3), (.7, .3), (.72, 0)], "SFA_DarkWood", seg=16, cap1=False)
        for k in range(6):
            a = k * math.pi / 3
            b.cyl(Vector((0, y + .58, 1.4)), Vector((math.cos(a) * .75, y + .58, 1.4 + math.sin(a) * .75)), .03, .025, "SFA_Spar", seg=6)
        for (x, z) in ((1.2, -4.6), (-1.15, -4.4), (1.25, .6)):
            tt = Tz(z); yy = Lift(tt)
            b.lathe(Vector((x, yy, z)), (0, 1, 0), [(0, .17), (.18, .21), (.36, .21), (.54, .17)], "SFA_DarkWood", seg=12, cap1=True)
            for hh in (.08, .46): b.torus(Vector((x, yy + hh, z)), (0, 1, 0), .19 + .02 * math.sin(hh * 6), .012, "SFA_Iron", seg=14, rseg=4)
        for (x, z) in ((-1.25, .9), (-1.25, .35)):
            tt = Tz(z); yy = Lift(tt)
            b.box(Vector((x, yy + .2, z)), (.4, .4, .4), "SFA_DarkWood", uv_scale=.6)
        # helm: a spoked wheel on a brass pedestal facing the bow, captain stands behind it (+z)
        hz = cfg["helm"]; t = Tz(hz); y = Lift(t)
        b.box(Vector((0, y + .35, hz)), (.18, .7, .18), "SFA_DarkWood", uv_scale=.5)
        c = Vector((0, y + .82, hz - .05))
        b.torus(c, (0, 0, 1), .42, .03, "SFA_DarkWood", seg=28, rseg=6)
        b.torus(c, (0, 0, 1), .3, .015, "SFA_Brass", seg=24, rseg=4)
        for k in range(8):
            a = k * math.pi / 4
            d = Vector((math.cos(a), math.sin(a), 0))
            b.cyl(c + d * .05, c + d * .56, .022, .016, "SFA_DarkWood", seg=6)
            b.sphere(c + d * .58, .03, "SFA_DarkWood", seg=6, rings=4)
        b.sphere(c, .07, "SFA_Brass", seg=10, rings=6)
        self.b.marker("Helm", Vector((0, y, hz + .6)), (0, 0, -1))
        self.b.marker("Board", Vector((.8, y, hz + .6)), (0, 0, -1))

    # -------------------------------------------------------------- stern castle (walkable roof y = 1.71)
    def castle(self):
        b = self.b
        z0, z1, xh, top = 4.05, 6.75, 1.25, 1.71
        base = Lift(Tz(z0))
        # front wall with a door and two windows
        b.box(Vector((0, (base + top) / 2, z0)), (2 * xh, top - base, .1), "SFA_HullWood", uv_scale=.4)
        b.box(Vector((0, base + .5, z0 - .055)), (.55, 1.0, .02), "SFA_DarkWood")
        b.torus(Vector((0, base + 1.0, z0 - .06)), (0, 0, 1), .275, .03, "SFA_Brass", seg=16, rseg=5, arc=math.pi)
        for x in (-.8, .8):
            b.box(Vector((x, base + .95, z0 - .055)), (.36, .42, .02), "SFA_Glass")
            b.box(Vector((x, base + .95, z0 - .07)), (.44, .5, .015), "SFA_Brass")
        # side walls follow the hull curve inward; roof deck with balustrade
        for side in (-1, 1):
            b.box(Vector((side * xh, (base + top) / 2, (z0 + z1) / 2)), (.1, top - base, z1 - z0), "SFA_HullWood", uv_scale=.4)
            for k in range(3):
                z = z0 + .5 + k * .8
                b.box(Vector((side * (xh + .055), base + .95, z)), (.02, .45, .5), "SFA_Glass")
                b.box(Vector((side * (xh + .065), base + .95, z)), (.015, .53, .58), "SFA_Brass")
        b.box(Vector((0, top - .04, (z0 + z1) / 2)), (2 * xh + .1, .08, z1 - z0 + .1), "SFA_Deck", uv_scale=.4)
        for side in (-1, 1):
            rail = [Vector((side * xh, top + .45, z)) for z in (z0, z1)]
            b.tube(rail, .04, "SFA_DarkWood", seg=6)
            for k in range(9):
                z = z0 + (z1 - z0) * k / 8
                b.lathe(Vector((side * xh, top, z)), (0, 1, 0), [(0, .035), (.1, .05), (.25, .025), (.4, .045), (.45, .03)], "SFA_DarkWood", seg=6)
        b.tube([Vector((-xh, top + .45, z0)), Vector((-.4, top + .45, z0))], .04, "SFA_DarkWood", seg=6)
        b.tube([Vector((.4, top + .45, z0)), Vector((xh, top + .45, z0))], .04, "SFA_DarkWood", seg=6)
        # stairs up both sides of the castle front (port and starboard), going aft
        for side in (-1, 1):
            for k in range(7):
                y = base + (k + 1) * (top - base) / 7
                b.box(Vector((side * (xh + .45), y - .04, z0 - 1.2 + k * .17)), (.6, .06, .2), "SFA_Deck", uv_scale=.5)
        # rounded stern gallery: a curved wall of windows wrapping the back, overhanging the transom
        gz = z1; R = xh
        def gal(u, v):
            a = math.pi * u
            return Vector((math.cos(a) * R * (1 + .08 * v), base + .15 + (top - base - .2) * v, gz + math.sin(a) * .55 * (1 + .1 * v)))
        b.grid(gal, 20, 4, "SFA_HullWood", face_dir=lambda u, v, p: Vector((math.cos(math.pi * u), 0, math.sin(math.pi * u))), uvfn=lambda u, v: (u * 3, v))
        for k in range(7):
            a = math.pi * (k + .5) / 7
            p = Vector((math.cos(a) * R * 1.05, base + .95, gz + math.sin(a) * .58))
            n = Vector((math.cos(a), 0, math.sin(a)))
            rot = Matrix((n.cross(Vector((0, 1, 0))).normalized(), Vector((0, 1, 0)), n)).transposed()
            b.box(p, (.32, .55, .02), "SFA_Glass", rot=rot)
            b.box(p - n * .01, (.4, .63, .015), "SFA_Brass", rot=rot)
        # gilded crown moulding and the two big stern lanterns
        b.torus(Vector((0, top + .02, gz)), (0, 1, 0), R + .05, .05, "SFA_Brass", seg=24, rseg=5, arc=math.pi, a0=0)
        for side in (-1, 1):
            p = Vector((side * (xh - .1), top + .5, z1 + .3))
            b.cyl(p - Vector((0, .5, 0)), p, .035, .035, "SFA_Iron", seg=6)
            b.lathe(p, (0, 1, 0), [(0, 0), (.03, .1), (.28, .1), (.32, .05), (.4, 0)], "SFA_Brass", seg=10)
            b.sphere(p + Vector((0, .15, 0)), .08, "SFA_Lantern", seg=10, rings=6)

    def stern_low(self):
        """Sternwalk without castle (sloop and lifeboat)."""
        pass

    # -------------------------------------------------------------- engine: brass astral turbine under the stern
    def engine(self):
        b, boat = self.b, self.boat
        s = .8 if boat else 1.35
        zc = Zt(1.0) + .35 * s
        yc = Lift(1.0) - Depth(.97, boat) * .62
        c = Vector((0, yc, zc))
        ax = Vector((0, 0, 1))
        # pylon to the hull
        b.box(c + Vector((0, .5 * s, -.6 * s)), (.25 * s, 1.0 * s, 1.4 * s), "SFA_DarkWood", uv_scale=.5)
        # nacelle: bell-shaped brass shroud, inner dark throat, glowing core
        prof = [(-1.1, .25), (-.9, .55), (-.4, .78), (.2, .86), (.55, .84), (.7, .9), (.78, .9)]
        b.lathe(c, ax, [(h * s, r * s) for h, r in prof], "SFA_Brass", seg=28, uv_len=2)
        b.lathe(c, ax, [(.78 * s, .82 * s), (.2 * s, .7 * s), (-.3 * s, .5 * s)], "SFA_Iron", seg=28, lathe_out=False)
        b.disc(c + ax * (-.28 * s), ax, .5 * s, "SFA_EngineCore", seg=24)
        b.sphere(c + ax * (-1.1 * s), .26 * s, "SFA_Brass", seg=12, rings=8)
        # rings and stator vanes
        for h in (-.55, .05, .62):
            b.torus(c + ax * h * s, ax, (.86 if h > 0 else .74) * s, .05 * s, "SFA_DarkWood" if h == .05 else "SFA_Brass", seg=28, rseg=5)
        for k in range(10):
            a = k * 2 * math.pi / 10
            d = Vector((math.cos(a), math.sin(a), 0))
            b.box(c + ax * .4 * s + d * .62 * s, (.03 * s, .25 * s, .5 * s), "SFA_Brass",
                  rot=Matrix((d.cross(ax).normalized(), d, ax)).transposed())
        b.marker("Engine_0", c + ax * .8 * s, (0, 0, 1))
        if not boat:
            # two small side thrusters on the quarters
            for side in (-1, 1):
                p = Vector((side * (W(.93) + .2), Lift(.93) - .7, Zt(.93) + .2))
                b.lathe(p, ax, [(-.5, .1), (-.3, .22), (.2, .25), (.35, .28)], "SFA_Brass", seg=16, cap0=True)
                b.disc(p + ax * .3, ax, .2, "SFA_EngineCore", seg=14)
                b.box(p + Vector((-side * .2, .15, -.1)), (.4, .08, .3), "SFA_DarkWood", uv_scale=.5)
                b.marker(f"Engine_{1 if side < 0 else 2}", p + ax * .35, (0, 0, 1))

    # -------------------------------------------------------------- masts, yards, solar sails, rigging
    def rig(self):
        b, boat = self.b, self.boat
        self.mast_tops = []
        sail_i = 0
        for mi, (z, h, sc) in enumerate(self.cfg["masts"]):
            h = h * 1.22; t = Tz(z); y0 = Lift(t) - .3
            r0 = .2 * sc + .04
            top = Vector((0, Lift(t) + h, z))
            lower = Vector((0, Lift(t) + h * .58, z))
            b.cyl(Vector((0, y0, z)), lower + Vector((0, .3, 0)), r0, r0 * .8, "SFA_Spar", seg=14, uv_len=4)
            b.cyl(lower - Vector((0, .2, 0)), top, r0 * .62, r0 * .3, "SFA_Spar", seg=12, uv_len=4)
            for f in (.12, .3, .45):
                b.torus(Vector((0, y0 + (lower.y - y0) * f + .3, z)), (0, 1, 0), r0 * (1 - .2 * f) + .01, .02, "SFA_Brass", seg=14, rseg=4)
            b.torus(Vector((0, Lift(t) + .02, z)), (0, 1, 0), r0 + .06, .05, "SFA_Brass", seg=16, rseg=5)
            # fighting top (round platform) with a little brass rail
            b.lathe(lower, (0, 1, 0), [(-.12, .1), (-.05, .55 * sc + .2), (.04, .6 * sc + .2), (.06, 0)], "SFA_DarkWood", seg=18, cap1=False)
            b.torus(lower + Vector((0, .35, 0)), (0, 1, 0), .6 * sc + .18, .02, "SFA_Brass", seg=18, rseg=4)
            # truck with a lantern-crystal at the very top
            b.sphere(top + Vector((0, .12, 0)), .11 * sc + .04, "SFA_Brass", seg=10, rings=6)
            self.mast_tops.append((top, lower, z, sc))
            b.marker(f"Mast_{mi}", Vector((0, Lift(t), z)), (0, 1, 0))
            # yards (long, tapering, reaching well past the hull) and the sails between them
            n_sails = 4 if not boat else 2
            ys = [Lift(t) + h * f for f in ((.26, .47, .66, .83, .97) if not boat else (.32, .66, .92))]
            span = [4.8, 4.3, 3.7, 3.0, 2.2] if not boat else [3.0, 2.4, 1.6]
            yard_pts = []
            for k, yy in enumerate(ys):
                half = span[k] * sc * (1.0 if not boat else .9)
                a, c2 = Vector((-half, yy, z - .12)), Vector((half, yy, z - .12))
                b.tube([a, Vector((0, yy, z - .12)), c2], .07 * sc + .03, "SFA_Spar", seg=8, radii=[.03, .09 * sc + .03, .03], uv_len=3)
                for sx in (-1, 1):
                    b.sphere(Vector((sx * half, yy, z - .12)), .045, "SFA_Brass", seg=8, rings=5)
                yard_pts.append((yy, half))
            for k in range(n_sails):
                (yt, ht), (yb, hb) = yard_pts[k + 1], yard_pts[k]
                self.sail(z - .15, yt, yb, ht * .94, hb * .96, belly=(.95 - .12 * k) * sc + .3, idx=sail_i); sail_i += 1
            # stacked small top sail above the last yard (triangular-ish "kite")
            # shrouds: from below the top down to chainplates on both rails, with ratlines
            for side in (-1, 1):
                feet = []
                for k in range(4):
                    tz = t + (k - 1.5) * .022
                    feet.append(Vector((side * (W(tz) + .06), Lift(tz) + bulwark_h(tz, boat) - .05, Zt(tz))))
                    b.box(feet[-1] + Vector((side * .03, -.15, 0)), (.05, .3, .08), "SFA_Iron")
                head = lower + Vector((side * (.5 * sc + .15), 0, 0))
                for fp in feet:
                    b.tube([fp, head], .022, "SFA_Rope", seg=4, cap=False, uv_len=.5)
                for r_ in range(1, 12):
                    f = r_ / 12
                    ps = [fp.lerp(head, f) for fp in feet]
                    b.tube(ps, .01, "SFA_Rope", seg=3, cap=False, uv_len=.5)
                # topmast shrouds to the edge of the top
                for k in (-1, 1):
                    b.tube([lower + Vector((side * (.55 * sc + .15), .05, k * .25)), top - Vector((0, .6, 0))], .016, "SFA_Rope", seg=3, cap=False)
        # stays: forward from each mast top to the next mast base / bowsprit; backstays to the stern
        tops = self.mast_tops
        for i in range(len(tops)):
            top, lower, z, sc = tops[i]
            if i == 0:
                tgt = self.bowsprit_tip if not boat else Vector((0, Lift(.02) + .3, Zt(.02)))
                tgt2 = self.bowsprit_base + self.bow_dir * 3.5 if not boat else tgt
                b.tube([top - Vector((0, .3, 0)), tgt], .025, "SFA_Rope", seg=4, cap=False)
                b.tube([lower, tgt2], .03, "SFA_Rope", seg=4, cap=False)
                if not boat:
                    self.jibs(top, lower)
            else:
                ptop, plower, pz, psc = tops[i - 1]
                b.tube([top - Vector((0, .3, 0)), Vector((0, plower.y + .3, pz))], .022, "SFA_Rope", seg=4, cap=False)
                b.tube([lower, Vector((0, Lift(Tz(pz)) + 1.2, pz))], .025, "SFA_Rope", seg=4, cap=False)
        top, lower, z, sc = tops[-1]
        for side in (-1, 1):
            tS = .97
            b.tube([top - Vector((0, .4, 0)), Vector((side * (W(tS) - .05), Lift(tS) + bulwark_h(tS, boat), Zt(tS)))], .02, "SFA_Rope", seg=4, cap=False)
        # sail energy conduits: brass pipes down each mast to the engine (the sails power the ship)
        if not boat:
            for top, lower, z, sc in tops:
                t = Tz(z)
                b.tube([Vector((.25 * sc + .05, Lift(t) + 3.0, z + .05)), Vector((.25 * sc + .05, Lift(t) + .05, z + .05))], .04, "SFA_Brass", seg=6)

    def sail(self, z, yt, yb, ht, hb, belly, idx):
        """Billowing solar sail between two yards: one big pillow of cloth that puffs forward (-Z), fullest low
        in the middle, with soft horizontal reef creases; the foot curves up between the clews."""
        b = self.b
        def fn(u, v):
            # u across (port -> starboard), v from top yard (0) to bottom yard (1)
            half = ht + (hb - ht) * v
            x = (2 * u - 1) * half
            y = yt + (yb - yt) * v
            su = math.sin(math.pi * u)
            env = su ** .7 * math.sin(math.pi * min(1, v * 1.02)) ** .55 * (.75 + .25 * v)
            crease = 1 - .06 * (math.sin(math.pi * v * 3) ** 2) * su
            foot = .22 * su ** 1.5 * v ** 4              # the foot lifts in the middle
            pull = 1 - .05 * env                          # the leeches pull in as the sail fills
            return Vector((x * pull, y + foot, z - belly * env * crease))
        b.grid(fn, 26, 16, "SFA_SolarSail", double=True, uvfn=lambda u, v: (u, 1 - v),
               face_dir=lambda u, v, p: Vector((0, 0, -1)))
        # bolt rope along the foot and leeches
        pts = [fn(i / 26, 1.0) for i in range(27)]
        b.tube(pts, .02, "SFA_Rope", seg=4, cap=False)
        for u in (0.0, 1.0):
            b.tube([fn(u, j / 16) for j in range(17)], .018, "SFA_Rope", seg=4, cap=False)
        b.marker(f"Sail_{idx}", Vector((0, (yt + yb) / 2, z - belly * .6)), (0, 0, -1))

    def jibs(self, top, lower):
        b = self.b
        tip, base, d = self.bowsprit_tip, self.bowsprit_base, self.bow_dir
        for k, (a, c) in enumerate(((top.lerp(lower, .62), tip), (lower + Vector((0, .2, 0)), base + d * 3.5))):
            foot = Vector((0, Lift(.16) + bulwark_h(.16, False) + .9, Zt(.16))) if k == 1 else base + d * 2.6
            def fn(u, v, a=a, c=c, foot=foot):
                # triangle a (head), c (tack), foot (clew), billowing sideways
                p = a.lerp(c, u) if v == 0 else a.lerp(c, u).lerp(foot, v * (1 - u * .0))
                bil = math.sin(math.pi * u) * math.sin(math.pi * v) * .6
                return p + Vector((bil, 0, 0))
            b.grid(fn, 14, 8, "SFA_SolarSail", double=True, uvfn=lambda u, v: (u, v))

    # -------------------------------------------------------------- gameplay markers
    def markers(self):
        cfg = self.cfg; b = self.b
        # reference markers: the loader uses them to check scale (14 design units apart) and bow direction
        b.marker("Bow", Vector((0, Lift(0), Zt(0))), (0, 0, -1))
        b.marker("Stern", Vector((0, Lift(1), Zt(1))), (0, 0, -1))
        n = cfg["guns"]
        for side in (-1, 1):
            for k in range(n):
                t = .45 if n == 1 else .28 + (.56 - .28) * k / (n - 1)
                p = Vector((side * (W(t) - .32), Lift(t) + .3, Zt(t)))
                b.marker(f"Cannon_{'S' if side > 0 else 'P'}{k}", p, (side, 0, 0))
        if not self.boat:
            for i, side in enumerate((-1, 1)):
                t = Tz(-5.2)
                b.marker(f"Cannon_B{i}", Vector((side * .7, Lift(t) + .3, -5.2)), (0, 0, -1))
        if not self.boat and len(cfg["masts"]) > 1:
            t = Tz(DAVIT_Z)
            for i, side in enumerate((-1, 1)):
                b.marker(f"Davit_{i}", Vector((side * (W(t) + 1.08 / METRE + .35 / METRE), Lift(t) + .15, DAVIT_Z)), (0, 0, -1))
                # davit arms (brass cranes) the lifeboats hang from
                base = Vector((side * (W(t) - .05), Lift(t) + .3, DAVIT_Z))
                for dz in (-1.1, 1.1):
                    p0 = base + Vector((0, 0, dz))
                    pts = [p0 + Vector((side * .9 * math.sin(f * math.pi / 2), 1.2 * math.sin(f * math.pi * .6) + .2 * f, 0)) for f in [i / 8 for i in range(9)]]
                    b.tube(pts, .05, "SFA_Brass", seg=6)

    def build(self):
        self.hull(); self.deck(); self.deck_details(); self.engine()
        if self.cfg["castle"]: self.castle()
        if self.boat:
            self.bowsprit_tip = Vector((0, Lift(0) + .6, Zt(0) - .3)); self.bowsprit_base = self.bowsprit_tip; self.bow_dir = Vector((0, 0, -1))
            # little bow post
            b = self.b
            b.tube([hull_pt(.02, math.pi / 2, True), Vector((0, Lift(0) + .25, Zt(0) - .1)), Vector((0, Lift(0) + .6, Zt(0) - .3))], .09, "SFA_DarkWood", seg=8)
            b.sphere(Vector((0, Lift(0) + .65, Zt(0) - .33)), .1, "SFA_Brass", seg=8, rings=5)
        self.rig(); self.markers()
        style = self.cfg.get("style")
        if style == "navy": self.spanker()
        if style == "merchant": self.cargo()
        return self.b

    def spanker(self):
        """Navy frigates carry a fore-and-aft solar spanker on the mizzen: a sharper, faster silhouette."""
        b = self.b
        z, h, sc = self.cfg["masts"][-1]; h *= 1.22; t = Tz(z)
        gaff_a = Vector((0, Lift(t) + h * .62, z + .1)); gaff_b = gaff_a + Vector((0, .9, 4.2))
        boom_a = Vector((0, Lift(t) + 1.9, z + .1)); boom_b = boom_a + Vector((0, .2, 4.6))
        b.cyl(gaff_a, gaff_b, .07, .04, "SFA_Spar", seg=8); b.cyl(boom_a, boom_b, .08, .05, "SFA_Spar", seg=8)
        def fn(u, v):
            top = gaff_a.lerp(gaff_b, u); bot = boom_a.lerp(boom_b, u)
            p = top.lerp(bot, v)
            bil = math.sin(math.pi * u) * math.sin(math.pi * v) * .5
            return p + Vector((bil, 0, 0))
        b.grid(fn, 14, 12, "SFA_SolarSail", double=True, uvfn=lambda u, v: (u, 1 - v))
        # gilded crown on the stern gallery roof
        top = 1.71
        for k in range(7):
            a = math.pi * k / 6
            p = Vector((math.cos(a) * 1.1, top + .5, 6.75 + math.sin(a) * .45))
            b.cyl(p - Vector((0, .5, 0)), p + Vector((0, .25, 0)), .04, .02, "SFA_Brass", seg=6)
            b.sphere(p + Vector((0, .28, 0)), .06, "SFA_Brass", seg=8, rings=5)

    def cargo(self):
        """Merchant galleons: cargo lashed under nets on the waist and a big hanging stern lantern."""
        b = self.b
        rnd = __import__("random").Random(11)
        for (x, z) in ((.55, -1.3), (-.55, -1.25), (.5, -.25), (-.55, .2), (0, -1.8)):
            t = Tz(z); y = Lift(t)
            for k in range(rnd.randint(1, 3)):
                s_ = rnd.uniform(.35, .5)
                b.box(Vector((x + rnd.uniform(-.06, .06), y + s_ / 2 + k * s_, z + rnd.uniform(-.06, .06))), (s_, s_, s_), "SFA_Deck", uv_scale=.8)
        # net draped over the cargo
        def net(u, v):
            z = -2.0 + 2.5 * u; t = Tz(z); x = (v - .5) * 1.7
            return Vector((x, Lift(t) + 1.15 - .6 * (2 * (v - .5)) ** 2 + .1 * math.sin(u * 9), z))
        for i in range(11):
            b.tube([net(i / 10, j / 8) for j in range(9)], .012, "SFA_Rope", seg=3, cap=False)
        for j in range(9):
            b.tube([net(i / 10, j / 8) for i in range(11)], .012, "SFA_Rope", seg=3, cap=False)
        p = Vector((0, 2.9, 7.3))
        b.cyl(Vector((0, 1.71, 6.6)), p + Vector((0, .5, 0)), .05, .05, "SFA_Iron", seg=6)
        b.lathe(p, (0, 1, 0), [(-.3, 0), (-.25, .18), (.25, .22), (.35, .12), (.5, 0)], "SFA_Brass", seg=12)
        b.sphere(p, .14, "SFA_Lantern", seg=12, rings=8)


def cannon(out_dir, mats):
    """Deck gun: a long brass barrel with a coil heat-sink, on a wooden carriage. Barrel along +Z, 1 unit = 1 m."""
    b = Builder("Canhao")
    ax = Vector((0, 0, 1))
    c = Vector((0, .55, 0))
    prof = [(-.55, 0), (-.56, .1), (-.5, .2), (-.42, .22), (-.3, .2), (.2, .17), (.25, .19), (.3, .16), (1.2, .12), (1.25, .15), (1.38, .15), (1.4, .1)]
    b.lathe(c, ax, prof, "SFA_Brass", seg=20, uv_len=1)
    b.lathe(c, ax, [(1.4, .09), (1.0, .07)], "SFA_Iron", seg=20, lathe_out=False)
    b.disc(c + ax * 1.0, ax, .07, "SFA_EngineCore", seg=16)
    for k in range(6):
        b.torus(c + ax * (.38 + k * .11), ax, .16, .025, "SFA_Iron", seg=18, rseg=5)
    b.sphere(c + ax * -.62, .07, "SFA_Brass", seg=10, rings=6)
    b.cyl(c + Vector((-.3, 0, 0)), c + Vector((.3, 0, 0)), .05, .05, "SFA_Iron", seg=10)
    for sx in (-1, 1):
        b.box(Vector((sx * .26, .32, -.05)), (.08, .5, .9), "SFA_DarkWood", uv_scale=.6)
    b.box(Vector((0, .1, -.05)), (.6, .12, 1.0), "SFA_DarkWood", uv_scale=.6)
    for z in (-.4, .3):
        b.cyl(Vector((-.36, .1, z)), Vector((.36, .1, z)), .03, .03, "SFA_Iron", seg=8)
        for sx in (-1, 1):
            b.torus(Vector((sx * .36, .1, z)), (1, 0, 0), .09, .03, "SFA_DarkWood", seg=14, rseg=5)
    b.marker("Muzzle", c + ax * 1.42, (0, 0, 1))
    b.marker("Pivot", c, (0, 0, 1))
    ob = b.to_object(mats)
    export_fbx(os.path.join(out_dir, "Canhao.fbx"), [ob])
    return ob


def preview(objs, out, view="q", dist=1.0, target=Vector((0, 0, 1.5)), res=(1280, 760), samples=48):
    sc = bpy.context.scene
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 38
    # Blender coords: bow at +Y
    P = {"q": (26, 20, 9), "front": (8, 32, 5), "stern": (16, -26, 8), "side": (34, 0, 3), "deck": (4, 9, 10), "low": (24, 16, -9), "close": (6, 6, 3), "bow": (7, 16, 3)}[view]
    pos = Vector(P) * dist
    cam.location = pos
    cam.rotation_euler = (target - pos).to_track_quat('-Z', 'Y').to_euler()
    for n, e, col, rot in (("key", 3.5, (1, .82, .6), (50, 0, 140)), ("rim", 2.0, (.55, .45, 1), (-50, 0, -30)), ("fill", .5, (.6, .5, .9), (120, 0, 60))):
        li = bpy.data.objects.new(n, bpy.data.lights.new(n, 'SUN')); sc.collection.objects.link(li)
        li.data.energy = e; li.data.color = col; li.rotation_euler = tuple(math.radians(a) for a in rot); li.data.angle = math.radians(3)
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
    bg = w.node_tree.nodes["Background"]
    # gradient sky: violet to deep blue, like a nebula backdrop
    tc = w.node_tree.nodes.new("ShaderNodeTexCoord"); sep = w.node_tree.nodes.new("ShaderNodeSeparateXYZ")
    ramp = w.node_tree.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].color = (.05, .03, .12, 1); ramp.color_ramp.elements[1].color = (.35, .18, .32, 1)
    w.node_tree.links.new(tc.outputs["Generated"], sep.inputs[0]); w.node_tree.links.new(sep.outputs[2], ramp.inputs[0])
    w.node_tree.links.new(ramp.outputs[0], bg.inputs[0]); bg.inputs[1].default_value = .8
    sc.render.engine = 'CYCLES'; sc.cycles.samples = samples; sc.cycles.device = 'CPU'
    try: sc.cycles.use_denoising = True
    except Exception: pass
    sc.view_settings.view_transform = 'AgX' if 'AgX' in [i.identifier for i in sc.view_settings.bl_rna.properties['view_transform'].enum_items] else 'Filmic'
    sc.view_settings.look = 'None'
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.filepath = out
    bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


if __name__ == "__main__":
    args = [a for a in sys.argv[1:] if not a.startswith("-")]
    out = args[0] if args else "."
    only = args[1] if len(args) > 1 else None
    prev = os.environ.get("SFA_PREVIEW")
    os.makedirs(out, exist_ok=True)
    names = [only] if only and only in CLASSES else list(CLASSES)
    for n in names:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        mats = make_materials()
        ship = Ship(n).build()
        ob = ship.to_object(mats)
        tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
        print(f"[starfall] {n}: {tris} triangles")
        export_fbx(os.path.join(out, n + ".fbx"), [ob])
        # LOD1 for distant ships: same silhouette, about a quarter of the triangles, no markers
        lod = ob.copy(); lod.data = ob.data.copy(); lod.name = n + "_LOD1"; bpy.context.scene.collection.objects.link(lod)
        for c in list(lod.children): bpy.data.objects.remove(c)
        dm = lod.modifiers.new("dec", 'DECIMATE'); dm.ratio = .22; dm.use_collapse_triangulate = True
        bpy.context.view_layer.objects.active = lod; bpy.ops.object.modifier_apply(modifier=dm.name)
        print(f"[starfall] {n}_LOD1: {sum(len(p.vertices) - 2 for p in lod.data.polygons)} triangles")
        export_fbx(os.path.join(out, n + "_LOD1.fbx"), [lod])
        bpy.data.objects.remove(lod)
        if prev:
            for v in prev.split(","):
                tgt = Vector((0, 7.5, 1.0)) if v == "bow" else Vector((0, 0, 4.0 if n != "Bote" else 1.0))
                preview([ob], os.path.join(out, f"preview_{n}_{v}.png"), v, dist=(1.0 if n == "Bote" else 1.12) * (1 if n != "Chalupa" else .85),
                        target=tgt)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cannon(out, make_materials())

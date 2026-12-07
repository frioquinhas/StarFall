# STARFALL props: hand weapons (ether blasters, cutlass) and floating-port pieces. Original designs.
# Units: metres, Y up. Weapons: grip at the origin, barrel along +Z, Muzzle marker. Port pieces: origin at floor level.
#   SFA_TEX=<textures dir> python build_props.py <out_dir> [preview]
import math, os, sys, random
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from mathutils import Vector, Matrix
from sfmesh import Builder, make_materials, export_fbx

OUT = sys.argv[1] if len(sys.argv) > 1 else "/tmp/props_out"
PREVIEW = len(sys.argv) > 2
os.makedirs(OUT, exist_ok=True)

def rotx(deg):
    a = math.radians(deg); return Matrix(((1, 0, 0), (0, math.cos(a), -math.sin(a)), (0, math.sin(a), math.cos(a))))

# ------------------------------------------------------------------ weapons
def blaster_pistol():
    b = Builder("PistolaBlaster")
    ax = Vector((0, 0, 1))
    c = Vector((0, .07, 0))
    # brass receiver and barrel with a flared, finned muzzle
    b.lathe(c + ax * -.06, ax, [(0, .0), (.005, .026), (.07, .028), (.08, .022), (.24, .016), (.25, .022), (.27, .03), (.29, .03), (.3, .018)], "SFA_Brass", seg=18, uv_len=.2)
    b.lathe(c + ax * .18, ax, [(.06, .013), (.0, .009)], "SFA_Iron", seg=14, lathe_out=False)
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        d = Vector((math.cos(a), math.sin(a), 0))
        b.box(c + ax * .215 + d * .03, (.004, .022, .05), "SFA_Brass", rot=Matrix((d.cross(ax).normalized(), d, ax)).transposed())
    # ether cell: glowing glass cylinder in a brass cage on top of the receiver
    cc = c + Vector((0, .038, .03))
    b.cyl(cc - ax * .045, cc + ax * .045, .014, .014, "SFA_EngineCore", seg=14)
    for k in range(3):
        b.torus(cc + ax * (-.04 + k * .04), ax, .016, .003, "SFA_Brass", seg=14, rseg=4)
    for k in range(4):
        a = k * math.pi / 2
        b.cyl(cc + Vector((math.cos(a) * .017, math.sin(a) * .017, -.045)), cc + Vector((math.cos(a) * .017, math.sin(a) * .017, .045)), .002, .002, "SFA_Brass", seg=4)
    # hammer, trigger guard, and the carved wooden grip curving down and back like an old flintlock
    b.box(c + Vector((0, .03, -.075)), (.012, .03, .02), "SFA_Iron", rot=rotx(-30))
    b.torus(Vector((0, .01, .0)), (1, 0, 0), .03, .004, "SFA_Brass", seg=16, rseg=4, arc=math.pi * 1.2, a0=math.pi * .9)
    b.box(Vector((0, .03, .005)), (.004, .02, .006), "SFA_Iron")
    pts = [c + Vector((0, -.005, -.05)), Vector((0, .02, -.08)), Vector((0, -.04, -.11)), Vector((0, -.09, -.13)), Vector((0, -.11, -.12))]
    b.tube(pts, .02, "SFA_DarkWood", seg=10, radii=[.022, .021, .02, .022, .026], uv_len=.1)
    b.sphere(Vector((0, -.115, -.12)), .03, "SFA_Brass", seg=12, rings=8)
    b.marker("Muzzle", c + ax * .245, (0, 0, 1))
    b.marker("Grip", Vector((0, -.03, -.09)), (0, 0, 1))
    return b

def blaster_rifle():
    b = Builder("RifleBlaster")
    ax = Vector((0, 0, 1)); c = Vector((0, .05, 0))
    b.lathe(c + ax * -.1, ax, [(0, 0), (.005, .03), (.2, .03), (.22, .022), (.75, .016), (.76, .024), (.8, .034), (.84, .034), (.86, .02)], "SFA_Brass", seg=20, uv_len=.3)
    b.lathe(c + ax * .74, ax, [(.02, .014), (-.06, .01)], "SFA_Iron", seg=14, lathe_out=False)
    for k in range(9):  # heat-sink coils along the barrel
        b.torus(c + ax * (.2 + k * .04), ax, .022, .005, "SFA_Iron", seg=16, rseg=4)
    cc = c + Vector((0, .045, .05))
    b.cyl(cc - ax * .08, cc + ax * .08, .02, .02, "SFA_EngineCore", seg=16)
    for k in range(4):
        b.torus(cc + ax * (-.075 + k * .05), ax, .022, .004, "SFA_Brass", seg=16, rseg=4)
    # brass telescope sight
    sc = c + Vector((0, .09, .2))
    b.lathe(sc, ax, [(-.12, .012), (-.1, .016), (.1, .014), (.13, .019)], "SFA_Brass", seg=14, cap0=True, cap1=True)
    for z in (-.05, .07): b.box(sc + Vector((0, -.022, z)), (.008, .03, .01), "SFA_Brass")
    # wooden stock and fore-grip
    b.box(c + Vector((0, -.02, .25)), (.04, .03, .3), "SFA_DarkWood", uv_scale=4)
    pts = [c + Vector((0, -.01, -.12)), Vector((0, -.03, -.3)), Vector((0, -.07, -.5)), Vector((0, -.1, -.6))]
    b.tube(pts, .03, "SFA_DarkWood", seg=10, radii=[.025, .028, .035, .045], uv_len=.2)
    b.box(Vector((0, -.12, -.62)), (.035, .1, .03), "SFA_Brass")
    b.tube([Vector((0, .0, -.1)), Vector((0, -.08, -.13)), Vector((0, -.12, -.16))], .018, "SFA_DarkWood", seg=8)
    b.torus(Vector((0, -.02, -.08)), (1, 0, 0), .035, .004, "SFA_Brass", seg=16, rseg=4, arc=math.pi * 1.2, a0=math.pi * .9)
    b.marker("Muzzle", c + ax * .75, (0, 0, 1))
    b.marker("Grip", Vector((0, -.08, -.13)), (0, 0, 1))
    b.marker("ForeGrip", c + Vector((0, -.04, .25)), (0, 0, 1))
    return b

def cutlass():
    b = Builder("Sabre")
    # curved blade along +Y from the guard, brass basket hilt, leather grip
    blade_len = .72
    def blade(u, v):
        t = u; curve = .09 * t * t
        w = .036 * (1 - t ** 3 * .7) + .004
        x = (v - .5) * 2 * (.004 * (1 - abs(v - .5) * 1.9))
        return Vector((x, .1 + t * blade_len, curve + (v - .5) * w * 2 * 0 + (v * w)))
    b.grid(blade, 30, 6, "SFA_Iron", double=True, uvfn=lambda u, v: (u, v), face_dir=lambda u, v, p: Vector((1, 0, 0)))
    b.lathe(Vector((0, -.02, .02)), (0, 1, 0), [(0, .014), (.12, .016), (.125, .02), (.13, 0)], "SFA_Leather", seg=12, uv_len=.1)
    b.sphere(Vector((0, -.03, .02)), .022, "SFA_Brass", seg=12, rings=8)
    b.box(Vector((0, .105, .02)), (.016, .014, .08), "SFA_Brass")
    pts = [Vector((0, .1, .06)), Vector((0, .08, .1)), Vector((0, .03, .1)), Vector((0, -.02, .07)), Vector((0, -.03, .03))]
    b.tube(pts, .006, "SFA_Brass", seg=6)
    for s in (-1, 1):
        b.tube([Vector((s * .02, .1, .05)), Vector((s * .035, .06, .085)), Vector((s * .02, .0, .08)), Vector((0, -.025, .045))], .004, "SFA_Brass", seg=5)
    b.marker("Grip", Vector((0, .04, .02)), (0, 1, 0))
    b.marker("Tip", Vector((0, .1 + blade_len, .09)), (0, 1, 0))
    return b

def grenade():
    b = Builder("GranadaEter")
    b.sphere(Vector((0, .05, 0)), .045, "SFA_Brass", seg=16, rings=10)
    for k in range(3): b.torus(Vector((0, .05, 0)), (math.cos(k * 1.05), 0, math.sin(k * 1.05)), .046, .004, "SFA_Iron", seg=20, rseg=4)
    b.cyl(Vector((0, .09, 0)), Vector((0, .11, 0)), .012, .012, "SFA_Iron", seg=10)
    b.sphere(Vector((0, .05, 0)), .02, "SFA_EngineCore", seg=10, rings=6)
    b.torus(Vector((0, .115, 0)), (1, 0, 0), .012, .003, "SFA_Brass", seg=12, rseg=4)
    return b

# ------------------------------------------------------------------ port pieces
def dock_segment(length=10.0, width=3.0):
    b = Builder("Doca")
    # plank deck on two dark beams, brass-capped posts with rope rails along both sides
    n = int(length / .25)
    rnd = random.Random(3)
    for i in range(n):
        z = -length / 2 + (i + .5) * length / n
        b.box(Vector((rnd.uniform(-.03, .03), -.04, z)), (width + rnd.uniform(-.05, .05), .08, length / n - .015), "SFA_Deck", uv_scale=.4)
    for x in (-width / 2 + .2, width / 2 - .2):
        b.box(Vector((x, -.22, 0)), (.22, .28, length), "SFA_DarkWood", uv_scale=.4)
    for s in (-1, 1):
        posts = []
        for k in range(int(length / 2.5) + 1):
            z = -length / 2 + k * 2.5
            p = Vector((s * (width / 2 - .08), 0, z))
            b.cyl(p + Vector((0, -.5, 0)), p + Vector((0, 1.05, 0)), .08, .07, "SFA_DarkWood", seg=10, uv_len=1)
            b.sphere(p + Vector((0, 1.08, 0)), .085, "SFA_Brass", seg=10, rings=6)
            posts.append(p + Vector((0, .95, 0)))
        for a, c in zip(posts[:-1], posts[1:]):
            mid = (a + c) / 2 + Vector((0, -.2, 0))
            pts = [a.lerp(mid, t / 4) if t <= 4 else mid.lerp(c, (t - 4) / 4) for t in range(9)]
            b.tube(pts, .025, "SFA_Rope", seg=5, cap=False, uv_len=.4)
    # under-glow ether stones that keep the dock afloat
    for z in (-length / 3, length / 3):
        b.sphere(Vector((0, -.6, z)), .25, "SFA_EngineCore", seg=12, rings=8, scale=(1, .6, 1))
        b.torus(Vector((0, -.6, z)), (0, 1, 0), .32, .04, "SFA_Brass", seg=20, rseg=5)
    return b

def lantern_post():
    b = Builder("PosteLanterna")
    b.lathe(Vector((0, 0, 0)), (0, 1, 0), [(0, .18), (.1, .16), (.2, .1), (2.6, .07), (2.7, .1), (2.75, .06)], "SFA_Iron", seg=12, cap1=True)
    arm = [Vector((0, 2.5, 0)), Vector((.3, 2.75, 0)), Vector((.6, 2.7, 0))]
    b.tube(arm, .03, "SFA_Iron", seg=6)
    p = Vector((.6, 2.45, 0))
    b.cyl(p + Vector((0, .25, 0)), p + Vector((0, .2, 0)), .02, .02, "SFA_Iron", seg=6)
    b.lathe(p, (0, 1, 0), [(-.12, 0), (-.1, .08), (.12, .1), (.16, .06), (.22, 0)], "SFA_Brass", seg=8)
    b.sphere(p, .065, "SFA_Lantern", seg=10, rings=6)
    b.marker("Light", p, (0, -1, 0))
    return b

def crane():
    b = Builder("Grua")
    # brass-and-wood cargo crane with a counterweight drum and a hook
    b.lathe(Vector((0, 0, 0)), (0, 1, 0), [(0, .7), (.3, .6), (.35, .45), (4.0, .3), (4.2, .4), (4.4, .4)], "SFA_DarkWood", seg=16, cap1=True)
    for h in (.4, 2.0, 4.1): b.torus(Vector((0, h, 0)), (0, 1, 0), .45 - h * .03, .05, "SFA_Brass", seg=18, rseg=5)
    tip = Vector((0, 6.5, -5.5)); base = Vector((0, 4.3, .8))
    b.cyl(base, tip, .2, .1, "SFA_Spar", seg=10, uv_len=2)
    b.cyl(Vector((0, 4.3, 0)), Vector((0, 5.4, 1.6)), .15, .1, "SFA_Spar", seg=10)
    b.tube([Vector((0, 5.4, 1.6)), tip], .02, "SFA_Rope", seg=4, cap=False)
    b.lathe(Vector((0, 4.6, 1.8)), (1, 0, 0), [(-.5, .5), (.5, .5)], "SFA_Iron", seg=16, cap0=True, cap1=True)
    hook = tip + Vector((0, -3.0, 0))
    b.tube([tip, hook], .02, "SFA_Rope", seg=4, cap=False)
    b.torus(hook + Vector((0, -.15, 0)), (1, 0, 0), .15, .03, "SFA_Iron", seg=16, rseg=5, arc=math.pi * 1.5)
    b.box(hook + Vector((0, -1.0, 0)), (1.0, .8, 1.0), "SFA_DarkWood", uv_scale=.6)
    return b

def crate(size=1.0):
    b = Builder("Caixote")
    s = size
    b.box(Vector((0, s / 2, 0)), (s, s, s), "SFA_Deck", uv_scale=.8)
    for y in (.06, s - .06):
        for (cx, cz, sx, sz) in ((0, s / 2, s + .02, .08), (0, -s / 2, s + .02, .08), (s / 2, 0, .08, s + .02), (-s / 2, 0, .08, s + .02)):
            b.box(Vector((cx, y, cz)), (sx, .1, sz), "SFA_DarkWood", uv_scale=.8)
    for (cx, cz) in ((s / 2, s / 2), (-s / 2, s / 2), (s / 2, -s / 2), (-s / 2, -s / 2)):
        b.box(Vector((cx, s / 2, cz)), (.1, s + .02, .1), "SFA_Brass")
    return b

def barrel():
    b = Builder("Barril")
    prof = [(0, .3), (.1, .34), (.45, .38), (.8, .34), (.9, .3)]
    b.lathe(Vector((0, 0, 0)), (0, 1, 0), prof, "SFA_DarkWood", seg=18, cap0=True, cap1=True, uv_len=.5)
    for h in (.12, .3, .6, .78): b.torus(Vector((0, h, 0)), (0, 1, 0), .345 + .03 * math.sin(h / .9 * math.pi), .012, "SFA_Iron", seg=20, rseg=4)
    return b

def warehouse():
    b = Builder("Armazem")
    w, d, h = 8, 6, 4
    b.box(Vector((0, h / 2, 0)), (w, h, d), "SFA_HullWood", uv_scale=.4)
    for x in (-w / 2, w / 2):
        for z in (-d / 2, d / 2):
            b.box(Vector((x, h / 2, z)), (.3, h + .1, .3), "SFA_DarkWood", uv_scale=.4)
    # curved hull-like roof (a ship's hull turned over: the dock folk build with old hulls)
    def roof(u, v):
        a = math.pi * v
        return Vector(((u - .5) * (w + .8), h + math.sin(a) * 1.8, -math.cos(a) * (d / 2 + .5)))
    b.grid(roof, 12, 12, "SFA_HullWood", uvfn=lambda u, v: (u * 4, v * 3), face_dir=lambda u, v, p: Vector((0, math.sin(math.pi * v), -math.cos(math.pi * v))), double=True)
    for k in range(5):
        u = k / 4
        b.tube([roof(u, j / 16) + Vector((0, .05, 0)) for j in range(17)], .07, "SFA_Brass", seg=6)
    # big door and lit windows
    b.box(Vector((0, 1.4, -d / 2 - .06)), (2.4, 2.8, .1), "SFA_DarkWood", uv_scale=.5)
    for x in (-2.8, 2.8):
        b.box(Vector((x, 2.6, -d / 2 - .06)), (.8, .9, .04), "SFA_Glass")
        b.box(Vector((x, 2.6, -d / 2 - .08)), (.95, 1.05, .03), "SFA_Brass")
    return b

def tavern():
    b = Builder("Taberna")
    # round two-storey tavern with a brass dome and a hanging sign
    R = 4.0
    b.lathe(Vector((0, 0, 0)), (0, 1, 0), [(0, R), (3.2, R), (3.3, R + .3), (3.5, R + .3), (3.6, R - .2), (6.4, R - .2)], "SFA_HullWood", seg=32, uv_len=2)
    b.lathe(Vector((0, 6.4, 0)), (0, 1, 0), [(0, R + .2), (.2, R + .2), (1.5, R - .5), (2.6, 2.0), (3.2, .5), (3.5, 0)], "SFA_Brass", seg=32, uv_len=2)
    b.lathe(Vector((0, 9.9, 0)), (0, 1, 0), [(0, .3), (.8, .2), (1.0, 0)], "SFA_Brass", seg=12)
    b.sphere(Vector((0, 11.0, 0)), .25, "SFA_Lantern", seg=10, rings=6)
    for k in range(10):
        a = k * 2 * math.pi / 10
        for y, rr in ((1.8, R), (4.9, R - .2)):
            n = Vector((math.cos(a), 0, math.sin(a)))
            p = Vector((math.cos(a) * (rr + .03), y, math.sin(a) * (rr + .03)))
            rot = Matrix((n.cross(Vector((0, 1, 0))).normalized(), Vector((0, 1, 0)), n)).transposed()
            if not (k == 0 and y < 3):
                b.box(p, (.9, 1.1, .04), "SFA_Glass", rot=rot)
                b.box(p - n * .01, (1.05, 1.25, .03), "SFA_Brass", rot=rot)
    # door facing -Z
    b.box(Vector((0, 1.25, -R - .05)), (1.6, 2.5, .12), "SFA_DarkWood", uv_scale=.5)
    b.torus(Vector((0, 2.5, -R - .1)), (0, 0, 1), .8, .06, "SFA_Brass", seg=16, rseg=5, arc=math.pi)
    # sign
    b.tube([Vector((1.6, 3.0, -R)), Vector((1.6, 3.0, -R - 1.4))], .05, "SFA_Iron", seg=6)
    b.box(Vector((1.6, 2.4, -R - 1.0)), (.06, .8, 1.0), "SFA_DarkWood", uv_scale=.6)
    b.lathe(Vector((1.6, 2.4, -R - 1.0)), (1, 0, 0), [(-.04, .25), (.04, .25)], "SFA_Brass", seg=16, cap0=True, cap1=True)
    b.marker("Door", Vector((0, 0, -R - .3)), (0, 0, -1))
    return b

def _gable_roof(b, w, d, y0, rise, over=.45, mat="SFA_DarkWood"):
    """Pitched roof along X: two planked slopes, ridge beam and gable ends."""
    hw, hd = w / 2 + over, d / 2 + over
    for sgn in (-1, 1):
        def slope(u, v, sgn=sgn):
            return Vector(((u - .5) * 2 * hw, y0 + rise * (1 - v), sgn * hd * v))
        b.grid(slope, 6, 6, mat, uvfn=lambda u, v: (u * w * .5, v * d * .5), double=True,
               face_dir=lambda u, v, p, sgn=sgn: Vector((0, d / 2, sgn * rise)).normalized())
    b.tube([Vector((-hw, y0 + rise + .05, 0)), Vector((hw, y0 + rise + .05, 0))], .09, "SFA_Brass", seg=6)
    for x in (-w / 2, w / 2):
        def gable(u, v, x=x):
            z = (u - .5) * d; return Vector((x, y0 + rise * v * (1 - abs(2 * u - 1)), z))
        b.grid(gable, 4, 4, "SFA_HullWood", uvfn=lambda u, v: (u * 2, v), double=True, face_dir=lambda u, v, p, x=x: Vector((x, 0, 0)))

def _round_window(b, p, n, r=.35):
    b.disc(p + n * .02, tuple(n), r, "SFA_Glass", seg=16)
    b.torus(p + n * .04, tuple(n), r, .05, "SFA_Brass", seg=16, rseg=5)

def house_a():
    """Two-storey dock house: timber frame over a stone-coloured base, round porthole windows, pitched roof, brass chimney."""
    b = Builder("CasaA")
    w, d, h = 5.0, 4.2, 5.2
    b.box(Vector((0, .6, 0)), (w + .2, 1.2, d + .2), "SFA_Rock", uv_scale=.5)
    b.box(Vector((0, 1.2 + (h - 1.2) / 2, 0)), (w, h - 1.2, d), "SFA_HullWood", uv_scale=.45)
    b.box(Vector((0, 3.2, 0)), (w + .5, .3, d + .5), "SFA_DarkWood", uv_scale=.5)      # jetty between floors
    for x in (-w / 2, w / 2):
        for z in (-d / 2, d / 2):
            b.box(Vector((x, h / 2 + .6, z)), (.22, h - 1.2, .22), "SFA_DarkWood", uv_scale=.4)
    _gable_roof(b, w, d, h, 2.0)
    b.cyl(Vector((1.4, h + .6, .8)), Vector((1.4, h + 2.9, .8)), .28, .24, "SFA_Brass", seg=12)
    b.sphere(Vector((1.4, h + 3.05, .8)), .22, "SFA_Lantern", seg=10, rings=6)
    for x in (-1.4, 1.4):
        _round_window(b, Vector((x, 4.2, -d / 2)), Vector((0, 0, -1)))
        _round_window(b, Vector((x, 4.2, d / 2)), Vector((0, 0, 1)))
    _round_window(b, Vector((w / 2, 4.2, 0)), Vector((1, 0, 0)), .45)
    b.box(Vector((0, 1.15, -d / 2 - .06)), (1.2, 2.3, .1), "SFA_DarkWood", uv_scale=.5)
    b.torus(Vector((0, 2.3, -d / 2 - .1)), (0, 0, 1), .6, .05, "SFA_Brass", seg=16, rseg=5, arc=math.pi)
    b.box(Vector((-1.6, 1.9, -d / 2 - .05)), (.9, .8, .04), "SFA_Glass")
    b.marker("Door", Vector((0, 0, -d / 2 - .3)), (0, 0, -1))
    return b

def house_b():
    """Crooked tower house: tall, slightly leaning storeys stacked off-centre, onion dome with a lantern spire."""
    b = Builder("CasaB")
    y = 0; x = 0; z = 0
    sizes = [(3.6, 3.0), (3.9, 2.8), (3.4, 2.6), (2.9, 2.4)]
    for i, (sz, hh) in enumerate(sizes):
        rot = Matrix.Rotation(math.radians((-1) ** i * 3.5), 3, 'Z')
        c = Vector((x, y + hh / 2, z))
        b.box(c, (sz, hh, sz), "SFA_HullWood" if i % 2 == 0 else "SFA_Deck", rot=rot, uv_scale=.45)
        b.box(Vector((x, y + hh, z)), (sz + .35, .2, sz + .35), "SFA_DarkWood", rot=rot, uv_scale=.5)
        if i > 0:
            for k, n in enumerate((Vector((0, 0, -1)), Vector((1, 0, 0)), Vector((-1, 0, 0)))):
                _round_window(b, Vector((x, y + hh * .55, z)) + n * (sz / 2), n, .3)
        y += hh; x += (-1) ** i * .18; z += .1
    b.lathe(Vector((x, y, z)), (0, 1, 0), [(0, 1.7), (.6, 1.9), (1.4, 1.5), (2.2, .6), (2.7, .12), (3.0, 0)], "SFA_Brass", seg=24)
    b.cyl(Vector((x, y + 3.0, z)), Vector((x, y + 4.0, z)), .06, .03, "SFA_Iron", seg=6)
    b.sphere(Vector((x, y + 3.2, z)), .2, "SFA_Lantern", seg=10, rings=6)
    b.box(Vector((0, 1.1, -1.86)), (1.1, 2.2, .1), "SFA_DarkWood", uv_scale=.5)
    b.box(Vector((0, 1.1, -1.9)), (1.3, 2.4, .05), "SFA_Brass")
    b.marker("Door", Vector((0, 0, -2.1)), (0, 0, -1))
    return b

def house_c():
    """Long shop with a balcony on posts, an awning of old sail cloth and a hanging lantern sign."""
    b = Builder("CasaC")
    w, d, h = 7.0, 4.0, 3.6
    b.box(Vector((0, h / 2, 0)), (w, h, d), "SFA_HullWood", uv_scale=.45)
    b.box(Vector((0, h + 1.1, .3)), (w - .6, 2.2, d - .6), "SFA_Deck", uv_scale=.45)
    _gable_roof(b, w - .6, d - .6, h + 2.2, 1.5)
    b.box(Vector((0, h + .1, -d / 2 - .7)), (w, .18, 1.4), "SFA_Deck", uv_scale=.5)       # balcony floor
    for k in range(5):
        xx = -w / 2 + .2 + k * (w - .4) / 4
        b.cyl(Vector((xx, 0, -d / 2 - 1.3)), Vector((xx, h + .1, -d / 2 - 1.3)), .1, .1, "SFA_DarkWood", seg=8)
        b.cyl(Vector((xx, h + .2, -d / 2 - 1.35)), Vector((xx, h + 1.0, -d / 2 - 1.35)), .04, .04, "SFA_Brass", seg=6)
    b.tube([Vector((-w / 2 + .2, h + 1.0, -d / 2 - 1.35)), Vector((w / 2 - .2, h + 1.0, -d / 2 - 1.35))], .05, "SFA_Brass", seg=6)
    def awning(u, v):
        return Vector(((u - .5) * (w - .4), 2.9 - v * .9 - .25 * math.sin(math.pi * v), -d / 2 - v * 1.2))
    b.grid(awning, 10, 4, "SFA_SolarSail", uvfn=lambda u, v: (u, v * .3), double=True, face_dir=lambda u, v, p: Vector((0, 1, -.6)))
    for x in (-2.3, 0, 2.3):
        b.box(Vector((x, 1.5, -d / 2 - .05)), (1.4 if x else 1.1, 1.3 if x else 2.4, .06), "SFA_Glass" if x else "SFA_DarkWood")
        b.box(Vector((x, 1.5, -d / 2 - .07)), (1.55 if x else 1.25, 1.45 if x else 2.55, .03), "SFA_Brass")
    for x in (-2.0, 2.0):
        _round_window(b, Vector((x, h + 1.2, -d / 2 + .25)), Vector((0, 0, -1)), .4)
    b.marker("Door", Vector((0, 0, -d / 2 - .3)), (0, 0, -1))
    return b

def asteroid_base(r=14.0, seed=5):
    """Floating island the port is built on: flat top, a tapering craggy underside with glowing ether veins."""
    b = Builder("RochaPorto")
    rnd = random.Random(seed)
    waves = [(rnd.randint(2, 7), rnd.uniform(0, 6.3), rnd.uniform(.03, .1), rnd.uniform(1, 4)) for _ in range(10)]
    def crag(th, f):
        k = 1.0
        for (n, ph, amp, fv) in waves: k += amp * math.sin(n * th + ph + fv * f * 3)
        return k
    def fn(u, v):
        th = 2 * math.pi * u; f = v
        rad = r * (1 - f) ** .75 * crag(th, f) * (1 + .08 * math.sin(th * 11 + f * 9) * f)
        y = -f * r * 1.5 * (1 + .15 * math.sin(th * 2 + 1))
        return Vector((math.cos(th) * rad, y, math.sin(th) * rad))
    b.grid(fn, 64, 24, "SFA_Rock", closed_u=True, uvfn=lambda u, v: (u * 10, v * 5), face_dir=lambda u, v, p: Vector((p.x, -.3 * r, p.z)))
    b.disc(Vector((0, -.02, 0)), (0, 1, 0), r * .98, "SFA_Rock", seg=64)
    for k in range(9):
        th = k * 2 * math.pi / 9 + rnd.uniform(0, .4)
        pts = [fn(th / (2 * math.pi), f / 12) * 1.004 for f in range(1, 12)]
        b.tube(pts, .12, "SFA_Lantern", seg=5, radii=[.22 * (1 - i / 12) + .04 for i in range(11)])
    return b


def preview(objs, out, dist, target, lens=50):
    sc = bpy.context.scene
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = lens
    pos = Vector((dist * .8, -dist, dist * .45)) + target
    cam.location = pos; cam.rotation_euler = (target - pos).to_track_quat('-Z', 'Y').to_euler()
    for n, e, col, rot in (("k", 3.5, (1, .82, .6), (50, 0, 140)), ("r", 2.0, (.55, .45, 1), (-50, 0, -30))):
        li = bpy.data.objects.new(n, bpy.data.lights.new(n, 'SUN')); sc.collection.objects.link(li)
        li.data.energy = e; li.data.color = col; li.rotation_euler = tuple(math.radians(a) for a in rot)
    w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.12, .07, .18, 1)
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.render.resolution_x, sc.render.resolution_y = 640, 420
    sc.render.filepath = out; bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


if __name__ == "__main__":
    items = {
        "Weapons": [(blaster_pistol, .7, (0, 0, .0)), (blaster_rifle, 1.4, (0, .2, 0)), (cutlass, 1.3, (0, 0, .4)), (grenade, .3, (0, 0, .05))],
        "Port": [(dock_segment, 12, (0, -1, 0)), (lantern_post, 4, (0, 0, 1.5)), (crane, 13, (0, -1.5, 4)), (crate, 2.5, (0, 0, .5)), (barrel, 2, (0, 0, .4)),
                 (warehouse, 16, (0, 0, 3)), (tavern, 20, (0, 0, 5)), (house_a, 16, (0, 0, 3.5)), (house_b, 20, (0, 0, 6)), (house_c, 17, (0, 0, 3)), (asteroid_base, 45, (0, 0, -12))],
    }
    for folder, fns in items.items():
        os.makedirs(os.path.join(OUT, folder), exist_ok=True)
        for fn, dist, tgt in fns:
            bpy.ops.wm.read_factory_settings(use_empty=True)
            mats = make_materials()
            b = fn()
            ob = b.to_object(mats)
            tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
            print(f"[starfall] {b.name}: {tris} tris")
            export_fbx(os.path.join(OUT, folder, b.name + ".fbx"), [ob])
            if PREVIEW:
                # blender coords: x, -z, y
                preview([ob], os.path.join(OUT, f"preview_{b.name}.png"), dist, Vector((tgt[0], -tgt[2], tgt[1])) if False else Vector((tgt[0], tgt[1], tgt[2])))

# Builds the STARFALL art textures (HDRP-ready) from CC0 ambientCG scans plus procedural layers.
#   python make_textures.py <ambientcg_dir> <out_dir>
# Output per material: <Name>_A.png (albedo, sRGB), <Name>_N.png (normal, OpenGL), <Name>_M.png (HDRP mask: R metal, G AO, B detail, A smoothness)
import sys, os, numpy as np
from PIL import Image, ImageFilter
src, out = sys.argv[1], sys.argv[2]; os.makedirs(out, exist_ok=True)
R = 1024
rng = np.random.default_rng(7)

def load(name, kind, size=R, gray=False):
    p = os.path.join(src, f"{name}_2K_{kind}.jpg")
    if not os.path.exists(p): return None
    im = Image.open(p).convert("L" if gray else "RGB").resize((size, size), Image.LANCZOS)
    return np.asarray(im).astype(np.float32) / 255

def save(a, path, mode="RGB"):
    a = np.clip(a * 255 + .5, 0, 255).astype(np.uint8)
    Image.fromarray(a, mode).save(os.path.join(out, path), optimize=True)

def mask(metal, ao, smooth):
    h, w = smooth.shape
    m = np.zeros((h, w, 4), np.float32)
    m[..., 0] = metal; m[..., 1] = ao; m[..., 2] = 1; m[..., 3] = smooth
    return m

def lum(c): return c[..., 0] * .3 + c[..., 1] * .59 + c[..., 2] * .11

def grade(c, tint, contrast=1.0, sat=1.0, lift=0.0):
    l = lum(c)[..., None]
    c = l + (c - l) * sat
    c = (c - .5) * contrast + .5 + lift
    return np.clip(c * np.array(tint, np.float32), 0, 1)

def tileable_noise(size, scale, octaves=4, seed=0):
    r = np.random.default_rng(seed); acc = np.zeros((size, size), np.float32); amp = 1; tot = 0
    for o in range(octaves):
        n = scale * (2 ** o)
        g = r.random((n, n)).astype(np.float32)
        im = Image.fromarray((g * 255).astype(np.uint8)).resize((size, size), Image.BICUBIC)
        # wrap: blend with rolled copy so seams soften
        a = np.asarray(im).astype(np.float32) / 255
        acc += a * amp; tot += amp; amp *= .5
    acc /= tot
    return acc

def normal_from_height(h, strength=2.0):
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * strength
    n = np.stack([-gx, gy, np.ones_like(h)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * .5 + .5

def wood_set(name, scan, tint, contrast, sat, smooth_base, lift=0.0, strip_green=False):
    c = load(scan, "Color"); n = load(scan, "Normal"); r = load(scan, "Roughness", gray=True)
    ao = load(scan, "AmbientOcclusion", gray=True)
    if strip_green:  # remove moss: pull green-dominant pixels to brown
        g = np.clip((c[..., 1] - np.maximum(c[..., 0], c[..., 2])) * 6, 0, 1)[..., None]
        brown = lum(c)[..., None] * np.array([1.25, .9, .6], np.float32)
        c = c * (1 - g) + brown * g
    c = grade(c, tint, contrast, sat, lift)
    if ao is None: ao = np.ones_like(r)
    save(c, name + "_A.png"); save(n, name + "_N.png")
    sm = np.clip(smooth_base + (1 - r) * .35, 0, 1)
    save(mask(0, ao, sm), name + "_M.png", "RGBA")

# hull planks: honey/amber varnished wood (the warm golden look), deck: pale sun-bleached, dark: oiled walnut
wood_set("SFA_HullWood", "Planks012", (1.38, 1.02, .72), 1.1, 1.0, .30, .03)
wood_set("SFA_Deck", "WoodFloor043", (1.12, 1.0, .86), 1.0, .9, .18)
wood_set("SFA_DarkWood", "Planks014", (.95, .78, .66), 1.05, .9, .35, strip_green=True)
wood_set("SFA_Rock", "Rock029", (1.05, .92, .9), 1.1, .8, .1)
wood_set("SFA_Spar", "Wood043", (1.5, 1.05, .7), 1.1, 1.2, .32, .05)

# brass: gilded, softly worn. Base from scan micro-detail for breakup.
h = tileable_noise(R, 6, 6, 1); h2 = tileable_noise(R, 40, 3, 2)
base = np.array([.95, .70, .33], np.float32)
c = base[None, None] * (.82 + .25 * h[..., None]) * (.95 + .08 * h2[..., None])
tarn = np.clip((h - .62) * 4, 0, 1)[..., None]   # dark tarnish in crevices
c = c * (1 - tarn * .45) + np.array([.35, .25, .12], np.float32) * tarn * .45
save(c, "SFA_Brass_A.png"); save(normal_from_height(h2 * .3 + h * .2, 3), "SFA_Brass_N.png")
save(mask(1, np.ones_like(h), np.clip(.72 + h2 * .15 - tarn[..., 0] * .3, 0, 1)), "SFA_Brass_M.png", "RGBA")

# iron: blackened, from the scan's normal for pitting but neutral colour
n = load("Metal018", "Normal"); r = load("Metal018", "Roughness", gray=True); col = load("Metal018", "Color")
c = np.repeat((lum(col)[..., None] * .35 + .08), 3, -1) * np.array([.95, .97, 1.05], np.float32)
save(c, "SFA_Iron_A.png"); save(n, "SFA_Iron_N.png"); save(mask(.9, np.ones_like(r), np.clip(.55 - r * .3, .1, 1)), "SFA_Iron_M.png", "RGBA")

# sail canvas: woven cotton with panel seams (vertical cloths ~ every 1/8) and faint weathering, white so code can tint per faction
x = np.arange(R)[None, :].repeat(R, 0); y = np.arange(R)[:, None].repeat(R, 1)
weave = (np.sin(x * np.pi / 2.0) * np.sin(y * np.pi / 2.0)) * .5 + .5
seam = np.exp(-((x % (R // 8)) - 2) ** 2 / 6.0) + np.exp(-((y % (R // 4)) - 2) ** 2 / 10.0) * .6
stain = tileable_noise(R, 5, 5, 3)
c = np.ones((R, R, 3), np.float32) * np.array([.97, .91, .80], np.float32)
c *= (1 - .06 * weave[..., None]) * (1 - .12 * np.clip(seam, 0, 1)[..., None]) * (.9 + .12 * stain[..., None])
save(c, "SFA_Sail_A.png")
hgt = weave * .15 + np.clip(seam, 0, 1) * .6
save(normal_from_height(hgt, 1.2), "SFA_Sail_N.png"); save(mask(0, 1 - np.clip(seam, 0, 1) * .3, np.full((R, R), .12)), "SFA_Sail_M.png", "RGBA")

# rope: twisted fibres along U
t = (x * 4 / R * 2 * np.pi + y * 2 * np.pi / R * 24)
hgt = (np.sin(t) * .5 + .5) * .8 + tileable_noise(R, 64, 2, 4) * .2
c = np.ones((R, R, 3), np.float32) * np.array([.42, .31, .19], np.float32) * (.7 + .4 * hgt[..., None])
save(c, "SFA_Rope_A.png"); save(normal_from_height(hgt, 2.5), "SFA_Rope_N.png"); save(mask(0, .6 + .4 * hgt, np.full((R, R), .1)), "SFA_Rope_M.png", "RGBA")

# painted trim: enamel paint over wood (white so code tints by faction), slight chipping showing wood
wc = load("Planks012", "Color"); wn = load("Planks012", "Normal")
chip = np.clip((tileable_noise(R, 24, 4, 5) - .7) * 8, 0, 1)[..., None]
c = np.ones((R, R, 3), np.float32) * .92 * (1 - chip) + grade(wc, (1.4, 1.0, .65), 1, 1) * chip
save(c, "SFA_Paint_A.png"); save(wn * .3 + np.array([.5, .5, 1]) * .7, "SFA_Paint_N.png")
save(mask(0, np.ones((R, R)), .55 - chip[..., 0] * .3), "SFA_Paint_M.png", "RGBA")

# leather and cloth for characters/props
h = tileable_noise(R, 30, 4, 6)
c = np.ones((R, R, 3), np.float32) * np.array([.36, .2, .11], np.float32) * (.8 + .35 * h[..., None])
save(c, "SFA_Leather_A.png"); save(normal_from_height(h, 2), "SFA_Leather_N.png"); save(mask(0, np.ones((R, R)), .35 + h * .2), "SFA_Leather_M.png", "RGBA")
print("textures ->", out)

# solar sail: canvas woven with thin-film solar cells (deep amber-violet, slightly glossy) in a staggered grid,
# separated by golden filament veins that gather towards the foot of the sail (energy runs down to the yard and mast).
S = R
u = np.arange(S)[None, :].repeat(S, 0) / S; v = np.arange(S)[:, None].repeat(S, 1) / S   # v = 0 top of the image
cols, rows = 9, 12
cu = u * cols; cv = v * rows
fu, fv = cu % 1, cv % 1
iu, iv = np.floor(cu).astype(int), np.floor(cv).astype(int)
inset = .035
cell = ((fu > inset) & (fu < 1 - inset) & (fv > inset * 1.4) & (fv < 1 - inset * 1.4)).astype(np.float32)
cell = np.asarray(Image.fromarray((cell * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.0))).astype(np.float32) / 255
edge = np.clip(1 - np.minimum.reduce([fu, 1 - fu, fv, 1 - fv]) / inset, 0, 1)
# per-cell thin-film colour: amber -> rose -> violet, like oil on water; each cell slightly different
rc = np.random.default_rng(21).random((rows + 1, cols + 1)).astype(np.float32)
ph = rc[iv, iu] * 2.4 + v * 1.2 + (fu - .5) * .35 + (fv - .5) * .25
film = np.stack([.74 + .07 * np.cos(ph * 2.1), .55 + .05 * np.cos(ph * 2.1 + 1.9), .42 + .08 * np.cos(ph * 2.1 + 3.6)], -1)
# fine conductive fingers inside each cell + a busbar across the middle of each cell
fingers = ((np.abs(((fu * 12) % 1) - .5) < .035) | (np.abs(fv - .5) < .012)).astype(np.float32) * cell
# cloth panel seams every 3 rows (sail made of strips) slightly heavier
seam = (np.abs(((v * rows / 3) % 1) - 0) < .012).astype(np.float32)
# main veins: curving lines from top to the bottom centre (energy flows to the yard and mast)
vein = np.zeros((S, S), np.float32)
for k in range(5):
    x0 = (k + .5) / 5
    xc = x0 + (.5 - x0) * (v ** 1.6)
    vein = np.maximum(vein, np.exp(-((u - xc) * S / 1.8) ** 2))
canvas = np.ones((S, S, 3), np.float32) * np.array([.95, .88, .74], np.float32)
canvas *= (1 - .05 * weave[..., None]) * (.92 + .1 * stain[..., None])
cellcol = film * (.9 + .2 * tileable_noise(S, 12, 3, 9)[..., None])
c = canvas * (1 - cell[..., None] * .38) + cellcol * cell[..., None] * .38
gold = np.array([1.0, .74, .32], np.float32)
c = c * (1 - edge[..., None] * (1 - cell[..., None]) * .25) + gold * edge[..., None] * (1 - cell[..., None]) * .25
c = c * (1 - seam[..., None] * .35) + np.array([.55, .38, .22], np.float32) * seam[..., None] * .35
c = c * (1 - vein[..., None] * .6) + gold * vein[..., None] * .6
c = c * (1 - fingers[..., None] * .25) + gold * fingers[..., None] * .25
save(c, "SFA_SolarSail_A.png")
hgt = cell * .2 + vein * .5 + weave * .05 - seam * .2
save(normal_from_height(hgt, 1.5), "SFA_SolarSail_N.png")
save(mask(vein * .9 + fingers * .5, np.ones((S, S)) - seam * .3, .15 + cell * .6 + vein * .3), "SFA_SolarSail_M.png", "RGBA")
# emission: veins brightest, fingers faint, a soft pulse gradient towards the foot (the code animates intensity)
e = np.clip(vein * 1.0 + fingers * .3 + cell * (.05 + .12 * v) * (.7 + .6 * rc[iv, iu]), 0, 1)
save(np.stack([e, e * .72, e * .38], -1), "SFA_SolarSail_E.png")
print("solar sail done")

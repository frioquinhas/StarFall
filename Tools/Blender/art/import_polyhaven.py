# Turns the CC0 Poly Haven / ambientCG downloads (ExternalAssets/polyhaven) into STARFALL's HDRP texture sets
# (SFA_<Name>_A sRGB albedo, _N OpenGL normal, _M HDRP mask: R metal, G AO, B detail=1, A smoothness) and copies
# the prop models into Resources/StarfallArt/Props/<id>/. Run from the project root:  python import_polyhaven.py
import os, glob, shutil
import numpy as np
from PIL import Image

ROOT = os.path.abspath(".")
SRC = os.path.join(ROOT, "ExternalAssets", "polyhaven")
TEX = os.path.join(ROOT, "Assets", "Starfall", "Art", "Resources", "StarfallArt", "Textures")
PROPS = os.path.join(ROOT, "Assets", "Starfall", "Art", "Resources", "StarfallArt", "Props")
BACKUP = os.path.join(ROOT, "ExternalAssets", "backup_textures")
SIZE = 2048

def find(folder, *keys):
    for f in glob.glob(os.path.join(folder, "**", "*.*"), recursive=True):
        n = os.path.basename(f).lower()
        if any(k in n for k in keys) and n.split(".")[-1] in ("jpg", "jpeg", "png", "exr", "tif"): return f
    return None

def load(p, mode="RGB"):
    im = Image.open(p)
    if im.mode in ("I;16", "I", "F"): im = im.point(lambda v: v / 256).convert("L")
    return np.asarray(im.convert(mode).resize((SIZE, SIZE), Image.LANCZOS)).astype(np.float32) / 255

def save(a, name, mode="RGB"):
    a = np.clip(a * 255 + .5, 0, 255).astype(np.uint8)
    out = os.path.join(TEX, name)
    if os.path.exists(out):
        os.makedirs(BACKUP, exist_ok=True)
        if not os.path.exists(os.path.join(BACKUP, name)): shutil.copy2(out, os.path.join(BACKUP, name))
    Image.fromarray(a, mode).save(out)

def convert(src_dir, name, metal_default=0.0, tint=(1, 1, 1), smooth_bias=0.0):
    d = os.path.join(SRC, src_dir)
    if not os.path.isdir(d): print("missing", d); return
    col = find(d, "diff", "_color", "albedo", "basecolor")
    nor = find(d, "nor_gl", "normalgl", "_normal_gl", "nor")
    arm = find(d, "_arm")
    rough = find(d, "rough")
    ao = find(d, "_ao", "ambientocclusion")
    met = find(d, "_metal")
    if not col: print("no albedo in", d); return
    a = load(col) * np.array(tint, np.float32)
    save(a, name + "_A.png")
    if nor: save(load(nor), name + "_N.png")
    if arm:
        m = load(arm); aoc, r, me = m[..., 0], m[..., 1], m[..., 2]
    else:
        r = load(rough, "L") if rough else np.full((SIZE, SIZE), .6, np.float32)
        aoc = load(ao, "L") if ao else np.ones((SIZE, SIZE), np.float32)
        me = load(met, "L") if met else np.full((SIZE, SIZE), metal_default, np.float32)
    if metal_default > 0 and not met and not arm: me = np.full((SIZE, SIZE), metal_default, np.float32)
    mask = np.stack([me, aoc, np.ones_like(r), np.clip(1 - r + smooth_bias, 0, 1)], -1)
    save(mask, name + "_M.png", "RGBA")
    print("ok", name, "<-", src_dir)

os.makedirs(TEX, exist_ok=True)
convert("textures/weathered_brown_planks", "SFA_Deck")
convert("textures/wood_cabinet_worn_long", "SFA_HullWood", smooth_bias=.1)
convert("textures/brown_planks_03", "SFA_DarkWood", tint=(.62, .55, .5))
convert("textures/wood_table_worn", "SFA_Spar", smooth_bias=.05)
convert("textures/rusty_metal_02", "SFA_Iron", metal_default=.85)
convert("textures_ambientcg/Metal047B", "SFA_Brass", metal_default=1.0, tint=(1.0, .82, .55), smooth_bias=.1)
convert("textures_ambientcg/Rope001", "SFA_Rope")
convert("textures/rock_face_03", "SFA_Rock")

# solar sail: keep the solar-cell pattern and veins, weave real linen into it
lin = os.path.join(SRC, "textures", "rough_linen")
if os.path.isdir(lin):
    la = load(find(lin, "diff")); ln = find(lin, "nor_gl", "nor")
    sa = os.path.join(TEX, "SFA_SolarSail_A.png")
    if os.path.exists(sa):
        s = np.asarray(Image.open(sa).convert("RGB").resize((SIZE, SIZE))).astype(np.float32) / 255
        l = la.mean(-1, keepdims=True); l = l / max(1e-3, float(l.mean()))
        save(np.clip(s * (.75 + .25 * l), 0, 1), "SFA_SolarSail_A.png")
    if ln: save(load(ln), "SFA_SolarSail_N.png")
    print("ok sail linen")

# props: Resources/StarfallArt/Props/<id>/<id>.fbx plus its textures
for d in sorted(glob.glob(os.path.join(SRC, "models", "*"))):
    pid = os.path.basename(d)
    fbx = glob.glob(os.path.join(d, "**", "*.fbx"), recursive=True)
    if not fbx: print("no fbx for", pid); continue
    dst = os.path.join(PROPS, pid); os.makedirs(dst, exist_ok=True)
    shutil.copy2(fbx[0], os.path.join(dst, pid + ".fbx"))
    for t in glob.glob(os.path.join(d, "**", "*.*"), recursive=True):
        if t.lower().endswith((".jpg", ".png")): shutil.copy2(t, os.path.join(dst, os.path.basename(t)))
    print("prop", pid)

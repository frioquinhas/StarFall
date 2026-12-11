"""Build /Game/StarFall/Maps/L_Port: the game's opening scene (concept h2) - a night harbour
on a wooden pier, the player's galleon moored on the right, the corsair citadel floating over the bay,
a big moon and aurora over a calm sea. Layout ported from the Unity ConceptStages 'porto' stage.
Unity (x right, y up, z forward, m) -> UE (X = x, Y = -z, Z = y, cm); yaw carries over unchanged."""
import math
import unreal

AT = unreal.AssetToolsHelpers.get_asset_tools()
EAL = unreal.EditorAssetLibrary
MEL = unreal.MaterialEditingLibrary
ACT = unreal.get_editor_subsystem(unreal.EditorActorSubsystem)
LVL = unreal.get_editor_subsystem(unreal.LevelEditorSubsystem)

MAT_DIR = "/Game/StarFall/Materials"
import os
SUFFIX = os.environ.get("SF_SUFFIX", "")   # build into fresh asset names while the editor holds the originals
MAP = "/Game/StarFall/Maps/L_Port" + SUFFIX
PROPS = "/Game/StarFall/Meshes/UnityArt/Props/"
SEA_Z = -160.0


def log(m):
    unreal.log(f"[build_port_map] {m}")


def fresh_material(name):
    path = f"{MAT_DIR}/{name}"
    if EAL.does_asset_exist(path):
        m = EAL.load_asset(path)
        MEL.delete_all_material_expressions(m)
        return m
    return AT.create_asset(name, MAT_DIR, unreal.Material, unreal.MaterialFactoryNew())


def expr(mat, cls, x, y):
    return MEL.create_material_expression(mat, cls, x, y)


def scalar(mat, name, val, x, y):
    e = expr(mat, unreal.MaterialExpressionScalarParameter, x, y)
    e.set_editor_property("parameter_name", name)
    e.set_editor_property("default_value", val)
    return e


def vec(mat, name, val, x, y):
    e = expr(mat, unreal.MaterialExpressionVectorParameter, x, y)
    e.set_editor_property("parameter_name", name)
    e.set_editor_property("default_value", val)
    return e


def custom(mat, code, inputs, out_type, x, y):
    e = expr(mat, unreal.MaterialExpressionCustom, x, y)
    e.set_editor_property("code", code)
    e.set_editor_property("output_type", out_type)
    ins = []
    for n in inputs:
        ci = unreal.CustomInput()
        ci.set_editor_property("input_name", n)
        ins.append(ci)
    e.set_editor_property("inputs", ins)
    return e


# ---------------------------------------------------------------- the night sky
MOON_AZ, MOON_EL = 26.0, 15.0          # degrees right of the pier axis, over the horizon
_a, _e = math.radians(MOON_AZ), math.radians(MOON_EL)
MOON_DIR = (math.sin(_a) * math.cos(_e), -math.cos(_a) * math.cos(_e), math.sin(_e))   # forward is -Y, right is +X

NIGHT = r'''float3 d = -normalize(V);
float3 M = normalize(Moon);
float hz = d.z;
// base: deep blue night, a teal glow along the horizon
float3 col = lerp(float3(0.020, 0.040, 0.075), float3(0.004, 0.008, 0.022), saturate(hz * 2.2));
col += float3(0.02, 0.05, 0.07) * exp(-abs(hz) * 18.0);
// value noise helper (inline fbm)
float f = 0, a = 0.5; float3 p = d * 2.0;
for (int i = 0; i < 6; i++) {
  float3 c = floor(p); float3 t = frac(p); t = t * t * (3 - 2 * t);
  float v[8];
  [unroll] for (int k = 0; k < 8; k++) { float3 o = float3(k & 1, (k >> 1) & 1, (k >> 2) & 1); v[k] = frac(sin(dot(c + o, float3(127.1, 311.7, 74.7))) * 43758.5453); }
  f += a * lerp(lerp(lerp(v[0], v[1], t.x), lerp(v[2], v[3], t.x), t.y), lerp(lerp(v[4], v[5], t.x), lerp(v[6], v[7], t.x), t.y), t.z);
  p = p * 2.05 + float3(1.7, 9.2, 3.1); a *= 0.5;
}
// galactic band of purple/blue nebula across the sky
float bx = dot(d, normalize(float3(0.8, 0.2, 0.55))) * 1.5;
float band = exp(-bx * bx);
float neb = pow(saturate(f * 2.2 - 0.75), 2.0) * band;
col += lerp(float3(0.18, 0.06, 0.32), float3(0.05, 0.16, 0.35), saturate(f * 2.0 - 0.8)) * neb * 1.1 * saturate(hz * 4.0);
// aurora curtains: green below, magenta on top, rippling along the azimuth
float az = atan2(d.y, d.x);
float rip = sin(az * 23.0 + f * 14.0 + sin(az * 5.0) * 3.0) * 0.5 + 0.5;
float cur = pow(rip, 4.0) * saturate(f * 1.8 - 0.45) * (0.6 + 0.4 * sin(az * 3.0 + 1.0));
float el = hz;
float aur = exp(-pow((el - 0.40) / 0.13, 2.0)) * smoothstep(0.18, 0.32, el) * cur * saturate(dot(d, normalize(float3(-0.7, -0.6, 0.0))) + 0.4);
float3 acol = lerp(float3(0.10, 0.85, 0.45), float3(0.55, 0.15, 0.75), saturate((el - 0.35) * 5.0));
col += acol * aur * 1.1;
// stars: three densities, tinted
float st = 0; float3 sc = 0;
for (int l = 0; l < 3; l++) {
  float s = 180.0 * (l + 1);
  float3 q = d * s; float3 c = floor(q); float3 fr = frac(q) - 0.5;
  float h = frac(sin(dot(c, float3(12.9898, 78.233, 37.719))) * 43758.5453);
  float3 o = float3(frac(h * 7.13), frac(h * 3.71), frac(h * 9.17)) - 0.5;
  float r = length(fr - o * 0.6);
  float sv = step(0.93, h) * smoothstep(0.08, 0.0, r) * pow(saturate(h - 0.93) * 14.3, 2.0);
  sc += sv * lerp(float3(0.7, 0.8, 1.0), float3(1.0, 0.85, 0.6), frac(h * 31.7));
}
col += sc * 1.6 * saturate(hz * 6.0 + 0.1) * (1.0 + neb * 2.0);
// the moon: a big lit disc with maria and craters, and a soft halo
float md = dot(d, M);
float R = 0.105;
float ang = acos(clamp(md, -1.0, 1.0));
float3 up = float3(0, 0, 1); float3 mx = normalize(cross(up, M)); float3 my = cross(M, mx);
float2 uv = float2(dot(d, mx), dot(d, my)) / R;
float rr = length(uv);
if (rr < 1.0) {
  float3 sp = float3(uv, sqrt(1.0 - rr * rr));
  float mf = 0, ma = 0.5; float3 mp = sp * 3.0 + 4.0;
  for (int m = 0; m < 5; m++) {
    float3 c = floor(mp); float3 t = frac(mp); t = t * t * (3 - 2 * t);
    float v[8];
    [unroll] for (int k = 0; k < 8; k++) { float3 o = float3(k & 1, (k >> 1) & 1, (k >> 2) & 1); v[k] = frac(sin(dot(c + o, float3(41.3, 289.1, 97.7))) * 43758.5453); }
    mf += ma * lerp(lerp(lerp(v[0], v[1], t.x), lerp(v[2], v[3], t.x), t.y), lerp(lerp(v[4], v[5], t.x), lerp(v[6], v[7], t.x), t.y), t.z);
    mp *= 2.1; ma *= 0.5;
  }
  float maria = smoothstep(0.45, 0.62, mf);
  float limb = pow(sp.z, 0.35);
  float3 mcol = lerp(float3(1.0, 0.98, 0.92), float3(0.55, 0.58, 0.62), maria) * limb;
  col = lerp(col, mcol * MoonI, smoothstep(1.0, 0.985, rr));
}
col += float3(0.55, 0.65, 0.9) * (exp(-ang * 14.0) * 0.12 + exp(-ang * 50.0) * 0.35) * MoonI * 0.25;
// under the horizon the sky only shows through reflections: keep it dark and hazy
if (hz < 0) col = lerp(col, float3(0.01, 0.02, 0.035), saturate(-hz * 30.0));
return col;'''


def make_night_sky():
    m = fresh_material("M_NightSky" + SUFFIX)
    m.set_editor_property("shading_model", unreal.MaterialShadingModel.MSM_UNLIT)
    m.set_editor_property("two_sided", True)
    m.set_editor_property("is_sky", True)
    cam = expr(m, unreal.MaterialExpressionCameraVectorWS, -700, 0)
    n = custom(m, NIGHT, ["V", "Moon", "MoonI"], unreal.CustomMaterialOutputType.CMOT_FLOAT3, -300, 0)
    MEL.connect_material_expressions(cam, "", n, "V")
    MEL.connect_material_expressions(vec(m, "MoonDir", unreal.LinearColor(*MOON_DIR, 0), -700, 200), "RGB", n, "Moon")
    MEL.connect_material_expressions(scalar(m, "MoonIntensity", 1.3, -700, 350), "", n, "MoonI")
    k = scalar(m, "SkyIntensity", 1.0, -300, 300)
    mul = expr(m, unreal.MaterialExpressionMultiply, -50, 0)
    MEL.connect_material_expressions(n, "", mul, "A")
    MEL.connect_material_expressions(k, "", mul, "B")
    MEL.connect_material_property(mul, "", unreal.MaterialProperty.MP_EMISSIVE_COLOR)
    MEL.recompile_material(m)
    EAL.save_loaded_asset(m)
    return m


# ---------------------------------------------------------------- the sea
OCEAN_N = r'''float2 p = WP.xy * 0.01;   // metres
float2 g = 0;
// directional swell + chop: sum of sines, analytic slope
float2 D[6] = { float2(1, 0.3), float2(0.7, -0.7), float2(-0.2, 1), float2(0.9, 0.6), float2(-0.8, 0.4), float2(0.3, -1) };
float L[6] = { 9.0, 5.3, 3.1, 1.7, 0.9, 0.53 };
float A[6] = { 0.10, 0.06, 0.045, 0.03, 0.02, 0.012 };
[unroll] for (int i = 0; i < 6; i++) {
  float2 dd = normalize(D[i]);
  float k = 6.2831853 / L[i];
  float w = sqrt(9.81 * k);
  float ph = dot(dd, p) * k - w * T;
  g += dd * (A[i] * k * cos(ph));
}
return normalize(float3(-g * Chop, 1.0));'''


def make_ocean():
    m = fresh_material("M_Ocean" + SUFFIX)
    wp = expr(m, unreal.MaterialExpressionWorldPosition, -800, 0)
    t = expr(m, unreal.MaterialExpressionTime, -800, 150)
    n = custom(m, OCEAN_N, ["WP", "T", "Chop"], unreal.CustomMaterialOutputType.CMOT_FLOAT3, -400, 100)
    MEL.connect_material_expressions(wp, "", n, "WP")
    MEL.connect_material_expressions(t, "", n, "T")
    MEL.connect_material_expressions(scalar(m, "Chop", 1.0, -800, 250), "", n, "Chop")
    MEL.connect_material_property(n, "", unreal.MaterialProperty.MP_NORMAL)
    MEL.connect_material_property(vec(m, "DeepColour", unreal.LinearColor(0.004, 0.014, 0.024, 1), -400, -150), "RGB", unreal.MaterialProperty.MP_BASE_COLOR)
    MEL.connect_material_property(scalar(m, "Roughness", 0.05, -400, 300), "", unreal.MaterialProperty.MP_ROUGHNESS)
    MEL.connect_material_property(scalar(m, "Specular", 0.6, -400, 380), "", unreal.MaterialProperty.MP_SPECULAR)
    MEL.recompile_material(m)
    EAL.save_loaded_asset(m)
    return m


def make_glow():
    m = fresh_material("M_Glow")
    m.set_editor_property("shading_model", unreal.MaterialShadingModel.MSM_UNLIT)
    MEL.connect_material_property(vec(m, "Colour", unreal.LinearColor(2.2, 1.1, 0.3, 1), -300, 0), "RGB", unreal.MaterialProperty.MP_EMISSIVE_COLOR)
    MEL.recompile_material(m)
    EAL.save_loaded_asset(m)
    return m


def make_thrust():
    m = fresh_material("M_Thrust")
    m.set_editor_property("shading_model", unreal.MaterialShadingModel.MSM_UNLIT)
    m.set_editor_property("blend_mode", unreal.BlendMode.BLEND_ADDITIVE)
    col = vec(m, "Colour", unreal.LinearColor(0.35, 0.75, 1.0, 1), -600, 0)
    fr = expr(m, unreal.MaterialExpressionFresnel, -600, 200)
    fr.set_editor_property("exponent", 1.5)
    inv = expr(m, unreal.MaterialExpressionOneMinus, -450, 200)
    MEL.connect_material_expressions(fr, "", inv, "")
    mul = expr(m, unreal.MaterialExpressionMultiply, -300, 100)
    MEL.connect_material_expressions(col, "", mul, "A")
    MEL.connect_material_expressions(inv, "", mul, "B")
    MEL.connect_material_property(mul, "", unreal.MaterialProperty.MP_EMISSIVE_COLOR)
    MEL.recompile_material(m)
    EAL.save_loaded_asset(m)
    return m


# ---------------------------------------------------------------- placement
def spawn(cls, loc=(0, 0, 0), rot=(0, 0, 0), label=None):
    a = ACT.spawn_actor_from_class(cls, unreal.Vector(*loc), unreal.Rotator(roll=rot[2], pitch=rot[0], yaw=rot[1]))
    if label:
        a.set_actor_label(label)
    return a


def ue(p):
    """Unity metres (x, y, z) -> UE centimetres."""
    return (p[0] * 100.0, -p[2] * 100.0, p[1] * 100.0)


def asset(name, cls):
    for a in EAL.list_assets(PROPS + name, recursive=False):
        o = unreal.load_asset(a)
        if isinstance(o, cls):
            return o
    return None


def fit_place(mesh, p_ue, yaw, size, mode="feet", label=None, skeletal=False):
    """Scale so the largest dimension is `size` metres; put the bounds' bottom-centre (or top for decks) on p."""
    b = mesh.get_bounds()
    o, e = b.origin, b.box_extent
    s = size * 100.0 / (2.0 * max(e.x, e.y, e.z))
    cy, sy = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    ox, oy = o.x * s, o.y * s
    dx, dy = ox * cy - oy * sy, ox * sy + oy * cy
    z = (o.z + e.z) * s if mode == "top" else (o.z - e.z) * s
    loc = (p_ue[0] - dx, p_ue[1] - dy, p_ue[2] - z)
    if skeletal:
        a = spawn(unreal.SkeletalMeshActor, loc, (0, yaw, 0), label)
        a.get_component_by_class(unreal.SkeletalMeshComponent).set_skinned_asset_and_update(mesh)
    else:
        a = spawn(unreal.StaticMeshActor, loc, (0, yaw, 0), label)
        a.static_mesh_component.set_static_mesh(mesh)
    a.set_actor_scale3d(unreal.Vector(s, s, s))
    return a


def big(name, p_unity, yaw, size, label=None):
    m = asset(name, unreal.StaticMesh)
    if not m:
        log(f"missing {name}")
        return None
    return fit_place(m, ue(p_unity), yaw, size, "feet", label or name)


def person(name, p_unity, yaw, pos_s, label):
    m = asset(name, unreal.SkeletalMesh)
    an = asset(name, unreal.AnimSequence)
    if not m:
        return None
    a = fit_place(m, ue(p_unity), yaw, 1.9, "feet", label, skeletal=True)
    c = a.get_component_by_class(unreal.SkeletalMeshComponent)
    if an:
        c.set_editor_property("animation_mode", unreal.AnimationMode.ANIMATION_SINGLE_NODE)
        d = unreal.SingleAnimationPlayData()
        d.set_editor_property("anim_to_play", an)
        d.set_editor_property("saved_looping", True)
        d.set_editor_property("saved_playing", False)
        d.set_editor_property("saved_position", pos_s)
        c.set_editor_property("animation_data", d)
    return a


def point(loc, colour, cd, radius, label="Lamp", shadows=False):
    l = spawn(unreal.PointLight, loc, label=label)
    c = l.get_component_by_class(unreal.PointLightComponent)
    c.set_editor_property("intensity_units", unreal.LightUnits.CANDELAS)
    c.set_editor_property("intensity", cd)
    c.set_editor_property("light_color", unreal.Color(r=int(colour.r * 255), g=int(colour.g * 255), b=int(colour.b * 255), a=255))
    c.set_editor_property("attenuation_radius", radius)
    c.set_editor_property("cast_shadows", shadows)
    c.set_editor_property("volumetric_scattering_intensity", 2.0)
    return l


def collider(centre, ext, label):
    """Invisible walkable box (the Meshy pier has no reliable collision)."""
    cube = unreal.load_asset("/Engine/BasicShapes/Cube.Cube")
    a = spawn(unreal.StaticMeshActor, centre, label=label)
    a.static_mesh_component.set_static_mesh(cube)
    a.set_actor_scale3d(unreal.Vector(ext[0] / 50.0, ext[1] / 50.0, ext[2] / 50.0))
    if not os.environ.get("SF_SHOWCOLL"):
        a.set_actor_hidden_in_game(True)
        a.static_mesh_component.set_visibility(False)
    a.static_mesh_component.set_editor_property("cast_shadow", False)
    return a


# ---------------------------------------------------------------- build
sky_mat = make_night_sky()
ocean_mat = make_ocean()
make_glow()
make_thrust()

if EAL.does_asset_exist(MAP):
    EAL.delete_asset(MAP)
LVL.new_level(MAP)

moon_rot = (-MOON_EL, math.degrees(math.atan2(-MOON_DIR[1], -MOON_DIR[0])), 0)   # the light shines away from the moon
moon = spawn(unreal.DirectionalLight, (0, 0, 0), moon_rot, "Moonlight")
mc = moon.get_component_by_class(unreal.DirectionalLightComponent)
mc.set_editor_property("intensity", 3.0)
mc.set_editor_property("light_color", unreal.Color(r=170, g=195, b=255, a=255))   # cool blue-white moonlight
mc.set_editor_property("cast_shadows", True)
mc.set_editor_property("atmosphere_sun_light", False)

skyl = spawn(unreal.SkyLight, (0, 0, 0), label="SkyLight")
slc = skyl.get_component_by_class(unreal.SkyLightComponent)
slc.set_editor_property("real_time_capture", True)
slc.set_editor_property("mobility", unreal.ComponentMobility.MOVABLE)
slc.set_editor_property("intensity", 2.2)

dome = spawn(unreal.StaticMeshActor, (0, 0, 0), label="SkyDome")
dome.static_mesh_component.set_static_mesh(unreal.load_asset("/Engine/BasicShapes/Sphere.Sphere"))
dome.set_actor_scale3d(unreal.Vector(2.0e5, 2.0e5, 2.0e5))
dome.static_mesh_component.set_material(0, sky_mat)
dome.static_mesh_component.set_editor_property("cast_shadow", False)
dome.static_mesh_component.set_collision_profile_name("NoCollision")   # a 100 km collision sphere flings the player out

sea = spawn(unreal.StaticMeshActor, (0, 0, SEA_Z), label="Sea")
sea.static_mesh_component.set_static_mesh(unreal.load_asset("/Engine/BasicShapes/Plane.Plane"))
sea.set_actor_scale3d(unreal.Vector(4.0e4, 4.0e4, 1))
sea.static_mesh_component.set_material(0, ocean_mat)
sea.static_mesh_component.set_editor_property("cast_shadow", False)
sea.static_mesh_component.set_collision_profile_name("NoCollision")

NOFOG = os.environ.get("SF_NOFOG")
fog = spawn(unreal.ExponentialHeightFog, (0, 0, SEA_Z), label="SeaHaze")
fc = fog.get_component_by_class(unreal.ExponentialHeightFogComponent)
fc.set_editor_property("fog_density", 0.012)
fc.set_editor_property("fog_height_falloff", 0.15)
fc.set_editor_property("fog_inscattering_luminance", unreal.LinearColor(0.012, 0.028, 0.05, 1))
fc.set_editor_property("enable_volumetric_fog", True)
fc.set_editor_property("volumetric_fog_scattering_distribution", 0.6)
fc.set_editor_property("volumetric_fog_extinction_scale", 0.6)
fc.set_editor_property("start_distance", 800.0)
if NOFOG:
    ACT.destroy_actor(fog)

ppv = spawn(unreal.PostProcessVolume, (0, 0, 0), label="Look")
ppv.set_editor_property("unbound", True)
s = ppv.get_editor_property("settings")
for k, v in {
    "override_auto_exposure_method": True, "auto_exposure_method": unreal.AutoExposureMethod.AEM_MANUAL,
    "override_auto_exposure_apply_physical_camera_exposure": True, "auto_exposure_apply_physical_camera_exposure": False,
    "override_auto_exposure_bias": True, "auto_exposure_bias": 1.9,
    "override_bloom_intensity": True, "bloom_intensity": 1.0,
    "override_vignette_intensity": True, "vignette_intensity": 0.4,
    "override_film_toe": True, "film_toe": 0.6,
    "override_color_saturation": True, "color_saturation": unreal.Vector4(1.1, 1.1, 1.15, 1.0),
    "override_lens_flare_intensity": True, "lens_flare_intensity": 0.25,
}.items():
    s.set_editor_property(k, v)
ppv.set_editor_property("settings", s)

# the pier: a long walk ahead and two branches, deck tops at z = 0
cais = asset("MESHY_Cais", unreal.StaticMesh)
decks = [((0, 0, 6 + i * 23.5), 90) for i in range(5)] + [((15, 0, 40), 0), ((-15, 0, 20), 0)]
piers = [fit_place(cais, ue(p), yaw, 24.0, "top", f"Pier{i}") for i, (p, yaw) in enumerate(decks)]
# the bounds top is the mooring posts; the planks sit 1.7 m lower (measured from the mesh vertices:
# the centre strip is densest at 3.8-4.1 m of its 5.8 m height). Lift the decks so the planks are at z = 0.
PLANK_DROP = 170.0
for a in piers:
    l = a.get_actor_location()
    a.set_actor_location(unreal.Vector(l.x, l.y, l.z + PLANK_DROP), False, False)
    a.static_mesh_component.set_collision_profile_name("NoCollision")   # its simple collision is one box up to the post tops
collider(ue((0, -0.25, 53)), (360, 6000, 25), "PierWalk")
collider(ue((15, -0.25, 40)), (1200, 340, 25), "PierBranchR")
collider(ue((-15, -0.25, 20)), (1200, 340, 25), "PierBranchL")

warm = unreal.LinearColor(1.0, 0.62, 0.28, 1)
for i, l in enumerate([(-2.9, 0, 6), (2.9, 0, 14), (-2.9, 0, 26), (2.9, 0, 34), (20, 0, 37.2), (25, 0, 42.8), (-2.9, 0, 60), (2.9, 0, 82), (-2.9, 0, 100)]):
    big("MESHY_Lanterna", l, 0, 3.2, f"Lantern{i}")
    point(ue((l[0], 2.9, l[2])), warm, 32.0, 1600.0, f"LanternLight{i}", shadows=(i < 4))

for i, (n, p, yaw, sz) in enumerate([
        ("MESHY_Caixotes", (-2.2, 0, 11), 20, 2.2), ("MESHY_Barris", (2.6, 0, 20), 0, 1.6),
        ("MESHY_Caixotes", (16, 0, 42.2), -10, 2.2), ("MESHY_Barris", (-2.6, 0, 32), 40, 1.6),
        ("MESHY_Caixotes", (-2.3, 0, 3), 60, 2.0), ("MESHY_Barris", (-2.6, 0, 8.5), 0, 1.4),
        ("MESHY_Caixotes", (2.4, 0, 28), 15, 1.8), ("MESHY_Barris", (-2.6, 0, 46), 70, 1.5),
        ("MESHY_Caixotes", (24, 0, 38), 35, 2.0), ("MESHY_Barris", (26, 0, 41.5), 10, 1.5)]):
    big(n, p, yaw, sz, f"Cargo{i}")

crew = [(-1.5, 0, 12), (1.8, 0, 18), (12, 0, 39), (9, 0, 41.5), (-1, 0, 30), (-1.8, 0, 16), (1.8, 0, 25), (1, 0, 36), (20.5, 0, 39.5), (-2.5, 0, 52), (2, 0, 58)]
for i, p in enumerate(crew):
    person("MESHY_Estivador" if i % 2 == 0 else "MESHY_Alien", p, 180 + i * 40, 0.37 * i % 4.0, f"Crew{i}")

# the player's galleon moored on the right, warm deck lamps lighting its sails
# the player's own galleon is a real ship pawn (board it with E): centre it where the static model stood
nave_mesh = asset("MESHY_Nave", unreal.StaticMesh)
_b = nave_mesh.get_bounds(); _s = 6200.0 / (2.0 * max(_b.box_extent.x, _b.box_extent.y, _b.box_extent.z))
_p = ue((28, -1.6, 56))
nave = spawn(unreal.load_class(None, "/Script/StarFall.StarFallShip"), (_p[0], _p[1], _p[2] + _b.box_extent.z * _s), (0, 75 + 90, 0), "PlayerGalleon")
for i, sl in enumerate([(18, 15, 54), (28, 19, 56), (38, 15, 58)]):
    point(ue(sl), unreal.LinearColor(1.0, 0.66, 0.36, 1), 180.0, 3400.0, f"SailLight{i}")
cit = big("MESHY_Cidadela", (-260, 70, 650), 15, 520.0, "CorsairCitadel")
cit.set_editor_property("tags", [unreal.Name("Citadel")])
for i, c in enumerate([(-260, 30, 580), (-180, 75, 610), (-340, 85, 610)]):
    point(ue(c), unreal.LinearColor(1.0, 0.7, 0.45, 1), 1.5e4, 24000.0, f"CitadelGlow{i}")
big("MESHY_NaveHangar", (-120, 60, 260), 30, 25.0, "Freighter")
big("MESHY_GaleaoPorto", (-170, 95, 330), -20, 45.0, "PassingGalleon")
big("MESHY_NaveCaca", (40, 40, 200), 60, 12.0, "Skiff0")
big("MESHY_NaveCaca2", (-60, 55, 380), 120, 14.0, "Skiff1")
big("MESHY_GaleaoVermelho", (-75, 60, 240), 70, 40.0, "PassingGalleon2")
big("MESHY_NaveCaca", (-25, 28, 140), -30, 10.0, "Skiff2")
big("MESHY_IlhaFlutuante", (110, 55, 330), 0, 60.0, "FloatingRock0")
big("MESHY_IlhaFlutuante", (160, 95, 520), 140, 45.0, "FloatingRock1")

# a warm lamp by the start so the captain's coat reads (concept: lit from the pier lanterns)
point(ue((-1.4, 2.4, 0.5)), unreal.LinearColor(1.0, 0.64, 0.32, 1), 35.0, 900.0, "StartLamp", shadows=True)
fc2 = fog.get_component_by_class(unreal.ExponentialHeightFogComponent) if not NOFOG else None
# the Quartermaster waits a few steps up the pier, facing the captain (talk with E)
qm = spawn(unreal.load_class(None, "/Script/StarFall.StarFallNPC"), (ue((-1.9, 0, 7))[0], ue((-1.9, 0, 7))[1], 94.0), (0, 95, 0), "Contramestre")
# a board race around the bay: six glowing hoops on the sea side of the galleon
race = [(6000, -1500), (9000, -3600), (12500, -2600), (15000, -6500), (12000, -10500), (7500, -11500)]
for i, (x, y) in enumerate(race):
    nx, ny = race[(i + 1) % len(race)]
    yaw = math.degrees(math.atan2(ny - y, nx - x))
    spawn(unreal.load_class(None, "/Script/StarFall.StarFallRing"), (x, y, 220.0), (0, yaw, 0), f"RaceRing{i}")

# the player starts on the pier just behind where the concept's captain stands
ps = spawn(unreal.PlayerStart, (ue((0.9, 0, -1.5))[0], ue((0.9, 0, -1.5))[1], 100.0), (0, -90 + 10, 0), "PortStart")

ws = unreal.EditorLevelLibrary.get_editor_world().get_world_settings()
ws.set_editor_property("default_game_mode", unreal.load_class(None, "/Script/StarFall.StarFallGameMode"))
ws.set_editor_property("kill_z", -5000.0)

LVL.save_current_level()
log("done")

# small hand-built map: keep every actor always loaded (World Partition would stream the pier in
# after the player had already spawned and fallen through it)
for a in ACT.get_all_level_actors():
    try:
        a.set_editor_property("is_spatially_loaded", False)
    except Exception:
        pass

# look-test camera behind the player's shoulder (used with -sfcam=Shot)
cam = spawn(unreal.CameraActor, (60, 380, 175), (2, -80, 0), "ShotCam")
cam.set_editor_property("tags", [unreal.Name("Shot")])
cam.get_component_by_class(unreal.CameraComponent).set_editor_property("field_of_view", 70.0)
LVL.save_current_level()

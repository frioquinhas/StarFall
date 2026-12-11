"""Build /Game/StarFall/Maps/L_Space: the look-test scene for concept frame f1/i-series
(galleon over a glowing planet limb, nebula sky). Creates the core sky/planet materials too.
Run: UnrealEditor-Cmd.exe StarFall.uproject -run=pythonscript -script=Scripts/build_space_map.py"""
import os
import unreal

PROJ = unreal.Paths.project_dir()
AT = unreal.AssetToolsHelpers.get_asset_tools()
EAL = unreal.EditorAssetLibrary
MEL = unreal.MaterialEditingLibrary
ACT = unreal.get_editor_subsystem(unreal.EditorActorSubsystem)
LVL = unreal.get_editor_subsystem(unreal.LevelEditorSubsystem)

MAT_DIR = "/Game/StarFall/Materials"
MAP = "/Game/StarFall/Maps/L_Space"

PLANET_R_KM = 3000.0          # planet radius
CAM_ALT_KM = 250.0            # camera altitude above the surface
KM = 100000.0                 # cm per km


def log(m):
    unreal.log(f"[build_space_map] {m}")


def import_file(path, dest, name=None):
    t = unreal.AssetImportTask()
    t.filename = path
    t.destination_path = dest
    if name:
        t.destination_name = name
    t.automated = True
    t.save = True
    t.replace_existing = True
    AT.import_asset_tasks([t])
    return [EAL.load_asset(p) for p in (t.imported_object_paths or [])]


def fresh_material(name):
    path = f"{MAT_DIR}/{name}"
    if EAL.does_asset_exist(path):
        EAL.delete_asset(path)
    return AT.create_asset(name, MAT_DIR, unreal.Material, unreal.MaterialFactoryNew())


def tex(path):
    t = EAL.load_asset(path)
    if t is None:
        raise RuntimeError(f"missing texture {path}")
    return t


def expr(mat, cls, x, y):
    return MEL.create_material_expression(mat, cls, x, y)


def scalar(mat, name, val, x, y):
    e = expr(mat, unreal.MaterialExpressionScalarParameter, x, y)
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


# ---------------------------------------------------------------- materials
def full_res(t):
    t.set_editor_property("never_stream", True)
    t.set_editor_property("mip_gen_settings", unreal.TextureMipGenSettings.TMGS_FROM_TEXTURE_GROUP)
    t.set_editor_property("max_texture_size", 0)
    t.set_editor_property("lod_group", unreal.TextureGroup.TEXTUREGROUP_SKYBOX)
    EAL.save_loaded_asset(t)
    return t


PLANET = r'''
float3 col = Neb;
// sun disc and glow
float sd = saturate(dot(d, L));
col += float3(1.0, 0.7, 0.38) * (pow(sd, 4000.0) * 25.0 + pow(sd, 400.0) * 0.25 + pow(sd, 40.0) * 0.03 + pow(sd, 6.0) * 0.008);

// analytic planet (km): smooth at any distance, lit by the sun, with clouds and an atmosphere limb
float3 o = CamPos / 100000.0 - PC;
float b = dot(o, d);
float cc = dot(o, o) - R * R;
float h = b * b - cc;
float3 cl = o - d * b;                      // closest point of the ray to the centre
float closest = length(cl);
float3 atmoCol = float3(1.0, 0.62, 0.32);
if (h > 0 && -b - sqrt(h) > 0) {
  float t = -b - sqrt(h);
  float3 n = normalize(o + d * t);
  float2 uv = float2(atan2(n.y, n.x) / 6.2831853 + 0.5, acos(n.z) / 3.1415927);
  float3 alb = Surf.SampleLevel(SurfSampler, uv * float2(3, 2), 0).rgb;
  float cloud = pow(saturate(dot(Cld.SampleLevel(CldSampler, uv * float2(4, 2) + float2(0.13, 0.05), 0).rgb, 0.333) * 1.25 - 0.15), 1.6);
  alb = pow(alb, 1.6) * 0.8;
  alb = lerp(alb, dot(alb, 0.333) * float3(1.25, 0.78, 0.42), 0.75);
  alb = lerp(alb, float3(0.95, 0.95, 0.97), cloud * 0.8);
  float ndl = dot(n, L);
  float lit = saturate(ndl * 1.15 + 0.08);
  float3 sunTint = lerp(float3(1.0, 0.45, 0.2), float3(1.0, 0.92, 0.82), saturate(ndl * 3.0));
  float view = saturate(dot(n, -d));
  float3 surf = alb * sunTint * lit * SunI / 3.14159;
  float rim = pow(1.0 - view, 3.0);
  surf = lerp(surf, atmoCol * SunI * 0.10 * saturate(ndl + 0.15), saturate(rim * 0.55 + 0.04));
  col = surf;
}
// atmosphere shell seen beyond the limb
float H = R * 0.022;
if (b < 0 && closest > R && closest < R + H) {
  float k = 1.0 - (closest - R) / H;
  float sunSide = saturate(dot(normalize(cl), L) * 0.8 + 0.35);
  float3 limb = lerp(float3(1.0, 0.45, 0.18), float3(1.0, 0.78, 0.45), saturate(dot(normalize(cl), L) * 2.0 + 0.4));
  col += limb * (pow(k, 6.0) * 0.55 + pow(k, 18.0) * 1.4) * sunSide * SunI * 0.35;
}
return col;'''

NEB = r'''float3 d = -normalize(V);
float f = 0, g = 0, a = 0.5;
float3 p = d * 1.6;
for (int i = 0; i < 5; i++) {
  float3 c = floor(p); float3 t = frac(p); t = t * t * (3 - 2 * t);
  float v[8];
  [unroll] for (int k = 0; k < 8; k++) { float3 o = float3(k & 1, (k >> 1) & 1, (k >> 2) & 1); v[k] = frac(sin(dot(c + o, float3(127.1, 311.7, 74.7))) * 43758.5453); }
  f += a * lerp(lerp(lerp(v[0], v[1], t.x), lerp(v[2], v[3], t.x), t.y), lerp(lerp(v[4], v[5], t.x), lerp(v[6], v[7], t.x), t.y), t.z);
  p = p * 2.03 + float3(1.7, 9.2, 3.1); a *= 0.5;
}
a = 0.5; p = d * 2.4 + f * 1.6 + float3(5.3, 1.1, 7.7);
for (int j = 0; j < 8; j++) {
  float3 c = floor(p); float3 t = frac(p); t = t * t * (3 - 2 * t);
  float v[8];
  [unroll] for (int k = 0; k < 8; k++) { float3 o = float3(k & 1, (k >> 1) & 1, (k >> 2) & 1); v[k] = frac(sin(dot(c + o, float3(269.5, 183.3, 246.1))) * 43758.5453); }
  g += a * lerp(lerp(lerp(v[0], v[1], t.x), lerp(v[2], v[3], t.x), t.y), lerp(lerp(v[4], v[5], t.x), lerp(v[6], v[7], t.x), t.y), t.z);
  p = p * 2.07 + float3(3.1, 7.4, 1.3); a *= 0.5;
}
float bx = dot(d, normalize(float3(0.35, 0.25, 1.0))) * 2.2;
float band = exp(-bx * bx);
float dens = pow(saturate(g * 2.4 - 0.85), 2.0) * (0.12 + band * 1.3);
float3 purple = float3(0.55, 0.12, 0.55), orange = float3(1.0, 0.45, 0.12), teal = float3(0.05, 0.45, 0.55);
float3 col = lerp(purple, orange, saturate(f * 3.0 - 1.15));
col = lerp(col, teal, saturate(0.75 - f * 1.6) * 0.6);
float dust = saturate(1.0 - saturate(f * 2.2 - 1.2) * 1.6);
return col * dens * dust;'''


def make_sky_material():
    """Equirectangular painted nebula/stars on an 'Is Sky' dome; plus procedural pin-point stars."""
    m = fresh_material("M_SpaceSky")
    m.set_editor_property("shading_model", unreal.MaterialShadingModel.MSM_UNLIT)
    m.set_editor_property("two_sided", True)
    m.set_editor_property("is_sky", True)
    cam = expr(m, unreal.MaterialExpressionCameraVectorWS, -1100, 0)
    uv = custom(m, "float3 d = -normalize(V);\n"
                   "float u = atan2(d.y, d.x) / 6.2831853 + 0.5;\n"
                   "float v = acos(clamp(d.z, -1.0, 1.0)) / 3.1415927;\n"
                   "return float2(u, v);",
                ["V"], unreal.CustomMaterialOutputType.CMOT_FLOAT2, -850, 0)
    MEL.connect_material_expressions(cam, "", uv, "V")
    ts = expr(m, unreal.MaterialExpressionTextureSampleParameter2D, -600, 0)
    ts.set_editor_property("parameter_name", "Panorama")
    ts.set_editor_property("texture", full_res(tex("/Game/StarFall/Sky/pano_space_gold")))
    ts.set_editor_property("mip_value_mode", unreal.TextureMipValueMode.TMVM_MIP_LEVEL)
    ts.set_editor_property("const_mip_value", 2)   # the painted pano is low-res: keep it soft, detail comes from the procedural nebula
    MEL.connect_material_expressions(uv, "", ts, "UVs")
    # procedural sharp stars on top (the painted pano is soft at 4k)
    stars = custom(m, "float3 d = -normalize(V);\n"
                      "float acc = 0;\n"
                      "for (int l = 0; l < 3; l++) {\n"
                      "  float s = 220.0 * (l + 1);\n"
                      "  float3 p = d * s; float3 c = floor(p); float3 f = frac(p) - 0.5;\n"
                      "  float h = frac(sin(dot(c, float3(12.9898, 78.233, 37.719))) * 43758.5453);\n"
                      "  float3 o = float3(frac(h * 7.13), frac(h * 3.71), frac(h * 9.17)) - 0.5;\n"
                      "  float r = length(f - o * 0.6);\n"
                      "  acc += step(0.94, h) * smoothstep(0.07, 0.0, r) * pow(saturate(h - 0.95) * 20.0, 3.0) * 3.0;\n"
                      "}\n"
                      "return acc;",
                   ["V"], unreal.CustomMaterialOutputType.CMOT_FLOAT1, -600, 300)
    MEL.connect_material_expressions(cam, "", stars, "V")
    neb = custom(m, NEB, ["V"], unreal.CustomMaterialOutputType.CMOT_FLOAT3, -380, -80)
    MEL.connect_material_expressions(cam, "", neb, "V")
    k = scalar(m, "NebulaIntensity", 0.3, -350, -220)
    ks = scalar(m, "StarIntensity", 2.0, -350, 420)
    mul = expr(m, unreal.MaterialExpressionMultiply, -200, 0)
    MEL.connect_material_expressions(neb, "", mul, "A")
    MEL.connect_material_expressions(k, "", mul, "B")
    mul2 = expr(m, unreal.MaterialExpressionMultiply, -200, 300)
    MEL.connect_material_expressions(stars, "", mul2, "A")
    MEL.connect_material_expressions(ks, "", mul2, "B")
    add = expr(m, unreal.MaterialExpressionAdd, 0, 100)
    MEL.connect_material_expressions(mul, "", add, "A")
    MEL.connect_material_expressions(mul2, "", add, "B")
    pl = custom(m, "float3 d = -normalize(V);\n" + PLANET,
                ["V", "Neb", "CamPos", "PC", "R", "L", "SunI", "Surf", "Cld", "DEBUGRED"],
                unreal.CustomMaterialOutputType.CMOT_FLOAT3, 250, 100)
    MEL.connect_material_expressions(cam, "", pl, "V")
    MEL.connect_material_expressions(add, "", pl, "Neb")
    cpos = expr(m, unreal.MaterialExpressionCameraPositionWS, -100, 400)
    MEL.connect_material_expressions(cpos, "", pl, "CamPos")
    for nm, val, y in (("PlanetCentreKm", unreal.LinearColor(0, 0, -(PLANET_R_KM + CAM_ALT_KM), 0), 500), ("SunDir", SUN_DIR, 620)):
        vp = expr(m, unreal.MaterialExpressionVectorParameter, -100, y)
        vp.set_editor_property("parameter_name", nm)
        vp.set_editor_property("default_value", val)
        MEL.connect_material_expressions(vp, "RGB", pl, "PC" if nm.startswith("Planet") else "L")
    MEL.connect_material_expressions(scalar(m, "PlanetRadiusKm", PLANET_R_KM, -100, 740), "", pl, "R")
    MEL.connect_material_expressions(scalar(m, "SunIntensity", 14.0, -100, 800), "", pl, "SunI")
    MEL.connect_material_expressions(scalar(m, "DebugRed", 0.0, -100, 860), "", pl, "DEBUGRED")
    for nm, tp, y in (("Surf", "/Game/StarFall/Textures/Gemini/6_superficie_planeta", 900), ("Cld", "/Game/StarFall/Textures/Gemini/7_nuvens", 1050)):
        to = expr(m, unreal.MaterialExpressionTextureObjectParameter, -100, y)
        to.set_editor_property("parameter_name", nm + "Tex")
        to.set_editor_property("texture", tex(tp))
        MEL.connect_material_expressions(to, "", pl, nm)
    MEL.connect_material_property(pl, "", unreal.MaterialProperty.MP_EMISSIVE_COLOR)
    MEL.recompile_material(m)
    EAL.save_loaded_asset(m)
    return m


def make_planet_material():
    m = fresh_material("M_Planet")
    m.set_editor_property("two_sided", True)
    ts = expr(m, unreal.MaterialExpressionTextureSampleParameter2D, -600, 0)
    ts.set_editor_property("parameter_name", "Surface")
    ts.set_editor_property("texture", tex("/Game/StarFall/Textures/Gemini/6_superficie_planeta"))
    tint = expr(m, unreal.MaterialExpressionVectorParameter, -600, 250)
    tint.set_editor_property("parameter_name", "Tint")
    tint.set_editor_property("default_value", unreal.LinearColor(1.0, 0.9, 0.85, 1))
    mul = expr(m, unreal.MaterialExpressionMultiply, -300, 0)
    MEL.connect_material_expressions(ts, "RGB", mul, "A")
    MEL.connect_material_expressions(tint, "", mul, "B")
    MEL.connect_material_property(mul, "", unreal.MaterialProperty.MP_BASE_COLOR)
    rough = scalar(m, "Roughness", 0.85, -300, 200)
    MEL.connect_material_property(rough, "", unreal.MaterialProperty.MP_ROUGHNESS)
    MEL.recompile_material(m)
    EAL.save_loaded_asset(m)
    return m


def make_cloud_material():
    m = fresh_material("M_PlanetClouds")
    m.set_editor_property("blend_mode", unreal.BlendMode.BLEND_TRANSLUCENT)
    m.set_editor_property("two_sided", True)
    m.set_editor_property("translucency_lighting_mode", unreal.TranslucencyLightingMode.TLM_SURFACE)
    ts = expr(m, unreal.MaterialExpressionTextureSampleParameter2D, -700, 0)
    ts.set_editor_property("parameter_name", "Clouds")
    ts.set_editor_property("texture", tex("/Game/StarFall/Textures/Gemini/7_nuvens"))
    tc = expr(m, unreal.MaterialExpressionTextureCoordinate, -950, 0)
    tc.set_editor_property("u_tiling", 2.0)
    tc.set_editor_property("v_tiling", 1.0)
    MEL.connect_material_expressions(tc, "", ts, "UVs")
    desat = expr(m, unreal.MaterialExpressionDesaturation, -450, 100)
    MEL.connect_material_expressions(ts, "RGB", desat, "Input")
    pw = expr(m, unreal.MaterialExpressionPower, -250, 100)
    MEL.connect_material_expressions(desat, "", pw, "Base")
    e = scalar(m, "Contrast", 2.2, -450, 250)
    MEL.connect_material_expressions(e, "", pw, "Exp")
    op = scalar(m, "Opacity", 0.9, -250, 250)
    mul = expr(m, unreal.MaterialExpressionMultiply, -80, 150)
    MEL.connect_material_expressions(pw, "", mul, "A")
    MEL.connect_material_expressions(op, "", mul, "B")
    MEL.connect_material_property(mul, "", unreal.MaterialProperty.MP_OPACITY)
    white = expr(m, unreal.MaterialExpressionConstant3Vector, -250, -100)
    white.set_editor_property("constant", unreal.LinearColor(1, 1, 1, 1))
    MEL.connect_material_property(white, "", unreal.MaterialProperty.MP_BASE_COLOR)
    MEL.recompile_material(m)
    EAL.save_loaded_asset(m)
    return m


# ---------------------------------------------------------------- helpers
def spawn(cls, loc=(0, 0, 0), rot=(0, 0, 0), label=None):
    a = ACT.spawn_actor_from_class(cls, unreal.Vector(*loc), unreal.Rotator(roll=rot[2], pitch=rot[0], yaw=rot[1]))
    if label:
        a.set_actor_label(label)
    return a


def spawn_mesh(mesh, loc, rot=(0, 0, 0), scale=1.0, label=None, mat=None):
    a = spawn(unreal.StaticMeshActor, loc, rot, label)
    c = a.static_mesh_component
    c.set_static_mesh(mesh)
    c.set_mobility(unreal.ComponentMobility.MOVABLE)
    a.set_actor_scale3d(unreal.Vector(scale, scale, scale))
    if mat:
        for i in range(c.get_num_materials()):
            c.set_material(i, mat)
    return a


def mesh_length(mesh):
    b = mesh.get_bounding_box()
    d = b.max - b.min
    return max(d.x, d.y, d.z)


def first_static_mesh(folder):
    for p in EAL.list_assets(folder, recursive=True):
        a = EAL.load_asset(p)
        if isinstance(a, unreal.StaticMesh):
            return a
    return None


# ---------------------------------------------------------------- build
import math
SUN_ROT = (-2.0, 196.0)   # pitch, yaw of the light (direction it shines)
_p, _y = math.radians(SUN_ROT[0]), math.radians(SUN_ROT[1])
SUN_DIR = unreal.LinearColor(-math.cos(_p) * math.cos(_y), -math.cos(_p) * math.sin(_y), -math.sin(_p), 0)
sky_mat = make_sky_material()
planet_mat = make_planet_material()
cloud_mat = make_cloud_material()

sphere_path = "/Game/StarFall/Meshes/Generated/SM_PlanetSphere"
if not EAL.does_asset_exist(sphere_path):
    import_file(os.path.join(PROJ, "SourceArt/Generated/SM_PlanetSphere.obj"), "/Game/StarFall/Meshes/Generated")
sphere = EAL.load_asset(sphere_path)
ns = sphere.get_editor_property("nanite_settings")
ns.enabled = True
sphere.set_editor_property("nanite_settings", ns)
EAL.save_loaded_asset(sphere)

if EAL.does_asset_exist(MAP):
    EAL.delete_asset(MAP)
LVL.new_level(MAP)

centre = (0.0, 0.0, -(PLANET_R_KM + CAM_ALT_KM) * KM)

sun = spawn(unreal.DirectionalLight, (0, 0, 0), (SUN_ROT[0], SUN_ROT[1], 0), "Sun")
sc = sun.get_component_by_class(unreal.DirectionalLightComponent)
sc.set_editor_property("intensity", 14.0)
sc.set_editor_property("light_color", unreal.Color(255, 214, 160, 255))
sc.set_editor_property("atmosphere_sun_light", False)
sc.set_editor_property("cast_shadows", True)

rim = spawn(unreal.DirectionalLight, (0, 0, 0), (-25, -20, 0), "NebulaFill")
rc = rim.get_component_by_class(unreal.DirectionalLightComponent)
rc.set_editor_property("intensity", 1.2)
rc.set_editor_property("light_color", unreal.Color(170, 120, 255, 255))
rc.set_editor_property("atmosphere_sun_light", False)
rc.set_editor_property("cast_shadows", False)

skyl = spawn(unreal.SkyLight, (0, 0, 0), label="SkyLight")
slc = skyl.get_component_by_class(unreal.SkyLightComponent)
slc.set_editor_property("real_time_capture", True)
slc.set_editor_property("mobility", unreal.ComponentMobility.MOVABLE)
slc.set_editor_property("intensity", 0.35)

dome = spawn_mesh(EAL.load_asset("/Engine/BasicShapes/Sphere"), (0, 0, 0), (0, 0, 0), 2.0e5, "SkyDome", sky_mat)
dome.static_mesh_component.set_editor_property("cast_shadow", False)
dome.static_mesh_component.set_collision_profile_name("NoCollision")
mi = AT.create_asset("MI_SpaceSky_L_Space", MAT_DIR, unreal.MaterialInstanceConstant, unreal.MaterialInstanceConstantFactoryNew())     if not EAL.does_asset_exist(f"{MAT_DIR}/MI_SpaceSky_L_Space") else EAL.load_asset(f"{MAT_DIR}/MI_SpaceSky_L_Space")
mi.set_editor_property("parent", sky_mat)
MEL.update_material_instance(mi)
fwd = sun.get_actor_forward_vector()
MEL.set_material_instance_vector_parameter_value(mi, "SunDir", unreal.LinearColor(-fwd.x, -fwd.y, -fwd.z, 0))
MEL.set_material_instance_vector_parameter_value(mi, "PlanetCentreKm", unreal.LinearColor(centre[0] / KM, centre[1] / KM, centre[2] / KM, 0))
MEL.set_material_instance_scalar_parameter_value(mi, "PlanetRadiusKm", PLANET_R_KM)
MEL.set_material_instance_scalar_parameter_value(mi, "SunIntensity", 14.0)
MEL.set_material_instance_scalar_parameter_value(mi, "NebulaIntensity", 14.0)
EAL.save_loaded_asset(mi)
# parameters live as defaults on M_SpaceSky (the instance did not render its overrides)

ppv = spawn(unreal.PostProcessVolume, (0, 0, 0), label="Look")
ppv.set_editor_property("unbound", True)
s = ppv.get_editor_property("settings")
for k, v in {
    "override_auto_exposure_method": True, "auto_exposure_method": unreal.AutoExposureMethod.AEM_MANUAL,
    "override_auto_exposure_apply_physical_camera_exposure": True, "auto_exposure_apply_physical_camera_exposure": False,
    "override_auto_exposure_bias": True, "auto_exposure_bias": 2.5,
    "override_bloom_intensity": True, "bloom_intensity": 1.2,
    "override_bloom_threshold": True, "bloom_threshold": 1.0,
    "override_vignette_intensity": True, "vignette_intensity": 0.35,
    "override_color_saturation": True, "color_saturation": unreal.Vector4(1.12, 1.08, 1.15, 1.0),
    "override_film_toe": True, "film_toe": 0.66,
    "override_color_contrast": True, "color_contrast": unreal.Vector4(1.15, 1.15, 1.15, 1.0),
    "override_lens_flare_intensity": True, "lens_flare_intensity": 0.6,
}.items():
    s.set_editor_property(k, v)
ppv.set_editor_property("settings", s)

# ships
galleon = first_static_mesh("/Game/StarFall/Meshes/UnityArt/Props/MESHY_GaleaoPorto")
hero = first_static_mesh("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Nave")
station = first_static_mesh("/Game/StarFall/Meshes/UnityArt/Props/MESHY_EstacaoAnel")
capital = first_static_mesh("/Game/StarFall/Meshes/UnityArt/Props/MESHY_NaveCapital")
fighter = first_static_mesh("/Game/StarFall/Meshes/UnityArt/Props/MESHY_NaveCaca")
ships = []
if galleon:
    sc_g = 6000.0 / mesh_length(galleon)      # 60 m galleon
    ships.append(spawn_mesh(galleon, (0, 0, 0), (0, -6, 25), sc_g, "Galleon"))
if capital:
    sc_c = 45000.0 / mesh_length(capital)     # 450 m capital ship
    ships.append(spawn_mesh(capital, (60000, 52000, 9000), (0, 0, 200), sc_c, "Capital"))
if fighter:
    sc_f = 1400.0 / mesh_length(fighter)
    for i, p in enumerate([(9000, -6000, 2500), (14000, 3000, 4500), (22000, -12000, 1500)]):
        ships.append(spawn_mesh(fighter, p, (0, 8 * i, 30 + 10 * i), sc_f, f"Fighter{i}"))

if hero:
    sc_h = 3500.0 / mesh_length(hero)
    ships.append(spawn_mesh(hero, (-6500, -9600, 1500), (6, 52, -12), sc_h, "HeroShip"))
if station:
    sc_s = 400000.0 / mesh_length(station)    # 4 km ring station, far behind
    ships.append(spawn_mesh(station, (300000, 330000, 40000), (8, 0, 15), sc_s, "AstraPrime"))
cam = spawn(unreal.CameraActor, (-14500, -9000, 3600), (-14, 30, 0), "ShotCam")
cam.set_editor_property("tags", [unreal.Name("Shot")])
cam.get_component_by_class(unreal.CameraComponent).set_editor_property("field_of_view", 62.0)

LVL.save_current_level()
log(f"done: ships={len(ships)} galleon={'yes' if galleon else 'no'}")


log("sky MI SunDir=%s" % MEL.get_material_instance_vector_parameter_value(mi, "SunDir"))








ws = unreal.EditorLevelLibrary.get_editor_world().get_world_settings()
ws.set_editor_property("default_game_mode", unreal.load_class(None, "/Script/StarFall.StarFallSpaceGameMode"))
LVL.save_current_level()

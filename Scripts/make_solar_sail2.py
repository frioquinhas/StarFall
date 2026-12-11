"""M_SolarSail: the sail board's cloth drinks sunlight - golden energy waves flow from the edges into the
centre, the blue veins of the cloth pulse, and a warm core glows. Animated, in the sail's own (mesh) space."""
import unreal
AT = unreal.AssetToolsHelpers.get_asset_tools()
MEL = unreal.MaterialEditingLibrary
EAL = unreal.EditorAssetLibrary
MAT_DIR = "/Game/StarFall/Materials"
T = "/Game/StarFall/Meshes/Board/Vela2/Vela2/Textures/"
log = []

def fresh(name):
    path = f"{MAT_DIR}/{name}"
    if EAL.does_asset_exist(path):
        m = EAL.load_asset(path); MEL.delete_all_material_expressions(m); return m
    return AT.create_asset(name, MAT_DIR, unreal.Material, unreal.MaterialFactoryNew())

def expr(m, cls, x, y):
    return MEL.create_material_expression(m, cls, x, y)

def texs(m, path, x, y, normal=False):
    e = expr(m, unreal.MaterialExpressionTextureSample, x, y)
    e.set_editor_property("texture", unreal.load_asset(path))
    if normal: e.set_editor_property("sampler_type", unreal.MaterialSamplerType.SAMPLERTYPE_NORMAL)
    return e

m = fresh("M_SolarSail2")
m.set_editor_property("two_sided", True)
A = texs(m, T + "Image_0", -900, -200)
N = texs(m, T + "normal", -900, 100, True)
MR = texs(m, T + "Image_1", -900, 400)
try:
    LP = expr(m, unreal.MaterialExpressionLocalPosition, -900, 700)
except Exception as e:
    log.append("no LocalPosition: " + repr(e))
    wp = expr(m, unreal.MaterialExpressionWorldPosition, -1100, 700)
    LP = expr(m, unreal.MaterialExpressionTransformPosition, -900, 700)
    LP.set_editor_property("transform_source_type", unreal.MaterialPositionTransformSource.TRANSFORMPOSSOURCE_WORLD)
    LP.set_editor_property("transform_type", unreal.MaterialPositionTransformSource.TRANSFORMPOSSOURCE_LOCAL)
    MEL.connect_material_expressions(wp, "", LP, "")
T = expr(m, unreal.MaterialExpressionTime, -900, 900)
I = expr(m, unreal.MaterialExpressionScalarParameter, -900, 1000)
I.set_editor_property("parameter_name", "Energy"); I.set_editor_property("default_value", 1.0)

code = r"""
float2 p = float2((LP.x + 15.0) / 75.0, (LP.z - 20.0) / 75.0);
float d = length(p);
float a = atan2(p.y, p.x);
float wave = pow(frac(d * 2.5 + Time * 0.45), 10.0) * 0.6;
float wave2 = pow(frac(d * 9.0 + Time * 1.1 + sin(a * 3.0) * 0.15), 12.0) * 0.5;
float fil = pow(saturate(sin(a * 13.0 + sin(d * 8.0 - Time * 1.4) * 1.6) * 0.5 + 0.5), 7.0);
float luma = dot(Albedo, float3(0.3, 0.59, 0.11));
float veins = saturate((Albedo.b - Albedo.r) * 3.0 + 0.1) ;
float cloth = saturate(luma * 2.2 - 0.25);
float core = exp(-d * d * 7.0);
float inside = smoothstep(1.05, 0.55, d);
float3 gold = float3(1.0, 0.6, 0.2);
float3 blue = float3(0.3, 0.68, 1.0);
float pulse = 0.65 + 0.35 * sin(d * 14.0 + Time * 3.5);
float3 e = gold * ((wave + wave2) * cloth * inside * 0.7 + core * 0.35 * cloth + cloth * 0.25)
         + blue * veins * (0.4 + fil) * pulse * inside * 1.0;
return e * Energy;
"""
c = expr(m, unreal.MaterialExpressionCustom, -500, 500)
c.set_editor_property("code", code)
c.set_editor_property("output_type", unreal.CustomMaterialOutputType.CMOT_FLOAT3)
ins = []
for n in ("Albedo", "LP", "Time", "Energy"):
    ci = unreal.CustomInput(); ci.set_editor_property("input_name", n); ins.append(ci)
c.set_editor_property("inputs", ins)
MEL.connect_material_expressions(A, "RGB", c, "Albedo")
MEL.connect_material_expressions(LP, "", c, "LP")
MEL.connect_material_expressions(T, "", c, "Time")
MEL.connect_material_expressions(I, "", c, "Energy")

dim = expr(m, unreal.MaterialExpressionMultiply, -500, -200)
dim.set_editor_property("const_b", 0.75)
MEL.connect_material_expressions(A, "RGB", dim, "A")
MEL.connect_material_property(dim, "", unreal.MaterialProperty.MP_BASE_COLOR)
MEL.connect_material_property(N, "RGB", unreal.MaterialProperty.MP_NORMAL)
MEL.connect_material_property(MR, "B", unreal.MaterialProperty.MP_METALLIC)
MEL.connect_material_property(MR, "G", unreal.MaterialProperty.MP_ROUGHNESS)
MEL.connect_material_property(c, "", unreal.MaterialProperty.MP_EMISSIVE_COLOR)
W = expr(m, unreal.MaterialExpressionScalarParameter, -900, 1200)
W.set_editor_property("parameter_name", "Wind"); W.set_editor_property("default_value", 0.3)
wcode = r"""
// soft cloth: zero at the mast (+X) and the foot, free toward the trailing edge (-X) and the head
float m = saturate((55.0 - LP.x) / 110.0) * saturate((LP.z + 55.0) / 50.0);
m *= m;
float w = sin(LP.x * 0.07 + LP.z * 0.045 - Time * 6.0) * 0.55
        + sin(LP.z * 0.12 - LP.x * 0.03 - Time * 9.5) * 0.25
        + 0.6;                                          // steady belly of a filled sail
return float3(0, m * w * Wind * 9.0, 0);
"""
wc = expr(m, unreal.MaterialExpressionCustom, -500, 1100)
wc.set_editor_property("code", wcode)
wc.set_editor_property("output_type", unreal.CustomMaterialOutputType.CMOT_FLOAT3)
wi = []
for n in ("LP", "Time", "Wind"):
    ci = unreal.CustomInput(); ci.set_editor_property("input_name", n); wi.append(ci)
wc.set_editor_property("inputs", wi)
MEL.connect_material_expressions(LP, "", wc, "LP")
MEL.connect_material_expressions(T, "", wc, "Time")
MEL.connect_material_expressions(W, "", wc, "Wind")
tv = expr(m, unreal.MaterialExpressionTransform, -250, 1100)
tv.set_editor_property("transform_source_type", unreal.MaterialVectorCoordTransformSource.TRANSFORMSOURCE_LOCAL)
tv.set_editor_property("transform_type", unreal.MaterialVectorCoordTransform.TRANSFORM_WORLD)
MEL.connect_material_expressions(wc, "", tv, "")
MEL.connect_material_property(tv, "", unreal.MaterialProperty.MP_WORLD_POSITION_OFFSET)
MEL.recompile_material(m)
EAL.save_loaded_asset(m)
log.append("ok")
open(unreal.Paths.project_saved_dir() + "sail_mat2.txt", "w").write("\n".join(log))

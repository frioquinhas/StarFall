"""Rebuild the Meshy/Unity HDRP materials as proper UE PBR.
Unity HDRP mask map (_M): R metallic, G ambient occlusion, B detail mask, A smoothness.
Creates M_MeshyPBR and one MI per prop folder that has _A/_M/_N textures, and assigns it to the meshes."""
import unreal

AT = unreal.AssetToolsHelpers.get_asset_tools()
EAL = unreal.EditorAssetLibrary
MEL = unreal.MaterialEditingLibrary
MAT_DIR = "/Game/StarFall/Materials"
ROOTS = ["/Game/StarFall/Meshes/UnityArt/Props", "/Game/StarFall/Meshes/UnityShips"]


def log(m):
    unreal.log(f"[fix_meshy_materials] {m}")


def tparam(m, name, x, y, sampler):
    e = MEL.create_material_expression(m, unreal.MaterialExpressionTextureSampleParameter2D, x, y)
    e.set_editor_property("parameter_name", name)
    e.set_editor_property("sampler_type", sampler)
    return e


def master(default_mask):
    path = f"{MAT_DIR}/M_MeshyPBR"
    if EAL.does_asset_exist(path):
        EAL.delete_asset(path)
    m = AT.create_asset("M_MeshyPBR", MAT_DIR, unreal.Material, unreal.MaterialFactoryNew())
    a = tparam(m, "BaseColor", -700, -200, unreal.MaterialSamplerType.SAMPLERTYPE_COLOR)
    a.set_editor_property("texture", unreal.load_asset("/Engine/EngineMaterials/DefaultDiffuse.DefaultDiffuse"))
    n = tparam(m, "Normal", -700, 300, unreal.MaterialSamplerType.SAMPLERTYPE_NORMAL)
    n.set_editor_property("texture", unreal.load_asset("/Engine/EngineMaterials/FlatNormal.FlatNormal"))
    k = tparam(m, "Mask", -700, 50, unreal.MaterialSamplerType.SAMPLERTYPE_MASKS)
    k.set_editor_property("texture", default_mask)
    MEL.connect_material_property(a, "RGB", unreal.MaterialProperty.MP_BASE_COLOR)
    MEL.connect_material_property(n, "RGB", unreal.MaterialProperty.MP_NORMAL)
    MEL.connect_material_property(k, "R", unreal.MaterialProperty.MP_METALLIC)
    MEL.connect_material_property(k, "G", unreal.MaterialProperty.MP_AMBIENT_OCCLUSION)
    inv = MEL.create_material_expression(m, unreal.MaterialExpressionOneMinus, -350, 100)
    MEL.connect_material_expressions(k, "A", inv, "")
    MEL.connect_material_property(inv, "", unreal.MaterialProperty.MP_ROUGHNESS)
    MEL.recompile_material(m)
    EAL.save_loaded_asset(m)
    return m


def find(assets, suffix):
    for p in assets:
        a = EAL.load_asset(p)
        if isinstance(a, unreal.Texture2D) and a.get_name().endswith(suffix):
            return a
    return None


def configure(tex, srgb, normal=False):
    tex.set_editor_property("srgb", srgb)
    if normal:
        tex.set_editor_property("compression_settings", unreal.TextureCompressionSettings.TC_NORMALMAP)
        tex.set_editor_property("flip_green_channel", False)
    elif not srgb:
        tex.set_editor_property("compression_settings", unreal.TextureCompressionSettings.TC_MASKS)
    EAL.save_loaded_asset(tex)


gm = EAL.load_asset("/Game/StarFall/Meshes/UnityArt/Props/MESHY_GaleaoPorto/MESHY_GaleaoPorto_M")
configure(gm, False)
parent = master(gm)
count = 0
for root in ROOTS:
    folders = sorted({p.rsplit("/", 1)[0] for p in EAL.list_assets(root, recursive=True)})
    for f in folders:
        assets = EAL.list_assets(f, recursive=False)
        ta, tm, tn = find(assets, "_A"), find(assets, "_M"), find(assets, "_N")
        if not ta:
            continue
        configure(ta, True)
        if tm:
            configure(tm, False)
        if tn:
            configure(tn, False, normal=True)
        name = "MI_" + f.rsplit("/", 1)[1]
        mpath = f"{f}/{name}"
        mi = EAL.load_asset(mpath) if EAL.does_asset_exist(mpath) else \
            AT.create_asset(name, f, unreal.MaterialInstanceConstant, unreal.MaterialInstanceConstantFactoryNew())
        mi.set_editor_property("parent", parent)
        MEL.update_material_instance(mi)
        MEL.set_material_instance_texture_parameter_value(mi, "BaseColor", ta)
        if tm:
            MEL.set_material_instance_texture_parameter_value(mi, "Mask", tm)
        if tn:
            MEL.set_material_instance_texture_parameter_value(mi, "Normal", tn)
        EAL.save_loaded_asset(mi)
        for p in assets:
            a = EAL.load_asset(p)
            if isinstance(a, (unreal.StaticMesh, unreal.SkeletalMesh)):
                if isinstance(a, unreal.StaticMesh):
                    for i in range(len(a.get_editor_property("static_materials"))):
                        a.set_material(i, mi)
                else:
                    mats = a.get_editor_property("materials")
                    for sm in mats:
                        sm.set_editor_property("material_interface", mi)
                    a.set_editor_property("materials", mats)
                EAL.save_loaded_asset(a)
        count += 1
log(f"done: {count} material instances")

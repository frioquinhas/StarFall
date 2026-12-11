import unreal
EAL = unreal.EditorAssetLibrary
out = []
base = "/Game/StarFall/Meshes/UnityArt/Props/"
for n in ["MESHY_Cais","MESHY_Lanterna","MESHY_Caixotes","MESHY_Barris","MESHY_Nave","MESHY_Cidadela","MESHY_NaveHangar","MESHY_Capitao2","MESHY_Estivador","MESHY_Alien","AI_Alien"]:
    for a in EAL.list_assets(base + n, recursive=False):
        o = unreal.load_asset(a)
        if isinstance(o, unreal.StaticMesh):
            b = o.get_bounds(); out.append(f"SM {a} origin={b.origin} ext={b.box_extent}")
        elif isinstance(o, unreal.SkeletalMesh):
            b = o.get_bounds(); out.append(f"SK {a} origin={b.origin} ext={b.box_extent}")
        elif isinstance(o, unreal.AnimSequence):
            out.append(f"AN {a} len={o.get_editor_property('sequence_length') if hasattr(o,'sequence_length') else '?'} frames={unreal.AnimationLibrary.get_num_frames(o)}")
open(unreal.Paths.project_saved_dir() + "inspect_port.txt", "w").write("\n".join(out))

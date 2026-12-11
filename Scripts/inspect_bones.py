import unreal
m = unreal.load_asset("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Capitao2/MESHY_Capitao2.MESHY_Capitao2")
sk = m.get_editor_property("skeleton")
names = []
try:
    n = unreal.SkeletalMeshEditorSubsystem if False else None
    i = 0
    while True:
        b = m.get_bone_name(i) if hasattr(m, "get_bone_name") else None
        if not b or str(b) == "None": break
        names.append(str(b)); i += 1
except Exception as e:
    names.append("ERR " + repr(e))
if not names or names[0].startswith("ERR"):
    names.append(str([str(x) for x in unreal.SkeletalMeshEditorSubsystem.get_bone_names(m)] if hasattr(unreal.SkeletalMeshEditorSubsystem, "get_bone_names") else "nobones"))
open(unreal.Paths.project_saved_dir() + "bones.txt", "w").write("\n".join(names))

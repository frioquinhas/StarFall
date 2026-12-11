import unreal
m=unreal.load_asset("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Capitao2/MESHY_Capitao2")
sk=m.get_editor_property("skeleton")
out=[]
try:
    n=sk.get_editor_property("bone_tree")
except Exception as e: out.append(repr(e))
c=unreal.SkeletalMeshComponent() if False else None
for i in range(200):
    try:
        b=unreal.SkeletalMeshEditorSubsystem
    except Exception: break
    break
# fallback: use a transient actor
w=unreal.EditorLevelLibrary.get_editor_world() if hasattr(unreal,"EditorLevelLibrary") else None
a=unreal.EditorLevelLibrary.spawn_actor_from_class(unreal.SkeletalMeshActor, unreal.Vector(0,0,0)) if w else None
if a:
    comp=a.get_editor_property("skeletal_mesh_component"); comp.set_skinned_asset_and_update(m)
    for i in range(comp.get_num_bones()):
        nm=comp.get_bone_name(i); out.append(f"{i} {nm} parent={comp.get_parent_bone(nm)}")
open(unreal.Paths.project_saved_dir()+"bones.txt","w").write("\n".join(out))

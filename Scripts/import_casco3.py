import os, unreal
src = os.path.join(unreal.Paths.project_dir(), "SourceArt", "Board", "Casco3.glb")
dest = "/Game/StarFall/Meshes/Board/Casco3"
params = unreal.ImportAssetParameters(); params.is_automated = True; params.replace_existing = True
unreal.InterchangeManager.get_interchange_manager_scripted().import_asset(dest, unreal.InterchangeManager.create_source_data(src), params)
unreal.EditorLoadingAndSavingUtils.save_dirty_packages(True, True)
out = []
for a in unreal.EditorAssetLibrary.list_assets(dest, True, False):
    o = unreal.load_asset(a); out.append(f"{a} {type(o).__name__}")
    if isinstance(o, unreal.StaticMesh):
        b = o.get_bounding_box(); out.append(f"  bounds {b.min} {b.max} tris={o.get_num_triangles(0)}")
open(unreal.Paths.project_saved_dir() + "casco3.txt", "w").write("\n".join(out))

import os, unreal
n = "MESHY_Capitao2F"
src = os.path.join(unreal.Paths.project_dir(), "SourceArt", "UnityArt", "Props", n)
dest = f"/Game/StarFall/Meshes/UnityArt/Props/{n}"
tasks = []
for t in ("_A", "_M", "_N"):
    k = unreal.AssetImportTask()
    k.set_editor_property("filename", os.path.join(src, n + t + ".png"))
    k.set_editor_property("destination_path", dest)
    k.set_editor_property("automated", True); k.set_editor_property("replace_existing", True); k.set_editor_property("save", True)
    tasks.append(k)
unreal.AssetToolsHelpers.get_asset_tools().import_asset_tasks(tasks)
pipe = unreal.InterchangeGenericAssetsPipeline()
pipe.get_editor_property("animation_pipeline").set_editor_property("frame_alignment", unreal.InterchangeFrameAlignment.SNAP_TO_CLOSEST)
params = unreal.ImportAssetParameters(); params.is_automated = True; params.replace_existing = True
params.override_pipelines = [unreal.SoftObjectPath(pipe.get_path_name())]
unreal.InterchangeManager.get_interchange_manager_scripted().import_asset(dest, unreal.InterchangeManager.create_source_data(os.path.join(src, n + ".fbx")), params)
unreal.EditorLoadingAndSavingUtils.save_dirty_packages(True, True)
open(unreal.Paths.project_saved_dir() + "cap2f.txt", "w").write("\n".join(unreal.EditorAssetLibrary.list_assets(dest, True, False)))

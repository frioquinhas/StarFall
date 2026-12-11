"""Re-import Meshy character FBX whose short clips failed (frame-rate snapping)."""
import os, unreal
root = os.path.join(unreal.Paths.project_dir(), "SourceArt", "UnityArt", "Props")
names = ["MESHY_Estivador", "MESHY_Capitao", "MESHY_Capitao2", "MESHY_Heroina", "MESHY_Bruto", "MESHY_Alien"]
for n in names:
    src = os.path.join(root, n, n + ".fbx")
    pipe = unreal.InterchangeGenericAssetsPipeline()
    ap = pipe.get_editor_property("animation_pipeline")
    ap.set_editor_property("frame_alignment", unreal.InterchangeFrameAlignment.SNAP_TO_CLOSEST)
    params = unreal.ImportAssetParameters()
    params.is_automated = True
    params.replace_existing = True
    params.override_pipelines = [unreal.SoftObjectPath(pipe.get_path_name())]
    sd = unreal.InterchangeManager.create_source_data(src)
    unreal.InterchangeManager.get_interchange_manager_scripted().import_asset(f"/Game/StarFall/Meshes/UnityArt/Props/{n}", sd, params)
    unreal.log(f"fix_anims: {n}")
unreal.EditorLoadingAndSavingUtils.save_dirty_packages(True, True)


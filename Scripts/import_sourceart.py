"""Import SourceArt (Meshy/AI3D models, textures, skies, HDRIs, references) into /Game/StarFall.
Run inside the editor: Tools > Execute Python Script, or
UnrealEditor-Cmd.exe StarFall.uproject -run=pythonscript -script=Scripts/import_sourceart.py
Static meshes get Nanite enabled and full-resolution textures (no LOD bias, no size cap)."""
import os
import unreal

ROOT = os.path.join(unreal.Paths.project_dir(), "SourceArt")
MESH = (".fbx", ".glb", ".gltf", ".obj")
# Folders whose loose images are thumbnails/inputs: import only the meshes (GLB textures are embedded).
MESH_ONLY = {"Meshy/Models", "AI3D"}
MAP = {
    "Meshy/Models": "/Game/StarFall/Meshes/Meshy",
    "AI3D": "/Game/StarFall/Meshes/AI3D",
    "UnityArt": "/Game/StarFall/Meshes/UnityArt",
    "PolyHaven/models": "/Game/StarFall/Meshes/PolyHaven",
    "UnityShips": "/Game/StarFall/Meshes/UnityShips",
    "UnityMisc": "/Game/StarFall/Textures/UnityMisc",
    "Meshy/Textures": "/Game/StarFall/Textures/Meshy",
    "PolyHaven/textures": "/Game/StarFall/Textures/PolyHaven",
    "PolyHaven/textures_ambientcg": "/Game/StarFall/Textures/AmbientCG",
    "PolyHaven/hdri": "/Game/StarFall/HDRI",
    "Gemini": "/Game/StarFall/Textures/Gemini",
    "Sky": "/Game/StarFall/Sky",
    "References": "/Game/StarFall/References",
}
EXT = (".fbx", ".glb", ".gltf", ".obj", ".png", ".jpg", ".jpeg", ".tga", ".exr", ".hdr")

tools = unreal.AssetToolsHelpers.get_asset_tools()
tasks = []
for rel, dest in MAP.items():
    src = os.path.join(ROOT, rel)
    if not os.path.isdir(src):
        continue
    for dirpath, _, files in os.walk(src):
        sub = os.path.relpath(dirpath, src).replace("\\", "/")
        target = dest if sub == "." else f"{dest}/{sub}"
        for f in files:
            if not f.lower().endswith(MESH if rel in MESH_ONLY else EXT):
                continue
            t = unreal.AssetImportTask()
            t.filename = os.path.join(dirpath, f)
            t.destination_path = target
            t.automated = True
            t.save = True
            t.replace_existing = False
            dest_asset = target + "/" + os.path.splitext(f)[0].replace(" ", "_").replace(".", "_")
            if unreal.EditorAssetLibrary.does_asset_exist(dest_asset):
                continue
            tasks.append(t)

unreal.log(f"StarFall import: {len(tasks)} files")
tools.import_asset_tasks(tasks)

eal = unreal.EditorAssetLibrary
for t in tasks:
    for path in t.imported_object_paths or []:
        asset = eal.load_asset(path)
        if isinstance(asset, unreal.StaticMesh):
            ns = asset.get_editor_property("nanite_settings")
            ns.enabled = True
            asset.set_editor_property("nanite_settings", ns)
            eal.save_loaded_asset(asset)
        elif isinstance(asset, unreal.Texture2D):
            asset.set_editor_property("max_texture_size", 0)
            asset.set_editor_property("lod_bias", 0)
            eal.save_loaded_asset(asset)
unreal.log("StarFall import done")

"""Split the Meshy sail board into a hull and a rotating sail rig (sail + mast + boom) so the sail can swing
with the wind and the rider can trim it to turn."""
import unreal
GS = unreal
SRC = "/Game/StarFall/Meshes/UnityArt/Props/MESHY_Prancha/MESHY_Prancha"
DST = "/Game/StarFall/Meshes/Board"
src = unreal.load_asset(SRC)
mat = src.get_material(0)
log = []

def load():
    dm = unreal.DynamicMesh()
    opts = unreal.GeometryScriptCopyMeshFromAssetOptions()
    unreal.GeometryScript_AssetUtils.copy_mesh_from_static_mesh(src, dm, opts, unreal.GeometryScriptMeshReadLOD())
    return dm

# the sail rig: everything above the deck along the centreline, from the mast foot back to the clew
box = unreal.Box(unreal.Vector(-26, -102, 44), unreal.Vector(26, 76, 260))

def part(name, keep_inside):
    dm = load()
    sel = unreal.GeometryScript_MeshSelection.select_mesh_elements_in_box(
        dm, box, unreal.GeometryScriptMeshSelectionType.TRIANGLES, not keep_inside, 3)
    log.append(f'sel={type(sel)} {sel if not hasattr(sel, "__len__") else len(sel)}')
    if isinstance(sel, tuple): sel = [x for x in sel if isinstance(x, unreal.GeometryScriptMeshSelection)][0]
    unreal.GeometryScript_MeshEdits.delete_selected_triangles_from_mesh(dm, sel)
    tri = unreal.GeometryScript_MeshQueries.get_num_triangle_i_ds(dm)
    path = f"{DST}/{name}"
    if unreal.EditorAssetLibrary.does_asset_exist(path):
        unreal.EditorAssetLibrary.delete_asset(path)
    o = unreal.GeometryScriptCreateNewStaticMeshAssetOptions()
    o.set_editor_property("enable_recompute_normals", False)
    o.set_editor_property("enable_recompute_tangents", False)
    res = unreal.GeometryScript_NewAssetUtils.create_new_static_mesh_asset_from_mesh(dm, path, o) \
        if hasattr(unreal, "GeometryScript_NewAssetUtils") else \
        unreal.GeometryScript_AssetUtils.create_new_static_mesh_asset_from_mesh(dm, path, o)
    sm = unreal.load_asset(path)
    if sm:
        sm.set_material(0, mat)
        unreal.EditorAssetLibrary.save_loaded_asset(sm)
    log.append(f"{name}: tris={tri} asset={bool(sm)} res={res}")

try:
    part("SM_Prancha_Casco", True)   # remove the rig from the hull
    part("SM_Prancha_Vela", False)     # keep only the rig
except Exception as e:
    import traceback; log.append(traceback.format_exc())
open(unreal.Paths.project_saved_dir() + "split.txt", "w").write("\n".join(log))

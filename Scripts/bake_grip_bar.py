"""Bakes the brass grip bar (bar + two struts) into SM_Prancha_Vela as material slot 1 (hull material).
Starts from a backup (SM_Prancha_Vela_SemBarra) so it can be re-run. Sockets on the asset are kept."""
import unreal
EAL = unreal.EditorAssetLibrary
D = "/Game/StarFall/Meshes/Board/"
SAIL, BAK = D + "SM_Prancha_Vela", D + "SM_Prancha_Vela_SemBarra"
log = []
if not EAL.does_asset_exist(BAK):
    EAL.duplicate_asset(SAIL, BAK); EAL.save_asset(BAK); log.append("backup made")
src = unreal.load_asset(BAK); dst = unreal.load_asset(SAIL)
dm = unreal.DynamicMesh()
r = unreal.GeometryScript_AssetUtils.copy_mesh_from_static_mesh(src, dm, unreal.GeometryScriptCopyMeshFromAssetOptions(), unreal.GeometryScriptMeshReadLOD())
dm = r[0] if isinstance(r, tuple) else dm
opts = unreal.GeometryScriptPrimitiveOptions(); opts.set_editor_property("material_id", 1)
R, X, Z = 1.6, 30.0, 123.0
Y0, Y1 = -16.0, 44.0
P = unreal.GeometryScript_Primitives
# bar along Y: cylinder axis Z rotated (roll 90 maps +Z to -Y), base at Y1
P.append_cylinder(dm, opts, unreal.Transform(unreal.Vector(X, Y0, Z), unreal.Rotator(roll=90, pitch=0, yaw=0), unreal.Vector(1,1,1)), R, Y1 - Y0, 16, 1, True, unreal.GeometryScriptPrimitiveOriginMode.BASE)
for y in (Y0, Y1):   # struts from the bar back to the cloth (along -X)
    P.append_cylinder(dm, opts, unreal.Transform(unreal.Vector(X, y, Z), unreal.Rotator(roll=0, pitch=90, yaw=0), unreal.Vector(1,1,1)), R, X - 8.0, 12, 1, True, unreal.GeometryScriptPrimitiveOriginMode.BASE)
b = unreal.GeometryScript_MeshQueries.get_mesh_bounding_box(dm)
log.append(f"bounds {b.min} {b.max}")
sockets = []   # (sockets property is protected in Python; none exist yet)
wo = unreal.GeometryScriptCopyMeshToAssetOptions(); wo.set_editor_property("enable_recompute_normals", False); wo.set_editor_property("enable_recompute_tangents", True)
unreal.GeometryScript_AssetUtils.copy_mesh_to_static_mesh(dm, dst, wo, unreal.GeometryScriptMeshWriteLOD())
mats = list(src.get_editor_property("static_materials"))
hull = unreal.load_asset(D + "SM_Prancha_Casco").get_material(0)
mats = mats[:1] + [unreal.StaticMaterial(material_interface=hull, material_slot_name="Barra")]
dst.set_editor_property("static_materials", mats)

EAL.save_loaded_asset(dst)
log.append("ok slots=%d sockets=%d" % (len(mats), len(sockets)))
open(unreal.Paths.project_saved_dir() + "bake_bar.txt", "w").write("\n".join(log))

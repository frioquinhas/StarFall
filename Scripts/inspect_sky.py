import unreal
OUT=[]

m = unreal.EditorAssetLibrary.load_asset("/Game/StarFall/Materials/M_SpaceSky")
MEL = unreal.MaterialEditingLibrary
OUT.append("INSPECT SunDir=%s Neb=%s" % (MEL.get_material_default_vector_parameter_value(m, "SunDir"), MEL.get_material_default_scalar_parameter_value(m, "NebulaIntensity")))
w = unreal.EditorLoadingAndSavingUtils.load_map("/Game/StarFall/Maps/L_Space")
for a in unreal.get_editor_subsystem(unreal.EditorActorSubsystem).get_all_level_actors():
    if a.get_actor_label() in ("SkyDome", "Sun", "Galleon"):
        c = a.get_component_by_class(unreal.StaticMeshComponent)
        OUT.append("INSPECT %s rot=%s mat=%s" % (a.get_actor_label(), a.get_actor_rotation(), c.get_material(0).get_path_name() if c else None))

open(r'C:\Users\Frias\Desktop\StarFall-Unreal\Saved\inspect.txt','w').write('\n'.join(OUT))


import unreal
LVL = unreal.get_editor_subsystem(unreal.LevelEditorSubsystem)
LVL.load_level("/Game/StarFall/Maps/L_Port_t2")
w = unreal.EditorLevelLibrary.get_editor_world()
out = [f"WP={w.get_world_settings().get_editor_property('world_partition') if True else ''}"]
for a in unreal.get_editor_subsystem(unreal.EditorActorSubsystem).get_all_level_actors()[:5]:
    try:
        out.append(f"{a.get_actor_label()} spatial={a.get_editor_property('is_spatially_loaded')}")
    except Exception as e:
        out.append(f"{a.get_actor_label()} ERR {e}")
open(unreal.Paths.project_saved_dir() + "inspect_map.txt", "w").write("\n".join(out))

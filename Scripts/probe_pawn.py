import unreal, time
T0 = time.time()
state = {"n": 0}
def tick(dt):
    if time.time() - T0 < state["n"] * 2.0 + 1.0:
        return
    state["n"] += 1
    w = unreal.UnrealEditorSubsystem().get_game_world() if hasattr(unreal, "UnrealEditorSubsystem") else None
    if w is None:
        ws = unreal.EditorLevelLibrary.get_game_world() if hasattr(unreal.EditorLevelLibrary, "get_game_world") else None
        w = ws
    if w is None:
        unreal.log_warning("PROBE no world"); return
    p = unreal.GameplayStatics.get_player_pawn(w, 0)
    if p:
        unreal.log_warning(f"PROBE t={time.time()-T0:.1f} pawn={p.get_class().get_name()} loc={p.get_actor_location()} vel={p.get_velocity()}")
    else:
        unreal.log_warning(f"PROBE t={time.time()-T0:.1f} no pawn; gm={unreal.GameplayStatics.get_game_mode(w)}")
unreal.register_slate_post_tick_callback(tick)

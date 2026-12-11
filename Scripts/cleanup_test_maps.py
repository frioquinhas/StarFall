import unreal
EAL = unreal.EditorAssetLibrary
for i in range(1, 12):
    for p in (f"/Game/StarFall/Maps/L_Port_t{i}", f"/Game/StarFall/Materials/M_NightSky_t{i}", f"/Game/StarFall/Materials/M_Ocean_t{i}"):
        if EAL.does_asset_exist(p):
            EAL.delete_asset(p)

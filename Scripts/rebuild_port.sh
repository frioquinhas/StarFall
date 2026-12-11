#!/bin/sh
# Rebuild the startup map safely: never while Pedro has the game/editor open (it would be left without L_Port).
R="C:/Users/Frias/Desktop/StarFall-Unreal"
if tasklist | grep -qi "UnrealEditor.exe"; then echo "BUSY: UnrealEditor is running, not touching L_Port"; exit 1; fi
cp "$R/Content/StarFall/Maps/L_Port.umap" "$R/Saved/L_Port.backup.umap" 2>/dev/null
rm -f "$R/Content/StarFall/Maps/L_Port.umap"
"/c/Program Files/Epic Games/UE_5.8/Engine/Binaries/Win64/UnrealEditor-Cmd.exe" "$R/StarFall.uproject" -run=pythonscript -script="$R/Scripts/build_port_map.py" -unattended -nop4 -nosplash -NullRHI -stdout 2>&1 | grep -E "Python: Error|Success -|Failure -" | tail -3
if [ ! -f "$R/Content/StarFall/Maps/L_Port.umap" ]; then cp "$R/Saved/L_Port.backup.umap" "$R/Content/StarFall/Maps/L_Port.umap"; echo "FAILED: restored previous L_Port"; exit 1; fi
echo "OK"

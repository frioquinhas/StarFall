import unreal, collections
m = unreal.load_asset("/Game/StarFall/Meshes/Board/SM_Prancha_Casco")
vs=[]
for s in range(m.get_num_sections(0)):
    r = unreal.ProceduralMeshLibrary.get_section_from_static_mesh(m, 0, s)
    vs += [(p.x, p.y, p.z) for p in r[0]]
c = [v for v in vs if 32 <= v[2] <= 50 and abs(v[0]) <= 40 and -118 <= v[1] <= 52]
h = collections.Counter((int(v[0]//8)*8, int(v[1]//8)*8) for v in c)
out=[f"n={len(c)}"]
for (x,y),n in sorted(h.items(), key=lambda t:(t[0][1],t[0][0])):
    zs=[v[2] for v in c if int(v[0]//8)*8==x and int(v[1]//8)*8==y]
    out.append(f"x{x:4d} y{y:5d}: {n:3d} zmax={max(zs):.0f}")
open(unreal.Paths.project_saved_dir()+"straps.txt","w").write("\n".join(out))

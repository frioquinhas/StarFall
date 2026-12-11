import unreal, collections
m = unreal.load_asset("/Game/StarFall/Meshes/Board/SM_Prancha_Vela")
vs=[]
for s in range(m.get_num_sections(0)):
    r = unreal.ProceduralMeshLibrary.get_section_from_static_mesh(m, 0, s)
    vs += [(p.x, p.y, p.z) for p in r[0]]
out=[f"n={len(vs)}"]
for lo,hi in ((-8,-2),(-2,2),(2,8),(8,14),(14,23)):
    c=[v for v in vs if lo<=v[0]<hi]
    h=collections.Counter((int(v[1]//15)*15, int(v[2]//15)*15) for v in c)
    out.append(f"x[{lo},{hi}) n={len(c)}")
    rows={}
    for (y,z),n in h.items(): rows.setdefault(z,[]).append((y,n))
    for z in sorted(rows, reverse=True):
        out.append(f"  z{z:4d}: " + " ".join(f"{y}:{n}" for y,n in sorted(rows[z])))
open(unreal.Paths.project_saved_dir()+"stick.txt","w").write("\n".join(out))

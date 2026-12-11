import unreal
m = unreal.load_asset("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Prancha/MESHY_Prancha.MESHY_Prancha")
vs = []
for s in range(m.get_num_sections(0)):
    r = unreal.ProceduralMeshLibrary.get_section_from_static_mesh(m, 0, s)
    vs += [(p.x, p.y, p.z) for p in r[0]]
out = [f"n={len(vs)} sections={m.get_num_sections(0)}"]
for z0 in range(0, 210, 10):
    c = [v for v in vs if z0 <= v[2] < z0 + 10]
    if not c: continue
    xs = sorted(v[0] for v in c); ys = sorted(v[1] for v in c)
    out.append(f"z{z0:3d}: n={len(c):4d} x[{xs[0]:6.1f},{xs[-1]:6.1f}] y[{ys[0]:6.1f},{ys[-1]:6.1f}] y10={ys[len(ys)//10]:6.1f} y90={ys[9*len(ys)//10]:6.1f}")
# deck top surface: highest z per (x,y) cell in the middle region
cells = {}
for v in vs:
    if v[2] > 60: continue
    k = (int(v[0]//20), int(v[1]//20))
    cells[k] = max(cells.get(k, -1), v[2])
out.append("deck top per 20cm cell (x along cols -80..80, y rows):")
for yy in range(8, -9, -1):
    out.append(f"y{yy*20:5d}: " + " ".join(f"{cells.get((xx,yy), -1):5.0f}" for xx in range(-4, 4)))
open(unreal.Paths.project_saved_dir() + "prancha.txt", "w").write("\n".join(out))

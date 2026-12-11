import unreal, collections
out = []
try:
    m = unreal.load_asset("/Game/StarFall/Meshes/UnityArt/Props/MESHY_Cais/MESHY_Cais.MESHY_Cais")
    r = unreal.ProceduralMeshLibrary.get_section_from_static_mesh(m, 0, 0)
    vs = [(p.x, p.y, p.z) for p in r[0]]
    out.append(f"n={len(vs)}")
    for band in (100, 200, 300):
        c = sorted(v[2] for v in vs if abs(v[1]) < band and abs(v[0]) < 1100)
        if c:
            out.append(f"|y|<{band}: n={len(c)} max={c[-1]:.0f} p99={c[int(len(c)*0.99)]:.0f} p95={c[int(len(c)*0.95)]:.0f} p90={c[int(len(c)*0.9)]:.0f}")
    h = collections.Counter(int(v[2] // 20) * 20 for v in vs if abs(v[1]) < 250)
    out.append("hist " + " ".join(f"{k}:{n}" for k, n in sorted(h.items())))
except Exception as e:
    out.append("ERR " + repr(e))
open(unreal.Paths.project_saved_dir() + "inspect_cais.txt", "w").write("\n".join(out))

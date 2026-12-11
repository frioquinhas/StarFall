import unreal
out = []
for name in ("MESHY_Nave", "MESHY_Prancha"):
    m = unreal.load_asset(f"/Game/StarFall/Meshes/UnityArt/Props/{name}/{name}.{name}")
    vs = []
    for s in range(m.get_num_sections(0)):
        r = unreal.ProceduralMeshLibrary.get_section_from_static_mesh(m, 0, s)
        vs += [(p.x, p.y, p.z) for p in r[0]]
    W = max(abs(v[0]) for v in vs)
    for thr in (0.25, 0.4, 0.55, 0.7):
        for side in (-1, 1):
            c = [v for v in vs if v[0] * side > thr * W]
            if not c: continue
            ymin = min(v[1] for v in c); ymax = max(v[1] for v in c)
            tail = [v for v in c if v[1] < ymin + 0.05 * (ymax - ymin)]
            n = len(tail)
            out.append(f"{name} |x|>{thr:.2f}W side{side}: y[{ymin:.0f},{ymax:.0f}] tail n={n} c=({sum(v[0] for v in tail)/n:.0f},{sum(v[1] for v in tail)/n:.0f},{sum(v[2] for v in tail)/n:.0f}) z[{min(v[2] for v in tail):.0f},{max(v[2] for v in tail):.0f}]")
open(unreal.Paths.project_saved_dir() + "inspect_pods.txt", "w").write("\n".join(out))

import unreal
out = []
for name in ("MESHY_NaveCaca", "MESHY_NaveCaca2", "MESHY_NaveHangar", "MESHY_GaleaoPorto", "MESHY_GaleaoVermelho"):
    try:
        m = unreal.load_asset(f"/Game/StarFall/Meshes/UnityArt/Props/{name}/{name}.{name}")
        if not m:
            out.append(f"{name}: missing"); continue
        vs = []
        for s in range(m.get_num_sections(0)):
            r = unreal.ProceduralMeshLibrary.get_section_from_static_mesh(m, 0, s)
            vs += [(p.x, p.y, p.z) for p in r[0]]
        xs = [v[0] for v in vs]; ys = [v[1] for v in vs]; zs = [v[2] for v in vs]
        bmin = (min(xs), min(ys), min(zs)); bmax = (max(xs), max(ys), max(zs))
        out.append(f"{name}: n={len(vs)} min={tuple(round(a,1) for a in bmin)} max={tuple(round(a,1) for a in bmax)}")
        L = bmax[1] - bmin[1]
        for frac in (0.03, 0.06, -0.03, -0.06):
            rear = [v for v in vs if v[1] < bmin[1] + frac * L] if frac > 0 else [v for v in vs if v[1] > bmax[1] + frac * L]
            for side, sel in (("L", lambda v: v[0] < 0), ("R", lambda v: v[0] >= 0)):
                c = [v for v in rear if sel(v)]
                if c:
                    n = len(c)
                    cx = sum(v[0] for v in c)/n; cy = sum(v[1] for v in c)/n; cz = sum(v[2] for v in c)/n
                    zr = (min(v[2] for v in c), max(v[2] for v in c)); xr = (min(v[0] for v in c), max(v[0] for v in c))
                    out.append(f"  rear{frac} {side}: n={n} c=({cx:.1f},{cy:.1f},{cz:.1f}) x[{xr[0]:.1f},{xr[1]:.1f}] z[{zr[0]:.1f},{zr[1]:.1f}]")
    except Exception as e:
        out.append(f"{name}: ERR {e!r}")
open(unreal.Paths.project_saved_dir() + "inspect_nozzles2.txt", "w").write("\n".join(out))

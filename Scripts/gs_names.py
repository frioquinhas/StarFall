import unreal
names = [n for n in dir(unreal) if n.startswith("GeometryScript_")]
out = []
for n in names:
    c = getattr(unreal, n)
    ms = [m for m in dir(c) if ("delete" in m or "create_new_static" in m or "num_triangle" in m or "triangle_count" in m)]
    if ms: out.append(n + ": " + ", ".join(ms))
open(unreal.Paths.project_saved_dir() + "gs.txt", "w").write("\n".join(out))

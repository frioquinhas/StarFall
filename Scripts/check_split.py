import unreal
out=[]
for n in ("SM_Prancha_Casco","SM_Prancha_Vela"):
    m = unreal.load_asset(f"/Game/StarFall/Meshes/Board/{n}")
    b = m.get_bounding_box()
    out.append(f"{n}: min={b.min} max={b.max} tris={m.get_num_triangles(0)}")
open(unreal.Paths.project_saved_dir()+"chk.txt","w").write("\n".join(out))

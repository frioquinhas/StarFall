// Small procedural mesh toolkit: spheres, cylinders, tori, tubes, curved sails, rings, extrusions.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Starfall.Gen
{
    public sealed class MeshBuilder
    {
        public readonly List<Vector3> V = new(); public readonly List<Vector3> N = new(); public readonly List<Vector2> UV = new(); public readonly List<int> I = new();

        public Mesh ToMesh(string name = "mesh", bool recalcNormals = false)
        {
            var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(V); m.SetUVs(0, UV); m.SetTriangles(I, 0);
            if (recalcNormals || N.Count != V.Count) m.RecalculateNormals(); else m.SetNormals(N);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        // grid of (cols+1)*(rows+1) vertices from a function, triangles wound for outward normals when f is CCW
        public void Grid(int cols, int rows, System.Func<float, float, Vector3> f, System.Func<float, float, Vector2> uv = null, bool flip = false)
        {
            int b = V.Count;
            for (int j = 0; j <= rows; j++) for (int i = 0; i <= cols; i++)
            {
                float u = i / (float)cols, v = j / (float)rows;
                V.Add(f(u, v)); UV.Add(uv != null ? uv(u, v) : new Vector2(u, v));
            }
            for (int j = 0; j < rows; j++) for (int i = 0; i < cols; i++)
            {
                int a = b + j * (cols + 1) + i, c = a + cols + 1;
                if (!flip) { I.Add(a); I.Add(c); I.Add(a + 1); I.Add(a + 1); I.Add(c); I.Add(c + 1); }
                else { I.Add(a); I.Add(a + 1); I.Add(c); I.Add(a + 1); I.Add(c + 1); I.Add(c); }
            }
        }
    }

    public static class MeshGen
    {
        public static Mesh Sphere(float r, int lon = 96, int lat = 64)
        {
            var b = new MeshBuilder();
            // u along longitude, v from south to north pole: matches the equirectangular planet maps
            b.Grid(lon, lat, (u, v) =>
            {
                float th = u * Mathf.PI * 2, ph = (v - .5f) * Mathf.PI;
                return new Vector3(Mathf.Cos(ph) * Mathf.Cos(th), Mathf.Sin(ph), Mathf.Cos(ph) * Mathf.Sin(th)) * r;
            });
            for (int k = 0; k < b.V.Count; k++) b.N.Add(b.V[k].normalized);
            return b.ToMesh("sphere");
        }

        public static Mesh Cylinder(float rTop, float rBottom, float h, int seg = 12, bool caps = true)
        {
            var b = new MeshBuilder();
            b.Grid(seg, 1, (u, v) => { float a = u * Mathf.PI * 2, r = Mathf.Lerp(rBottom, rTop, v); return new Vector3(Mathf.Cos(a) * r, (v - .5f) * h, Mathf.Sin(a) * r); });
            if (caps) { Cap(b, rTop, h / 2, seg, true); Cap(b, rBottom, -h / 2, seg, false); }
            return b.ToMesh("cylinder", true);
        }
        static void Cap(MeshBuilder b, float r, float y, int seg, bool up)
        {
            if (r <= 0) return;
            int c = b.V.Count; b.V.Add(new Vector3(0, y, 0)); b.UV.Add(new Vector2(.5f, .5f));
            for (int i = 0; i <= seg; i++) { float a = i / (float)seg * Mathf.PI * 2; b.V.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r)); b.UV.Add(new Vector2(Mathf.Cos(a) * .5f + .5f, Mathf.Sin(a) * .5f + .5f)); }
            for (int i = 0; i < seg; i++) { if (up) { b.I.Add(c); b.I.Add(c + i + 2); b.I.Add(c + i + 1); } else { b.I.Add(c); b.I.Add(c + i + 1); b.I.Add(c + i + 2); } }
        }

        public static Mesh Box(Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var m = Object.Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
            Object.Destroy(go);
            var v = m.vertices; for (int i = 0; i < v.Length; i++) v[i] = Vector3.Scale(v[i], size);
            m.vertices = v; m.RecalculateBounds(); m.RecalculateTangents();
            return m;
        }

        // torus arc in the XY plane, from angle 0 to arc
        public static Mesh TorusArc(float R, float tube, int radial, int tubular, float arc)
        {
            var b = new MeshBuilder();
            b.Grid(tubular, radial, (u, v) =>
            {
                float a = u * arc, t = v * Mathf.PI * 2;
                var c = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                return c * (R + tube * Mathf.Cos(t)) + new Vector3(0, 0, tube * Mathf.Sin(t));
            }, null, true);
            return b.ToMesh("torus", true);
        }

        public static Mesh Tube(IList<Vector3> pts, float r, int seg = 6)
        {
            var b = new MeshBuilder();
            int n = pts.Count;
            b.Grid(n - 1, seg, (u, v) =>
            {
                int i = Mathf.Clamp(Mathf.RoundToInt(u * (n - 1)), 0, n - 1);
                var t = (pts[Mathf.Min(n - 1, i + 1)] - pts[Mathf.Max(0, i - 1)]).normalized;
                var nrm = Vector3.Cross(t, Vector3.up); if (nrm.sqrMagnitude < 1e-4f) nrm = Vector3.Cross(t, Vector3.right); nrm.Normalize();
                var bin = Vector3.Cross(t, nrm);
                float a = v * Mathf.PI * 2;
                return pts[i] + (nrm * Mathf.Cos(a) + bin * Mathf.Sin(a)) * r;
            });
            // the grid winds inward for this parametrisation (the inside face showed, so rails and struts read black):
            // flip every triangle so the outside faces out
            for (int k = 0; k < b.I.Count; k += 3) (b.I[k + 1], b.I[k + 2]) = (b.I[k + 2], b.I[k + 1]);
            return b.ToMesh("tube", true);
        }

        // billowing sail: w x h, bellied toward -Z (forward)
        public static Mesh Sail(float w, float h, float belly)
        {
            var b = new MeshBuilder();
            b.Grid(10, 6, (u, v) => { float x = u * 2 - 1, y = v * 2 - 1; return new Vector3(x * w / 2, y * h / 2, -belly * (1 - x * x) * (1 - .4f * y * y)); });
            // double sided: add back faces
            int count = b.V.Count, tris = b.I.Count;
            for (int k = 0; k < count; k++) { b.V.Add(b.V[k]); b.UV.Add(b.UV[k]); }
            for (int k = 0; k < tris; k += 3) { b.I.Add(b.I[k] + count); b.I.Add(b.I[k + 2] + count); b.I.Add(b.I[k + 1] + count); }
            return b.ToMesh("sail", true);
        }

        // flat ring in XZ with U running from inner to outer edge
        public static Mesh Ring(float inner, float outer, int seg = 160)
        {
            var b = new MeshBuilder();
            b.Grid(seg, 1, (u, v) => { float a = u * Mathf.PI * 2, r = Mathf.Lerp(inner, outer, v); return new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r); }, (u, v) => new Vector2(v, u));
            int count = b.V.Count, tris = b.I.Count;
            for (int k = 0; k < count; k++) { b.V.Add(b.V[k]); b.UV.Add(b.UV[k]); }
            for (int k = 0; k < tris; k += 3) { b.I.Add(b.I[k] + count); b.I.Add(b.I[k + 2] + count); b.I.Add(b.I[k + 1] + count); }
            return b.ToMesh("ring", true);
        }

        // extrude a convex-ish 2D outline (in its XY plane) by depth along Z, fan-triangulated from the centroid
        public static Mesh Extrude(IList<Vector2> outline, float depth)
        {
            var b = new MeshBuilder();
            Vector2 c = Vector2.zero; foreach (var p in outline) c += p; c /= outline.Count;
            int n = outline.Count;
            for (int side = 0; side < 2; side++)
            {
                float z = side == 0 ? -depth / 2 : depth / 2;
                int baseI = b.V.Count; b.V.Add(new Vector3(c.x, c.y, z)); b.UV.Add(Vector2.one * .5f);
                for (int i = 0; i < n; i++) { b.V.Add(new Vector3(outline[i].x, outline[i].y, z)); b.UV.Add(outline[i] * .1f); }
                for (int i = 0; i < n; i++)
                {
                    int a = baseI + 1 + i, d = baseI + 1 + (i + 1) % n;
                    if (side == 0) { b.I.Add(baseI); b.I.Add(d); b.I.Add(a); } else { b.I.Add(baseI); b.I.Add(a); b.I.Add(d); }
                }
            }
            for (int i = 0; i < n; i++)
            {
                var p0 = outline[i]; var p1 = outline[(i + 1) % n]; int s = b.V.Count;
                b.V.Add(new Vector3(p0.x, p0.y, -depth / 2)); b.V.Add(new Vector3(p1.x, p1.y, -depth / 2)); b.V.Add(new Vector3(p0.x, p0.y, depth / 2)); b.V.Add(new Vector3(p1.x, p1.y, depth / 2));
                for (int k = 0; k < 4; k++) b.UV.Add(Vector2.zero);
                b.I.Add(s); b.I.Add(s + 1); b.I.Add(s + 2); b.I.Add(s + 1); b.I.Add(s + 3); b.I.Add(s + 2);
            }
            return b.ToMesh("extrude", true);
        }

        public static Mesh Quad(float size = 1)
        {
            var b = new MeshBuilder();
            b.Grid(1, 1, (u, v) => new Vector3((u - .5f) * size, (v - .5f) * size, 0), null, true);
            return b.ToMesh("quad", true);
        }
    }
}

// Ground cover around the pirate on planets: trees, giant mushrooms, coral fans, cacti, ice spikes,
// lava pillars, boulders, grass and glowing bulbs, all from the planet type and a deterministic grid,
// drawn with GPU instancing. Positions are planet-local so a floating origin does not disturb them.
// Tree trunks and big rocks are solid for walkers. Clients only (nothing here exists on a dedicated server).
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using Starfall.Net;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public static class Flora
    {
        sealed class Kind { public Mesh Mesh; public Material Mat, Mat2; public float Density, MinS, MaxS, Range, Solid; public bool Upright = true, Tilt; public float Sink; }
        sealed class Batch { public Kind K; public readonly List<Matrix4x4> Local = new(); public Matrix4x4[] World = new Matrix4x4[0]; }

        static readonly Dictionary<PlanetType, List<Kind>> kinds = new();
        static readonly List<Batch> batches = new();
        static readonly List<(Vector3 local, float r)> solids = new();
        static Body body; static Vector3 builtAt; static float refreshAt;
        static readonly List<Poi> poiScratch = new();
        const float Cell = 8f;

        public static IReadOnlyList<(Vector3 local, float r)> Solids => solids;
        public static Body SolidsBody => body;

        static List<Kind> KindsFor(PlanetType t)
        {
            if (kinds.TryGetValue(t, out var list)) return list;
            list = new List<Kind>();
            var stone = ExploreArt.Stone(t);
            var bark = ExploreArt.Plain(new Color(.28f, .19f, .13f), .2f);
            Material Leaf(Color c) { var m = ExploreArt.Plain(c, .25f); m.enableInstancing = true; return m; }
            Material Inst(Material m) { var c = new Material(m); c.enableInstancing = true; return c; }
            void K(Mesh m, Material mat, float density, float minS, float maxS, float range, float solid = 0, bool tilt = false, float sink = .1f, Material top = null)
                => list.Add(new Kind { Mesh = m, Mat = Inst(mat), Mat2 = top ? Inst(top) : null, Density = density, MinS = minS, MaxS = maxS, Range = range, Solid = solid, Tilt = tilt, Sink = sink });
            var stalkMat = ExploreArt.Plain(new Color(.85f, .8f, .72f), .3f);

            K(ExploreArt.Rock(11, .4f), stone, .004f, .6f, 2.2f, 380, .45f);
            K(ExploreArt.Rock(12, .25f), stone, .02f, .15f, .5f, 90);
            switch (t)
            {
                case PlanetType.Verdejante:
                    K(Tree(1, false), bark, .0035f, 5f, 10f, 420, .04f, false, .1f, Leaf(new Color(.2f, .38f, .14f)));
                    K(Tree(2, true), bark, .0015f, 6f, 12f, 420, .04f, false, .1f, Leaf(new Color(.16f, .3f, .14f)));
                    K(Grass(1), Leaf(new Color(.3f, .5f, .18f)), .45f, .5f, 1.1f, 55, 0, true);
                    K(Bulbs(), ExploreArt.Glowing(new Color(1f, .9f, .5f), new Color(1f, .8f, .3f), 1.2f), .01f, .4f, .9f, 110);
                    break;
                case PlanetType.Oceanico:
                    K(Tree(3, false), bark, .002f, 4f, 8f, 400, .04f, false, .1f, Leaf(new Color(.16f, .42f, .32f)));
                    K(Grass(2), Leaf(new Color(.2f, .48f, .38f)), .35f, .6f, 1.4f, 55, 0, true);
                    K(Fan(), ExploreArt.Glowing(new Color(.1f, .42f, .48f), new Color(.2f, .9f, 1f), .2f), .004f, .8f, 2.2f, 160, 0, true);
                    break;
                case PlanetType.Exotico:
                    K(Mushroom(1), stalkMat, .003f, 4f, 11f, 420, .08f, false, .1f, ExploreArt.Glowing(new Color(.75f, .45f, .9f), new Color(.6f, .3f, 1f), .35f));
                    K(Fan(), ExploreArt.Glowing(new Color(.68f, .24f, .52f), new Color(1f, .4f, .8f), .28f), .014f, .6f, 2f, 160, 0, true);
                    K(Grass(3), Leaf(new Color(.55f, .35f, .7f)), .3f, .5f, 1.2f, 55, 0, true);
                    K(Bulbs(), ExploreArt.Glowing(new Color(.5f, 1f, .9f), new Color(.3f, 1f, .85f), 1.5f), .03f, .3f, .8f, 120);
                    break;
                case PlanetType.Desertico:
                    K(Cactus(), Leaf(new Color(.38f, .5f, .28f)), .0025f, 2f, 5f, 380, .14f);
                    K(ExploreArt.Rock(13, .55f), stone, .003f, 3f, 8f, 450, .4f, false, .3f);   // wind-carved stacks
                    K(Grass(4), Leaf(new Color(.66f, .58f, .36f)), .08f, .4f, .8f, 50, 0, true);
                    break;
                case PlanetType.Gelado:
                    K(Spike(), ExploreArt.Glowing(new Color(.75f, .9f, 1f), new Color(.4f, .75f, 1f), .25f), .006f, 1.5f, 6f, 420, .15f, true);
                    K(Tree(4, true), bark, .0012f, 5f, 9f, 400, .04f, false, .1f, Leaf(new Color(.18f, .28f, .26f)));
                    break;
                case PlanetType.Vulcanico:
                    K(ExploreArt.Rock(14, .6f), ExploreArt.Glowing(new Color(.15f, .12f, .12f), new Color(1f, .35f, .08f), .25f), .005f, 2f, 6f, 420, .4f, false, .3f);
                    K(Spike(), ExploreArt.Plain(new Color(.1f, .09f, .09f), .5f), .006f, 1.5f, 4f, 300, .15f, true);
                    K(Bulbs(), ExploreArt.Glowing(new Color(1f, .5f, .2f), new Color(1f, .4f, .1f), 2f), .01f, .3f, .7f, 110);
                    break;
                default:   // barren rock
                    K(ExploreArt.Rock(15, .5f), stone, .006f, 1.5f, 5f, 420, .45f);
                    break;
            }
            kinds[t] = list;
            return list;
        }

        // ---------------- meshes ----------------
        static Mesh Combine(params (Mesh m, Matrix4x4 t)[] parts)
        {
            var ci = new CombineInstance[parts.Length];
            for (int i = 0; i < parts.Length; i++) ci[i] = new CombineInstance { mesh = parts[i].m, transform = parts[i].t };
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; mesh.CombineMeshes(ci, true, true);
            mesh.RecalculateBounds(); return mesh;
        }
        /// <summary>One mesh, two submeshes: 0 drawn with the kind's material, 1 with its top material.</summary>
        static Mesh TwoPart(Mesh a, Mesh b)
        {
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(new[] { new CombineInstance { mesh = a, transform = Matrix4x4.identity }, new CombineInstance { mesh = b, transform = Matrix4x4.identity } }, false, true);
            mesh.RecalculateBounds(); return mesh;
        }
        static Matrix4x4 M(Vector3 p, Vector3 e, Vector3 s) => Matrix4x4.TRS(p, Quaternion.Euler(e), s);

        /// <summary>Unit-height tree: a gently bent trunk and a crown of lumpy blobs (or a tall cone for conifers).</summary>
        static Mesh Tree(int v, bool conifer)
        {
            var r = new Rng((uint)v * 97 + 1);
            var pts = new List<Vector3>(); float lean = r.Range(-.08f, .08f);
            for (int i = 0; i <= 6; i++) { float y = i / 6f * .6f; pts.Add(new Vector3(Mathf.Sin(y * 3) * lean, y, 0)); }
            var trunk = MeshGen.Tube(pts, .035f, 7);
            var parts = new List<(Mesh, Matrix4x4)>();
            if (conifer)
                for (int i = 0; i < 4; i++) parts.Add((MeshGen.Cylinder(.01f, .26f - i * .05f, .28f, 9), M(new Vector3(0, .38f + i * .16f, 0), Vector3.zero, Vector3.one)));
            else
                // a soft dome of overlapping leaf clumps: a big core, then smaller clumps around and on top
                for (int i = 0; i < 11; i++)
                {
                    float a = i * 2.4f + r.Range(-.3f, .3f), rad = i == 0 ? 0 : r.Range(.12f, .24f), y = i == 0 ? .7f : .62f + r.Range(0, .2f) + (.24f - rad) * .5f;
                    float s = i == 0 ? .42f : r.Range(.2f, .3f);
                    parts.Add((ExploreArt.Rock(20 + v * 11 + i, .12f), M(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad), new Vector3(r.Range(-20, 20), r.Range(0, 360), 0), new Vector3(s, s * .8f, s))));
                }
            return TwoPart(trunk, Combine(parts.ToArray()));
        }

        static Mesh Mushroom(int v)
        {
            var stalk = MeshGen.Cylinder(.05f, .08f, .7f, 10);
            var cap = MeshGen.Sphere(.5f, 18, 10);
            var vv = cap.vertices; for (int i = 0; i < vv.Length; i++) { var p = vv[i]; vv[i] = new Vector3(p.x * .8f, p.y > 0 ? p.y * .45f : p.y * .08f, p.z * .8f); }
            cap.vertices = vv; cap.RecalculateNormals();
            return TwoPart(Combine((stalk, M(new Vector3(0, .35f, 0), Vector3.zero, Vector3.one))), Combine((cap, M(new Vector3(0, .7f, 0), Vector3.zero, Vector3.one))));
        }

        static Mesh Cactus()
        {
            var col = MeshGen.Cylinder(.12f, .14f, 1f, 10);
            return Combine((col, M(new Vector3(0, .5f, 0), Vector3.zero, Vector3.one)),
                           (col, M(new Vector3(.2f, .55f, 0), new Vector3(0, 0, -15), new Vector3(.7f, .35f, .7f))),
                           (col, M(new Vector3(-.18f, .45f, 0), new Vector3(0, 0, 20), new Vector3(.6f, .3f, .6f))));
        }

        static Mesh Spike() => Combine((MeshGen.Cylinder(.0f, .18f, 1f, 6), M(new Vector3(0, .5f, 0), Vector3.zero, Vector3.one)),
                                       (MeshGen.Cylinder(.0f, .1f, .6f, 6), M(new Vector3(.15f, .3f, .05f), new Vector3(0, 0, -20), Vector3.one)));

        static Mesh Fan()
        {
            // three cupped, ruffle-edged fans of different heights growing from one foot, double-sided
            var parts = new List<(Mesh, Matrix4x4)>();
            for (int f = 0; f < 3; f++)
            {
                var b = new MeshBuilder(); float hgt = 1f - f * .2f, ph = f * 1.7f;
                b.Grid(16, 8, (u, v) =>
                {
                    float a = (u - .5f) * 2.4f, ruffle = 1 + .12f * Mathf.Sin(u * Mathf.PI * 9 + ph) * v;
                    float rr = Mathf.Pow(v, .8f) * .5f * ruffle;
                    return new Vector3(Mathf.Sin(a) * rr, v * .9f * hgt + Mathf.Cos(a) * .05f, -Mathf.Cos(a) * rr * .35f + Mathf.Sin(u * 14 + ph) * .025f * v);
                });
                int count = b.V.Count, tris = b.I.Count;
                for (int k = 0; k < count; k++) { b.V.Add(b.V[k]); b.UV.Add(b.UV[k]); }
                for (int k = 0; k < tris; k += 3) { b.I.Add(b.I[k] + count); b.I.Add(b.I[k + 2] + count); b.I.Add(b.I[k + 1] + count); }
                parts.Add((b.ToMesh("fan", true), M(new Vector3((f - 1) * .08f, 0, f * .05f), new Vector3(f == 1 ? -8 : 10, f * 55 - 50, (f - 1) * 14), Vector3.one)));
            }
            return Combine(parts.ToArray());
        }

        static Mesh Grass(int v)
        {
            // a tuft of curved blades, each a thin double-sided strip
            var r = new Rng((uint)v * 31 + 7); var b = new MeshBuilder();
            for (int i = 0; i < 9; i++)
            {
                float a = r.Range(0, Mathf.PI * 2), lean = r.Range(.1f, .45f), h = r.Range(.5f, 1f), w = .035f;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); var side = new Vector3(-dir.z, 0, dir.x); var off = dir * r.Range(0, .15f);
                b.Grid(1, 4, (u, t) => off + side * (u - .5f) * w * (1 - t) + dir * lean * t * t + Vector3.up * h * t);
                int n0 = b.V.Count - 10, tri0 = b.I.Count - 24;
                for (int k = 0; k < 10; k++) { b.V.Add(b.V[n0 + k]); b.UV.Add(b.UV[n0 + k]); }
                for (int k = 0; k < 24; k += 3) { b.I.Add(b.I[tri0 + k] + 10); b.I.Add(b.I[tri0 + k + 2] + 10); b.I.Add(b.I[tri0 + k + 1] + 10); }
            }
            return b.ToMesh("grass", true);
        }

        static Mesh Bulbs()
        {
            var s = MeshGen.Sphere(.12f, 10, 7); var stem = MeshGen.Cylinder(.012f, .02f, .5f, 5);
            return Combine((stem, M(new Vector3(0, .25f, 0), Vector3.zero, Vector3.one)), (s, M(new Vector3(0, .52f, 0), Vector3.zero, Vector3.one)),
                           (stem, M(new Vector3(.08f, .18f, .03f), new Vector3(0, 0, -18), new Vector3(1, .7f, 1))), (s, M(new Vector3(.14f, .36f, .03f), Vector3.zero, Vector3.one * .7f)));
        }

        // ---------------- placement ----------------
        public static void Tick(PirateNet me)
        {
            var U = Universe.Instance; if (U == null || !U.Ready || me == null) { Clear(); return; }
            var b = U.Nearest(me.transform.position, out float surf);
            bool on = b?.Planet != null && CreatureGen.Landable(b.Planet) && surf < 1500;
            if (!on) { Clear(); return; }
            var local = b.T.InverseTransformPoint(me.transform.position);
            if (b != body || (local - builtAt).sqrMagnitude > 24 * 24 || Time.time > refreshAt) Build(b, local, U.Sys.Seed);
            Draw();
        }

        public static void Clear() { batches.Clear(); solids.Clear(); body = null; }

        static void Build(Body b, Vector3 local, string seed)
        {
            body = b; builtAt = local; refreshAt = Time.time + 20f;
            batches.Clear(); solids.Clear();
            var list = KindsFor(b.Planet.Type);
            foreach (var k in list) batches.Add(new Batch { K = k });
            float maxRange = 0; foreach (var k in list) maxRange = Mathf.Max(maxRange, k.Range);
            PoiCache.Around(b, local, maxRange, poiScratch);
            var poiCentres = new List<(Vector3, float)>();
            foreach (var p in poiScratch) poiCentres.Add((SurfaceQuery.PoiPoint(b, p, Vector3.zero), p.Radius + 4));

            // a fine cube-sphere grid fixed to the planet, so every cell always grows the same plants
            float R = b.Radius; int nFine = Mathf.Max(1, Mathf.CeilToInt(Mathf.PI * .5f * R / Cell));
            var up = local.normalized; var fr = PoiGen.Frame(up, 0); var east = fr * Vector3.right; var north = fr * Vector3.forward;
            var cells = new HashSet<CellKey>(); int steps = Mathf.CeilToInt(maxRange / (Cell * .5f));
            for (int gx = -steps; gx <= steps; gx++)
                for (int gy = -steps; gy <= steps; gy++)
                {
                    if (gx * gx + gy * gy > steps * steps) continue;
                    cells.Add(PoiGen.CellOf((up * R + (east * gx + north * gy) * (Cell * .5f)).normalized, nFine));
                }
            var ground = SurfaceQuery.Ground(b, local);
            bool sea = PlanetTerrain.Has(b);
            foreach (var cell in cells)
            {
                var rng = new Rng(Rng.Hash($"{seed}/{b.Planet.Index}/{cell}"));
                float s0 = (cell.I + .5f) / nFine * 2 - 1, t0 = (cell.J + .5f) / nFine * 2 - 1;
                float dist = Vector3.Distance(PoiGen.FaceDir(cell.Face, s0, t0) * R, ground);
                for (int ki = 0; ki < list.Count; ki++)
                {
                    var k = list[ki];
                    float expected = k.Density * Cell * Cell;
                    int n = (int)expected + (rng.Next() < expected - (int)expected ? 1 : 0);
                    for (int i = 0; i < n; i++)
                    {
                        float su = (cell.I + rng.Next()) / nFine * 2 - 1, tv = (cell.J + rng.Next()) / nFine * 2 - 1;
                        float sc = Mathf.Lerp(k.MinS, k.MaxS, Mathf.Pow(rng.Next(), 2));
                        float yaw = rng.Range(0, 360), tx = k.Tilt ? rng.Range(-12, 12) : rng.Range(-3, 3);
                        if (dist > k.Range) continue;
                        var d = PoiGen.FaceDir(cell.Face, su, tv); var g = SurfaceQuery.Ground(b, d);
                        if (sea && g.sqrMagnitude <= (R + .05f) * (R + .05f)) continue;   // open sea: no trees or grass on the water
                        bool blocked = false; foreach (var (c, rr) in poiCentres) if ((c - g).sqrMagnitude < rr * rr) { blocked = true; break; }
                        if (blocked) continue;
                        var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(north, d).normalized, d) * Quaternion.Euler(tx, yaw, 0);
                        batches[ki].Local.Add(Matrix4x4.TRS(g - d * (k.Sink * sc), rot, Vector3.one * sc));
                        if (k.Solid > 0 && dist < 120) solids.Add((g, k.Solid * sc));
                    }
                }
            }
            foreach (var bt in batches) bt.World = new Matrix4x4[bt.Local.Count];
        }

        static void Draw()
        {
            if (body == null) return;
            var l2w = body.T.localToWorldMatrix;
            foreach (var bt in batches)
            {
                int n = bt.Local.Count; if (n == 0) continue;
                for (int i = 0; i < n; i++) bt.World[i] = l2w * bt.Local[i];
                for (int sub = 0; sub < bt.K.Mesh.subMeshCount; sub++)
                {
                    var mat = sub == 1 && bt.K.Mat2 ? bt.K.Mat2 : bt.K.Mat;
                    var rp = new RenderParams(mat) { shadowCastingMode = bt.K.Range > 100 ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true };
                    for (int s = 0; s < n; s += 1023) Graphics.RenderMeshInstanced(rp, bt.K.Mesh, sub, bt.World, Mathf.Min(1023, n - s), s);
                }
            }
        }
    }
}

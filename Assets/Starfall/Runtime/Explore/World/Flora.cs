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
        sealed class Kind { public Mesh Mesh, Far; public Material Mat, Mat2; public float Density, MinS, MaxS, Range, Solid, LodDist = 1e9f; public bool Upright = true, Tilt; public float Sink; }
        sealed class Batch { public Kind K; public readonly List<Matrix4x4> Local = new(), LocalFar = new(); public Matrix4x4[] World = new Matrix4x4[0], WorldFar = new Matrix4x4[0]; }

        static readonly Dictionary<PlanetType, List<Kind>> kinds = new();
        static readonly List<Batch> batches = new();
        static readonly List<(Vector3 local, float r)> solids = new();
        static Body body; static Vector3 builtAt; static float refreshAt;
        static readonly List<Poi> poiScratch = new();
        // sun shafts between the trees: ground spots (planet-local) and a per-frame matrix buffer
        static readonly List<(Vector3 g, float w, float len)> shaftSpots = new();
        static Mesh shaftMesh; static Material shaftMat; static Transform shaftRoot; static readonly List<Transform> shaftObjs = new();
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
            var warmBark = Mats.Lit(new Color(.5f, .35f, .22f), .12f, 0); Mats.SetEmissive(warmBark, new Color(.5f, .34f, .2f) * .07f);   // the after6 look: plain warm bark with a faint self-light   // faint self-light: stylized bark never goes pitch black under its own crown
            // a near mesh plus a cheap far mesh swapped in past lodDist
            void KL(Mesh near, Mesh far, float lodDist, Material mat, float density, float minS, float maxS, float range, float solid, Material top)
            { K(near, mat, density, minS, maxS, range, solid, false, .1f, top); var last = list[list.Count - 1]; last.Far = far; last.LodDist = lodDist; }

            K(ExploreArt.Rock(11, .4f), stone, .004f, .6f, 2.2f, 380, .45f);
            K(ExploreArt.Rock(12, .25f), stone, .02f, .15f, .5f, 90);
            switch (t)
            {
                case PlanetType.Verdejante:
                {
                    // the painterly forest: big leaf-card broadleaves and pines, shrubs, ferns, flowers, red toadstools, thick grass
                    var leafA = ExploreArt.Foliage(new Color(.36f, .62f, .2f), ExploreArt.Leaf.Cluster);
                    var leafB = ExploreArt.Foliage(new Color(.26f, .52f, .18f), ExploreArt.Leaf.Cluster);
                    var needles = ExploreArt.Foliage(new Color(.18f, .4f, .2f), ExploreArt.Leaf.Needles);
                    KL(BroadTree(1, false), BroadTree(1, true), 110, warmBark, .0032f, 9f, 17f, 450, .05f, leafA);
                    KL(BroadTree(2, false), BroadTree(2, true), 110, warmBark, .0026f, 7f, 14f, 450, .05f, leafB);
                    KL(PineTree(1, false), PineTree(1, true), 110, warmBark, .0035f, 9f, 18f, 450, .035f, needles);
                    K(Bush(1), ExploreArt.Foliage(new Color(.3f, .55f, .2f), ExploreArt.Leaf.Cluster), .02f, .8f, 2f, 140, 0, false, .15f);
                    K(Fern(1), ExploreArt.Foliage(new Color(.3f, .56f, .18f), ExploreArt.Leaf.Frond), .05f, .7f, 1.6f, 70, 0, true, .05f);
                    K(Flowers(1), ExploreArt.Foliage(Color.white, ExploreArt.Leaf.Flower, new Color(1f, .55f, .7f)), .015f, .6f, 1.1f, 60, 0, true, 0);
                    K(Flowers(2), ExploreArt.Foliage(Color.white, ExploreArt.Leaf.Flower, new Color(1f, .85f, .3f)), .015f, .6f, 1.1f, 60, 0, true, 0);
                    K(Mushroom(2), stalkMat, .004f, .25f, .6f, 60, 0, false, .05f, ExploreArt.Plain(new Color(.8f, .12f, .08f), .45f));
                    K(Grass(1), Leaf(new Color(.38f, .6f, .2f)), .5f, .5f, 1.2f, 60, 0, true);
                    // concept-art accents (Gemini review vs g5): a few crimson broadleaves and tufts of golden grass
                    KL(BroadTree(5, false), BroadTree(5, true), 110, warmBark, .0012f, 7f, 13f, 450, .05f, ExploreArt.Foliage(new Color(.78f, .24f, .14f), ExploreArt.Leaf.Cluster));
                    K(Grass(5), Leaf(new Color(.74f, .62f, .26f)), .22f, .5f, 1.3f, 60, 0, true);
                    K(Bulbs(), ExploreArt.Glowing(new Color(1f, .9f, .5f), new Color(1f, .8f, .3f), 1.2f), .004f, .4f, .9f, 110);
                    break;
                }
                case PlanetType.Oceanico:
                    // tropical island forest: broadleaves, shrubs, ferns, flowers, lush grass
                    KL(BroadTree(3, false), BroadTree(3, true), 110, warmBark, .0035f, 7f, 14f, 420, .05f, ExploreArt.Foliage(new Color(.3f, .62f, .3f), ExploreArt.Leaf.Cluster));
                    KL(BroadTree(4, false), BroadTree(4, true), 110, warmBark, .002f, 9f, 16f, 420, .05f, ExploreArt.Foliage(new Color(.4f, .66f, .22f), ExploreArt.Leaf.Cluster));
                    K(Bush(2), ExploreArt.Foliage(new Color(.32f, .6f, .28f), ExploreArt.Leaf.Cluster), .018f, .8f, 2f, 140, 0, false, .15f);
                    K(Fern(2), ExploreArt.Foliage(new Color(.3f, .6f, .3f), ExploreArt.Leaf.Frond), .045f, .8f, 1.8f, 70, 0, true, .05f);
                    K(Flowers(3), ExploreArt.Foliage(Color.white, ExploreArt.Leaf.Flower, new Color(1f, .5f, .35f)), .015f, .6f, 1.1f, 60, 0, true, 0);
                    K(Flowers(4), ExploreArt.Foliage(Color.white, ExploreArt.Leaf.Flower, new Color(1f, .9f, .4f)), .01f, .6f, 1.1f, 60, 0, true, 0);
                    K(Mushroom(2), stalkMat, .003f, .25f, .6f, 60, 0, false, .05f, ExploreArt.Plain(new Color(.8f, .12f, .08f), .45f));
                    K(Grass(2), Leaf(new Color(.36f, .6f, .26f)), .45f, .6f, 1.4f, 60, 0, true);
                    KL(BroadTree(6, false), BroadTree(6, true), 110, warmBark, .0009f, 7f, 12f, 420, .05f, ExploreArt.Foliage(new Color(.8f, .3f, .16f), ExploreArt.Leaf.Cluster));
                    K(Grass(6), Leaf(new Color(.72f, .62f, .28f)), .18f, .5f, 1.3f, 60, 0, true);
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
                    KL(PineTree(2, false), PineTree(2, true), 110, warmBark, .0025f, 7f, 14f, 420, .035f, ExploreArt.Foliage(new Color(.3f, .42f, .4f), ExploreArt.Leaf.Needles));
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

        // ---------------- stylized foliage from leaf cards ----------------
        /// <summary>Adds one leaf card centred at c, facing roughly 'face', with vertex normals bent outward from 'from' (soft, painterly crown shading).</summary>
        static void Card(MeshBuilder b, Vector3 c, Vector3 face, float w, float h, float spin, Vector3 from, float droop = 0)
        {
            face = face.normalized;
            var side = Vector3.Cross(Mathf.Abs(face.y) > .95f ? Vector3.forward : Vector3.up, face).normalized;
            var up = Vector3.Cross(face, side);
            var q = Quaternion.AngleAxis(spin, face); side = q * side; up = q * up;
            up = (up - face * droop).normalized;
            int i0 = b.V.Count;
            var p = new[] { c - side * w * .5f - up * h * .5f, c + side * w * .5f - up * h * .5f, c + side * w * .5f + up * h * .5f, c - side * w * .5f + up * h * .5f };
            var uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            for (int k = 0; k < 4; k++) { b.V.Add(p[k]); b.UV.Add(uv[k]); b.N.Add(((p[k] - from).normalized + Vector3.up * .7f).normalized); }
            b.I.Add(i0); b.I.Add(i0 + 2); b.I.Add(i0 + 1); b.I.Add(i0); b.I.Add(i0 + 3); b.I.Add(i0 + 2);
        }

        /// <summary>A crown of leaf cards spread over a few overlapping blobs.</summary>
        static Mesh CardCrown((Vector3 c, float r)[] blobs, int perBlob, float size, uint seed)
        {
            var r = new Rng(seed); var b = new MeshBuilder();
            foreach (var (c, rad) in blobs)
                for (int i = 0; i < perBlob; i++)
                {
                    var d = Random3(r); if (d.y < -.55f) d.y = -d.y * .5f;   // fewer cards underneath
                    float depth = Mathf.Lerp(.35f, .92f, Mathf.Sqrt(r.Next())), cs = size * Mathf.Lerp(1.2f, .8f, depth);   // inner cards bigger, rim cards smaller
                    var at = c + d.normalized * rad * depth;
                    Card(b, at, (d.normalized + r.Range(-.4f, .4f) * Vector3.up).normalized, cs * r.Range(.85f, 1.15f), cs * r.Range(.85f, 1.15f), r.Range(0, 360), c);
                }
            return b.ToMesh("crown");
        }

        static Vector3 Random3(Rng r) { Vector3 v; do v = new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)); while (v.sqrMagnitude > 1 || v.sqrMagnitude < .01f); return v; }

        /// <summary>Big stylized broadleaf: a flared, slightly twisting trunk with two limbs, and a billowing crown of leaf cards.</summary>
        static Mesh BroadTree(int v, bool far)
        {
            var r = new Rng((uint)v * 131 + 7);
            var pts = new List<Vector3>(); float lean = r.Range(-.06f, .06f);
            for (int i = 0; i <= 8; i++) { float y = i / 8f * .62f; pts.Add(new Vector3(Mathf.Sin(y * 4) * lean, y, Mathf.Cos(y * 3) * lean * .5f)); }
            var trunk = Bark(pts, .055f, .036f, 10, true);
            var parts = new List<(Mesh, Matrix4x4)> { (trunk, Matrix4x4.identity) };
            var blobs = new List<(Vector3, float)> { (new Vector3(0, .78f, 0), .27f) };
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.3f + r.Range(-.3f, .3f), rr = r.Range(.18f, .3f);
                var c = new Vector3(Mathf.Cos(a) * rr, r.Range(.6f, .9f), Mathf.Sin(a) * rr);
                blobs.Add((c, r.Range(.16f, .22f)));
                if (i < 2)
                {
                    var limb = Bark(new List<Vector3> { new Vector3(0, .45f, 0), Vector3.Lerp(new Vector3(0, .45f, 0), c, .5f) + Vector3.up * .05f, c }, .026f, .012f, 6, false);
                    parts.Add((limb, Matrix4x4.identity));
                }
            }
            var crown = far ? CardCrown(blobs.ToArray(), 7, .3f, (uint)v + 50) : CardCrown(blobs.ToArray(), 30, .17f, (uint)v + 50);
            return TwoPart(Combine(parts.ToArray()), crown);
        }

        /// <summary>Tapering bark tube along a path with outward winding and radial normals (MeshGen.Tube rendered its inside, so trunks read black).</summary>
        static Mesh Bark(List<Vector3> path, float r0, float r1, int seg, bool flare)
        {
            var b = new MeshBuilder(); int n = path.Count;
            for (int k = 0; k < n; k++)
            {
                var t = (path[Mathf.Min(n - 1, k + 1)] - path[Mathf.Max(0, k - 1)]).normalized;
                var ax = Vector3.Cross(t, Mathf.Abs(t.y) > .9f ? Vector3.forward : Vector3.up).normalized; var az = Vector3.Cross(ax, t);
                float f = k / (float)(n - 1), rad = Mathf.Lerp(r0, r1, f) * (flare ? 1 + Mathf.Pow(Mathf.Clamp01(1 - f * 6), 2) * 1.3f : 1);
                for (int j = 0; j <= seg; j++)
                {
                    float a = j / (float)seg * Mathf.PI * 2; var dir = ax * Mathf.Cos(a) + az * Mathf.Sin(a);
                    b.V.Add(path[k] + dir * rad); b.N.Add((dir + Vector3.up * .45f).normalized);   // tilt up a little to catch sky light b.UV.Add(new Vector2(j / (float)seg * 2, f * 3));
                }
            }
            for (int k = 0; k < n - 1; k++)
                for (int j = 0; j < seg; j++)
                {
                    int a0 = k * (seg + 1) + j, b0 = a0 + 1, c0 = a0 + seg + 1, d0 = c0 + 1;
                    b.I.Add(a0); b.I.Add(c0); b.I.Add(b0); b.I.Add(b0); b.I.Add(c0); b.I.Add(d0);
                }
            var m = b.ToMesh("bark");
            // winding depends on the frame's handedness: flip if the first triangle faces inward
            var v0 = b.V[b.I[0]]; var fn = Vector3.Cross(b.V[b.I[1]] - v0, b.V[b.I[2]] - v0);
            if (Vector3.Dot(fn, b.N[b.I[0]]) < 0) { var tri = m.triangles; for (int i = 0; i < tri.Length; i += 3) (tri[i + 1], tri[i + 2]) = (tri[i + 2], tri[i + 1]); m.triangles = tri; }
            return m;
        }

        /// <summary>A ribbon card following a path (texture v runs base to tip), for boughs and fronds that bend.</summary>
        static void Ribbon(MeshBuilder b, Vector3[] path, Vector3 across, float width, Vector3 from)
        {
            int i0 = b.V.Count; across = across.normalized * width * .5f;
            for (int k = 0; k < path.Length; k++)
            {
                float v = k / (float)(path.Length - 1);
                var n = ((path[k] - from).normalized + Vector3.up * .5f).normalized;
                b.V.Add(path[k] - across); b.UV.Add(new Vector2(0, v)); b.N.Add(n);
                b.V.Add(path[k] + across); b.UV.Add(new Vector2(1, v)); b.N.Add(n);
            }
            for (int k = 0; k < path.Length - 1; k++)
            {
                int a = i0 + k * 2;
                b.I.Add(a); b.I.Add(a + 2); b.I.Add(a + 1); b.I.Add(a + 1); b.I.Add(a + 2); b.I.Add(a + 3);
            }
        }

        /// <summary>Stylized pine: a straight trunk with tiers of drooping needle boughs, wide at the bottom.</summary>
        static Mesh PineTree(int v, bool far)
        {
            var r = new Rng((uint)v * 71 + 5);
            var trunk = Bark(new List<Vector3> { new Vector3(0, -.5f, 0), Vector3.zero, new Vector3(0, .5f, 0) }, .035f, .012f, 8, true);
            var b = new MeshBuilder(); int tiers = far ? 4 : 8;
            for (int t = 0; t < tiers; t++)
            {
                float k = t / (float)(tiers - 1), y = Mathf.Lerp(.2f, .95f, k), len = Mathf.Lerp(.36f, .08f, k);
                int boughs = far ? 5 : Mathf.Max(5, 10 - t);
                for (int i = 0; i < boughs; i++)
                {
                    float a = (i + r.Range(0, .5f) + t * .37f) / boughs * Mathf.PI * 2;
                    var outDir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); var side = Vector3.Cross(Vector3.up, outDir);
                    var root = new Vector3(0, y, 0);
                    var path = new[] { root, root + outDir * len * .5f + Vector3.up * len * .05f, root + outDir * len - Vector3.up * len * (.3f + r.Range(0, .15f)) };
                    Ribbon(b, path, side + Vector3.up * .15f, len * (far ? .9f : .7f), root + Vector3.up * .05f);
                    if (!far) Ribbon(b, path, side * .4f + Vector3.up, len * .5f, root + Vector3.up * .05f);   // crossed card for volume
                }
            }
            return TwoPart(Combine((trunk, M(new Vector3(0, .5f, 0), Vector3.zero, Vector3.one))), b.ToMesh("pine"));
        }

        /// <summary>Round shrub of leaf cards sitting on the ground.</summary>
        static Mesh Bush(int v) => CardCrown(new[] { (new Vector3(0, .35f, 0), .38f), (new Vector3(.28f, .25f, .1f), .26f), (new Vector3(-.25f, .22f, -.12f), .24f) }, 18, .3f, (uint)v * 13 + 2);

        /// <summary>Fern: fronds arching out from one crown.</summary>
        static Mesh Fern(int v)
        {
            var r = new Rng((uint)v * 19 + 11); var b = new MeshBuilder(); int n = 9;
            for (int i = 0; i < n; i++)
            {
                float a = (i + r.Range(-.2f, .2f)) / n * Mathf.PI * 2, rise = r.Range(.35f, .6f), reach = r.Range(.45f, .6f);
                var outDir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); var side = Vector3.Cross(Vector3.up, outDir);
                var path = new[] { Vector3.zero, outDir * reach * .25f + Vector3.up * rise * .7f, outDir * reach * .65f + Vector3.up * rise, outDir * reach + Vector3.up * rise * .55f };
                Ribbon(b, path, side + Vector3.up * .2f, .22f, Vector3.down * .2f);
            }
            return b.ToMesh("fern");
        }

        /// <summary>A clump of small blossoms on short stems.</summary>
        static Mesh Flowers(int v)
        {
            var r = new Rng((uint)v * 29 + 3); var b = new MeshBuilder();
            for (int i = 0; i < 4; i++)
            {
                var at = new Vector3(r.Range(-.25f, .25f), r.Range(.18f, .35f), r.Range(-.25f, .25f));
                Card(b, at, (Vector3.up + Random3(r) * .5f).normalized, .26f, .26f, r.Range(0, 360), at - Vector3.up);
                Card(b, at, (Random3(r) + Vector3.up * .2f).normalized, .22f, .22f, r.Range(0, 360), at - Vector3.up);
            }
            return b.ToMesh("flowers");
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
            // stylized grass: every blade shaded like the ground under it (normals up), so tufts read green instead of black edge-on
            b.N.Clear(); for (int k = 0; k < b.V.Count; k++) b.N.Add((Vector3.up + b.V[k].normalized * .15f).normalized);
            return b.ToMesh("grass");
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

        public static void Clear() { batches.Clear(); solids.Clear(); body = null; if (shaftRoot) UnityEngine.Object.Destroy(shaftRoot.gameObject); shaftRoot = null; shaftObjs.Clear(); }

        static float logAt;
        static void Build(Body b, Vector3 local, string seed)
        {
            body = b; builtAt = local; refreshAt = Time.time + 20f;
            batches.Clear(); solids.Clear(); shaftSpots.Clear();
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
            bool sea = PlanetTerrain.Has(b); int wet = 0;
            foreach (var cell in cells)
            {
                var rng = new Rng(Rng.Hash($"{seed}/{b.Planet.Index}/{cell}"));
                float s0 = (cell.I + .5f) / nFine * 2 - 1, t0 = (cell.J + .5f) / nFine * 2 - 1;
                float dist = Vector3.Distance(PoiGen.FaceDir(cell.Face, s0, t0) * ground.magnitude, ground);   // at the ground's height: on a 1 km mesa R itself is 1 km away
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
                        if (sea && g.sqrMagnitude <= (R + .05f) * (R + .05f)) { wet++; continue; }   // only the sea itself: low coastal plains can sit a few cm above the water
                        bool blocked = false; foreach (var (c, rr) in poiCentres) if ((c - g).sqrMagnitude < rr * rr) { blocked = true; break; }
                        if (blocked) continue;
                        var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(north, d).normalized, d) * Quaternion.Euler(tx, yaw, 0);
                        var trs = Matrix4x4.TRS(g - d * (k.Sink * sc), rot, Vector3.one * sc);
                        if (k.Far != null && (g - ground).sqrMagnitude > k.LodDist * k.LodDist) batches[ki].LocalFar.Add(trs); else batches[ki].Local.Add(trs);
                        if (k.Solid > 0 && dist < 120) solids.Add((g, k.Solid * sc));
                        // a shaft falls through a gap beside some trees (hashed from the spot, so the plant stream above stays untouched)
                        float hs = Mathf.Abs(Mathf.Sin(g.x * 12.9898f + g.y * 78.233f + g.z * 37.719f) * 43758.5453f) % 1f;
                        if (k.Far != null && dist < 75 && shaftSpots.Count < 24 && hs < .35f)
                        {
                            var side = rot * new Vector3(Mathf.Cos(hs * 40), 0, Mathf.Sin(hs * 40)) * sc * .45f;
                            shaftSpots.Add((SurfaceQuery.Ground(b, (g + side).normalized), sc * (.4f + hs * .5f), sc * .95f));   // wide, soft beams
                        }
                    }
                }
            }
            foreach (var bt in batches) { bt.World = new Matrix4x4[bt.Local.Count]; bt.WorldFar = new Matrix4x4[bt.LocalFar.Count]; }
            if (Application.isEditor && (Time.time > logAt || batches.Count == 0))
            {
                logAt = Time.time + 30f; int placed = 0; foreach (var bt in batches) placed += bt.Local.Count + bt.LocalFar.Count;
                Debug.Log($"[Starfall] Flora build on {b.Name} ({b.Planet.Type}): {placed} plants, {wet} skipped as water, ground {ground.magnitude - R:0.00} m above sea, {list.Count} kinds");
            }
            if (Application.isEditor && shaftSpots.Count > 0 && Universe.Instance != null)
                Debug.Log($"[Starfall] Flora: {shaftSpots.Count} sun shafts, sun elevation {Vector3.Dot(local.normalized, Universe.Instance.SunwardLocal(b)):0.00}");
        }

        static void Draw()
        {
            if (body == null) return;
            var l2w = body.T.localToWorldMatrix;
            DrawShafts(l2w);
            foreach (var bt in batches)
            {
                DrawSet(bt.K, bt.K.Mesh, bt.Local, bt.World, l2w, bt.K.Range > 100);
                if (bt.K.Far != null) DrawSet(bt.K, bt.K.Far, bt.LocalFar, bt.WorldFar, l2w, false);   // far trees: no shadow cost
            }
        }

        /// <summary>Soft additive light shafts slanting from the sun through the canopy; only by day, brightest with a high sun.</summary>
        static void DrawShafts(Matrix4x4 l2w)
        {
            int n = shaftSpots.Count; var U = Universe.Instance; if (n == 0 || U == null || U.Star == null) { if (shaftRoot) shaftRoot.gameObject.SetActive(false); return; }
            var sunLocal = U.SunwardLocal(body);
            float elev = Vector3.Dot(builtAt.normalized, sunLocal), day = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.02f, .3f, elev));
            // only for a camera down among the trees: from the air or orbit the beams would poke out of the planet
            var camT = Camera.main ? Camera.main.transform : null;
            float camNear = 1;
            if (camT) { float cd = Vector3.Distance(body.T.InverseTransformPoint(camT.position), builtAt); camNear = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(150f, 400f, cd)); }
            day *= camNear;
            if (shaftRoot) shaftRoot.gameObject.SetActive(day > .01f);
            if (day <= .01f) return;
            if (!shaftMesh)
            {
                var mb = new MeshBuilder();
                for (int q = 0; q < 3; q++)
                {
                    var ax = Quaternion.Euler(0, q * 60, 0) * Vector3.right * .5f; int i0 = mb.V.Count;
                    mb.V.Add(-ax); mb.V.Add(ax); mb.V.Add(ax + Vector3.up); mb.V.Add(-ax + Vector3.up);
                    mb.UV.Add(new Vector2(0, 0)); mb.UV.Add(new Vector2(1, 0)); mb.UV.Add(new Vector2(1, 1)); mb.UV.Add(new Vector2(0, 1));
                    mb.I.Add(i0); mb.I.Add(i0 + 2); mb.I.Add(i0 + 1); mb.I.Add(i0); mb.I.Add(i0 + 3); mb.I.Add(i0 + 2);
                    mb.I.Add(i0); mb.I.Add(i0 + 1); mb.I.Add(i0 + 2); mb.I.Add(i0); mb.I.Add(i0 + 2); mb.I.Add(i0 + 3);   // both faces
                }
                shaftMesh = mb.ToMesh("shaft", true);
                shaftMat = new Material(ExploreArt.Shaft());
            }
            shaftMat.SetColor("_UnlitColor", new Color(1f, .86f, .6f) * (.65f * day));
            // plain renderers under the planet (instanced drawing of the additive shader showed nothing)
            if (!shaftRoot || shaftRoot.parent != body.T)
            {
                if (shaftRoot) UnityEngine.Object.Destroy(shaftRoot.gameObject);
                shaftRoot = new GameObject("Raios de sol").transform; shaftRoot.SetParent(body.T, false); shaftObjs.Clear();
            }
            if (shaftObjs.Count == 0 && Application.isEditor)
                Debug.Log($"[Starfall] Flora shafts: shader {shaftMat.shader.name}, queue {shaftMat.renderQueue}, colour {shaftMat.GetColor("_UnlitColor")}, day {day:0.00}");
            while (shaftObjs.Count < n) shaftObjs.Add(ExploreArt.Part(shaftRoot, shaftMesh, shaftMat, Vector3.zero, Quaternion.identity, Vector3.one, false));
            var rotS = Quaternion.FromToRotation(Vector3.up, sunLocal);
            for (int i = 0; i < shaftObjs.Count; i++)
            {
                var t = shaftObjs[i]; bool on = i < n; if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
                if (!on) continue;
                var (g, w, len) = shaftSpots[i];
                t.localPosition = g; t.localRotation = rotS; t.localScale = new Vector3(w, len / Mathf.Max(elev, .35f), w);
            }
        }

        static void DrawSet(Kind k, Mesh mesh, List<Matrix4x4> local, Matrix4x4[] world, Matrix4x4 l2w, bool shadows)
        {
            int n = local.Count; if (n == 0 || world.Length < n) return;
            for (int i = 0; i < n; i++) world[i] = l2w * local[i];
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var mat = sub == 1 && k.Mat2 ? k.Mat2 : k.Mat;
                var rp = new RenderParams(mat) { shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true };
                for (int s = 0; s < n; s += 1023) Graphics.RenderMeshInstanced(rp, mesh, sub, world, Mathf.Min(1023, n - s), s);
            }
        }
    }
}

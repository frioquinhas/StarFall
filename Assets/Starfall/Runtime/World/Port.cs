// A floating pirate port near the home world, in an original design: a hanging rock island carrying a small town
// of sandstone houses with teal and rust roofs, and a tall brass-ringed spire with dock arms at many levels where
// ships moor. The plaza and every dock arm can be walked on; berths at the lower arms hold the moored ships.
// Layout is pure data from the seed (servers use it headless); the meshes are built only on clients.
using System.Collections.Generic;
using Starfall.Art;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.World
{
    public struct PortPlatform
    {
        public Vector3 Top;        // centre of the walkable top surface (world)
        public Quaternion Rot;     // yaw only; local z runs along the platform
        public Vector2 Half;       // half extents on local x / z (box)
        public float Disc;         // > 0: a round platform of this radius instead of a box
    }

    public sealed class PortLayout
    {
        public string Name; public Vector3 Center;
        public float RockRadius, SpireHeight;
        public readonly List<PortPlatform> Platforms = new();
        public readonly List<Pose> Berths = new();
        public readonly List<(Vector3 from, Vector3 dir, float length, float level)> Arms = new();

        public static float SpireRadius(float y, float h) => Mathf.Lerp(20f, 6f, Mathf.Clamp01(y / h));

        public static PortLayout Compute(StarSystem sys)
        {
            var home = sys.Planets[sys.HomePlanet];
            var L = new PortLayout { Name = sys.PortName, Center = (home.PositionAt(0) + sys.PortOffset) * Config.WorldScale, RockRadius = 150, SpireHeight = 470 };
            var r = new Rng((uint)sys.PortSeed + 99u);
            L.Platforms.Add(new PortPlatform { Top = L.Center, Rot = Quaternion.identity, Disc = L.RockRadius * .9f });
            for (int k = 0; k < 7; k++)
            {
                float y = 70 + k * 55; int arms = k % 2 == 0 ? 3 : 2;
                for (int j = 0; j < arms; j++)
                {
                    float ang = (k * 47f + j * 360f / arms + r.Range(-12, 12)) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                    float rr = SpireRadius(y, L.SpireHeight), len = r.Range(60, 100) - k * 4;
                    var from = L.Center + Vector3.up * y + dir * rr;
                    L.Arms.Add((from, dir, len, y));
                    var rot = Quaternion.LookRotation(dir, Vector3.up);
                    L.Platforms.Add(new PortPlatform { Top = from + dir * (len / 2), Rot = rot, Half = new Vector2(5, len / 2) });
                    if (k < 3)
                    {
                        var side = Vector3.Cross(Vector3.up, dir) * (j % 2 == 0 ? 1 : -1);
                        L.Berths.Add(new Pose(from + dir * (len - 14) + side * 26 + Vector3.down * 1.5f, Quaternion.LookRotation(-dir, Vector3.up)));
                    }
                }
            }
            return L;
        }

        /// <summary>The highest walkable top under (or just above) this point, if any.</summary>
        public bool Ground(Vector3 p, out float top, float above = 60f)
        {
            top = float.MinValue; bool found = false;
            foreach (var pl in Platforms)
            {
                var d = p - pl.Top;
                if (d.y < -1.2f || d.y > above) continue;
                bool inside;
                if (pl.Disc > 0) inside = new Vector2(d.x, d.z).magnitude < pl.Disc;
                else { var l = Quaternion.Inverse(pl.Rot) * d; inside = Mathf.Abs(l.x) < pl.Half.x && Mathf.Abs(l.z) < pl.Half.y; }
                if (inside && pl.Top.y > top) { top = pl.Top.y; found = true; }
            }
            return found;
        }

        public bool Near(Vector3 p, float range) => (p - Center).sqrMagnitude < range * range;

        /// <summary>Floating origin moved: move every cached position with it.</summary>
        public void Shift(Vector3 d)
        {
            Center -= d;
            for (int i = 0; i < Platforms.Count; i++) { var p = Platforms[i]; p.Top -= d; Platforms[i] = p; }
            for (int i = 0; i < Arms.Count; i++) { var a = Arms[i]; a.Item1 -= d; Arms[i] = a; }
            for (int i = 0; i < Berths.Count; i++) Berths[i] = new Pose(Berths[i].position - d, Berths[i].rotation);
        }

        /// <summary>Solid test for a sphere (ships, flying pirates): pushes it out of the rock, spire and dock arms.</summary>
        public bool PushOut(ref Vector3 p, float r, out Vector3 normal)
        {
            normal = Vector3.zero; bool hit = false;
            if (!Near(p, RockRadius * 3f + SpireHeight + r)) return false;
            var d = p - Center;
            // hanging rock: an ellipsoid under the plaza, plus the plaza disc itself
            if (d.y < 1f)
            {
                float ry = d.y < 0 ? RockRadius * 2.3f : 3f;
                var q = new Vector3(d.x / (RockRadius + r), d.y / (ry + r), d.z / (RockRadius + r));
                if (q.sqrMagnitude < 1f)
                {
                    var n = new Vector3(q.x / (RockRadius + r), q.y / (ry + r), q.z / (RockRadius + r)).normalized;
                    if (d.y > -2f) n = Vector3.up;       // on top: push up onto the plaza
                    var qn = q.normalized; var surf = Center + new Vector3(qn.x * (RockRadius + r), qn.y * (ry + r), qn.z * (RockRadius + r));
                    p = d.y > -2f ? new Vector3(p.x, Center.y + r, p.z) : surf;
                    normal = n; hit = true; d = p - Center;
                }
            }
            // the spire: a tapering column
            if (d.y > 0 && d.y < SpireHeight)
            {
                var flat = new Vector2(d.x, d.z); float min = SpireRadius(d.y, SpireHeight) + r;
                if (flat.magnitude < min)
                {
                    var f = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector2.right;
                    p = new Vector3(Center.x + f.x * min, p.y, Center.z + f.y * min);
                    normal = new Vector3(f.x, 0, f.y); hit = true;
                }
            }
            // dock arms: boxes 10 m wide and 3 m thick under each walkway
            for (int i = 1; i < Platforms.Count; i++)
            {
                var pl = Platforms[i]; var c = pl.Top + Vector3.down * 1.5f;
                var l = Quaternion.Inverse(pl.Rot) * (p - c);
                var half = new Vector3(pl.Half.x + r, 1.5f + r, pl.Half.y + r);
                if (Mathf.Abs(l.x) >= half.x || Mathf.Abs(l.y) >= half.y || Mathf.Abs(l.z) >= half.z) continue;
                // leave by the nearest face
                float ex = half.x - Mathf.Abs(l.x), ey = half.y - Mathf.Abs(l.y), ez = half.z - Mathf.Abs(l.z);
                Vector3 nl;
                if (ey <= ex && ey <= ez) { l.y = Mathf.Sign(l.y) * half.y; nl = new Vector3(0, Mathf.Sign(l.y), 0); }
                else if (ex <= ez) { l.x = Mathf.Sign(l.x) * half.x; nl = new Vector3(Mathf.Sign(l.x), 0, 0); }
                else { l.z = Mathf.Sign(l.z) * half.z; nl = new Vector3(0, 0, Mathf.Sign(l.z)); }
                p = c + pl.Rot * l; normal = pl.Rot * nl; hit = true;
            }
            return hit;
        }
    }

    public static class PortBuilder
    {
        public static Transform Build(PortLayout L, Transform parent)
        {
            var root = new GameObject(L.Name).transform; root.SetParent(parent, false); root.position = L.Center;
            var r = new Rng((uint)L.Name.GetHashCode());
            var parts = new Dictionary<Material, List<CombineInstance>>();
            void Add(Mesh mesh, Material mat, Vector3 worldPos, Quaternion rot, Vector3? scale = null)
            {
                if (!parts.TryGetValue(mat, out var list)) parts[mat] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(worldPos - L.Center, rot, scale ?? Vector3.one) });
            }
            var cube = MeshGen.Box(Vector3.one);
            void Box(Material m, Vector3 at, Vector3 size, Quaternion rot) => Add(cube, m, at, rot, size);

            var rock = Mats.Lit(new Color(.3f, .22f, .27f), .12f);
            var stone = Mats.Lit(new Color(.88f, .76f, .62f), .2f, 0, TextureGen.Wood());
            var plaza = Mats.Lit(new Color(.72f, .6f, .5f), .25f);
            var roofTeal = Mats.Lit(new Color(.22f, .52f, .56f), .35f, .2f);
            var roofRust = Mats.Lit(new Color(.64f, .3f, .2f), .3f);
            var brass = Mats.Lit(new Color(.79f, .54f, .23f), .7f, 1);
            var wood = Mats.Lit(new Color(.3f, .19f, .11f), .2f, 0, TextureGen.Wood());
            var windows = Mats.Lit(new Color(.2f, .1f, 0)); Mats.SetEmissive(windows, new Color(1f, .62f, .28f) * .9f);
            var lantern = Mats.Glow(new Color(1f, .78f, .42f) * 1.3f);
            var beacon = Mats.Glow(new Color(.45f, 1f, .85f) * 2.5f);

            // the hanging rock: flat top, long jagged underside
            float R = L.RockRadius; var n = new Noise(new Rng((uint)L.Name.GetHashCode() + 5u));
            // AI-made seamless cobblestone (Resources StarfallArt/Ground/Meshy_pedra_porto) on the plaza, ~5 m per tile
            var cob = Resources.Load<Texture2D>("StarfallArt/Ground/Meshy_pedra_porto");
            if (cob)
            {
                plaza.SetTexture("_BaseColorMap", cob); plaza.SetColor("_BaseColor", new Color(.95f, .92f, .88f));
                float tile = R * 1.8f / 5f; plaza.SetTextureScale("_BaseColorMap", new Vector2(tile, tile));
            }
            var rb = new MeshBuilder();
            rb.Grid(64, 40, (u, v) =>
            {
                float th = u * Mathf.PI * 2, ph = (v - .5f) * Mathf.PI;
                var d = new Vector3(Mathf.Cos(ph) * Mathf.Cos(th), Mathf.Sin(ph), Mathf.Cos(ph) * Mathf.Sin(th));
                float rad = R * (1 + .22f * n.Fbm(d.x * 2.2f, d.y * 2.2f, d.z * 2.2f, 4));
                var p = d * rad;
                p.y = p.y > 0 ? Mathf.Min(p.y, -2f) : p.y * (2.3f + 1.2f * n.Fbm(d.x * 4, d.z * 4, 7, 3));
                return p;
            });
            Add(rb.ToMesh("rock", true), rock, L.Center, Quaternion.identity);
            Add(MeshGen.Cylinder(R * .9f, R * .92f, 3, 48), plaza, L.Center + Vector3.down * 1.5f, Quaternion.identity);
            // lanterns around the plaza edge
            for (int i = 0; i < 28; i++)
            {
                float a = i / 28f * Mathf.PI * 2; var at = L.Center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * R * .88f;
                Add(MeshGen.Cylinder(.25f, .3f, 5, 6), wood, at + Vector3.up * 2.5f, Quaternion.identity);
                Add(MeshGen.Sphere(.7f, 8, 6), lantern, at + Vector3.up * 5.4f, Quaternion.identity);
            }
            // a town of sandstone houses with pyramid roofs and lit windows, leaving streets toward the spire
            var pyramid = MeshGen.Cylinder(0, .72f, 1, 4, true);
            // when the art thread's houses exist, the town is built from them instead (placed in Dress)
            bool artHouses = ArtLibrary.Model("Port/CasaA") != null;
            var houseSpots = new List<(Vector3 at, float w, float dd, float h, float yaw)>();
            for (int i = 0; i < 90; i++)
            {
                float a = r.Range(0, Mathf.PI * 2), d = r.Range(32, R * .82f);
                if (Mathf.Repeat(a * 3 / (Mathf.PI * 2), 1) < .12f) continue;   // three streets
                var at = L.Center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * d;
                float w = r.Range(7, 15), dd = r.Range(7, 15), h = r.Range(8, 26) * (1.2f - d / R * .6f);
                var rot = Quaternion.Euler(0, a * Mathf.Rad2Deg + r.Range(-10, 10), 0);
                if (artHouses) { houseSpots.Add((at, w, dd, h, rot.eulerAngles.y)); continue; }
                Box(stone, at + Vector3.up * h / 2, new Vector3(w, h, dd), rot);
                Add(pyramid, r.Chance(.6f) ? roofTeal : roofRust, at + Vector3.up * (h + 2.5f), rot * Quaternion.Euler(0, 45, 0), new Vector3(w * 1.05f, 5, dd * 1.05f));
                int rows = Mathf.Max(1, Mathf.FloorToInt(h / 6));
                for (int y = 0; y < rows; y++)
                    for (int s = -1; s <= 1; s += 2)
                        Box(windows, at + rot * new Vector3(s * w * .25f, 3 + y * 5.5f, -dd / 2 - .05f), new Vector3(1.6f, 2.2f, .2f), rot);
                if (r.Chance(.25f)) Add(MeshGen.Sphere(w * .35f, 12, 8), roofTeal, at + Vector3.up * (h + 1), Quaternion.identity);
            }
            // the spire: tapered tower with brass rings, and a glowing beacon at the top
            float H = L.SpireHeight;
            var sb = new MeshBuilder();
            sb.Grid(24, 30, (u, v) => { float a = u * Mathf.PI * 2, y = v * H, rr = PortLayout.SpireRadius(y, H); return new Vector3(Mathf.Cos(a) * rr, y, Mathf.Sin(a) * rr); });
            Add(sb.ToMesh("spire", true), stone, L.Center, Quaternion.identity);
            for (float y = 30; y < H; y += 27)
            {
                float rr = PortLayout.SpireRadius(y, H);
                Add(MeshGen.TorusArc(rr + .8f, 1.1f, 6, 32, Mathf.PI * 2), brass, L.Center + Vector3.up * y, Quaternion.Euler(90, 0, 0));
                for (int i = 0; i < 6; i++) { float a = i / 6f * Mathf.PI * 2 + y; Box(windows, L.Center + new Vector3(Mathf.Cos(a) * (rr + .1f), y + 8, Mathf.Sin(a) * (rr + .1f)), new Vector3(2, 4, .3f), Quaternion.Euler(0, -a * Mathf.Rad2Deg + 90, 0)); }
            }
            Add(MeshGen.Cylinder(0, 7, 30, 12), brass, L.Center + Vector3.up * (H + 15), Quaternion.identity);
            Add(MeshGen.Sphere(6, 16, 12), beacon, L.Center + Vector3.up * (H + 34), Quaternion.identity);
            // a great brass crescent sweeping around the tower
            Add(MeshGen.TorusArc(150, 3.5f, 8, 64, Mathf.PI * 1.15f), brass, L.Center + Vector3.up * 240, Quaternion.Euler(0, 30, 0));
            // dock arms: plank decks on brass beams, a hooked crescent and lanterns at the end
            foreach (var (from, dir, len, level) in L.Arms)
            {
                var rot = Quaternion.LookRotation(dir, Vector3.up);
                Box(wood, from + dir * (len / 2) + Vector3.down * .6f, new Vector3(10, 1.2f, len), rot);
                Box(brass, from + dir * (len / 2) + Vector3.down * 2.2f, new Vector3(2.5f, 2, len), rot);
                for (int s = -1; s <= 1; s += 2)
                {
                    var side = rot * Vector3.right * s * 5;
                    Add(MeshGen.Tube(new[] { from + side + Vector3.up * 1.2f, from + side + dir * len + Vector3.up * 1.2f }, .18f, 5), brass, Vector3.zero, Quaternion.identity);
                    for (float t = 6; t < len; t += 12) Add(MeshGen.Cylinder(.12f, .12f, 1.2f, 5), wood, from + side + dir * t + Vector3.up * .6f, Quaternion.identity);
                }
                // strut down to the tower
                var strutFrom = from + Vector3.down * 26; var strutTo = from + dir * (len * .55f) + Vector3.down * 2.5f;
                Add(MeshGen.Tube(new[] { strutFrom, strutTo }, 1.2f, 6), brass, Vector3.zero, Quaternion.identity);
                var end = from + dir * len;
                Add(MeshGen.TorusArc(9, .9f, 6, 20, Mathf.PI), brass, end + Vector3.up * 9, rot * Quaternion.Euler(0, 90, 0));
                Add(MeshGen.Sphere(1.2f, 10, 8), lantern, end + Vector3.up * 18.5f, Quaternion.identity);
                for (int s = -1; s <= 1; s += 2) Add(MeshGen.Sphere(.7f, 8, 6), lantern, end + rot * Vector3.right * s * 5 + Vector3.up * 2.4f, Quaternion.identity);
            }

            foreach (var kv in parts)
            {
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = kv.Key.name };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                var go = new GameObject("Parte"); go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = kv.Key;
            }
            Dress(L, root, r, houseSpots);
            return root;
        }

        // Hand-made art pieces (Blender, art thread) placed over the procedural base; each is skipped if missing.
        static void Dress(PortLayout L, Transform root, Rng r, List<(Vector3 at, float w, float dd, float h, float yaw)> houseSpots)
        {
            var dress = new GameObject("Adereços").transform; dress.SetParent(root, false);
            // the town: the art houses (dock house, leaning domed tower, long shop) mixed by seed, turned in quarter turns,
            // scaled to the plot so the island keeps its density; tall plots near the spire favour the towers
            foreach (var (at, w, dd, h, yaw) in houseSpots)
            {
                string kind = h > 17 ? (r.Chance(.65f) ? "CasaB" : "CasaA") : (r.Chance(.5f) ? "CasaA" : r.Chance(.6f) ? "CasaC" : "CasaB");
                var hg = ArtLibrary.Port(kind, dress);
                if (hg == null) continue;
                float foot = kind == "CasaC" ? 7f : kind == "CasaB" ? 4f : 5f;
                float sc = Mathf.Clamp(Mathf.Min(w, dd) / foot * 1.15f, 1.3f, 2.6f);
                hg.transform.SetPositionAndRotation(at, Quaternion.Euler(0, yaw + 90 * r.Int(0, 3), 0));
                hg.transform.localScale *= sc;
            }
            // warm town glow: a few big soft lights over the plaza and up the spire, so the port reads from afar
            // even with the star behind it (the film's ports are always lit like a harbour at dusk)
            for (int i = 0; i < 5; i++)
            {
                var lg = new GameObject("Luz do porto").transform; lg.SetParent(dress, false);
                float a = i / 4f * Mathf.PI * 2;
                lg.position = i < 4 ? L.Center + new Vector3(Mathf.Cos(a) * L.RockRadius * .6f, 90, Mathf.Sin(a) * L.RockRadius * .6f) : L.Center + Vector3.up * (L.SpireHeight * .55f);
                var li = lg.gameObject.AddComponent<Light>(); li.type = LightType.Point;
                if (!lg.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(out var hd)) hd = lg.gameObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                hd.affectsVolumetric = false;
                li.color = new Color(1f, .7f, .42f); li.intensity = i < 4 ? 120000f : 260000f; li.range = 420f; li.shadows = LightShadows.None;
            }
            bool Put(string piece, Vector3 world, float yaw, float scale = 1f)
            {
                var go = ArtLibrary.Port(piece, dress);
                if (go == null) return false;
                go.transform.SetPositionAndRotation(world, Quaternion.Euler(0, yaw, 0));
                go.transform.localScale *= scale;
                return true;
            }
            float R = L.RockRadius;
            // each of the three streets starts at the spire with a tavern and a warehouse facing the street
            for (int s = 0; s < 3; s++)
            {
                float a = (s + .06f) * Mathf.PI * 2 / 3;   // middle of the street gap left by the houses
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); var side = Vector3.Cross(Vector3.up, dir);
                float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                if (!Put("Taberna", L.Center + dir * 40 + side * 12, yaw - 90)) return;   // no art yet: keep the base port
                Put("Armazem", L.Center + dir * 62 - side * 13, yaw + 90);
                for (float d = 30; d < R * .85f; d += 18)
                {
                    Put("PosteLanterna", L.Center + dir * d + side * 5.5f, yaw);
                    Put("PosteLanterna", L.Center + dir * (d + 9) - side * 5.5f, yaw + 180);
                }
                for (int k = 0; k < 6; k++)
                    Put(r.Chance(.5f) ? "Caixote" : "Barril", L.Center + dir * (66 + r.Range(-4f, 4f)) + side * r.Range(-3f, 3f), r.Range(0f, 360f));
            }
            // the lower dock arms are cargo berths: a crane at the end, crates and barrels, lamps along the rails
            for (int i = 0; i < L.Arms.Count; i++)
            {
                var (from, dir, len, level) = L.Arms[i];
                float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg; var side = Vector3.Cross(Vector3.up, dir);
                for (float t = 10; t < len - 4; t += 16) Put("PosteLanterna", from + dir * t + side * 4.3f, yaw);
                if (level > 200) continue;
                Put("Grua", from + dir * (len - 8) - side * 3f, yaw + 90);
                int n = 3 + r.Int(0, 5);
                for (int k = 0; k < n; k++)
                    Put(r.Chance(.6f) ? "Caixote" : "Barril", from + dir * r.Range(12f, len - 16) + side * r.Range(-3.2f, 1.5f), r.Range(0f, 360f));
            }
        }
    }
}

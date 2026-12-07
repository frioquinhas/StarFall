// Original "sky-galleon" ships: a deep wooden hull with a painted wale and glowing portholes, three square-rigged
// masts with stacked billowing solar sails, a long bowsprit with jibs, swept sail-fins on the flanks, a stern castle
// with a lit gallery and one big stern engine that burns gold. Deck guns along both rails and lifeboat davits aft.
// Lifeboats ("Bote") are small ships of their own with one mast and a little stern engine.
// Everything is built procedurally from a class + paint seed. Design units: hull length L = 14, bow at -Z.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.Ship
{
    /// <summary>A gun on a ship, in ship-local metres. Dir is the barrel direction (also ship-local).</summary>
    public struct CannonMount
    {
        public Vector3 Pos, Dir; public int Side;   // -1 port (bombordo), +1 starboard (estibordo), 0 bow chaser
        public Vector3 Muzzle => Pos + Dir * 1.6f;
    }

    public sealed class ShipModel
    {
        public GameObject Root;            // unscaled; local space is metres
        public Transform Model;            // scaled design-space model
        public float Scale;                // design units -> metres
        public List<Transform> Flames = new();
        public Material FlameMat, KeelMat, SailMat;
        public Vector3 HelmLocal;          // where the captain stands (metres, ship-local)
        public Vector3 BoardLocal;         // where you appear when you leave the helm
        public float Radius;               // bounding radius in metres
        public ShipClass Class;
        public List<Vector2> Masts = new(); // (x,z) in metres, obstacles on deck
        public List<CannonMount> Cannons = new();
        public List<Pose> Davits = new();   // where lifeboats hang, ship-local metres
        public Starfall.Art.ShipArt Art;    // the art thread's full ship model, when present
    }

    public static class ShipBuilder
    {
        public const float L = 14f;
        public static float W(float t) => 2.1f * Mathf.Sqrt(Mathf.Max(0, t)) * (1 - .35f * t * t);
        public static float D(float t) => 1.7f * Mathf.Pow(Mathf.Max(0, t), .35f) * (1 - .25f * t);
        public static float Lift(float t) => .9f * Mathf.Pow(1 - t, 3);
        static float Tz(float z) => z / L + .5f;

        /// <summary>The Blender hulls are deeper than D(t) by this factor (Tools/Blender/build_ships.py DEPTH).</summary>
        public const float HullDepth = 1.5f;

        // Hull models made in Blender (Tools/Blender/build_ships.py), loaded from Resources/Ships.
        // Expected size in design units, used to undo any unit or axis mix-up from the FBX import.
        static readonly Dictionary<string, GameObject> hullCache = new();
        static GameObject HullAsset(ShipClass cls, out float length, out float centerZ)
        {
            string name = cls == ShipClass.Bote ? "Bote" : SystemGenerator.Classes[cls].Masts > 1 ? "Galeao" : "Chalupa";
            (length, centerZ) = cls == ShipClass.Bote ? (15.75f, .86f) : (16.82f, .91f);
            if (!hullCache.TryGetValue(name, out var go)) { go = Resources.Load<GameObject>("Ships/" + name); hullCache[name] = go; }
            return go;
        }

        // put the imported hull under the design-space model, fixed to bow at -Z and true size, with the game's materials
        static bool AttachHull(ShipModel sm, Transform model, Dictionary<string, Material> mats)
        {
            var asset = HullAsset(sm.Class, out float length, out float centerZ);
            if (asset == null) return false;
            var inst = Object.Instantiate(asset, model, false); inst.name = "Casco";
            var holder = inst.transform;
            holder.localPosition = Vector3.zero; holder.localRotation = Quaternion.identity; holder.localScale = Vector3.one;
            var rends = inst.GetComponentsInChildren<MeshRenderer>();
            if (rends.Length == 0) { Object.Destroy(inst); return false; }
            // bounds in design space
            Bounds Measure()
            {
                var b = new Bounds(); bool first = true;
                foreach (var r in rends)
                {
                    var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
                    var mb = mf.sharedMesh.bounds; var m = model.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    for (int i = 0; i < 8; i++)
                    {
                        var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        var p = m.MultiplyPoint3x4(c);
                        if (first) { b = new Bounds(p, Vector3.zero); first = false; } else b.Encapsulate(p);
                    }
                }
                return b;
            }
            var bb = Measure();
            if (bb.size.z > 1e-3f) holder.localScale = Vector3.one * (length / bb.size.z);
            bb = Measure();
            if (Mathf.Sign(bb.center.z) != Mathf.Sign(centerZ)) holder.localRotation = Quaternion.Euler(0, 180, 0);
            foreach (var r in rends)
            {
                var src = r.sharedMaterials; var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string n = src[i] ? src[i].name : "";
                    Material m = null;
                    foreach (var kv in mats) if (n.StartsWith(kv.Key)) { m = kv.Value; break; }
                    dst[i] = m ?? mats["SF_Wood"];
                }
                r.sharedMaterials = dst;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            return true;
        }

        public const float DavitZ = 3.6f;              // design units, aft of the guns
        public const float SkiffHalfWidth = 1.08f;     // metres

        static readonly Dictionary<Faction, (uint sail, uint stripe, uint hull, bool hasStripe)> Paint = new()
        {
            { Faction.Livre, (0xffd890, 0x2b6f8a, 0xffffff, false) },
            { Faction.Coroa, (0xe8eef8, 0x2a4a9a, 0xd8c8b8, true) },
            { Faction.Companhia, (0xf4ead2, 0xb03a2e, 0xe0c8a8, true) },
            { Faction.Irmandade, (0x4a3448, 0xc8402e, 0x8a6a58, true) },
        };

        // (z, height, sail scale) per mast
        static (float z, float h, float sc)[] MastLayout(ShipClass cls) =>
            cls == ShipClass.Bote ? new[] { (-1.2f, 6f, .62f) } :
            SystemGenerator.Classes[cls].Masts == 1 ? new[] { (-1f, 10f, 1f) } :
            new[] { (-3.8f, 9f, .82f), (-.6f, 11.5f, 1f), (3.3f, 8f, .74f) };

        static int GunsPerSide(ShipClass cls) => cls switch { ShipClass.Chalupa => 1, ShipClass.Corveta => 3, ShipClass.Galeao => 4, ShipClass.Fragata => 5, _ => 0 };
        static float HelmZ(ShipClass cls) => cls == ShipClass.Bote ? 4.7f : SystemGenerator.Classes[cls].Masts > 1 ? 2.2f : 3.2f;

        // gameplay data shared by the full model and the headless layout
        static void FillLayout(ShipModel sm)
        {
            float s = sm.Scale; var cls = sm.Class;
            float helmZ = HelmZ(cls), helmY = Lift(Tz(helmZ));
            sm.HelmLocal = new Vector3(0, helmY, helmZ + .6f) * s;
            sm.BoardLocal = new Vector3(cls == ShipClass.Bote ? .6f : .8f, helmY, helmZ + (cls == ShipClass.Bote ? -.4f : .6f)) * s;
            foreach (var m in MastLayout(cls)) sm.Masts.Add(new Vector2(0, m.z * s));
            int n = GunsPerSide(cls);
            for (int side = -1; side <= 1; side += 2)
                for (int k = 0; k < n; k++)
                {
                    float t = n == 1 ? .45f : Mathf.Lerp(.28f, .56f, k / (float)(n - 1));
                    sm.Cannons.Add(new CannonMount { Pos = new Vector3(side * (W(t) - .32f), Lift(t) + .3f, (t - .5f) * L) * s, Dir = new Vector3(side, 0, 0), Side = side });
                }
            if (cls != ShipClass.Bote)
                for (int side = -1; side <= 1; side += 2)
                {
                    float t = Tz(-5.2f);
                    sm.Cannons.Add(new CannonMount { Pos = new Vector3(side * .7f, Lift(t) + .3f, -5.2f) * s, Dir = new Vector3(0, 0, -1), Side = 0 });
                }
            if (cls != ShipClass.Bote && SystemGenerator.Classes[cls].Masts > 1)
            {
                float t = Tz(DavitZ);
                for (int side = -1; side <= 1; side += 2)
                    sm.Davits.Add(new Pose(new Vector3(side * (W(t) * s + SkiffHalfWidth + .35f), (Lift(t) + .15f) * s, DavitZ * s), Quaternion.identity));
            }
            sm.Radius = 9.5f * s;
        }

        public static ShipModel Build(ShipClass cls, Faction faction, int paintSeed)
        {
            var info = SystemGenerator.Classes[cls];
            var pr = new Rng((uint)paintSeed + 17u);
            var paint = Paint[faction];
            var sm = new ShipModel { Class = cls, Scale = info.Scale * Config.ShipUnit };
            sm.Root = new GameObject($"Nave ({info.Label})");
            var model = new GameObject("Modelo").transform; model.SetParent(sm.Root.transform, false); model.localScale = Vector3.one * sm.Scale; sm.Model = model;
            FillLayout(sm);
            float s = sm.Scale;

            var parts = new Dictionary<Material, List<CombineInstance>>();
            void Add(Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3? scale = null)
            {
                if (!parts.TryGetValue(mat, out var list)) parts[mat] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, rot, scale ?? Vector3.one) });
            }
            void Line(Vector3 a, Vector3 b, float r, Material mat) => Add(MeshGen.Tube(new[] { a, b }, r, 4), mat, Vector3.zero, Quaternion.identity);

            var hullTint = Color.Lerp(Colors.Hex(paint.hull), Color.white, .4f) * (.9f + pr.Next() * .2f); hullTint.a = 1;
            var wood = Mats.Lit(hullTint, .25f, 0, TextureGen.Wood());
            var deckWood = Mats.Lit(new Color(.85f, .75f, .62f), .2f, 0, TextureGen.Wood());
            var dark = Mats.Lit(new Color(.23f, .14f, .08f), .2f);
            var rope = Mats.Lit(new Color(.16f, .11f, .07f), .1f);
            var brass = Mats.Lit(new Color(.79f, .54f, .23f), .7f, 1);
            var iron = Mats.Lit(new Color(.2f, .21f, .24f), .55f, .9f);
            var stripeCol = Colors.Hex(paint.stripe);
            var stripeMat = Mats.Lit(stripeCol, .35f, .1f);
            var windows = Mats.Lit(new Color(.2f, .1f, 0)); Mats.SetEmissive(windows, new Color(1f, .62f, .25f) * .9f);
            Color? sailStripe = paint.hasStripe ? stripeCol : null;
            sm.SailMat = Mats.Lit(Color.white, .15f, 0, TextureGen.Sail(Colors.Hex(paint.sail), sailStripe));
            sm.SailMat.SetFloat("_DoubleSidedEnable", 1); Mats.SetEmissive(sm.SailMat, new Color(1f, .7f, .35f) * (faction == Faction.Irmandade ? .04f : .12f), sm.SailMat.GetTexture("_BaseColorMap"));
            var lantern = Mats.Glow(new Color(1f, .82f, .48f) * 1.3f);
            var caulk = Mats.Lit(new Color(.07f, .045f, .03f), .1f);

            // the art library's full ship (hull, castle, masts, solar sails, rigging, engine, helm) replaces the procedural one
            Starfall.Art.ShipArt art = null;
            try { art = Starfall.Art.ArtLibrary.Ship(cls, faction, sm.Root.transform, s); } catch (System.Exception e) { Debug.LogException(e); }
            sm.Art = art;
            if (art != null) { try { AddDeckColliders(art.gameObject); } catch (System.Exception e) { Debug.LogException(e); } }
            bool full = art == null;
            bool blenderHull = !full || AttachHull(sm, model, new Dictionary<string, Material>
            {
                { "SF_Wood", wood }, { "SF_Deck", deckWood }, { "SF_Dark", dark }, { "SF_Brass", brass }, { "SF_Iron", iron },
                { "SF_Stripe", stripeMat }, { "SF_Window", windows }, { "SF_Lantern", lantern }, { "SF_Caulk", caulk },
            });

            // ---- hull, deck, rails (shared by ships and boats); only when the Blender hull is missing ----
            if (!blenderHull) {
            var hb = new MeshBuilder();
            hb.Grid(48, 20, (u, v) => { float t = Mathf.Max(.002f, u), a = Mathf.PI * v; return new Vector3(W(t) * Mathf.Cos(a), -D(t) * Mathf.Sin(a) + Lift(t), (t - .5f) * L); }, (u, v) => new Vector2(u * 3, v * 1.5f), true);
            Add(hb.ToMesh("hull", true), wood, Vector3.zero, Quaternion.identity);
            var db = new MeshBuilder();
            db.Grid(48, 6, (u, v) => { float t = Mathf.Max(.002f, u); return new Vector3((1 - 2 * v) * W(t), Lift(t) - .02f, (t - .5f) * L); }, (u, v) => new Vector2(v * 1.2f, u * 6));
            Add(db.ToMesh("deck", true), deckWood, Vector3.zero, Quaternion.identity);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                var rail = new List<Vector3>(); var wale = new List<Vector3>();
                for (int i = 0; i <= 40; i++)
                {
                    float t = Mathf.Max(.002f, i / 40f);
                    rail.Add(new Vector3(sd * W(t), Lift(t) + .35f, (t - .5f) * L));
                    const float a = .38f; wale.Add(new Vector3(sd * W(t) * Mathf.Cos(a) * 1.01f, -D(t) * Mathf.Sin(a) + Lift(t), (t - .5f) * L));
                }
                Add(MeshGen.Tube(rail, .07f, 5), brass, Vector3.zero, Quaternion.identity);
                Add(MeshGen.Tube(wale, .09f, 5), cls == ShipClass.Bote ? brass : stripeMat, Vector3.zero, Quaternion.identity);
                for (int i = 2; i <= 38; i += 3) { float t = i / 40f; Add(MeshGen.Cylinder(.04f, .04f, .35f, 5, false), dark, new Vector3(sd * W(t), Lift(t) + .17f, (t - .5f) * L), Quaternion.identity); }
            }
            }

            // ---- masts and stacked billowing square sails ----
            var masts = MastLayout(cls);
            if (full) {
            for (int mi = 0; mi < masts.Length; mi++)
            {
                var (z, h, sc) = masts[mi];
                float baseY = Lift(Tz(z)) - .05f;
                Add(MeshGen.Cylinder(.1f * (cls == ShipClass.Bote ? .7f : 1), .17f * (cls == ShipClass.Bote ? .7f : 1), h, 8), dark, new Vector3(0, baseY + h / 2, z), Quaternion.identity);
                Add(MeshGen.Sphere(.2f, 10, 6), brass, new Vector3(0, baseY + h + .05f, z), Quaternion.identity);
                var tiers = cls == ShipClass.Bote
                    ? new[] { (.42f, 3.6f, 2.0f), (.78f, 2.6f, 1.5f) }
                    : new[] { (.33f, 6.4f, 2.7f), (.58f, 5.1f, 2.35f), (.80f, 3.8f, 1.9f) };
                foreach (var (fy, fw, fh) in tiers)
                {
                    float y = baseY + h * fy, w = fw * sc, hh = fh * sc;
                    Add(MeshGen.Cylinder(.055f, .055f, w + .9f, 6), dark, new Vector3(0, y + hh / 2 + .05f, z), Quaternion.Euler(0, 0, 90));
                    for (int e = -1; e <= 1; e += 2) Add(MeshGen.Sphere(.07f, 6, 4), brass, new Vector3(e * (w / 2 + .45f), y + hh / 2 + .05f, z), Quaternion.identity);
                    Add(MeshGen.Sail(w, hh, .95f * sc), sm.SailMat, new Vector3(0, y, z - .12f), Quaternion.identity);
                }
                // pennant streaming aft
                Add(MeshGen.Extrude(new[] { new Vector2(0, 0), new Vector2(1.8f * sc, -.22f), new Vector2(0, -.5f) }, .02f), stripeMat, new Vector3(0, baseY + h + .05f, z), Quaternion.Euler(0, -90, 0));
                // shrouds down to the rails
                if (cls != ShipClass.Bote)
                    for (int sd = -1; sd <= 1; sd += 2)
                        foreach (var dz in new[] { -.7f, 0f, .7f })
                        {
                            float t = Tz(z + dz);
                            Line(new Vector3(0, baseY + h * .95f, z), new Vector3(sd * W(t), Lift(t) + .35f, z + dz), .018f, rope);
                        }
                if (mi == 1) { Add(MeshGen.Cylinder(.55f, .45f, .22f, 12), dark, new Vector3(0, baseY + h * .69f, z), Quaternion.identity); Add(MeshGen.TorusArc(.55f, .035f, 5, 20, Mathf.PI * 2), brass, new Vector3(0, baseY + h * .69f + .14f, z), Quaternion.Euler(90, 0, 0)); }
            }
            // stays between masts and to the bowsprit
            if (masts.Length > 1)
                for (int mi = 0; mi < masts.Length - 1; mi++)
                    Line(new Vector3(0, Lift(Tz(masts[mi].z)) + masts[mi].h * .97f, masts[mi].z), new Vector3(0, Lift(Tz(masts[mi + 1].z)) + masts[mi + 1].h * .62f, masts[mi + 1].z), .02f, rope);

            }
            // ---- helm wheel ----
            if (full) {
            float helmZ = HelmZ(cls), helmY = Lift(Tz(helmZ)), wheel = cls == ShipClass.Bote ? .6f : 1f;
            Add(MeshGen.Cylinder(.08f * wheel, .12f * wheel, .9f * wheel, 8), dark, new Vector3(0, helmY + .45f * wheel, helmZ), Quaternion.identity);
            Add(MeshGen.TorusArc(.45f * wheel, .04f * wheel, 6, 24, Mathf.PI * 2), brass, new Vector3(0, helmY + 1.05f * wheel, helmZ - .1f), Quaternion.identity);
            for (int k = 0; k < 8; k++) Add(MeshGen.Cylinder(.02f * wheel, .02f * wheel, 1.15f * wheel, 4, false), dark, new Vector3(0, helmY + 1.05f * wheel, helmZ - .1f), Quaternion.Euler(0, 0, k * 22.5f));
            }

            // ---- guns ----
            foreach (var c in sm.Cannons)
            {
                var p = c.Pos / s; var d = c.Dir;
                var look = Quaternion.LookRotation(d, Vector3.up);
                Add(MeshGen.Box(new Vector3(.5f, .22f, .62f)), dark, p + Vector3.down * .2f, look);
                for (int w = -1; w <= 1; w += 2) Add(MeshGen.Cylinder(.12f, .12f, .06f, 10), dark, p + look * new Vector3(w * .28f, -.24f, 0), look * Quaternion.Euler(0, 0, 90));
                Add(MeshGen.Cylinder(.1f, .15f, 1.3f, 10), iron, p + d * .45f, look * Quaternion.Euler(90, 0, 0));
                Add(MeshGen.TorusArc(.14f, .03f, 5, 14, Mathf.PI * 2), brass, p + d * 1.08f, look);
            }

            var flameDefs = new List<(Vector3 pos, float r)>();
            if (cls == ShipClass.Bote)
            {
                // benches, bow lantern, little stern engine
                if (full) for (int k = 0; k < 3; k++) Add(MeshGen.Box(new Vector3(W(Tz(-3 + k * 2.4f)) * 1.8f, .1f, .5f)), dark, new Vector3(0, Lift(Tz(-3 + k * 2.4f)) + .35f, -3 + k * 2.4f), Quaternion.identity);
                if (full)
                {
                    Add(MeshGen.Sphere(.28f, 10, 8), lantern, new Vector3(0, 1.9f, -7.2f), Quaternion.identity);
                    Add(MeshGen.Cylinder(.04f, .04f, 1.1f, 5), brass, new Vector3(0, 1.35f, -7.2f), Quaternion.identity);
                }
                if (!blenderHull)
                {
                    Add(MeshGen.Cylinder(.55f, .75f, 1.8f, 12), iron, new Vector3(0, -.2f, 7.4f), Quaternion.Euler(90, 0, 0));
                    foreach (var zz in new[] { 6.7f, 7.6f, 8.3f }) Add(MeshGen.TorusArc(.76f, .08f, 5, 18, Mathf.PI * 2), brass, new Vector3(0, -.2f, zz), Quaternion.identity);
                }
                flameDefs.Add((new Vector3(0, -.2f, 8.4f), 1.1f));
            }
            else
            {
                // flanks: glowing portholes in a row under the wale
                if (!blenderHull)
                for (int sd = -1; sd <= 1; sd += 2)
                    for (float t = .2f; t < .86f; t += .055f)
                    {
                        const float a = .62f;
                        Add(MeshGen.Box(new Vector3(.06f, .2f, .26f)), windows, new Vector3(sd * W(t) * Mathf.Cos(a) * 1.005f, -D(t) * Mathf.Sin(a) + Lift(t), (t - .5f) * L), Quaternion.Euler(0, 0, sd * -32));
                    }
                if (cls == ShipClass.Fragata)
                    for (int sd = -1; sd <= 1; sd += 2) for (int k = 0; k < 5; k++) { float t = .35f + k * .12f; Add(MeshGen.Box(new Vector3(.08f, .9f, 1.5f)), iron, new Vector3(sd * (W(t) * (blenderHull ? 1.14f : 1f) - .05f), Lift(t) - .55f, (t - .5f) * L), Quaternion.Euler(0, 0, sd * 14)); }
                // stern castle with a lit gallery
                if (info.Masts > 1)
                {
                    if (!blenderHull) {
                    Add(MeshGen.Box(new Vector3(2.4f, 1.6f, 2.6f)), wood, new Vector3(0, .8f, 5.4f), Quaternion.identity);
                    Add(MeshGen.Box(new Vector3(2.7f, .12f, 2.9f)), brass, new Vector3(0, 1.65f, 5.4f), Quaternion.identity);
                    Add(MeshGen.Box(new Vector3(2.9f, .1f, .5f)), brass, new Vector3(0, .25f, 6.85f), Quaternion.identity);
                    for (int k = -2; k <= 2; k++) Add(MeshGen.Box(new Vector3(.38f, .6f, .05f)), windows, new Vector3(k * .5f, .95f, 6.72f), Quaternion.identity);
                    for (int sd = -1; sd <= 1; sd += 2) for (int k = 0; k < 2; k++) Add(MeshGen.Box(new Vector3(.05f, .4f, .4f)), windows, new Vector3(sd * 1.22f, .9f, 4.8f + k * 1.1f), Quaternion.identity);
                    for (int sd = -1; sd <= 1; sd += 2) Add(MeshGen.Sphere(.2f, 8, 6), lantern, new Vector3(sd * 1.25f, 2.05f, 6.7f), Quaternion.identity);
                    Add(MeshGen.Box(new Vector3(.6f, 1.0f, .05f)), dark, new Vector3(0, .5f, 4.08f), Quaternion.identity);
                    }
                    // lifeboat davits
                    foreach (var dv in sm.Davits)
                    {
                        int sd = dv.position.x > 0 ? 1 : -1; float t = Tz(DavitZ), w = W(t), outX = Mathf.Abs(dv.position.x) / s;
                        float skiffHalfLen = 7f * SystemGenerator.Classes[ShipClass.Bote].Scale * Config.ShipUnit / s;
                        foreach (var dz in new[] { -skiffHalfLen * .55f, skiffHalfLen * .55f })
                        {
                            float zz = DavitZ + dz, ty = Lift(Tz(zz));
                            Add(MeshGen.Cylinder(.05f, .06f, 1.3f, 6), dark, new Vector3(sd * W(Tz(zz)), ty + .65f, zz), Quaternion.identity);
                            Line(new Vector3(sd * W(Tz(zz)), ty + 1.3f, zz), new Vector3(sd * outX, ty + 1.3f, zz), .045f, brass);
                            Line(new Vector3(sd * outX, ty + 1.3f, zz), new Vector3(sd * outX, dv.position.y / s + .5f, zz), .015f, rope);
                        }
                    }
                }
                // bowsprit, jibs, figurehead lantern
                if (full) {
                Add(MeshGen.Cylinder(.06f, .13f, 5, 6), dark, new Vector3(0, 1.4f, -8.4f), Quaternion.Euler(-70, 0, 0));
                Add(MeshGen.Sphere(.24f, 10, 8), lantern, new Vector3(0, 2.25f, -10.7f), Quaternion.identity);
                Add(MeshGen.Extrude(new[] { new Vector2(0, 0), new Vector2(4.6f, 0), new Vector2(0, 6.2f) }, .02f), sm.SailMat, new Vector3(0, 1.1f, -3.4f), Quaternion.Euler(0, 90, 0));
                Add(MeshGen.Extrude(new[] { new Vector2(0, 0), new Vector2(3.6f, 0), new Vector2(0, 4.6f) }, .02f), sm.SailMat, new Vector3(0, 1.2f, -5.6f), Quaternion.Euler(0, 90, 0));
                }
                if (!blenderHull)
                {
                    Add(MeshGen.Sphere(.3f, 10, 8), brass, new Vector3(0, .75f, -7.15f), Quaternion.identity);
                    Add(MeshGen.TorusArc(.3f, .06f, 6, 16, Mathf.PI * 1.5f), brass, new Vector3(0, .35f, -7.2f), Quaternion.Euler(0, 90, 0));
                }
                // swept sail-fins on the flanks
                if (full)
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    var fin = new[] { new Vector2(0, -.9f), new Vector2(sd * 2.4f, -1.7f), new Vector2(sd * 3.5f, -.5f), new Vector2(sd * 3.1f, .9f), new Vector2(0, 1.0f) };
                    var rot = Quaternion.Euler(0, 0, -sd * 22) * Quaternion.Euler(90, 0, 0);
                    var root = new Vector3(sd * W(Tz(-3.2f)) * .92f, Lift(Tz(-3.2f)) - .75f, -3.2f);
                    Add(MeshGen.Extrude(fin, .03f), sm.SailMat, root, rot);
                    Line(root, root + rot * new Vector3(sd * 3.5f, -.5f, 0), .05f, brass);
                    Line(root, root + rot * new Vector3(sd * 2.4f, -1.7f, 0), .035f, brass);
                }
                // crystal gravity keel
                var keelOutline = new List<Vector2>();
                for (int i = 0; i <= 12; i++) { float t = i / 12f; var a = new Vector2(-4.5f, 0); var c = new Vector2(-1, -2.8f); var b = new Vector2(4f, -1f); keelOutline.Add((1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b); }
                keelOutline.Add(new Vector2(4.6f, 0));
                sm.KeelMat = Mats.LitTransparent(new Color(.05f, .25f, .25f, .85f), null, .9f);
                Mats.SetEmissive(sm.KeelMat, new Color(.37f, .88f, .78f) * .9f);
                if (full) Add(MeshGen.Extrude(keelOutline, .14f), sm.KeelMat, new Vector3(0, blenderHull ? -1.75f : -1.4f, .2f), Quaternion.Euler(0, 90, 0));
                // the big stern engine: brass-ringed drum with a flared nozzle, plus two small vents
                if (!blenderHull)
                {
                    Add(MeshGen.Cylinder(.8f, 1.0f, 2.2f, 16), iron, new Vector3(0, -.3f, 7.5f), Quaternion.Euler(90, 0, 0));
                    foreach (var zz in new[] { 6.6f, 7.5f, 8.4f }) Add(MeshGen.TorusArc(1.02f, .1f, 6, 22, Mathf.PI * 2), brass, new Vector3(0, -.3f, zz), Quaternion.identity);
                    Add(MeshGen.Cylinder(1.25f, .9f, .7f, 16, false), brass, new Vector3(0, -.3f, 8.9f), Quaternion.Euler(90, 0, 0));
                    for (int sd = -1; sd <= 1; sd += 2) Add(MeshGen.Cylinder(.28f, .36f, 1.2f, 10), iron, new Vector3(sd * 1.15f, .35f, 7.2f), Quaternion.Euler(90, 0, 0));
                }
                flameDefs.Add((new Vector3(0, -.3f, 9.2f), 2.1f));
                flameDefs.Add((new Vector3(-1.15f, .35f, 7.8f), .55f));
                flameDefs.Add((new Vector3(1.15f, .35f, 7.8f), .55f));
                // nav lights
                Add(MeshGen.Sphere(.12f, 6, 5), Mats.Glow(new Color(1, .19f, .12f) * 2), new Vector3(-2.05f, .4f, -1), Quaternion.identity);
                Add(MeshGen.Sphere(.12f, 6, 5), Mats.Glow(new Color(.12f, 1, .38f) * 2), new Vector3(2.05f, .4f, -1), Quaternion.identity);
            }

            // one renderer per material
            foreach (var kv in parts)
            {
                var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, name = kv.Key.name };
                mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                var go = new GameObject("Parte"); go.transform.SetParent(model, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = kv.Key;
            }
            // engine flames: warm gold outer cone with a white-hot core; the pivots stretch with thrust
            sm.FlameMat = Mats.Glow(new Color(1f, .55f, .18f) * 1.8f);
            var coreMat = Mats.Glow(new Color(1f, .9f, .6f) * 3f);
            var cone = MeshGen.Cylinder(0, .5f, 3, 14, false);
            foreach (var (pos, r) in flameDefs)
            {
                var pivot = new GameObject("Chama").transform; pivot.SetParent(model, false); pivot.localPosition = pos;
                foreach (var (mat, k, len) in new[] { (sm.FlameMat, 1f, 1f), (coreMat, .5f, .7f) })
                {
                    var f = new GameObject("Cone"); f.transform.SetParent(pivot, false);
                    f.transform.localRotation = Quaternion.Euler(90, 0, 0); f.transform.localPosition = new Vector3(0, 0, 1.5f * len);
                    f.transform.localScale = new Vector3(r * k, r * len, r * k);
                    f.AddComponent<MeshFilter>().sharedMesh = cone; f.AddComponent<MeshRenderer>().sharedMaterial = mat;
                }
                sm.Flames.Add(pivot);
            }
            return sm;
        }

        // Gameplay data without any meshes (used by headless servers)
        public static ShipModel Layout(ShipClass cls)
        {
            var info = SystemGenerator.Classes[cls];
            var sm = new ShipModel { Class = cls, Scale = info.Scale * Config.ShipUnit };
            sm.Root = new GameObject($"Nave ({info.Label})");
            sm.Model = sm.Root.transform;
            FillLayout(sm);
            return sm;
        }

        /// <summary>Rough solid test for cannon hits: is this ship-local point (metres) inside the hull or castle?</summary>
        public static bool InsideHull(ShipModel sm, Vector3 local, float margin)
        {
            var p = local / sm.Scale; float m = margin / sm.Scale;
            float t = p.z / L + .5f;
            if (t < -m / L || t > 1 + m / L) return false;
            t = Mathf.Clamp01(t);
            float w = W(t) + m;
            if (Mathf.Abs(p.x) > w) return false;
            float top = Lift(t) + .5f + m;
            if (SystemGenerator.Classes[sm.Class].Masts > 1 && sm.Class != ShipClass.Bote && p.z > 4.05f && p.z < 6.75f && Mathf.Abs(p.x) < 1.3f) top = 1.75f + m;
            return p.y < top && p.y > Lift(t) - D(t) * HullDepth - m;
        }

        // Walkable deck as a height field in ship-local metres. Returns false when off the deck.
        // the stern castle: walls on three sides, stairs up on the port side of its front wall (design units)
        public const float CastleZ0 = 4.05f, CastleZ1 = 6.75f, CastleHalfW = 1.25f, CastleTop = 1.71f;
        static bool HasCastle(ShipModel sm) => SystemGenerator.Classes[sm.Class].Masts > 1 && sm.Class != ShipClass.Bote;

        /// <summary>Walkable deck height. feetY (ship-local metres) lets the castle act as a wall for someone on the main deck.</summary>
        // Solid masts, cabins, castles, cannons, crates and rails for whoever walks the deck: mesh colliders from the art
        // ship's solid sub-meshes (no ropes, sails, glass or lanterns, which you walk past). Queried by PirateNet only.
        static readonly string[] softSlots = { "Rope", "SolarSail", "Cloth", "FinSail", "Glass", "Lantern", "EngineCore" };
        static void AddDeckColliders(GameObject art)
        {
            foreach (var mf in art.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                if (!mesh || !mr || !mesh.isReadable || mf.name.Contains("LOD1")) continue;
                var mats = mr.sharedMaterials; var tris = new List<int>();
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    string n = sub < mats.Length && mats[sub] ? mats[sub].name : "";
                    bool soft = false; foreach (var k in softSlots) if (n.Contains(k)) { soft = true; break; }
                    if (!soft) tris.AddRange(mesh.GetTriangles(sub));
                }
                if (tris.Count == 0) continue;
                var cm = new Mesh { name = mesh.name + " (colisão)", indexFormat = mesh.vertexCount > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                cm.SetVertices(mesh.vertices); cm.SetTriangles(tris, 0);
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = cm;
            }
            if (!art.GetComponent<Rigidbody>()) { var rb = art.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false; }   // moving colliders stay cheap
        }

        public static bool DeckHeight(ShipModel sm, Vector3 local, out float height, out Vector3 clamped, float feetY = float.MaxValue)
        {
            float s = sm.Scale; var p = local / s;
            float t = p.z / L + .5f;
            clamped = local; height = 0;
            if (t < .04f || t > .985f) return false;
            float w = W(t) - .12f;
            if (Mathf.Abs(p.x) > w + .35f) return false;               // stepped over the rail: you fall off
            p.x = Mathf.Clamp(p.x, -w, w);                             // rails keep you on board unless you jump them
            float h = Lift(t);
            if (HasCastle(sm))
            {
                // stairs: a ramp on the port side just in front of the castle
                if (p.x < -CastleHalfW + .7f && p.x > -CastleHalfW && p.z > CastleZ0 - .65f && p.z <= CastleZ0)
                    h = Mathf.Lerp(Lift(Tz(CastleZ0 - .65f)), CastleTop, (p.z - (CastleZ0 - .65f)) / .65f);
                else if (Mathf.Abs(p.x) < CastleHalfW && p.z > CastleZ0 && p.z < CastleZ1)
                {
                    if (feetY / s < CastleTop - .45f)
                    {
                        // below the roof: the castle is a wall, step back out by the nearest side
                        float dFront = p.z - CastleZ0, dBack = CastleZ1 - p.z, dSide = CastleHalfW - Mathf.Abs(p.x);
                        if (dFront <= dSide && dFront <= dBack) p.z = CastleZ0 - .02f;
                        else if (dBack <= dSide) p.z = CastleZ1 + .02f;
                        else p.x = Mathf.Sign(p.x) * (CastleHalfW + .02f);
                        h = Lift(Mathf.Clamp(p.z / L + .5f, 0, 1));
                    }
                    else h = CastleTop;   // castle roof
                }
            }
            foreach (var m in sm.Masts) { var d = new Vector2(p.x * s - m.x, p.z * s - m.y); if (d.magnitude < .35f * s * .4f + .3f) { var push = d.normalized * (.35f * s * .4f + .3f); p.x = (m.x + push.x) / s; p.z = (m.y + push.y) / s; } }
            clamped = new Vector3(p.x * s, local.y, p.z * s);
            height = h * s;
            return true;
        }
    }
}

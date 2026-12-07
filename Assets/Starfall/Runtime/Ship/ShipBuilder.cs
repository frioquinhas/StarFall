// Original "sky-galleon" ships: wooden U-hull with copper ribs, solar sails on masts, a stern castle,
// outrigger engine pods and a glowing crystal gravity keel. Built procedurally from a class + paint seed.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.Ship
{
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
    }

    public static class ShipBuilder
    {
        public const float L = 14f;
        public static float W(float t) => 2.1f * Mathf.Sqrt(Mathf.Max(0, t)) * (1 - .35f * t * t);
        public static float D(float t) => 1.7f * Mathf.Pow(Mathf.Max(0, t), .35f) * (1 - .25f * t);
        public static float Lift(float t) => .9f * Mathf.Pow(1 - t, 3);

        static readonly Dictionary<Faction, (uint sail, uint stripe, uint hull, bool hasStripe)> Paint = new()
        {
            { Faction.Livre, (0xffd890, 0, 0xffffff, false) },
            { Faction.Coroa, (0xe8eef8, 0x2a4a9a, 0xd8c8b8, true) },
            { Faction.Companhia, (0xf4ead2, 0xb03a2e, 0xe0c8a8, true) },
            { Faction.Irmandade, (0x4a3448, 0xc8402e, 0x8a6a58, true) },
        };

        public static ShipModel Build(ShipClass cls, Faction faction, int paintSeed)
        {
            var info = SystemGenerator.Classes[cls];
            var pr = new Rng((uint)paintSeed + 17u);
            var paint = Paint[faction];
            var sm = new ShipModel { Class = cls, Scale = info.Scale * Config.ShipUnit };
            sm.Root = new GameObject($"Nave ({info.Label})");
            var model = new GameObject("Modelo").transform; model.SetParent(sm.Root.transform, false); model.localScale = Vector3.one * sm.Scale; sm.Model = model;

            var parts = new Dictionary<Material, List<CombineInstance>>();
            void Add(Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3? scale = null)
            {
                if (!parts.TryGetValue(mat, out var list)) parts[mat] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(pos, rot, scale ?? Vector3.one) });
            }

            var hullTint = Color.Lerp(Colors.Hex(paint.hull), Color.white, .4f) * (.9f + pr.Next() * .2f); hullTint.a = 1;
            var wood = Mats.Lit(hullTint, .25f, 0, TextureGen.Wood());
            var deckWood = Mats.Lit(new Color(.85f, .75f, .62f), .2f, 0, TextureGen.Wood());
            var dark = Mats.Lit(new Color(.23f, .14f, .08f), .2f);
            var brass = Mats.Lit(new Color(.79f, .54f, .23f), .7f, 1);
            var iron = Mats.Lit(new Color(.29f, .31f, .35f), .55f, .9f);
            var windows = Mats.Lit(new Color(.2f, .1f, 0)); Mats.SetEmissive(windows, new Color(1f, .62f, .25f) * 6f);
            Color? stripe = paint.hasStripe ? Colors.Hex(paint.stripe) : null;
            sm.SailMat = Mats.Lit(Color.white, .15f, 0, TextureGen.Sail(Colors.Hex(paint.sail), stripe));
            sm.SailMat.SetFloat("_DoubleSidedEnable", 1); Mats.SetEmissive(sm.SailMat, new Color(1f, .7f, .35f) * (faction == Faction.Irmandade ? .04f : .12f), sm.SailMat.GetTexture("_BaseColorMap"));

            // hull: U-shaped sections along the keel, bow at -Z
            var hb = new MeshBuilder();
            hb.Grid(48, 20, (u, v) => { float t = Mathf.Max(.002f, u), a = Mathf.PI * v; return new Vector3(W(t) * Mathf.Cos(a), -D(t) * Mathf.Sin(a) + Lift(t), (t - .5f) * L); }, (u, v) => new Vector2(u * 3, v * 1.5f), true);
            Add(hb.ToMesh("hull", true), wood, Vector3.zero, Quaternion.identity);
            // deck
            var db = new MeshBuilder();
            db.Grid(48, 6, (u, v) => { float t = Mathf.Max(.002f, u); return new Vector3((1 - 2 * v) * W(t), Lift(t) - .02f, (t - .5f) * L); }, (u, v) => new Vector2(v * 1.2f, u * 6));
            Add(db.ToMesh("deck", true), deckWood, Vector3.zero, Quaternion.identity);
            // ribs and gunwale rails
            var ribMat = cls == ShipClass.Fragata ? iron : brass;
            var rib = MeshGen.TorusArc(1, .06f, 6, 20, Mathf.PI);
            for (int k = 1; k < 7; k++) { float t = k / 7.2f + .04f; Add(rib, ribMat, new Vector3(0, Lift(t), (t - .5f) * L), Quaternion.Euler(0, 0, 180), new Vector3(W(t) + .02f, D(t) + .02f, 1)); }
            for (int s = -1; s <= 1; s += 2)
            {
                var pts = new List<Vector3>(); for (int i = 0; i <= 40; i++) { float t = Mathf.Max(.002f, i / 40f); pts.Add(new Vector3(s * W(t), Lift(t) + .35f, (t - .5f) * L)); }
                Add(MeshGen.Tube(pts, .07f, 5), brass, Vector3.zero, Quaternion.identity);
                // rail posts
                for (int i = 2; i <= 38; i += 3) { float t = i / 40f; Add(MeshGen.Cylinder(.04f, .04f, .35f, 5, false), dark, new Vector3(s * W(t), Lift(t) + .17f, (t - .5f) * L), Quaternion.identity); }
            }
            if (cls == ShipClass.Fragata)
                for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 5; k++) { float t = .35f + k * .12f; Add(MeshGen.Box(new Vector3(.08f, .9f, 1.5f)), iron, new Vector3(s * (W(t) - .05f), Lift(t) - .5f, (t - .5f) * L), Quaternion.Euler(0, 0, s * 14)); }
            // stern castle
            if (info.Masts > 1)
            {
                Add(MeshGen.Box(new Vector3(2.4f, 1.6f, 2.6f)), wood, new Vector3(0, .8f, 5.4f), Quaternion.identity);
                Add(MeshGen.Box(new Vector3(2.7f, .12f, 2.9f)), brass, new Vector3(0, 1.65f, 5.4f), Quaternion.identity);
                for (int k = -1; k <= 1; k++) Add(MeshGen.Box(new Vector3(.45f, .55f, .05f)), windows, new Vector3(k * .7f, .9f, 6.72f), Quaternion.identity);
                for (int s = -1; s <= 1; s += 2) for (int k = 0; k < 2; k++) Add(MeshGen.Box(new Vector3(.05f, .4f, .4f)), windows, new Vector3(s * 1.22f, .9f, 4.8f + k * 1.1f), Quaternion.identity);
                // door to the cabin
                Add(MeshGen.Box(new Vector3(.6f, 1.0f, .05f)), dark, new Vector3(0, .5f, 4.08f), Quaternion.identity);
            }
            // masts, yards, solar sails
            var layout = info.Masts == 1 ? new[] { (-1f, 10f, 1f) } : new[] { (-3.8f, 8.5f, .8f), (-.6f, 10.5f, 1f), (3.3f, 7.5f, .75f) };
            foreach (var (z, h, sc) in layout)
            {
                Add(MeshGen.Cylinder(.11f, .17f, h, 8), dark, new Vector3(0, h / 2 + .3f, z), Quaternion.identity);
                Add(MeshGen.Sphere(.22f, 10, 6), brass, new Vector3(0, h + .35f, z), Quaternion.identity);
                sm.Masts.Add(new Vector2(0, z * sm.Scale));
                foreach (var (y, w, hh) in new[] { (h * .42f, 5.6f * sc, 2.9f * sc), (h * .78f, 4.2f * sc, 2.3f * sc) })
                {
                    Add(MeshGen.Cylinder(.06f, .06f, w + .6f, 6), dark, new Vector3(0, y + hh / 2 + .05f, z), Quaternion.Euler(0, 0, 90));
                    Add(MeshGen.Sail(w, hh, .55f * sc), sm.SailMat, new Vector3(0, y, z + .15f), Quaternion.identity);
                }
            }
            // bowsprit + lantern + jib
            Add(MeshGen.Cylinder(.06f, .13f, 5, 6), dark, new Vector3(0, 1.4f, -8.4f), Quaternion.Euler(-70, 0, 0));
            var lantern = Mats.Glow(new Color(1f, .82f, .48f) * 8f);
            Add(MeshGen.Sphere(.22f, 10, 8), lantern, new Vector3(0, 2.25f, -10.7f), Quaternion.identity);
            Add(MeshGen.Extrude(new[] { new Vector2(0, 0), new Vector2(4.6f, 0), new Vector2(0, 6) }, .02f), sm.SailMat, new Vector3(0, 1.1f, -3.6f), Quaternion.Euler(0, 90, 0));
            // bow cannons
            for (int s = -1; s <= 1; s += 2) Add(MeshGen.Cylinder(.12f, .16f, 1.4f, 8), iron, new Vector3(s * .7f, .45f, -5.2f), Quaternion.Euler(90, 0, 0));
            // helm: a ship's wheel on a pedestal
            float helmZ = info.Masts > 1 ? 2.2f : 3.2f, helmT = helmZ / L + .5f, helmY = Lift(helmT);
            Add(MeshGen.Cylinder(.08f, .12f, .9f, 8), dark, new Vector3(0, helmY + .45f, helmZ), Quaternion.identity);
            Add(MeshGen.TorusArc(.45f, .04f, 6, 24, Mathf.PI * 2), brass, new Vector3(0, helmY + 1.05f, helmZ - .1f), Quaternion.identity);
            for (int k = 0; k < 8; k++) Add(MeshGen.Cylinder(.02f, .02f, 1.15f, 4, false), dark, new Vector3(0, helmY + 1.05f, helmZ - .1f), Quaternion.Euler(0, 0, k * 22.5f));
            sm.HelmLocal = new Vector3(0, helmY, helmZ + .6f) * sm.Scale;
            sm.BoardLocal = new Vector3(.8f, helmY, helmZ + .6f) * sm.Scale;
            // crystal gravity keel
            var keelOutline = new List<Vector2>();
            for (int i = 0; i <= 12; i++) { float t = i / 12f; var a = new Vector2(-5, 0); var c = new Vector2(-1, -3.4f); var b = new Vector2(4.5f, -1.2f); keelOutline.Add((1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b); }
            keelOutline.Add(new Vector2(5.2f, 0));
            sm.KeelMat = Mats.LitTransparent(new Color(.05f, .25f, .25f, .85f), null, .9f);
            Mats.SetEmissive(sm.KeelMat, new Color(.37f, .88f, .78f) * 4f);
            Add(MeshGen.Extrude(keelOutline, .16f), sm.KeelMat, new Vector3(0, -1.35f, .4f), Quaternion.Euler(0, 90, 0));
            // engine pods
            for (int s = -1; s <= 1; s += 2)
            {
                Add(MeshGen.Box(new Vector3(2.6f, .14f, .5f)), brass, new Vector3(s * 2.4f, .1f, 4.6f), Quaternion.Euler(0, 0, s * -14));
                Add(MeshGen.Cylinder(.55f, .7f, 3.4f, 14), iron, new Vector3(s * 3.7f, -.25f, 4.8f), Quaternion.Euler(90, 0, 0));
                foreach (var zz in new[] { 3.4f, 4.8f, 6.2f }) Add(MeshGen.TorusArc(.66f, .07f, 5, 18, Mathf.PI * 2), brass, new Vector3(s * 3.7f, -.25f, zz), Quaternion.identity);
                Add(MeshGen.Sphere(.55f, 12, 8), brass, new Vector3(s * 3.7f, -.25f, 3.1f), Quaternion.identity);
            }
            // nav lights
            Add(MeshGen.Sphere(.12f, 6, 5), Mats.Glow(new Color(1, .19f, .12f) * 10), new Vector3(-2.05f, .4f, -1), Quaternion.identity);
            Add(MeshGen.Sphere(.12f, 6, 5), Mats.Glow(new Color(.12f, 1, .38f) * 10), new Vector3(2.05f, .4f, -1), Quaternion.identity);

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
            // engine flames (separate, they scale with thrust)
            sm.FlameMat = Mats.Glow(new Color(.5f, .9f, 1f) * 6f);
            var cone = MeshGen.Cylinder(0, .5f, 3, 12, false);
            foreach (var (pos, r) in new[] { (new Vector3(-3.7f, -.25f, 6.5f), 1f), (new Vector3(3.7f, -.25f, 6.5f), 1f), (new Vector3(0, .2f, 6.9f), .8f) })
            {
                var pivot = new GameObject("Chama").transform; pivot.SetParent(model, false); pivot.localPosition = pos;
                var f = new GameObject("Cone"); f.transform.SetParent(pivot, false); f.transform.localRotation = Quaternion.Euler(90, 0, 0); f.transform.localPosition = new Vector3(0, 0, 1.5f); f.transform.localScale = Vector3.one * r;
                f.AddComponent<MeshFilter>().sharedMesh = cone; f.AddComponent<MeshRenderer>().sharedMaterial = sm.FlameMat;
                sm.Flames.Add(pivot);
            }
            sm.Radius = 9f * sm.Scale;
            return sm;
        }

        // Gameplay data without any meshes (used by headless servers)
        public static ShipModel Layout(ShipClass cls)
        {
            var info = SystemGenerator.Classes[cls];
            var sm = new ShipModel { Class = cls, Scale = info.Scale * Config.ShipUnit };
            sm.Root = new GameObject($"Nave ({info.Label})");
            sm.Model = sm.Root.transform;
            float helmZ = info.Masts > 1 ? 2.2f : 3.2f, helmY = Lift(helmZ / L + .5f);
            sm.HelmLocal = new Vector3(0, helmY, helmZ + .6f) * sm.Scale;
            sm.BoardLocal = new Vector3(.8f, helmY, helmZ + .6f) * sm.Scale;
            var layout = info.Masts == 1 ? new[] { -1f } : new[] { -3.8f, -.6f, 3.3f };
            foreach (var z in layout) sm.Masts.Add(new Vector2(0, z * sm.Scale));
            sm.Radius = 9f * sm.Scale;
            return sm;
        }

        // Walkable deck as a height field in ship-local metres. Returns false when off the deck.
        public static bool DeckHeight(ShipModel sm, Vector3 local, out float height, out Vector3 clamped)
        {
            float s = sm.Scale; var p = local / s;
            float t = p.z / L + .5f;
            clamped = local; height = 0;
            if (t < .04f || t > .985f) return false;
            float w = W(t) - .12f;
            if (Mathf.Abs(p.x) > w + .35f) return false;               // stepped over the rail: you fall off
            p.x = Mathf.Clamp(p.x, -w, w);                             // rails keep you on board unless you jump them
            float h = Lift(t);
            if (SystemGenerator.Classes[sm.Class].Masts > 1 && Mathf.Abs(p.x) < 1.25f && p.z > 4.05f && p.z < 6.75f) h = 1.71f; // castle roof
            foreach (var m in sm.Masts) { var d = new Vector2(p.x * s - m.x, p.z * s - m.y); if (d.magnitude < .35f * s * .4f + .3f) { var push = d.normalized * (.35f * s * .4f + .3f); p.x = (m.x + push.x) / s; p.z = (m.y + push.y) / s; } }
            clamped = new Vector3(p.x * s, local.y, p.z * s);
            height = h * s;
            return true;
        }
    }
}

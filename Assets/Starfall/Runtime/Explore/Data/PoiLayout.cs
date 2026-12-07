// The physical layout of a point of interest: which pieces stand where. Pure data shared by the
// headless server (for collisions and bolt hits) and by clients (PoiBuilder turns pieces into meshes).
using System.Collections.Generic;
using Starfall.Core;
using UnityEngine;

namespace Starfall.Explore
{
    public enum PieceKind : byte
    {
        Pillar, BrokenPillar, Wall, Arch, Altar, Stairs, Rock, Boulder, CaveShell, Crystal, Hut, Antenna, Lantern,
        HullSection, Mast, Rib, Monolith, StoneMarker, DigMound, Egg, BoneArch, Skull, Banner, Tent, Campfire
    }

    public struct Piece
    {
        public PieceKind Kind; public Vector3 Local; public Vector3 Size; public float Yaw, Tilt; public bool Solid; public int Variant;
    }

    public static class PoiLayout
    {
        static readonly Dictionary<ulong, List<Piece>> cache = new();

        public static List<Piece> Of(Poi poi)
        {
            if (cache.TryGetValue(poi.Id, out var list)) return list;
            list = Build(poi);
            if (cache.Count > 4096) cache.Clear();
            cache[poi.Id] = list;
            if (poi.Obstacles.Count == 0)
                foreach (var p in list) if (p.Solid && Mathf.Abs(p.Tilt) < 45) poi.Obstacles.Add(new Obstacle { Local = p.Local, Size = p.Size, Yaw = p.Yaw, Round = p.Kind is PieceKind.Pillar or PieceKind.BrokenPillar or PieceKind.Rock or PieceKind.Boulder or PieceKind.Mast or PieceKind.Monolith or PieceKind.Egg });
            return list;
        }

        static List<Piece> Build(Poi poi)
        {
            var r = new Rng(poi.Seed ^ 0x9E3779B9u);
            var L = new List<Piece>();
            void P(PieceKind k, Vector3 at, Vector3 size, float yaw = 0, bool solid = true, float tilt = 0, int variant = 0)
                => L.Add(new Piece { Kind = k, Local = at, Size = size, Yaw = yaw, Solid = solid, Tilt = tilt, Variant = variant });
            Vector3 Polar(float a, float d) => new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
            bool Clear(Vector3 at, float rad) { foreach (var c in poi.Containers) if ((c.Local - at).sqrMagnitude < rad * rad) return false; return true; }

            switch (poi.Type)
            {
                case PoiType.Ruinas:
                {
                    // a ring colonnade around a raised altar, half fallen; broken walls and an arch gate
                    int n = r.Int(7, 12); float rad = r.Range(9, 14);
                    for (int i = 0; i < n; i++)
                    {
                        float a = i / (float)n * Mathf.PI * 2; var at = Polar(a, rad);
                        if (r.Chance(.25f)) { P(PieceKind.Boulder, at + Polar(r.Range(0, 6.3f), 1.5f), new Vector3(1.2f, .8f, 2.6f), r.Range(0, 360), true, 80); continue; }   // fallen drum
                        bool broken = r.Chance(.4f);
                        P(broken ? PieceKind.BrokenPillar : PieceKind.Pillar, at, new Vector3(.9f, broken ? r.Range(1.5f, 4f) : r.Range(6f, 8f), .9f), r.Range(0, 360), true, r.Range(-4, 4));
                    }
                    P(PieceKind.Altar, Vector3.zero, new Vector3(4.5f, 1.1f, 4.5f), poi.Yaw, false);
                    P(PieceKind.Stairs, new Vector3(0, 0, -3.1f), new Vector3(2.4f, 1.1f, 1.8f), 0, false);
                    P(PieceKind.Arch, new Vector3(0, 0, -rad - 4), new Vector3(5f, 7f, 1.2f), 0);
                    for (int i = r.Int(2, 4); i > 0; i--) { var at = Polar(r.Range(0, 6.3f), r.Range(rad + 3, rad + 9)); if (Clear(at, 2)) P(PieceKind.Wall, at, new Vector3(r.Range(3, 7), r.Range(1.2f, 3.5f), .8f), r.Range(0, 360)); }
                    for (int i = r.Int(3, 6); i > 0; i--) P(PieceKind.Rock, Polar(r.Range(0, 6.3f), r.Range(4, rad + 10)), Vector3.one * r.Range(.4f, 1.2f), r.Range(0, 360), false);
                    P(PieceKind.Lantern, new Vector3(0, 1.1f, 0), Vector3.one, 0, false, 0, 1);
                    break;
                }
                case PoiType.Gruta:
                {
                    // a rock shell open to the south; crystals glow inside
                    P(PieceKind.CaveShell, new Vector3(0, 0, 6), new Vector3(16, 9, 18), 0, false);
                    // shell walls as obstacles so pirates walk in through the mouth
                    for (int i = 0; i < 9; i++) { float a = Mathf.Lerp(-.15f, Mathf.PI + .15f, i / 8f); var at = new Vector3(Mathf.Cos(a) * 8.2f, 0, 6 + Mathf.Sin(a) * 9.2f); P(PieceKind.Boulder, at, new Vector3(3.4f, 6f, 3.4f), r.Range(0, 360), true, 0, 1); }
                    for (int i = r.Int(4, 8); i > 0; i--) P(PieceKind.Crystal, new Vector3(r.Range(-6, 6), 0, r.Range(4, 13)), new Vector3(.5f, r.Range(.8f, 2.6f), .5f), r.Range(0, 360), false, r.Range(-25, 25));
                    for (int i = r.Int(4, 8); i > 0; i--) P(PieceKind.Boulder, Polar(r.Range(3.6f, 5.8f), r.Range(10, 18)), Vector3.one * r.Range(1.5f, 3.5f), r.Range(0, 360));
                    break;
                }
                case PoiType.Posto:
                {
                    int huts = r.Int(2, 4);
                    for (int i = 0; i < huts; i++) { var at = Polar(i / (float)huts * Mathf.PI * 2 + r.Range(-.3f, .3f), r.Range(9, 14)); P(PieceKind.Hut, at, new Vector3(r.Range(4, 6), 3.2f, r.Range(4, 7)), Mathf.Atan2(-at.x, -at.z) * Mathf.Rad2Deg); }
                    P(PieceKind.Antenna, new Vector3(r.Range(-3, 3), 0, r.Range(4, 7)), new Vector3(.4f, r.Range(10, 16), .4f), 0);
                    P(PieceKind.Campfire, Vector3.zero + new Vector3(2.5f, 0, 2.5f), Vector3.one, 0, false);
                    P(PieceKind.Lantern, new Vector3(-3, 2.4f, -3), Vector3.one, 0, false);
                    P(PieceKind.Banner, new Vector3(-6, 0, 4), new Vector3(.12f, 6, 2), r.Range(0, 360), false);
                    break;
                }
                case PoiType.Destrocos:
                {
                    // a galleon broken in two, half buried, ribs showing, mast fallen across
                    float yaw = r.Range(0, 360);
                    P(PieceKind.HullSection, new Vector3(0, 0, -7), new Vector3(7, 5, 12), yaw, true, r.Range(-18, 18), 0);
                    P(PieceKind.HullSection, Quaternion.Euler(0, yaw, 0) * new Vector3(1.5f, 0, 10), new Vector3(6, 4.5f, 9), yaw + r.Range(15, 40), true, r.Range(-25, 25), 1);
                    for (int i = 0; i < 5; i++) P(PieceKind.Rib, Quaternion.Euler(0, yaw, 0) * new Vector3(0, 0, 1 + i * 1.3f), new Vector3(6, 4, .3f), yaw, false);
                    P(PieceKind.Mast, Quaternion.Euler(0, yaw + 70, 0) * new Vector3(0, .5f, 9), new Vector3(.45f, 18, .45f), yaw + 70, true, 86);
                    P(PieceKind.Banner, Quaternion.Euler(0, yaw + 70, 0) * new Vector3(0, .6f, 17), new Vector3(.1f, 3, 4), yaw, false, 80);
                    for (int i = r.Int(4, 8); i > 0; i--) P(PieceKind.Rock, Polar(r.Range(0, 6.3f), r.Range(6, 18)), Vector3.one * r.Range(.5f, 1.5f), r.Range(0, 360), false);
                    break;
                }
                case PoiType.Esconderijo:
                    for (int i = 0; i < 8; i++) { float a = i / 8f * Mathf.PI * 2; P(PieceKind.StoneMarker, Polar(a, 3.2f), new Vector3(.5f, .4f, .5f), r.Range(0, 360), false); }
                    P(PieceKind.DigMound, Vector3.zero, new Vector3(2.4f, .5f, 2.4f), 45, false);
                    P(PieceKind.Skull, new Vector3(4.5f, 0, 1), Vector3.one * .6f, r.Range(0, 360), false);
                    P(PieceKind.Mast, new Vector3(-4, 0, -2), new Vector3(.15f, 2.6f, .15f), 0, false, 8);   // a planted cutlass-like marker post
                    break;
                case PoiType.Covil:
                {
                    // ribs of a giant beast form gates; skulls; the treasure lies at the back
                    for (int i = 0; i < 5; i++) P(PieceKind.BoneArch, new Vector3(0, 0, -16 + i * 8), new Vector3(20 - i * 1.5f, 14 - i, 1.2f), 0, false);
                    for (int i = 0; i < 12; i++) { float a = Mathf.Lerp(.25f, Mathf.PI * 2 - .25f, i / 11f) - Mathf.PI / 2; P(PieceKind.Boulder, Polar(a, 34), new Vector3(6, 9, 6), r.Range(0, 360), true, 0, 1); }
                    for (int i = 0; i < 6; i++) P(PieceKind.Skull, Polar(r.Range(0, 6.3f), r.Range(8, 28)), Vector3.one * r.Range(.8f, 2.4f), r.Range(0, 360), false);
                    P(PieceKind.Lantern, new Vector3(0, 3, 17), Vector3.one * 2, 0, false, 0, 2);
                    break;
                }
                case PoiType.Ninho:
                    for (int i = r.Int(5, 9); i > 0; i--) P(PieceKind.Egg, Polar(r.Range(0, 6.3f), r.Range(.5f, 3)), new Vector3(.7f, 1f, .7f), r.Range(0, 360), false, r.Range(-15, 15));
                    for (int i = 0; i < 10; i++) { float a = i / 10f * Mathf.PI * 2; P(PieceKind.Rock, Polar(a, 4.5f), new Vector3(1.4f, .7f, 1.4f), r.Range(0, 360), false); }
                    break;
                case PoiType.Acampamento:
                {
                    int tents = r.Int(3, 5);
                    for (int i = 0; i < tents; i++) { var at = Polar(i / (float)tents * Mathf.PI * 2 + r.Range(-.25f, .25f), r.Range(10, 15)); P(PieceKind.Tent, at, new Vector3(r.Range(3.5f, 5f), r.Range(2.6f, 3.4f), r.Range(3.5f, 5f)), Mathf.Atan2(-at.x, -at.z) * Mathf.Rad2Deg, true); }
                    P(PieceKind.Campfire, Vector3.zero, Vector3.one, 0, false);
                    P(PieceKind.Banner, new Vector3(r.Range(-3, 3), 0, -10), new Vector3(.12f, 7, 2.4f), r.Range(0, 360), false);
                    P(PieceKind.Banner, new Vector3(r.Range(-3, 3), 0, 10), new Vector3(.12f, 6, 2f), r.Range(0, 360), false);
                    for (int i = r.Int(2, 4); i > 0; i--) P(PieceKind.Lantern, Polar(r.Range(0, 6.3f), r.Range(5, 9)), Vector3.one, 0, false);
                    for (int i = r.Int(3, 6); i > 0; i--) P(PieceKind.Skull, Polar(r.Range(0, 6.3f), r.Range(16, 22)), Vector3.one * r.Range(.4f, .7f), r.Range(0, 360), false);   // trophies on the way in
                    break;
                }
                case PoiType.Monolito:
                    P(PieceKind.Monolith, Vector3.zero, new Vector3(1.6f, r.Range(7, 11), .9f), poi.Yaw, true, r.Range(-6, 6));
                    for (int i = 0; i < 4; i++) P(PieceKind.StoneMarker, Polar(i * Mathf.PI / 2 + .78f, 4), new Vector3(.8f, 1.2f, .8f), r.Range(0, 360), false);
                    break;
            }
            return L;
        }
    }
}

// Points of interest on planet surfaces. The surface is split into cube-sphere cells of roughly fixed
// size in metres, so the same code works for today's small worlds and for real-scale planets later.
// Each cell is generated alone from (seed, planet, face, i, j): only the cells around a player are ever
// built, and revisiting a place always gives the same ruins, chests and creatures.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.Explore
{
    public enum PoiType : byte { Ruinas, Gruta, Posto, Destrocos, Esconderijo, Covil, Ninho, Monolito, Manada, Acampamento, Jazida }
    public enum ContainerKind : byte { Caixote, Bau, Urna, Cofre, Tesouro, Carcaca, Veio }

    public struct CellKey : System.IEquatable<CellKey>
    {
        public byte Face; public int I, J;
        public CellKey(int f, int i, int j) { Face = (byte)f; I = i; J = j; }
        public bool Equals(CellKey o) => Face == o.Face && I == o.I && J == o.J;
        public override bool Equals(object o) => o is CellKey k && Equals(k);
        public override int GetHashCode() => (Face * 73856093) ^ (I * 19349663) ^ (J * 83492791);
        public override string ToString() => $"{Face}:{I}:{J}";
    }

    public sealed class ContainerSpot { public ulong Id; public ContainerKind Kind; public int Tier; public Vector3 Local; public float Yaw; public bool Dig; public ushort Yield; }   // Yield: the resource a vein gives
    public sealed class CreatureSpot { public ulong Id; public int Species; public Vector3 Local; }
    public sealed class Obstacle { public Vector3 Local; public Vector3 Size; public float Yaw; public bool Round; }   // in the POI's tangent frame; Size.y is the height

    public sealed class Poi
    {
        public ulong Id; public PoiType Type; public int Planet; public CellKey Cell;
        public Vector3 Dir; public float Yaw; public float Radius;
        public string Name, Lore; public int Danger; public uint Seed;
        public readonly List<ContainerSpot> Containers = new();
        public readonly List<CreatureSpot> Creatures = new();
        public readonly List<Obstacle> Obstacles = new();   // filled by PoiBuilder.Layout (shared by server and clients)
        public bool Discoverable => Type != PoiType.Manada && Type != PoiType.Jazida;
    }

    public static class PoiGen
    {
        static readonly Vector3[] FaceN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        static readonly Vector3[] FaceU = { Vector3.forward, Vector3.back, Vector3.right, Vector3.right, Vector3.left, Vector3.right };
        static readonly Vector3[] FaceV = { Vector3.up, Vector3.up, Vector3.forward, Vector3.back, Vector3.up, Vector3.up };

        public static float CellSize(float radius) => Mathf.Clamp(radius * .35f, 140f, 800f);
        public static int CellsPerFace(float radius) => Mathf.Max(1, Mathf.CeilToInt(Mathf.PI * .5f * radius / CellSize(radius)));

        /// <summary>Unit direction from cube face coordinates s,t in [-1,1] (tangent-warped for even cells).</summary>
        public static Vector3 FaceDir(int face, float s, float t)
        {
            float a = Mathf.Tan(s * Mathf.PI * .25f), b = Mathf.Tan(t * Mathf.PI * .25f);
            return (FaceN[face] + FaceU[face] * a + FaceV[face] * b).normalized;
        }

        public static CellKey CellOf(Vector3 dir, int n)
        {
            float ax = Mathf.Abs(dir.x), ay = Mathf.Abs(dir.y), az = Mathf.Abs(dir.z);
            int face = ax >= ay && ax >= az ? (dir.x > 0 ? 0 : 1) : ay >= az ? (dir.y > 0 ? 2 : 3) : (dir.z > 0 ? 4 : 5);
            float d = Vector3.Dot(dir, FaceN[face]);
            float a = Vector3.Dot(dir, FaceU[face]) / d, b = Vector3.Dot(dir, FaceV[face]) / d;
            float s = Mathf.Atan(a) / (Mathf.PI * .25f), t = Mathf.Atan(b) / (Mathf.PI * .25f);
            int i = Mathf.Clamp(Mathf.FloorToInt((s + 1) * .5f * n), 0, n - 1), j = Mathf.Clamp(Mathf.FloorToInt((t + 1) * .5f * n), 0, n - 1);
            return new CellKey(face, i, j);
        }

        /// <summary>Planet-local rotation whose up is dir, turned by yaw degrees around it.</summary>
        public static Quaternion Frame(Vector3 dir, float yaw)
        {
            var refAxis = Mathf.Abs(dir.y) < .95f ? Vector3.up : Vector3.forward;
            var fwd = Vector3.ProjectOnPlane(refAxis, dir).normalized;
            return Quaternion.AngleAxis(yaw, dir) * Quaternion.LookRotation(fwd, dir);
        }

        /// <summary>Cells whose centres may hold POIs within range metres of dir on the surface.</summary>
        public static HashSet<CellKey> CellsAround(Vector3 dir, float radius, float range)
        {
            var set = new HashSet<CellKey>(); int n = CellsPerFace(radius);
            float cs = CellSize(radius); int steps = Mathf.CeilToInt(range / (cs * .5f));
            var f = Frame(dir, 0); var east = f * Vector3.right; var north = f * Vector3.forward;
            for (int x = -steps; x <= steps; x++) for (int y = -steps; y <= steps; y++)
            {
                var off = (east * x + north * y) * (cs * .5f);
                if (off.magnitude > range + cs) continue;
                var p = (dir * radius + off).normalized;
                set.Add(CellOf(p, n));
            }
            return set;
        }

        static ulong Id(int planet, CellKey k, int slot) => ((ulong)(uint)Rng.Hash($"{planet}/{k}") << 16) | ((ulong)(planet & 0xFF) << 8) | (uint)slot;

        public static Vector3 LairDir(string seed, int planet)
        {
            var r = Rng.Stream(seed, "lair" + planet);
            return new Vector3(r.Range(-1, 1), r.Range(-1, 1), r.Range(-1, 1)).normalized;
        }

        /// <summary>All POIs of one cell. Container and creature ids are unique in the system and stable.</summary>
        public static List<Poi> Cell(string seed, PlanetInfo p, float radius, CellKey k)
        {
            var list = new List<Poi>();
            if (!CreatureGen.Landable(p)) return list;
            int n = CellsPerFace(radius);
            var r = Rng.Stream(seed, $"poi{p.Index}:{k}");
            int danger = CreatureGen.DangerLevel(p);
            var species = CreatureGen.ForPlanet(seed, p);
            int slot = 0;

            Vector3 Place(float lo = .2f, float hi = .8f)
            {
                float s = (k.I + r.Range(lo, hi)) / n * 2 - 1, t = (k.J + r.Range(lo, hi)) / n * 2 - 1;
                return FaceDir(k.Face, s, t);
            }

            // the planet's one colossus lair lives in the cell its direction falls into
            var lairDir = LairDir(seed, p.Index);
            if (CellOf(lairDir, n).Equals(k))
            {
                var boss = CreatureGen.Boss(seed, p);
                var poi = New(PoiType.Covil, lairDir, LoreGen.LairName(r, boss.Name.Split(',')[0]), $"Ossos de navios à entrada. {boss.Desc}", 3, 46f);
                poi.Creatures.Add(new CreatureSpot { Id = Id(p.Index, k, 200), Species = boss.Index, Local = new Vector3(0, 0, 8) });
                AddBox(poi, ContainerKind.Tesouro, 4, new Vector3(-6, 0, 18));
                AddBox(poi, ContainerKind.Cofre, 3, new Vector3(7, 0, 17));
                list.Add(poi);
            }

            int count = r.Chance(.6f) ? (r.Chance(.25f) ? 2 : 1) : 0;
            for (int c = 0; c < count; c++)
            {
                var type = PickType(r, p.Type, danger);
                var dir = Place();
                Poi poi;
                switch (type)
                {
                    case PoiType.Ruinas:
                        poi = New(type, dir, LoreGen.RuinName(r), LoreGen.RuinLore(r), danger, r.Range(18, 30));
                        AddBox(poi, ContainerKind.Urna, 1 + danger / 2, Ring(r, 4, 9));
                        if (r.Chance(.6f)) AddBox(poi, ContainerKind.Urna, 1, Ring(r, 6, 12));
                        if (r.Chance(.35f + danger * .1f)) AddBox(poi, ContainerKind.Cofre, 2 + danger / 2, new Vector3(0, 0, 0));
                        if (r.Chance(.5f)) AddPack(poi, species, Temper.Territorial, r.Int(1, 2), 14);
                        break;
                    case PoiType.Gruta:
                        poi = New(type, dir, LoreGen.CaveName(r), "Uma boca de rocha escura. Lá dentro brilham cristais.", danger, 20);
                        AddBox(poi, ContainerKind.Bau, 1 + danger / 2, new Vector3(r.Range(-3, 3), 0, 9));
                        if (r.Chance(.5f)) AddBox(poi, ContainerKind.Urna, 1, new Vector3(r.Range(-4, 4), 0, 6));
                        if (r.Chance(.55f)) AddPack(poi, species, Temper.Predador, r.Int(1, 3), 4);
                        break;
                    case PoiType.Posto:
                        poi = New(type, dir, LoreGen.OutpostName(r), "Cabanas de chapa, uma antena torta e caixotes que ninguém veio buscar.", danger, 22);
                        for (int i = r.Int(3, 6); i > 0; i--) AddBox(poi, ContainerKind.Caixote, 1, Ring(r, 3, 12));
                        if (r.Chance(.4f)) AddBox(poi, ContainerKind.Cofre, 2, new Vector3(0, 0, -4));
                        break;
                    case PoiType.Destrocos:
                        poi = New(type, dir, LoreGen.WreckName(r, out var wl), wl, danger, 28);
                        AddBox(poi, ContainerKind.Bau, 2, new Vector3(r.Range(-4, 4), 0, r.Range(-8, 8)));
                        for (int i = r.Int(1, 3); i > 0; i--) AddBox(poi, ContainerKind.Caixote, 1, Ring(r, 6, 14));
                        if (r.Chance(.3f)) AddPack(poi, species, Temper.Territorial, 1, 12);
                        break;
                    case PoiType.Esconderijo:
                        poi = New(type, dir, "Esconderijo pirata", LoreGen.CacheLore(r), danger, 10);
                        var t = AddBox(poi, ContainerKind.Tesouro, 2 + danger / 2 + (r.Chance(.15f) ? 1 : 0), Vector3.zero); t.Dig = true;
                        break;
                    case PoiType.Ninho:
                        var sp = species[2 + r.Int(0, CreatureGen.SpeciesPerPlanet - 3)];
                        poi = New(type, dir, LoreGen.NestName(r, sp.Name), $"{sp.Desc} Ovos do tamanho de barris.", danger, 16);
                        for (int i = r.Int(3, 5); i > 0; i--) poi.Creatures.Add(new CreatureSpot { Id = Id(p.Index, k, slot++), Species = sp.Index, Local = Ring(r, 3, 10) });
                        AddBox(poi, ContainerKind.Urna, 2, Vector3.zero);
                        break;
                    case PoiType.Monolito:
                        poi = New(type, dir, "Monólito " + SystemGenerator.Name(r, 2, 2), LoreGen.Inscription(r), danger, 8);
                        AddBox(poi, ContainerKind.Urna, 2, new Vector3(0, 0, 3));
                        break;
                    case PoiType.Acampamento:
                    {
                        var grunt = species[CreatureGen.RaiderIndex]; var chief = species[CreatureGen.RaiderIndex + 1];
                        poi = New(type, dir, $"Acampamento {grunt.Name.Split(' ')[1]}", $"Fumo, tendas remendadas e o cheiro a pólvora de éter. {grunt.Desc}", danger, 24);
                        int raiders = r.Int(2, 3 + danger);
                        for (int i = 0; i < raiders; i++) poi.Creatures.Add(new CreatureSpot { Id = Id(p.Index, k, slot++), Species = grunt.Index, Local = Ring(r, 4, 12) });
                        if (r.Chance(.4f + danger * .15f)) poi.Creatures.Add(new CreatureSpot { Id = Id(p.Index, k, slot++), Species = chief.Index, Local = new Vector3(0, 0, -6) });
                        for (int i = r.Int(2, 4); i > 0; i--) AddBox(poi, ContainerKind.Caixote, 1 + danger / 2, Ring(r, 5, 11));
                        AddBox(poi, ContainerKind.Bau, 2 + danger / 2, new Vector3(0, 0, -8));
                        break;
                    }
                    default:
                        var herd = species[r.Int(0, 1)];
                        poi = New(PoiType.Manada, dir, "Manada de " + herd.Name, herd.Desc, 0, 24);
                        for (int i = r.Int(3, 7); i > 0; i--) poi.Creatures.Add(new CreatureSpot { Id = Id(p.Index, k, slot++), Species = herd.Index, Local = Ring(r, 2, 14) });
                        break;
                }
                list.Add(poi);
            }
            // free-roaming fauna in most cells
            if (r.Chance(.55f))
            {
                var herd = species[r.Next() < .6f ? r.Int(0, 1) : r.Int(2, CreatureGen.SpeciesPerPlanet - 1)];
                var poi = New(PoiType.Manada, Place(.1f, .9f), "Manada de " + herd.Name, herd.Desc, 0, 24);
                int size = herd.Temper == Temper.Predador ? r.Int(1, 2) : r.Int(2, 5);
                for (int i = 0; i < size; i++) poi.Creatures.Add(new CreatureSpot { Id = Id(p.Index, k, slot++), Species = herd.Index, Local = Ring(r, 1, 12) });
                list.Add(poi);
            }
            // resource deposits scattered between the sights: veins to mine with E
            for (int d = r.Int(2, 4); d > 0; d--)
            {
                var poi = New(PoiType.Jazida, Place(.05f, .95f), "Jazida", "", 0, 6);
                ushort yield = LootGen.VeinResource(p.Type, r);
                for (int v = r.Int(1, 3); v > 0; v--)
                {
                    var c = AddBox(poi, ContainerKind.Veio, yield == ItemDb.Eter || yield == ItemDb.Coral || yield == ItemDb.SalNebular ? 2 : 1, v == 1 ? Vector3.zero : Ring(r, 1.5f, 4f));
                    c.Dig = true; c.Yield = yield;
                }
                list.Add(poi);
            }
            return list;

            Poi New(PoiType type, Vector3 dir, string name, string lore, int dg, float rad)
            {
                var poi = new Poi { Id = Id(p.Index, k, slot++), Type = type, Planet = p.Index, Cell = k, Dir = dir, Yaw = r.Range(0, 360), Name = name, Lore = lore, Danger = dg, Radius = rad, Seed = (uint)(r.Next() * uint.MaxValue) };
                return poi;
            }
            ContainerSpot AddBox(Poi poi, ContainerKind kind, int tier, Vector3 local)
            {
                var c = new ContainerSpot { Id = Id(p.Index, k, slot++), Kind = kind, Tier = Mathf.Clamp(tier, 1, 4), Local = local, Yaw = r.Range(0, 360) };
                poi.Containers.Add(c); return c;
            }
            void AddPack(Poi poi, List<Species> sps, Temper want, int num, float dist)
            {
                var sp = sps.Find(s => !s.Boss && !s.Ranged && s.Temper == want) ?? sps.Find(s => !s.Boss && !s.Ranged && s.Temper >= Temper.Territorial);
                if (sp == null) return;
                for (int i = 0; i < num; i++) poi.Creatures.Add(new CreatureSpot { Id = Id(p.Index, k, slot++), Species = sp.Index, Local = Ring(r, dist * .5f, dist) });
            }
        }

        static Vector3 Ring(Rng r, float min, float max) { float a = r.Range(0, Mathf.PI * 2), d = r.Range(min, max); return new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d); }

        static PoiType PickType(Rng r, PlanetType pt, int danger)
        {
            // weights: ruins, cave, outpost, wreck, cache, nest, monolith, herd, raider camp
            float[] w = { 3, 2.5f, 2, 2, 1.2f, .8f + danger * .5f, 1, 2, .6f + danger * .7f };
            switch (pt)
            {
                case PlanetType.Desertico: w[0] += 2; w[6] += 1; w[4] += .6f; break;
                case PlanetType.Gelado: w[2] += 1.5f; w[1] += 1; break;
                case PlanetType.Vulcanico: w[1] += 2; w[5] += 1; break;
                case PlanetType.Exotico: w[6] += 1.5f; w[7] += 1; break;
                case PlanetType.Oceanico: w[3] += 2; w[4] += 1; break;
                case PlanetType.Rochoso: w[2] += 2; w[3] += 2; w[7] = .3f; break;
                case PlanetType.Verdejante: w[7] += 2; w[0] += 1; break;
            }
            PoiType[] types = { PoiType.Ruinas, PoiType.Gruta, PoiType.Posto, PoiType.Destrocos, PoiType.Esconderijo, PoiType.Ninho, PoiType.Monolito, PoiType.Manada, PoiType.Acampamento };
            float sum = 0; foreach (var x in w) sum += x;
            float roll = r.Next() * sum;
            for (int i = 0; i < w.Length; i++) { roll -= w[i]; if (roll <= 0) return types[i]; }
            return PoiType.Ruinas;
        }
    }
}

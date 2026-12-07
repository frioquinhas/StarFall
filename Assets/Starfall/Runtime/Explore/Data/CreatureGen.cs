// Alien fauna per planet: a handful of species shaped by the world's type and danger, plus one
// legendary colossus that guards the planet's lair. Pure data from the seed; CreatureBuilder turns a
// species into a mesh and CreatureSim gives it behaviour.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.Explore
{
    public enum BodyPlan : byte { Quadrupede, Hexapode, Voador, Serpente, Colosso, Humanoide }
    public enum Temper : byte { Docil, Assustadico, Territorial, Predador }

    public sealed class Species
    {
        public int Planet, Index; public string Name, Desc; public BodyPlan Plan; public Temper Temper; public bool Boss;
        public float Size, Hp, Damage, Speed, AttackRange, AttackInterval, AggroRange;
        public Color Skin, Belly, Glow; public int Legs; public float Neck, Tail, Head, Horns, Bulk;
        public ushort Drop; public int DropMin, DropMax; public float FlyHeight;
        public uint LookSeed;
        public bool Ranged; public uint Weapon;   // humanoid raiders shoot blasters
    }

    public static class CreatureGen
    {
        public const int SpeciesPerPlanet = 6;
        public const int RaiderIndex = SpeciesPerPlanet + 1;   // 6 is the colossus, 7 the raider, 8 the raider chief
        static readonly Dictionary<string, List<Species>> cache = new();

        static readonly string[] SylA = { "gru", "vor", "ska", "mel", "tho", "bra", "quil", "zan", "oru", "fen", "lag", "kro", "sib", "nar", "py" };
        static readonly string[] SylB = { "mor", "lisco", "dente", "bico", "rápio", "galo", "tusk", "vaga", "cauda", "lume", "sarro", "pança" };

        public static int DangerLevel(PlanetInfo p) => p.Danger switch { "pacífico" => 0, "moderado" => 1, "perigoso" => 2, "mortal" => 3, _ => 1 };
        public static bool Landable(PlanetInfo p) => p != null && p.Type != PlanetType.Gasoso;

        static (Color a, Color b, Color glow) Palette(PlanetType t, Rng r) => t switch
        {
            PlanetType.Desertico => (Color.HSVToRGB(r.Range(.06f, .11f), r.Range(.35f, .6f), r.Range(.55f, .8f)), new Color(.95f, .86f, .7f), new Color(1f, .6f, .2f)),
            PlanetType.Gelado => (Color.HSVToRGB(r.Range(.52f, .62f), r.Range(.08f, .3f), r.Range(.7f, .95f)), new Color(.9f, .95f, 1f), new Color(.5f, .85f, 1f)),
            PlanetType.Vulcanico => (Color.HSVToRGB(r.Range(.0f, .05f), r.Range(.4f, .7f), r.Range(.15f, .35f)), new Color(.3f, .15f, .1f), new Color(1f, .4f, .1f)),
            PlanetType.Exotico => (Color.HSVToRGB(r.Range(.75f, .95f), r.Range(.4f, .75f), r.Range(.45f, .8f)), new Color(.95f, .8f, 1f), new Color(.4f, 1f, .9f)),
            PlanetType.Oceanico => (Color.HSVToRGB(r.Range(.45f, .58f), r.Range(.35f, .65f), r.Range(.35f, .65f)), new Color(.85f, .95f, .9f), new Color(.3f, .9f, 1f)),
            PlanetType.Rochoso => (Color.HSVToRGB(r.Range(.05f, .12f), r.Range(.05f, .25f), r.Range(.3f, .55f)), new Color(.6f, .58f, .55f), new Color(.8f, .9f, .6f)),
            _ => (Color.HSVToRGB(r.Range(.22f, .38f), r.Range(.35f, .65f), r.Range(.3f, .6f)), new Color(.9f, .88f, .7f), new Color(.9f, 1f, .4f)),
        };

        public static List<Species> ForPlanet(string seed, PlanetInfo p)
        {
            string key = seed + "#" + p.Index;
            if (cache.TryGetValue(key, out var list)) return list;
            list = new List<Species>();
            int danger = DangerLevel(p);
            for (int i = 0; i < SpeciesPerPlanet; i++) list.Add(Make(Rng.Stream(seed, $"fauna{p.Index}:{i}"), p, i, danger, false));
            list.Add(Make(Rng.Stream(seed, $"boss{p.Index}"), p, SpeciesPerPlanet, danger, true));
            var clan = Rng.Stream(seed, $"raiders{p.Index}");
            string clanName = Clans[clan.Int(0, Clans.Length - 1)];
            list.Add(Raider(clan, p, RaiderIndex, danger, false, clanName));
            list.Add(Raider(clan, p, RaiderIndex + 1, danger, true, clanName));
            cache[key] = list;
            return list;
        }

        public static Species Boss(string seed, PlanetInfo p) => ForPlanet(seed, p)[SpeciesPerPlanet];

        static readonly string[] Clans = { "Vharr", "Quessil", "Dorkai", "Ombrel", "Tassuk", "Mirrow", "Gaelth", "Zhur" };

        /// <summary>Aggressive humanoids: scavenger clans that camp on worlds and shoot first.</summary>
        static Species Raider(Rng r, PlanetInfo p, int index, int danger, bool chief, string clan)
        {
            var (a, b, g) = Palette(p.Type, r);
            var s = new Species
            {
                Planet = p.Index, Index = index, Plan = BodyPlan.Humanoide, Temper = Temper.Predador, Ranged = true, LookSeed = (uint)(r.Next() * uint.MaxValue),
                Skin = Color.Lerp(a, new Color(.5f, .45f, .55f), .5f), Belly = Color.HSVToRGB(r.Range(0f, 1f), .45f, .35f), Glow = g,
                Size = chief ? 2.3f : r.Range(1.8f, 2.1f), Neck = .1f, Tail = 0, Head = .26f, Horns = r.Chance(.6f) ? r.Range(.15f, .35f) : 0, Bulk = chief ? 1.25f : r.Range(.85f, 1.05f),
            };
            float dm = 1f + danger * .3f;
            s.Hp = (chief ? 220 : 70) * dm; s.Damage = 0; s.Speed = chief ? 4.2f : 5f; s.AttackRange = 34f; s.AttackInterval = chief ? 1.3f : r.Range(1.6f, 2.4f); s.AggroRange = 42f + danger * 6;
            var wType = chief ? (danger >= 2 ? BlasterType.Trovao : BlasterType.Carabina) : r.Pick(new[] { BlasterType.Garrucha, BlasterType.Carabina, BlasterType.Garrucha, BlasterType.Bacamarte });
            s.Weapon = BlasterGen.Compose((uint)(r.Next() * 16777215f) << 8, wType, chief ? (Rarity)Mathf.Min(4, 1 + danger) : (Rarity)Mathf.Min(2, danger / 2));
            s.Drop = ItemDb.Dobrao; s.DropMin = chief ? 40 : 6; s.DropMax = chief ? 120 : 30;
            s.Name = chief ? $"Chefe {clan}" : $"Saqueador {clan}";
            s.Desc = chief ? "Lidera o clã. Bem armado e difícil de abater." : "Saqueadores que vivem de piratas incautos. Disparam primeiro.";
            return s;
        }

        static Species Make(Rng r, PlanetInfo p, int index, int danger, bool boss)
        {
            var s = new Species { Planet = p.Index, Index = index, Boss = boss, LookSeed = (uint)(r.Next() * uint.MaxValue) };
            if (boss) s.Plan = BodyPlan.Colosso;
            else
            {
                // index 0-1 grazers, 2 flyer, 3 serpent or hexapod, 4-5 depend on danger
                s.Plan = index switch { 0 => BodyPlan.Quadrupede, 1 => r.Chance(.5f) ? BodyPlan.Hexapode : BodyPlan.Quadrupede, 2 => BodyPlan.Voador, 3 => r.Chance(.5f) ? BodyPlan.Serpente : BodyPlan.Hexapode, _ => r.Pick(new[] { BodyPlan.Quadrupede, BodyPlan.Hexapode, BodyPlan.Serpente, BodyPlan.Voador }) };
            }
            float predatorOdds = new[] { .08f, .25f, .45f, .65f }[danger];
            s.Temper = boss ? Temper.Predador
                : index == 0 ? Temper.Docil
                : index == 1 ? Temper.Assustadico
                : r.Chance(predatorOdds) ? Temper.Predador : r.Chance(.5f) ? Temper.Territorial : Temper.Assustadico;

            var (a, b, g) = Palette(p.Type, r);
            // a third of species are colour morphs: hue pushed away from the planet's usual palette, so herds differ
            Color.RGBToHSV(a, out float hh, out float ss, out float vv);
            if (r.Chance(.33f)) hh = Mathf.Repeat(hh + r.Range(-.18f, .18f), 1f);
            a = Color.HSVToRGB(hh, Mathf.Clamp01(ss + .12f), Mathf.Min(vv, .78f));
            s.Skin = a; s.Belly = Color.Lerp(a, b, .35f); s.Glow = g;
            s.Size = boss ? r.Range(9f, 14f) : s.Plan switch { BodyPlan.Voador => r.Range(.6f, 1.6f), BodyPlan.Serpente => r.Range(.8f, 2.2f), _ => r.Range(.7f, 2.8f) };
            if (s.Temper == Temper.Predador && !boss) s.Size *= 1.15f;
            s.Legs = s.Plan == BodyPlan.Hexapode ? 6 : s.Plan == BodyPlan.Quadrupede || s.Plan == BodyPlan.Colosso ? 4 : 0;
            s.Neck = r.Range(.1f, .9f); s.Tail = r.Range(.2f, 1.2f); s.Head = r.Range(.22f, .42f); s.Horns = r.Chance(.5f) ? r.Range(.1f, .6f) : 0; s.Bulk = r.Range(.75f, 1.3f);

            float dm = 1f + danger * .35f;
            s.Hp = boss ? 1400 * dm : 30 * s.Size * s.Bulk * (s.Temper == Temper.Predador ? 1.6f : 1f) * dm;
            s.Damage = boss ? 28 * dm : s.Temper == Temper.Predador ? 8 * s.Size * dm : s.Temper == Temper.Territorial ? 6 * s.Size * dm : 0;
            s.Speed = boss ? 7f : s.Plan == BodyPlan.Voador ? r.Range(7f, 11f) : s.Plan == BodyPlan.Serpente ? r.Range(4f, 7f) : r.Range(4.5f, 9f);
            if (s.Temper == Temper.Assustadico) s.Speed *= 1.25f;
            s.AttackRange = boss ? 9f : 1.2f + s.Size * .8f;
            s.AttackInterval = boss ? 2.2f : r.Range(1f, 1.8f);
            s.AggroRange = boss ? 60f : s.Temper == Temper.Predador ? 22f + danger * 8 : s.Temper == Temper.Territorial ? 9f : 14f;
            s.FlyHeight = s.Plan == BodyPlan.Voador ? r.Range(4f, 12f) : 0;

            s.Drop = boss ? ItemDb.OssoAntigo : s.Plan == BodyPlan.Voador ? ItemDb.FibraVela : p.Type == PlanetType.Exotico ? ItemDb.Coral : p.Type == PlanetType.Vulcanico ? ItemDb.Seiva : ItemDb.Escama;
            s.DropMin = boss ? 3 : 1; s.DropMax = boss ? 6 : 1 + Mathf.CeilToInt(s.Size);

            string root = r.Pick(SylA) + r.Pick(SylB);
            root = char.ToUpper(root[0]) + root.Substring(1);
            string kind = s.Plan switch { BodyPlan.Voador => "planador", BodyPlan.Serpente => "serpe", BodyPlan.Hexapode => "rastejante", BodyPlan.Colosso => "colosso", _ => s.Temper == Temper.Predador ? "caçador" : "pastador" };
            s.Name = boss ? $"{root}, o Colosso de {p.Name.Split(' ')[0]}" : $"{root} {kind}";
            s.Desc = s.Temper switch
            {
                Temper.Docil => "Pasta em paz e ignora piratas.",
                Temper.Assustadico => "Foge ao primeiro tiro.",
                Temper.Territorial => "Ataca quem se aproxima demasiado.",
                _ => boss ? "Guarda o tesouro mais antigo deste mundo." : "Caça tudo o que se mexe.",
            };
            return s;
        }
    }
}

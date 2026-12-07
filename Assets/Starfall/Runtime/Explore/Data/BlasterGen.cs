// Procedural energy blasters. Original design language for STARFALL: brass-and-wood "flintlock" bodies
// with a glowing ether crystal in the breech. They overheat instead of using ammunition.
// Everything comes from one uint seed, so a blaster is just (item id, seed) in the inventory and on the wire.
using System.Collections.Generic;
using Starfall.Core;
using UnityEngine;

namespace Starfall.Explore
{
    public enum BlasterType : byte { Garrucha, Carabina, Mosquete, Bacamarte, Trovao }

    public sealed class BlasterSpec
    {
        public uint Seed; public BlasterType Type; public Rarity Rarity; public string Name, Maker, TypeLabel;
        public float Damage, Interval, BoltSpeed, Range, Spread, HeatPerShot, CoolRate, Splash;
        public int Pellets; public bool Auto; public int Value;
        public Color Bolt;                   // HDR-ready base colour of the bolt and the crystal
        // look
        public float BarrelLength; public int Barrels; public bool Stock, Drum, Flare;
        public Color Metal, Wood;
        public float Dps => Damage * Pellets / Interval;
    }

    public static class BlasterGen
    {
        static readonly string[] Makers = { "Forja Velmar", "Irmãos Kador", "Oficina Ysolde", "Arsenal de Brassa", "Casa Morrow", "Fundição Tarrin", "Velha Doca", "Mestre Qanu" };
        static readonly string[] Epithets = { "Sopro de Brasa", "Viúva Âmbar", "Língua de Cometa", "Trovão Manso", "Dente de Coral", "Última Palavra", "Lanterna do Diabo", "Vela Negra", "Suspiro de Éter", "Beijo de Estrela", "Juramento Quebrado", "Maré Rubra" };
        static readonly Color[] BoltColors = {
            new Color(1f, .62f, .18f),  // amber
            new Color(.25f, 1f, .82f),  // sea-teal
            new Color(1f, .32f, .78f),  // coral pink
            new Color(.62f, 1f, .25f),  // lime
            new Color(.55f, .8f, 1f),   // ice
            new Color(1f, .86f, .35f),  // gold
            new Color(.7f, .45f, 1f),   // violet
        };
        static readonly Color[] Metals = { new Color(.85f, .62f, .28f), new Color(.75f, .42f, .26f), new Color(.38f, .38f, .42f), new Color(.82f, .82f, .86f), new Color(.2f, .18f, .2f) };

        static readonly Dictionary<uint, BlasterSpec> cache = new();

        public static string Label(BlasterType t) => t switch
        {
            BlasterType.Garrucha => "Garrucha de éter",
            BlasterType.Carabina => "Carabina de rajada",
            BlasterType.Mosquete => "Mosquete de feixe",
            BlasterType.Bacamarte => "Bacamarte de estilhaços",
            _ => "Trovão de mão",
        };

        static readonly float[] RarityMul = { 1f, 1.12f, 1.26f, 1.42f, 1.65f };

        /// <summary>Rolls a rarity, weighted; luck 0..1 shifts the odds up (danger of the place, boss loot).</summary>
        public static Rarity RollRarity(Rng r, float luck)
        {
            float x = r.Next() * (1f - luck * .6f);
            return x < .02f ? Rarity.Lendario : x < .08f ? Rarity.Epico : x < .22f ? Rarity.Raro : x < .5f ? Rarity.Invulgar : Rarity.Comum;
        }

        /// <summary>Packs type and rarity into the seed so loot tables can ask for a specific kind.</summary>
        public static uint Compose(uint random, BlasterType t, Rarity r) => (random & 0xFFFFFF00u) | ((uint)t << 4) | (uint)r;

        public static BlasterSpec Make(uint seed)
        {
            if (cache.TryGetValue(seed, out var c)) return c;
            var type = (BlasterType)(((seed >> 4) & 0xF) % 5);
            var rar = (Rarity)Mathf.Min(4, (int)(seed & 0xF));
            var r = new Rng(seed * 2654435761u + 17);
            var s = new BlasterSpec { Seed = seed, Type = type, Rarity = rar, TypeLabel = Label(type), Pellets = 1 };
            switch (type)
            {
                case BlasterType.Garrucha: s.Damage = 18; s.Interval = .28f; s.BoltSpeed = 150; s.Range = 170; s.Spread = .7f; s.HeatPerShot = 8; s.Value = 400; s.BarrelLength = .32f; break;
                case BlasterType.Carabina: s.Damage = 11; s.Interval = .11f; s.BoltSpeed = 175; s.Range = 210; s.Spread = 1.6f; s.HeatPerShot = 4.5f; s.Auto = true; s.Value = 900; s.BarrelLength = .55f; s.Stock = true; break;
                case BlasterType.Mosquete: s.Damage = 58; s.Interval = .95f; s.BoltSpeed = 330; s.Range = 480; s.Spread = .08f; s.HeatPerShot = 26; s.Value = 1300; s.BarrelLength = .95f; s.Stock = true; break;
                case BlasterType.Bacamarte: s.Damage = 9; s.Pellets = 7; s.Interval = .8f; s.BoltSpeed = 120; s.Range = 70; s.Spread = 7f; s.HeatPerShot = 28; s.Value = 1000; s.BarrelLength = .5f; s.Flare = true; s.Stock = true; break;
                default: s.Damage = 85; s.Splash = 4.5f; s.Interval = 1.4f; s.BoltSpeed = 85; s.Range = 230; s.Spread = .4f; s.HeatPerShot = 42; s.Value = 1800; s.BarrelLength = .45f; s.Drum = true; break;
            }
            float m = RarityMul[(int)rar];
            s.Damage *= m * r.Range(.92f, 1.08f);
            s.Interval /= Mathf.Lerp(1f, m, .4f) * r.Range(.95f, 1.05f);
            s.HeatPerShot *= Mathf.Lerp(1f, 1f / m, .5f) * r.Range(.9f, 1.1f);
            s.CoolRate = 32f * Mathf.Lerp(1f, m, .6f) * r.Range(.9f, 1.15f);
            s.BoltSpeed *= r.Range(.95f, 1.08f);
            s.Value = Mathf.RoundToInt(s.Value * m * m * r.Range(.9f, 1.1f));
            s.Bolt = r.Pick(BoltColors);
            s.Metal = r.Pick(Metals);
            s.Wood = Color.HSVToRGB(r.Range(.03f, .09f), r.Range(.45f, .75f), r.Range(.18f, .42f));
            s.Barrels = type == BlasterType.Garrucha || type == BlasterType.Bacamarte ? (r.Chance(.3f) ? 2 : 1) : 1;
            if (type == BlasterType.Carabina) s.Drum = r.Chance(.4f);
            s.Maker = r.Pick(Makers);
            s.Name = rar >= Rarity.Epico ? $"«{r.Pick(Epithets)}» · {s.TypeLabel}" : rar == Rarity.Raro ? $"{s.TypeLabel} {s.Maker} Mk {RomanMk(r.Int(2, 4))}" : $"{s.TypeLabel} {s.Maker}";
            cache[seed] = s;
            return s;
        }

        static string RomanMk(int n) => n switch { 2 => "II", 3 => "III", 4 => "IV", _ => "I" };

        /// <summary>The blaster every pirate starts with: a plain amber pistol.</summary>
        public static uint Starter(ulong clientId) => Compose(0x51A2F000u ^ (uint)(clientId * 2246822519u) << 8, BlasterType.Garrucha, Rarity.Comum);
    }
}

// Wearable gear from a seed: coats that soak damage, charms that mend wounds, shoulder lanterns for
// caves and night sides. Same idea as blasters: one item id, a seed, generated name and stats.
using System.Collections.Generic;
using Starfall.Core;
using UnityEngine;

namespace Starfall.Explore
{
    public enum GearSlot : byte { Casaco, Amuleto, Lanterna }

    public sealed class GearSpec
    {
        public uint Seed; public GearSlot Slot; public Rarity Rarity; public string Name, Desc;
        public float Armor, Regen, LightRange; public Color Tint; public int Value;
    }

    public static class GearGen
    {
        static readonly Dictionary<uint, GearSpec> cache = new();
        static readonly string[] Coats = { "Sobretudo de capitão", "Casaco de couro de fera", "Gibão de escamas", "Capote de lona encerada", "Colete de placas de bronze" };
        static readonly string[] Charms = { "Amuleto de coral", "Dente da sorte", "Medalhão dos Vaharim", "Olho de vidro encantado", "Figa de âmbar" };
        static readonly string[] Lamps = { "Lanterna de ombro", "Candeia de éter", "Farolim de bolso" };
        static readonly string[] Suffix = { "do Corsário", "de Brassa", "da Maré Alta", "dos Ossos", "do Vento Solar", "da Última Viagem" };

        public static uint Compose(uint random, GearSlot slot, Rarity r) => (random & 0xFFFFFF00u) | ((uint)slot << 4) | (uint)r;

        public static GearSpec Make(uint seed)
        {
            if (cache.TryGetValue(seed, out var g)) return g;
            var slot = (GearSlot)(((seed >> 4) & 0xF) % 3); var rar = (Rarity)Mathf.Min(4, (int)(seed & 0xF));
            var r = new Rng(seed * 2246822519u + 3);
            float m = 1 + (int)rar * .35f;
            g = new GearSpec { Seed = seed, Slot = slot, Rarity = rar };
            switch (slot)
            {
                case GearSlot.Casaco: g.Armor = Mathf.Min(.55f, .08f * m * r.Range(.9f, 1.1f)); g.Name = r.Pick(Coats); g.Desc = $"Reduz o dano recebido em {g.Armor * 100:0}%."; g.Value = 300; break;
                case GearSlot.Amuleto: g.Regen = .6f * m * r.Range(.9f, 1.1f); g.Name = r.Pick(Charms); g.Desc = $"Regenera {g.Regen:0.0} de vida por segundo, mesmo em combate."; g.Value = 400; break;
                default: g.LightRange = 14 + 6 * m; g.Name = r.Pick(Lamps); g.Desc = $"Ilumina {g.LightRange:0} m à tua volta. Indispensável em grutas."; g.Value = 150; break;
            }
            if (rar >= Rarity.Raro) g.Name += " " + r.Pick(Suffix);
            g.Tint = Color.HSVToRGB(r.Range(0f, 1f), .5f, .6f);
            g.Value = Mathf.RoundToInt(g.Value * m * m);
            cache[seed] = g;
            return g;
        }
    }
}

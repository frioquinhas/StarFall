// Turns quest reward item ids (strings written by stories, side stories, encounters and legends) into real items
// of the exploration inventory. Known ids map to hand-made items; legendary rewards become legendary blasters,
// gear or relics found by seed; anything else becomes a relic, so no reward is ever lost.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Explore;

namespace Starfall.Gameplay.Screens
{
    public static class Rewards
    {
        static readonly Dictionary<string, (ushort id, int count)> Known = new()
        {
            { "solar-coral", (ItemDb.Coral, 6) },
            { "star-crystal", (ItemDb.JoiaNebulosa, 2) },
            { "nebula-fang", (ItemDb.DenteColosso, 1) },
            { "leviathan-scale", (ItemDb.Escama, 8) },
            { "contraband-1", (ItemDb.Rum, 6) },
            { "contraband-2", (ItemDb.SalNebular, 8) },
            { "contraband-3", (ItemDb.Eter, 6) },
            { "contraband-4", (ItemDb.GasImpulso, 4) },
            { "star-chart-1", (ItemDb.MapaRasgado, 1) },
            { "legendary-vaharim-crown", (ItemDb.CoroaCorsario, 1) },
            { "sky-shard", (ItemDb.JoiaNebulosa, 3) },
            { "time-log", (ItemDb.GarrafaMapa, 1) },
            { "star-chart-2", (ItemDb.MapaRasgado, 1) },
            { "star-chart-3", (ItemDb.MapaRasgado, 1) },
        };

        public static List<ItemStack> Resolve(string key)
        {
            var res = new List<ItemStack>();
            if (string.IsNullOrEmpty(key)) return res;
            uint h = Rng.Hash("reward|" + key);
            if (Known.TryGetValue(key, out var k)) { res.Add(new ItemStack(k.id, k.count)); return res; }
            if (key == "treasure-chest")
            {
                res.Add(new ItemStack(ItemDb.Dobrao, 200)); res.Add(new ItemStack(ItemDb.Idolo, 1)); res.Add(new ItemStack(ItemDb.MoedaVaharim, 3));
                return res;
            }
            if (key == "monster-trophy") { res.Add(new ItemStack(ItemDb.OssoAntigo, 2)); res.Add(new ItemStack(ItemDb.Escama, 4)); return res; }
            if (key == "salvage-crate")
            {
                res.Add(new ItemStack(ItemDb.Ferro, 10)); res.Add(new ItemStack(ItemDb.Bronze, 6));
                res.Add(new ItemStack(ItemDb.KitMedico, 1)); res.Add(new ItemStack(ItemDb.MoedaVaharim, 2));
                return res;
            }
            bool legendary = key.StartsWith("legendary-") || key.Contains("legend");
            bool weapon = key.Contains("lamina") || key.Contains("harpoon") || key.Contains("blaster") || key.Contains("canhao") || key.Contains("pistola");
            bool gear = key.Contains("coat") || key.Contains("casaco") || key.Contains("amuleto") || key.Contains("charm") || key.Contains("lanterna");
            if (weapon) { res.Add(new ItemStack(ItemDb.Blaster, 1, SeedFor(h, s => BlasterGen.Make(s).Rarity, legendary ? Rarity.Lendario : Rarity.Epico))); return res; }
            if (gear) { res.Add(new ItemStack(ItemDb.Equipamento, 1, SeedFor(h, s => GearGen.Make(s).Rarity, legendary ? Rarity.Lendario : Rarity.Raro))); return res; }
            if (key == "legendary-leviathan-trophy") { res.Add(new ItemStack(ItemDb.DenteColosso, 2)); res.Add(new ItemStack(ItemDb.PenaFenix, 1)); }
            res.Add(new ItemStack(ItemDb.Reliquia, 1, SeedFor(h, LoreGen.RelicRarity, legendary ? Rarity.Lendario : Rarity.Raro)));
            return res;
        }

        /// <summary>The first seed from h whose generated item has at least the wanted rarity.</summary>
        static uint SeedFor(uint h, System.Func<uint, Rarity> rarity, Rarity want)
        {
            uint best = h; Rarity bestR = rarity(h);
            for (uint i = 0; i < 400 && bestR < want; i++)
            {
                uint s = h + i * 2654435761u;
                var r = rarity(s);
                if (r > bestR) { best = s; bestR = r; }
            }
            return best;
        }
    }
}

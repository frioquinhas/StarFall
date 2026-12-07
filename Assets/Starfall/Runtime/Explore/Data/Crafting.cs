// The pirate's workbench: turns what was mined and scavenged into kits, cells, grenades, coats and guns.
// Pure data plus one Craft call on an inventory, so it is testable and needs no server (the inventory is owner-side).
using System.Collections.Generic;
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class Recipe
    {
        public string Name, Desc;
        public (ushort id, int n)[] Needs;
        public ushort Makes; public int Count = 1;
        public System.Func<uint> UniqueSeed;   // gear and blasters: a fresh seed for each one made
    }

    public static class Crafting
    {
        public static readonly List<Recipe> All = new()
        {
            new Recipe { Name = "Kit médico", Desc = "Seiva fervente como pomada, fibra como ligadura.", Makes = ItemDb.KitMedico, Needs = new[] { (ItemDb.Seiva, 2), (ItemDb.FibraVela, 2) } },
            new Recipe { Name = "Rações de bordo ×3", Desc = "Cogumelos secos e fibra prensada. Não sabe bem, mas enche.", Makes = ItemDb.Racao, Count = 3, Needs = new[] { (ItemDb.Cogumelo, 2), (ItemDb.FibraVela, 1) } },
            new Recipe { Name = "Célula de arrefecimento", Desc = "Um cristal de éter congelado em sal nebular.", Makes = ItemDb.CelulaFrio, Needs = new[] { (ItemDb.Eter, 1), (ItemDb.SalNebular, 1) } },
            new Recipe { Name = "Granada de éter ×2", Desc = "Vidro de bronze, pó de meteoro e éter instável.", Makes = ItemDb.GranadaEter, Count = 2, Needs = new[] { (ItemDb.Eter, 2), (ItemDb.PoMeteoro, 3), (ItemDb.Bronze, 1) } },
            new Recipe { Name = "Tónico de coral", Desc = "Coral moído com cogumelo-lanterna. Cura e regenera.", Makes = ItemDb.Tonico, Needs = new[] { (ItemDb.Coral, 1), (ItemDb.Cogumelo, 2) } },
            new Recipe { Name = "Garrafa de rum", Desc = "Seiva fermentada com âmbar. Receita de tripulação.", Makes = ItemDb.Rum, Needs = new[] { (ItemDb.Seiva, 1), (ItemDb.Ambar, 1) } },
            new Recipe { Name = "Casaco de escamas", Desc = "Couro forrado a escamas de fera. Proteção rara.", Makes = ItemDb.Equipamento, Needs = new[] { (ItemDb.Escama, 6), (ItemDb.FibraVela, 4), (ItemDb.Bronze, 2) },
                UniqueSeed = () => GearGen.Compose((uint)Random.Range(1, int.MaxValue) << 8, GearSlot.Casaco, Random.value < .25f ? Rarity.Epico : Rarity.Raro) },
            new Recipe { Name = "Lanterna de éter", Desc = "Um cristal numa gaiola de latão. Ilumina grutas e noites.", Makes = ItemDb.Equipamento, Needs = new[] { (ItemDb.Eter, 3), (ItemDb.Bronze, 2), (ItemDb.Cogumelo, 2) },
                UniqueSeed = () => GearGen.Compose((uint)Random.Range(1, int.MaxValue) << 8, GearSlot.Lanterna, Random.value < .3f ? Rarity.Raro : Rarity.Invulgar) },
            new Recipe { Name = "Blaster de oficina", Desc = "Ferro, bronze e um coração de éter. Nunca sai igual.", Makes = ItemDb.Blaster, Needs = new[] { (ItemDb.Ferro, 8), (ItemDb.Bronze, 4), (ItemDb.Eter, 3), (ItemDb.Ambar, 2) },
                UniqueSeed = () => BlasterGen.Compose((uint)Random.Range(1, int.MaxValue) << 8, (BlasterType)Random.Range(0, 4), Random.value < .2f ? Rarity.Epico : Random.value < .6f ? Rarity.Raro : Rarity.Invulgar) },
        };

        public static bool CanCraft(Inventory inv, Recipe r)
        {
            foreach (var (id, n) in r.Needs) if (inv.Count(id) < n) return false;
            return true;
        }

        /// <summary>Spends the ingredients and adds the result. Fails (and spends nothing) if anything is missing or it does not fit.</summary>
        public static bool Craft(Inventory inv, Recipe r, out string why)
        {
            why = null;
            if (!CanCraft(inv, r)) { why = "Faltam materiais."; return false; }
            var made = new ItemStack(r.Makes, r.Count, r.UniqueSeed != null ? r.UniqueSeed() : 0);
            // the ingredients' weight comes off before the result goes in, so check against the lighter pack
            float freed = 0; foreach (var (id, n) in r.Needs) freed += ItemDb.Get(id).Weight * n;
            if (inv.Weight - freed + made.Def.Weight * made.Count > inv.MaxWeight + 1e-3f) { why = "Demasiado peso."; return false; }
            foreach (var (id, n) in r.Needs) inv.TakeId(id, n);
            if (inv.Add(made) < made.Count) { foreach (var (id, n) in r.Needs) inv.Add(new ItemStack(id, n)); why = "Sem espaço no porão."; return false; }
            return true;
        }

        public static string NeedsText(Inventory inv, Recipe r)
        {
            var parts = new List<string>();
            foreach (var (id, n) in r.Needs)
            {
                int have = inv != null ? inv.Count(id) : 0;
                parts.Add($"{(have >= n ? "" : "<color=#ff8a7a>")}{n} {ItemDb.Get(id).Name}{(have >= n ? "" : $" ({have})</color>")}");
            }
            return string.Join(", ", parts);
        }
    }
}

// What is inside a container. Contents are a pure function of the container id, its kind and tier and
// the planet, so the server only has to remember which ids are already open.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;

namespace Starfall.Explore
{
    public static class LootGen
    {
        public static string Label(ContainerKind k) => k switch
        {
            ContainerKind.Caixote => "Caixote",
            ContainerKind.Bau => "Baú",
            ContainerKind.Urna => "Urna antiga",
            ContainerKind.Cofre => "Cofre selado",
            ContainerKind.Tesouro => "Arca do tesouro",
            ContainerKind.Veio => "Veio",
            _ => "Carcaça",
        };

        /// <summary>What a vein on this kind of world is made of.</summary>
        public static ushort VeinResource(PlanetType t, Rng r) => t switch
        {
            PlanetType.Desertico => r.Pick(new[] { ItemDb.Ambar, ItemDb.Ferro, ItemDb.PoMeteoro, ItemDb.Bronze }),
            PlanetType.Gelado => r.Pick(new[] { ItemDb.Eter, ItemDb.Eter, ItemDb.Ferro, ItemDb.SalNebular }),
            PlanetType.Vulcanico => r.Pick(new[] { ItemDb.Seiva, ItemDb.Ferro, ItemDb.GasImpulso, ItemDb.PoMeteoro }),
            PlanetType.Exotico => r.Pick(new[] { ItemDb.Coral, ItemDb.SalNebular, ItemDb.Eter, ItemDb.Cogumelo }),
            PlanetType.Oceanico => r.Pick(new[] { ItemDb.Coral, ItemDb.Ambar, ItemDb.SalNebular }),
            PlanetType.Rochoso => r.Pick(new[] { ItemDb.Ferro, ItemDb.Ferro, ItemDb.Eter, ItemDb.Bronze }),
            _ => r.Pick(new[] { ItemDb.Ferro, ItemDb.Ambar, ItemDb.Cogumelo, ItemDb.FibraVela }),
        };

        /// <summary>What mining one vein gives: a handful of its resource and, rarely, a gem from deep inside.</summary>
        public static List<ItemStack> Vein(ulong id, ushort yield, int tier)
        {
            var r = new Rng((uint)(id ^ (id >> 32)) * 2246822519u + 3266489917u);
            var d = ItemDb.Get(yield);
            int n = d != null && d.Value >= 100 ? r.Int(1, 3) : d != null && d.Value >= 40 ? r.Int(2, 5) : r.Int(4, 9);
            var list = new List<ItemStack> { new ItemStack(yield, n * (tier >= 2 ? 1 : 1)) };
            if (r.Chance(.05f)) list.Add(new ItemStack(ItemDb.JoiaNebulosa, 1));
            if (r.Chance(.006f)) list.Add(new ItemStack(ItemDb.PerolaVazio, 1));
            if (r.Chance(.08f)) list.Add(new ItemStack(ItemDb.OssoAntigo, 1));   // fossils in the rock
            return list;
        }

        static ushort ResourceFor(PlanetType t, Rng r) => t switch
        {
            PlanetType.Desertico => r.Pick(new[] { ItemDb.Ambar, ItemDb.PoMeteoro, ItemDb.Ferro }),
            PlanetType.Gelado => r.Pick(new[] { ItemDb.Eter, ItemDb.Ferro, ItemDb.GasImpulso }),
            PlanetType.Vulcanico => r.Pick(new[] { ItemDb.Seiva, ItemDb.Ferro, ItemDb.GasImpulso }),
            PlanetType.Exotico => r.Pick(new[] { ItemDb.Coral, ItemDb.Eter, ItemDb.FibraVela }),
            PlanetType.Oceanico => r.Pick(new[] { ItemDb.Coral, ItemDb.FibraVela, ItemDb.Ambar }),
            PlanetType.Rochoso => r.Pick(new[] { ItemDb.Ferro, ItemDb.PoMeteoro, ItemDb.Eter }),
            _ => r.Pick(new[] { ItemDb.FibraVela, ItemDb.Ambar, ItemDb.Ferro }),
        };

        public static List<ItemStack> Roll(ulong containerId, ContainerKind kind, int tier, PlanetType planet, int danger)
        {
            var r = new Rng((uint)(containerId ^ (containerId >> 32)) * 747796405u + 2891336453u);
            var list = new List<ItemStack>();
            float luck = UnityEngine.Mathf.Clamp01(tier * .15f + danger * .08f);
            void Add(ushort id, int n, uint seed = 0) { if (n > 0) list.Add(new ItemStack(id, n, seed)); }

            switch (kind)
            {
                case ContainerKind.Caixote:
                    Add(ResourceFor(planet, r), r.Int(2, 6));
                    if (r.Chance(.5f)) Add(r.Pick(new[] { ItemDb.Racao, ItemDb.CelulaFrio, ItemDb.FibraVela }), r.Int(1, 3));
                    if (r.Chance(.35f)) Add(ItemDb.Dobrao, r.Int(3, 12));
                    if (r.Chance(.3f)) Add(r.Pick(new[] { ItemDb.Bronze, ItemDb.Cogumelo, ItemDb.SalNebular, ItemDb.Rum }), r.Int(1, 3));
                    if (r.Chance(.06f + luck * .1f)) Blaster(r, luck * .5f);
                    break;
                case ContainerKind.Bau:
                    Add(ItemDb.Dobrao, r.Int(8, 30) * tier);
                    Add(ResourceFor(planet, r), r.Int(1, 4));
                    if (r.Chance(.45f)) Add(r.Pick(new[] { ItemDb.Astrolabio, ItemDb.Idolo, ItemDb.MapaRasgado }), 1);
                    if (r.Chance(.4f)) Add(ItemDb.KitMedico, 1);
                    if (r.Chance(.25f)) Add(ItemDb.GranadaEter, r.Int(1, 2));
                    if (r.Chance(.18f + luck * .2f)) Blaster(r, luck);
                    if (r.Chance(.12f + luck * .15f)) Gear(r, luck);
                    if (r.Chance(.25f)) Add(r.Pick(new[] { ItemDb.Rum, ItemDb.GarrafaMapa, ItemDb.CaliceSrata, ItemDb.Bronze }), 1);
                    break;
                case ContainerKind.Urna:
                    Add(ItemDb.Dobrao, r.Int(2, 10));
                    if (r.Chance(.5f)) Add(r.Pick(new[] { ItemDb.Idolo, ItemDb.Ambar, ItemDb.Eter }), 1);
                    if (r.Chance(.12f + luck * .15f)) Add(ItemDb.JoiaNebulosa, 1);
                    if (r.Chance(.04f + luck * .08f)) Add(ItemDb.Reliquia, 1, Seed(r));
                    if (r.Chance(.3f)) Add(ItemDb.Tonico, 1);
                    if (r.Chance(.2f)) Add(ItemDb.MoedaVaharim, r.Int(1, 4));
                    if (r.Chance(.08f + luck * .1f)) Gear(r, luck);
                    break;
                case ContainerKind.Cofre:
                    Add(ItemDb.Dobrao, r.Int(30, 80) * tier);
                    Add(ItemDb.JoiaNebulosa, r.Int(0, tier));
                    if (r.Chance(.5f)) Add(ItemDb.Reliquia, 1, Seed(r));
                    Blaster(r, .3f + luck);
                    if (r.Chance(.45f)) Gear(r, .3f + luck);
                    if (r.Chance(.3f)) Add(r.Pick(new[] { ItemDb.MoedaVaharim, ItemDb.CaixaMusica }), r.Int(1, 3));
                    Add(ItemDb.KitMedico, r.Int(1, 2));
                    break;
                case ContainerKind.Tesouro:
                    Add(ItemDb.Dobrao, r.Int(80, 160) * tier);
                    Add(ItemDb.JoiaNebulosa, r.Int(1, 2 + tier));
                    if (r.Chance(.2f + tier * .12f)) Add(ItemDb.PerolaVazio, 1);
                    Add(ItemDb.Reliquia, 1, Seed(r));
                    Blaster(r, .45f + luck);
                    if (tier >= 4) Blaster(r, .9f);
                    Gear(r, .5f + luck);
                    if (r.Chance(.15f + tier * .05f)) Add(ItemDb.CoroaCorsario, 1);
                    if (tier >= 4 && r.Chance(.25f)) Add(ItemDb.PenaFenix, 1);
                    break;
                default:   // carcass: handled by CarcassLoot
                    break;
            }
            return list;

            void Gear(Rng rr, float l)
            {
                var slot = (GearSlot)rr.Int(0, 2);
                list.Add(new ItemStack(ItemDb.Equipamento, 1, GearGen.Compose(Seed(rr), slot, BlasterGen.RollRarity(rr, UnityEngine.Mathf.Clamp01(l)))));
            }

            void Blaster(Rng rr, float l)
            {
                var type = (BlasterType)rr.Int(0, 4);
                list.Add(new ItemStack(ItemDb.Blaster, 1, BlasterGen.Compose(Seed(rr), type, BlasterGen.RollRarity(rr, UnityEngine.Mathf.Clamp01(l)))));
            }
        }

        public static List<ItemStack> Carcass(ulong id, Species s)
        {
            var r = new Rng((uint)(id ^ (id >> 29)) * 2654435761u + 7);
            var list = new List<ItemStack> { new ItemStack(s.Drop, r.Int(s.DropMin, s.DropMax)) };
            if (s.Plan == BodyPlan.Humanoide)
            {
                if (r.Chance(.35f) || s.Index == CreatureGen.RaiderIndex + 1) list.Add(new ItemStack(ItemDb.Blaster, 1, s.Weapon ^ ((uint)id & 0xFFFF00u)));   // their own gun, a little worn
                if (r.Chance(.3f)) list.Add(new ItemStack(ItemDb.KitMedico, 1));
                if (r.Chance(.4f)) list.Add(new ItemStack(ItemDb.CelulaFrio, r.Int(1, 2)));
                if (r.Chance(.3f)) list.Add(new ItemStack(ItemDb.GranadaEter, r.Int(1, 2)));
                if (r.Chance(.15f)) list.Add(new ItemStack(ItemDb.MapaRasgado, 1));
                return list;
            }
            if (s.Boss)
            {
                list.Add(new ItemStack(ItemDb.Reliquia, 1, (Seed(r) >> 2) / 3 * 3 + 2));   // seed % 3 == 2: legendary
                list.Add(new ItemStack(ItemDb.Blaster, 1, BlasterGen.Compose(Seed(r), (BlasterType)r.Int(0, 4), Rarity.Lendario)));
                list.Add(new ItemStack(ItemDb.PerolaVazio, r.Int(1, 2)));
                list.Add(new ItemStack(ItemDb.DenteColosso, 1));
                list.Add(new ItemStack(ItemDb.Equipamento, 1, GearGen.Compose(Seed(r), (GearSlot)r.Int(0, 2), Rarity.Lendario)));
            }
            else if (r.Chance(.25f)) list.Add(new ItemStack(ItemDb.Racao, 1));
            return list;
        }

        static uint Seed(Rng r) => (uint)(r.Next() * 16777215f) << 8 | (uint)r.Int(0, 255);
    }
}

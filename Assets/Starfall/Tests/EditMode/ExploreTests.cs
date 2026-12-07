// Edit-mode tests for the exploration data: determinism, ids, loot and the inventory.
using System.Collections.Generic;
using NUnit.Framework;
using Starfall.Explore;
using Starfall.Gen;
using UnityEngine;

namespace Starfall.Tests
{
    public class ExploreTests
    {
        static PlanetInfo Planet(string seed, out float radius)
        {
            var sys = SystemGenerator.Generate(seed);
            var p = sys.Planets.Find(x => x.Type != PlanetType.Gasoso);
            radius = p.Radius * Config.WorldScale;
            return p;
        }

        [Test]
        public void CellsAreDeterministic()
        {
            var p = Planet("teste", out float R);
            var k = PoiGen.CellOf(new Vector3(.3f, .8f, -.2f).normalized, PoiGen.CellsPerFace(R));
            var a = PoiGen.Cell("teste", p, R, k); var b = PoiGen.Cell("teste", p, R, k);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].Id, b[i].Id); Assert.AreEqual(a[i].Name, b[i].Name); Assert.AreEqual(a[i].Containers.Count, b[i].Containers.Count); }
        }

        [Test]
        public void CellOfRoundTripsFaceDir()
        {
            int n = 7;
            for (int f = 0; f < 6; f++)
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        float s = (i + .5f) / n * 2 - 1, t = (j + .5f) / n * 2 - 1;
                        var k = PoiGen.CellOf(PoiGen.FaceDir(f, s, t), n);
                        Assert.AreEqual(new CellKey(f, i, j), k, $"face {f} cell {i},{j}");
                    }
        }

        [Test]
        public void IdsAreUniqueAcrossAPlanet()
        {
            var p = Planet("ids", out float R);
            int n = PoiGen.CellsPerFace(R);
            var seen = new HashSet<ulong>();
            for (int f = 0; f < 6; f++) for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
                foreach (var poi in PoiGen.Cell("ids", p, R, new CellKey(f, i, j)))
                {
                    Assert.IsTrue(seen.Add(poi.Id), "poi id");
                    foreach (var c in poi.Containers) Assert.IsTrue(seen.Add(c.Id), "container id");
                    foreach (var c in poi.Creatures) Assert.IsTrue(seen.Add(c.Id), "creature id");
                }
            Assert.Greater(seen.Count, 20);
        }

        [Test]
        public void EveryLandablePlanetHasOneLair()
        {
            var p = Planet("covil", out float R);
            int n = PoiGen.CellsPerFace(R), lairs = 0;
            for (int f = 0; f < 6; f++) for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
                foreach (var poi in PoiGen.Cell("covil", p, R, new CellKey(f, i, j))) if (poi.Type == PoiType.Covil) lairs++;
            Assert.AreEqual(1, lairs);
        }

        [Test]
        public void LootIsDeterministicAndNeverEmpty()
        {
            foreach (ContainerKind k in new[] { ContainerKind.Caixote, ContainerKind.Bau, ContainerKind.Urna, ContainerKind.Cofre, ContainerKind.Tesouro })
                for (ulong id = 1; id < 50; id++)
                {
                    var a = LootGen.Roll(id * 977, k, 2, PlanetType.Desertico, 1); var b = LootGen.Roll(id * 977, k, 2, PlanetType.Desertico, 1);
                    Assert.Greater(a.Count, 0);
                    CollectionAssert.AreEqual(a, b);
                    foreach (var it in a) Assert.IsNotNull(ItemDb.Get(it.Id), $"unknown item {it.Id}");
                }
        }

        [Test]
        public void EveryWorldHasMineableVeins()
        {
            var p = Planet("veios", out float R);
            int veins = 0;
            foreach (var poi in PoiGen.Cell("veios", p, R, new CellKey(0, 0, 0)))
                foreach (var c in poi.Containers)
                    if (c.Kind == ContainerKind.Veio)
                    {
                        veins++;
                        Assert.IsTrue(c.Dig); Assert.IsNotNull(ItemDb.Get(c.Yield));
                        var loot = LootGen.Vein(c.Id, c.Yield, c.Tier);
                        Assert.AreEqual(c.Yield, loot[0].Id); Assert.Greater(loot[0].Count, 0);
                    }
            Assert.GreaterOrEqual(veins, 2);
        }

        [Test]
        public void CraftingSpendsIngredientsOnlyOnSuccess()
        {
            var inv = new Inventory();
            var kit = Crafting.All.Find(r => r.Makes == ItemDb.KitMedico);
            Assert.IsFalse(Crafting.Craft(inv, kit, out _));
            inv.Add(new ItemStack(ItemDb.Seiva, 3)); inv.Add(new ItemStack(ItemDb.FibraVela, 2));
            Assert.IsTrue(Crafting.Craft(inv, kit, out _));
            Assert.AreEqual(1, inv.Count(ItemDb.KitMedico)); Assert.AreEqual(1, inv.Count(ItemDb.Seiva)); Assert.AreEqual(0, inv.Count(ItemDb.FibraVela));
            foreach (var r in Crafting.All) foreach (var (id, _) in r.Needs) Assert.IsNotNull(ItemDb.Get(id));
        }

        [Test]
        public void BlasterSeedKeepsTypeAndRarity()
        {
            foreach (BlasterType t in System.Enum.GetValues(typeof(BlasterType)))
                foreach (Rarity r in System.Enum.GetValues(typeof(Rarity)))
                {
                    var s = BlasterGen.Make(BlasterGen.Compose(0xABCDEF00u, t, r));
                    Assert.AreEqual(t, s.Type); Assert.AreEqual(r, s.Rarity);
                    Assert.Greater(s.Damage, 0); Assert.Greater(s.Interval, 0); Assert.IsFalse(string.IsNullOrEmpty(s.Name));
                }
        }

        [Test]
        public void InventoryStacksRespectsWeightAndSaves()
        {
            var inv = new Inventory(4, 10f);
            Assert.AreEqual(40, inv.Add(new ItemStack(ItemDb.PoMeteoro, 40)));        // 8 kg
            Assert.AreEqual(1, inv.Add(new ItemStack(ItemDb.Ferro, 5)));             // only 1.5 kg fits
            Assert.AreEqual(0, inv.Add(new ItemStack(ItemDb.Ferro, 1)));
            int blaster = inv.Add(new ItemStack(ItemDb.Blaster, 1, BlasterGen.Compose(0x1200u, BlasterType.Carabina, Rarity.Raro)));
            Assert.AreEqual(0, blaster);                                               // over the weight limit
            var copy = new Inventory(4, 10f); Assert.IsTrue(copy.Deserialize(inv.Serialize()));
            Assert.AreEqual(inv.Count(ItemDb.PoMeteoro), copy.Count(ItemDb.PoMeteoro));
            Assert.AreEqual(inv.Count(ItemDb.Ferro), copy.Count(ItemDb.Ferro));
            int sold = copy.SellLoot();
            Assert.Greater(sold, 0); Assert.AreEqual(0, copy.Count(ItemDb.Ferro));
        }

        [Test]
        public void EveryPlanetHasPeacefulAndHostileLife()
        {
            var sys = SystemGenerator.Generate("fauna");
            foreach (var p in sys.Planets)
            {
                if (!CreatureGen.Landable(p)) continue;
                var list = CreatureGen.ForPlanet("fauna", p);
                Assert.AreEqual(CreatureGen.RaiderIndex + 2, list.Count);
                Assert.IsTrue(list.Exists(s => s.Temper == Temper.Docil));
                Assert.IsTrue(list[CreatureGen.SpeciesPerPlanet].Boss);
                Assert.IsTrue(list[CreatureGen.RaiderIndex].Ranged && list[CreatureGen.RaiderIndex].Plan == BodyPlan.Humanoide);
                for (int i = 0; i < list.Count; i++) Assert.AreEqual(i, list[i].Index);
            }
        }
    }
}

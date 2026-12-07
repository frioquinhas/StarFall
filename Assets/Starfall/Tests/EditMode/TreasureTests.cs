// Edit-mode tests for treasure maps.
using NUnit.Framework;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Treasure;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class TreasureTests
    {
        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa });
            ctx.Locations.Add(new Location { Id = "ruin:1", Name = "Ruínas de Drakis", Kind = LocationKind.Ruin, Controller = Faction.Livre });
            ctx.Locations.Add(new Location { Id = "nebula:0", Name = "Nebulosa Thalys", Kind = LocationKind.Nebula, Controller = Faction.Livre });
            return ctx;
        }

        [Test]
        public void IdsRoundTripAndRejectJunk()
        {
            string id = MapRules.Id(MapGrade.Capitao, 123456u);
            Assert.IsTrue(MapRules.TryParse(id, out var g, out uint s));
            Assert.AreEqual(MapGrade.Capitao, g);
            Assert.AreEqual(123456u, s);
            Assert.IsFalse(MapRules.TryParse("map:9:1", out _, out _));
            Assert.IsFalse(MapRules.TryParse("rank:x", out _, out _));
        }

        [Test]
        public void HuntsRebuildIdenticallyWithFilledText()
        {
            var forge = new MapForge(World());
            foreach (MapGrade g in System.Enum.GetValues(typeof(MapGrade)))
                for (uint i = 0; i < 20; i++)
                {
                    string id = MapRules.Id(g, i * 7919u);
                    var a = forge.Build(id); var b = forge.Build(id);
                    Assert.NotNull(a);
                    Assert.AreEqual(a.Title, b.Title);
                    Assert.AreEqual(a.Briefing, b.Briefing);
                    Assert.AreEqual(a.Steps.Count, b.Steps.Count);
                    Assert.AreNotEqual("planet:-", a.LocationId);
                    Assert.AreNotEqual("nebula:0", a.LocationId);
                    StringAssert.DoesNotContain("{", a.Title + a.Briefing);
                    foreach (var st in a.Steps) foreach (var o in st.Options) StringAssert.DoesNotContain("{", o.Text);
                    Assert.IsTrue(a.Outcomes.Exists(o => o.Id == "success"));
                    Assert.IsTrue(a.Outcomes.Find(o => o.Id == "success").Effects.Exists(e => e.Kind == EffectKind.Money && e.Amount > 0));
                }
        }

        [Test]
        public void BossesDropBetterMaps()
        {
            int bossBest = 0, chestBest = 0;
            for (uint i = 0; i < 2000; i++)
            {
                if (MapRules.Roll(new Rng(i * 2654435761u), true) != MapGrade.Rasgado) bossBest++;
                if (MapRules.Roll(new Rng(i * 2654435761u), false) != MapGrade.Rasgado) chestBest++;
            }
            Assert.Greater(bossBest, chestBest);
        }
    }
}

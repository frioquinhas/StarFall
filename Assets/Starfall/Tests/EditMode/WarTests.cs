// Edit-mode tests for war contracts (letters of marque).
using NUnit.Framework;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Wars;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class WarTests
    {
        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto Âmbar", Kind = LocationKind.FloatingPort, Controller = Faction.Irmandade });
            ctx.Locations.Add(new Location { Id = "station:0", Name = "Estação Sete", Kind = LocationKind.Station, Controller = Faction.Companhia });
            return ctx;
        }

        [Test]
        public void IdsRoundTripAndRejectSelfWar()
        {
            Assert.IsTrue(WarRules.TryParse(WarRules.Id(Faction.Coroa, Faction.Irmandade, 42), out var a, out var b, out int s));
            Assert.AreEqual(Faction.Coroa, a); Assert.AreEqual(Faction.Irmandade, b); Assert.AreEqual(42, s);
            Assert.IsFalse(WarRules.TryParse("war:1:1:3", out _, out _, out _));
            Assert.IsFalse(WarRules.TryParse("war:x", out _, out _, out _));
        }

        [Test]
        public void ContractsTargetTheEnemyAndFillText()
        {
            var forge = new WarForge(World());
            for (int i = 0; i < 30; i++)
            {
                var q = forge.Build(WarRules.Id(Faction.Irmandade, Faction.Coroa, i));
                Assert.NotNull(q);
                Assert.AreEqual("planet:0", q.LocationId);
                StringAssert.DoesNotContain("{", q.Title + q.Briefing);
                StringAssert.DoesNotContain("[", q.Title);
                foreach (var st in q.Steps) foreach (var o in st.Options) StringAssert.DoesNotContain("{", o.Text);
                Assert.AreEqual(q.Title, forge.Build(q.Id).Title);
            }
        }
    }
}

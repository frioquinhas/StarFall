// Edit-mode tests for faction ranks.
using NUnit.Framework;
using Starfall.Gameplay;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Ranks;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class RankTests
    {
        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto de Selkar", Kind = LocationKind.FloatingPort, Controller = Faction.Irmandade });
            ctx.Locations.Add(new Location { Id = "station:0", Name = "Estação Orvane", Kind = LocationKind.Station, Controller = Faction.Companhia });
            ctx.Locations.Add(new Location { Id = "nebula:0", Name = "Nebulosa Thalys", Kind = LocationKind.Nebula, Controller = Faction.Livre });
            return ctx;
        }

        [Test]
        public void SixteenPromotionsWithFilledText()
        {
            var forge = new RankForge(World());
            int n = 0;
            foreach (var q in forge.All)
            {
                n++;
                StringAssert.DoesNotContain("{", q.Title + q.Briefing, q.Id);
                Assert.IsNotEmpty(q.Steps, q.Id);
                foreach (var s in q.Steps) foreach (var o in s.Options) StringAssert.DoesNotContain("{", o.Text, q.Id);
                foreach (var o in q.Outcomes) StringAssert.DoesNotContain("{", o.Text, q.Id);
            }
            Assert.AreEqual(16, n);
        }

        [Test]
        public void RanksFollowTheJournalInOrder()
        {
            var j = new PlayerJournal();
            Assert.AreEqual(0, RankRules.RankOf(j, Faction.Coroa));
            j.Completed.Add(RankRules.Id(Faction.Coroa, 1));
            j.Completed.Add(RankRules.Id(Faction.Coroa, 3));   // a gap does not count
            Assert.AreEqual(1, RankRules.RankOf(j, Faction.Coroa));
            Assert.AreEqual("Corsário com Carta", RankRules.Title(Faction.Coroa, 1));
        }
    }
}

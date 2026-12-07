// Edit-mode tests for space encounters and legends.
using System;
using NUnit.Framework;
using Starfall.Core;
using Starfall.Gen;
using Starfall.Gameplay;
using Starfall.Gameplay.Encounters;
using Starfall.Gameplay.Quests;
using EncounterKind = Starfall.Gameplay.Encounters.EncounterKind;

namespace Starfall.Tests
{
    public class EncounterTests
    {
        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa });
            ctx.Locations.Add(new Location { Id = "nebula:0", Name = "Nebulosa Thalys", Kind = LocationKind.Nebula, Controller = Faction.Livre });
            ctx.Locations.Add(new Location { Id = "ruin:1", Name = "Ruínas de Drakis", Kind = LocationKind.Ruin, Controller = Faction.Livre });
            ctx.Locations.Add(new Location { Id = "belt:0", Name = "Cintura", Kind = LocationKind.AsteroidBelt, Controller = Faction.Livre });
            return ctx;
        }

        [Test]
        public void EveryKindBuildsAPlayableEncounter()
        {
            var ctx = World();
            var legends = EncounterForge.Legends(ctx);
            int serial = 0;
            foreach (EncounterKind k in Enum.GetValues(typeof(EncounterKind)))
                for (int n = 0; n < 6; n++)
                {
                    var ec = new EncounterContext { PlayerId = "client:1", Fame = 30, Wanted = n % 2, Lawman = Faction.Coroa, NearLocationId = "nebula:0", InNebula = true };
                    var q = EncounterForge.Build(ctx, k, ec, ++serial, 100, legends[0]);
                    Assert.IsFalse(string.IsNullOrEmpty(q.Title), k.ToString());
                    StringAssert.DoesNotContain("{", q.Title + q.Briefing);
                    StringAssert.DoesNotContain("[", q.Title + q.Briefing);
                    Assert.IsNotEmpty(q.Steps, k.ToString());
                    Assert.IsTrue(q.Outcomes.Exists(o => o.Id == "ignored"), k.ToString());
                    foreach (var o in q.Outcomes) StringAssert.DoesNotContain("{", o.Text);
                    Assert.Greater(q.ExpiresAt, 100);
                }
        }

        [Test]
        public void FiveDistinctLegendsPerUniverse()
        {
            var a = EncounterForge.Legends(World());
            var b = EncounterForge.Legends(World());
            Assert.AreEqual(5, a.Count);
            for (int i = 0; i < 5; i++) Assert.AreEqual(a[i].Name, b[i].Name);
            for (int i = 0; i < 5; i++) for (int k = i + 1; k < 5; k++) Assert.AreNotEqual(a[i].Name, a[k].Name);
        }

        [Test]
        public void WantedCaptainsMeetMorePatrols()
        {
            int calm = 0, hot = 0;
            for (int i = 0; i < 400; i++)
            {
                if (EncounterForge.Roll(new Rng((uint)i + 1), new EncounterContext { Wanted = 0 }) == EncounterKind.Patrol) calm++;
                if (EncounterForge.Roll(new Rng((uint)i + 1), new EncounterContext { Wanted = 3 }) == EncounterKind.Patrol) hot++;
            }
            Assert.Greater(hot, calm);
        }
    }
}

// Edit-mode tests for rival pirate captains.
using System.Collections.Generic;
using NUnit.Framework;
using Starfall.Gameplay;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Rivals;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class RivalTests
    {
        const string P = "client:1";

        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Livre, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "nebula:0", Name = "Nebulosa Thalys", Kind = LocationKind.Nebula, Controller = Faction.Livre, Danger = 2 });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto de Selkar", Kind = LocationKind.FloatingPort, Controller = Faction.Irmandade, Danger = 1 });
            return ctx;
        }

        static PlayerExposure Rich(bool unguarded = false) => new PlayerExposure
        {
            PlayerId = P, LocationId = "planet:0", Money = 60000, Fame = 50,
            UnguardedShipId = unguarded ? "ship:7" : null, UnguardedShipLocationId = unguarded ? "planet:0" : null
        };

        static RaidPlan RaidSoon(RivalPirates rivals, PlayerExposure e)
        {
            RaidPlan got = null;
            rivals.Warned += p => got = p;
            for (int i = 0; i < 2000 && got == null; i++) rivals.Consider(new[] { e }, i * 10);
            return got;
        }

        [Test]
        public void RosterIsSeededAndNamed()
        {
            var a = new RivalPirates(World(), new FactStore());
            var b = new RivalPirates(World(), new FactStore());
            Assert.AreEqual(RivalPirates.RosterSize, a.Roster.Count);
            for (int i = 0; i < a.Roster.Count; i++) Assert.AreEqual(a.Roster[i].Name, b.Roster[i].Name);
        }

        [Test]
        public void SafeHarbourMeansNoRaids()
        {
            var rivals = new RivalPirates(World(), new FactStore());
            var e = Rich(); e.InSafeHarbour = true;
            for (int i = 0; i < 2000; i++) rivals.Consider(new[] { e }, i * 10);
            Assert.AreEqual(0, rivals.Pending.Count);
        }

        [Test]
        public void UnguardedShipGetsStolenAndCreatesARevengeJob()
        {
            var facts = new FactStore();
            var ctx = World();
            var rivals = new RivalPirates(ctx, facts);
            var plan = RaidSoon(rivals, Rich(true));
            Assert.IsNotNull(plan);
            rivals.Tick(plan.StrikeAt + 1);
            Assert.IsTrue(facts.OfKind(RivalFacts.RaidedPlayer).Count == 1);
            var board = new QuestGenerator(ctx, facts).Offer(P, new RecentHistory(), plan.StrikeAt + 2, 0, 6);
            Assert.IsTrue(board.Exists(q => q.Pattern == Pattern.CaptainDuel || q.Pattern == Pattern.ShipTheftContract), "the robbed player should be offered a way to settle the score");
            var other = new QuestGenerator(ctx, facts).Offer("client:2", new RecentHistory(), plan.StrikeAt + 2, 0, 6);
            Assert.IsFalse(other.Exists(q => q.Tension.ForPlayer == P), "someone else's grudge is not offered to others");
        }

        [Test]
        public void ComingBackFoilsTheRaid()
        {
            var rivals = new RivalPirates(World(), new FactStore());
            var plan = RaidSoon(rivals, Rich(true));
            Assert.IsNotNull(plan);
            rivals.Foil(P, true, plan.StrikeAt - 1);
            rivals.Tick(plan.StrikeAt + 1);
            Assert.AreEqual(1, plan.Captain.Losses);
            Assert.AreEqual(0, plan.Captain.Wins);
            Assert.Less(plan.Captain.Memory.Feeling(P), 0f, "beaten captains hold a grudge");
        }

        [Test]
        public void KilledCaptainIsReplaced()
        {
            var facts = new FactStore();
            var rivals = new RivalPirates(World(), facts);
            var first = rivals.Roster[0];
            rivals.Killed(first.Id, P, 1);
            Assert.IsFalse(first.Alive);
            int alive = 0; foreach (var c in rivals.Roster) if (c.Alive) alive++;
            Assert.AreEqual(RivalPirates.RosterSize, alive);
            Assert.IsTrue(facts.Has(FactKinds.NpcDead, first.Id));
        }
    }
}

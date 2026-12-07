// Edit-mode tests for bounties and hunters.
using System.Collections.Generic;
using NUnit.Framework;
using Starfall.Gameplay;
using Starfall.Gameplay.Law;
using Starfall.Gameplay.Quests;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class BountyTests
    {
        const string P = "client:1";

        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa, Danger = 0 });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto de Selkar", Kind = LocationKind.FloatingPort, Controller = Faction.Irmandade, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "station:0", Name = "Estação Orvane", Kind = LocationKind.Station, Controller = Faction.Companhia, Danger = 1 });
            return ctx;
        }

        static Dictionary<Faction, Standing> Wanted(int stars)
        {
            var d = new Dictionary<Faction, Standing>();
            foreach (var f in FactionRules.All) d[f] = new Standing();
            d[Faction.Coroa] = new Standing { Wanted = stars, Fame = 40 };
            return d;
        }

        [Test]
        public void ThreeStarsPostABountyAndClearingRemovesIt()
        {
            var facts = new FactStore();
            var board = new BountyBoard(World(), facts);
            board.UpdatePlayer(P, Wanted(2), "planet:0", 0);
            Assert.IsNull(board.For(P));
            board.UpdatePlayer(P, Wanted(3), "planet:0", 1);
            Assert.IsNotNull(board.For(P));
            Assert.AreEqual(Faction.Coroa, board.For(P).PostedBy);
            board.UpdatePlayer(P, Wanted(1), "planet:0", 2);
            Assert.IsNull(board.For(P));
        }

        [Test]
        public void FourStarsSendANamedHunterWhoArrivesLater()
        {
            var board = new BountyBoard(World(), new FactStore());
            Hunter sent = null, arrived = null;
            board.HunterDispatched += h => sent = h;
            board.HunterArrived += h => arrived = h;
            board.UpdatePlayer(P, Wanted(4), "planet:0", 0);
            Assert.IsNotNull(sent);
            StringAssert.IsMatch(".+", sent.Name);
            board.Tick(BountyBoard.HunterTravelSeconds - 1);
            Assert.IsNull(arrived);
            board.Tick(BountyBoard.HunterTravelSeconds + 1);
            Assert.AreSame(sent, arrived);
        }

        [Test]
        public void HidingMakesTheHunterLoseTheTrail()
        {
            var board = new BountyBoard(World(), new FactStore());
            Hunter arrived = null;
            board.HunterArrived += h => arrived = h;
            board.UpdatePlayer(P, Wanted(5), "planet:0", 0);
            board.Evade(P);
            board.Tick(BountyBoard.HunterTravelSeconds + 1);
            Assert.IsNull(arrived);
        }

        [Test]
        public void BountyBecomesAJobForOthersButNotForTheTarget()
        {
            var facts = new FactStore();
            var ctx = World();
            ctx.People[P] = new CastMember { Id = P, Name = "Barba Azul", Title = "", Faction = Faction.Irmandade };
            var board = new BountyBoard(ctx, facts);
            board.UpdatePlayer(P, Wanted(4), "planet:0", 0);
            var gen = new QuestGenerator(ctx, facts);
            var forOther = gen.Offer("client:2", new RecentHistory(), 1, 0, 6);
            var hunt = forOther.Find(q => q.Pattern == Pattern.BountyHunt);
            Assert.IsNotNull(hunt, "other players should see the bounty");
            StringAssert.Contains("Barba Azul", hunt.Title);
            Assert.AreEqual(board.For(P).Amount, hunt.Reward);
            var forTarget = gen.Offer(P, new RecentHistory(), 1, 0, 6);
            Assert.IsFalse(forTarget.Exists(q => q.Pattern == Pattern.BountyHunt && q.Tension.Subject == P));
        }

        [Test]
        public void ClaimedBountyIsNoLongerOffered()
        {
            var facts = new FactStore();
            var ctx = World();
            var board = new BountyBoard(ctx, facts);
            board.PostOnNpc("npc:rival:0", Faction.Coroa, 6000, "port:0", 0);
            Assert.AreEqual(6000, board.Claim("npc:rival:0", "client:2", 1));
            var offers = new QuestGenerator(ctx, facts).Offer("client:3", new RecentHistory(), 2, 0, 6);
            Assert.IsFalse(offers.Exists(q => q.Pattern == Pattern.BountyHunt));
        }
    }
}

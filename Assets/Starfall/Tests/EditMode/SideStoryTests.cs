// Edit-mode tests for the hand-written side stories.
using System.Collections.Generic;
using NUnit.Framework;
using Starfall.Gameplay;
using Starfall.Gameplay.Quests;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class SideStoryTests
    {
        const string P = "client:1";

        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa, Danger = 0 });
            ctx.Locations.Add(new Location { Id = "planet:1", Name = "Drakis", Kind = LocationKind.Planet, Controller = Faction.Livre, Danger = 3 });
            ctx.Locations.Add(new Location { Id = "ruin:1", Name = "Ruínas de Drakis", Kind = LocationKind.Ruin, Controller = Faction.Livre, Danger = 3 });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto de Selkar", Kind = LocationKind.FloatingPort, Controller = Faction.Irmandade, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "station:0", Name = "Estação Orvane", Kind = LocationKind.Station, Controller = Faction.Companhia, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "nebula:0", Name = "Nebulosa Thalys", Kind = LocationKind.Nebula, Controller = Faction.Livre, Danger = 2 });
            ctx.Locations.Add(new Location { Id = "belt:0", Name = "Cintura de Tortuga", Kind = LocationKind.AsteroidBelt, Controller = Faction.Livre, Danger = 1 });
            return ctx;
        }

        [Test]
        public void SixteenChainsOfThreeWithFilledText()
        {
            var side = new SideStories(World());
            Assert.AreEqual(16, side.Chains.Count);
            foreach (var c in side.Chains)
            {
                Assert.GreaterOrEqual(c.Quests.Count, 3, c.Id);
                StringAssert.DoesNotContain("{", c.Teaser);
                foreach (var q in c.Quests)
                {
                    StringAssert.DoesNotContain("{", q.Title + q.Briefing, q.Id);
                    Assert.IsNotEmpty(q.Steps, q.Id);
                    foreach (var s in q.Steps) foreach (var o in s.Options) StringAssert.DoesNotContain("{", o.Text, q.Id);
                    foreach (var o in q.Outcomes) StringAssert.DoesNotContain("{", o.Text, q.Id);
                    Assert.IsNotNull(q.Outcomes.Find(o => o.Id == "failed"), q.Id);
                }
            }
        }

        [Test]
        public void ChainsUnlockWithProgressAndRunInOrder()
        {
            var side = new SideStories(World());
            var book = new QuestBook(new ReputationBook(), new FactStore());
            var j = book.Journal(P);
            var none = new SideContext { Fame = 0, Standing = new Dictionary<Faction, Standing>() };
            Assert.IsEmpty(side.Available(j, none), "nothing before the prologue");

            j.Completed.Add(StoryIds.Prologue);
            var first = side.Available(j, none);
            Assert.AreEqual(1, first.Count);
            Assert.AreEqual("side:cozinheiro:1", first[0].Id);

            book.Accept(P, first[0]);
            Assert.IsEmpty(side.Available(j, none), "the next quest waits until this one is done");
            book.Resolve(P, first[0].Id, "success", 0);
            Assert.AreEqual("side:cozinheiro:2", side.Available(j, none)[0].Id);

            var famous = new SideContext { Fame = 45, Standing = new Dictionary<Faction, Standing>() };
            var ids = side.Available(j, famous).ConvertAll(q => q.Id);
            CollectionAssert.Contains(ids, "side:cartografa:1");
            CollectionAssert.Contains(ids, "side:leviata:1");
        }

        [Test]
        public void CopiesKeepProgressSeparatePerPlayer()
        {
            var side = new SideStories(World());
            var book = new QuestBook(new ReputationBook(), new FactStore());
            var a = book.Journal("client:1"); var b = book.Journal("client:2");
            a.Completed.Add(StoryIds.Prologue); b.Completed.Add(StoryIds.Prologue);
            var none = new SideContext { Fame = 0, Standing = new Dictionary<Faction, Standing>() };
            var qa = side.Available(a, none)[0]; var qb = side.Available(b, none)[0];
            Assert.AreNotSame(qa, qb);
            book.Accept("client:1", qa);
            book.Notify("client:1", ObjectiveKind.GoTo, null, qa.Steps[0].Options[0].LocationId);
            Assert.IsTrue(qa.Steps[0].Done);
            Assert.IsFalse(qb.Steps[0].Done);
        }
    }
}

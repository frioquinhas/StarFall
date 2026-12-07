// Edit-mode tests for the mission generator and the main story.
using System.Collections.Generic;
using NUnit.Framework;
using Starfall.Gameplay;
using Starfall.Gameplay.Quests;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class QuestTests
    {
        const string P = "client:1";

        static WorldContext World(string seed = "tortuga-7")
        {
            var ctx = new WorldContext { UniverseSeed = seed, SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa, Danger = 0 });
            ctx.Locations.Add(new Location { Id = "planet:1", Name = "Drakis", Kind = LocationKind.Planet, Controller = Faction.Livre, Danger = 3 });
            ctx.Locations.Add(new Location { Id = "ruin:1", Name = "Ruínas de Drakis", Kind = LocationKind.Ruin, Controller = Faction.Livre, Danger = 3 });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto Flutuante de Selkar", Kind = LocationKind.FloatingPort, Controller = Faction.Irmandade, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "station:0", Name = "Estação Orvane", Kind = LocationKind.Station, Controller = Faction.Companhia, Danger = 1 });
            ctx.Locations.Add(new Location { Id = "nebula:0", Name = "Nebulosa Thalys", Kind = LocationKind.Nebula, Controller = Faction.Livre, Danger = 2 });
            ctx.Locations.Add(new Location { Id = "belt:0", Name = "Cintura de Tortuga", Kind = LocationKind.AsteroidBelt, Controller = Faction.Livre, Danger = 1 });
            return ctx;
        }

        static string Signature(List<Quest> qs)
        {
            var parts = new List<string>();
            foreach (var q in qs) parts.Add(q.Id + "|" + q.Title + "|" + q.Briefing + "|" + q.Steps.Count + "|" + q.Reward);
            return string.Join("\n", parts);
        }

        [Test]
        public void SameSeedSameBoard()
        {
            var a = new QuestGenerator(World(), new FactStore()).Offer(P, new RecentHistory(), 0, 3);
            var b = new QuestGenerator(World(), new FactStore()).Offer(P, new RecentHistory(), 0, 3);
            Assert.IsNotEmpty(a);
            Assert.AreEqual(Signature(a), Signature(b));
        }

        [Test]
        public void DifferentSeedsGiveDifferentBoards()
        {
            var a = new QuestGenerator(World("a"), new FactStore()).Offer(P, new RecentHistory(), 0, 3);
            var b = new QuestGenerator(World("b"), new FactStore()).Offer(P, new RecentHistory(), 0, 3);
            Assert.AreNotEqual(Signature(a), Signature(b));
        }

        [Test]
        public void BoardHasVarietyAndNoUnfilledText()
        {
            var qs = new QuestGenerator(World(), new FactStore()).Offer(P, new RecentHistory(), 0, 1, 4);
            var patterns = new HashSet<Pattern>();
            foreach (var q in qs)
            {
                if (q.ParentId == null) patterns.Add(q.Pattern);
                StringAssert.DoesNotContain("{", q.Title + q.Briefing);
                StringAssert.DoesNotContain("[", q.Title + q.Briefing);
                foreach (var s in q.Steps) foreach (var o in s.Options) StringAssert.DoesNotContain("{", o.Text);
                Assert.Greater(q.Reward, 0);
                Assert.IsTrue(q.Outcomes.Exists(o => o.Id == "success"));
            }
            Assert.GreaterOrEqual(patterns.Count, 3, "a board should not offer the same kind of job over and over");
        }

        [Test]
        public void FactsCreateFollowUpTensions()
        {
            var facts = new FactStore();
            facts.Add(FactKinds.ConvoyLost, "station:0", 0, P, "Companhia");
            var tensions = TensionFinder.Find(World(), facts, 10, 0);
            Assert.IsTrue(tensions.Exists(t => t.Kind == TensionKind.Revenge && t.Party == Faction.Companhia && t.Subject == P));
        }

        [Test]
        public void NobodyHiresYouAgainstYourself()
        {
            var facts = new FactStore();
            for (int i = 0; i < 5; i++) facts.Add(FactKinds.ConvoyLost, "station:0", 0, P, "Companhia");
            var qs = new QuestGenerator(World(), facts).Offer(P, new RecentHistory(), 0, 0);
            foreach (var q in qs) Assert.AreNotEqual(P, q.Tension.Subject);
        }

        [Test]
        public void CompletingStepsFinishesQuestAndAppliesConsequences()
        {
            var book = new ReputationBook();
            var facts = new FactStore();
            var ctx = World();
            var gen = new QuestGenerator(ctx, facts);
            var t = new Tension { Kind = TensionKind.Rivalry, Party = Faction.Irmandade, Opponent = Faction.Irmandade, LocationId = "port:0" };
            var q = gen.Build(t, Pattern.CaptainDuel, 0, 0, 0, QuestGenerator.MaxDepth, null)[0];  // max depth: no sub-quests
            var quests = new QuestBook(book, facts);
            Outcome ended = null;
            int money = 0;
            quests.Finished += (_, _, o) => ended = o;
            quests.Rewarded += (_, _, e) => { if (e.Kind == EffectKind.Money) money += (int)e.Amount; };
            Assert.IsTrue(quests.Accept(P, q));
            // walk every step with its first option (twists can add steps)
            int guard = 0;
            while (q.Current != null && guard++ < 20)
            {
                var o = q.Current.Options[0];
                if (o.Kind == ObjectiveKind.Choose) break;
                quests.Notify(P, o.Kind, o.TargetId, o.LocationId, o.Count);
            }
            if (q.Current != null) quests.Resolve(P, q.Id, "success", 1);
            Assert.IsNotNull(ended);
            Assert.AreEqual(QuestState.Done, q.State);
            Assert.Greater(money, 0);
            Assert.IsTrue(facts.Has(FactKinds.QuestDone, q.Id));
        }

        [Test]
        public void SubQuestGatesItsStep()
        {
            var facts = new FactStore();
            var gen = new QuestGenerator(World(), facts);
            // search seeds/indices until a quest with a sub-quest shows up
            List<Quest> built = null;
            for (int i = 0; i < 60 && built == null; i++)
            {
                var r = gen.Build(new Tension { Kind = TensionKind.RichRoute, Party = Faction.Irmandade, Opponent = Faction.Companhia, LocationId = "station:0" }, Pattern.ConvoyRaid, 0, i, 0, 0, null);
                if (r.Count > 1) built = r;
            }
            Assert.IsNotNull(built, "about 30% of quests should have a sub-quest");
            var main = built[0];
            var gated = main.Steps.Find(s => s.SubQuestId != null);
            Assert.IsNotNull(gated);
            Assert.AreEqual(main.Id, built[1].ParentId);
        }

        [Test]
        public void StoryUnlocksInOrderAndEndsInAChoice()
        {
            var ctx = World();
            var story = new StoryCampaign(ctx);
            var quests = new QuestBook(new ReputationBook(), new FactStore());
            var j = quests.Journal(P);

            var first = story.Available(j);
            Assert.AreEqual(1, first.Count);
            Assert.AreEqual(StoryIds.Prologue, first[0].Id);
            quests.Accept(P, first[0]);
            quests.Resolve(P, StoryIds.Prologue, "success", 0);

            var second = story.Available(j);
            Assert.AreEqual(StoryIds.Act1, second[0].Id);
            quests.Accept(P, second[0]);
            quests.Resolve(P, StoryIds.Act1, "success", 0);

            var act2 = story.Available(j);
            Assert.AreEqual(4, act2.Count, "four fragments, any order");
            foreach (var q in act2) { quests.Accept(P, q); quests.Resolve(P, q.Id, "success", 0); }

            var last = story.Available(j);
            Assert.IsTrue(last.Exists(q => q.Id == StoryIds.Act3));
            var a3 = last.Find(q => q.Id == StoryIds.Act3);
            Assert.IsTrue(a3.Outcomes.Exists(o => o.Id == StoryIds.EndOpenSky));
            Assert.IsTrue(a3.Outcomes.Exists(o => o.Id == StoryIds.EndIronCrown));
            Assert.IsTrue(a3.Outcomes.Exists(o => o.Id == StoryIds.EndPirateRepublic));
        }

        [Test]
        public void StoryEndingReshapesTensions()
        {
            var facts = new FactStore();
            facts.Add(FactKinds.StoryEnding, StoryIds.EndOpenSky, 0, P);
            var tensions = TensionFinder.Find(World(), facts, 1, 0);
            Assert.IsTrue(tensions.Exists(t => t.Kind == TensionKind.Oppression && t.SourceFactId != null));
        }

        [Test]
        public void LegendaryTreasureIsOfferedOnlyOnce()
        {
            var facts = new FactStore();
            var gen = new QuestGenerator(World(), facts);
            var t = new Tension { Kind = TensionKind.LostTreasure, Party = Faction.Irmandade, Opponent = Faction.Livre, LocationId = "ruin:1" };
            var q = gen.Build(t, Pattern.LostTreasure, 0, 0, 0, QuestGenerator.MaxDepth, null)[0];
            Assert.IsTrue(q.Legendary);
            facts.Add(FactKinds.TreasureTaken, "ruin:1", 0, P);
            for (int epoch = 0; epoch < 10; epoch++)
                foreach (var o in gen.Offer(P, new RecentHistory(), 0, epoch, 9))
                    Assert.AreNotEqual(q.Id, o.Id);
        }
    
        [Test]
        public void EveryPatternBuildsWithFilledText()
        {
            var gen = new QuestGenerator(World(), new FactStore());
            foreach (Pattern p in System.Enum.GetValues(typeof(Pattern)))
                for (int i = 0; i < 8; i++)
                {
                    var t = new Tension { Kind = TensionKind.RichRoute, Party = Faction.Livre, Opponent = Faction.Companhia, LocationId = i % 2 == 0 ? "planet:1" : "port:0", Subject = "npc:x" };
                    var q = gen.Build(t, p, i, i, 0, QuestGenerator.MaxDepth, null)[0];
                    StringAssert.DoesNotContain("{", q.Title + q.Briefing, p.ToString());
                    foreach (var s in q.Steps) foreach (var o in s.Options) StringAssert.DoesNotContain("{", o.Text, p.ToString());
                    foreach (var o in q.Outcomes) StringAssert.DoesNotContain("{", o.Text, p.ToString());
                    Assert.Greater(q.Reward, 0, p.ToString());
                }
        }
}
}

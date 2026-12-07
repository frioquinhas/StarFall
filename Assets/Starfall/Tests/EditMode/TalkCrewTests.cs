// Edit-mode tests for generated speech and the crew.
using System.Collections.Generic;
using NUnit.Framework;
using Starfall.Core;
using Starfall.Gen;
using Starfall.Gameplay;
using Starfall.Gameplay.Crews;
using Starfall.Gameplay.Galaxy;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Speech;

namespace Starfall.Tests
{
    public class TalkCrewTests
    {
        static WorldContext World()
        {
            var ctx = new WorldContext { UniverseSeed = "tortuga-7", SystemName = "Tortuga" };
            ctx.Locations.Add(new Location { Id = "planet:0", Name = "Velmar", Kind = LocationKind.Planet, Controller = Faction.Coroa });
            ctx.Locations.Add(new Location { Id = "port:0", Name = "Porto de Selkar", Kind = LocationKind.FloatingPort, Controller = Faction.Irmandade });
            return ctx;
        }

        [Test]
        public void BarksHaveNoUnfilledTemplates()
        {
            var r = new Rng(7);
            foreach (Situation s in System.Enum.GetValues(typeof(Situation)))
                foreach (var st in new[] { new Standing(), new Standing { Esteem = 90, Fame = 80 }, new Standing { Esteem = -90, Fame = 80 } })
                {
                    var line = Dialogue.Bark(r, Faction.Coroa, st, s, new Personality { Courage = 0.8f });
                    Assert.IsFalse(string.IsNullOrWhiteSpace(line));
                    StringAssert.DoesNotContain("{", line);
                    StringAssert.DoesNotContain("[", line);
                }
        }

        [Test]
        public void RumoursComeFromFacts()
        {
            var ctx = World();
            var facts = new FactStore();
            facts.Add(SimFacts.TerritoryChanged, "planet:0", 10, null, "Coroa>Livre");
            facts.Add(SimFacts.ConvoyLaunched, "planet:0", 20, null, "port:0|Companhia");
            var list = RumourMill.Rumours(ctx, facts, 30, 5, new Rng(3));
            Assert.AreEqual(2, list.Count);
            Assert.IsTrue(list.Exists(l => l.Contains("Colónias Livres")));
            Assert.IsTrue(list.Exists(l => l.Contains("Companhia Mercante") && l.Contains("Porto de Selkar")));
            var quiet = RumourMill.Rumours(ctx, new FactStore(), 30, 3, new Rng(3));
            Assert.AreEqual(1, quiet.Count);
        }

        [Test]
        public void CandidatesAreDeterministic()
        {
            var a = CrewForge.Candidates("s", "port:0", 4, 10);
            var b = CrewForge.Candidates("s", "port:0", 4, 10);
            Assert.AreEqual(3, a.Count);
            for (int i = 0; i < 3; i++) { Assert.AreEqual(a[i].Name, b[i].Name); Assert.AreEqual(a[i].Wage, b[i].Wage); }
        }

        static CrewMember Hand(string id, Trait t, float loyalty = 50) =>
            new CrewMember { Id = id, Name = id, Role = CrewRole.Artilheiro, Skill = 2, Traits = t, Loyalty = loyalty, Wage = 10 };

        [Test]
        public void HonourableHandsHateBetrayal()
        {
            var roster = new CrewRoster();
            var log = new List<CrewEvent>();
            roster.Hire(Hand("a", Trait.Honrado), 0, log);
            roster.Hire(Hand("b", Trait.Ganancioso), 0, log);
            var q = new Quest { Pattern = Pattern.ConvoyRaid };
            roster.React(q, new Outcome { Id = "sellout" }, log);
            Assert.Less(roster.Members.Find(m => m.Id == "a").Loyalty, 50);
            Assert.Greater(roster.Members.Find(m => m.Id == "b").Loyalty, 50);
            Assert.IsTrue(log.Exists(e => e.Kind == CrewEventKind.Disapproved && e.MemberId == "a"));
        }

        [Test]
        public void UnpaidCrewMutinies()
        {
            var roster = new CrewRoster();
            for (int i = 0; i < 6; i++) roster.Hire(Hand("h" + i, Trait.None, 30), 0, null);
            int wallet = 0;
            roster.PayWages(0, ref wallet, null);
            var log = new List<CrewEvent>();
            roster.PayWages(1, ref wallet, log);
            Assert.IsTrue(log.Exists(e => e.Kind == CrewEventKind.Mutiny));
            Assert.Less(roster.Members.Count, 6);
            Assert.Greater(roster.Members.Count, 0);
        }

        [Test]
        public void PaidCrewGetsHappier()
        {
            var roster = new CrewRoster();
            roster.Hire(Hand("a", Trait.None), 0, null);
            int wallet = 100;
            roster.PayWages(0, ref wallet, null);
            roster.PayWages(3, ref wallet, null);
            Assert.AreEqual(70, wallet);
            Assert.Greater(roster.Members[0].Loyalty, 50);
        }
    }
}

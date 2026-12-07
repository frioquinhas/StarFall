// Edit-mode tests for the pure gameplay rules. Run from Window > General > Test Runner
// once com.unity.test-framework is installed.
using NUnit.Framework;
using Starfall.Gameplay;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class GameplayTests
    {
        const string P = "client:1";

        [Test]
        public void UnwitnessedCrimeHasNoConsequence()
        {
            var book = new ReputationBook();
            var crimes = new CrimeSystem(book);
            crimes.Commit(CrimeKind.StealDockedShip, P, Faction.Coroa, "sys:test", 0, 0);
            crimes.Tick(10_000);
            Assert.AreEqual(0, book.Get(P, Faction.Coroa).Stars);
            Assert.AreEqual(0f, book.Get(P, Faction.Coroa).Esteem);
        }

        [Test]
        public void WitnessedCrimeIsReportedAfterDelay()
        {
            var book = new ReputationBook();
            var crimes = new CrimeSystem(book);
            crimes.Commit(CrimeKind.StealMilitaryShip, P, Faction.Coroa, "sys:test", 1, 0);
            crimes.Tick(1);
            Assert.AreEqual(0, book.Get(P, Faction.Coroa).Stars, "news has not arrived yet");
            crimes.Tick(CrimeSystem.ReportDelaySameSystem + 1);
            var s = book.Get(P, Faction.Coroa);
            Assert.Greater(s.Stars, 0);
            Assert.Less(s.Esteem, 0f);
            Assert.Greater(s.Fame, 0f);
        }

        [Test]
        public void HurtingTheCrownPleasesTheBrotherhood()
        {
            var book = new ReputationBook();
            float before = book.Get(P, Faction.Irmandade).Esteem;
            book.Apply(P, Faction.Coroa, -40, 10);
            Assert.Greater(book.Get(P, Faction.Irmandade).Esteem, before);
            Assert.Less(book.Get(P, Faction.Companhia).Esteem, FactionRules.Get(Faction.Companhia).StartingEsteem);
        }

        [Test]
        public void SilencedWitnessesStopTheReport()
        {
            var book = new ReputationBook();
            var crimes = new CrimeSystem(book);
            var c = crimes.Commit(CrimeKind.RaidConvoy, P, Faction.Companhia, "sys:test", 2, 0);
            crimes.Silence(c.Id, 2);
            crimes.Tick(10_000);
            Assert.AreEqual(0, book.Get(P, Faction.Companhia).Stars);
        }

        [Test]
        public void WantedLevelCoolsDown()
        {
            var book = new ReputationBook();
            book.AddWanted(P, Faction.Coroa, 3, 0);
            book.Tick(4 * 3600, 4 * 3600);
            Assert.Less(book.Get(P, Faction.Coroa).Wanted, 3f);
        }

        [Test]
        public void TakingAFactionShipIsTheftAndMakesItHot()
        {
            var reg = new ShipRegistry("tortuga-7");
            reg.Register("ship:1", ShipClass.Fragata, 70000, Owner.OfFaction(Faction.Coroa), "Leão", 3, military: true);
            var res = reg.Take("ship:1", P, TakeMethod.Stealth, Faction.Coroa);
            Assert.IsTrue(res.IsTheft);
            Assert.AreEqual(CrimeKind.StealMilitaryShip, res.Crime);
            Assert.IsTrue(res.Ship.Hot);
            Assert.IsTrue(reg.RecognisedAsStolen("ship:1", Faction.Companhia));
            Assert.IsFalse(reg.RecognisedAsStolen("ship:1", Faction.Irmandade));
        }

        [Test]
        public void FencePriceIsDeterministicAndInRange()
        {
            var a = new ShipRegistry("tortuga-7");
            var b = new ShipRegistry("tortuga-7");
            foreach (var r in new[] { a, b })
            {
                r.Register("ship:9", ShipClass.Galeao, 45000, Owner.OfFaction(Faction.Companhia), "Fortuna", 1);
                r.Take("ship:9", P, TakeMethod.Boarding, Faction.Coroa);
            }
            int price = a.FenceValue("ship:9");
            Assert.AreEqual(price, b.FenceValue("ship:9"));
            Assert.That(price, Is.InRange((int)(45000 * ShipRegistry.FenceMin), (int)(45000 * ShipRegistry.FenceMax)));
        }

        [Test]
        public void CleaningMakesTheShipLegal()
        {
            var reg = new ShipRegistry("tortuga-7");
            var rec = reg.Register("ship:2", ShipClass.Chalupa, 8000, Owner.OfFaction(Faction.Companhia), "Gaivota", 1);
            string oldTransponder = rec.Transponder;
            reg.Take("ship:2", P, TakeMethod.Stealth, Faction.Coroa);
            reg.Clean("ship:2", "Vingança", 7);
            Assert.IsFalse(rec.Hot);
            Assert.AreNotEqual(oldTransponder, rec.Transponder);
            Assert.IsFalse(reg.Take("ship:2", P, TakeMethod.Stealth, Faction.Coroa).IsTheft);
        }

        [Test]
        public void RobbedNpcRemembersAndHoldsAGrudge()
        {
            var npc = new NpcMemory("npc:kade", Personality.FromSeed("tortuga-7", "npc:kade"));
            npc.Remember(P, EncounterKind.ShipStolen, -1, 0);
            Assert.Less(npc.Feeling(P), 0f);
            Assert.IsTrue(npc.Holds(P, EncounterKind.ShipStolen));
            for (int i = 0; i < 30; i++) npc.Remember("client:2", EncounterKind.Met, 0.1f, i);
            Assert.AreEqual(NpcMemory.Capacity, npc.Encounters.Count);
        }
    }
}

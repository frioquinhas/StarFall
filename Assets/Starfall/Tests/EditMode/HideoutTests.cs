// Edit-mode tests for the pirate hideout.
using NUnit.Framework;
using Starfall.Gameplay.Hideouts;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class HideoutTests
    {
        [Test]
        public void BuildOnlyInLawlessPortsAndGrowInPlace()
        {
            var s = new HideoutSheet();
            Assert.AreEqual(HideoutRules.Refusal.WrongPort, HideoutRules.TryBuild(s, "port:1", Faction.Coroa, 999999, 0, out _));
            Assert.AreEqual(HideoutRules.Refusal.NoMoney, HideoutRules.TryBuild(s, "port:1", Faction.Livre, 10, 0, out _));
            Assert.AreEqual(HideoutRules.Refusal.None, HideoutRules.TryBuild(s, "port:1", Faction.Livre, 999999, 0, out int p1));
            Assert.AreEqual(HideoutRules.Cost(1), p1);
            Assert.AreEqual(HideoutRules.Refusal.OtherPort, HideoutRules.TryBuild(s, "port:2", Faction.Irmandade, 999999, 0, out _));
            Assert.AreEqual(HideoutRules.Refusal.None, HideoutRules.TryBuild(s, "port:1", Faction.Livre, 999999, 0, out _));
            Assert.AreEqual(HideoutRules.Refusal.None, HideoutRules.TryBuild(s, "port:1", Faction.Livre, 999999, 0, out _));
            Assert.AreEqual(HideoutRules.Refusal.Maxed, HideoutRules.TryBuild(s, "port:1", Faction.Livre, 999999, 0, out _));
            Assert.AreEqual(3, s.Level);
        }

        [Test]
        public void TributeAccruesAndCaps()
        {
            var s = new HideoutSheet();
            HideoutRules.TryBuild(s, "port:1", Faction.Livre, 999999, 10, out _);
            Assert.AreEqual(0, HideoutRules.Collect(s, 10));
            Assert.AreEqual(2 * HideoutRules.TributePerDay(1), HideoutRules.Collect(s, 12));
            Assert.AreEqual(HideoutRules.MaxDaysOfTribute * HideoutRules.TributePerDay(1), HideoutRules.Collect(s, 100));
            s.LastCollectDay = -1;
            Assert.AreEqual(0, HideoutRules.Collect(s, 5));
        }

        [Test]
        public void RestOncePerDay()
        {
            var s = new HideoutSheet();
            Assert.IsFalse(HideoutRules.Rest(s, 1));
            HideoutRules.TryBuild(s, "port:1", Faction.Livre, 999999, 1, out _);
            Assert.IsTrue(HideoutRules.Rest(s, 1));
            Assert.IsFalse(HideoutRules.Rest(s, 1));
            Assert.IsTrue(HideoutRules.Rest(s, 2));
        }
    }
}

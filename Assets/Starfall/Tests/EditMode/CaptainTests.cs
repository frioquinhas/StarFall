// Edit-mode tests for captain progression.
using NUnit.Framework;
using Starfall.Gameplay.Progression;

namespace Starfall.Tests
{
    public class CaptainTests
    {
        [Test]
        public void LevelsGivePointsAndCapAtFifty()
        {
            var s = new CaptainSheet();
            Assert.AreEqual(0, CaptainRules.AddXp(s, 50));
            int gained = CaptainRules.AddXp(s, CaptainRules.XpFor(5));
            Assert.AreEqual(4, gained);
            Assert.AreEqual(5, s.Level);
            Assert.AreEqual(4, s.Points);
            CaptainRules.AddXp(s, 100000000);
            Assert.AreEqual(CaptainRules.MaxLevel, s.Level);
        }

        [Test]
        public void TalentsCostPointsAndStopAtFive()
        {
            var s = new CaptainSheet { Points = 7 };
            for (int i = 0; i < 7; i++) CaptainRules.Spend(s, Talent.Labia);
            Assert.AreEqual(5, s.Rank(Talent.Labia));
            Assert.AreEqual(2, s.Points);
            Assert.AreEqual(0.4f, CaptainRules.BribeDiscount(s), 1e-4);
            Assert.IsFalse(CaptainRules.Spend(new CaptainSheet(), Talent.Faro));
        }

        [Test]
        public void CurveTakesLongEnoughForAFortyHourGame()
        {
            // a typical job gives ~150 xp; level 50 should need many hundreds of jobs and fights
            Assert.Greater(CaptainRules.XpFor(50), 40000);
            Assert.Less(CaptainRules.XpFor(2), 200);
        }
    }
}

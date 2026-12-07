// Edit-mode tests for shipyard fittings.
using System.Collections.Generic;
using NUnit.Framework;
using Starfall.Gameplay.Shipyard;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class YardTests
    {
        [Test]
        public void CostsRiseAndLevelsNeedVeterans()
        {
            for (int f = 0; f < YardRules.FittingCount; f++)
                for (int l = 2; l <= YardRules.MaxLevel; l++)
                    Assert.Greater(YardRules.Cost((Fitting)f, l), YardRules.Cost((Fitting)f, l - 1));
            Assert.AreEqual(1, YardRules.CaptainLevelFor(1));
            Assert.LessOrEqual(YardRules.CaptainLevelFor(YardRules.MaxLevel), 50);
        }

        [Test]
        public void BuyingChecksPortCaptainAndMoney()
        {
            var s = new YardSheet();
            var offered = new List<Fitting> { Fitting.Canhoes };
            Assert.AreEqual(YardRules.Refusal.NotSold, YardRules.TryBuy(s, Fitting.Blindagem, 50, 999999, offered, out _));
            Assert.AreEqual(YardRules.Refusal.NoMoney, YardRules.TryBuy(s, Fitting.Canhoes, 50, 10, offered, out _));
            Assert.AreEqual(YardRules.Refusal.None, YardRules.TryBuy(s, Fitting.Canhoes, 1, 999999, offered, out int price));
            Assert.AreEqual(YardRules.Cost(Fitting.Canhoes, 1), price);
            Assert.AreEqual(1, s.Level(Fitting.Canhoes));
            Assert.AreEqual(YardRules.Refusal.CaptainTooGreen, YardRules.TryBuy(s, Fitting.Canhoes, 1, 999999, offered, out _));
            for (int l = 2; l <= YardRules.MaxLevel; l++) Assert.AreEqual(YardRules.Refusal.None, YardRules.TryBuy(s, Fitting.Canhoes, 50, 999999, offered, out _));
            Assert.AreEqual(YardRules.Refusal.Maxed, YardRules.TryBuy(s, Fitting.Canhoes, 50, 999999, offered, out _));
        }

        [Test]
        public void MultipliersStayInSaneRanges()
        {
            Assert.AreEqual(1f, YardRules.DamageMul(0));
            Assert.AreEqual(1f, YardRules.ArmorFactor(0));
            Assert.Greater(YardRules.ReloadMul(YardRules.MaxLevel), 0.3f);
            Assert.Greater(YardRules.HeatMul(YardRules.MaxLevel), 0f);
            Assert.Greater(YardRules.RepairDelay(YardRules.MaxLevel), 0f);
        }

        [Test]
        public void PortsSellThreeDistinctFittings()
        {
            foreach (Faction f in System.Enum.GetValues(typeof(Faction)))
                for (int p = 0; p < 6; p++)
                {
                    var o = YardRules.Offers("seed-x", "port-" + p, f);
                    Assert.AreEqual(3, o.Count);
                    Assert.AreEqual(3, new HashSet<Fitting>(o).Count);
                    CollectionAssert.AreEqual(o, YardRules.Offers("seed-x", "port-" + p, f));
                }
        }
    }
}

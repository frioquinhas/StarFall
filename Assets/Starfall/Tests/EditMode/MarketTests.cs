// Edit-mode tests for port markets.
using NUnit.Framework;
using Starfall.Explore;
using Starfall.Gameplay.Trade;
using Starfall.Gen;

namespace Starfall.Tests
{
    public class MarketTests
    {
        [Test]
        public void BuyIsAlwaysAboveSellAndListingsAreStable()
        {
            var a = Market.Listing("tortuga-7", "port:0", Faction.Irmandade, 4);
            var b = Market.Listing("tortuga-7", "port:0", Faction.Irmandade, 4);
            Assert.AreEqual(12, a.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.Greater(a[i].Buy, a[i].Sell);
                Assert.AreEqual(a[i].Buy, b[i].Buy);
            }
        }

        [Test]
        public void SomeRouteIsProfitable()
        {
            // across a handful of ports there is always a good worth hauling
            int best = 0;
            string[] ports = { "port:0", "station:0", "station:1", "port:1" };
            Faction[] owners = { Faction.Irmandade, Faction.Companhia, Faction.Coroa, Faction.Livre };
            foreach (var d in ItemDb.All)
            {
                if (!Market.Tradeable(d)) continue;
                for (int i = 0; i < ports.Length; i++)
                    for (int k = 0; k < ports.Length; k++)
                    {
                        if (i == k) continue;
                        int gain = Market.PriceOf("tortuga-7", ports[k], owners[k], d.Id, 2).Sell - Market.PriceOf("tortuga-7", ports[i], owners[i], d.Id, 2).Buy;
                        if (gain > best) best = gain;
                    }
            }
            Assert.Greater(best, 0);
        }
    }
}

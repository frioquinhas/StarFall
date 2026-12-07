// Port markets: every port and station buys and sells goods at its own prices, set by the universe seed, the
// faction that controls it and a daily drift. Buying where something is cheap and selling where it is dear is
// a way to make a living between jobs (hauling, Star Citizen style). Prices only; the inventory stays on the
// player's client.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Explore;
using Starfall.Gen;

namespace Starfall.Gameplay.Trade
{
    public readonly struct Price
    {
        public readonly ushort Item; public readonly int Buy, Sell;
        public Price(ushort item, int buy, int sell) { Item = item; Buy = buy; Sell = sell; }
    }

    public static class Market
    {
        public const float Spread = 0.15f;   // buy is 15% above the local value, sell 15% below

        /// <summary>Goods a market deals in: resources, valuables and consumables with a fixed value.</summary>
        public static bool Tradeable(ItemDef d) =>
            d != null && d.Value > 1 && (d.Kind == ItemKind.Recurso || d.Kind == ItemKind.Valioso || d.Kind == ItemKind.Consumivel);

        /// <summary>How much a faction's ports want a kind of good (1 = normal).</summary>
        static float FactionTaste(Faction f, ItemDef d) => f switch
        {
            Faction.Coroa => d.Kind == ItemKind.Consumivel ? 1.25f : d.Kind == ItemKind.Valioso ? 1.1f : 0.95f,          // garrisons need supplies
            Faction.Companhia => d.Kind == ItemKind.Recurso ? 1.2f : d.Kind == ItemKind.Valioso ? 0.9f : 1f,             // factories need ore
            Faction.Irmandade => d.Id == ItemDb.Rum || d.Id == ItemDb.SalNebular || d.Kind == ItemKind.Valioso ? 1.3f : 0.9f, // fences and taverns
            Faction.Livre => d.Kind == ItemKind.Consumivel || d.Id == ItemDb.Ferro || d.Id == ItemDb.FibraVela ? 1.2f : 0.95f, // colonies build and heal
            _ => 1f
        };

        /// <summary>The local value multiplier of one good at one market today.</summary>
        public static float Factor(string seed, string marketId, Faction controller, ItemDef d, int epoch)
        {
            var place = Rng.Stream(seed, $"market:{marketId}:{d.Id}");
            float local = 0.7f + place.Next() * 0.7f;                                    // 0.7 .. 1.4, fixed per port and good
            var day = Rng.Stream(seed, $"market:{marketId}:{d.Id}:{epoch}");
            float drift = 0.9f + day.Next() * 0.2f;                                       // ±10% per game day
            return local * drift * FactionTaste(controller, d);
        }

        public static Price PriceOf(string seed, string marketId, Faction controller, ushort item, int epoch)
        {
            var d = ItemDb.Get(item);
            if (!Tradeable(d)) return new Price(item, 0, 0);
            float v = d.Value * Factor(seed, marketId, controller, d, epoch);
            return new Price(item, Math.Max(1, (int)Math.Ceiling(v * (1 + Spread))), Math.Max(1, (int)Math.Floor(v * (1 - Spread))));
        }

        /// <summary>What one market lists today: up to count goods, chosen per market so each port feels different.</summary>
        public static List<Price> Listing(string seed, string marketId, Faction controller, int epoch, int count = 12)
        {
            var goods = new List<ItemDef>();
            foreach (var d in ItemDb.All) if (Tradeable(d)) goods.Add(d);
            goods.Sort((a, b) => a.Id.CompareTo(b.Id));
            var r = Rng.Stream(seed, $"market-list:{marketId}:{epoch / 3}");
            for (int i = goods.Count - 1; i > 0; i--) { int k = r.Int(0, i); (goods[i], goods[k]) = (goods[k], goods[i]); }
            var res = new List<Price>();
            for (int i = 0; i < goods.Count && res.Count < count; i++) res.Add(PriceOf(seed, marketId, controller, goods[i].Id, epoch));
            res.Sort((a, b) => a.Item.CompareTo(b.Item));
            return res;
        }
    }
}

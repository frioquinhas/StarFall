// The pirate hideout: a den the captain buys in a free or Brotherhood port and grows in three levels. Coming home
// lets the crew rest (loyalty), lets the captain lay low (wanted stars drop) and collects the tribute the den's
// smugglers earned while you were away. One hideout per captain.
using System;
using Starfall.Gen;

namespace Starfall.Gameplay.Hideouts
{
    [Serializable]
    public sealed class HideoutSheet
    {
        public string LocationId;     // null until bought
        public int Level;             // 0..3
        public int LastCollectDay = -1;
        public int LastRestDay = -1;
        public bool Owned => !string.IsNullOrEmpty(LocationId) && Level > 0;
    }

    public static class HideoutRules
    {
        public const int MaxLevel = 3;
        public const int MaxDaysOfTribute = 7;

        public static int Cost(int level) => level switch { 1 => 20000, 2 => 45000, 3 => 90000, _ => 0 };
        public static int TributePerDay(int level) => 250 * level * level;     // 250, 1000, 2250
        public static float LoyaltyOnRest(int level) => 5f * level;
        public static float StarsShed(int level) => level;                      // wanted stars dropped once a day at home

        public static string Name(int level) => level switch { 1 => "Toca", 2 => "Covil", 3 => "Fortaleza Pirata", _ => "Sem esconderijo" };

        public static bool CanBuildAt(Faction controller) => controller == Faction.Livre || controller == Faction.Irmandade;

        public enum Refusal { None, WrongPort, OtherPort, Maxed, NoMoney }

        /// <summary>Checks buying or upgrading at a port; on success applies it and returns the price.</summary>
        public static Refusal TryBuild(HideoutSheet s, string portId, Faction controller, int cash, int today, out int price)
        {
            int next = s.Owned ? s.Level + 1 : 1;
            price = Cost(next);
            if (!CanBuildAt(controller)) return Refusal.WrongPort;
            if (s.Owned && s.LocationId != portId) return Refusal.OtherPort;
            if (next > MaxLevel) return Refusal.Maxed;
            if (cash < price) return Refusal.NoMoney;
            if (!s.Owned) { s.LocationId = portId; s.LastCollectDay = today; s.LastRestDay = -1; }
            s.Level = next;
            return Refusal.None;
        }

        /// <summary>Tribute waiting since the last visit (capped), and marks it collected.</summary>
        public static int Collect(HideoutSheet s, int today)
        {
            if (!s.Owned) return 0;
            if (s.LastCollectDay < 0 || s.LastCollectDay > today) { s.LastCollectDay = today; return 0; }
            int days = Math.Min(MaxDaysOfTribute, today - s.LastCollectDay);
            s.LastCollectDay = today;
            return days * TributePerDay(s.Level);
        }

        /// <summary>True once per game day: the crew rests and the captain lays low.</summary>
        public static bool Rest(HideoutSheet s, int today)
        {
            if (!s.Owned || s.LastRestDay == today) return false;
            s.LastRestDay = today;
            return true;
        }
    }
}

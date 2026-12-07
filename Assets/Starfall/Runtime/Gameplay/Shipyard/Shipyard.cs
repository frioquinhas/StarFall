// Shipyard upgrades: five fittings a captain buys in port and carries from ship to ship (they are the crew's
// tools and the captain's own gear, so a stolen ship gets them too). Each has five levels, costs rise steeply
// and higher levels need a seasoned captain: a long-term money sink that spans the whole game.
using System;
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay.Shipyard
{
    public enum Fitting : byte { Blindagem, Canhoes, Recarga, Remendos, EscudoTermico }

    [Serializable]
    public sealed class YardSheet
    {
        public List<int> Levels = new() { 0, 0, 0, 0, 0 };
        public int Level(Fitting f) => (int)f < Levels.Count ? Levels[(int)f] : 0;
    }

    public static class YardRules
    {
        public const int MaxLevel = 5;
        public static readonly int FittingCount = Enum.GetValues(typeof(Fitting)).Length;

        static readonly int[] Base = { 3200, 3600, 3400, 2600, 2800 };

        public static string Label(Fitting f) => f switch
        {
            Fitting.Blindagem => "Blindagem do casco", Fitting.Canhoes => "Canhões de bronze-estelar", Fitting.Recarga => "Carretas de recarga",
            Fitting.Remendos => "Oficina de remendos", _ => "Escudo térmico",
        };

        public static string Describe(Fitting f, int level) => f switch
        {
            Fitting.Blindagem => $"Recebes {Pct(1 - 1 / ArmorFactor(level))} menos dano de canhão",
            Fitting.Canhoes => $"+{Pct(DamageMul(level) - 1)} de dano por bala",
            Fitting.Recarga => $"Recarregas {Pct(1 - ReloadMul(level))} mais depressa",
            Fitting.Remendos => $"Reparas {Pct(RepairMul(level) - 1)} mais depressa e começas {RepairDelay(level):0} s depois do último tiro",
            _ => $"O calor das estrelas fere {Pct(1 - HeatMul(level))} menos",
        };

        static string Pct(float x) => $"{Math.Round(x * 100)}%";

        public static float ArmorFactor(int level) => 1f + 0.12f * level;          // incoming cannon damage is divided by this
        public static float DamageMul(int level) => 1f + 0.10f * level;
        public static float ReloadMul(int level) => 1f - 0.08f * level;             // 0.60 at level 5
        public static float RepairMul(int level) => 1f + 0.35f * level;
        public static float RepairDelay(int level) => 10f - 1.2f * level;           // seconds after the last hit
        public static float HeatMul(int level) => 1f - 0.15f * level;               // 0.25 at level 5

        /// <summary>Price of buying the given level (1..5).</summary>
        public static int Cost(Fitting f, int level)
        {
            if (level < 1 || level > MaxLevel) return 0;
            double c = Base[(int)f] * Math.Pow(level, 1.8);
            return (int)(Math.Round(c / 10) * 10);
        }

        /// <summary>Captain level needed for a fitting level: 1, 9, 17, 25, 33.</summary>
        public static int CaptainLevelFor(int level) => 1 + (level - 1) * 8;

        /// <summary>Which fittings a port's shipyard sells: each faction has its trade, free ports vary.</summary>
        public static List<Fitting> Offers(string universeSeed, string portId, Faction controller)
        {
            var list = controller switch
            {
                Faction.Coroa => new List<Fitting> { Fitting.Blindagem, Fitting.Canhoes, Fitting.Recarga },
                Faction.Companhia => new List<Fitting> { Fitting.Remendos, Fitting.EscudoTermico, Fitting.Blindagem },
                Faction.Irmandade => new List<Fitting> { Fitting.Canhoes, Fitting.Recarga, Fitting.Remendos },
                _ => null,
            };
            if (list != null) return list;
            var r = Starfall.Core.Rng.Stream(universeSeed ?? "", "yard|" + portId);
            var all = new List<Fitting>();
            for (int i = 0; i < FittingCount; i++) all.Add((Fitting)i);
            for (int i = all.Count - 1; i > 0; i--) { int j = (int)(r.Next() * (i + 1)) % (i + 1); (all[i], all[j]) = (all[j], all[i]); }
            return all.GetRange(0, 3);
        }

        public enum Refusal { None, Maxed, CaptainTooGreen, NotSold, NoMoney }

        /// <summary>Checks a purchase; on success raises the level and returns the price paid.</summary>
        public static Refusal TryBuy(YardSheet s, Fitting f, int captainLevel, int cash, IList<Fitting> offered, out int price)
        {
            int next = s.Level(f) + 1;
            price = Cost(f, next);
            if (next > MaxLevel) return Refusal.Maxed;
            if (offered != null && !offered.Contains(f)) return Refusal.NotSold;
            if (captainLevel < CaptainLevelFor(next)) return Refusal.CaptainTooGreen;
            if (cash < price) return Refusal.NoMoney;
            while (s.Levels.Count < FittingCount) s.Levels.Add(0);
            s.Levels[(int)f] = next;
            return Refusal.None;
        }
    }
}

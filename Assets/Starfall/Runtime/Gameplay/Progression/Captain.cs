// Captain progression: experience from everything a pirate does, levels up to 50, and six talents bought with
// the points each level gives. Talents change what the gameplay servers do (bribes, rewards, crew, scanning,
// loot) and expose multipliers for combat, flight and health that other modules can read.
using System;
using System.Collections.Generic;

namespace Starfall.Gameplay.Progression
{
    public enum Talent : byte { Pilotagem, Pontaria, Labia, Lideranca, Faro, Resistencia }

    [Serializable]
    public sealed class CaptainSheet
    {
        public int Xp;
        public int Level = 1;
        public int Points;
        public List<int> Ranks = new() { 0, 0, 0, 0, 0, 0 };
        public List<string> Discovered = new();   // planets and places seen for the first time

        public int Rank(Talent t) => (int)t < Ranks.Count ? Ranks[(int)t] : 0;
    }

    public static class CaptainRules
    {
        public const int MaxLevel = 50;
        public const int MaxRank = 5;
        public static readonly int TalentCount = Enum.GetValues(typeof(Talent)).Length;

        /// <summary>Total experience needed to reach a level (level 1 = 0).</summary>
        public static int XpFor(int level) => level <= 1 ? 0 : (int)(120 * Math.Pow(level - 1, 1.55));

        /// <summary>Adds experience; returns how many levels were gained.</summary>
        public static int AddXp(CaptainSheet s, int amount)
        {
            if (amount <= 0 || s.Level >= MaxLevel) { if (amount > 0) s.Xp += amount; return 0; }
            s.Xp += amount;
            int gained = 0;
            while (s.Level < MaxLevel && s.Xp >= XpFor(s.Level + 1)) { s.Level++; s.Points++; gained++; }
            return gained;
        }

        public static bool Spend(CaptainSheet s, Talent t)
        {
            while (s.Ranks.Count < TalentCount) s.Ranks.Add(0);
            if (s.Points <= 0 || s.Ranks[(int)t] >= MaxRank) return false;
            s.Ranks[(int)t]++; s.Points--;
            return true;
        }

        // ---- what each rank does ----
        public static float BribeDiscount(CaptainSheet s) => 0.08f * s.Rank(Talent.Labia);          // up to -40% on bribes and purchases
        public static float RewardBonus(CaptainSheet s) => 0.04f * s.Rank(Talent.Labia);            // up to +20% coins from jobs
        public static float WageDiscount(CaptainSheet s) => 0.08f * s.Rank(Talent.Lideranca);       // up to -40% wages
        public static int ExtraCrew(CaptainSheet s) => s.Rank(Talent.Lideranca);                    // up to +5 berths
        public static float ScanSpeed(CaptainSheet s) => 1f + 0.15f * s.Rank(Talent.Faro);          // up to 1.75x faster
        public static float LootChance(CaptainSheet s) => 0.06f * s.Rank(Talent.Faro);              // extra find when opening loot
        public static float DamageMultiplier(CaptainSheet s) => 1f + 0.06f * s.Rank(Talent.Pontaria);
        public static float HealthMultiplier(CaptainSheet s) => 1f + 0.10f * s.Rank(Talent.Resistencia);
        public static float ThrustMultiplier(CaptainSheet s) => 1f + 0.05f * s.Rank(Talent.Pilotagem);

        public static string Label(Talent t) => t switch
        {
            Talent.Pilotagem => "Pilotagem", Talent.Pontaria => "Pontaria", Talent.Labia => "Lábia",
            Talent.Lideranca => "Liderança", Talent.Faro => "Faro", _ => "Resistência"
        };

        public static string Describe(Talent t) => t switch
        {
            Talent.Pilotagem => "+5% de impulso da nave por nível.",
            Talent.Pontaria => "+6% de dano com blasters por nível.",
            Talent.Labia => "Subornos 8% mais baratos e +4% de moedas nas missões por nível.",
            Talent.Lideranca => "Salários 8% mais baratos e +1 lugar na tripulação por nível.",
            Talent.Faro => "Investigas 15% mais depressa e encontras saque extra por nível.",
            _ => "+10% de vida por nível."
        };

        public static string Title(int level) => level switch
        {
            < 5 => "Grumete", < 10 => "Marujo", < 15 => "Contramestre", < 20 => "Imediato", < 28 => "Capitão",
            < 36 => "Corsário", < 44 => "Almirante Pirata", _ => "Lenda das Estrelas"
        };

        // ---- experience table ----
        public static int ForQuest(int reward, int difficulty, bool story, bool failed) =>
            failed ? 0 : (int)((40 + difficulty * 35 + reward / 25f) * (story ? 1.6f : 1f));
        public static int ForKill(bool boss, bool humanoid) => boss ? 250 : humanoid ? 30 : 15;
        public const int ForLoot = 6;
        public const int ForMining = 3;
        public const int ForDiscovery = 60;
    }
}

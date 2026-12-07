// How one faction sees one player. Two values, because one bar cannot tell "feared" from "hated":
// Esteem (-100..100) is how much they like you; Fame (0..100) is how well they know you.
using System;

namespace Starfall.Gameplay
{
    public enum StandingStatus : byte { Unknown, Friend, Hero, Neutral, Feared, Enemy, SwornEnemy }

    /// <summary>Law response a faction sends against a player, driven by the wanted level.</summary>
    public enum LawResponse : byte
    {
        None,         // 0 estrelas
        Fines,        // 1-2: multas e scans
        AttackOnSight,// 3: patrulhas atacam à vista
        Hunters,      // 4: caçadores de recompensas com nome
        Blockade      // 5: frota de interceção, portos fechados
    }

    [Serializable]
    public struct Standing
    {
        public const float MinEsteem = -100, MaxEsteem = 100, MaxFame = 100;
        public const int MaxWanted = 5;

        public float Esteem;
        public float Fame;
        /// <summary>Wanted level 0..5 as a float so it can decay smoothly; use <see cref="Stars"/> for display.</summary>
        public float Wanted;
        /// <summary>Server time (seconds) of the last crime this faction learned about.</summary>
        public double LastCrimeAt;
        /// <summary>Set by unforgivable acts (betrayal, massacre): esteem no longer drifts back to zero.</summary>
        public bool Unforgiving;

        public int Stars => (int)Math.Floor(Math.Clamp(Wanted, 0, MaxWanted));

        public StandingStatus Status
        {
            get
            {
                if (Fame < 10 && Math.Abs(Esteem) < 20) return StandingStatus.Unknown;
                if (Esteem <= -75) return StandingStatus.SwornEnemy;
                if (Esteem <= -30) return Fame >= 50 ? StandingStatus.Feared : StandingStatus.Enemy;
                if (Esteem >= 60 && Fame >= 50) return StandingStatus.Hero;
                if (Esteem >= 25) return StandingStatus.Friend;
                return StandingStatus.Neutral;
            }
        }

        public LawResponse Response => Stars switch
        {
            0 => LawResponse.None,
            1 or 2 => LawResponse.Fines,
            3 => LawResponse.AttackOnSight,
            4 => LawResponse.Hunters,
            _ => LawResponse.Blockade
        };

        /// <summary>Feared players make merchants surrender faster. 0..1.</summary>
        public float Intimidation => Math.Clamp(Fame / MaxFame * (Esteem < 0 ? 1f : 0.4f), 0, 1);

        public void Clamp()
        {
            Esteem = Math.Clamp(Esteem, MinEsteem, MaxEsteem);
            Fame = Math.Clamp(Fame, 0, MaxFame);
            Wanted = Math.Clamp(Wanted, 0, MaxWanted);
        }
    }
}

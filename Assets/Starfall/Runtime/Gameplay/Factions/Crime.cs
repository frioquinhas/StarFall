// Crimes and their weight. A crime only has consequences if someone saw it and could report it.
using System;
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay
{
    public enum CrimeKind : byte
    {
        Smuggling,          // contrabando detetado num scan
        AttackCivilian,     // disparar sobre nave civil
        StealDockedShip,    // roubar nave atracada / parada
        BoardAndLoot,       // abordar e saquear mercador
        RaidConvoy,         // assaltar comboio escoltado
        StealMilitaryShip,  // roubar nave militar ou experimental
        AttackStation,      // atacar estação / massacre
        Betrayal            // trair um juramento ou aliança
    }

    public sealed class CrimeInfo
    {
        public int Severity;        // 1..10
        public bool Unforgivable;   // esteem stops drifting back to 0
    }

    public static class CrimeTable
    {
        public static readonly IReadOnlyDictionary<CrimeKind, CrimeInfo> Info = new Dictionary<CrimeKind, CrimeInfo>
        {
            { CrimeKind.Smuggling,         new CrimeInfo { Severity = 2 } },
            { CrimeKind.AttackCivilian,    new CrimeInfo { Severity = 4 } },
            { CrimeKind.StealDockedShip,   new CrimeInfo { Severity = 5 } },
            { CrimeKind.BoardAndLoot,      new CrimeInfo { Severity = 6 } },
            { CrimeKind.RaidConvoy,        new CrimeInfo { Severity = 7 } },
            { CrimeKind.StealMilitaryShip, new CrimeInfo { Severity = 8 } },
            { CrimeKind.AttackStation,     new CrimeInfo { Severity = 10, Unforgivable = true } },
            { CrimeKind.Betrayal,          new CrimeInfo { Severity = 7,  Unforgivable = true } },
        };

        public static int Severity(CrimeKind k) => Info[k].Severity;
    }

    [Serializable]
    public struct CrimeEvent
    {
        public string Id;
        public CrimeKind Kind;
        public string PlayerId;
        public Faction Victim;
        /// <summary>Universe address of where it happened, e.g. "sys:tortuga-7".</summary>
        public string Location;
        /// <summary>Witnesses who survived and can report. 0 = nobody will ever know.</summary>
        public int Witnesses;
        public double At;
        /// <summary>Optional id of the thing involved (ship id, NPC id).</summary>
        public string Subject;
    }
}

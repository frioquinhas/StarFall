// Static rules for each faction: how it treats piracy, who it is allied or at war with,
// and how hard it hits back. Plain C#, no Unity types, so the server and tests can use it directly.
using System;
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay
{
    public enum Archetype : byte
    {
        Crown,          // governo galáctico: ordem, impostos, perdão a troco de dinheiro
        Navy,           // ordem militar: caça piratas ativamente
        Company,        // companhia mercante: lucro, contrata escoltas
        Brotherhood,    // irmandade pirata: aliada se respeitares o Código
        Smugglers,      // neutros, negociam com todos
        Mercenaries,    // trabalham para quem paga
        Independents,   // colónias livres: desconfiadas
        Remnants        // cultos e remanescentes antigos
    }

    public sealed class FactionInfo
    {
        public Faction Id;
        public Archetype Archetype;
        public string Label;
        /// <summary>True if this faction treats crimes against itself as law enforcement (wanted level, patrols).</summary>
        public bool EnforcesLaw;
        /// <summary>Multiplier for how strongly it reacts to crimes against it (1 = normal).</summary>
        public float Vengefulness;
        /// <summary>Esteem the player starts with.</summary>
        public float StartingEsteem;
        /// <summary>Whether a bribe can lower the wanted level with this faction.</summary>
        public bool AcceptsBribes;
    }

    public static class FactionRules
    {
        public static readonly IReadOnlyDictionary<Faction, FactionInfo> Info = new Dictionary<Faction, FactionInfo>
        {
            { Faction.Coroa,     new FactionInfo { Id = Faction.Coroa,     Archetype = Archetype.Crown,        Label = "Coroa",              EnforcesLaw = true,  Vengefulness = 1.2f, StartingEsteem = 0,   AcceptsBribes = true  } },
            { Faction.Companhia, new FactionInfo { Id = Faction.Companhia, Archetype = Archetype.Company,      Label = "Companhia Mercante", EnforcesLaw = true,  Vengefulness = 1.0f, StartingEsteem = 5,   AcceptsBribes = true  } },
            { Faction.Irmandade, new FactionInfo { Id = Faction.Irmandade, Archetype = Archetype.Brotherhood,  Label = "Irmandade Pirata",   EnforcesLaw = false, Vengefulness = 1.5f, StartingEsteem = 10,  AcceptsBribes = false } },
            { Faction.Livre,     new FactionInfo { Id = Faction.Livre,     Archetype = Archetype.Independents, Label = "Colónias Livres",    EnforcesLaw = false, Vengefulness = 0.8f, StartingEsteem = 0,   AcceptsBribes = true  } },
        };

        // Relations between factions, -1 (war) .. +1 (alliance). Symmetric. Missing pairs are 0.
        // [Palpite] starting values; the background simulation will move them later.
        static readonly Dictionary<(Faction, Faction), float> relations = new()
        {
            { (Faction.Coroa, Faction.Companhia), 0.7f },
            { (Faction.Coroa, Faction.Irmandade), -1f },
            { (Faction.Companhia, Faction.Irmandade), -0.8f },
            { (Faction.Coroa, Faction.Livre), -0.2f },
            { (Faction.Irmandade, Faction.Livre), 0.3f },
        };

        public static float Relation(Faction a, Faction b)
        {
            if (a == b) return 1f;
            if (relations.TryGetValue((a, b), out var r)) return r;
            if (relations.TryGetValue((b, a), out r)) return r;
            return 0f;
        }

        public static void SetRelation(Faction a, Faction b, float value)
        {
            if (a == b) return;
            relations.Remove((b, a));
            relations[(a, b)] = Math.Clamp(value, -1f, 1f);
        }

        public static IEnumerable<Faction> All => Info.Keys;
        public static FactionInfo Get(Faction f) => Info[f];
    }
}

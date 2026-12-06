// What an important NPC remembers about players: the last 20 encounters, each with an emotional weight.
// Dialogue and decisions read this; the captain you robbed can come back looking for you.
using System;
using System.Collections.Generic;

namespace Starfall.Gameplay
{
    public enum EncounterKind : byte { Met, Traded, Helped, Robbed, ShipStolen, Spared, Betrayed, Attacked }

    [Serializable]
    public struct Encounter
    {
        public string PlayerId;
        public EncounterKind Kind;
        /// <summary>-1 (hatred) .. +1 (gratitude).</summary>
        public float Weight;
        public double At;
    }

    [Serializable]
    public struct Personality
    {
        public float Courage, Greed, Loyalty, Fear; // 0..1, generated from the NPC's seed

        public static Personality FromSeed(string seed, string npcId)
        {
            var r = Core.Rng.Stream(seed, "npc-personality:" + npcId);
            return new Personality { Courage = r.Next(), Greed = r.Next(), Loyalty = r.Next(), Fear = r.Next() };
        }
    }

    public sealed class NpcMemory
    {
        public const int Capacity = 20;

        public string NpcId;
        public Personality Personality;
        public bool Alive = true;
        readonly List<Encounter> encounters = new(Capacity);

        public NpcMemory(string npcId, Personality p) { NpcId = npcId; Personality = p; }

        public IReadOnlyList<Encounter> Encounters => encounters;

        public void Remember(string playerId, EncounterKind kind, float weight, double at)
        {
            if (encounters.Count == Capacity) encounters.RemoveAt(0);
            encounters.Add(new Encounter { PlayerId = playerId, Kind = kind, Weight = Math.Clamp(weight, -1, 1), At = at });
        }

        /// <summary>Summed feeling towards a player, newer memories weigh more. -1..1.</summary>
        public float Feeling(string playerId)
        {
            float sum = 0, norm = 0;
            for (int i = 0; i < encounters.Count; i++)
            {
                var e = encounters[i];
                if (e.PlayerId != playerId) continue;
                float recency = 0.5f + 0.5f * (i + 1) / encounters.Count;
                sum += e.Weight * recency; norm += recency;
            }
            return norm == 0 ? 0 : Math.Clamp(sum / norm, -1, 1);
        }

        public bool Holds(string playerId, EncounterKind kind)
        {
            foreach (var e in encounters) if (e.PlayerId == playerId && e.Kind == kind) return true;
            return false;
        }

        public enum Reaction : byte { Fight, Flee, Surrender, TakeBribe }

        /// <summary>How this NPC reacts when a player threatens it. intimidation comes from Standing.Intimidation.</summary>
        public Reaction OnThreat(string playerId, float intimidation, bool bribeOffered)
        {
            var p = Personality;
            if (bribeOffered && p.Greed > 0.6f && p.Loyalty < 0.5f) return Reaction.TakeBribe;
            float grudge = -Math.Min(0, Feeling(playerId));
            float nerve = p.Courage + grudge * 0.5f - p.Fear * 0.5f - intimidation;
            if (nerve > 0.4f) return Reaction.Fight;
            return p.Fear > 0.6f ? Reaction.Flee : Reaction.Surrender;
        }
    }
}

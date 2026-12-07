// The world's memory. Everything that happens and matters (a captain killed, a colony freed, the ending
// the server reached) is stored as a fact. The quest generator reads facts to find new tensions, which is
// how stories chain together without being written by hand.
using System;
using System.Collections.Generic;

namespace Starfall.Gameplay.Quests
{
    [Serializable]
    public sealed class WorldFact
    {
        public string Id;
        public long Seq;             // increasing number, survives pruning
        public string Kind;          // e.g. "npc.dead", "convoy.lost", "colony.freed", "treasure.taken", "story.ending"
        public string Subject;       // what it is about (npc id, location id, faction)
        public string Data;          // optional extra
        public double At;
        public string CausedBy;      // player id, faction or "sim"
    }

    public static class FactKinds
    {
        public const string NpcDead = "npc.dead";
        public const string NpcWronged = "npc.wronged";          // a named NPC was robbed or humiliated by a player
        public const string ConvoyLost = "convoy.lost";
        public const string ShipStolen = "ship.stolen";
        public const string ColonyFreed = "colony.freed";
        public const string ColonyLost = "colony.lost";
        public const string TreasureTaken = "treasure.taken";
        public const string MonsterSlain = "monster.slain";
        public const string QuestDone = "quest.done";
        public const string StoryEnding = "story.ending";
        public const string StoryStep = "story.step";
    }

    public sealed class FactStore
    {
        readonly List<WorldFact> facts = new();
        readonly Dictionary<string, List<WorldFact>> byKind = new();
        long seq;

        public event Action<WorldFact> Added;
        public IReadOnlyList<WorldFact> All => facts;

        public WorldFact Add(string kind, string subject, double at, string causedBy = null, string data = null)
        {
            seq++;
            var f = new WorldFact { Id = "fact:" + seq, Seq = seq, Kind = kind, Subject = subject, At = at, CausedBy = causedBy, Data = data };
            facts.Add(f);
            if (!byKind.TryGetValue(kind, out var list)) byKind[kind] = list = new List<WorldFact>();
            list.Add(f);
            Added?.Invoke(f);
            return f;
        }

        public IReadOnlyList<WorldFact> OfKind(string kind) => byKind.TryGetValue(kind, out var l) ? l : (IReadOnlyList<WorldFact>)Array.Empty<WorldFact>();

        public bool Has(string kind, string subject)
        {
            foreach (var f in OfKind(kind)) if (f.Subject == subject) return true;
            return false;
        }

        public long LastSeq => seq;

        /// <summary>Drops facts that no longer matter (old simulation noise), keeping the store small on long-running servers.</summary>
        public int Prune(Predicate<WorldFact> drop)
        {
            int n = facts.RemoveAll(drop);
            if (n > 0) foreach (var l in byKind.Values) l.RemoveAll(drop);
            return n;
        }

        public void Import(IEnumerable<WorldFact> list)
        {
            foreach (var f in list)
            {
                if (f.Seq > seq) seq = f.Seq;
                facts.Add(f);
                if (!byKind.TryGetValue(f.Kind, out var l)) byKind[f.Kind] = l = new List<WorldFact>();
                l.Add(f);
            }
        }
    }
}

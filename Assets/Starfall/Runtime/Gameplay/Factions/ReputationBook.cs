// Every faction's opinion of every player, with propagation to allies and enemies and slow decay.
// Server-authoritative: only the server mutates it; clients get snapshots.
using System;
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay
{
    public sealed class ReputationBook
    {
        // [Palpite] tuning values, all in one place
        public const float AllySpill = 0.5f;          // allies of the victim share this share of the esteem change
        public const float EnemySpill = 0.3f;         // enemies of the victim gain this share (inverted)
        public const float EsteemDriftPerDay = 1f;    // esteem drifts back towards 0 per game day
        public const float WantedDecayPerHour = 0.5f; // stars lost per hour without new crimes
        public const double WantedGraceSeconds = 300; // no decay for 5 min after a crime
        public const double SecondsPerGameDay = 3600; // 1 real hour = 1 game day

        readonly Dictionary<string, Dictionary<Faction, Standing>> table = new();

        /// <summary>Raised on every change: (playerId, faction, before, after).</summary>
        public event Action<string, Faction, Standing, Standing> Changed;

        public Standing Get(string playerId, Faction f)
        {
            var row = Row(playerId);
            return row[f];
        }

        public IReadOnlyDictionary<Faction, Standing> All(string playerId) => Row(playerId);

        Dictionary<Faction, Standing> Row(string playerId)
        {
            if (table.TryGetValue(playerId, out var row)) return row;
            row = new Dictionary<Faction, Standing>();
            foreach (var f in FactionRules.All)
                row[f] = new Standing { Esteem = FactionRules.Get(f).StartingEsteem };
            table[playerId] = row;
            return row;
        }

        void Set(string playerId, Faction f, Standing s)
        {
            var row = Row(playerId);
            var before = row[f];
            s.Clamp();
            row[f] = s;
            Changed?.Invoke(playerId, f, before, s);
        }

        /// <summary>
        /// Changes esteem with one faction and spills the change to its allies and enemies.
        /// Positive = they like you more. Fame always rises by |fameGain|.
        /// </summary>
        public void Apply(string playerId, Faction target, float esteemDelta, float fameGain = 0, bool unforgivable = false)
        {
            foreach (var f in FactionRules.All)
            {
                float rel = FactionRules.Relation(target, f);
                float share = f == target ? 1f : rel > 0.25f ? AllySpill * rel : rel < -0.25f ? EnemySpill * rel : 0f;
                if (share == 0f && f != target) continue;
                var s = Get(playerId, f);
                s.Esteem += esteemDelta * share;
                s.Fame += Math.Abs(fameGain) * (f == target ? 1f : 0.5f);
                if (f == target && unforgivable) s.Unforgiving = true;
                Set(playerId, f, s);
            }
        }

        public void AddWanted(string playerId, Faction f, float stars, double now)
        {
            var s = Get(playerId, f);
            s.Wanted += stars;
            s.LastCrimeAt = now;
            Set(playerId, f, s);
        }

        /// <summary>Lowers the wanted level to at most <paramref name="stars"/> (caught by hunters, pardoned, bounty claimed).</summary>
        public void LowerWanted(string playerId, Faction f, float stars)
        {
            var s = Get(playerId, f);
            if (s.Wanted <= stars) return;
            s.Wanted = Math.Max(0, stars);
            Set(playerId, f, s);
        }

        /// <summary>Pays off the wanted level if the faction takes bribes. Returns the price charged, or -1 if refused.</summary>
        public int Bribe(string playerId, Faction f, int baseCostPerStar = 2500)
        {
            var info = FactionRules.Get(f);
            var s = Get(playerId, f);
            if (!info.AcceptsBribes || s.Stars == 0 || s.Response == LawResponse.Blockade) return -1;
            int price = (int)(baseCostPerStar * s.Wanted * s.Wanted * info.Vengefulness);
            s.Wanted = 0;
            Set(playerId, f, s);
            return price;
        }

        /// <summary>Advances time: wanted levels cool down, esteem drifts back towards zero.</summary>
        public void Tick(double now, double dtSeconds)
        {
            float days = (float)(dtSeconds / SecondsPerGameDay);
            float hours = (float)(dtSeconds / 3600.0);
            foreach (var (player, row) in table)
            {
                foreach (var f in FactionRules.All)
                {
                    var s = row[f];
                    var before = s;
                    if (s.Wanted > 0 && now - s.LastCrimeAt > WantedGraceSeconds)
                        s.Wanted = Math.Max(0, s.Wanted - WantedDecayPerHour * hours);
                    if (!s.Unforgiving && s.Esteem != 0)
                    {
                        float step = EsteemDriftPerDay * days;
                        s.Esteem = Math.Abs(s.Esteem) <= step ? 0 : s.Esteem - Math.Sign(s.Esteem) * step;
                    }
                    if (s.Stars != before.Stars || s.Status != before.Status) { row[f] = before; Set(player, f, s); }
                    else row[f] = s;
                }
            }
        }

        // ---- persistence (plain DTOs so any serializer or database can store them) ----

        [Serializable] public struct Entry { public string PlayerId; public Faction Faction; public Standing Standing; }

        public List<Entry> Export()
        {
            var list = new List<Entry>();
            foreach (var (player, row) in table)
                foreach (var (f, s) in row) list.Add(new Entry { PlayerId = player, Faction = f, Standing = s });
            return list;
        }

        public void Import(IEnumerable<Entry> entries)
        {
            foreach (var e in entries) Row(e.PlayerId)[e.Faction] = e.Standing;
        }
    }
}

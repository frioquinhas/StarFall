// Turns crimes into consequences. A witnessed crime becomes news that travels with a delay,
// which gives the pirate time to run. When the news arrives, the victim and its allies
// lower their esteem, everyone hears of your fame, and law factions raise your wanted level.
using System;
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay
{
    public sealed class CrimeSystem
    {
        // [Palpite] tuning
        public const double ReportDelaySameSystem = 60;   // seconds until the news is known locally
        public const float EsteemPerSeverity = 6f;
        public const float FamePerSeverity = 2.5f;
        public const float StarsPerSeverity = 0.45f;

        readonly ReputationBook book;
        readonly List<(double due, CrimeEvent crime)> pending = new();
        readonly List<CrimeEvent> history = new();
        int counter;

        /// <summary>Raised when a crime is reported to the victim faction (after the delay).</summary>
        public event Action<CrimeEvent> Reported;
        /// <summary>Raised immediately when a crime nobody witnessed is committed.</summary>
        public event Action<CrimeEvent> Unseen;

        public CrimeSystem(ReputationBook book) { this.book = book; }

        public IReadOnlyList<CrimeEvent> History => history;

        /// <summary>Records a crime. Returns the event; it only matters if witnesses &gt; 0.</summary>
        public CrimeEvent Commit(CrimeKind kind, string playerId, Faction victim, string location, int witnesses, double now, string subject = null)
        {
            var c = new CrimeEvent
            {
                Id = $"crime:{now:F0}:{counter++}",
                Kind = kind, PlayerId = playerId, Victim = victim, Location = location,
                Witnesses = Math.Max(0, witnesses), At = now, Subject = subject
            };
            if (c.Witnesses == 0) { Unseen?.Invoke(c); return c; }
            // more witnesses = the news spreads faster
            double delay = ReportDelaySameSystem / Math.Sqrt(c.Witnesses);
            pending.Add((now + delay, c));
            return c;
        }

        /// <summary>Kills witnesses before they report (destroying the alarm probe, jamming comms).</summary>
        public void Silence(string crimeId, int witnessesRemoved)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var (due, c) = pending[i];
                if (c.Id != crimeId) continue;
                c.Witnesses = Math.Max(0, c.Witnesses - witnessesRemoved);
                if (c.Witnesses == 0) { pending.RemoveAt(i); Unseen?.Invoke(c); }
                else pending[i] = (due, c);
            }
        }

        public int PendingFor(string playerId)
        {
            int n = 0;
            foreach (var p in pending) if (p.crime.PlayerId == playerId) n++;
            return n;
        }

        public void Tick(double now)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].due > now) continue;
                var c = pending[i].crime;
                pending.RemoveAt(i);
                Resolve(c, now);
            }
        }

        void Resolve(CrimeEvent c, double now)
        {
            var info = CrimeTable.Info[c.Kind];
            var victim = FactionRules.Get(c.Victim);
            float sev = info.Severity * victim.Vengefulness;

            book.Apply(c.PlayerId, c.Victim, -sev * EsteemPerSeverity, sev * FamePerSeverity, info.Unforgivable);

            // law factions raise wanted level for crimes against themselves and their close allies
            foreach (var f in FactionRules.All)
            {
                var fi = FactionRules.Get(f);
                if (!fi.EnforcesLaw) continue;
                float rel = FactionRules.Relation(c.Victim, f);
                if (rel < 0.5f) continue;
                book.AddWanted(c.PlayerId, f, sev * StarsPerSeverity * rel, now);
            }

            history.Add(c);
            if (history.Count > 500) history.RemoveAt(0);
            Reported?.Invoke(c);
        }
    }
}

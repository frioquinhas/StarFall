// The galaxy moves on without the player. Every simulation step, factions earn money from what they hold,
// launch convoys, rebuild fleets, skirmish over places they both want and sometimes make peace or declare war.
// Monsters attack frontier worlds. Each of these writes a world fact, so the quest generator turns the
// living galaxy into jobs, and the player's own deeds (a convoy robbed, a colony freed) feed back into it.
// Deterministic: a step's events depend only on the universe seed, the step number and the current state.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Starfall.Gen;

namespace Starfall.Gameplay.Galaxy
{
    public static class SimFacts
    {
        public const string ConvoyLaunched = "convoy.launched";   // subject = from location, data = "to|faction"
        public const string TerritoryChanged = "territory.changed"; // subject = location, data = "old>new"
        public const string Skirmish = "faction.skirmish";        // subject = location, data = "attacker>defender"
        public const string War = "faction.war";                  // subject = "a>b"
        public const string Peace = "faction.peace";              // subject = "a>b"
        public const string MonsterAttack = "monster.attack";      // subject = location
        public const string FleetBuilt = "faction.fleet";          // subject = faction
    }

    [Serializable]
    public sealed class FactionState
    {
        public Faction Id;
        public float Treasury;      // abstract money
        public float Fleet;         // abstract military strength
        public float Ambition;      // 0..1, how eager to expand (seeded)
    }

    [Serializable]
    public sealed class LocationState
    {
        public string LocationId;
        public Faction Owner;
        public float Control;       // 0..100; under 20 the place can change hands
    }

    public sealed class GalaxySim
    {
        // [Palpite] tuning
        public const double StepSeconds = ReputationBook.SecondsPerGameDay / 6;   // 10 real minutes
        public const float IncomePerLocation = 120f;
        public const float FleetCost = 400f;
        public const float ConvoyChance = 0.35f;
        public const float WarThreshold = -0.6f;     // relations below this mean open war
        public const float FlipControl = 20f;

        readonly WorldContext ctx;
        readonly FactStore facts;
        readonly Dictionary<Faction, FactionState> factions = new();
        readonly Dictionary<string, LocationState> locations = new();
        long lastSeq;
        public long Step { get; private set; }

        public event Action<WorldFact> Event;

        public GalaxySim(WorldContext ctx, FactStore facts)
        {
            this.ctx = ctx; this.facts = facts;
            var r = Rng.Stream(ctx.UniverseSeed, "galaxy-init");
            foreach (var f in FactionRules.All)
                factions[f] = new FactionState { Id = f, Treasury = r.Range(500, 2000), Fleet = r.Range(5, 15), Ambition = r.Next() };
            foreach (var l in ctx.Locations)
                locations[l.Id] = new LocationState { LocationId = l.Id, Owner = l.Controller, Control = r.Range(50, 90) };
            lastSeq = facts.LastSeq;
        }

        public FactionState GetFaction(Faction f) => factions[f];
        public LocationState GetLocation(string id) => locations.TryGetValue(id, out var l) ? l : null;
        public IEnumerable<LocationState> Locations => locations.Values;

        /// <summary>Runs every step due up to <paramref name="now"/>. Safe to call every frame.</summary>
        public void AdvanceTo(double now)
        {
            long target = (long)(now / StepSeconds);
            int guard = 0;
            while (Step < target && guard++ < 50) { Step++; RunStep(now); }
            if (Step < target) Step = target;   // after a long downtime, skip ahead instead of replaying days
        }

        void RunStep(double now)
        {
            ReadPlayerFacts();
            var r = Rng.Stream(ctx.UniverseSeed, "galaxy-step:" + Step);

            Economy();
            foreach (var f in factions.Values)
            {
                if (f.Treasury > FleetCost * 2 && r.Chance(0.3f + 0.4f * f.Ambition))
                {
                    f.Treasury -= FleetCost; f.Fleet += 3;
                    Emit(SimFacts.FleetBuilt, f.Id.ToString(), now);
                }
                if (r.Chance(ConvoyChance)) LaunchConvoy(r, f, now);
            }
            Skirmishes(r, now);
            Diplomacy(r, now);
            Monsters(r, now);
            // keep a week of simulation noise; player deeds and story facts stay forever
            if (Step % 36 == 0)
                facts.Prune(f => f.CausedBy == "sim" && now - f.At > 7 * ReputationBook.SecondsPerGameDay && f.Kind != SimFacts.TerritoryChanged);
        }

        void Economy()
        {
            foreach (var l in locations.Values)
            {
                var f = factions[l.Owner];
                f.Treasury += IncomePerLocation * (0.5f + l.Control / 200f);
                l.Control = Math.Min(100, l.Control + 1.5f);   // quiet places consolidate
            }
            foreach (var f in factions.Values) f.Treasury -= f.Fleet * 5;   // upkeep
        }

        void LaunchConvoy(Rng r, FactionState f, double now)
        {
            var own = new List<LocationState>();
            foreach (var l in locations.Values) if (l.Owner == f.Id) own.Add(l);
            if (own.Count < 2 || f.Id == Gen.Faction.Irmandade) return;   // pirates raid, they do not run convoys
            var from = r.Pick(own); var to = r.Pick(own);
            if (from == to) return;
            Emit(SimFacts.ConvoyLaunched, from.LocationId, now, $"{to.LocationId}|{f.Id}");
        }

        void Skirmishes(Rng r, double now)
        {
            foreach (var l in locations.Values)
            {
                // the strongest enemy of the owner may attack it
                FactionState attacker = null; float best = 0;
                foreach (var f in factions.Values)
                {
                    if (f.Id == l.Owner || FactionRules.Relation(f.Id, l.Owner) > WarThreshold + 0.3f) continue;
                    float drive = f.Fleet * (0.5f + f.Ambition) * (1.2f - FactionRules.Relation(f.Id, l.Owner));
                    if (drive > best) { best = drive; attacker = f; }
                }
                if (attacker == null || !r.Chance(0.12f)) continue;
                var defender = factions[l.Owner];
                float odds = attacker.Fleet / Math.Max(1f, attacker.Fleet + defender.Fleet);
                bool win = r.Next() < odds;
                float loss = r.Range(5, 15);
                if (win) { l.Control -= r.Range(15, 35); defender.Fleet = Math.Max(0, defender.Fleet - loss / 5); }
                else { attacker.Fleet = Math.Max(0, attacker.Fleet - loss / 5); }
                Emit(SimFacts.Skirmish, l.LocationId, now, $"{attacker.Id}>{defender.Id}");
                if (l.Control < FlipControl) Flip(l, attacker.Id, now);
            }
        }

        void Flip(LocationState l, Faction to, double now)
        {
            var old = l.Owner;
            l.Owner = to; l.Control = 40;
            var loc = ctx.Find(l.LocationId);
            if (loc != null) loc.Controller = to;
            Emit(SimFacts.TerritoryChanged, l.LocationId, now, $"{old}>{to}");
        }

        void Diplomacy(Rng r, double now)
        {
            var list = new List<Faction>(FactionRules.All);
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    if (!r.Chance(0.05f)) continue;
                    var a = list[i]; var b = list[j];
                    float rel = FactionRules.Relation(a, b);
                    // exhaustion pushes towards peace, ambition towards war
                    float push = (factions[a].Ambition + factions[b].Ambition - 1f) * 0.3f;
                    if (factions[a].Fleet < 4 || factions[b].Fleet < 4) push -= 0.3f;
                    float next = Math.Clamp(rel - push + r.Range(-0.1f, 0.1f), -1, 1);
                    // pirates and the Crown never truly make peace
                    if ((a == Gen.Faction.Coroa && b == Gen.Faction.Irmandade) || (b == Gen.Faction.Coroa && a == Gen.Faction.Irmandade)) next = Math.Min(next, -0.7f);
                    FactionRules.SetRelation(a, b, next);
                    if (rel > WarThreshold && next <= WarThreshold) Emit(SimFacts.War, $"{a}>{b}", now);
                    else if (rel <= WarThreshold && next > WarThreshold) Emit(SimFacts.Peace, $"{a}>{b}", now);
                }
        }

        void Monsters(Rng r, double now)
        {
            foreach (var loc in ctx.Locations)
                if (loc.Danger >= 2 && (loc.Kind == LocationKind.Planet || loc.Kind == LocationKind.Moon) && r.Chance(0.06f * loc.Danger))
                    Emit(SimFacts.MonsterAttack, loc.Id, now);
        }

        /// <summary>Reacts to what players did since the last step.</summary>
        void ReadPlayerFacts()
        {
            var all = facts.All;
            int start = all.Count;
            while (start > 0 && all[start - 1].Seq > lastSeq) start--;
            long upTo = facts.LastSeq;
            for (int i = start; i < all.Count; i++)
            {
                var f = all[i];
                if (f.Seq > upTo) break;            // facts emitted while reacting are handled next step
                if (f.CausedBy == "sim") continue;
                switch (f.Kind)
                {
                    case FactKinds.ConvoyLost:
                        if (Enum.TryParse(f.Data, out Faction victim)) { factions[victim].Treasury -= 600; factions[victim].Fleet = Math.Max(0, factions[victim].Fleet - 1); }
                        break;
                    case FactKinds.ColonyFreed:
                        if (locations.TryGetValue(f.Subject, out var freed) && freed.Owner != Gen.Faction.Livre) Flip(freed, Gen.Faction.Livre, f.At);
                        break;
                    case FactKinds.ShipStolen:
                        if (Enum.TryParse(f.Data, out Faction owner)) factions[owner].Fleet = Math.Max(0, factions[owner].Fleet - 0.5f);
                        break;
                    case FactKinds.StoryEnding:
                        if (f.Subject == StoryIds.EndOpenSky) factions[Gen.Faction.Coroa].Fleet *= 0.5f;
                        if (f.Subject == StoryIds.EndPirateRepublic) factions[Gen.Faction.Irmandade].Fleet += 10;
                        if (f.Subject == StoryIds.EndIronCrown) factions[Gen.Faction.Coroa].Fleet += 10;
                        break;
                }
            }
            lastSeq = upTo;
        }

        void Emit(string kind, string subject, double now, string data = null)
        {
            var f = facts.Add(kind, subject, now, "sim", data);
            Event?.Invoke(f);
        }

        // ---- persistence ----
        [Serializable] public struct Snapshot { public long Step; public List<FactionState> Factions; public List<LocationState> Locations; }

        public Snapshot Export() => new Snapshot { Step = Step, Factions = new List<FactionState>(factions.Values), Locations = new List<LocationState>(locations.Values) };

        public void Import(Snapshot s)
        {
            Step = s.Step;
            foreach (var f in s.Factions) factions[f.Id] = f;
            foreach (var l in s.Locations) { locations[l.LocationId] = l; var loc = ctx.Find(l.LocationId); if (loc != null) loc.Controller = l.Owner; }
        }
    }
}

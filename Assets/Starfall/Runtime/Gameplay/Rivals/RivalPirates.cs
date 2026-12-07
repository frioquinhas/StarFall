// Rival pirate captains: named, persistent NPCs who prey on players. They pick targets by what a player is
// worth (money, fame, a ship left unguarded), by how lawless the place is, and by grudges they hold. They can
// ambush, demand tribute, or steal a ship the player walked away from. When they win, they become the target
// of revenge quests; when they lose, they remember it.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Starfall.Gen;

namespace Starfall.Gameplay.Rivals
{
    public enum RaidKind : byte { Ambush, Tribute, StealUnguardedShip }

    [Serializable]
    public sealed class RivalCaptain
    {
        public string Id;
        public string Name;
        public string Title;
        public ShipClass Ship;
        public string ShipName;
        public float Strength;        // 1..10
        public float Greed, Courage;  // 0..1
        public string HideoutId;
        public bool Alive = true;
        public int Wins, Losses;
        public NpcMemory Memory;
        public double BusyUntil;
        public string Display => Title + " " + Name;
    }

    /// <summary>What the game knows about a player when a raid is considered.</summary>
    public struct PlayerExposure
    {
        public string PlayerId;
        public string LocationId;      // where the player is (null in deep space)
        public int Money;
        public float Fame;
        public bool InSafeHarbour;     // docked at a law station or Brotherhood port: no raids
        /// <summary>A ship the player owns, unpiloted, with the player far away. Null when none.</summary>
        public string UnguardedShipId;
        public string UnguardedShipLocationId;
    }

    public sealed class RaidPlan
    {
        public RaidKind Kind;
        public RivalCaptain Captain;
        public string PlayerId;
        public string LocationId;
        public string ShipId;          // for StealUnguardedShip
        public int Demand;             // for Tribute
        public double StrikeAt;        // warning comes first; strike happens at this time unless the player reacts
    }

    public sealed class RivalPirates
    {
        // [Palpite] tuning
        public const int RosterSize = 6;
        public const double WarningSeconds = 60;
        public const double CooldownSeconds = 20 * 60;   // a captain rests after a raid
        public const float BaseRaidChance = 0.08f;       // per player per check

        readonly WorldContext ctx;
        readonly FactStore facts;
        readonly List<RivalCaptain> roster = new();
        readonly Dictionary<string, double> playerCooldown = new();
        readonly List<RaidPlan> pending = new();
        int checks;

        public event Action<RaidPlan> Warned;
        public event Action<RaidPlan> Struck;
        public event Action<RaidPlan> Foiled;

        public IReadOnlyList<RivalCaptain> Roster => roster;
        public IReadOnlyList<RaidPlan> Pending => pending;

        public RivalPirates(WorldContext ctx, FactStore facts)
        {
            this.ctx = ctx; this.facts = facts;
            var r = Rng.Stream(ctx.UniverseSeed, "rivals");
            var hideouts = ctx.OfKind(LocationKind.Nebula, LocationKind.AsteroidBelt, LocationKind.FloatingPort, LocationKind.Wreck);
            if (hideouts.Count == 0) hideouts = ctx.Locations;
            for (int i = 0; i < RosterSize; i++) roster.Add(NewCaptain(r, i, hideouts));
        }

        RivalCaptain NewCaptain(Rng r, int i, List<Location> hideouts)
        {
            var p = TextForge.Person(r, Faction.Irmandade, "npc:rival:" + i);
            var c = new RivalCaptain
            {
                Id = p.Id, Name = p.Name, Title = r.Pick(new[] { "Capitão", "Capitã", "Corsário", "Lobo-do-vácuo" }),
                Ship = r.Pick(new[] { ShipClass.Chalupa, ShipClass.Corveta, ShipClass.Corveta, ShipClass.Fragata }),
                ShipName = TextForge.ShipName(r), Strength = r.Range(2, 8), Greed = r.Next(), Courage = r.Next(),
                HideoutId = hideouts.Count > 0 ? r.Pick(hideouts).Id : null
            };
            c.Memory = new NpcMemory(c.Id, Personality.FromSeed(ctx.UniverseSeed, c.Id));
            ctx.People[c.Id] = new CastMember { Id = c.Id, Name = c.Name, Title = c.Title, Faction = Faction.Irmandade };
            return c;
        }

        public RivalCaptain Find(string id) => roster.Find(c => c.Id == id);

        /// <summary>Considers raids against the given players. Call every few seconds on the server.</summary>
        public void Consider(IEnumerable<PlayerExposure> players, double now)
        {
            checks++;
            foreach (var pl in players)
            {
                if (pl.InSafeHarbour) continue;
                if (playerCooldown.TryGetValue(pl.PlayerId, out var until) && now < until) continue;
                if (pending.Exists(p => p.PlayerId == pl.PlayerId)) continue;

                var r = Rng.Stream(ctx.UniverseSeed, $"raid:{pl.PlayerId}:{checks}");
                var loc = pl.LocationId != null ? ctx.Find(pl.LocationId) : null;
                float lawless = loc == null ? 1f : loc.Controller == Faction.Coroa ? 0.3f : loc.Controller == Faction.Companhia ? 0.5f : 1f;
                float worth = Math.Min(1f, pl.Money / 50000f) * 0.6f + Math.Min(1f, pl.Fame / 100f) * 0.4f;
                float chance = BaseRaidChance * lawless * (0.4f + worth) * (pl.UnguardedShipId != null ? 3f : 1f);

                var captain = PickCaptain(r, pl, now);
                if (captain == null) continue;
                if (captain.Memory.Feeling(pl.PlayerId) < -0.3f) chance *= 2f;   // grudges
                if (!r.Chance(chance)) continue;

                var plan = new RaidPlan { Captain = captain, PlayerId = pl.PlayerId, LocationId = pl.LocationId, StrikeAt = now + WarningSeconds };
                if (pl.UnguardedShipId != null && r.Chance(0.6f)) { plan.Kind = RaidKind.StealUnguardedShip; plan.ShipId = pl.UnguardedShipId; plan.LocationId = pl.UnguardedShipLocationId; }
                else if (pl.Money > 2000 && captain.Greed > 0.5f && r.Chance(0.5f)) { plan.Kind = RaidKind.Tribute; plan.Demand = (int)(pl.Money * r.Range(0.1f, 0.25f)); }
                else plan.Kind = RaidKind.Ambush;

                captain.BusyUntil = now + CooldownSeconds;
                playerCooldown[pl.PlayerId] = now + CooldownSeconds;
                pending.Add(plan);
                Warned?.Invoke(plan);
            }
        }

        RivalCaptain PickCaptain(Rng r, PlayerExposure pl, double now)
        {
            RivalCaptain best = null; float bestScore = 0;
            foreach (var c in roster)
            {
                if (!c.Alive || now < c.BusyUntil) continue;
                float grudge = -Math.Min(0, c.Memory.Feeling(pl.PlayerId));
                float score = c.Strength * 0.1f + c.Greed * 0.5f + grudge + r.Next() * 0.3f;
                // weak captains avoid famous players unless they hate them
                if (pl.Fame > 60 && c.Strength < 4 && grudge < 0.3f) score *= 0.3f;
                if (score > bestScore) { bestScore = score; best = c; }
            }
            return best;
        }

        /// <summary>The player reacted in time (came back to the ship, paid, or won the fight).</summary>
        public void Foil(string playerId, bool playerWonFight, double now)
        {
            var plan = pending.Find(p => p.PlayerId == playerId);
            if (plan == null) return;
            pending.Remove(plan);
            var c = plan.Captain;
            if (playerWonFight)
            {
                c.Losses++;
                c.Memory.Remember(playerId, EncounterKind.Attacked, -0.6f, now);
                c.Strength = Math.Max(1, c.Strength - 0.5f);
            }
            Foiled?.Invoke(plan);
        }

        /// <summary>Pays the tribute. Returns the amount the game must take from the player.</summary>
        public int PayTribute(string playerId, double now)
        {
            var plan = pending.Find(p => p.PlayerId == playerId && p.Kind == RaidKind.Tribute);
            if (plan == null) return 0;
            pending.Remove(plan);
            plan.Captain.Memory.Remember(playerId, EncounterKind.Traded, 0.3f, now);
            Foiled?.Invoke(plan);
            return plan.Demand;
        }

        /// <summary>Resolves raids whose warning ran out.</summary>
        public void Tick(double now)
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var plan = pending[i];
                if (now < plan.StrikeAt) continue;
                pending.RemoveAt(i);
                var c = plan.Captain;
                c.Wins++;
                c.Strength = Math.Min(10, c.Strength + 0.3f);
                c.Memory.Remember(plan.PlayerId, EncounterKind.Robbed, 0.2f, now);   // they enjoyed it
                if (plan.Kind == RaidKind.StealUnguardedShip)
                    facts.Add(FactKinds.ShipStolen, plan.LocationId ?? "space", now, c.Id, "Irmandade");
                // the player now has a score to settle: the generator offers a duel with this captain
                facts.Add(RivalFacts.RaidedPlayer, plan.PlayerId, now, c.Id, c.Id + "|" + c.HideoutId);
                Struck?.Invoke(plan);
            }
        }

        public void Killed(string captainId, string byPlayer, double now)
        {
            var c = Find(captainId);
            if (c == null || !c.Alive) return;
            c.Alive = false;
            if (!facts.Has(FactKinds.NpcDead, c.Id)) facts.Add(FactKinds.NpcDead, c.Id, now, byPlayer);
            // a new captain rises to fill the gap, so the roster never runs dry
            var r = Rng.Stream(ctx.UniverseSeed, "rival-successor:" + c.Id);
            var hideouts = ctx.OfKind(LocationKind.Nebula, LocationKind.AsteroidBelt, LocationKind.FloatingPort);
            if (hideouts.Count == 0) hideouts = ctx.Locations;
            roster.Add(NewCaptain(r, roster.Count, hideouts));
        }
    }

    public static class RivalFacts
    {
        public const string RaidedPlayer = "rival.raided";   // subject = player id, data = "captainId|hideoutId"
    }
}

// Prices on heads, and the hunters who collect them. Law factions post bounties on players with three or more
// stars and on rival captains; every bounty becomes a job on other players' boards (player-versus-player
// bounty hunting) and, from four stars, the faction also sends a named NPC hunter after the target.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Starfall.Gen;

namespace Starfall.Gameplay.Law
{
    public static class LawFacts
    {
        public const string BountyPosted = "bounty.posted";    // subject = target id, data = "faction|amount|locationId"
        public const string BountyClaimed = "bounty.claimed";  // subject = target id
        public const string HunterSent = "hunter.sent";        // subject = target id, data = hunter id
    }

    [Serializable]
    public sealed class Bounty
    {
        public string TargetId;       // player id ("client:3") or NPC id
        public Faction PostedBy;
        public int Amount;
        public string LastSeenAt;
        public double PostedAt;
    }

    [Serializable]
    public sealed class Hunter
    {
        public string Id, Name, Title, ShipName;
        public ShipClass Ship;
        public float Skill;           // 1..10
        public string TargetId;
        public Faction Employer;
        public double ArrivesAt;
        public bool Active;
    }

    public sealed class BountyBoard
    {
        // [Palpite] tuning
        public const int PerStar = 3000;
        public const double HunterTravelSeconds = 120;
        public const double HunterCooldown = 15 * 60;

        readonly WorldContext ctx;
        readonly FactStore facts;
        readonly Dictionary<string, Bounty> bounties = new();
        readonly List<Hunter> hunters = new();
        readonly Dictionary<string, double> nextHunter = new();
        int hunterCount;

        public event Action<Bounty> Posted;
        public event Action<Bounty> Cleared;
        public event Action<Hunter> HunterDispatched;
        public event Action<Hunter> HunterArrived;

        public BountyBoard(WorldContext ctx, FactStore facts) { this.ctx = ctx; this.facts = facts; }

        public IEnumerable<Bounty> All => bounties.Values;
        public IReadOnlyList<Hunter> Hunters => hunters;
        public Bounty For(string id) => bounties.TryGetValue(id, out var b) ? b : null;

        /// <summary>Re-evaluates a player's bounties from their standing. Call when standing changes or periodically.</summary>
        public void UpdatePlayer(string playerId, IReadOnlyDictionary<Faction, Standing> standing, string lastSeenAt, double now)
        {
            Faction worst = Faction.Livre; int stars = 0; float fame = 0;
            foreach (var kv in standing)
            {
                fame = Math.Max(fame, kv.Value.Fame);
                if (!FactionRules.Get(kv.Key).EnforcesLaw) continue;
                if (kv.Value.Stars > stars) { stars = kv.Value.Stars; worst = kv.Key; }
            }

            if (stars < 3)
            {
                if (bounties.Remove(playerId, out var gone)) Cleared?.Invoke(gone);
                return;
            }
            int amount = (int)(PerStar * stars * stars * (1 + fame / 100f));
            if (!bounties.TryGetValue(playerId, out var b))
            {
                b = new Bounty { TargetId = playerId, PostedBy = worst, Amount = amount, LastSeenAt = lastSeenAt, PostedAt = now };
                bounties[playerId] = b;
                facts.Add(LawFacts.BountyPosted, playerId, now, worst.ToString(), $"{worst}|{amount}|{lastSeenAt}");
                Posted?.Invoke(b);
            }
            else { b.Amount = Math.Max(b.Amount, amount); if (lastSeenAt != null) b.LastSeenAt = lastSeenAt; }

            if (stars >= 4) MaybeSendHunter(playerId, worst, stars, now);
        }

        /// <summary>Posts a bounty on an NPC (a rival captain who has been raiding).</summary>
        public void PostOnNpc(string npcId, Faction by, int amount, string lastSeenAt, double now)
        {
            if (bounties.ContainsKey(npcId)) return;
            var b = new Bounty { TargetId = npcId, PostedBy = by, Amount = amount, LastSeenAt = lastSeenAt, PostedAt = now };
            bounties[npcId] = b;
            facts.Add(LawFacts.BountyPosted, npcId, now, by.ToString(), $"{by}|{amount}|{lastSeenAt}");
            Posted?.Invoke(b);
        }

        /// <summary>The target was caught or killed. Returns the reward, which the game pays to the hunter.</summary>
        public int Claim(string targetId, string byPlayer, double now)
        {
            if (!bounties.Remove(targetId, out var b)) return 0;
            if (!facts.Has(LawFacts.BountyClaimed, targetId)) facts.Add(LawFacts.BountyClaimed, targetId, now, byPlayer);
            foreach (var h in hunters) if (h.TargetId == targetId) h.Active = false;
            Cleared?.Invoke(b);
            return b.Amount;
        }

        void MaybeSendHunter(string playerId, Faction employer, int stars, double now)
        {
            if (nextHunter.TryGetValue(playerId, out var t) && now < t) return;
            if (hunters.Exists(h => h.Active && h.TargetId == playerId)) return;
            var r = Rng.Stream(ctx.UniverseSeed, $"hunter:{playerId}:{hunterCount}");
            var p = TextForge.Person(r, Faction.Livre, "npc:hunter:" + hunterCount);
            var h = new Hunter
            {
                Id = p.Id, Name = p.Name, Title = r.Pick(new[] { "Caçador", "Caçadora", "Mercenário", "Rastreador" }),
                ShipName = TextForge.ShipName(r), Ship = stars >= 5 ? ShipClass.Fragata : r.Pick(new[] { ShipClass.Chalupa, ShipClass.Corveta }),
                Skill = Math.Min(10, r.Range(2, 5) + stars), TargetId = playerId, Employer = employer,
                ArrivesAt = now + HunterTravelSeconds, Active = true
            };
            hunterCount++;
            hunters.Add(h);
            ctx.People[h.Id] = new CastMember { Id = h.Id, Name = h.Name, Title = h.Title, Faction = Faction.Livre };
            nextHunter[playerId] = now + HunterCooldown;
            facts.Add(LawFacts.HunterSent, playerId, now, employer.ToString(), h.Id);
            HunterDispatched?.Invoke(h);
        }

        public void Tick(double now)
        {
            foreach (var h in hunters)
                if (h.Active && now >= h.ArrivesAt) { h.Active = false; HunterArrived?.Invoke(h); }
            hunters.RemoveAll(h => !h.Active && now - h.ArrivesAt > 3600);
        }

        /// <summary>The hunter lost the trail (target hid in a nebula, outran them, or reached a pirate port).</summary>
        public void Evade(string playerId)
        {
            foreach (var h in hunters) if (h.Active && h.TargetId == playerId) h.Active = false;
        }
    }
}

// Turns tensions into missions. Pipeline: tension -> pattern -> cast -> steps (with alternative approaches)
// -> complication -> outcomes. Each quest draws from its own random stream keyed by place and epoch, so
// everyone at the same port on the same game day is offered the same jobs, and a revisited port is consistent.
using System;
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;

namespace Starfall.Gameplay.Quests
{
    /// <summary>What a player did recently, used to avoid repetitive offers.</summary>
    public sealed class RecentHistory
    {
        public const int Size = 12;
        readonly List<(Pattern pattern, string location)> items = new();
        public void Push(Pattern p, string loc) { items.Add((p, loc)); if (items.Count > Size) items.RemoveAt(0); }
        public int CountPattern(Pattern p) { int n = 0; foreach (var i in items) if (i.pattern == p) n++; return n; }
        public int CountLocation(string l) { int n = 0; foreach (var i in items) if (i.location == l) n++; return n; }
    }

    public sealed class QuestGenerator
    {
        public const int MaxDepth = 2;          // main quest + up to 2 levels of sub-quests
        public const double OfferLifetime = ReputationBook.SecondsPerGameDay;

        readonly WorldContext ctx;
        readonly FactStore facts;

        public QuestGenerator(WorldContext ctx, FactStore facts) { this.ctx = ctx; this.facts = facts; }

        static readonly Dictionary<TensionKind, Pattern[]> PatternsFor = new()
        {
            { TensionKind.RichRoute,     new[] { Pattern.ConvoyRaid, Pattern.Smuggling, Pattern.Escort, Pattern.Heist } },
            { TensionKind.ShipWanted,    new[] { Pattern.ShipTheftContract } },
            { TensionKind.Prisoner,      new[] { Pattern.Rescue } },
            { TensionKind.MonsterThreat, new[] { Pattern.MonsterHunt } },
            { TensionKind.LostTreasure,  new[] { Pattern.LostTreasure, Pattern.Salvage } },
            { TensionKind.Shortage,      new[] { Pattern.Smuggling, Pattern.Escort } },
            { TensionKind.Mystery,       new[] { Pattern.Investigation, Pattern.Salvage } },
            { TensionKind.Oppression,    new[] { Pattern.Rebellion, Pattern.Rescue, Pattern.Sabotage } },
            { TensionKind.Rivalry,       new[] { Pattern.CaptainDuel, Pattern.ShipTheftContract, Pattern.Sabotage } },
            { TensionKind.Revenge,       new[] { Pattern.ConvoyRaid, Pattern.CaptainDuel, Pattern.ShipTheftContract, Pattern.Heist, Pattern.Sabotage } },
            { TensionKind.Bounty,        new[] { Pattern.BountyHunt } },
        };

        /// <summary>
        /// Builds the job board for one player: the most pressing tensions, minus what they did recently.
        /// Returned list holds main quests followed by their sub-quests.
        /// </summary>
        public List<Quest> Offer(string playerId, RecentHistory recent, double now, int epoch, int count = 4)
        {
            var tensions = TensionFinder.Find(ctx, facts, now, epoch);
            var scored = new List<(float score, int index, Tension t)>();
            for (int i = 0; i < tensions.Count; i++)
            {
                var t = tensions[i];
                if (t.Subject == playerId && t.Kind != TensionKind.Rivalry) continue; // nobody hires you against yourself
                if (t.ForPlayer != null && t.ForPlayer != playerId) continue;     // someone else's grudge
                if (ctx.Find(t.LocationId) == null) continue;
                var pat = ChoosePattern(t, epoch, i);
                if (IsLegendaryDone(t, pat)) continue;
                float score = t.Weight;
                if (recent != null) score *= 1f / (1 + 0.8f * recent.CountPattern(pat)) / (1 + 0.5f * recent.CountLocation(t.LocationId));
                var tie = Rng.Stream(ctx.UniverseSeed, $"tie:{playerId}:{epoch}:{i}").Next() * 0.05f;
                scored.Add((score + tie, i, t));
            }
            scored.Sort((a, b) => b.score.CompareTo(a.score));

            var result = new List<Quest>();
            var usedPatterns = new HashSet<Pattern>();
            foreach (var (_, index, t) in scored)
            {
                if (result.Count >= count * 3) break;
                var pat = ChoosePattern(t, epoch, index);
                if (!usedPatterns.Add(pat) && usedPatterns.Count < 9) continue;   // variety on one board
                result.AddRange(Build(t, pat, epoch, index, now, 0, null));
                int mains = 0; foreach (var q in result) if (q.ParentId == null) mains++;
                if (mains >= count) break;
            }
            return result;
        }

        Pattern ChoosePattern(Tension t, int epoch, int index)
        {
            var options = PatternsFor[t.Kind];
            return Rng.Stream(ctx.UniverseSeed, $"pattern:{t.LocationId}:{epoch}:{index}").Pick(options);
        }

        bool IsLegendary(Tension t, Pattern p)
        {
            var loc = ctx.Find(t.LocationId);
            return p == Pattern.LostTreasure && loc != null && loc.Danger >= 2 && (loc.Kind == LocationKind.Ruin || loc.Kind == LocationKind.Nebula || loc.Kind == LocationKind.Wreck);
        }

        bool IsLegendaryDone(Tension t, Pattern p) => IsLegendary(t, p) && facts.Has(FactKinds.TreasureTaken, t.LocationId);

        /// <summary>Builds one quest (and its sub-quests). Public so the story and tests can build specific quests.</summary>
        public List<Quest> Build(Tension t, Pattern pattern, int epoch, int index, double now, int depth, string parentId)
        {
            bool legendary = IsLegendary(t, pattern);
            string id = legendary ? $"quest:legend:{t.LocationId}" : $"quest:{t.LocationId}:{epoch}:{index}:{depth}";
            if (parentId != null) id = parentId + "/sub" + index;
            uint seed = Rng.Hash(ctx.UniverseSeed + "|" + id);
            var r = new Rng(seed);
            var loc = ctx.Find(t.LocationId);

            var q = new Quest
            {
                Id = id, Seed = seed, Pattern = pattern, Tension = t, LocationId = t.LocationId,
                Legendary = legendary, ParentId = parentId, Depth = depth, ExpiresAt = legendary ? double.MaxValue : now + OfferLifetime,
                Difficulty = Math.Clamp(1 + loc.Danger + r.Int(0, 2), 1, 5)
            };

            Cast(q, r);
            var vars = Vars(q, r, loc);
            var b = new StepBuilder(q, r, vars);
            PatternLibrary.Build(pattern, b, ctx, loc);
            PatternLibrary.Complicate(pattern, b, ctx, loc);
            PatternLibrary.Outcomes(pattern, b, t, loc);

            q.Title = TextForge.Fill(r, PatternLibrary.Title(pattern), vars);
            q.Briefing = TextForge.Fill(r, PatternLibrary.Briefing(pattern), vars);
            q.Reward = (int)(PatternLibrary.BaseReward(pattern) * (0.6f + 0.4f * q.Difficulty) * r.Range(0.85f, 1.15f) * (legendary ? 4 : 1));
            if (t.Value > 0) q.Reward = t.Value;   // a posted bounty pays exactly its price
            foreach (var o in q.Outcomes)
                for (int i = 0; i < o.Effects.Count; i++)
                    if (o.Effects[i].Kind == EffectKind.Money && o.Effects[i].Amount < 0) o.Effects[i] = Effect.Money((int)(-o.Effects[i].Amount * q.Reward));

            var list = new List<Quest> { q };

            // a step can be locked behind a smaller job somewhere else (codes, a contact, a map)
            if (depth < MaxDepth && r.Chance(depth == 0 ? 0.3f : 0.15f) && q.Steps.Count > 1)
            {
                var others = ctx.Locations.FindAll(l => l.Id != t.LocationId);
                if (others.Count > 0)
                {
                    var subLoc = r.Pick(others);
                    var subT = new Tension { Kind = r.Chance(.5f) ? TensionKind.Shortage : TensionKind.Prisoner, Party = t.Party, Opponent = t.Opponent, LocationId = subLoc.Id, Weight = 1 };
                    var subPat = PatternsFor[subT.Kind][0];
                    var subs = Build(subT, subPat, epoch, list.Count, now, depth + 1, q.Id);
                    var gate = q.Steps[1];
                    gate.SubQuestId = subs[0].Id;
                    subs[0].Briefing = TextForge.Fill(r, "Para {goal}, precisas primeiro de ajuda em {subloc}. ", new Dictionary<string, string> { { "goal", q.Title.ToLowerInvariant() }, { "subloc", subLoc.Name } }) + subs[0].Briefing;
                    list.AddRange(subs);
                }
            }
            return list;
        }

        void Cast(Quest q, Rng r)
        {
            var t = q.Tension;
            q.Cast[Role.Giver] = PersonFor(r, t.Party, q.Id, "giver");
            q.Cast[Role.Target] = PersonFor(r, t.Opponent, q.Id, "target");
            if (r.Chance(0.5f)) q.Cast[Role.Contact] = PersonFor(r, r.Chance(.5f) ? Faction.Irmandade : Faction.Livre, q.Id, "contact");
            if (q.Pattern == Pattern.CaptainDuel || r.Chance(0.25f)) q.Cast[Role.Rival] = PersonFor(r, Faction.Irmandade, q.Id, "rival");
            if (q.Pattern == Pattern.Rescue) q.Cast[Role.Victim] = PersonFor(r, t.Party, q.Id, "victim");
            if (q.Pattern == Pattern.Investigation) q.Cast[Role.Culprit] = PersonFor(r, t.Opponent, q.Id, "culprit");
            // the bounty's target is a real captain or player, not an invented one
            if (t.Kind == TensionKind.Bounty && t.Subject != null)
                q.Cast[Role.Target] = ctx.People.TryGetValue(t.Subject, out var wanted) ? wanted
                    : new CastMember { Id = t.Subject, Name = t.Subject.StartsWith("client:") ? "um pirata procurado" : t.Subject, Title = "", Faction = Faction.Irmandade };
            // a wronged NPC from the world's memory takes the rival role in revenge stories
            if (t.Kind == TensionKind.Rivalry && t.Subject != null && ctx.People.TryGetValue(t.Subject, out var wronged))
                q.Cast[Role.Rival] = wronged;
        }

        CastMember PersonFor(Rng r, Faction f, string questId, string role)
        {
            // reuse an existing person of that faction sometimes, so familiar faces return
            if (r.Chance(0.35f))
            {
                var pool = new List<CastMember>();
                foreach (var p in ctx.People.Values) if (p.Faction == f) pool.Add(p);
                if (pool.Count > 0) return r.Pick(pool);
            }
            var person = TextForge.Person(r, f, $"npc:{questId}:{role}");
            ctx.People[person.Id] = person;   // the invented person now exists permanently
            return person;
        }

        Dictionary<string, string> Vars(Quest q, Rng r, Location loc)
        {
            var v = new Dictionary<string, string>
            {
                { "loc", loc.Name },
                { "system", ctx.SystemName },
                { "party", TextForge.FactionName(q.Tension.Party) },
                { "opp", TextForge.FactionName(q.Tension.Opponent) },
                { "ship", TextForge.ShipName(r) },
                { "treasure", TextForge.Treasure(r) },
                { "good", TextForge.Good(r) },
                { "monster", TextForge.Monster(r, loc.Name) },
            };
            foreach (var (role, p) in q.Cast)
            {
                string key = role.ToString().ToLowerInvariant();
                v[key] = p.Title + " " + p.Name;
                v[key + "_name"] = p.Name;
            }
            // texts may name a contact even when the job has none: the giver is their own contact then
            if (!v.ContainsKey("contact")) { v["contact"] = v["giver"]; v["contact_name"] = v["giver_name"]; }
            if (!v.ContainsKey("rival")) { v["rival"] = "um capitão rival"; v["rival_name"] = "o rival"; }
            var far = ctx.Locations.FindAll(l => l.Id != loc.Id);
            v["far"] = far.Count > 0 ? r.Pick(far).Name : loc.Name;
            v["hideout"] = PickName(r, LocationKind.Nebula, LocationKind.AsteroidBelt, LocationKind.FloatingPort) ?? v["far"];
            v["port"] = PickName(r, LocationKind.FloatingPort, LocationKind.Station) ?? v["far"];
            return v;
        }

        string PickName(Rng r, params LocationKind[] kinds)
        {
            var l = ctx.OfKind(kinds);
            return l.Count > 0 ? r.Pick(l).Name : null;
        }
    }

    /// <summary>Small helper the pattern library uses to add steps with alternative approaches.</summary>
    public sealed class StepBuilder
    {
        public readonly Quest Quest;
        public readonly Rng Rng;
        public readonly Dictionary<string, string> Vars;
        public StepBuilder(Quest q, Rng r, Dictionary<string, string> vars) { Quest = q; Rng = r; Vars = vars; }

        public QuestStep Step(params Objective[] options)
        {
            var s = new QuestStep { Id = $"s{Quest.Steps.Count}" };
            foreach (var o in options) { o.Text = TextForge.Fill(Rng, o.Text, Vars); s.Options.Add(o); }
            Quest.Steps.Add(s);
            return s;
        }

        public Objective O(ObjectiveKind k, string text, string target = null, string loc = null, Approach a = Approach.Force, int count = 1)
            => new Objective { Kind = k, Text = text, TargetId = target, LocationId = loc ?? Quest.LocationId, Approach = a, Count = count };

        public string Cast(Role r) => Quest.Cast.TryGetValue(r, out var p) ? p.Id : null;

        /// <summary>Money as a share of the quest's reward (filled in once the reward is known).</summary>
        public static Effect Pay(float share = 1f) => new Effect { Kind = EffectKind.Money, Amount = -share };

        public Outcome Outcome(string id, string text, params Effect[] effects)
        {
            var o = new Outcome { Id = id, Text = TextForge.Fill(Rng, text, Vars) };
            o.Effects.AddRange(effects);
            Quest.Outcomes.Add(o);
            return o;
        }
    }
}

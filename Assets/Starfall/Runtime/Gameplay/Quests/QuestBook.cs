// Every player's quest journal on the server: accepting, progress from gameplay events, endings and their
// consequences. Consequences go into the reputation book and the world's facts, which feed the next
// round of tensions, so the galaxy remembers what the player did.
using System;
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay.Quests
{
    public sealed class PlayerJournal
    {
        public readonly List<Quest> Active = new();
        public readonly HashSet<string> Completed = new();
        public readonly RecentHistory Recent = new();
        public List<Quest> Board = new();
        public int BoardEpoch = -1;
        public string BoardLocation;
    }

    public sealed class QuestBook
    {
        readonly ReputationBook reputation;
        readonly FactStore facts;
        readonly Dictionary<string, PlayerJournal> journals = new();

        public event Action<string, Quest, QuestStep> StepCompleted;
        /// <summary>All required steps are done and the quest ends in a choice the player must make.</summary>
        public event Action<string, Quest> AwaitingChoice;
        public event Action<string, Quest, Outcome> Finished;
        /// <summary>Money, items and ships the game must hand over (the quest system does not own an inventory).</summary>
        public event Action<string, Quest, Effect> Rewarded;

        public QuestBook(ReputationBook reputation, FactStore facts) { this.reputation = reputation; this.facts = facts; }

        public PlayerJournal Journal(string playerId)
        {
            if (!journals.TryGetValue(playerId, out var j)) journals[playerId] = j = new PlayerJournal();
            return j;
        }

        /// <summary>Accepts an offered quest and any sub-quests that gate it.</summary>
        public bool Accept(string playerId, Quest q, IEnumerable<Quest> pool = null)
        {
            var j = Journal(playerId);
            if (q.State != QuestState.Offered || j.Completed.Contains(q.Id) || j.Active.Exists(a => a.Id == q.Id)) return false;
            q.State = QuestState.Active;
            j.Active.Add(q);
            if (pool != null)
                foreach (var sub in pool)
                    if (sub.ParentId == q.Id && sub.State == QuestState.Offered) Accept(playerId, sub, pool);
            return true;
        }

        /// <summary>
        /// Reports something the player did. The game calls this from its systems:
        /// StealShip when a theft happens, GoTo on arrival, Defeat on a kill, and so on.
        /// targetId/locationId null means "any".
        /// </summary>
        double lastNow;

        public void Notify(string playerId, ObjectiveKind kind, string targetId = null, string locationId = null, int amount = 1, double now = 0)
        {
            lastNow = now;
            var j = Journal(playerId);
            foreach (var q in j.Active.ToArray())
            {
                var step = q.Current;
                if (step == null) continue;
                if (step.SubQuestId != null && !j.Completed.Contains(step.SubQuestId)) continue; // locked behind a sub-quest
                foreach (var o in step.Options)
                {
                    if (o.Kind != kind) continue;
                    if (o.TargetId != null && targetId != null && o.TargetId != targetId) continue;
                    if (o.LocationId != null && locationId != null && o.LocationId != locationId) continue;
                    o.Progress += amount;
                    if (!o.Done) break;
                    step.Done = true;
                    StepCompleted?.Invoke(playerId, q, step);
                    AfterStep(playerId, q, step, o);
                    break;
                }
            }
        }

        void AfterStep(string playerId, Quest q, QuestStep step, Objective done)
        {
            if (q.Current != null) return;
            if (done.Kind == ObjectiveKind.Choose) { AwaitingChoice?.Invoke(playerId, q); return; }
            // winning a rival over by talking ends in alliance rather than a kill
            bool talked = done.Approach == Approach.Talk && q.Outcomes.Exists(o => o.Id == "alliance");
            Resolve(playerId, q.Id, talked ? "alliance" : "success", lastNow);
        }

        /// <summary>Ends a quest with one of its outcomes ("success", "sellout", "failed", or a story ending id).</summary>
        public bool Resolve(string playerId, string questId, string outcomeId, double now)
        {
            var j = Journal(playerId);
            var q = j.Active.Find(a => a.Id == questId);
            if (q == null) return false;
            var outcome = q.Outcomes.Find(o => o.Id == outcomeId) ?? q.Outcomes.Find(o => o.Id == "failed");
            if (outcome == null) return false;

            j.Active.Remove(q);
            q.State = outcome.Id == "failed" ? QuestState.Failed : QuestState.Done;
            if (q.State == QuestState.Done) j.Completed.Add(q.Id);
            j.Recent.Push(q.Pattern, q.LocationId);

            Apply(playerId, q, outcome, now);
            facts.Add(FactKinds.QuestDone, q.Id, now, playerId, outcome.Id);

            // a failed parent takes its sub-quests with it
            if (q.State == QuestState.Failed)
                foreach (var sub in j.Active.ToArray()) if (sub.ParentId == q.Id) Resolve(playerId, sub.Id, "failed", now);

            Finished?.Invoke(playerId, q, outcome);
            return true;
        }

        public void Fail(string playerId, string questId, double now) => Resolve(playerId, questId, "failed", now);

        public void ExpireOffers(double now)
        {
            foreach (var j in journals.Values)
                foreach (var q in j.Board) if (q.State == QuestState.Offered && now > q.ExpiresAt) q.State = QuestState.Expired;
        }

        void Apply(string playerId, Quest q, Outcome o, double now)
        {
            foreach (var e in o.Effects)
            {
                switch (e.Kind)
                {
                    case EffectKind.Esteem: reputation.Apply(playerId, e.Faction, e.Amount); break;
                    case EffectKind.Fame: reputation.Apply(playerId, q.Tension != null ? q.Tension.Party : Faction.Irmandade, 0, e.Amount); break;
                    case EffectKind.AddFact:
                    {
                        string subject = e.Value, data = null;
                        int bar = e.Value?.IndexOf('|') ?? -1;
                        if (bar >= 0) { subject = e.Value.Substring(0, bar); data = e.Value.Substring(bar + 1); }
                        facts.Add(e.Key, subject, now, playerId, data);
                        break;
                    }
                    case EffectKind.KillNpc: if (e.Key != null && !facts.Has(FactKinds.NpcDead, e.Key)) facts.Add(FactKinds.NpcDead, e.Key, now, playerId); break;
                    default: Rewarded?.Invoke(playerId, q, e); break;   // Money, Item, ShipReward
                }
            }
        }
    }
}

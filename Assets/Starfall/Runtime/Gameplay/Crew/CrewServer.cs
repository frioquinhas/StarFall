// Server adapter for crews: one roster per player, wages from the quest wallet every game day, a share of every
// reward, reactions to how jobs end, hardship when rivals strike, and recruits waiting at ports.
using System.Collections.Generic;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Rivals;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Crews
{
    public sealed class CrewServer : MonoBehaviour
    {
        public static CrewServer Instance { get; private set; }
        public readonly Dictionary<string, CrewRoster> Rosters = new();
        /// <summary>Raised for every crew event (UI shows a log, audio plays a cheer or a grumble).</summary>
        public static event System.Action<string, CrewEvent> CrewChanged;

        readonly Dictionary<string, string> harbourOf = new();   // player -> port/station location id they are at
        readonly List<CrewEvent> log = new();
        bool hooked, rivalsHooked;
        double lastTick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.CrewServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<CrewServer>();
        }

        public CrewRoster Of(string player)
        {
            if (!Rosters.TryGetValue(player, out var r)) Rosters[player] = r = new CrewRoster();
            if (Progression.CaptainServer.Instance) r.Capacity = CrewRoster.MaxCrew + Progression.CaptainRules.ExtraCrew(Progression.CaptainServer.Instance.Of(player));
            return r;
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return;
            if (!hooked)
            {
                qs.Book.Finished += OnFinished;
                qs.Book.Rewarded += OnRewarded;
                qs.Arrived += OnArrived;
                hooked = true;
            }
            if (!rivalsHooked && RivalServer.Instance && RivalServer.Instance.Rivals != null)
            {
                RivalServer.Instance.Rivals.Struck += p => { Of(p.PlayerId).Hardship(10f, log); Flush(p.PlayerId); };
                rivalsHooked = true;
            }
            double now = nm.ServerTime.Time;
            if (now - lastTick < 10) return;
            lastTick = now;
            int today = (int)(now / ReputationBook.SecondsPerGameDay);
            var online = new HashSet<string>();
            foreach (var p in Starfall.Net.PirateNet.All) if (p.IsSpawned) online.Add(GameplayServer.PlayerId(p.OwnerClientId));
            foreach (var (player, roster) in Rosters)
            {
                if (!online.Contains(player)) { roster.LastPaidDay = -1; continue; }   // no wages while the captain is away
                qs.Wallet.TryGetValue(player, out int wallet);
                int paid = roster.PayWages(today, ref wallet, log);
                if (paid > 0 && Progression.CaptainServer.Instance)   // Leadership: part of the wages comes back
                    wallet += (int)(paid * Progression.CaptainRules.WageDiscount(Progression.CaptainServer.Instance.Of(player)));
                qs.Wallet[player] = wallet;
                Flush(player);
                OfferBond(player, roster, now);
            }
        }

        // ---------- crew bonds: one personal favour per sailor ----------
        BondForge bonds;
        readonly Dictionary<string, double> lastBond = new();

        /// <summary>Rebuilds a bond quest from its id (save system), naming the sailor if any roster knows them.</summary>
        public Quest BondTemplate(string id)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Context == null || !BondRules.TryParse(id, out _, out string memberId)) return null;
            bonds ??= new BondForge(qs.Context);
            string name = null;
            foreach (var r in Rosters.Values) { var m = r.Members.Find(x => x.Id == memberId); if (m != null) { name = m.Name; break; } }
            if (name == null && qs.Context.People.TryGetValue(memberId, out var npc)) name = npc.Name;
            return bonds.Build(id, name);
        }

        void OfferBond(string player, CrewRoster roster, double now)
        {
            var qs = QuestServer.Instance;
            if (roster.Members.Count == 0) return;
            if (lastBond.TryGetValue(player, out double t) && now - t < ReputationBook.SecondsPerGameDay) return;
            var j = qs.Book.Journal(player);
            if (j.Active.Exists(q => q.Id.StartsWith(BondRules.Prefix))) return;
            bonds ??= new BondForge(qs.Context);
            foreach (var m in roster.Members)
            {
                if (now - m.JoinedAt < BondRules.DaysAboard * ReputationBook.SecondsPerGameDay) continue;
                string id = BondRules.Id(m.Role, m.Id);
                if (j.Completed.Contains(id)) continue;
                var q = bonds.Build(id, m.Name);
                if (q == null || !qs.Book.Accept(player, q)) continue;
                lastBond[player] = now;
                GameplayServer.Notify(player, $"{m.Name} quer falar contigo em privado: {q.Title} · L");
                return;
            }
        }

        void OnFinished(string player, Quest q, Outcome o)
        {
            Companions(player, o);
            Of(player).React(q, o, log);
            Flush(player);
        }

        /// <summary>Story and side quests recruit named companions through crew.* facts.</summary>
        void Companions(string player, Outcome o)
        {
            var roster = Of(player);
            var ctx = QuestServer.Instance.Context;
            foreach (var e in o.Effects)
            {
                if (e.Kind != EffectKind.AddFact || e.Key == null || !e.Key.StartsWith("crew.")) continue;
                string id = e.Value ?? ""; int bar = id.IndexOf('|'); if (bar >= 0) id = id.Substring(0, bar);
                if (e.Key == "crew.joined" && ctx.People.TryGetValue(id, out var npc))
                    roster.Hire(CrewForge.Companion(npc), NetworkManager.Singleton.ServerTime.Time, log);
                else if (e.Key == "crew.left") roster.Dismiss(id, log);
                else if (e.Key == "crew.loyalty") { var m = roster.Members.Find(x => x.Id == id); if (m != null) m.Loyalty = 100f; }
                else if (e.Key == "crew.skill") { var m = roster.Members.Find(x => x.Id == id); if (m != null) m.Skill = Mathf.Min(5, m.Skill + 1); }
                else if (e.Key == "crew.disappointed") { var m = roster.Members.Find(x => x.Id == id); if (m != null) m.Loyalty = Mathf.Max(0, m.Loyalty - 15f); }
            }
        }

        void OnRewarded(string player, Quest q, Effect e)
        {
            if (e.Kind != EffectKind.Money || e.Amount <= 0) return;
            var roster = Of(player);
            int share = roster.TakeShare((int)e.Amount);
            if (share <= 0) return;
            var qs = QuestServer.Instance;
            qs.Wallet.TryGetValue(player, out int w);
            qs.Wallet[player] = Mathf.Max(0, w - share);
            GameplayServer.Notify(player, $"A tripulação ficou com {share} moedas da sua parte.");
        }

        void OnArrived(string player, int planetIndex, double now)
        {
            var qs = QuestServer.Instance;
            harbourOf.Remove(player);
            foreach (var id in qs.LocationsAt(planetIndex))
            {
                var l = qs.Context.Find(id);
                if (l == null || (l.Kind != LocationKind.FloatingPort && l.Kind != LocationKind.Station)) continue;
                harbourOf[player] = id;
                if (Of(player).Members.Count < Of(player).Capacity)
                    GameplayServer.Notify(player, $"Há marinheiros à procura de trabalho em {l.Name}.");
                break;
            }
        }

        void Flush(string player)
        {
            foreach (var ev in log)
            {
                GameplayServer.Notify(player, ev.Text);
                CrewChanged?.Invoke(player, ev);
            }
            log.Clear();
        }

        // ---------- API for the crew UI ----------

        /// <summary>Who is looking for a berth where the player is now (empty when not at a port or station).</summary>
        public List<CrewMember> Candidates(ulong clientId)
        {
            string player = GameplayServer.PlayerId(clientId);
            var qs = QuestServer.Instance;
            if (!qs || !harbourOf.TryGetValue(player, out var loc)) return new List<CrewMember>();
            double now = NetworkManager.Singleton.ServerTime.Time;
            int epoch = (int)(now / ReputationBook.SecondsPerGameDay);
            var list = CrewForge.Candidates(qs.Context.UniverseSeed, loc, epoch, qs.SideContextFor(player).Fame);
            var roster = Of(player);
            list.RemoveAll(c => roster.Members.Exists(m => m.Id == c.Id) || hired.Contains(c.Id));
            return list;
        }

        readonly HashSet<string> hired = new();

        /// <summary>Hires a candidate; the first day's wage is paid up front.</summary>
        public bool Hire(ulong clientId, string candidateId)
        {
            string player = GameplayServer.PlayerId(clientId);
            var c = Candidates(clientId).Find(x => x.Id == candidateId);
            if (c == null) return false;
            var qs = QuestServer.Instance;
            qs.Wallet.TryGetValue(player, out int w);
            if (w < c.Wage) { GameplayServer.Notify(player, $"{c.Name} quer ver dinheiro primeiro ({c.Wage} moedas)."); return false; }
            if (!Of(player).Hire(c, NetworkManager.Singleton.ServerTime.Time, log)) return false;
            qs.Wallet[player] = w - c.Wage;
            hired.Add(c.Id);
            Flush(player);
            return true;
        }

        public bool Dismiss(ulong clientId, string memberId)
        {
            string player = GameplayServer.PlayerId(clientId);
            bool ok = Of(player).Dismiss(memberId, log);
            Flush(player);
            return ok;
        }
    }
}

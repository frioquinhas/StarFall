// Server adapter for encounters: rolls events for pilots in open space, wakes legends when a famous captain
// comes near their lair, lets the player pick a choice (Logbook UI or any other system), and lets unanswered
// encounters pass by after a while.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using Starfall.Gameplay.Quests;
using Starfall.Net;
using Starfall.World;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Encounters
{
    public sealed class EncounterServer : MonoBehaviour
    {
        public static EncounterServer Instance { get; private set; }

        // [Palpite] tuning
        public const double CheckSeconds = 20;
        public const double Cooldown = 240;          // quiet time after an encounter ends
        public const float Chance = 0.14f;           // per check, in open space at the helm
        public const float LegendChance = 0.4f;      // on arrival near a legend's lair

        public List<Legend> Legends { get; private set; }
        /// <summary>Raised when an encounter starts (player id, quest) so AI/VFX can stage it.</summary>
        public static event System.Action<string, Quest, SpaceEventKind> Started;

        readonly Dictionary<string, Quest> pending = new();      // player -> current encounter
        readonly Dictionary<string, double> quietUntil = new();
        readonly Dictionary<string, SpaceEventKind> kinds = new();
        int serial;
        double lastCheck;
        bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.EncounterServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<EncounterServer>();
        }

        public Quest PendingFor(string player) => pending.TryGetValue(player, out var q) ? q : null;

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return;
            if (!hooked)
            {
                Legends = EncounterForge.Legends(qs.Context);
                qs.Arrived += OnArrived;
                qs.Book.Finished += OnFinished;
                hooked = true;
            }
            double now = nm.ServerTime.Time;
            // let unanswered encounters pass
            foreach (var (player, q) in new List<KeyValuePair<string, Quest>>(pending))
                if (now > q.ExpiresAt) qs.Book.Resolve(player, q.Id, "ignored", now);

            if (now - lastCheck < CheckSeconds) return;
            lastCheck = now;
            var u = Universe.Instance;
            if (!u) return;
            foreach (var pirate in PirateNet.All)
            {
                if (!pirate.IsSpawned || pirate.State.Value.Mode != PirateMode.Helm) continue;
                string player = GameplayServer.PlayerId(pirate.OwnerClientId);
                if (pending.ContainsKey(player) || (quietUntil.TryGetValue(player, out var t) && now < t)) continue;
                float surf = float.MaxValue;
                var b = u.Nearest(pirate.transform.position, out surf);
                if (b != null && surf < b.Radius * 3f) continue;   // only in open space
                var r = Rng.Stream(qs.Context.UniverseSeed, $"enc-roll:{player}:{(long)(now / CheckSeconds)}");
                if (!r.Chance(Chance)) continue;
                var ec = ContextFor(player, b);
                var kind = EncounterForge.Roll(r, ec);
                if (kind.HasValue) Begin(player, EncounterForge.Build(qs.Context, kind.Value, ec, ++serial, now), kind.Value);
            }
        }

        EncounterContext ContextFor(string player, Body near)
        {
            var qs = QuestServer.Instance;
            var st = GameplayServer.Instance.Reputation.All(player);
            float wanted = 0; Faction law = Faction.Coroa;
            foreach (var (f, s) in st)
                if (FactionRules.Get(f).EnforcesLaw && s.Wanted > wanted) { wanted = s.Wanted; law = f; }
            var ec = new EncounterContext { PlayerId = player, Fame = qs.SideContextFor(player).Fame, Wanted = wanted, Lawman = law };
            if (near != null && near.Planet != null)
                foreach (var id in qs.LocationsAt(near.Planet.Index))
                {
                    var l = qs.Context.Find(id);
                    if (l == null) continue;
                    if (ec.NearLocationId == null) ec.NearLocationId = id;
                    if (l.Kind == LocationKind.Nebula) ec.InNebula = true;
                    if (wanted == 0 && FactionRules.Get(l.Controller).EnforcesLaw) ec.Lawman = l.Controller;
                }
            return ec;
        }

        void OnArrived(string player, int planetIndex, double now)
        {
            if (pending.ContainsKey(player) || Legends == null) return;
            var qs = QuestServer.Instance;
            var here = new HashSet<string>(qs.LocationsAt(planetIndex));
            float fame = qs.SideContextFor(player).Fame;
            foreach (var lg in Legends)
            {
                if (!here.Contains(lg.LocationId) || qs.Facts.Has(FactKinds.MonsterSlain, lg.Id)) continue;
                if (fame < lg.Level * 8) { GameplayServer.Notify(player, $"Sentes algo enorme por perto. Ainda não és lenda que chegue para {lg.Name}."); continue; }
                var r = Rng.Stream(qs.Context.UniverseSeed, $"legend-wake:{player}:{lg.Id}:{(long)(now / 600)}");
                if (!r.Chance(LegendChance)) continue;
                var ec = new EncounterContext { PlayerId = player, Fame = fame, NearLocationId = lg.LocationId, Lawman = Faction.Coroa };
                Begin(player, EncounterForge.Build(qs.Context, SpaceEventKind.Legend, ec, ++serial, now, lg), SpaceEventKind.Legend);
                return;
            }
        }

        void Begin(string player, Quest q, SpaceEventKind kind)
        {
            var qs = QuestServer.Instance;
            if (!qs.Book.Accept(player, q)) return;
            pending[player] = q;
            kinds[player] = kind;
            GameplayServer.Notify(player, $"{q.Title} · L para decidir");
            Started?.Invoke(player, q, kind);
        }

        void OnFinished(string player, Quest q, Outcome o)
        {
            if (!pending.TryGetValue(player, out var e) || e.Id != q.Id) return;
            if (kinds.TryGetValue(player, out var k) && k == SpaceEventKind.Patrol && (o.Id == "bribe" || o.Id == "surrender"))
            {
                var rep = GameplayServer.Instance.Reputation;
                float cur = rep.Get(player, q.Tension.Opponent).Wanted;
                rep.LowerWanted(player, q.Tension.Opponent, Mathf.Max(0f, cur - (o.Id == "surrender" ? 2f : 1f)));
            }
            End(player, NetworkManager.Singleton.ServerTime.Time);
        }

        void End(string player, double now)
        {
            pending.Remove(player);
            kinds.Remove(player);
            quietUntil[player] = now + Cooldown;
        }

        // ---------- API ----------

        /// <summary>The player picks a choice. Paying choices (bribes, purchases) need the money in the wallet.</summary>
        public bool Choose(ulong clientId, string outcomeId)
        {
            string player = GameplayServer.PlayerId(clientId);
            if (!pending.TryGetValue(player, out var q)) return false;
            var o = q.Outcomes.Find(x => x.Id == outcomeId);
            if (o == null) return false;
            var qs = QuestServer.Instance;
            int cost = 0;
            foreach (var e in o.Effects) if (e.Kind == EffectKind.Money && e.Amount < 0) cost += (int)-e.Amount;
            if (cost > 0 && Progression.CaptainServer.Instance)   // Silver tongue: cheaper bribes and purchases
                cost = (int)(cost * (1f - Progression.CaptainRules.BribeDiscount(Progression.CaptainServer.Instance.Of(player))));
            qs.Wallet.TryGetValue(player, out int cash);
            if (cost > cash) { GameplayServer.Notify(player, $"Não tens {cost} moedas."); return false; }
            if (cost > 0) qs.Wallet[player] = cash - cost;
            return qs.Book.Resolve(player, q.Id, outcomeId, NetworkManager.Singleton.ServerTime.Time);
        }
    }
}

// Thin Unity adapter for bounties and hunters. Keeps each player's bounty in step with their wanted level,
// posts bounties on raiding rival captains, warns targets when a hunter is coming, and settles what happens
// when the hunter arrives. Until combat AI exists, a hunter who finds you takes a fine and lowers your wanted
// level (you were "brought in"); hiding at the pirate port makes them lose the trail.
using System.Collections.Generic;
using Starfall.Gameplay.Quests;
using Starfall.Gameplay.Rivals;
using Starfall.Gen;
using Starfall.Net;
using Starfall.World;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Law
{
    public sealed class LawServer : MonoBehaviour
    {
        public static LawServer Instance { get; private set; }
        public const double CheckSeconds = 5;

        public BountyBoard Bounties { get; private set; }

        /// <summary>Raised when a hunter reaches its target and should be fought by AI (for the combat system).</summary>
        public static event System.Action<Hunter> HunterEngage;

        double lastCheck;
        long lastFactSeq;
        readonly Dictionary<string, string> lastSeen = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.LawServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LawServer>();
        }

        bool EnsureStarted()
        {
            if (Bounties != null) return true;
            var qs = QuestServer.Instance; var rs = RivalServer.Instance;
            if (!qs || qs.Book == null || !rs || rs.Rivals == null) return false;
            Bounties = new BountyBoard(qs.Context, qs.Facts);
            Bounties.Posted += b =>
            {
                if (b.TargetId.StartsWith("client:")) GameplayServer.Notify(b.TargetId, $"A {FactionRules.Get(b.PostedBy).Label} pôs {b.Amount} moedas pela tua cabeça.");
            };
            Bounties.HunterDispatched += h => GameplayServer.Notify(h.TargetId, $"{h.Title} {h.Name} foi contratado para te apanhar. Esconde-te no porto pirata!");
            Bounties.HunterArrived += OnHunterArrived;
            rs.Rivals.Struck += p => Bounties.PostOnNpc(p.Captain.Id, Faction.Coroa, 4000 + p.Captain.Wins * 1500, p.Captain.HideoutId, NetworkManager.Singleton.ServerTime.Time);
            lastFactSeq = qs.Facts.LastSeq;
            return true;
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            if (!EnsureStarted()) return;
            double now = nm.ServerTime.Time;
            if (now - lastCheck < CheckSeconds) return;
            lastCheck = now;

            var qs = QuestServer.Instance; var gs = GameplayServer.Instance; var u = Universe.Instance;
            foreach (var pirate in PirateNet.All)
            {
                if (!pirate.IsSpawned) continue;
                string player = GameplayServer.PlayerId(pirate.OwnerClientId);
                // bounty jobs on other players' boards show the target's nickname
                qs.Context.People[player] = new CastMember { Id = player, Name = string.IsNullOrEmpty(pirate.NickName) ? "Pirata" : pirate.NickName, Title = "", Faction = Faction.Irmandade };
                float surf = float.MaxValue; var b = u ? u.Nearest(pirate.transform.position, out surf) : null;
                if (b != null && b.Planet != null && surf < b.Radius * 0.6f) lastSeen[player] = "planet:" + b.Planet.Index;
                lastSeen.TryGetValue(player, out var seen);
                Bounties.UpdatePlayer(player, gs.Reputation.All(player), seen, now);
                if (InPiratePort(pirate)) Bounties.Evade(player);
            }
            Bounties.Tick(now);
            WatchClaims(now);
        }

        bool InPiratePort(PirateNet pirate)
        {
            var u = Universe.Instance;
            float surf = float.MaxValue; var b = u ? u.Nearest(pirate.transform.position, out surf) : null;
            return b != null && b.Planet != null && b.Planet.Index == u.Sys.HomePlanet && surf < b.Radius * 0.6f;
        }

        void OnHunterArrived(Hunter h)
        {
            HunterEngage?.Invoke(h);
            var qs = QuestServer.Instance; var gs = GameplayServer.Instance;
            var bounty = Bounties.For(h.TargetId);
            qs.Wallet.TryGetValue(h.TargetId, out var cash);
            int fine = Mathf.Min(cash, bounty != null ? bounty.Amount / 4 : cash / 5);
            qs.Wallet[h.TargetId] = cash - fine;
            gs.Reputation.LowerWanted(h.TargetId, h.Employer, 2);
            GameplayServer.Notify(h.TargetId, $"{h.Title} {h.Name} apanhou-te. Pagaste {fine} moedas de multa à {FactionRules.Get(h.Employer).Label}.");
        }

        // bounties claimed through quests clear the board and the target's wanted level
        void WatchClaims(double now)
        {
            var qs = QuestServer.Instance; var gs = GameplayServer.Instance;
            foreach (var f in qs.Facts.OfKind(LawFacts.BountyClaimed))
            {
                if (f.Seq <= lastFactSeq) continue;
                var b = Bounties.For(f.Subject);
                Bounties.Claim(f.Subject, f.CausedBy, now);   // the quest already paid the hunter
                if (b != null && f.Subject.StartsWith("client:"))
                {
                    gs.Reputation.LowerWanted(f.Subject, b.PostedBy, 0);
                    GameplayServer.Notify(f.Subject, "Um caçador de recompensas cobrou o prémio pela tua cabeça.");
                }
            }
            lastFactSeq = qs.Facts.LastSeq;
        }

        /// <summary>Combat calls this when a player defeats a target with a bounty outside a quest. Returns the reward paid.</summary>
        public int ReportKill(ulong killerClientId, string targetId)
        {
            var qs = QuestServer.Instance;
            string killer = GameplayServer.PlayerId(killerClientId);
            int reward = Bounties.Claim(targetId, killer, NetworkManager.Singleton.ServerTime.Time);
            if (reward > 0)
            {
                qs.Wallet.TryGetValue(killer, out var cash);
                qs.Wallet[killer] = cash + reward;
                GameplayServer.Notify(killer, $"Prémio cobrado: {reward} moedas.");
            }
            return reward;
        }
    }
}

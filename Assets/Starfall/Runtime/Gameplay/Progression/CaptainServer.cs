// Server adapter for captain progression: grants experience from quests, kills, loot and discoveries, applies
// the talents that the gameplay servers own (rewards, wages, crew size, extra loot) and exposes the rest.
using System.Collections.Generic;
using Starfall.Gameplay.Crews;
using Starfall.Gameplay.Quests;
using Unity.Netcode;
using UnityEngine;
using ExploreServer = Starfall.Explore.ExploreServer;
using CreatureState = Starfall.Explore.CreatureState;
using BodyPlan = Starfall.Explore.BodyPlan;

namespace Starfall.Gameplay.Progression
{
    public sealed class CaptainServer : MonoBehaviour
    {
        public static CaptainServer Instance { get; private set; }
        public readonly Dictionary<string, CaptainSheet> Sheets = new();
        /// <summary>Raised on level up (player id, new level) for VFX/audio.</summary>
        public static event System.Action<string, int> LeveledUp;
        bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.CaptainServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<CaptainServer>();
        }

        public CaptainSheet Of(string player)
        {
            if (!Sheets.TryGetValue(player, out var s)) Sheets[player] = s = new CaptainSheet();
            return s;
        }

        /// <summary>Static helper for any system: the sheet of a connected client, or a blank one.</summary>
        public static CaptainSheet For(ulong clientId) => Instance ? Instance.Of(GameplayServer.PlayerId(clientId)) : new CaptainSheet();

        void OnDestroy()
        {
            ExploreServer.CreatureKilled -= OnKilled;
            ExploreServer.ContainerOpened -= OnOpened;
            ExploreServer.VeinMined -= OnMined;
        }

        void Update()
        {
            if (hooked) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return;
            qs.Book.Finished += OnFinished;
            qs.Book.Rewarded += OnRewarded;
            qs.Arrived += OnArrived;
            ExploreServer.CreatureKilled += OnKilled;
            ExploreServer.ContainerOpened += OnOpened;
            ExploreServer.VeinMined += OnMined;
            hooked = true;
        }

        public void Grant(string player, int xp, string why = null)
        {
            if (xp <= 0) return;
            var s = Of(player);
            int levels = CaptainRules.AddXp(s, xp);
            if (levels > 0)
            {
                GameplayServer.Notify(player, $"Nível {s.Level}! {CaptainRules.Title(s.Level)} · {s.Points} pontos de talento (L)");
                LeveledUp?.Invoke(player, s.Level);
                ApplyCrewCapacity(player);
            }
        }

        void OnFinished(string player, Quest q, Outcome o) =>
            Grant(player, CaptainRules.ForQuest(q.Reward, q.Difficulty, q.Story, o.Id == "failed" || o.Id == "ignored"));

        void OnRewarded(string player, Quest q, Effect e)
        {
            if (e.Kind != EffectKind.Money || e.Amount <= 0) return;
            int bonus = (int)(e.Amount * CaptainRules.RewardBonus(Of(player)));
            if (bonus <= 0) return;
            var qs = QuestServer.Instance;
            qs.Wallet.TryGetValue(player, out int w);
            qs.Wallet[player] = w + bonus;
        }

        void OnArrived(string player, int planet, double now)
        {
            var s = Of(player);
            string id = "planet:" + planet;
            if (s.Discovered.Contains(id)) return;
            s.Discovered.Add(id);
            Grant(player, CaptainRules.ForDiscovery);
        }

        void OnKilled(CreatureState c, ulong attacker) =>
            Grant(GameplayServer.PlayerId(attacker), CaptainRules.ForKill(c.S.Boss, c.S.Plan == BodyPlan.Humanoide));

        void OnOpened(ulong id, ulong client)
        {
            string player = GameplayServer.PlayerId(client);
            Grant(player, CaptainRules.ForLoot);
            var s = Of(player);
            float chance = CaptainRules.LootChance(s);
            if (chance > 0 && new Starfall.Core.Rng((uint)(id * 2654435761u) ^ (uint)s.Xp).Chance(chance))
                Screens.Logbook.GrantItem(player, "salvage-crate");
        }

        void OnMined(ulong id, ulong client) => Grant(GameplayServer.PlayerId(client), CaptainRules.ForMining);

        void ApplyCrewCapacity(string player)
        {
            if (CrewServer.Instance) CrewServer.Instance.Of(player);   // Of() refreshes the capacity from this sheet
        }

        // ---------- API ----------

        public bool Spend(ulong clientId, Talent t)
        {
            string player = GameplayServer.PlayerId(clientId);
            var s = Of(player);
            if (!CaptainRules.Spend(s, t)) return false;
            ApplyCrewCapacity(player);
            GameplayServer.Notify(player, $"{CaptainRules.Label(t)} {s.Rank(t)}/{CaptainRules.MaxRank}");
            return true;
        }
    }
}

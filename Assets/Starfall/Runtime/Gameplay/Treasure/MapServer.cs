// Server adapter for treasure maps: rolls a map when a player opens a container or kills a boss, and starts the
// hunt in their journal (one map at a time, with a short pause between finds so they stay special).
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Quests;
using Unity.Netcode;
using UnityEngine;
using ExploreServer = Starfall.Explore.ExploreServer;
using CreatureState = Starfall.Explore.CreatureState;

namespace Starfall.Gameplay.Treasure
{
    public sealed class MapServer : MonoBehaviour
    {
        public static MapServer Instance { get; private set; }
        public const double Cooldown = 900;   // seconds between two finds for the same player
        public MapForge Forge { get; private set; }
        readonly Dictionary<string, double> lastFind = new();
        bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.MapServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<MapServer>();
        }

        void OnDestroy()
        {
            ExploreServer.CreatureKilled -= OnKilled;
            ExploreServer.ContainerOpened -= OnOpened;
        }

        void Update()
        {
            if (hooked) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null || qs.Context == null) return;
            Forge = new MapForge(qs.Context);
            ExploreServer.CreatureKilled += OnKilled;
            ExploreServer.ContainerOpened += OnOpened;
            hooked = true;
        }

        /// <summary>Rebuilds a hunt from its id (used by the save system).</summary>
        public Quest Template(string id)
        {
            var qs = QuestServer.Instance;
            if (Forge == null && qs && qs.Context != null) Forge = new MapForge(qs.Context);
            return Forge != null ? Forge.Build(id) : null;
        }

        void OnOpened(ulong containerId, ulong client)
        {
            string player = GameplayServer.PlayerId(client);
            float chance = MapRules.ContainerChance;
            if (Progression.CaptainServer.Instance) chance += Progression.CaptainRules.LootChance(Progression.CaptainServer.Instance.Of(player)) * 0.25f;
            var r = new Rng(Rng.Hash(player + "|map|" + containerId));
            if (r.Chance(chance)) Find(player, r, false);
        }

        void OnKilled(CreatureState c, ulong attacker)
        {
            if (!c.S.Boss) return;
            string player = GameplayServer.PlayerId(attacker);
            var r = new Rng(Rng.Hash(player + "|bossmap|" + c.S.Planet + "|" + (int)Now()));
            if (r.Chance(MapRules.BossChance)) Find(player, r, true);
        }

        static double Now() => NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : 0;

        /// <summary>Gives a player a map now (also for scripted rewards). Returns false if they already hunt one.</summary>
        public bool Find(string player, Rng r, bool fromBoss)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null || Forge == null) return false;
            double now = Now();
            if (lastFind.TryGetValue(player, out double t) && now - t < Cooldown) return false;
            var j = qs.Book.Journal(player);
            if (j.Active.Exists(q => q.Id.StartsWith(MapRules.Prefix))) return false;
            var grade = MapRules.Roll(r, fromBoss);
            var quest = Forge.Build(MapRules.Id(grade, (uint)(r.Next() * uint.MaxValue)));
            if (quest == null || !qs.Book.Accept(player, quest)) return false;
            lastFind[player] = now;
            GameplayServer.Notify(player, $"Encontraste um {MapRules.GradeLabel(grade).ToLowerInvariant()}! {quest.Title} · L");
            return true;
        }
    }
}

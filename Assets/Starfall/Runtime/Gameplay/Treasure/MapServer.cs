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
            double now = Now();
            if (lastFind.TryGetValue(player, out double t) && now - t < Cooldown) return false;
            return Start(player, r, MapRules.Roll(r, fromBoss));
        }

        bool Hunting(string player) => QuestServer.Instance.Book.Journal(player).Active.Exists(q => q.Id.StartsWith(MapRules.Prefix));

        bool Start(string player, Rng r, MapGrade grade)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null || Forge == null || Hunting(player)) return false;
            double now = Now();
            var quest = Forge.Build(MapRules.Id(grade, (uint)(r.Next() * uint.MaxValue)));
            if (quest == null || !qs.Book.Accept(player, quest)) return false;
            lastFind[player] = now;
            GameplayServer.Notify(player, $"Encontraste um {MapRules.GradeLabel(grade).ToLowerInvariant()}! {quest.Title} · L");
            return true;
        }
    
        // ---------- the tavern map seller ----------
        readonly Dictionary<string, int> boughtDay = new();

        /// <summary>Maps for sale at a port: torn ones anywhere, captain's maps only where pirates drink.</summary>
        public static List<(MapGrade grade, int price)> ForSale(Starfall.Gen.Faction controller)
        {
            var list = new List<(MapGrade, int)> { (MapGrade.Rasgado, MapRules.TornPrice) };
            if (controller == Starfall.Gen.Faction.Irmandade || controller == Starfall.Gen.Faction.Livre) list.Add((MapGrade.Capitao, MapRules.CaptainPrice));
            return list;
        }

        /// <summary>Buys a map at a port (one a game day). Returns the price paid, 0 when refused.</summary>
        public int Buy(ulong clientId, MapGrade grade, Starfall.Gen.Faction controller)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null || Forge == null) return 0;
            string player = GameplayServer.PlayerId(clientId);
            var offer = ForSale(controller).Find(o => o.grade == grade);
            if (offer.price <= 0) return 0;
            int day = (int)(Now() / ReputationBook.SecondsPerGameDay);
            if (boughtDay.TryGetValue(player, out int d) && d == day) { GameplayServer.Notify(player, "O velho do balcão já te vendeu um mapa hoje. Volta amanhã."); return 0; }
            if (Hunting(player)) { GameplayServer.Notify(player, "Acaba primeiro a caça ao tesouro que tens."); return 0; }
            qs.Wallet.TryGetValue(player, out int cash);
            if (cash < offer.price) { GameplayServer.Notify(player, $"Faltam {offer.price - cash} moedas."); return 0; }
            var r = new Rng(Rng.Hash(player + "|buy|" + day));
            if (!Start(player, r, grade)) return 0;
            qs.Wallet[player] = cash - offer.price;
            boughtDay[player] = day;
            return offer.price;
        }
    }
}

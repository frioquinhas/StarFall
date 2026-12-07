// Server adapter for faction ranks: offers the next promotion job when a captain's esteem is high enough,
// one promotion at a time, and announces new ranks.
using System.Collections.Generic;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using Starfall.Net;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Ranks
{
    public sealed class RankServer : MonoBehaviour
    {
        public static RankServer Instance { get; private set; }
        public RankForge Forge { get; private set; }
        readonly HashSet<string> teased = new();
        double lastCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.RankServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<RankServer>();
        }

        /// <summary>A fresh copy of a promotion job by id (the save uses this to restore one in progress).</summary>
        public Quest Template(string id)
        {
            var t = Forge?.Template(id);
            return t != null ? StoryCampaign.Copy(t) : null;
        }

        public int RankOf(string player, Faction f) => QuestServer.Instance && QuestServer.Instance.Book != null ? RankRules.RankOf(QuestServer.Instance.Book.Journal(player), f) : 0;

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return;
            if (Forge == null)
            {
                Forge = new RankForge(qs.Context);
                qs.Book.Finished += (p, q, o) =>
                {
                    if (q.Id.StartsWith("rank:") && o.Id == "success")
                        foreach (var f in RankRules.Factions)
                            if (RankRules.Id(f, RankRules.RankOf(qs.Book.Journal(p), f)) == q.Id)
                                GameplayServer.Notify(p, $"Nova patente: {RankRules.Title(f, RankRules.RankOf(qs.Book.Journal(p), f))} ({FactionRules.Get(f).Label})");
                };
            }
            double now = nm.ServerTime.Time;
            if (now - lastCheck < 20) return;
            lastCheck = now;
            var rep = GameplayServer.Instance.Reputation;
            foreach (var pirate in PirateNet.All)
            {
                if (!pirate.IsSpawned) continue;
                string player = GameplayServer.PlayerId(pirate.OwnerClientId);
                var j = qs.Book.Journal(player);
                if (j.Active.Exists(q => q.Id.StartsWith("rank:"))) continue;
                foreach (var f in RankRules.Factions)
                {
                    int next = RankRules.RankOf(j, f) + 1;
                    if (next > RankRules.MaxRank || rep.Get(player, f).Esteem < RankRules.EsteemNeeded[next]) continue;
                    var q = Template(RankRules.Id(f, next));
                    if (q == null || !qs.Book.Accept(player, q)) continue;
                    GameplayServer.Notify(player, $"A {FactionRules.Get(f).Label} oferece-te uma promoção: {q.Title}");
                    break;
                }
            }
        }
    }
}

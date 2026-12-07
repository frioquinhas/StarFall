// Server adapter for generated speech: a rumour when a player docks near a port or station, and an API the
// dialogue UI and NPC brains call for barks, rumours and job offers.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using Starfall.Gameplay.Quests;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Speech
{
    public sealed class TalkServer : MonoBehaviour
    {
        public static TalkServer Instance { get; private set; }
        public const double RumourCooldown = 300;   // seconds between arrival rumours per player
        readonly Dictionary<string, double> lastRumour = new();
        int rumourCounter;
        bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.TalkServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<TalkServer>();
        }

        void Update()
        {
            if (hooked) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return;
            qs.Arrived += OnArrived;
            hooked = true;
        }

        void OnArrived(string player, int planetIndex, double now)
        {
            var qs = QuestServer.Instance;
            bool harbour = false;
            foreach (var id in qs.LocationsAt(planetIndex))
            {
                var l = qs.Context.Find(id);
                if (l != null && (l.Kind == LocationKind.FloatingPort || l.Kind == LocationKind.Station)) { harbour = true; break; }
            }
            if (!harbour) return;
            if (lastRumour.TryGetValue(player, out var t) && now - t < RumourCooldown) return;
            lastRumour[player] = now;
            var list = Rumours(1, now);
            if (list.Count > 0) GameplayServer.Notify(player, "Na taverna: " + list[0]);
        }

        // ---------- API ----------

        public List<string> Rumours(int count, double now)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return new List<string>();
            var r = Rng.Stream(qs.Context.UniverseSeed, "rumour:" + (rumourCounter++));
            return RumourMill.Rumours(qs.Context, qs.Facts, now, count, r);
        }

        /// <summary>A line for an NPC to say to a player. npcSeed keeps an NPC's voice stable for one situation.</summary>
        public string Bark(ulong clientId, Faction npcFaction, Situation situation, Personality personality, int npcSeed)
        {
            var gs = GameplayServer.Instance;
            var st = gs != null ? gs.Reputation.Get(GameplayServer.PlayerId(clientId), npcFaction) : default;
            var r = new Rng((uint)(npcSeed * 31 + (int)situation * 7 + rumourCounter++));
            return Dialogue.Bark(r, npcFaction, st, situation, personality);
        }

        public string OfferLine(Quest q) => Dialogue.Offer(Rng.Stream(q.Id, "offer"), q);
    }
}

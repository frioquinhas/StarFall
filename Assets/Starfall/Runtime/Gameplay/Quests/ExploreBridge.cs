// Makes quest objectives completable with what the game already has: creature kills count for Defeat, opening
// containers and carcasses counts for Retrieve, staying near a place counts for Scan and Defend, being there
// counts for Talk and Deliver, stepping onto a ship counts for Board. A planet's boss counts for the legend whose
// lair is anchored to that planet. Generic targets ("beast", "smugglers") accept any match at the right place;
// legend targets need their own boss.
using System.Collections.Generic;
using Starfall.Gameplay.Encounters;
using Starfall.Net;
using Starfall.World;
using Unity.Netcode;
using UnityEngine;
using ExploreServer = Starfall.Explore.ExploreServer;
using CreatureState = Starfall.Explore.CreatureState;

namespace Starfall.Gameplay.Quests
{
    public sealed class ExploreBridge : MonoBehaviour
    {
        public static ExploreBridge Instance { get; private set; }
        public const float LingerSeconds = 15f;   // time near a place for one Scan/Defend tick

        readonly Dictionary<string, (int planet, double since, double lastTick)> near = new();
        readonly Dictionary<string, ulong> lastShip = new();
        bool hooked;
        double lastCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.ExploreBridge");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<ExploreBridge>();
        }

        void OnDestroy()
        {
            ExploreServer.CreatureKilled -= OnKilled;
            ExploreServer.ContainerOpened -= OnOpened;
            ExploreServer.VeinMined -= OnMined;
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return;
            if (!hooked)
            {
                ExploreServer.CreatureKilled += OnKilled;
                ExploreServer.ContainerOpened += OnOpened;
                ExploreServer.VeinMined += OnMined;
                qs.Arrived += OnArrived;
                hooked = true;
            }
            double now = nm.ServerTime.Time;
            if (now - lastCheck < 1) return;
            lastCheck = now;
            var u = Universe.Instance;
            if (!u) return;
            foreach (var pirate in PirateNet.All)
            {
                if (!pirate.IsSpawned) continue;
                string player = GameplayServer.PlayerId(pirate.OwnerClientId);
                // boarding: stepping onto a ship that is not the last one you stood on
                var st = pirate.State.Value;   // synced from the owner, valid on the server for every pirate
                if (st.Mode != PirateMode.Free && st.Ship != 0)
                {
                    ulong sid = st.Ship;
                    if (!lastShip.TryGetValue(player, out var prev) || prev != sid)
                    {
                        lastShip[player] = sid;
                        if (prev != 0) Progress(player, ObjectiveKind.Board, -1, now);
                    }
                }
                // lingering near a planet
                float surf = float.MaxValue;
                var b = u.Nearest(pirate.transform.position, out surf);
                int planet = b != null && b.Planet != null && surf < b.Radius * (QuestServer.ArrivalFactor - 1f) ? b.Planet.Index : -1;
                bool had = near.TryGetValue(player, out var n);
                // leaving a place counts as escaping from it (Escape objectives tied to that place)
                if (had && n.planet != planet) Progress(player, ObjectiveKind.Escape, n.planet, now);
                if (planet < 0) { near.Remove(player); continue; }
                if (!had || n.planet != planet) { near[player] = (planet, now, now); continue; }
                float linger = LingerSeconds / (Progression.CaptainServer.Instance ? Progression.CaptainRules.ScanSpeed(Progression.CaptainServer.Instance.Of(player)) : 1f);
                if (now - n.lastTick < linger) continue;
                near[player] = (planet, n.since, now);
                Progress(player, ObjectiveKind.Scan, planet, now);
                Progress(player, ObjectiveKind.Defend, planet, now);
            }
        }

        void OnArrived(string player, int planet, double now)
        {
            Progress(player, ObjectiveKind.Talk, planet, now);
            Progress(player, ObjectiveKind.Deliver, planet, now);
        }

        void OnKilled(CreatureState c, ulong attacker)
        {
            if (NetworkManager.Singleton == null) return;
            string player = GameplayServer.PlayerId(attacker);
            double now = NetworkManager.Singleton.ServerTime.Time;
            int planet = c.S.Planet;
            if (c.S.Boss && EncounterServer.Instance && EncounterServer.Instance.Legends != null)
            {
                var here = new HashSet<string>(QuestServer.Instance.LocationsAt(planet));
                foreach (var lg in EncounterServer.Instance.Legends)
                {
                    if (!here.Contains(lg.LocationId)) continue;
                    var book = QuestServer.Instance.Book;
                    book.Notify(player, ObjectiveKind.Defeat, lg.Id + ":weak", null, 3, now);
                    book.Notify(player, ObjectiveKind.Defeat, lg.Id, null, 1, now);
                }
            }
            Progress(player, ObjectiveKind.Defeat, planet, now);
        }

        void OnOpened(ulong id, ulong client)
        {
            if (NetworkManager.Singleton == null) return;
            string player = GameplayServer.PlayerId(client);
            int planet = near.TryGetValue(player, out var n) ? n.planet : -1;
            Progress(player, ObjectiveKind.Retrieve, planet, NetworkManager.Singleton.ServerTime.Time);
        }

        static readonly string[] GatherWords = { "herb", "cane", "core", "shard", "crystal", "ore", "coral", "resin", "gas", "sap", "salt" };

        /// <summary>Things you dig out of the ground: herbs, cane, star cores, shards, crystals, ore.</summary>
        static bool IsGathering(Objective o)
        {
            if (o.TargetId == null) return false;
            foreach (var w in GatherWords) if (o.TargetId.Contains(w)) return true;
            return false;
        }

        void OnMined(ulong id, ulong client)
        {
            if (NetworkManager.Singleton == null) return;
            string player = GameplayServer.PlayerId(client);
            int planet = near.TryGetValue(player, out var n) ? n.planet : -1;
            Progress(player, ObjectiveKind.Retrieve, planet, NetworkManager.Singleton.ServerTime.Time, IsGathering);
        }

        /// <summary>One unit of progress on every current objective of that kind whose place fits (planet -1 = anywhere).</summary>
        void Progress(string player, ObjectiveKind kind, int planet, double now, System.Func<Objective, bool> only = null)
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return;
            HashSet<string> places = null;
            if (planet >= 0) { places = new HashSet<string>(qs.LocationsAt(planet)) { "planet:" + planet }; }
            var hits = new List<(string target, string loc)>();
            foreach (var q in qs.Book.Journal(player).Active)
            {
                var step = q.Current;
                if (step == null) continue;
                foreach (var o in step.Options)
                {
                    if (o.Kind != kind || o.Done) continue;
                    if (only != null && !only(o)) continue;
                    if (o.TargetId != null && o.TargetId.StartsWith("legend:")) continue;          // legends need their boss
                    if (o.LocationId != null && places != null && !places.Contains(o.LocationId)) continue;
                    if (o.LocationId != null && places == null && kind != ObjectiveKind.Board && kind != ObjectiveKind.Retrieve) continue;
                    hits.Add((o.TargetId, o.LocationId));
                    break;
                }
            }
            foreach (var (target, loc) in hits) qs.Book.Notify(player, kind, target, loc, 1, now);
        }
    }
}

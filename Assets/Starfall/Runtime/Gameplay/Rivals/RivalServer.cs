// Thin Unity adapter for rival pirates. Watches where players and their ships are, lets RivalPirates decide
// raids, warns the player, and carries out what it can in the current game: a ship left alone is really taken
// (despawned and marked as the rival's), ambushes and tribute cost money until combat AI exists to fight them.
// Events let the combat and ship systems take over later.
using System.Collections.Generic;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using Starfall.Net;
using Starfall.World;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Rivals
{
    public sealed class RivalServer : MonoBehaviour
    {
        public static RivalServer Instance { get; private set; }

        // [Palpite] tuning
        public const float UnguardedDistance = 2000f;  // metres between a player and their empty ship
        public const float GuardDistance = 300f;       // coming back this close foils a theft
        public const float OutrunDistance = 6000f;     // flying this far from the warning point escapes an ambush
        public const double CheckSeconds = 5;

        public RivalPirates Rivals { get; private set; }

        /// <summary>Raised when an ambush should be fought by AI ships (for the combat system).</summary>
        public static event System.Action<RaidPlan> AmbushRequested;
        /// <summary>Raised when a stolen ship is won back (for the ship system to respawn it): player id, original spec.</summary>
        public static event System.Action<string, ShipSpec> ShipRecovered;

        /// <summary>Hands a ship to a player through the same path as a recovered ship (quest rewards use this).</summary>
        internal static void GiveShip(string playerId, ShipSpec spec) => ShipRecovered?.Invoke(playerId, spec);

        readonly Dictionary<string, Vector3> warnedAt = new();
        readonly Dictionary<string, (string captain, ShipSpec spec)> stolen = new();   // ship record id -> who took it
        double lastCheck;
        long lastFactSeq;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.RivalServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<RivalServer>();
        }

        bool EnsureStarted()
        {
            if (Rivals != null) return true;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return false;
            Rivals = new RivalPirates(qs.Context, qs.Facts);
            Rivals.Warned += OnWarned;
            Rivals.Struck += OnStruck;
            Rivals.Foiled += p => GameplayServer.Notify(p.PlayerId, $"{p.Captain.Display} desistiu. Por agora.");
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

            var exposures = new List<PlayerExposure>();
            foreach (var pirate in PirateNet.All)
            {
                if (!pirate.IsSpawned) continue;
                var e = Expose(pirate);
                exposures.Add(e);
                CheckFoil(pirate, e, now);
            }
            Rivals.Consider(exposures, now);
            Rivals.Tick(now);
            WatchDeaths(now);
        }

        PlayerExposure Expose(PirateNet pirate)
        {
            var qs = QuestServer.Instance; var gs = GameplayServer.Instance; var u = Universe.Instance;
            string player = GameplayServer.PlayerId(pirate.OwnerClientId);
            var e = new PlayerExposure { PlayerId = player };
            var pos = pirate.transform.position;
            float surf = float.MaxValue; var b = u ? u.Nearest(pos, out surf) : null;
            if (b != null && b.Planet != null && surf < b.Radius * 0.6f)
            {
                e.LocationId = "planet:" + b.Planet.Index;
                e.InSafeHarbour = b.Planet.Index == u.Sys.HomePlanet;   // the pirate port sits by the home world
            }
            qs.Wallet.TryGetValue(player, out e.Money);
            foreach (var kv in gs.Reputation.All(player)) e.Fame = Mathf.Max(e.Fame, kv.Value.Fame);

            foreach (var ship in ShipNet.All)
            {
                if (!ship.IsSpawned || ship.Pilot.Value != ShipNet.NoPilot) continue;
                if (!gs.Ships.TryGet("ship:" + ship.NetworkObjectId, out var rec) || !rec.Holder.Equals(Owner.OfPlayer(player))) continue;
                if ((ship.transform.position - pos).sqrMagnitude < UnguardedDistance * UnguardedDistance) continue;
                e.UnguardedShipId = rec.ShipId;
                var sb = u ? u.Nearest(ship.transform.position, out float ss) : null;
                e.UnguardedShipLocationId = sb != null && sb.Planet != null ? "planet:" + sb.Planet.Index : null;
                break;
            }
            return e;
        }

        void CheckFoil(PirateNet pirate, PlayerExposure e, double now)
        {
            RaidPlan plan = null;
            foreach (var p in Rivals.Pending) if (p.PlayerId == e.PlayerId) { plan = p; break; }
            if (plan == null) return;
            var pos = pirate.transform.position;
            if (plan.Kind == RaidKind.StealUnguardedShip)
            {
                var ship = ShipById(plan.ShipId);
                if (ship == null || (ship.transform.position - pos).sqrMagnitude < GuardDistance * GuardDistance || ship.Pilot.Value != ShipNet.NoPilot)
                    Rivals.Foil(e.PlayerId, false, now);
            }
            else if (warnedAt.TryGetValue(e.PlayerId, out var from) && (pos - from).sqrMagnitude > OutrunDistance * OutrunDistance)
                Rivals.Foil(e.PlayerId, false, now);
        }

        void OnWarned(RaidPlan p)
        {
            foreach (var pirate in PirateNet.All)
                if (GameplayServer.PlayerId(pirate.OwnerClientId) == p.PlayerId) warnedAt[p.PlayerId] = pirate.transform.position;
            string msg = p.Kind switch
            {
                RaidKind.StealUnguardedShip => $"Piratas a rondar a tua nave! Volta já ou {p.Captain.Display} leva-a.",
                RaidKind.Tribute => $"{p.Captain.Display} exige {p.Demand} moedas. Paga ou foge!",
                _ => $"Emboscada! A {p.Captain.ShipName} de {p.Captain.Display} vem atrás de ti. Foge!"
            };
            GameplayServer.Notify(p.PlayerId, msg);
            if (p.Kind == RaidKind.Ambush) AmbushRequested?.Invoke(p);
        }

        void OnStruck(RaidPlan p)
        {
            var qs = QuestServer.Instance; var gs = GameplayServer.Instance;
            warnedAt.Remove(p.PlayerId);
            if (p.Kind == RaidKind.StealUnguardedShip)
            {
                var ship = ShipById(p.ShipId);
                if (ship != null && gs.Ships.TryGet(p.ShipId, out var rec))
                {
                    stolen[p.ShipId] = (p.Captain.Id, ship.Spec.Value);
                    rec.Holder = Owner.OfFaction(Faction.Irmandade);
                    ship.NetworkObject.Despawn(true);
                    GameplayServer.Notify(p.PlayerId, $"{p.Captain.Display} roubou a {rec.Name}! Procura-o no esconderijo dele.");
                }
                return;
            }
            qs.Wallet.TryGetValue(p.PlayerId, out var cash);
            int loss = p.Kind == RaidKind.Tribute ? Mathf.Min(cash, p.Demand) : Mathf.Min(cash, Mathf.RoundToInt(cash * 0.2f));
            qs.Wallet[p.PlayerId] = cash - loss;
            GameplayServer.Notify(p.PlayerId, loss > 0 ? $"{p.Captain.Display} levou {loss} moedas." : $"{p.Captain.Display} não encontrou nada para levar.");
        }

        // when a quest or a fight kills a rival captain, the roster updates and stolen ships come home
        void WatchDeaths(double now)
        {
            var qs = QuestServer.Instance;
            foreach (var f in qs.Facts.OfKind(FactKinds.NpcDead))
            {
                if (f.Seq <= lastFactSeq) continue;
                var c = Rivals.Find(f.Subject);
                if (c == null) continue;
                Rivals.Killed(c.Id, f.CausedBy, now);
                foreach (var kv in new List<KeyValuePair<string, (string captain, ShipSpec spec)>>(stolen))
                    if (kv.Value.captain == c.Id && f.CausedBy != null)
                    {
                        stolen.Remove(kv.Key);
                        GameplayServer.Notify(f.CausedBy, $"Recuperaste a {kv.Value.spec.Name}!");
                        ShipRecovered?.Invoke(f.CausedBy, kv.Value.spec);
                    }
            }
            lastFactSeq = qs.Facts.LastSeq;
        }

        static ShipNet ShipById(string recordId)
        {
            foreach (var s in ShipNet.All) if ("ship:" + s.NetworkObjectId == recordId) return s;
            return null;
        }

        /// <summary>For a future UI button: pay the pending tribute.</summary>
        public bool PayTribute(ulong clientId)
        {
            var qs = QuestServer.Instance;
            string player = GameplayServer.PlayerId(clientId);
            qs.Wallet.TryGetValue(player, out var cash);
            RaidPlan plan = null;
            foreach (var p in Rivals.Pending) if (p.PlayerId == player && p.Kind == RaidKind.Tribute) plan = p;
            if (plan == null || cash < plan.Demand) return false;
            qs.Wallet[player] = cash - Rivals.PayTribute(player, NetworkManager.Singleton.ServerTime.Time);
            return true;
        }
    }
}

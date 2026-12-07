// Thin Unity adapter: runs the faction, crime and ship-theft systems on the server and feeds them
// from the networked world. It watches ShipNet.Pilot instead of changing ShipNet, so it needs no
// edits elsewhere. It creates itself after the scene loads and does nothing unless this process is the server.
using System.Collections.Generic;
using Starfall.Gen;
using Starfall.Net;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay
{
    public sealed class GameplayServer : MonoBehaviour
    {
        public static GameplayServer Instance { get; private set; }

        // [Palpite] how far someone can be and still see a crime, in metres
        public const float ShipWitnessRange = 3000f;
        public const float PirateWitnessRange = 400f;

        public ReputationBook Reputation { get; private set; }
        public CrimeSystem Crimes { get; private set; }
        public ShipRegistry Ships { get; private set; }

        readonly Dictionary<ulong, ulong> lastPilot = new();   // ship NetworkObjectId -> pilot clientId
        readonly Dictionary<ulong, ulong> pendingGrants = new(); // grants made before the seed was known
        string seed;
        double lastTick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.GameplayServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<GameplayServer>();
        }

        void OnEnable() { StarfallGame.StarterShipGranted += GrantShip; }
        void OnDisable() { StarfallGame.StarterShipGranted -= GrantShip; }

        public static string PlayerId(ulong clientId) => "client:" + clientId; // TODO: persistent account id once logins exist
        static string ShipId(ShipNet s) => "ship:" + s.NetworkObjectId;
        string Location => "sys:" + seed;

        // Starts once the universe seed is known; fence prices and transponders depend on it.
        bool EnsureStarted()
        {
            if (Reputation != null) return true;
            var sync = UniverseSync.Instance;
            if (!sync || sync.Seed.Value.Length == 0) return false;
            seed = sync.Seed.Value.ToString();
            Reputation = new ReputationBook();
            Crimes = new CrimeSystem(Reputation);
            Ships = new ShipRegistry(seed);
            Crimes.Reported += OnReported;
            Crimes.Unseen += c => Notify(c.PlayerId, "Ninguém viu nada. O crime fica por tua conta.");
            Reputation.Changed += OnStandingChanged;
            return true;
        }

        /// <summary>
        /// Gives a ship to a player legally (starter ship, purchase, quest reward).
        /// Call on the server right after spawning it, before the player takes the helm.
        /// </summary>
        public void GrantShip(ShipNet ship, ulong clientId)
        {
            if (!EnsureStarted()) { pendingGrants[ship.NetworkObjectId] = clientId; return; }
            var rec = Track(ship);
            rec.Registered = Owner.OfPlayer(PlayerId(clientId));
            rec.Holder = rec.Registered;
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            if (!EnsureStarted()) return;

            double now = nm.ServerTime.Time;
            foreach (var s in ShipNet.All)
            {
                if (!s.IsSpawned) continue;
                ulong id = s.NetworkObjectId, pilot = s.Pilot.Value;
                if (pendingGrants.Remove(id, out var grantee)) GrantShip(s, grantee); else Track(s);
                if (!lastPilot.TryGetValue(id, out var before)) before = ShipNet.NoPilot;
                if (pilot != before && pilot != ShipNet.NoPilot) OnHelmTaken(s, pilot, now);
                lastPilot[id] = pilot;
            }

            Crimes.Tick(now);
            if (now - lastTick >= 1.0) { Reputation.Tick(now, now - lastTick); lastTick = now; }
        }

        ShipRecord Track(ShipNet s)
        {
            string id = ShipId(s);
            if (Ships.TryGet(id, out var rec)) return rec;
            var spec = s.Spec.Value;
            var cls = (ShipClass)spec.Class;
            var faction = (Faction)spec.Faction;
            return Ships.Register(id, cls, SystemGenerator.Classes[cls].Value, Owner.OfFaction(faction),
                                  spec.Name.ToString(), spec.Paint, military: cls == ShipClass.Fragata && faction == Faction.Coroa);
        }

        void OnHelmTaken(ShipNet s, ulong clientId, double now)
        {
            string player = PlayerId(clientId);
            // [Palpite] the law of a system is the Crown until territory control exists
            var res = Ships.Take(ShipId(s), player, TakeMethod.Stealth, Faction.Coroa);
            if (!res.IsTheft) return;
            int witnesses = CountWitnesses(s, clientId);
            Crimes.Commit(res.Crime, player, res.Victim, Location, witnesses, now, res.Ship.ShipId);
            Notify(player, witnesses > 0
                ? $"Roubaste a {res.Ship.Name}! {witnesses} testemunha(s) vão dar o alarme. Foge!"
                : $"Roubaste a {res.Ship.Name} sem ninguém ver.");
        }

        int CountWitnesses(ShipNet stolen, ulong thief)
        {
            int n = 0;
            var at = stolen.transform.position;
            foreach (var o in ShipNet.All)
                if (o != stolen && o.Pilot.Value != thief && (o.transform.position - at).sqrMagnitude < ShipWitnessRange * ShipWitnessRange) n++;
            foreach (var p in PirateNet.All)
                if (p.OwnerClientId != thief && (p.transform.position - at).sqrMagnitude < PirateWitnessRange * PirateWitnessRange) n++;
            return n;
        }

        void OnReported(CrimeEvent c)
        {
            var st = Reputation.Get(c.PlayerId, c.Victim);
            Notify(c.PlayerId, $"A {FactionRules.Get(c.Victim).Label} soube do teu crime. Procurado: {Stars(Reputation, c.PlayerId)}");
            Debug.Log($"[Starfall.Gameplay] {c.Kind} by {c.PlayerId} vs {c.Victim} reported; esteem {st.Esteem:F0}, fame {st.Fame:F0}");
        }

        void OnStandingChanged(string player, Faction f, Standing before, Standing after)
        {
            if (after.Stars > before.Stars && after.Response >= LawResponse.AttackOnSight)
                Notify(player, after.Response switch
                {
                    LawResponse.AttackOnSight => $"Patrulhas da {FactionRules.Get(f).Label} atacam-te à vista.",
                    LawResponse.Hunters => $"A {FactionRules.Get(f).Label} pôs caçadores de recompensas atrás de ti.",
                    _ => $"A {FactionRules.Get(f).Label} fechou os portos e enviou uma frota."
                });
            else if (after.Stars == 0 && before.Stars > 0)
                Notify(player, $"A {FactionRules.Get(f).Label} deixou de te procurar.");
        }

        static string Stars(ReputationBook book, string player)
        {
            int max = 0;
            foreach (var kv in book.All(player)) max = Mathf.Max(max, kv.Value.Stars);
            return new string('★', max) + new string('☆', Standing.MaxWanted - max);
        }

        // Sends a toast to the player's own client (the host included) through PirateNet.ToastRpc.
        internal static void Notify(string player, string msg)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            foreach (var kv in nm.ConnectedClients)
            {
                if (PlayerId(kv.Key) != player) continue;
                var po = kv.Value.PlayerObject;
                if (po && po.TryGetComponent(out PirateNet pirate))
                {
                    // FixedString128Bytes holds 125 UTF-8 bytes; accents and stars take more than one
                    while (System.Text.Encoding.UTF8.GetByteCount(msg) > 125) msg = msg.Substring(0, msg.Length - 1);
                    pirate.ToastRpc(new FixedString128Bytes(msg));
                }
                return;
            }
        }
    }
}

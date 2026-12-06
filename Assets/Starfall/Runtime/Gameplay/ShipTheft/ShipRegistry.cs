// Who legally owns each ship and who actually holds it. A ship whose holder is not its registered
// owner is "hot": patrols recognise its transponder until a pirate shipyard cleans it.
// Plain C#; the Unity adapter feeds it from ShipNet.
using System;
using System.Collections.Generic;
using Starfall.Gen;

namespace Starfall.Gameplay
{
    public enum OwnerKind : byte { Faction, Player }

    [Serializable]
    public struct Owner : IEquatable<Owner>
    {
        public OwnerKind Kind;
        public Faction Faction;   // when Kind == Faction
        public string PlayerId;   // when Kind == Player

        public static Owner OfFaction(Faction f) => new Owner { Kind = OwnerKind.Faction, Faction = f };
        public static Owner OfPlayer(string id) => new Owner { Kind = OwnerKind.Player, PlayerId = id };

        public bool Equals(Owner o) => Kind == o.Kind && (Kind == OwnerKind.Faction ? Faction == o.Faction : PlayerId == o.PlayerId);
        public override bool Equals(object obj) => obj is Owner o && Equals(o);
        public override int GetHashCode() => Kind == OwnerKind.Faction ? (int)Faction : (PlayerId ?? "").GetHashCode();
        public override string ToString() => Kind == OwnerKind.Faction ? "faction:" + Faction : "player:" + PlayerId;
    }

    public enum TakeMethod : byte { Stealth, Boarding, Bought }

    [Serializable]
    public sealed class ShipRecord
    {
        public string ShipId;
        public ShipClass Class;
        public bool Military;          // navy / experimental: theft is a heavier crime
        public int BaseValue;
        public Owner Registered;       // owner on the transponder
        public Owner Holder;           // who controls it now
        public string Transponder;
        public string Name;
        public int Paint;

        public bool Hot => !Registered.Equals(Holder);
    }

    public struct TakeResult
    {
        public bool IsTheft;
        public CrimeKind Crime;
        public Faction Victim;         // faction to blame (for player victims: the law of the system)
        public string VictimPlayer;    // set when the ship belonged to another player
        public ShipRecord Ship;
    }

    public sealed class ShipRegistry
    {
        // [Palpite] tuning
        public const float FenceMin = 0.30f, FenceMax = 0.60f;
        public const float CleanCostShare = 0.15f;
        public const double CleanSeconds = 120;

        readonly Dictionary<string, ShipRecord> ships = new();
        readonly string seed;

        public ShipRegistry(string universeSeed) { seed = universeSeed; }

        public event Action<ShipRecord, TakeResult> Taken;
        public event Action<ShipRecord> Cleaned;

        public IEnumerable<ShipRecord> All => ships.Values;
        public bool TryGet(string id, out ShipRecord r) => ships.TryGetValue(id, out r);

        public ShipRecord Register(string shipId, ShipClass cls, int baseValue, Owner owner, string name, int paint, bool military = false)
        {
            if (ships.TryGetValue(shipId, out var existing)) return existing;
            var r = new ShipRecord
            {
                ShipId = shipId, Class = cls, BaseValue = baseValue, Military = military,
                Registered = owner, Holder = owner, Name = name, Paint = paint,
                Transponder = MakeTransponder(shipId, 0)
            };
            ships[shipId] = r;
            return r;
        }

        public void Unregister(string shipId) => ships.Remove(shipId);

        /// <summary>
        /// A player takes control of a ship (reaches the helm, finishes boarding, or pays the crew).
        /// Returns whether it was a theft and which crime to report. Does not report it: the caller
        /// knows the witnesses and passes the result to CrimeSystem.
        /// </summary>
        public TakeResult Take(string shipId, string playerId, TakeMethod method, Faction lawOfSystem)
        {
            var r = ships[shipId];
            var me = Owner.OfPlayer(playerId);
            var res = new TakeResult { Ship = r };
            if (r.Holder.Equals(me)) return res;      // already mine, e.g. back at the helm

            bool legal = r.Registered.Equals(me) || (method == TakeMethod.Bought && r.Registered.Kind == OwnerKind.Faction && !r.Military);
            res.IsTheft = !legal;
            if (res.IsTheft)
            {
                res.Crime = r.Military ? CrimeKind.StealMilitaryShip : method == TakeMethod.Boarding ? CrimeKind.BoardAndLoot : CrimeKind.StealDockedShip;
                if (r.Holder.Kind == OwnerKind.Faction) res.Victim = r.Holder.Faction;
                else { res.Victim = lawOfSystem; res.VictimPlayer = r.Holder.PlayerId; }
            }
            if (method == TakeMethod.Bought && legal) r.Registered = me;
            r.Holder = me;
            Taken?.Invoke(r, res);
            return res;
        }

        /// <summary>Price a fence pays for a hot ship. Deterministic per ship, 30-60% of value.</summary>
        public int FenceValue(string shipId)
        {
            var r = ships[shipId];
            var rng = Core.Rng.Stream(seed, "fence:" + shipId);
            float share = FenceMin + (FenceMax - FenceMin) * rng.Next();
            if (!r.Hot) share = 0.8f;                 // clean ships sell near full price
            return (int)(r.BaseValue * share);
        }

        public int CleanCost(string shipId) => (int)(ships[shipId].BaseValue * CleanCostShare * (ships[shipId].Military ? 2 : 1));

        /// <summary>Pirate shipyard: new transponder, paint and name. The ship becomes legally the holder's.</summary>
        public void Clean(string shipId, string newName, int newPaint)
        {
            var r = ships[shipId];
            if (!r.Hot) return;
            r.Registered = r.Holder;
            r.Name = newName;
            r.Paint = newPaint;
            r.Transponder = MakeTransponder(shipId, Core.Rng.Hash(newName) | 1u);
            Cleaned?.Invoke(r);
        }

        /// <summary>Sell to a fence: the ship leaves the registry. Returns the money.</summary>
        public int Sell(string shipId, string playerId)
        {
            var r = ships[shipId];
            if (!r.Holder.Equals(Owner.OfPlayer(playerId))) return 0;
            int money = FenceValue(shipId);
            ships.Remove(shipId);
            return money;
        }

        /// <summary>Would a patrol of this faction recognise the ship as stolen when scanning it?</summary>
        public bool RecognisedAsStolen(string shipId, Faction scanner)
        {
            var r = ships[shipId];
            if (!r.Hot) return false;
            if (r.Registered.Kind == OwnerKind.Faction)
                return r.Registered.Faction == scanner || FactionRules.Relation(r.Registered.Faction, scanner) >= 0.5f;
            return FactionRules.Get(scanner).EnforcesLaw;   // stolen from a player: law factions keep a registry
        }

        static string MakeTransponder(string shipId, uint salt)
        {
            uint h = Core.Rng.Hash(shipId + ":" + salt);
            const string abc = "ABCDEFGHJKLMNPRSTUVWXYZ";
            return $"{abc[(int)(h % abc.Length)]}{abc[(int)(h / 23 % abc.Length)]}-{h % 10000:0000}";
        }
    }
}

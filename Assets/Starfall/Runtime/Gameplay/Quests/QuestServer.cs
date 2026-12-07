// Thin Unity adapter for missions. Runs on the server next to GameplayServer: builds the world context from the
// generated star system, offers the story and generated jobs, and turns what happens in the game (arriving at
// a world, stealing a ship, escaping) into quest progress. Players are told through toasts until a quest
// board UI exists; the public methods below are what that UI should call.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gameplay.Galaxy;
using Starfall.Gen;
using Starfall.Net;
using Starfall.World;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Quests
{
    public sealed class QuestServer : MonoBehaviour
    {
        public static QuestServer Instance { get; private set; }

        // [Palpite] tuning
        public const float ArrivalFactor = 1.6f;      // within 1.6 planet radii counts as "arrived"
        public const float EscapeDistance = 8000f;    // metres from where you took a ship

        public WorldContext Context { get; private set; }
        public FactStore Facts { get; private set; }
        public QuestGenerator Generator { get; private set; }
        public QuestBook Book { get; private set; }
        public StoryCampaign Story { get; private set; }
        public GalaxySim Sim { get; private set; }
        public SideStories Side { get; private set; }
        public const int MaxActiveSide = 2;
        /// <summary>A player came near a planet they were not near before (player id, planet index, server time).</summary>
        public event System.Action<string, int, double> Arrived;
        /// <summary>Locations anchored to a planet index (ports, stations, ruins on or around it).</summary>
        public IEnumerable<string> LocationsAt(int planetIndex)
        {
            foreach (var (id, a) in anchors) if (a == planetIndex) yield return id;
        }
        readonly HashSet<string> teased = new();   // "player|chain" rumours already told
        double lastSideCheck;
        public readonly Dictionary<string, int> Wallet = new();

        // location id -> planet index that physically hosts it (ports, stations and nebulae are anchored to a world)
        readonly Dictionary<string, int> anchors = new();
        readonly Dictionary<string, string> lastArrival = new();
        readonly Dictionary<string, Vector3> takenAt = new();
        readonly HashSet<string> welcomed = new();
        readonly Dictionary<string, int> nickWait = new();
        /// <summary>A player is about to be welcomed (player id, pirate). Saved progress is restored here.</summary>
        public static event System.Action<string, PirateNet> PlayerJoining;
        /// <summary>The world was just created (facts exist, galaxy sim exists). Saved world state is restored here.</summary>
        public static event System.Action<QuestServer> WorldCreated;
        /// <summary>Facts store created, before the galaxy sim reads it. Saved facts are imported here.</summary>
        public static event System.Action<QuestServer, FactStore> FactsCreated;
        double lastTick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.QuestServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<QuestServer>();
        }

        bool EnsureStarted()
        {
            if (Book != null) return true;
            var gs = GameplayServer.Instance;
            var u = Universe.Instance;
            if (!gs || gs.Reputation == null || !u || !u.Ready || u.Sys == null) return false;

            Context = BuildContext(u.Sys);
            Facts = new FactStore();
            FactsCreated?.Invoke(this, Facts);
            Generator = new QuestGenerator(Context, Facts);
            Book = new QuestBook(gs.Reputation, Facts);
            Story = new StoryCampaign(Context);
            Side = new SideStories(Context);
            Sim = new GalaxySim(Context, Facts);
            Sim.Event += OnGalaxyEvent;
            WorldCreated?.Invoke(this);

            Book.StepCompleted += (p, q, s) =>
            {
                var next = q.Current;
                GameplayServer.Notify(p, next == null ? $"✓ {q.Title}" : $"✓ {Short(s)} · Próximo: {Short(next)}");
            };
            Book.AwaitingChoice += (p, q) => GameplayServer.Notify(p, $"{q.Title}: chegou a hora de decidir.");
            Book.Finished += OnFinished;
            Book.Rewarded += OnRewarded;
            gs.Ships.Taken += OnShipTaken;
            return true;
        }

        WorldContext BuildContext(StarSystem sys)
        {
            var ctx = new WorldContext { UniverseSeed = sys.Seed, SystemName = sys.Name };
            var r = Rng.Stream(sys.Seed, "quest-world");
            foreach (var pl in sys.Planets)
            {
                int danger = System.Array.IndexOf(new[] { "pacífico", "moderado", "perigoso", "mortal" }, pl.Danger);
                var loc = new Location { Id = "planet:" + pl.Index, Name = pl.Name, Kind = LocationKind.Planet, Danger = Mathf.Max(0, danger),
                                         Controller = pl.Index == sys.HomePlanet ? Faction.Livre : r.Pick(new[] { Faction.Coroa, Faction.Companhia, Faction.Livre, Faction.Irmandade }) };
                ctx.Locations.Add(loc); anchors[loc.Id] = pl.Index;
                if (danger >= 2) Add(ctx, "ruin:" + pl.Index, "Ruínas de " + pl.Name, LocationKind.Ruin, Faction.Livre, danger, pl.Index);
            }
            // [Palpite] ports, stations, belt and nebula are anchored to worlds until they exist as real places in the scene
            int home = sys.HomePlanet, n = sys.Planets.Count;
            Add(ctx, "port:0", "Porto Flutuante de " + TextForge.Word(r), LocationKind.FloatingPort, Faction.Irmandade, 1, home);
            Add(ctx, "station:0", "Estação " + TextForge.Word(r), LocationKind.Station, Faction.Companhia, 1, (home + 1) % n);
            Add(ctx, "station:1", "Fortaleza " + TextForge.Word(r), LocationKind.Station, Faction.Coroa, 2, (home + n - 1) % n);
            Add(ctx, "belt:0", "Cintura de " + sys.Name, LocationKind.AsteroidBelt, Faction.Livre, 1, n - 1);
            Add(ctx, "nebula:0", "Nebulosa " + TextForge.Word(r), LocationKind.Nebula, Faction.Livre, 2, n - 1);
            return ctx;
        }

        void Add(WorldContext ctx, string id, string name, LocationKind kind, Faction f, int danger, int anchor)
        {
            ctx.Locations.Add(new Location { Id = id, Name = name, Kind = kind, Controller = f, Danger = danger });
            anchors[id] = anchor;
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            if (!EnsureStarted()) return;
            double now = nm.ServerTime.Time;
            if (now - lastTick < 1.0) return;
            lastTick = now;

            int epoch = (int)(now / ReputationBook.SecondsPerGameDay);
            Sim.AdvanceTo(now);
            bool sideCheck = now - lastSideCheck > 30;
            if (sideCheck) lastSideCheck = now;
            Book.ExpireOffers(now);
            foreach (var pirate in PirateNet.All)
            {
                if (!pirate.IsSpawned) continue;
                string player = GameplayServer.PlayerId(pirate.OwnerClientId);
                if (!welcomed.Contains(player))
                {
                    // wait a few seconds for the nickname so a saved captain gets their progress back first
                    nickWait.TryGetValue(player, out int waited);
                    if (string.IsNullOrEmpty(pirate.NickName) && waited < 5) { nickWait[player] = waited + 1; continue; }
                    welcomed.Add(player);
                    PlayerJoining?.Invoke(player, pirate);
                    Welcome(player, now, epoch);
                }
                TrackArrival(player, pirate.transform.position, now);
                if (sideCheck) OfferSideStories(player);
                TrackEscape(player, pirate, now);
            }
        }

        // ---------- public API for UI and other systems ----------

        /// <summary>The job board for a player: story quests they can start, then generated jobs.</summary>
        public List<Quest> Board(ulong clientId)
        {
            string player = GameplayServer.PlayerId(clientId);
            var j = Book.Journal(player);
            double now = NetworkManager.Singleton.ServerTime.Time;
            int epoch = (int)(now / ReputationBook.SecondsPerGameDay);
            if (j.BoardEpoch != epoch)
            {
                j.Board = Generator.Offer(player, j.Recent, now, epoch);
                j.BoardEpoch = epoch;
            }
            var list = Story.Available(j);
            list.AddRange(j.Board.FindAll(q => q.State == QuestState.Offered && q.ParentId == null));
            return list;
        }

        public bool Accept(ulong clientId, string questId)
        {
            string player = GameplayServer.PlayerId(clientId);
            var q = Board(clientId).Find(x => x.Id == questId);
            if (q == null || !Book.Accept(player, q, Book.Journal(player).Board)) return false;
            GameplayServer.Notify(player, $"Nova missão: {q.Title}");
            return true;
        }

        public bool Choose(ulong clientId, string questId, string outcomeId) =>
            Book.Resolve(GameplayServer.PlayerId(clientId), questId, outcomeId, NetworkManager.Singleton.ServerTime.Time);

        /// <summary>Other systems report gameplay here: combat calls Defeat, boarding calls Board, loot calls Retrieve, NPC dialogue calls Talk.</summary>
        public void Report(ulong clientId, ObjectiveKind kind, string targetId = null, string locationId = null, int amount = 1)
        {
            if (Book == null) return;
            Book.Notify(GameplayServer.PlayerId(clientId), kind, targetId, locationId, amount, NetworkManager.Singleton.ServerTime.Time);
        }

        public SideContext SideContextFor(string player)
        {
            var st = GameplayServer.Instance.Reputation.All(player);
            float fame = 0; foreach (var kv in st) fame = Mathf.Max(fame, kv.Value.Fame);
            return new SideContext { Fame = fame, Standing = st };
        }

        // ---------- internals ----------

        // side stories unlock as the player grows; until a quest board exists, the next one starts by itself
        void OfferSideStories(string player)
        {
            var j = Book.Journal(player);
            int activeSide = j.Active.FindAll(q => q.Id.StartsWith("side:")).Count;
            foreach (var q in Side.Available(j, SideContextFor(player)))
            {
                var chain = Side.ChainOf(q.Id);
                if (chain != null && teased.Add(player + "|" + chain.Id)) GameplayServer.Notify(player, "Rumor: " + chain.Teaser);
                if (activeSide >= MaxActiveSide) continue;
                if (Book.Accept(player, q)) { activeSide++; GameplayServer.Notify(player, $"Nova história: {q.Title}"); }
            }
        }

        void Welcome(string player, double now, int epoch)
        {
            var j = Book.Journal(player);
            // until there is a quest board UI, start the story and the most pressing job automatically
            foreach (var q in Story.Available(j)) Book.Accept(player, q);
            // [Palpite] the game has no lifeboat scene yet: the prologue's escape is granted on spawn
            Book.Notify(player, ObjectiveKind.Escape, "lifeboat", null, 1, now);
            j.Board = Generator.Offer(player, j.Recent, now, epoch);
            j.BoardEpoch = epoch;
            var first = j.Board.Find(q => q.ParentId == null);
            if (first != null) Book.Accept(player, first, j.Board);
            var story = j.Active.Find(q => q.Story);
            GameplayServer.Notify(player, story != null ? $"{story.Title} · {Short(story.Current)}" : "Bem-vindo, pirata.");
        }

        void TrackArrival(string player, Vector3 pos, double now)
        {
            var u = Universe.Instance;
            var b = u.Nearest(pos, out float surf);
            if (b == null || b.Planet == null || surf > b.Radius * (ArrivalFactor - 1f)) return;
            string planetId = "planet:" + b.Planet.Index;
            if (lastArrival.TryGetValue(player, out var last) && last == planetId) return;
            lastArrival[player] = planetId;
            Arrived?.Invoke(player, b.Planet.Index, now);
            foreach (var (locId, anchor) in anchors)
                if (anchor == b.Planet.Index) Book.Notify(player, ObjectiveKind.GoTo, null, locId, 1, now);
        }

        void TrackEscape(string player, PirateNet pirate, double now)
        {
            if (!takenAt.TryGetValue(player, out var from)) return;
            if ((pirate.transform.position - from).sqrMagnitude < EscapeDistance * EscapeDistance) return;
            takenAt.Remove(player);
            Book.Notify(player, ObjectiveKind.Escape, null, null, 1, now);
        }

        void OnShipTaken(ShipRecord ship, TakeResult res)
        {
            if (ship.Holder.Kind != OwnerKind.Player || !res.IsTheft) return;
            string player = ship.Holder.PlayerId;
            double now = NetworkManager.Singleton.ServerTime.Time;
            string where = lastArrival.TryGetValue(player, out var l) ? l : null;
            foreach (var p in PirateNet.All)
                if (GameplayServer.PlayerId(p.OwnerClientId) == player) takenAt[player] = p.transform.position;
            Facts.Add(FactKinds.ShipStolen, where ?? "space", now, player, res.Victim.ToString());
            Book.Notify(player, ObjectiveKind.StealShip, null, where, 1, now);
        }

        void OnFinished(string player, Quest q, Outcome o)
        {
            GameplayServer.Notify(player, o.Text);
            // the story moves on by itself
            foreach (var next in Story.Available(Book.Journal(player)))
                if (Book.Accept(player, next)) GameplayServer.Notify(player, $"Nova missão: {next.Title}");
            OfferSideStories(player);
        }

        void OnRewarded(string player, Quest q, Effect e)
        {
            if (e.Kind == EffectKind.Money && e.Amount > 0)
            {
                Wallet.TryGetValue(player, out var cash);
                Wallet[player] = cash + (int)e.Amount;
            }
            if (e.Kind == EffectKind.ShipReward && e.Value != null)
            {
                var parts = e.Value.Split('|');
                var cls = parts.Length > 0 && System.Enum.TryParse(parts[0], out ShipClass c) ? c : ShipClass.Corveta;
                var spec = new ShipSpec { Class = (byte)cls, Faction = (byte)Faction.Irmandade, Paint = (int)Rng.Hash(e.Key ?? "ship"), Name = new Unity.Collections.FixedString32Bytes(parts.Length > 1 ? parts[1] : "Prémio") };
                Rivals.RivalServer.GiveShip(player, spec);
            }
            // items are handed to the loot system once it exists
            Debug.Log($"[Starfall.Quests] {player} rewarded {e.Kind} {e.Key} {e.Amount} for {q.Id}");
        }

        // big galaxy news reaches every pirate, the rest stays in the rumour mill
        void OnGalaxyEvent(WorldFact f)
        {
            string msg = null;
            switch (f.Kind)
            {
                case SimFacts.TerritoryChanged:
                {
                    var loc = Context.Find(f.Subject);
                    var parts = f.Data.Split('>');
                    if (loc != null && parts.Length == 2 && System.Enum.TryParse(parts[1], out Faction to))
                        msg = $"Notícias: {loc.Name} caiu nas mãos da {FactionRules.Get(to).Label}.";
                    break;
                }
                case SimFacts.War:
                {
                    var p = f.Subject.Split('>');
                    if (p.Length == 2 && System.Enum.TryParse(p[0], out Faction a) && System.Enum.TryParse(p[1], out Faction b))
                        msg = $"Guerra! {FactionRules.Get(a).Label} e {FactionRules.Get(b).Label} estão em guerra.";
                    break;
                }
                case SimFacts.Peace:
                {
                    var p = f.Subject.Split('>');
                    if (p.Length == 2 && System.Enum.TryParse(p[0], out Faction a) && System.Enum.TryParse(p[1], out Faction b))
                        msg = $"Tréguas entre {FactionRules.Get(a).Label} e {FactionRules.Get(b).Label}.";
                    break;
                }
            }
            if (msg == null) return;
            foreach (var p in PirateNet.All) if (p.IsSpawned) GameplayServer.Notify(GameplayServer.PlayerId(p.OwnerClientId), msg);
        }

        static string Short(QuestStep s) => s == null || s.Options.Count == 0 ? "" : s.Options[0].Text;
    }
}

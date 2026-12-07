// Keeps a universe's progress between sessions on the machine that hosts it: world facts, the galaxy
// simulation, and for every captain (by nickname) the quests done, story and side quests in progress with their
// step progress, standing with each faction and the crew. Generated jobs are not kept; they are offered anew.
// Inventory and money are already saved by each player's own client. Saves every minute and when the server
// stops, to persistentDataPath/starfall-save-<seed>.json.
using System;
using System.Collections.Generic;
using System.IO;
using Starfall.Gameplay.Crews;
using Starfall.Gameplay.Galaxy;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using Starfall.Net;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Persistence
{
    [Serializable] public sealed class StandingSave { public Faction Faction; public Standing Standing; }
    [Serializable] public sealed class ActiveSave { public string Id; public List<bool> StepDone = new(); public List<int> Progress = new(); }

    [Serializable]
    public sealed class PlayerSave
    {
        public string Nick;
        public List<string> Completed = new();
        public List<ActiveSave> Active = new();
        public List<StandingSave> Standing = new();
        public List<CrewMember> Crew = new();
        public Progression.CaptainSheet Captain;
        public Shipyard.YardSheet Yard;
        public Hideouts.HideoutSheet Hideout;
    }

    [Serializable]
    public sealed class WorldSave
    {
        public int Version = 1;
        public string Seed;
        public string SavedAtUtc;
        public double GameTime;           // server time when saved; facts are stored relative to it
        public List<WorldFact> Facts = new();
        public GalaxySim.Snapshot Galaxy;
        public List<PlayerSave> Players = new();
    }

    public sealed class SaveServer : MonoBehaviour
    {
        public static SaveServer Instance { get; private set; }
        public const double SaveEvery = 60;

        WorldSave loaded;                                        // what was on disk at start
        readonly Dictionary<string, PlayerSave> players = new(); // by nickname, including captains who are offline
        readonly Dictionary<string, string> nickOf = new();      // player id -> nickname
        double lastSave, lastNow;
        string path;
        NetworkManager hookedNm;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.SaveServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<SaveServer>();
        }

        void Awake()
        {
            QuestServer.FactsCreated += OnFactsCreated;
            QuestServer.WorldCreated += OnWorldCreated;
            QuestServer.PlayerJoining += OnPlayerJoining;
        }

        void OnDestroy()
        {
            QuestServer.FactsCreated -= OnFactsCreated;
            QuestServer.WorldCreated -= OnWorldCreated;
            QuestServer.PlayerJoining -= OnPlayerJoining;
        }

        static string PathFor(string seed)
        {
            var safe = string.Concat((seed ?? "x").Split(Path.GetInvalidFileNameChars()));
            return Path.Combine(Application.persistentDataPath, $"starfall-save-{safe}.json");
        }

        // ---------- load ----------

        void OnFactsCreated(QuestServer qs, FactStore facts)
        {
            path = PathFor(qs.Context.UniverseSeed);
            players.Clear(); nickOf.Clear(); loaded = null;
            try
            {
                if (!File.Exists(path)) return;
                loaded = JsonUtility.FromJson<WorldSave>(File.ReadAllText(path));
            }
            catch (Exception e) { Debug.LogWarning($"[Starfall.Save] could not read {path}: {e.Message}"); loaded = null; }
            if (loaded == null) return;
            // facts keep their order; times move so that the save moment is "now" of the new session
            double now = NetworkManager.Singleton ? NetworkManager.Singleton.ServerTime.Time : 0;
            foreach (var f in loaded.Facts) f.At = f.At - loaded.GameTime + now;
            facts.Import(loaded.Facts);
            foreach (var p in loaded.Players) if (!string.IsNullOrEmpty(p.Nick)) players[p.Nick] = p;
            Debug.Log($"[Starfall.Save] loaded {loaded.Facts.Count} facts and {players.Count} captains from {path}");
        }

        void OnWorldCreated(QuestServer qs)
        {
            if (loaded == null || loaded.Galaxy.Factions == null) return;
            var g = loaded.Galaxy;
            double now = NetworkManager.Singleton ? NetworkManager.Singleton.ServerTime.Time : 0;
            g.Step = (long)(now / GalaxySim.StepSeconds);   // the clock restarts with the server
            qs.Sim.Import(g);
        }

        void OnPlayerJoining(string player, PirateNet pirate)
        {
            string nick = pirate.NickName;
            if (string.IsNullOrEmpty(nick)) return;
            nickOf[player] = nick;
            if (!players.TryGetValue(nick, out var save)) return;
            var qs = QuestServer.Instance;
            var j = qs.Book.Journal(player);
            foreach (var id in save.Completed) j.Completed.Add(id);
            foreach (var a in save.Active)
            {
                var q = Template(qs, a.Id);
                if (q == null || j.Completed.Contains(a.Id) || !qs.Book.Accept(player, q)) continue;
                int k = 0;
                for (int s = 0; s < q.Steps.Count; s++)
                {
                    if (s < a.StepDone.Count) q.Steps[s].Done = a.StepDone[s];
                    foreach (var o in q.Steps[s].Options) { if (k < a.Progress.Count) o.Progress = a.Progress[k]; k++; }
                }
            }
            var rep = GameplayServer.Instance.Reputation;
            var entries = new List<ReputationBook.Entry>();
            foreach (var st in save.Standing)
            {
                var s = st.Standing; s.LastCrimeAt = 0;
                entries.Add(new ReputationBook.Entry { PlayerId = player, Faction = st.Faction, Standing = s });
            }
            rep.Import(entries);
            if (CrewServer.Instance && save.Crew.Count > 0)
            {
                var roster = CrewServer.Instance.Of(player);
                roster.Members.Clear();
                foreach (var m in save.Crew) m.JoinedAt = Math.Min(m.JoinedAt, 0);   // server time restarts with each session
                roster.Members.AddRange(save.Crew);
                roster.LastPaidDay = -1;
            }
            if (save.Captain != null && Progression.CaptainServer.Instance) Progression.CaptainServer.Instance.Sheets[player] = save.Captain;
            if (save.Hideout != null && save.Hideout.Owned && Hideouts.HideoutServer.Instance)
            {
                save.Hideout.LastCollectDay = -1; save.Hideout.LastRestDay = -1;   // game days restart with the server clock
                Hideouts.HideoutServer.Instance.Sheets[player] = save.Hideout;
            }
            if (save.Yard != null && Shipyard.ShipyardServer.Instance) Shipyard.ShipyardServer.Instance.Sheets[player] = save.Yard;
            GameplayServer.Notify(player, $"Bem-vindo de volta, {nick}. {save.Completed.Count} missões no diário.");
        }

        static Quest Template(QuestServer qs, string id)
        {
            if (id.StartsWith("story:"))
                foreach (var t in qs.Story.All) if (t.Id == id) return StoryCampaign.Copy(t);
            if (id.StartsWith("side:"))
            {
                var chain = qs.Side.ChainOf(id);
                var t = chain?.Quests.Find(x => x.Id == id);
                if (t != null) return StoryCampaign.Copy(t);
            }
            if (id.StartsWith("rank:") && Ranks.RankServer.Instance) return Ranks.RankServer.Instance.Template(id);
            if (id.StartsWith(Wars.WarRules.Prefix) && Wars.WarServer.Instance) return Wars.WarServer.Instance.Template(id);
            if (id.StartsWith(BondRules.Prefix) && CrewServer.Instance) return CrewServer.Instance.BondTemplate(id);
            if (id.StartsWith(Treasure.MapRules.Prefix) && Treasure.MapServer.Instance) return Treasure.MapServer.Instance.Template(id);
            return null;
        }

        // ---------- save ----------

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null || path == null) return;
            double now = nm.ServerTime.Time;
            lastNow = now;
            if (hookedNm != nm) { hookedNm = nm; nm.OnServerStopped += _ => Save(); }   // also save when the host leaves
            if (now - lastSave < SaveEvery) return;
            lastSave = now;
            Save();
        }

        void OnApplicationQuit() => Save();

        public void Save()
        {
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null || path == null || GameplayServer.Instance == null || GameplayServer.Instance.Reputation == null) return;
            double now = lastNow;
            foreach (var (player, nick) in nickOf) players[nick] = Capture(qs, player, nick);
            var w = new WorldSave { Seed = qs.Context.UniverseSeed, SavedAtUtc = DateTime.UtcNow.ToString("o"), GameTime = now, Galaxy = qs.Sim.Export() };
            foreach (var f in qs.Facts.All)
                if (!Personal(f)) w.Facts.Add(f);
            w.Players.AddRange(players.Values);
            try
            {
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(w));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception e) { Debug.LogWarning($"[Starfall.Save] could not write {path}: {e.Message}"); }
        }

        // facts about a session's player ids would point at someone else next time
        static bool Personal(WorldFact f) =>
            (f.Subject != null && f.Subject.StartsWith("client:")) || (f.Kind != null && f.Kind.StartsWith("rival."));

        static PlayerSave Capture(QuestServer qs, string player, string nick)
        {
            var j = qs.Book.Journal(player);
            var p = new PlayerSave { Nick = nick };
            p.Completed.AddRange(j.Completed);
            foreach (var q in j.Active)
            {
                if (!q.Id.StartsWith("story:") && !q.Id.StartsWith("side:") && !q.Id.StartsWith("rank:") && !q.Id.StartsWith(Treasure.MapRules.Prefix) && !q.Id.StartsWith(BondRules.Prefix) && !q.Id.StartsWith(Wars.WarRules.Prefix)) continue;
                var a = new ActiveSave { Id = q.Id };
                foreach (var s in q.Steps) { a.StepDone.Add(s.Done); foreach (var o in s.Options) a.Progress.Add(o.Progress); }
                p.Active.Add(a);
            }
            foreach (var (f, s) in GameplayServer.Instance.Reputation.All(player)) p.Standing.Add(new StandingSave { Faction = f, Standing = s });
            if (CrewServer.Instance) p.Crew.AddRange(CrewServer.Instance.Of(player).Members);
            if (Progression.CaptainServer.Instance) p.Captain = Progression.CaptainServer.Instance.Of(player);
            if (Hideouts.HideoutServer.Instance) p.Hideout = Hideouts.HideoutServer.Instance.Of(player);
            if (Shipyard.ShipyardServer.Instance) p.Yard = Shipyard.ShipyardServer.Instance.Of(player);
            return p;
        }
    }
}

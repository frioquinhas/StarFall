// Server adapter for war contracts: listens to the living galaxy, posts both sides' letters of marque while a
// war lasts, withdraws them at peace, and lets the logbook show and accept them on the job board.
using System.Collections.Generic;
using Starfall.Gameplay.Galaxy;
using Starfall.Gameplay.Quests;
using Starfall.Gen;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Wars
{
    public sealed class WarServer : MonoBehaviour
    {
        public static WarServer Instance { get; private set; }
        public WarForge Forge { get; private set; }
        readonly List<Quest> posted = new();   // templates on every board while their war lasts
        bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.WarServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<WarServer>();
        }

        void Update()
        {
            if (hooked) return;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening) return;
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null || qs.Context == null || qs.Sim == null) return;
            Forge ??= new WarForge(qs.Context);
            qs.Sim.Event += OnGalaxyEvent;
            hooked = true;
        }

        public Quest Template(string id)
        {
            var qs = QuestServer.Instance;
            if (Forge == null && qs && qs.Context != null) Forge = new WarForge(qs.Context);
            return Forge != null ? Forge.Build(id) : null;
        }

        void OnGalaxyEvent(WorldFact f)
        {
            if (f.Kind != SimFacts.War && f.Kind != SimFacts.Peace) return;
            var p = f.Subject.Split('>');
            if (p.Length != 2 || !System.Enum.TryParse(p[0], out Faction a) || !System.Enum.TryParse(p[1], out Faction b)) return;
            posted.RemoveAll(q => WarRules.TryParse(q.Id, out var e1, out var e2, out _) && ((e1 == a && e2 == b) || (e1 == b && e2 == a)));
            if (f.Kind == SimFacts.Peace) return;
            foreach (var (emp, foe) in new[] { (a, b), (b, a) })
            {
                var q = Forge.Build(WarRules.Id(emp, foe, (int)(f.Seq & 0x7fffffff)));
                if (q != null) posted.Add(q);
            }
            foreach (var pirate in Starfall.Net.PirateNet.All)
                if (pirate.IsSpawned) GameplayServer.Notify(GameplayServer.PlayerId(pirate.OwnerClientId), "Cartas de corso no quadro: os dois lados pagam a quem lutar por eles (L).");
        }

        /// <summary>Contracts this player can still take (not active, not done).</summary>
        public List<Quest> Offers(string player)
        {
            var res = new List<Quest>();
            var qs = QuestServer.Instance;
            if (!qs || qs.Book == null) return res;
            var j = qs.Book.Journal(player);
            bool busy = j.Active.Exists(q => q.Id.StartsWith(WarRules.Prefix));
            if (busy) return res;
            foreach (var q in posted) if (!j.Completed.Contains(q.Id)) res.Add(q);
            return res;
        }

        public bool Accept(ulong clientId, string id)
        {
            string player = GameplayServer.PlayerId(clientId);
            if (!Offers(player).Exists(q => q.Id == id)) return false;
            var q = Forge.Build(id);   // a fresh copy for this player
            var qs = QuestServer.Instance;
            if (q == null || !qs.Book.Accept(player, q)) return false;
            GameplayServer.Notify(player, $"Assinaste: {q.Title}");
            return true;
        }
    }
}

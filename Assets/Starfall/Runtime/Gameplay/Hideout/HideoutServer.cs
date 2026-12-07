// Server adapter for hideouts: sells and grows them through the logbook and pays out on coming home.
using System.Collections.Generic;
using Starfall.Gameplay.Crews;
using Starfall.Gameplay.Quests;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Hideouts
{
    public sealed class HideoutServer : MonoBehaviour
    {
        public static HideoutServer Instance { get; private set; }
        public readonly Dictionary<string, HideoutSheet> Sheets = new();
        bool hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.HideoutServer");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<HideoutServer>();
        }

        public HideoutSheet Of(string player)
        {
            if (!Sheets.TryGetValue(player, out var s)) Sheets[player] = s = new HideoutSheet();
            return s;
        }

        static int Today() => (int)(NetworkManager.Singleton.ServerTime.Time / ReputationBook.SecondsPerGameDay);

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

        public bool Build(ulong clientId, string portId, Starfall.Gen.Faction controller)
        {
            var qs = QuestServer.Instance;
            string player = GameplayServer.PlayerId(clientId);
            var s = Of(player);
            qs.Wallet.TryGetValue(player, out int cash);
            var why = HideoutRules.TryBuild(s, portId, controller, cash, Today(), out int price);
            switch (why)
            {
                case HideoutRules.Refusal.None:
                    qs.Wallet[player] = cash - price;
                    GameplayServer.Notify(player, $"{HideoutRules.Name(s.Level)} em {qs.Context.Find(portId)?.Name}! -{price} moedas. Volta cá para descansar e recolher o tributo.");
                    return true;
                case HideoutRules.Refusal.WrongPort: GameplayServer.Notify(player, "Aqui a lei vê tudo. Esconderijos só em portos livres ou da Irmandade."); break;
                case HideoutRules.Refusal.OtherPort: GameplayServer.Notify(player, $"O teu esconderijo é em {qs.Context.Find(s.LocationId)?.Name}."); break;
                case HideoutRules.Refusal.Maxed: GameplayServer.Notify(player, "A tua fortaleza já é a maior dos mares estelares."); break;
                case HideoutRules.Refusal.NoMoney: GameplayServer.Notify(player, $"Faltam {price - cash} moedas."); break;
            }
            return false;
        }

        void OnArrived(string player, int planet, double now)
        {
            var s = Of(player);
            if (!s.Owned) return;
            var qs = QuestServer.Instance;
            bool home = false;
            foreach (var id in qs.LocationsAt(planet)) if (id == s.LocationId) { home = true; break; }
            if (!home) return;
            int today = Today();
            int tribute = HideoutRules.Collect(s, today);
            if (tribute > 0)
            {
                qs.Wallet.TryGetValue(player, out int w);
                qs.Wallet[player] = w + tribute;
                GameplayServer.Notify(player, $"Os contrabandistas do esconderijo guardaram-te {tribute} moedas.");
            }
            if (!HideoutRules.Rest(s, today)) return;
            if (CrewServer.Instance)
            {
                var roster = CrewServer.Instance.Of(player);
                foreach (var m in roster.Members) m.Loyalty = Mathf.Min(100f, m.Loyalty + HideoutRules.LoyaltyOnRest(s.Level));
            }
            var rep = GameplayServer.Instance ? GameplayServer.Instance.Reputation : null;
            bool shed = false;
            if (rep != null)
            {
                var wanted = new List<(Starfall.Gen.Faction f, float w)>();
                foreach (var (f, st) in rep.All(player)) if (st.Wanted > 0) wanted.Add((f, st.Wanted));   // copy: LowerWanted writes the row
                foreach (var (f, w) in wanted) { rep.LowerWanted(player, f, Mathf.Max(0, w - HideoutRules.StarsShed(s.Level))); shed = true; }
            }
            GameplayServer.Notify(player, shed ? "Em casa. A tripulação descansa e a tua cara desaparece dos cartazes por uns tempos." : "Em casa. A tripulação descansa.");
        }
    }
}

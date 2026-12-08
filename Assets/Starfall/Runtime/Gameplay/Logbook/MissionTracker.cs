// Mission readout for the HUD ("Missão atual" in Pedro's concept frames): every 2 s the server sends each player the
// title and current objective of their tracked quest (story first, then the oldest side job) with an NGO named
// message; the client hands it to Hud.Mission. No NetworkObject needed.
using Starfall.Gameplay.Quests;
using Starfall.UI;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Screens
{
    public sealed class MissionTracker : MonoBehaviour
    {
        const string Msg = "sf.track";
        static MissionTracker instance;
        CustomMessagingManager registeredOn;
        float next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance) return;
            var go = new GameObject("Starfall.MissionTracker"); DontDestroyOnLoad(go);
            instance = go.AddComponent<MissionTracker>();
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) { registeredOn = null; Hud.SetMission(null, null); return; }
            if (nm.CustomMessagingManager != null && registeredOn != nm.CustomMessagingManager)
            {
                registeredOn = nm.CustomMessagingManager;
                if (nm.IsClient && !nm.IsServer)
                    nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, (sender, reader) => { reader.ReadValueSafe(out string v); Apply(v); });
            }
            if (!nm.IsServer || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 2f;
            var qs = QuestServer.Instance; if (qs == null || qs.Book == null) return;
            foreach (var id in nm.ConnectedClientsIds)
            {
                string v = Describe(qs, id);
                if (id == nm.LocalClientId) { Apply(v); continue; }
                using var w = new FastBufferWriter(256, Allocator.Temp, 2048);
                w.WriteValueSafe(v);
                nm.CustomMessagingManager.SendNamedMessage(Msg, id, w, NetworkDelivery.Reliable);
            }
        }

        static string Describe(QuestServer qs, ulong clientId)
        {
            var j = qs.Book.Journal(GameplayServer.PlayerId(clientId));
            if (j == null || j.Active.Count == 0) return "";
            Quest pick = null;
            foreach (var q in j.Active) if (q.Story) { pick = q; break; }
            pick ??= j.Active[0];
            string obj = "";
            var step = pick.Current;
            if (step != null) foreach (var o in step.Options) if (!o.Done) { obj = o.Text + (o.Count > 1 ? $" ({o.Progress}/{o.Count})" : ""); break; }
            return pick.Title + "\u001f" + obj;
        }

        static void Apply(string v)
        {
            if (string.IsNullOrEmpty(v)) { Hud.SetMission(null, null); return; }
            var p = v.Split('\u001f');
            Hud.SetMission(p[0], p.Length > 1 ? p[1] : "");
        }
    }
}

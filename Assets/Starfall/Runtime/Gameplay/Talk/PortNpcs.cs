// Port NPCs you can talk to: the Meshy characters AiTraffic stands on the quay (captains, dockers, the alien
// trader, the robot) get a name and a voice. Walk up to one and press F: the server writes a line from the
// generated dialogue (TalkServer.Bark, coloured by your standing with the NPC's faction) and, now and then, a
// rumour from the tavern mill. Client and server talk over NGO named messages, so no NetworkObject is needed.
using System.Collections.Generic;
using Starfall.Gen;
using Starfall.Net;
using Starfall.UI;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Gameplay.Speech
{
    public sealed class PortNpcs : MonoBehaviour
    {
        const string Ask = "sf.talk", Answer = "sf.talkr";
        public const float Reach = 3.2f;

        sealed class Role { public string Name; public Faction Faction; public Situation Situation; public float RumourChance; }
        static readonly Dictionary<string, Role> Roles = new()
        {
            ["MESHY_Capitao"] = new Role { Name = "Capitã Brisa Salgada", Faction = Faction.Irmandade, Situation = Situation.Greeting, RumourChance = .6f },
            ["MESHY_Capitao2"] = new Role { Name = "Capitão Amaro Tormenta", Faction = Faction.Irmandade, Situation = Situation.Greeting, RumourChance = .6f },
            ["MESHY_Heroina"] = new Role { Name = "Navegadora Lis Estrelada", Faction = Faction.Livre, Situation = Situation.Greeting, RumourChance = .5f },
            ["MESHY_Bruto"] = new Role { Name = "Grumete Brutamontes", Faction = Faction.Irmandade, Situation = Situation.Threatened, RumourChance = .2f },
            ["MESHY_Alien"] = new Role { Name = "Mercador Quel'ith", Faction = Faction.Companhia, Situation = Situation.Trade, RumourChance = .4f },
            ["MESHY_Robo"] = new Role { Name = "Robô do cais R-7", Faction = Faction.Companhia, Situation = Situation.Greeting, RumourChance = .3f },
            ["MESHY_Estivador"] = new Role { Name = "Estivador", Faction = Faction.Livre, Situation = Situation.Greeting, RumourChance = .5f },
            ["AI_Capitao"] = new Role { Name = "Capitã Brisa Salgada", Faction = Faction.Irmandade, Situation = Situation.Greeting, RumourChance = .6f },
            ["AI_Heroi"] = new Role { Name = "Capitão Amaro Tormenta", Faction = Faction.Irmandade, Situation = Situation.Greeting, RumourChance = .6f },
            ["AI_Heroina"] = new Role { Name = "Navegadora Lis Estrelada", Faction = Faction.Livre, Situation = Situation.Greeting, RumourChance = .5f },
            ["AI_Bruto"] = new Role { Name = "Grumete Brutamontes", Faction = Faction.Irmandade, Situation = Situation.Threatened, RumourChance = .2f },
            ["AI_Alien"] = new Role { Name = "Mercador Quel'ith", Faction = Faction.Companhia, Situation = Situation.Trade, RumourChance = .4f },
            ["AI_Robo"] = new Role { Name = "Robô do cais R-7", Faction = Faction.Companhia, Situation = Situation.Greeting, RumourChance = .3f },
        };

        static PortNpcs instance;
        /// <summary>"F — falar com X" when an NPC is in reach and nothing else claims F (HUD shows it).</summary>
        public static string Prompt { get; private set; }

        readonly List<(Transform t, string id, int seed)> npcs = new();
        // the bazaar stall (concept frame g3): a Meshy trading counter with a holographic globe, on the plaza by the
        // traders; F at the counter sells your loot
        Transform bazaar, counter, globe; Starfall.World.Universe bazaarFor;
        public static readonly Vector3 BazaarOffset = new(76, 0, 20);   // same east/north offsets as AiTraffic's quay props
        Transform scannedRoot; float nextScan, nextTalk;
        CustomMessagingManager registeredOn;
        int talkCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance) return;
            var go = new GameObject("Starfall.PortNpcs"); DontDestroyOnLoad(go);
            instance = go.AddComponent<PortNpcs>();
        }

        void Update()
        {
            Prompt = null;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) { registeredOn = null; return; }
            if (nm.CustomMessagingManager != null && registeredOn != nm.CustomMessagingManager)
            {
                registeredOn = nm.CustomMessagingManager;
                if (nm.IsServer) nm.CustomMessagingManager.RegisterNamedMessageHandler(Ask, OnAsk);
                if (nm.IsClient) nm.CustomMessagingManager.RegisterNamedMessageHandler(Answer, (s, r) => { r.ReadValueSafe(out string v); Show(v); });
            }
            if (Time.unscaledTime > nextScan) Scan();
            UpdateBazaar();
            var me = PirateNet.Local;
            if (me == null || me.Mode != PirateMode.Free || me.OnBoard || npcs.Count == 0) return;
            if (!string.IsNullOrEmpty(me.Prompt())) return;   // the helm, a cannon or a hull to board come first
            var p = me.transform.position; int best = -1; float bestD = Reach;
            for (int i = 0; i < npcs.Count; i++)
            {
                if (!npcs[i].t || !npcs[i].t.gameObject.activeInHierarchy) continue;
                float d = Vector3.Distance(p, npcs[i].t.position); if (d < bestD) { bestD = d; best = i; }
            }
            if (counter && counter.gameObject.activeInHierarchy && Vector3.Distance(p, counter.position) < 4f && Starfall.Explore.ExplorerNet.Local)
            {
                Prompt = "F — vender o saque no balcão";
                if (GameInput.Interact) Starfall.Explore.ExplorerNet.Local.SellAtPort();
                return;
            }
            if (best < 0) return;
            var role = Roles[npcs[best].id];
            Prompt = "F — falar com " + role.Name;
            if (!GameInput.Interact || Time.unscaledTime < nextTalk) return;
            nextTalk = Time.unscaledTime + .8f;
            // face the NPC towards the speaker
            var npc = npcs[best].t; var look = Vector3.ProjectOnPlane(p - npc.position, npc.up);
            if (look.sqrMagnitude > .01f) npc.rotation = Quaternion.LookRotation(look, npc.up);
            string req = npcs[best].id + "|" + npcs[best].seed;
            if (nm.IsServer) Show(Reply(nm.LocalClientId, req));
            else
            {
                using var w = new FastBufferWriter(256, Allocator.Temp, 1024);
                w.WriteValueSafe(req);
                nm.CustomMessagingManager.SendNamedMessage(Ask, NetworkManager.ServerClientId, w);
            }
        }

        void UpdateBazaar()
        {
            var U = Starfall.World.Universe.Instance;
            bool ok = U != null && U.Ready && U.Port != null;
            if (!ok || bazaarFor != U) { if (bazaar) Destroy(bazaar.gameObject); bazaar = counter = globe = null; bazaarFor = null; }
            if (!ok) return;
            if (bazaarFor == null)
            {
                bazaarFor = U;
                bazaar = new GameObject("Bazar").transform;
                var c = Starfall.Art.AiArt.Prop("MESHY_Balcao", bazaar, true); if (c) counter = c.transform;
                var g = Starfall.Art.AiArt.Prop("MESHY_GloboHolo", bazaar, false); if (g) globe = g.transform;
            }
            // follow the port (floating origin moves it), facing the spire like the quay props
            var up = Vector3.up;
            var east = Vector3.Cross(up, Vector3.right).normalized; var north = Vector3.Cross(east, up);
            var off = east * BazaarOffset.x + north * BazaarOffset.z;
            var pos = U.Port.Center + off;
            if (U.Port.Ground(pos + up * 30, out float top, 200f)) pos.y = top;
            var face = Quaternion.LookRotation(-off.normalized, up);
            bazaar.SetPositionAndRotation(pos, face);
            if (globe)
            {
                globe.localPosition = new Vector3(0, .2f + Mathf.Sin(Time.time * .7f) * .08f, -3.6f);
                globe.localRotation = Quaternion.Euler(0, Time.time * 10f, 0);
            }
        }

        void Scan()
        {
            nextScan = Time.unscaledTime + 3f;
            var root = GameObject.Find("AI traffic");
            if (!root) { npcs.Clear(); scannedRoot = null; return; }
            if (root.transform == scannedRoot && npcs.Count > 0) return;
            scannedRoot = root.transform; npcs.Clear();
            int k = 0;
            foreach (Transform c in root.transform)
                if (Roles.ContainsKey(c.name)) npcs.Add((c, c.name, 7919 * (++k) + c.name.GetHashCode()));
        }

        void OnAsk(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out string req);
            var line = Reply(sender, req);
            using var w = new FastBufferWriter(1024, Allocator.Temp, 4096);
            w.WriteValueSafe(line);
            NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(Answer, sender, w);
        }

        string Reply(ulong client, string req)
        {
            var parts = req.Split('|');
            if (parts.Length < 2 || !Roles.TryGetValue(parts[0], out var role)) return "";
            int.TryParse(parts[1], out int seed);
            var ts = TalkServer.Instance;
            string line = ts ? ts.Bark(client, role.Faction, role.Situation, Personality.FromSeed("port", parts[0] + seed), seed) : "";
            if (string.IsNullOrEmpty(line)) line = "Bons ventos, marujo.";
            // every so often the NPC shares what the tavern is saying
            var rng = new System.Random(seed * 13 + talkCount++);
            if (ts && rng.NextDouble() < role.RumourChance)
            {
                var rum = ts.Rumours(1, NetworkManager.Singleton.ServerTime.Time);
                if (rum.Count > 0) line += "\n<i>" + rum[0] + "</i>";
            }
            return role.Name + "\u001f" + line;
        }

        static void Show(string v)
        {
            if (string.IsNullOrEmpty(v)) return;
            var p = v.Split('\u001f');
            Hud.Say(p[0], p.Length > 1 ? p[1] : "");
        }
    }
}

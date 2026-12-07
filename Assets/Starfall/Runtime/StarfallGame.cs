// Entry point. Starts by itself in any scene: sets up camera, universe, networking and UI.
// Solo play is a host with nobody else connected, so solo and multiplayer run the same code.
using System.Collections;
using Starfall.Gen;
using Starfall.Net;
using Starfall.UI;
using Starfall.World;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall
{
    public sealed class StarfallGame : MonoBehaviour
    {
        public static StarfallGame Instance { get; private set; }
        public static string PlayerName = "Pirata";
        /// <summary>True while a game panel (inventory, lore) owns the mouse: input is blocked and the cursor stays free.</summary>
        public static bool OverlayOpen;

        NetworkManager nm; UnityTransport utp; Universe universe; Hud hud;
        GameObject piratePrefab, shipPrefab, universePrefab;
        string seed = Config.DefaultSeed;
        bool paused, inGame;
        int shipsGiven;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<StarfallGame>() == null) new GameObject("Starfall").AddComponent<StarfallGame>();
        }

        void Awake()
        {
            Instance = this; DontDestroyOnLoad(gameObject);
            gameObject.AddComponent<KeepPlace>(); FloatingOrigin.Track(gameObject); FloatingOrigin.Reset();
            gameObject.AddComponent<FloatingOriginDriver>().Focus = () => PirateNet.Local != null && PirateNet.Local.IsSpawned ? PirateNet.Local.transform.position : (Vector3?)null;
            Application.targetFrameRate = 144;
            SetupCamera();
            universe = gameObject.AddComponent<Universe>();
            try { SetupNetwork(); } catch (System.Exception e) { Debug.LogException(e); }
            if (!Application.isBatchMode)
            {
                if (FindAnyObjectByType<EventSystem>() == null) { var es = new GameObject("EventSystem"); es.AddComponent<EventSystem>(); es.AddComponent<StandaloneInputModule>(); DontDestroyOnLoad(es); }
                hud = gameObject.AddComponent<Hud>();
            }
        }

        void Start()
        {
            // dedicated server: Starfall.exe -batchmode -nographics -server -seed tortuga -port 7777
            var args = System.Environment.GetCommandLineArgs();
            bool server = false; ushort port = Config.DefaultPort;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-server") server = true;
                if (args[i] == "-seed" && i + 1 < args.Length) seed = Clean(args[i + 1]);
                if (args[i] == "-port" && i + 1 < args.Length) ushort.TryParse(args[i + 1], out port);
            }
            if (server || Application.isBatchMode) StartCoroutine(StartServerRoutine(port));
        }

        void SetupCamera()
        {
            var cam = Camera.main;
            if (cam == null) { var go = new GameObject("Main Camera") { tag = "MainCamera" }; cam = go.AddComponent<Camera>(); go.AddComponent<AudioListener>(); }
            if (!cam.TryGetComponent<HDAdditionalCameraData>(out _)) cam.gameObject.AddComponent<HDAdditionalCameraData>();
            cam.nearClipPlane = .1f; cam.farClipPlane = 5e7f; cam.fieldOfView = 60;
            cam.transform.position = new Vector3(0, 2000, -60000);
            if (!cam.TryGetComponent<CameraRig>(out _)) cam.gameObject.AddComponent<CameraRig>();
            DontDestroyOnLoad(cam.gameObject);
        }

        void SetupNetwork()
        {
            var go = new GameObject("Rede"); DontDestroyOnLoad(go); go.AddComponent<KeepPlace>();
            utp = go.AddComponent<UnityTransport>();
            nm = go.AddComponent<NetworkManager>();
            // a NetworkManager added from code has no config yet (the inspector normally creates it)
            if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
            if (nm.NetworkConfig.Prefabs == null) nm.NetworkConfig.Prefabs = new NetworkPrefabs();
            nm.NetworkConfig.NetworkTransport = utp;
            nm.NetworkConfig.EnableSceneManagement = false;
            nm.NetworkConfig.ConnectionApproval = false;
            nm.NetworkConfig.TickRate = 30;
            piratePrefab = Resources.Load<GameObject>("Starfall/Prefabs/Pirata");
            shipPrefab = Resources.Load<GameObject>("Starfall/Prefabs/Nave");
            universePrefab = Resources.Load<GameObject>("Starfall/Prefabs/Universo");
            if (!piratePrefab || !shipPrefab || !universePrefab)
            {
                Debug.LogError("[Starfall] Faltam os prefabs de rede. No editor, usa o menu Starfall > Preparar projeto.");
                return;
            }
            // Prefabs made by the setup menu can end up with GlobalObjectIdHash = 0 (NGO only fills it in when the
            // asset is re-validated), and NGO refuses to spawn those. Give each a stable id from its name.
            foreach (var p in new[] { piratePrefab, shipPrefab, universePrefab }) EnsurePrefabId(p);
            nm.NetworkConfig.PlayerPrefab = piratePrefab;
            nm.AddNetworkPrefab(shipPrefab);
            nm.AddNetworkPrefab(universePrefab);
            nm.OnServerStarted += OnServerStarted;
            nm.OnClientConnectedCallback += OnClientConnected;
            nm.OnClientDisconnectCallback += OnClientDisconnected;
        }

        static readonly System.Reflection.FieldInfo GlobalIdField = typeof(NetworkObject).GetField("GlobalObjectIdHash", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        static void EnsurePrefabId(GameObject prefab)
        {
            var no = prefab.GetComponent<NetworkObject>();
            if (no == null || GlobalIdField == null) return;
            if ((uint)GlobalIdField.GetValue(no) != 0) return;
            // FNV-1a of a fixed key: identical on every machine running this build
            uint h = 2166136261; foreach (char c in "Starfall/Prefabs/" + prefab.name) { h ^= c; h *= 16777619; }
            if (h == 0) h = 1;
            GlobalIdField.SetValue(no, h);
            Debug.Log($"[Starfall] Prefab de rede {prefab.name}: id {h} atribuído (estava a 0).");
        }

        static string Clean(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var ch in (s ?? "").ToLowerInvariant()) if (char.IsLetterOrDigit(ch) || ch == '-') sb.Append(ch);
            var r = sb.ToString(); if (r.Length > 32) r = r.Substring(0, 32);
            return r.Length == 0 ? Config.DefaultSeed : r;
        }
        bool Prefabs() { if (piratePrefab && shipPrefab && universePrefab) return true; Hud.MenuError("Faltam os prefabs: no editor usa Starfall > Preparar projeto."); return false; }

        // ---------- menu actions ----------
        public void PlaySolo(string name, string s) { if (!Prefabs()) return; PlayerName = Nick(name); seed = Clean(s); StartCoroutine(HostRoutine("127.0.0.1")); }
        public void Host(string name, string s) { if (!Prefabs()) return; PlayerName = Nick(name); seed = Clean(s); StartCoroutine(HostRoutine("0.0.0.0")); }
        public void Join(string name, string address)
        {
            if (!Prefabs()) return;
            PlayerName = Nick(name);
            var parts = (address ?? "").Trim().Split(':');
            ushort port = Config.DefaultPort; if (parts.Length > 1) ushort.TryParse(parts[1], out port);
            utp.SetConnectionData(parts[0].Length > 0 ? parts[0] : "127.0.0.1", port);
            hud.ShowLoading();
            if (!nm.StartClient()) { hud.ShowMenu(); Hud.MenuError("Não foi possível ligar ao servidor."); return; }
            nm.OnClientStopped += OnClientStopped;
        }
        static string Nick(string n) { n = (n ?? "").Trim(); if (n.Length == 0) n = "Pirata"; return n.Length > 24 ? n.Substring(0, 24) : n; }

        IEnumerator HostRoutine(string listen)
        {
            hud.ShowLoading();
            yield return universe.Build(seed);
            utp.SetConnectionData("127.0.0.1", Config.DefaultPort, listen);
            if (!nm.StartHost()) { hud.ShowMenu(); Hud.MenuError("Não foi possível abrir o servidor (a porta " + Config.DefaultPort + " está ocupada?)."); yield break; }
            EnterGame();
        }

        IEnumerator StartServerRoutine(ushort port)
        {
            Debug.Log($"[Starfall] Servidor dedicado, seed '{seed}', porta {port}");
            yield return universe.Build(seed);
            utp.SetConnectionData("0.0.0.0", port, "0.0.0.0");
            nm.StartServer();
        }

        public void BuildUniverseForClient(string s) { seed = s; StartCoroutine(ClientBuild()); }
        IEnumerator ClientBuild()
        {
            hud?.ShowLoading();
            yield return universe.Build(seed);
            EnterGame();
        }

        void EnterGame() { inGame = true; paused = false; hud?.ShowGame(); Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }

        void OnClientStopped(bool _) { nm.OnClientStopped -= OnClientStopped; if (inGame || hud) { Leave(); Hud.MenuError("Ligação ao servidor terminada."); } }

        public void Disconnect() { nm.Shutdown(); Leave(); }
        void Leave()
        {
            inGame = false; paused = false; shipsGiven = 0;
            universe.StopAllCoroutines(); StopAllCoroutines(); universe.Clear(); FloatingOrigin.Reset();
            hud?.ShowMenu(); Cursor.lockState = CursorLockMode.None; Cursor.visible = true; GameInput.Blocked = false;
        }

        public void SetPaused(bool on)
        {
            paused = on; hud.ShowPause(on); GameInput.Blocked = on;
            Cursor.lockState = on ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = on;
        }

        void Update()
        {
            if (hud == null) return;
            if (inGame && Input.GetKeyDown(KeyCode.Escape)) SetPaused(!paused);
            GameInput.Blocked = !inGame || paused || OverlayOpen;
            if (inGame && !paused && !OverlayOpen && Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0)) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
        }

        // ---------- server ----------
        bool rivalsHooked;
        void OnServerStarted()
        {
            if (!rivalsHooked) { rivalsHooked = true; Starfall.Gameplay.Rivals.RivalServer.ShipRecovered += OnShipRecovered; }
            var u = Instantiate(universePrefab);
            u.GetComponent<UniverseSync>().PendingSeed = seed;
            u.GetComponent<NetworkObject>().Spawn();
            // free ships moored near the home world: anyone can walk up and take the helm
            var sys = universe.Sys;
            var home = universe.Bodies.Find(b => b.Planet != null && b.Planet.Index == sys.HomePlanet);
            // most of them moored at the floating port's dock arms, the rest drifting near the planet
            var port = universe.Port;
            for (int i = 0; i < sys.Parked.Count; i++)
            {
                var p = sys.Parked[i];
                var pos = home.Center + p.Offset * Config.WorldScale; var rot = Quaternion.Euler(0, p.Yaw, 0);
                if (port != null && i < Mathf.Min(4, port.Berths.Count)) { pos = port.Berths[i].position; rot = port.Berths[i].rotation; }
                var ps = SpawnShip(new ShipSpec { Class = (byte)p.Class, Faction = (byte)p.Faction, Paint = p.PaintSeed, Name = Fs32(p.Name) }, pos, rot);
                SpawnBoats(ps);
            }
        }

        static readonly string[] StarterNames = { "Andorinha", "Gaivota Dourada", "Maré Alta", "Vento Norte", "Pérola Solar", "Cotovia", "Albatroz", "Estrela Errante" };

        /// <summary>Server only: raised when a player receives their starter ship, so gameplay systems can register ownership.</summary>
        public static event System.Action<ShipNet, ulong> StarterShipGranted;

        // each player's own corvette, so a respawn puts them back aboard it
        readonly System.Collections.Generic.Dictionary<ulong, ShipNet> homeShips = new();

        void OnClientConnected(ulong clientId)
        {
            if (!nm.IsServer) return;
            GiveStarterShip(clientId);
        }

        /// <summary>Server: put a dead (or lost) pirate back aboard their own ship, far from the star. A new ship if theirs is gone.</summary>
        public void RespawnServer(ulong clientId)
        {
            if (!nm.IsServer || !nm.ConnectedClients.TryGetValue(clientId, out var cl) || !cl.PlayerObject) return;
            if (homeShips.TryGetValue(clientId, out var own) && own != null && own.IsSpawned && universe.HeatAt(own.transform.position) <= 0)
            {
                if (own.Pilot.Value != ShipNet.NoPilot && own.Pilot.Value != clientId) { GiveStarterShip(clientId); return; }
                cl.PlayerObject.GetComponent<PirateNet>().StartAboardRpc(own.NetworkObjectId);
                return;
            }
            GiveStarterShip(clientId);
        }

        void GiveStarterShip(ulong clientId)
        {
            // every pirate starts aboard a corvette of their own, moored by the home world, far from the star
            var pos = universe.HomeSpawn(shipsGiven);
            var home = universe.Bodies.Find(b => b.Planet != null && b.Planet.Index == universe.Sys.HomePlanet);
            var rot = Quaternion.LookRotation(pos - home.Center, Vector3.up) * Quaternion.Euler(0, 90, 0);
            var ship = SpawnShip(new ShipSpec { Class = (byte)ShipClass.Corveta, Faction = (byte)Faction.Livre, Paint = (int)(clientId * 7919 + 13), Name = Fs32(StarterNames[shipsGiven % StarterNames.Length]) }, pos, rot);
            shipsGiven++;
            homeShips[clientId] = ship;
            StarterShipGranted?.Invoke(ship, clientId);
            foreach (var boat in SpawnBoats(ship)) StarterShipGranted?.Invoke(boat, clientId);
            var player = nm.ConnectedClients[clientId].PlayerObject;
            if (player) player.GetComponent<PirateNet>().StartAboardRpc(ship.NetworkObjectId);
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (!nm.IsServer) return;
            foreach (var s in ShipNet.All.ToArray()) if (s.Pilot.Value == clientId) s.ReleaseHelmServer();
        }

        // lifeboats hanging from the davits of a freshly spawned ship
        System.Collections.Generic.List<ShipNet> SpawnBoats(ShipNet mother)
        {
            var boats = new System.Collections.Generic.List<ShipNet>();
            if (mother == null || mother.Model == null) return boats;
            for (int i = 0; i < mother.Model.Davits.Count; i++)
            {
                var spec = new ShipSpec { Class = (byte)ShipClass.Bote, Faction = mother.Spec.Value.Faction, Paint = mother.Spec.Value.Paint + 31 * (i + 1), Name = Fs32($"Bote {i + 1} · {mother.DisplayName}") };
                var go = Instantiate(shipPrefab);
                var s = go.GetComponent<ShipNet>();
                s.InitServer(spec, mother.transform.position, mother.transform.rotation);
                s.InitDockedServer(mother, i);
                var no = go.GetComponent<NetworkObject>(); no.DontDestroyWithOwner = true;
                no.Spawn();
                boats.Add(s);
            }
            return boats;
        }

        // FixedString32Bytes holds 29 bytes of UTF-8: cut long names on a character boundary
        static FixedString32Bytes Fs32(string text)
        {
            var enc = System.Text.Encoding.UTF8;
            while (enc.GetByteCount(text) > 29) text = text.Substring(0, text.Length - 1);
            return new FixedString32Bytes(text);
        }

        /// <summary>Server: a ship taken back from rival pirates returns to its owner, parked near them.</summary>
        void OnShipRecovered(string playerId, ShipSpec spec)
        {
            if (nm == null || !nm.IsServer || playerId == null || !playerId.StartsWith("client:") || !ulong.TryParse(playerId.Substring(7), out var clientId)) return;
            if (!nm.ConnectedClients.TryGetValue(clientId, out var cl) || !cl.PlayerObject) return;
            var near = cl.PlayerObject.transform.position;
            var pos = near + cl.PlayerObject.transform.right * 80f + Vector3.up * 20f;
            if (universe.HeatAt(pos) > 0) pos = universe.HomeSpawn(shipsGiven++);
            var ship = SpawnShipServer(spec, pos, Quaternion.LookRotation(near - pos, Vector3.up));
            StarterShipGranted?.Invoke(ship, clientId);
            cl.PlayerObject.GetComponent<PirateNet>().ToastRpc(new FixedString128Bytes(Fs32Text($"A {spec.Name} voltou para ti!")));
        }
        static string Fs32Text(string t) { var enc = System.Text.Encoding.UTF8; while (enc.GetByteCount(t) > 120) t = t.Substring(0, t.Length - 1); return t; }

        /// <summary>Server only: spawn a networked ship (gameplay systems use this).</summary>
        public ShipNet SpawnShipServer(ShipSpec spec, Vector3 pos, Quaternion rot) => SpawnShip(spec, pos, rot);

        ShipNet SpawnShip(ShipSpec spec, Vector3 pos, Quaternion rot)
        {
            var go = Instantiate(shipPrefab);
            var s = go.GetComponent<ShipNet>();
            s.InitServer(spec, pos, rot);
            var no = go.GetComponent<NetworkObject>(); no.DontDestroyWithOwner = true;
            no.Spawn();
            return s;
        }
    }
}

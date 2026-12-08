// Everything on screen: main menu, loading screen, pause menu, HUD readouts, world markers and toasts.
using System.Collections.Generic;
using Starfall.Gen;
using Starfall.Net;
using Starfall.World;
using UnityEngine;
using UnityEngine.UI;

namespace Starfall.UI
{
    public sealed class Hud : MonoBehaviour
    {
        static Hud instance;
        Canvas canvas;
        GameObject menu, loading, pause, hud, help;
        Text loadText, sysText, statusText, promptText, toastText, playersText, menuError, crosshair;
        Image loadBar;
        InputField nameField, seedField, ipField;
        readonly List<Text> markers = new();
        float toastUntil;

        // concept-frame HUD: compass tape (top centre) and the tracked mission (top right)
        RectTransform compass; readonly List<Text> compassMarks = new(); Text missionTitle, missionObj; GameObject missionPanel;
        static string missionT, missionO;
        static readonly string[] Cardinals = { "N", "NE", "E", "SE", "S", "SO", "O", "NO" };
        public static void SetMission(string title, string objective) { missionT = title; missionO = objective; }
        // NPC speech: name + line in a panel low on screen for a few seconds
        GameObject sayPanel; Text sayName, sayLine; float sayUntil;
        public static void Say(string who, string line)
        {
            if (!instance || !instance.sayPanel) return;
            instance.sayName.text = who; instance.sayLine.text = line;
            instance.sayUntil = Time.time + 4f + line.Length * .04f;
        }

        public static void Toast(string msg) { if (!instance) return; instance.toastText.text = msg; instance.toastUntil = Time.time + 3f; }

        void Awake()
        {
            instance = this;
            var go = new GameObject("Interface"); DontDestroyOnLoad(go);
            canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var scaler = go.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            go.AddComponent<GraphicRaycaster>();
            BuildHud(); BuildMenu(); BuildLoading(); BuildPause();
            ShowMenu();
        }

        // ---------- menu ----------
        void BuildMenu()
        {
            menu = UiKit.Rect(canvas.transform, "Menu", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject;
            var bg = menu.AddComponent<Image>(); bg.color = new Color(.02f, .02f, .06f, .55f);
            var card = UiKit.Panel(menu.transform, "Cartão", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(560, 600));
            UiKit.Label(card.transform, "STARFALL", 64, UiKit.Brass2, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -70), new Vector2(520, 80), FontStyle.Bold);
            UiKit.Label(card.transform, "Piratas no mar das estrelas", 18, UiKit.Ink, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -120), new Vector2(520, 30));
            nameField = UiKit.Field(card.transform, "Nome do pirata", "Pirata " + Random.Range(10, 99), new Vector2(0, 130), 440);
            seedField = UiKit.Field(card.transform, "Seed do universo", Config.DefaultSeed, new Vector2(0, 60), 440);
            ipField = UiKit.Field(card.transform, "Endereço do servidor (para entrar)", "127.0.0.1", new Vector2(0, -10), 440);
            UiKit.Btn(card.transform, "Jogar a solo", new Vector2(-112, -80), new Vector2(216, 48), () => StarfallGame.Instance.PlaySolo(nameField.text, seedField.text));
            UiKit.Btn(card.transform, "Criar servidor", new Vector2(112, -80), new Vector2(216, 48), () => StarfallGame.Instance.Host(nameField.text, seedField.text));
            UiKit.Btn(card.transform, "Entrar num servidor", new Vector2(0, -140), new Vector2(440, 48), () => StarfallGame.Instance.Join(nameField.text, ipField.text), false);
            UiKit.Btn(card.transform, "Sair", new Vector2(0, -200), new Vector2(200, 40), Application.Quit, false);
            menuError = UiKit.Label(card.transform, "", 15, new Color(1, .6f, .5f), TextAnchor.UpperCenter, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 30), new Vector2(520, 40));
        }
        public static void MenuError(string msg) { if (instance) instance.menuError.text = msg; }

        void BuildLoading()
        {
            loading = UiKit.Rect(canvas.transform, "A carregar", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject;
            loading.AddComponent<Image>().color = new Color(.03f, .02f, .08f, 1);
            UiKit.Label(loading.transform, "STARFALL", 72, UiKit.Brass2, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 80), new Vector2(800, 100), FontStyle.Bold);
            UiKit.Panel(loading.transform, "Barra", new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 0), new Vector2(600, 6), new Color(1, 1, 1, .1f));
            loadBar = UiKit.Panel(loading.transform, "Progresso", new Vector2(.5f, .5f), new Vector2(0, .5f), new Vector2(-300, 0), new Vector2(0, 6), UiKit.Brass);
            loadText = UiKit.Label(loading.transform, "", 18, UiKit.Ink, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -40), new Vector2(800, 30));
        }

        void BuildPause()
        {
            pause = UiKit.Rect(canvas.transform, "Pausa", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject;
            pause.AddComponent<Image>().color = new Color(0, 0, 0, .45f);
            var card = UiKit.Panel(pause.transform, "Cartão", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(420, 300));
            UiKit.Label(card.transform, "Em pausa", 36, UiKit.Brass2, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -50), new Vector2(400, 50), FontStyle.Bold);
            UiKit.Btn(card.transform, "Continuar", new Vector2(0, 20), new Vector2(300, 46), () => StarfallGame.Instance.SetPaused(false));
            UiKit.Btn(card.transform, "Sair para o menu", new Vector2(0, -40), new Vector2(300, 46), () => StarfallGame.Instance.Disconnect(), false);
            UiKit.Btn(card.transform, "Sair do jogo", new Vector2(0, -100), new Vector2(300, 40), Application.Quit, false);
        }

        // ---------- hud ----------
        void BuildHud()
        {
            hud = UiKit.Rect(canvas.transform, "HUD", Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject;
            var sys = UiKit.Panel(hud.transform, "Sistema", new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -20), new Vector2(420, 110));
            sysText = UiKit.Label(sys.transform, "", 18, UiKit.Ink, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-28, -20));
            var st = UiKit.Panel(hud.transform, "Estado", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 20), new Vector2(760, 74));
            statusText = UiKit.Label(st.transform, "", 19, UiKit.Ink, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-24, -10));
            promptText = UiKit.Label(hud.transform, "", 24, UiKit.Teal, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, -120), new Vector2(1400, 40), FontStyle.Bold);
            crosshair = UiKit.Label(hud.transform, "+", 40, UiKit.Brass2, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(60, 60), FontStyle.Bold);
            crosshair.enabled = false;
            toastText = UiKit.Label(hud.transform, "", 22, UiKit.Brass2, TextAnchor.MiddleCenter, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -170), new Vector2(1100, 40));
            playersText = UiKit.Label(hud.transform, "", 16, UiKit.Ink, TextAnchor.UpperRight, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-170, -150), new Vector2(300, 200));
            help = UiKit.Panel(hud.transform, "Ajuda", new Vector2(0, 0), new Vector2(0, 0), new Vector2(20, 20), new Vector2(380, 370)).gameObject;
            UiKit.Label(help.transform,
                "<b>A pé</b>\nWASD andar · Shift correr · Espaço saltar (Shift+Espaço salto longo)\nRato olhar · Roda afastar a câmara\nF leme, canhão ou bote mais próximo · segura F junto a um casco para abordar\nB prancha voadora (terra, mar e porto)\nFora do convés: jetpack WASD, Espaço/Ctrl sobe/desce\n\n" +
                "<b>Ao leme</b>\nW/S impulso · A/D lateral · Espaço/Ctrl subir/descer\nRato ou setas picar e guinar · Q/E rolar\nShift pós-combustão · J cruzeiro · X assistência\nClique canhões de proa · Z/C bordadas\nF largar o leme (no bote: atracar)\n\n<b>Ao canhão</b>\nRato apontar · Clique disparar · F largar\n\nH esconder ajuda · Esc pausa",
                15, UiKit.Ink, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-24, -20)).supportRichText = true;
            compass = UiKit.Panel(hud.transform, "Bússola", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -26), new Vector2(560, 34), new Color(.05f, .04f, .08f, .45f)).rectTransform;
            for (int i = 0; i < 8; i++)
                compassMarks.Add(UiKit.Label(compass, Cardinals[i], i % 2 == 0 ? 22 : 15, i == 0 ? new Color(1f, .55f, .35f) : UiKit.Brass2, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(60, 30), i % 2 == 0 ? FontStyle.Bold : FontStyle.Normal));
            UiKit.Label(compass, "▾", 16, UiKit.Teal, TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, -2), new Vector2(30, 18));
            var mp = UiKit.Panel(hud.transform, "Missão", new Vector2(1, 1), new Vector2(1, 1), new Vector2(-20, -20), new Vector2(430, 86), new Color(.05f, .04f, .08f, .5f));
            missionPanel = mp.gameObject;
            UiKit.Label(mp.transform, "◆ Missão atual", 15, UiKit.Teal, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -8), new Vector2(400, 22), FontStyle.Bold);
            missionTitle = UiKit.Label(mp.transform, "", 20, UiKit.Brass2, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -30), new Vector2(400, 26), FontStyle.Bold);
            missionObj = UiKit.Label(mp.transform, "", 15, UiKit.Ink, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -56), new Vector2(400, 24));
            var sp = UiKit.Panel(hud.transform, "Fala", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 150), new Vector2(780, 120), new Color(.05f, .04f, .08f, .62f));
            sayPanel = sp.gameObject;
            sayName = UiKit.Label(sp.transform, "", 19, UiKit.Teal, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -10), new Vector2(740, 24), FontStyle.Bold);
            sayLine = UiKit.Label(sp.transform, "", 17, UiKit.Ink, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(18, -38), new Vector2(744, 76));
            sayLine.supportRichText = true;
            sayPanel.SetActive(false);
            UiKit.Panel(hud.transform, "Mira", new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(4, 4), UiKit.Brass2);
        }

        public void ShowMenu() { menu.SetActive(true); loading.SetActive(false); pause.SetActive(false); hud.SetActive(false); }
        public void ShowLoading() { menu.SetActive(false); loading.SetActive(true); pause.SetActive(false); hud.SetActive(false); }
        public void ShowGame() { menu.SetActive(false); loading.SetActive(false); pause.SetActive(false); hud.SetActive(true); }
        public void ShowPause(bool on) { pause.SetActive(on); }
        public bool MenuOpen => menu.activeSelf || pause.activeSelf || loading.activeSelf;

        void Update()
        {
            var U = Universe.Instance;
            if (loading.activeSelf && U) { loadText.text = U.Status; loadBar.rectTransform.sizeDelta = new Vector2(600 * U.Progress, 6); }
            toastText.enabled = Time.time < toastUntil;
            if (!hud.activeSelf) return;
            if (Input.GetKeyDown(KeyCode.H) && !GameInput.Blocked) help.SetActive(!help.activeSelf);
            var me = PirateNet.Local;
            if (U && U.Ready)
                sysText.text = $"<size=26><b>{U.Sys.Name}</b></size>\n{U.Sys.Star.Kind} · {U.Sys.Planets.Count} planetas · seed “{U.Sys.Seed}”";
            sysText.supportRichText = true;
            if (me == null) { statusText.text = "À espera do servidor…"; promptText.text = ""; UpdateMarkers(null); return; }

            string status;
            float surf = 0; Body near = null;
            if (U && U.Ready) near = U.Nearest(me.transform.position, out surf);
            string where = near != null ? $"{near.Name} a {Km(surf)}" : "";
            switch (me.Mode)
            {
                case PirateMode.Helm:
                    var s = me.Ship;
                    status = $"Ao leme da <b>{s.DisplayName}</b> ({s.Info.Label}) · {Mathf.RoundToInt(s.Speed):N0} m/s · impulso {Mathf.RoundToInt(Mathf.Max(0, s.ThrustLevel) * 100)}%\n" +
                             $"Casco {Mathf.CeilToInt(s.Hull.Value)}/{Mathf.RoundToInt(s.MaxHull)} · {(s.Assist ? "Assistência ligada" : "Voo newtoniano")}{(s.Cruise ? " · CRUZEIRO" : "")} · {where}";
                    break;
                case PirateMode.Deck:
                case PirateMode.Cannon:
                    status = $"{(me.Mode == PirateMode.Cannon ? "Ao canhão" : "A pé")} no convés da <b>{me.Ship.DisplayName}</b> · casco {Mathf.CeilToInt(me.Ship.Hull.Value)}/{Mathf.RoundToInt(me.Ship.MaxHull)} · {where}"; break;
                default:
                    status = me.OnPort ? $"No <b>{U.Port.Name}</b> · as naves atracam nos braços da torre" :
                             me.Grounded && me.StandingOn != null ? $"Em terra em <b>{me.StandingOn.Name}</b> · gravidade {me.StandingOn.SurfaceG / 9.8f:0.00} g" : $"No espaço com o jetpack · {where}";
                    break;
            }
            if (me.Health < PirateNet.MaxHealth - .5f) status += $"\nVida {Mathf.CeilToInt(me.Health)}/{Mathf.RoundToInt(PirateNet.MaxHealth)}";
            if (me.Heat > 0) status += $"  <color=#ff7a3a><b>CALOR {Mathf.RoundToInt(Mathf.Min(me.Heat, 2f) * 50)}%</b> · afasta-te da estrela!</color>";
            statusText.text = status; statusText.supportRichText = true;
            var pr = me.Prompt(); if (string.IsNullOrEmpty(pr)) pr = Starfall.Gameplay.Speech.PortNpcs.Prompt;
            promptText.text = KeyCap(pr);
            sayPanel.SetActive(Time.time < sayUntil); promptText.supportRichText = true;
            if (crosshair) crosshair.enabled = me.Mode == PirateMode.Cannon;
            int n = PirateNet.All.Count;
            playersText.text = $"{n} pirata{(n == 1 ? "" : "s")} neste sistema";
            UpdateMarkers(me);
            UpdateCompass(me);
            missionPanel.SetActive(!string.IsNullOrEmpty(missionT));
            if (missionPanel.activeSelf) { missionTitle.text = missionT; missionObj.text = missionO; }
        }

        // "F — pegar no leme" -> a brass key badge, like the concept frames' "Hold X to Board"
        static string KeyCap(string p)
        {
            if (string.IsNullOrEmpty(p)) return p;
            int i = p.IndexOf(" — ");
            if (i <= 0 || i > 12) return p;
            return $"<b><color=#ffd68a>[ {p.Substring(0, i)} ]</color></b>  {p.Substring(i + 3)}";
        }

        void UpdateCompass(PirateNet me)
        {
            var cam = Camera.main; var U = Universe.Instance; if (!cam) return;
            // local frame: on or near a planet, up = away from its centre and north = towards its spin axis; in open space,
            // the system's own up/forward
            Vector3 up = Vector3.up, north = Vector3.forward;
            if (U && U.Ready)
            {
                var b = U.Nearest(cam.transform.position, out float d);
                if (b != null && !b.IsStar && d < b.Radius * 2f) { up = (cam.transform.position - b.Center).normalized; north = b.T.up; }
            }
            north = Vector3.ProjectOnPlane(north, up); if (north.sqrMagnitude < 1e-4f) north = Vector3.ProjectOnPlane(Vector3.forward, up);
            var fwd = Vector3.ProjectOnPlane(cam.transform.forward, up); if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(cam.transform.up, up);
            float heading = Vector3.SignedAngle(north, fwd, up);
            for (int i = 0; i < 8; i++)
            {
                float delta = Mathf.DeltaAngle(heading, i * 45f);
                var t = compassMarks[i]; t.enabled = Mathf.Abs(delta) < 62f;
                t.rectTransform.anchoredPosition = new Vector2(delta * 4.3f, 0);
                var c = t.color; c.a = 1 - Mathf.Clamp01((Mathf.Abs(delta) - 40f) / 22f); t.color = c;
            }
        }

        static string Km(float m) => m > 9999 ? $"{m / 1000:0.0} km" : $"{Mathf.Max(0, m):0} m";

        void UpdateMarkers(PirateNet me)
        {
            var cam = Camera.main; var U = Universe.Instance;
            int used = 0;
            void Mark(Vector3 world, string label, Color c)
            {
                var sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0) return;
                if (used >= markers.Count) markers.Add(UiKit.Label(hud.transform, "", 15, c, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(320, 44)));
                var t = markers[used++]; t.enabled = true; t.color = c; t.text = label;
                var scale = canvas.scaleFactor;
                t.rectTransform.anchoredPosition = new Vector2(sp.x / scale, sp.y / scale);
            }
            if (cam && U && U.Ready && me != null)
            {
                var p = cam.transform.position;
                foreach (var b in U.Bodies) { if (b.Name.StartsWith("Lua")) continue; float d = Vector3.Distance(p, b.Center) - b.Radius; if (d > b.Radius * .6f) Mark(b.Center, $"◇ {b.Name}\n{Km(d)}", UiKit.Brass2); }
                if (U.Port != null) { float dp = Vector3.Distance(p, U.Port.Center); if (dp > 300) Mark(U.Port.Center + Vector3.up * 520, $"⚓ {U.Port.Name}\n{Km(dp)}", UiKit.Brass2); }
                foreach (var s in ShipNet.All) { if (s.Docked) continue; float d = Vector3.Distance(p, s.transform.position); if (d > 40 && d < 20000 && s != me.Ship) Mark(s.transform.position + s.transform.up * 20, $"{s.DisplayName}\n{Km(d)}", UiKit.Teal); }
                foreach (var o in PirateNet.All) { if (o == me) continue; float d = Vector3.Distance(p, o.transform.position); if (d < 3000) Mark(o.transform.position + o.transform.up * 2.3f, o.NickName, Color.white); }
            }
            for (int i = used; i < markers.Count; i++) markers[i].enabled = false;
        }
    }
}

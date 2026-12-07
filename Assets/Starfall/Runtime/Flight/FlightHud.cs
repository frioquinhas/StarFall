// Drive readout at the bottom of the screen while at the helm: tier, speed, sail and spool gauges,
// jump destination and ETA, and a warning inside nebulae. Also markers for nebulae and stardust,
// and the boot that starts the whole flight module by itself.
using Starfall.Net;
using Starfall.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Starfall.Flight
{
    public static class FlightBoot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindAnyObjectByType<Nebulae>() != null) return;
            var go = new GameObject("Starfall Voo"); Object.DontDestroyOnLoad(go);
            go.AddComponent<Nebulae>();
            if (Application.isBatchMode) return;
            go.AddComponent<FlightFx>();
            go.AddComponent<FlightAudio>();
            go.AddComponent<FlightHud>();
        }
    }

    public sealed class FlightHud : MonoBehaviour
    {
        Canvas canvas; GameObject panel; Text tier, info, hint, warn; Image bar, barBack; readonly Text[] marks = new Text[8];

        void Start()
        {
            ShipDrive.Notice += Hud.Toast;
            var go = new GameObject("HUD de voo"); DontDestroyOnLoad(go);
            canvas = go.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 5;
            var sc = go.AddComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
            var p = UiKit.Panel(go.transform, "Motor", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 92), new Vector2(460, 74), new Color(.04f, .05f, .11f, .55f));
            panel = p.gameObject;
            tier = UiKit.Label(p.transform, "", 20, UiKit.Brass2, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(14, -8), new Vector2(-28, -16), FontStyle.Bold);
            info = UiKit.Label(p.transform, "", 15, UiKit.Ink, TextAnchor.UpperRight, Vector2.zero, Vector2.one, new Vector2(-14, -10), new Vector2(-28, -16));
            barBack = UiKit.Panel(p.transform, "Barra", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 14), new Vector2(430, 6), new Color(0, 0, 0, .5f));
            bar = UiKit.Panel(barBack.transform, "Carga", new Vector2(0, .5f), new Vector2(0, .5f), Vector2.zero, new Vector2(0, 6), UiKit.Teal);
            hint = UiKit.Label(go.transform, "Shift impulso · J cruzeiro solar · G salto (aponta a um planeta)", 13, new Color(1, 1, 1, .55f), TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 42), new Vector2(700, 20));
            warn = UiKit.Label(go.transform, "", 17, new Color(.75f, .6f, 1f), TextAnchor.MiddleCenter, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 150), new Vector2(900, 24), FontStyle.Bold);
            for (int i = 0; i < marks.Length; i++) { marks[i] = UiKit.Label(go.transform, "", 14, new Color(.8f, .7f, 1f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(300, 40)); marks[i].enabled = false; }
        }

        void OnDestroy() { ShipDrive.Notice -= Hud.Toast; }

        static string Speed(float v) => v >= 10000 ? $"{v / 1000:0.0} km/s" : $"{v:N0} m/s";
        static string Dist(float m) => m > 9999 ? $"{m / 1000:0.0} km" : $"{Mathf.Max(0, m):0} m";

        void Update()
        {
            if (!canvas) return;
            var ship = FlightFx.LocalShip;
            bool show = ship != null && !GameInput.Blocked;
            panel.SetActive(show); hint.enabled = show;
            var neb = Nebulae.Instance;
            if (show)
            {
                var d = ship.Drive;
                string t = d.Phase == JumpPhase.Travel ? "SALTO" : d.Phase == JumpPhase.Spool ? "A CARREGAR SALTO" : d.Tier == DriveTier.Cruzeiro ? "CRUZEIRO SOLAR" : d.Tier == DriveTier.Impulso ? "IMPULSO" : "MANOBRA";
                tier.text = t;
                string where = d.Target != null ? $"→ {d.Target.Name}" : "";
                if (d.Phase == JumpPhase.Travel && d.JumpSpeed > 1) where += $" · {Dist(d.Remaining)} · {Mathf.CeilToInt(d.Remaining / Mathf.Max(1, d.JumpSpeed) + 1)} s";
                info.text = $"{Speed(d.Phase == JumpPhase.Travel ? d.JumpSpeed : ship.Speed)}\n{where}";
                float fill = d.Phase == JumpPhase.Spool ? d.Spool : d.Phase == JumpPhase.Travel ? d.Level : d.SailOpen > 0 ? d.SailOpen : Mathf.Max(0, ship.ThrustLevel);
                bar.rectTransform.sizeDelta = new Vector2(430 * fill, 6);
                bar.color = d.Phase != JumpPhase.None ? new Color(.6f, .75f, 1f) : d.SailOpen > 0 ? UiKit.Brass2 : UiKit.Teal;
            }
            warn.text = neb && neb.Current != null && neb.CurrentDensity > .12f
                ? (neb.Current.Dust ? $"Dentro de {neb.Current.Name}: poeira estelar abranda a nave" : $"Dentro da {neb.Current.Name}: salto bloqueado, cruzeiro travado")
                : "";

            // markers for clouds
            int used = 0; var cam = Camera.main;
            if (cam && neb && FlightFx.LocalShip != null || cam && neb && Starfall.Net.PirateNet.Local != null)
                foreach (var c in neb.Clouds)
                {
                    if (used >= marks.Length) break;
                    float dist = Vector3.Distance(cam.transform.position, c.Center) - c.Radius * c.Elongation;
                    if (dist < 500) continue;
                    var sp = cam.WorldToScreenPoint(c.Center); if (sp.z <= 0) continue;
                    var m = marks[used++]; m.enabled = true; m.text = $"☁ {c.Name}\n{Dist(dist)}";
                    m.rectTransform.anchoredPosition = new Vector2(sp.x / canvas.scaleFactor, sp.y / canvas.scaleFactor);
                }
            for (int i = used; i < marks.Length; i++) marks[i].enabled = false;
        }
    }
}

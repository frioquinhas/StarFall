// What speed looks like from the helm.
//  - the field of view widens with each drive tier and punches out on a jump;
//  - the chase camera lags back when the engines push and shakes with thrust, spool and nebula turbulence;
//  - star streaks rush past once you are fast, become a coloured tunnel during a jump;
//  - chromatic fringing and lens warp at extreme speed, a bright flash when you enter or leave a jump;
//  - other ships that jump leave a burst of light where they were and where they arrive.
// Runs after CameraRig (which sets the camera pose every frame) and only adds to it.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using Starfall.Net;
using Starfall.UI;
using Starfall.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.Flight
{
    [DefaultExecutionOrder(1000)]
    public sealed class FlightFx : MonoBehaviour
    {
        public static ShipNet LocalShip { get { foreach (var s in ShipNet.All) if (s && s.LocalPiloting) return s; return null; } }

        /// <summary>Apparent streak speed for a real speed: grows with the log of speed so streaks stay readable from 100 m/s to a jump.</summary>
        public static float ApparentSpeed(float speed) => speed < 1 ? 0 : 70f * Mathf.Log(1 + speed / 60f, 2);

        public static FlightFx Instance { get; private set; }
        // test harness: pretend the camera flies at this velocity (and in a jump) for a moment
        static Vector3 debugVel; static bool debugTravel; static float debugUntil = -1;
        public static void DebugFly(Vector3 velocity, bool travel, float seconds = 3f)
        {
            debugVel = velocity; debugTravel = travel; debugUntil = Time.time + seconds;
            if (Instance) Instance.Prewarm();
        }
        bool DebugActive => Time.time < debugUntil;

        const int StreakCount = 520; const float StreakBox = 420f;
        readonly List<SpriteDef> streaks = new(); Mesh streakMesh; Material streakMat; Transform streakRoot; MeshRenderer streakR;
        Material heatMat; Transform heatT; float heat; Color heatAir = Color.white;
        public static float Reentry { get; private set; }   // 0..1, for audio
        Material flashMat; Transform flashT; float flashAge = 9; float flashSize;
        readonly List<(Transform t, Material m, float age, float size)> bursts = new();
        Material burstTemplate; Mesh burstMesh;
        Volume post; ChromaticAberration chroma; LensDistortion lens; MotionBlur blur; ColorAdjustments exposure;
        float fov = 60, pull, kick, lastSpeed, tunnel, shakeT;
        Vector3 lastVel; Color[] palette = { Color.white };
        StarSystem paletteFor;
        readonly Dictionary<Material, Color> sailBase = new();
        readonly System.Random rnd = new(7);

        void Awake() { Instance = this; RenderPipelineManager.beginCameraRendering += BeforeCamera; }
        void BeforeCamera(ScriptableRenderContext ctx, Camera cam) { if (streakRoot && cam == Camera.main) streakRoot.position = cam.transform.position; }

        void Start()
        {
            ShipDrive.JumpEvent += OnJump;
            if (!SpriteKit.Available) return;
            streakRoot = new GameObject("Rastos de estrelas").transform; DontDestroyOnLoad(streakRoot.gameObject);
            for (int i = 0; i < StreakCount; i++) streaks.Add(new SpriteDef { Pos = RandomInBox(), Size = Range(.25f, .8f), Color = Color.white, Streak = Range(.5f, 1f), Cell = -1 });
            streakMesh = SpriteKit.Build(streaks); streakMat = SpriteKit.Material(SpriteKit.Streak(), Color.white, 0f);
            streakR = SpriteKit.Renderer(streakRoot, "Rastos", streakMesh, streakMat);

            var star = SpriteKit.Star(128);
            flashMat = SpriteKit.Material(star, Color.white, 0f);
            flashT = SpriteKit.Renderer(streakRoot, "Clarão do salto", SpriteKit.Build(new[] { new SpriteDef { Size = 1, Color = Color.white, Cell = -1 } }), flashMat).transform;
            burstTemplate = SpriteKit.Material(star, Color.white, 0f);
            heatMat = SpriteKit.Material(SpriteKit.Halo(.12f, .25f), Color.white, 0f);
            heatT = SpriteKit.Renderer(null, "Calor de reentrada", SpriteKit.Build(new[] { new SpriteDef { Size = 1, Color = Color.white, Cell = -1 } }), heatMat).transform;
            DontDestroyOnLoad(heatT.gameObject);
            burstMesh = SpriteKit.Build(new[] { new SpriteDef { Size = 1, Color = Color.white, Cell = -1 } });

            var go = new GameObject("Pós-processamento de velocidade"); DontDestroyOnLoad(go);
            post = go.AddComponent<Volume>(); post.isGlobal = true; post.priority = 60; post.weight = 1;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>(); post.sharedProfile = prof;
            chroma = prof.Add<ChromaticAberration>(true); chroma.intensity.Override(0);
            lens = prof.Add<LensDistortion>(true); lens.intensity.Override(0); lens.scale.Override(1);
            blur = prof.Add<MotionBlur>(true); blur.intensity.Override(0);
            exposure = prof.Add<ColorAdjustments>(true); exposure.postExposure.Override(-.4f); exposure.postExposure.overrideState = false;
        }

        void OnDestroy() { ShipDrive.JumpEvent -= OnJump; RenderPipelineManager.beginCameraRendering -= BeforeCamera; }

        float Range(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
        Vector3 RandomInBox() => new Vector3(Range(-1, 1), Range(-1, 1), Range(-1, 1)) * StreakBox;

        void OnJump(ShipNet ship, bool entered)
        {
            if (ship == null || !SpriteKit.Available) return;
            if (ship.LocalPiloting) { flashAge = 0; flashSize = entered ? 1 : .7f; kick = entered ? 1.6f : 1f; }
            else Burst(ship.transform.position, ship.Model != null ? ship.Model.Scale * 14 * 5 : 150, entered);
        }

        void Burst(Vector3 pos, float size, bool entered)
        {
            var m = new Material(burstTemplate);
            m.SetColor("_Tint", entered ? new Color(.7f, .8f, 1f) : new Color(1f, .8f, .5f));
            var t = SpriteKit.Renderer(null, "Clarão de salto", burstMesh, m).transform; t.position = pos;   // a root object, so the floating origin carries it
            bursts.Add((t, m, 0, size));
        }

        void LateUpdate()
        {
            var cam = Camera.main; if (!cam) return;
            var rig = CameraRig.Instance;
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            var ship = LocalShip;
            bool helm = ship != null && rig != null && rig.CurrentMode == CameraRig.Mode.Ship && rig.Target != null;
            UpdatePalette();

            Vector3 vel = helm ? ship.Velocity : DebugActive ? debugVel : Vector3.zero;
            float speed = vel.magnitude;
            var drive = helm ? ship.Drive : null;
            bool travel = drive != null && drive.Phase == JumpPhase.Travel || !helm && DebugActive && debugTravel;
            bool spool = drive != null && drive.Phase == JumpPhase.Spool;
            float neb = Nebulae.Instance ? Nebulae.Instance.CurrentDensity : 0;

            // forward acceleration felt by the camera (positive = pushed back into the seat)
            var fwd = helm ? ship.transform.rotation * Vector3.back : Vector3.forward;
            float accel = helm ? Vector3.Dot(vel - lastVel, fwd) / dt : 0;
            lastVel = vel; lastSpeed = speed;
            float accelN = Mathf.Clamp(accel / Mathf.Max(30f, speed * .5f + 30f), -1, 1);

            // ---- re-entry: a plasma glow on the bow, orange streaks, rumble ----
            float air = helm ? Atmo.Depth(ship.transform.position, out heatAir) : 0;
            float wantHeat = air > 0 ? Mathf.Clamp01((speed - 220f) / 900f) * Mathf.Clamp01(air * 3f) : 0;
            heat = Mathf.MoveTowards(heat, wantHeat, dt * 1.5f); Reentry = heat;
            if (heatT)
            {
                heatT.gameObject.SetActive(heat > .01f);
                if (heat > .01f)
                {
                    float len = rig.ShipLength;
                    heatT.position = ship.transform.position + (speed > 1 ? vel / speed : fwd) * len * .55f;
                    var hc = Color.Lerp(new Color(1f, .55f, .2f), Color.Lerp(heatAir, Color.white, .5f), .3f); hc.a = 1;
                    heatMat.SetColor("_Tint", hc);
                    heatMat.SetFloat("_Intensity", heat * (2.2f + Mathf.PerlinNoise(Time.time * 9, 0) * .8f));
                    SpriteKit.Build(new[] { new SpriteDef { Size = len * (.35f + heat * .45f), Color = Color.white, Cell = -1 } }, heatT.GetComponent<MeshFilter>().sharedMesh);
                }
            }

            // ---- field of view ----
            float target = 60;
            if (helm)
            {
                float boost = drive.Tier == DriveTier.Impulso ? Mathf.Max(0, ship.ThrustLevel) : 0;
                target += boost * 9 + drive.SailOpen * 7 + Mathf.Clamp01(Mathf.Log10(1 + speed / 100f) / 3f) * 5;
                if (spool) target -= drive.Spool * 6;
                if (travel) target += 26 * Mathf.Clamp01(drive.Level * 1.5f);
            }
            fov = Mathf.Lerp(fov, target, 1 - Mathf.Exp(-dt * (travel || flashAge < .3f ? 6 : 2.5f)));
            cam.fieldOfView = fov;

            // ---- camera lag and shake (ship mode only; on foot the rig is left alone) ----
            if (helm)
            {
                float ship14 = rig.ShipLength;
                pull = Mathf.Lerp(pull, Mathf.Max(0, accelN) * ship14 * .22f + (travel ? ship14 * .25f : 0) - (spool ? ship14 * .08f * drive.Spool : 0), 1 - Mathf.Exp(-dt * 3));
                cam.transform.position += ship.transform.rotation * new Vector3(0, -pull * .12f, pull);

                kick = Mathf.Max(0, kick - dt * 2.2f);
                float amp = Mathf.Max(0, ship.ThrustLevel) * (drive.Tier == DriveTier.Impulso ? .35f : .08f)
                          + (spool ? drive.Spool * drive.Spool * .9f : 0) + (travel ? .3f : 0) + kick * 1.4f + neb * .35f
                          + drive.SailOpen * .05f + heat * .8f;
                shakeT += dt * (6 + amp * 10);
                var e = new Vector3(Mathf.PerlinNoise(shakeT, .3f) - .5f, Mathf.PerlinNoise(.7f, shakeT) - .5f, (Mathf.PerlinNoise(shakeT * .7f, shakeT * .7f) - .5f) * .6f) * amp * 1.6f;
                cam.transform.rotation *= Quaternion.Euler(e);
            }

            // ---- streaks ----
            if (streakR)
            {
                float app = travel ? 1400f : ApparentSpeed(speed);
                float vis = travel ? 1 : Mathf.Max(Mathf.Clamp01((speed - 120f) / 900f), heat);
                tunnel = Mathf.MoveTowards(tunnel, travel ? 1 : 0, dt * 1.5f);
                if (!helm && DebugActive && debugTravel) tunnel = 1;
                streakR.enabled = vis > .01f && (helm || DebugActive);
                if (streakR.enabled) StepStreaks(cam.transform.position, speed > 1 ? vel / speed : fwd, app, dt);
                float len = Mathf.Lerp(app * .09f, app * .16f, tunnel);
                streakMat.SetVector("_Stretch", new Vector4(-(speed > 1 ? vel / speed : fwd).x, -(speed > 1 ? vel / speed : fwd).y, -(speed > 1 ? vel / speed : fwd).z, len));
                streakMat.SetFloat("_Intensity", vis * Mathf.Lerp(1.6f, 2.7f, tunnel) * (1 - neb * .5f) * (1 + heat * 1.5f));
                streakMat.SetColor("_Tint", Color.Lerp(Color.white, new Color(1f, .6f, .3f), heat));
                streakRoot.position = cam.transform.position;
            }

            // ---- flash and post ----
            flashAge += dt;
            if (flashMat)
            {
                float f = Mathf.Exp(-flashAge * 5f) * flashSize;
                flashMat.SetFloat("_Intensity", f * 18f);
                flashT.gameObject.SetActive(f > .01f);
                flashT.position = cam.transform.position + cam.transform.forward * 60f;
                SpriteKit.Build(new[] { new SpriteDef { Size = 40f + flashAge * 220f, Color = new Color(1f, .9f, .75f), Cell = -1 } }, flashT.GetComponent<MeshFilter>().sharedMesh);
            }
            if (post)
            {
                float extreme = helm ? Mathf.Clamp01(Mathf.Log10(1 + speed / 2000f) / 1.6f) : 0;
                chroma.intensity.value = Mathf.Clamp01(extreme * .35f + tunnel * .55f + (spool ? drive.Spool * .2f : 0) + kick * .2f + heat * .3f);
                lens.intensity.value = Mathf.Clamp(-(tunnel * .28f + extreme * .06f) + (spool ? drive.Spool * .12f : 0), -1, 1);
                blur.intensity.value = tunnel * .6f;
                float fl = Mathf.Exp(-flashAge * 4f) * flashSize;
                exposure.postExposure.overrideState = fl > .01f;
                exposure.postExposure.value = -.4f + fl * 2.2f;
            }

            // ---- solar sails drink the starlight: they glow warmer as they open in cruise, and flicker while the jump drive charges ----
            foreach (var s in ShipNet.All)
            {
                if (!s || s.Model == null || s.Model.SailMat == null) continue;
                var m = s.Model.SailMat;
                if (!sailBase.TryGetValue(m, out var baseCol)) { baseCol = m.HasProperty("_EmissiveColor") ? m.GetColor("_EmissiveColor") : Color.black; sailBase[m] = baseCol; }
                var d = s.Drive; float glow = d.SailOpen * .35f + d.Spool * (.15f + .1f * Mathf.Sin(Time.time * 30)) + (d.Phase == JumpPhase.Travel ? .4f : 0);
                var want = baseCol + new Color(1f, .72f, .35f) * glow;
                var cur = m.GetColor("_EmissiveColor");
                if ((cur - want).maxColorComponent > .002f || (want - cur).maxColorComponent > .002f) m.SetColor("_EmissiveColor", Color.Lerp(cur, want, 1 - Mathf.Exp(-dt * 4)));
            }

            // ---- bursts left by other ships ----
            for (int i = bursts.Count - 1; i >= 0; i--)
            {
                var (t, m, age, size) = bursts[i]; age += dt;
                if (age > 1.6f || !t) { if (t) Destroy(t.gameObject); Destroy(m); bursts.RemoveAt(i); continue; }
                float f = Mathf.Exp(-age * 3f);
                m.SetFloat("_Intensity", f * 25f);
                t.localScale = Vector3.one * size * (1 + age * 3);
                bursts[i] = (t, m, age, size);
            }
        }

        /// <summary>Fill the whole streak volume at once (for a still shot of the current debug speed).</summary>
        void Prewarm()
        {
            if (!streakR) return;
            UpdatePalette();
            bool travel = debugTravel; tunnel = travel ? 1 : 0;
            var dir = debugVel.sqrMagnitude > 1 ? debugVel.normalized : Vector3.forward;
            var side = Vector3.Cross(dir, Mathf.Abs(dir.y) < .9f ? Vector3.up : Vector3.right).normalized; var up = Vector3.Cross(side, dir);
            for (int i = 0; i < streaks.Count; i++)
            {
                var s = streaks[i]; float a = Range(0, Mathf.PI * 2);
                float rr = travel ? Range(30f, 160f) : Mathf.Sqrt(Range(.02f, 1f)) * StreakBox;
                s.Pos = dir * Range(-1f, 1f) * StreakBox + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * rr;
                var c = palette[rnd.Next(palette.Length)]; if (travel) c = Color.Lerp(c, Color.HSVToRGB(Range(.5f, .95f), .7f, 1), .7f); c.a = 1; s.Color = c;
                streaks[i] = s;
            }
            StepStreaks(Vector3.zero, dir, 0, 0);
            float app = travel ? 1400f : ApparentSpeed(debugVel.magnitude);
            streakR.enabled = true;
            streakMat.SetVector("_Stretch", new Vector4(-dir.x, -dir.y, -dir.z, Mathf.Lerp(app * .09f, app * .16f, tunnel)));
            streakMat.SetFloat("_Intensity", (travel ? 1 : Mathf.Clamp01((debugVel.magnitude - 120f) / 900f)) * Mathf.Lerp(1.6f, 2.7f, tunnel));
            if (post) { chroma.intensity.value = travel ? .55f : .1f; lens.intensity.value = travel ? -.28f : 0; }
        }

        void StepStreaks(Vector3 cp, Vector3 dir, float app, float dt)
        {
            var verts = new Vector3[streaks.Count * 4]; var cols = new Color[streaks.Count * 4];
            var side = Vector3.Cross(dir, Mathf.Abs(dir.y) < .9f ? Vector3.up : Vector3.right).normalized; var up = Vector3.Cross(side, dir);
            float half = StreakBox;
            for (int i = 0; i < streaks.Count; i++)
            {
                var s = streaks[i];
                var p = s.Pos - dir * app * dt;   // camera-relative: the field rushes backward
                float along = Vector3.Dot(p, dir);
                bool respawn = along < -half || p.sqrMagnitude > half * half * 3.2f;
                if (!respawn && tunnel > .5f) { var perp = p - dir * along; if (perp.sqrMagnitude < 25f * 25f) respawn = true; }
                if (respawn)
                {
                    float a = Range(0, Mathf.PI * 2);
                    float rr = tunnel > .5f ? Range(30f, 160f) : Mathf.Sqrt(Range(.02f, 1f)) * half;
                    p = dir * Range(.3f, 1f) * half + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * rr;
                    var c = palette[rnd.Next(palette.Length)];
                    if (tunnel > .5f) c = Color.Lerp(c, Color.HSVToRGB(Mathf.Repeat(.55f + Time.time * .03f + a / 6.283f * .35f, 1), .7f, 1), .7f);
                    c.a = 1; s.Color = c;
                }
                s.Pos = p; streaks[i] = s;
                for (int k = 0; k < 4; k++) { verts[i * 4 + k] = p; cols[i * 4 + k] = s.Color; }
            }
            streakMesh.vertices = verts; streakMesh.colors = cols;
            streakMesh.bounds = new Bounds(Vector3.zero, Vector3.one * StreakBox * 6);
        }

        void UpdatePalette()
        {
            var U = Universe.Instance;
            if (U == null || !U.Ready || U.Sys == paletteFor) return;
            paletteFor = U.Sys;
            var p = U.Sys.NebulaPalette;
            palette = new[] { Color.white, new Color(.85f, .92f, 1f), Color.Lerp(p[0], Color.white, .5f), Color.Lerp(p[1], Color.white, .55f), Color.Lerp(p[2], Color.white, .5f), new Color(1f, .9f, .7f) };
        }
    }
}

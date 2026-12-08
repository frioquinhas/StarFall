// The global "painted adventure film" look, layered on the volume and lights Universe sets up:
//  - real sun shadows: 4 cascades, 2K map, contact shadows on the sun, micro-shadowing, SSAO
//  - screen-space reflections on smooth surfaces (brass, lacquer, water, glass)
//  - a grade with warm golden lights against cool blue-violet shadows (instead of one orange wash)
//  - a full-screen painted pass (Resources/Starfall/Shaders/PaintedFilter.shader): brush strokes, warm ink
//    outlines, canvas grain, and aerial haze inside a planet's air (HDRP's height fog cannot be used: it assumes
//    a flat world with "up" = +Y and blacked out the sun on our round planets)
//  - on planets the shadowless fill light becomes a sky light, so shade is blue-violet instead of black
// Everything lives here so the other systems only need one call: CinematicLook.Apply(...).
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.World
{
    [DefaultExecutionOrder(100)]   // after Universe, so the sky-light override below wins
    public sealed class CinematicLook : MonoBehaviour
    {
        public static CinematicLook Instance { get; private set; }

        VolumeProfile prof;
        CustomPassVolume passVol;
        Material painted;
        Light fill, sunLight, camFill; Color fillColor; float fillIntensity;
        IndirectLightingController indirect;
        bool castersFixed;
        Color haze; float hazeDensity;
        Fog dayFog; WhiteBalance dayWb; Color sunBase;
        Vector4 skyK, nebK; Vector3 skyUp = Vector3.up, skySun = Vector3.up, skyRight = Vector3.forward; Color skyTint = Color.white; Vector2 cloudOff;

        // tuning (kept as fields so they are easy to tweak from the inspector while playing)
        [Range(0, 1)] public float brush = .4f;
        public float brushRadius = 2.2f;
        [Range(0, 1)] public float ink = .5f;
        public float inkFar = 1500f;
        public float grain = .03f;
        public bool paintedPass = true;
        [Range(0, 1)] public float cloudCover = .85f;   // painted cumulus inside a planet's air
        [Range(0, 1)] public float spaceSky = .8f;      // richer, brighter nebulae behind ships in space
        [Range(0, 2)] public float nebula = .8f;          // painted nebula behind everything in space (concept frames 1 and 4)
        public float spaceFill = 1.1f;                    // violet nebula light on the shade side of ships in space (lux)
        public float rimLight = 2.6f;                     // warm golden back light that outlines ships in space (lux)
        Light rim;
        public bool dayShafts = false;   // HDRP volumetric fog darkened everything on the PC (forest-after vs forest-nofog, 2026-12-07): off

        public static void Apply(Transform root, VolumeProfile prof, Light sun, Light fill)
        {
            var go = new GameObject("Visual de filme pintado"); go.transform.SetParent(root, false);
            var look = go.AddComponent<CinematicLook>();
            look.prof = prof;
            look.Configure(sun, fill);
            Instance = look;
        }

        void OnDestroy() { if (Instance == this) Instance = null; if (painted) Destroy(painted); }

        void Configure(Light sun, Light fillLight)
        {
            fill = fillLight; sunLight = sun; if (sun) sunBase = sun.color;
            // softer, cooler light balance: Universe's camera light (45 klm) and 3x indirect boost flattened every
            // shadow and blew out the ground near the camera; the fill turns cool blue-violet against the warm sun
            if (fill) { fill.color = new Color(.5f, .56f, .92f); fill.intensity = 0f; fillColor = fill.color; fillIntensity = 0f; }
            foreach (var l in transform.parent.GetComponentsInChildren<Light>(true))
                if (l.type == LightType.Point && l.name.StartsWith("Luz da c")) { camFill = l; camFill.color = new Color(1f, .86f, .7f); }
            prof.TryGet(out indirect);
            if (indirect != null) indirect.reflectionLightingMultiplier.Override(1.2f);

            // ---------- shadows
            if (sun && sun.TryGetComponent<HDAdditionalLightData>(out var sd))
            {
                sd.SetShadowResolution(2048);
                sd.useContactShadow.useOverride = true; sd.useContactShadow.@override = true;
            }
            if (!prof.TryGet<HDShadowSettings>(out var sh)) sh = prof.Add<HDShadowSettings>(true);
            sh.maxShadowDistance.Override(900f);
            sh.cascadeShadowSplitCount.Override(4);
            sh.cascadeShadowSplit0.Override(.025f);
            sh.cascadeShadowSplit1.Override(.08f);
            sh.cascadeShadowSplit2.Override(.25f);
            sh.cascadeShadowBorder3.Override(.2f);

            var cs = prof.Add<ContactShadows>(true);
            cs.enable.Override(true); cs.length.Override(.2f); cs.opacity.Override(.85f);
            cs.maxDistance.Override(60f); cs.fadeDistance.Override(15f); cs.distanceScaleFactor.Override(.6f);

            var ms = prof.Add<MicroShadowing>(true); ms.enable.Override(true); ms.opacity.Override(.75f);

            var ao = prof.Add<ScreenSpaceAmbientOcclusion>(true);
            ao.intensity.Override(1.3f); ao.radius.Override(1.4f); ao.directLightingStrength.Override(.25f);

            // ---------- reflections
            var ssr = prof.Add<ScreenSpaceReflection>(true);
            ssr.enabled.Override(true); ssr.reflectSky.Override(true); ssr.screenFadeDistance.Override(.15f);

            // ---------- grade: warm light, cool shadow (painted film), richer colour, gentle glow
            if (prof.TryGet<SplitToning>(out var st))
            {
                st.shadows.Override(new Color(.36f, .44f, .66f));
                st.highlights.Override(new Color(1f, .84f, .6f));
                st.balance.Override(-8f);
            }
            var smh = prof.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(.95f, .98f, 1.12f, .03f));   // lifted: shade read as black in the concept comparison
            smh.midtones.Override(new Vector4(1.02f, 1f, .97f, 0f));
            smh.highlights.Override(new Vector4(1.05f, 1f, .9f, 0f));
            if (prof.TryGet<ColorAdjustments>(out var ca)) ca.saturation.Override(20f);
            if (prof.TryGet<Bloom>(out var bloom))
            {
                bloom.intensity.Override(.22f); bloom.threshold.Override(1.15f); bloom.scatter.Override(.72f);   // engines, lamps and the star glow like the concept frames (2026-12-07)
                bloom.tint.Override(new Color(1f, .9f, .78f));
            }
            // daytime air: volumetric fog only for sun shafts in forests and valleys. Uniform density (height range
            // far beyond any planet, so the flat-world "up" never matters), constant colour (the HDRI ambient is black
            // space and would paint the fog black), faded by mean free path (never by weight: see HDRP gotchas)
            if (!prof.TryGet<Fog>(out dayFog)) dayFog = prof.Add<Fog>(true);
            dayFog.enabled.Override(false);
            dayFog.colorMode.Override(FogColorMode.ConstantColor);
            dayFog.baseHeight.Override(-1e7f); dayFog.maximumHeight.Override(1e7f);
            dayFog.meanFreePath.Override(1e6f); dayFog.maxFogDistance.Override(2500f);
            dayFog.enableVolumetricFog.Override(true);
            dayFog.albedo.Override(new Color(1f, .9f, .74f));
            dayFog.anisotropy.Override(.6f);
            dayFog.depthExtent.Override(220f);
            dayWb = prof.Add<WhiteBalance>(true); dayWb.temperature.Override(0f); dayWb.tint.Override(0f);
            if (sun && sun.TryGetComponent<HDAdditionalLightData>(out var sd0)) { sd0.affectsVolumetric = true; sd0.volumetricDimmer = 1f; }

            // ---------- golden rim light for space (from behind the subject toward the camera every frame, so it only catches edges)
            var rgo = new GameObject("Luz de recorte"); rgo.transform.SetParent(transform, false);
            rim = rgo.AddComponent<Light>(); rim.type = LightType.Directional; rim.color = new Color(1f, .76f, .42f);
            rim.intensity = 0f; rim.shadows = LightShadows.None; rim.enabled = false;
            if (!rgo.TryGetComponent<HDAdditionalLightData>(out var rd)) rd = rgo.AddComponent<HDAdditionalLightData>();
            // the fake fill and rim must not light the nebula fog around the camera (it turned the whole sky flat violet)
            rd.affectsVolumetric = false;
            if (fill && fill.TryGetComponent<HDAdditionalLightData>(out var fd)) fd.affectsVolumetric = false;

            // ---------- painted pass
            var shader = Shader.Find("Starfall/PaintedFilter");
            if (shader != null && shader.isSupported)
            {
                painted = new Material(shader) { hideFlags = HideFlags.DontSave };
                var pgo = new GameObject("Passe pintado"); pgo.transform.SetParent(transform, false);
                passVol = pgo.AddComponent<CustomPassVolume>();
                passVol.isGlobal = true;
                passVol.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
                var pp = passVol.AddPassOfType<PaintedPass>();
                pp.name = "Filme pintado";
                pp.material = painted;
            }
            else Debug.LogWarning("[Starfall] Shader Starfall/PaintedFilter em falta: o visual pintado fica desligado.");
        }

        // inside a planet's air: sky light from above and aerial haze, strongest low down by day
        void UpdateAir(Camera cam)
        {
            var U = Universe.Instance; float air = 0, day = 0, dayAir = 0; Color tint = Color.white; Vector3 up = Vector3.up;
            if (U && U.Ready && cam && U.Sys != null)
            {
                var cp = cam.transform.position;
                var b = U.Nearest(cp, out float alt);
                if (b != null && !b.IsStar && b.Planet != null)
                {
                    // same "standing in daylight" measure Universe uses for its exposure
                    if (alt < b.Radius * .3f && U.Star != null)
                    {
                        var u0 = (cp - b.Center).normalized; var s0 = (U.Star.Center - cp).normalized;
                        float d0 = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.1f, .35f, Vector3.Dot(u0, s0)));
                        dayAir = d0 * (1 - Mathf.SmoothStep(0, 1, alt / (b.Radius * .3f)));
                    }
                    var T = Starfall.Gen.SystemGenerator.Types[b.Planet.Type];
                    float top = b.Radius * .07f;
                    if (T.HasAtmo && alt < top)
                    {
                        up = (cp - b.Center).normalized;
                        var sunDir = U.Star != null ? (U.Star.Center - cp).normalized : Vector3.up;
                        day = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.12f, .25f, Vector3.Dot(up, sunDir)));
                        air = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(alt / top));
                        tint = T.Atmo;
                        skySun = sunDir;
                        // planet-fixed tangent frame for the painted clouds; the offset is in cloud units (~2.5 km)
                        var rt = Vector3.Cross(up, Vector3.forward); if (rt.sqrMagnitude < .01f) rt = Vector3.Cross(up, Vector3.right);
                        skyRight = rt.normalized;
                        var fw = Vector3.Cross(skyRight, up);
                        var rel = cp - b.Center;
                        float ox = Vector3.Dot(rel, Vector3.Cross(up, fw).normalized) / 2500f, oy = Vector3.Dot(rel, fw.normalized) / 2500f;
                        cloudOff = new Vector2(ox - 256f * Mathf.Floor(ox / 256f), oy - 256f * Mathf.Floor(oy / 256f));
                    }
                }
            }
            if (indirect != null) indirect.indirectDiffuseLightingMultiplier.value = Mathf.Lerp(1.6f, 1.5f, dayAir);
            // no camera light. In space (2026-12-08, Pedro: "make it exactly like the concept"): the concept frames light
            // ships with a warm star key, a violet light from the nebula on the shade side and a golden rim.
            float space = 1f - air;
            if (camFill) { camFill.intensity = 0; camFill.enabled = false; }
            // the shadowless fill becomes the sky light: from overhead (a little off-vertical so shapes read), tinted
            // with the air by day and a deep moonlit blue at night, so the ground is never pitch black
            if (fill)
            {
                if (air > .001f)
                {
                    var side = Vector3.Cross(up, Vector3.right); if (side.sqrMagnitude < .01f) side = Vector3.Cross(up, Vector3.forward);
                    var skyDir = Quaternion.LookRotation(-up + side.normalized * .45f);
                    fill.transform.rotation = Quaternion.Slerp(fill.transform.rotation, skyDir, air);
                    var dayTint = Color.Lerp(tint, new Color(.92f, .94f, .78f), .7f);   // warm green-gold sky light, not cold blue
                    var nightTint = new Color(.38f, .45f, .95f);
                    fill.color = Color.Lerp(fillColor, Color.Lerp(nightTint, dayTint, day), air);
                    fill.intensity = Mathf.Lerp(fillIntensity, Mathf.Lerp(1.4f, 3.8f, day), air);   // ~1.75x: shade sides of trunks, rocks and the pirate were near black
                }
                else
                {
                    fill.color = new Color(.62f, .44f, 1f);
                    fill.intensity = spaceFill * space;
                    if (sunLight) fill.transform.rotation = Quaternion.LookRotation(-sunLight.transform.forward + Vector3.up * .3f);
                }
                fill.enabled = fill.intensity > .001f;
            }
            // haze (display colour, the pass runs after tone mapping): pale air tint by day, deep violet at night
            var dayHaze = Color.Lerp(tint, new Color(1f, .86f, .62f), .72f);   // golden aerial haze by day
            var nightHaze = new Color(.09f, .09f, .2f);
            haze = Color.Lerp(nightHaze, dayHaze, day); haze.a = air * Mathf.Lerp(.15f, .3f, day);   // light touch: the planet's Atmosphere.shader now hazes the terrain too (2026-12-07)
            hazeDensity = 1f / 5000f;
            skyUp = up; skyTint = tint; skyK = new Vector4(air, day, cloudCover, spaceSky); nebK = new Vector4(nebula * space, 3.7f, 0, 0);
            if (rim)
            {
                rim.intensity = rimLight * space; rim.enabled = rim.intensity > .01f;
                if (cam) rim.transform.rotation = Quaternion.LookRotation(-cam.transform.forward - cam.transform.up * .45f + cam.transform.right * .25f);   // from behind the subject, toward the camera
            }
            // sun shafts and a warmer, greener grade only by day inside the air
            float shafts = air * day;
            if (dayFog != null)
            {
                dayFog.enabled.value = dayShafts && shafts > .02f;
                dayFog.meanFreePath.value = Mathf.Lerp(20000f, 1800f, shafts);
                var fc = Color.Lerp(tint, new Color(.86f, .9f, .98f), .5f) * .9f;
                dayFog.color.value = fc;
            }
            // the sun warms up inside the air by day (light through more atmosphere), back to the star colour in space
            if (sunLight) sunLight.color = Color.Lerp(sunBase, new Color(1f, .9f, .75f), air * day);
            if (dayWb != null) { dayWb.temperature.value = 12f * shafts; dayWb.tint.value = -4f * shafts; }
        }

        // glowing and see-through things must not cast sun shadows: the sun is aimed from the star at the camera, so
        // the star sphere (and its corona) shadowed the whole view (planet ground at noon was black), and
        // transparent shells and rings cast solid shadows
        void FixCasters()
        {
            foreach (var r in transform.parent.GetComponentsInChildren<Renderer>(true))
            {
                var m = r.sharedMaterial; if (!m) continue;
                bool unlit = m.shader && (m.shader.name.Contains("Unlit") || m.shader.name.StartsWith("Starfall/"));
                if (unlit || m.renderQueue >= 2500) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            // the port's lamps (120-260 klm each) washed the whole station in one orange glare: keep them as warm
            // pools of light, not floodlights
            foreach (var l in transform.parent.GetComponentsInChildren<Light>(true))
                if (l.type == LightType.Point && l != camFill && l.intensity > 50000f) l.intensity *= .6f;
        }

#if UNITY_EDITOR
        void Start()
        {
            // test switch for unattended screenshot runs (AutoTest/look_debug.txt), never in builds
            var p = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "AutoTest", "look_debug.txt"));
            var dbg = System.IO.File.Exists(p) ? System.IO.File.ReadAllText(p) : "";
            if (dbg.Contains("nopaint")) paintedPass = false;
            if (dbg.Contains("nofog")) dayShafts = false;
            if (dbg.Contains("nonebula")) nebula = 0f;
            if (dbg.Contains("nospacelight")) { spaceFill = 0f; rimLight = 0f; }
        }
#endif

        void LateUpdate()
        {
            var cam = Camera.main;
            UpdateAir(cam);
            if (!castersFixed && Universe.Instance && Universe.Instance.Ready) { castersFixed = true; FixCasters(); }
            if (passVol)
            {
                if (passVol.targetCamera != cam) passVol.targetCamera = cam;
                passVol.enabled = paintedPass;
            }
            if (painted)
            {
                painted.SetFloat("_Brush", brush); painted.SetFloat("_Radius", brushRadius);
                painted.SetFloat("_Ink", ink); painted.SetFloat("_InkFar", inkFar); painted.SetFloat("_Grain", grain);
                painted.SetColor("_Haze", haze); painted.SetFloat("_HazeDensity", hazeDensity);
                painted.SetVector("_SkyK", skyK); painted.SetVector("_Up", skyUp); painted.SetVector("_SunDir", skySun);
                painted.SetVector("_Right", skyRight); painted.SetColor("_SkyTint", skyTint);
                painted.SetVector("_CloudOff", cloudOff); painted.SetVector("_NebK", nebK);
            }
        }
    }
}

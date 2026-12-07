// Turntable screenshots of the art models, in Edit mode, so models can be judged in HDRP without playing.
// Write AutoTest/art_request.txt with a new id; results go to AutoTest/art_out/<id>/*.jpg and art_status.txt.
// Lines:
//   id <text>
//   model <Resources path under StarfallArt, e.g. Ships/Galeao> [faction Livre|Coroa|Companhia|Irmandade] [scale <m per unit>]
//   char <kind> [anim <clip> <time>]      (characters, posed with a sampled clip)
//   light warm|cool|night                  (key light preset)
//   shot <name> <yaw> <pitch> <distance> [targetY] [fov]
//   size <w> <h>
using System.Collections.Generic;
using System.IO;
using System.Text;
using Starfall.Art;
using Starfall.Gen;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.EditorTools
{
    [InitializeOnLoad]
    static class ArtShots
    {
        static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AutoTest"));
        static double next;
        static string lastId;

        static ArtShots() { EditorApplication.update += Tick; }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < next) return;
            next = EditorApplication.timeSinceStartup + 3;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            string req = Path.Combine(Root, "art_request.txt");
            if (!File.Exists(req)) return;
            string[] lines;
            try { lines = File.ReadAllLines(req); } catch { return; }
            string id = null;
            foreach (var l in lines) if (l.StartsWith("id ")) id = l.Substring(3).Trim();
            if (id == null || id == lastId) return;
            string doneMark = Path.Combine(Root, "art_out", id, "done.txt");
            if (File.Exists(doneMark)) { lastId = id; return; }
            lastId = id;
            var log = new StringBuilder();
            try { Run(id, lines, log); }
            catch (System.Exception e) { log.AppendLine("EXCEPTION " + e); }
            Directory.CreateDirectory(Path.Combine(Root, "art_out", id));
            File.WriteAllText(doneMark, log.ToString());
            File.WriteAllText(Path.Combine(Root, "art_status.txt"), $"{id} done {System.DateTime.Now:HH:mm:ss}\n{log}");
        }

        [MenuItem("Starfall/Arte/Tirar fotos (art_request.txt)")]
        static void RunNow() { lastId = null; next = 0; Tick(); }

        static void Run(string id, string[] lines, StringBuilder log)
        {
            string outDir = Path.Combine(Root, "art_out", id);
            Directory.CreateDirectory(outDir);
            var temp = new List<Object>();
            var rootGo = new GameObject("__ArtShots") { hideFlags = HideFlags.DontSave };
            rootGo.transform.position = new Vector3(0, 5000, 0);   // away from whatever scene is open
            temp.Add(rootGo);
            int w = 1600, h = 900;
            string lightPreset = "warm";
            GameObject subject = null;
            float targetH = 0;
            try
            {
                foreach (var raw in lines)
                {
                    var l = raw.Trim(); if (l.Length == 0 || l.StartsWith("#")) continue;
                    var p = l.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                    switch (p[0])
                    {
                        case "size": w = int.Parse(p[1]); h = int.Parse(p[2]); break;
                        case "light": lightPreset = p[1]; break;
                        case "model":
                        {
                            var f = Faction.Livre; float scale = 1;
                            for (int i = 2; i + 1 < p.Length; i += 2)
                            {
                                if (p[i] == "faction") System.Enum.TryParse(p[i + 1], out f);
                                if (p[i] == "scale") scale = float.Parse(p[i + 1], System.Globalization.CultureInfo.InvariantCulture);
                            }
                            if (subject) Object.DestroyImmediate(subject);
                            if (p[1].StartsWith("Ships/"))
                            {
                                var holder = new GameObject("ship"); holder.transform.SetParent(rootGo.transform, false);
                                System.Enum.TryParse(p[1].Substring(6), out ShipClass cls);
                                var art = ArtLibrary.Ship(cls, f, holder.transform, scale);
                                subject = holder;
                                log.AppendLine(art ? $"ship {p[1]} ok, markers {art.Markers.Count}, sails {art.SailRenderers.Count}" : $"ship {p[1]} MISSING");
                            }
                            else
                            {
                                var asset = ArtLibrary.Model(p[1]);
                                if (!asset) { log.AppendLine("missing " + p[1]); break; }
                                subject = (GameObject)Object.Instantiate(asset, rootGo.transform, false);
                                subject.transform.localScale = Vector3.one * scale;
                                ArtLibrary.ApplyMaterials(subject, f);
                                log.AppendLine("model " + p[1] + " ok");
                            }
                            break;
                        }
                        case "char":
                        {
                            if (subject) Object.DestroyImmediate(subject);
                            var asset = ArtLibrary.Model("Characters/" + p[1]);
                            if (!asset) { log.AppendLine("missing char " + p[1]); break; }
                            subject = (GameObject)Object.Instantiate(asset, rootGo.transform, false);
                            ArtLibrary.ApplyMaterials(subject, Faction.Livre);
                            if (p.Length >= 5 && p[2] == "anim")
                            {
                                if (CharacterArt.Clips.TryGetValue(p[3], out var clip))
                                {
                                    clip.SampleAnimation(CharacterArt.AnimRoot(subject.transform).gameObject, float.Parse(p[4], System.Globalization.CultureInfo.InvariantCulture));
                                    var bs = AnimationUtility.GetCurveBindings(clip);
                                    int found = 0; string first = "";
                                    foreach (var bnd in bs) { if (first == "") first = bnd.path; if (bnd.path == "" || CharacterArt.AnimRoot(subject.transform).Find(bnd.path)) found++; }
                                    log.AppendLine($"  clip {clip.name}: {bs.Length} curves, {found} bound, first '{first}', clips {CharacterArt.Clips.Count}");
                                }
                                else log.AppendLine("  no clip " + p[3] + " (clips " + CharacterArt.Clips.Count + ")");
                            }
                            var kids = new StringBuilder();
                            foreach (Transform k in subject.transform) kids.Append(k.name).Append(' ');
                            log.AppendLine("char " + p[1] + " ok, children: " + kids);
                            foreach (var r in subject.GetComponentsInChildren<Renderer>())
                                foreach (var m in r.sharedMaterials) if (m) { log.AppendLine("  mat " + m.name + " tex " + (m.HasProperty("_BaseColorMap") && m.GetTexture("_BaseColorMap") ? m.GetTexture("_BaseColorMap").name : "-")); }
                            break;
                        }
                        case "shot":
                        {
                            if (!subject) break;
                            float yaw = F(p[2]), pitch = F(p[3]), dist = F(p[4]);
                            targetH = p.Length > 5 ? F(p[5]) : 0;
                            float fov = p.Length > 6 ? F(p[6]) : 35;
                            Shoot(rootGo, subject, lightPreset, yaw, pitch, dist, targetH, fov, w, h, Path.Combine(outDir, p[1] + ".jpg"), temp);
                            log.AppendLine("shot " + p[1]);
                            break;
                        }
                    }
                }
            }
            finally
            {
                foreach (var o in temp) if (o) Object.DestroyImmediate(o);
            }
        }

        static float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        static void Shoot(GameObject root, GameObject subject, string preset, float yaw, float pitch, float dist, float targetH, float fov, int w, int h, string path, List<Object> temp)
        {
            // volume: gradient nebula-ish sky, fixed exposure
            var volGo = new GameObject("vol") { hideFlags = HideFlags.DontSave }; volGo.transform.SetParent(root.transform, false); temp.Add(volGo);
            var vol = volGo.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 10000;
            var prof = ScriptableObject.CreateInstance<VolumeProfile>(); temp.Add(prof);
            var vis = prof.Add<VisualEnvironment>(true); vis.skyType.Override((int)SkyType.Gradient);
            var sky = prof.Add<GradientSky>(true);
            sky.top.Override(new Color(.08f, .05f, .2f)); sky.middle.Override(new Color(.45f, .22f, .38f)); sky.bottom.Override(new Color(.12f, .06f, .14f));
            sky.skyIntensityMode.Override(SkyIntensityMode.Exposure); sky.exposure.Override(0f);
            var exp = prof.Add<Exposure>(true); exp.mode.Override(ExposureMode.Fixed); exp.fixedExposure.Override(preset == "night" ? 9f : 12f);
            var fog = prof.Add<Fog>(true); fog.enabled.Override(false);
            vol.sharedProfile = prof;

            var key = new GameObject("key") { hideFlags = HideFlags.DontSave }; key.transform.SetParent(root.transform, false); temp.Add(key);
            var kl = key.AddComponent<Light>(); kl.type = LightType.Directional;
            if (!key.GetComponent<HDAdditionalLightData>()) key.AddComponent<HDAdditionalLightData>();
            kl.color = preset == "cool" ? new Color(.75f, .82f, 1f) : new Color(1f, .82f, .6f);
            kl.intensity = preset == "night" ? 400 : 6000; kl.shadows = LightShadows.Soft;
            key.transform.rotation = Quaternion.Euler(35, -140, 0);
            var rim = new GameObject("rim") { hideFlags = HideFlags.DontSave }; rim.transform.SetParent(root.transform, false); temp.Add(rim);
            var rl = rim.AddComponent<Light>(); rl.type = LightType.Directional;
            if (!rim.GetComponent<HDAdditionalLightData>()) rim.AddComponent<HDAdditionalLightData>();
            rl.color = new Color(.6f, .45f, 1f); rl.intensity = preset == "night" ? 200 : 2500; rl.shadows = LightShadows.None;
            rim.transform.rotation = Quaternion.Euler(20, 40, 0);
            // fill from the camera side (stands in for sky ambient, which edit-mode renders may not get)
            var fill = new GameObject("fill") { hideFlags = HideFlags.DontSave }; fill.transform.SetParent(root.transform, false); temp.Add(fill);
            var fl = fill.AddComponent<Light>(); fl.type = LightType.Directional;
            if (!fill.GetComponent<HDAdditionalLightData>()) fill.AddComponent<HDAdditionalLightData>();
            fl.color = new Color(.55f, .5f, .7f); fl.intensity = preset == "night" ? 200 : 3500; fl.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(pitch * .5f + 10, yaw + 25, 0);

            var b = new Bounds(subject.transform.position, Vector3.zero);
            foreach (var r in subject.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            var target = new Vector3(b.center.x, (targetH != 0 ? subject.transform.position.y + targetH : b.center.y), b.center.z);
            var camGo = new GameObject("cam") { hideFlags = HideFlags.DontSave }; camGo.transform.SetParent(root.transform, false); temp.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            var hdc = camGo.GetComponent<HDAdditionalCameraData>(); if (!hdc) hdc = camGo.AddComponent<HDAdditionalCameraData>();
            hdc.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
            hdc.backgroundColorHDR = new Color(.16f, .09f, .2f);
            cam.fieldOfView = fov; cam.nearClipPlane = .05f; cam.farClipPlane = 5000;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            camGo.transform.position = target - rot * Vector3.forward * dist;
            camGo.transform.rotation = rot;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 }; temp.Add(rt);
            cam.targetTexture = rt;
            for (int i = 0; i < 4; i++) cam.Render();   // a few frames so exposure/TAA/shadows settle
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); temp.Add(tex);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToJPG(90));
            cam.targetTexture = null;
            Object.DestroyImmediate(camGo); Object.DestroyImmediate(key); Object.DestroyImmediate(rim); Object.DestroyImmediate(volGo);
        }
    }
}

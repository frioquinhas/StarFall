// Unattended test harness for the editor, so the game can be checked while nobody is at the PC.
//  - Every 30 s (outside Play mode) it refreshes the AssetDatabase, so copied scripts compile even when Unity
//    is in the background, and writes AutoTest/status.txt (compile ok/failed, time).
//  - If AutoTest/request.txt holds a new id, it enters Play mode, starts a solo game, waits for the pirate to be
//    aboard, takes the listed screenshots with the game camera and writes them to AutoTest/out/<id>/, with a log
//    of errors and frame times, then leaves Play mode.
// request.txt format (one per line):  id <text> | seed <seed> | wait <seconds> | shot <name> <target> <yaw> <pitch> <distance>
// targets: pirate, ship, port, star, planet, wide.  Lines starting with # are ignored.
using System.Collections.Generic;
using System.IO;
using System.Text;
using Starfall.Net;
using Starfall.UI;
using Starfall.World;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Starfall.EditorTools
{
    [InitializeOnLoad]
    static class AutoTest
    {
        static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AutoTest"));
        static double nextRefresh, phaseStart, lastFrame;
        static readonly StringBuilder log = new();
        static readonly List<float> frameMs = new();
        static readonly StringBuilder compileLog = new();

        struct Shot { public string Name, Target; public float Yaw, Pitch, Dist; }

        static AutoTest()
        {
            Directory.CreateDirectory(Root);
            EditorApplication.update += Tick;
            // compile errors and warnings from our own assemblies go to AutoTest/compile.txt (the Editor.log is huge)
            CompilationPipeline.compilationStarted += _ => { lock (compileLog) compileLog.Clear(); };
            CompilationPipeline.assemblyCompilationFinished += (asm, msgs) =>
            {
                lock (compileLog)
                    foreach (var m in msgs)
                        if (m.type == CompilerMessageType.Error || (m.type == CompilerMessageType.Warning && m.file != null && m.file.Contains("Starfall")))
                            compileLog.AppendLine($"{m.type} {m.message}");
            };
            CompilationPipeline.compilationFinished += _ =>
            {
                try { lock (compileLog) File.WriteAllText(Path.Combine(Root, "compile.txt"), $"time {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{compileLog}"); } catch { }
            };
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (SessionState.GetString("sf_at_id", "") == "") return;
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert || (type == LogType.Warning && msg.Contains("[Starfall]")) || msg.StartsWith("[Starfall]"))
                    lock (log) log.AppendLine($"[{type}] {msg}\n{(type == LogType.Exception ? stack : "")}");
            };
        }

        static void Status(string extra = "")
        {
            try
            {
                File.WriteAllText(Path.Combine(Root, "status.txt"),
                    $"time {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\ncompileFailed {EditorUtility.scriptCompilationFailed}\nplaying {EditorApplication.isPlaying}\n{extra}");
            }
            catch { }
        }

        static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            string active = SessionState.GetString("sf_at_id", "");
            if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (active != "") { Finish(active, "saiu do Play"); return; }
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || now < nextRefresh) return;
                nextRefresh = now + 30;
                AssetDatabase.Refresh();
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                Status();
                if (EditorUtility.scriptCompilationFailed) return;
                var req = NextRequest(out var lines, out var id);
                if (req == null) return;
                SessionState.SetString("sf_at_req", req);
                SessionState.SetString("sf_at_id", id);
                try { File.WriteAllText(Path.Combine(Root, "active.txt"), id); } catch { }
                SessionState.SetInt("sf_at_phase", 0);
                SessionState.SetInt("sf_at_shot", 0); SessionState.SetInt("sf_at_posed", -1); SessionState.SetInt("sf_at_lod", 0);
                lock (log) log.Clear();
                Status("starting " + id);
                EditorApplication.EnterPlaymode();
                return;
            }
            if (active == "" || !EditorApplication.isPlaying) return;
            RunInPlay(active, now);
        }

        // Requests: AutoTest/request.txt, then every AutoTest/queue/*.txt in name order (several threads can queue
        // runs without overwriting each other). A request is done once out/<id>/log.txt exists.
        static string NextRequest(out string[] lines, out string id)
        {
            var files = new List<string> { Path.Combine(Root, "request.txt") };
            var q = Path.Combine(Root, "queue");
            if (Directory.Exists(q)) { var qs = Directory.GetFiles(q, "*.txt"); System.Array.Sort(qs, System.StringComparer.Ordinal); files.AddRange(qs); }
            foreach (var f in files)
            {
                if (!File.Exists(f)) continue;
                try
                {
                    var l = File.ReadAllLines(f); var i = Arg(l, "id");
                    if (string.IsNullOrEmpty(i) || File.Exists(Path.Combine(Root, "out", i, "log.txt"))) continue;
                    lines = l; id = i; return f;
                }
                catch { }
            }
            lines = null; id = null; return null;
        }

        static string Arg(string[] lines, string key)
        {
            foreach (var l in lines) { var t = l.Trim(); if (t.StartsWith(key + " ")) return t.Substring(key.Length + 1).Trim(); }
            return null;
        }

        static List<Shot> Shots(string[] lines)
        {
            var list = new List<Shot>();
            foreach (var l in lines)
            {
                var p = l.Trim().Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 6 || p[0] != "shot") continue;
                list.Add(new Shot { Name = p[1], Target = p[2], Yaw = F(p[3]), Pitch = F(p[4]), Dist = F(p[5]) });
            }
            return list;
        }
        static float F(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        static void RunInPlay(string id, double now)
        {
            int phase = SessionState.GetInt("sf_at_phase", 0);
            var reqPath = SessionState.GetString("sf_at_req", Path.Combine(Root, "request.txt"));
            var lines = File.Exists(reqPath) ? File.ReadAllLines(reqPath) : new string[0];
            if (lastFrame > 0) { frameMs.Add((float)((now - lastFrame) * 1000)); if (frameMs.Count > 2000) frameMs.RemoveAt(0); }
            lastFrame = now;
            var game = StarfallGame.Instance;
            switch (phase)
            {
                case 0: // start a solo game
                    if (game == null) return;
                    if (phaseStart == 0) phaseStart = now;
                    game.PlaySolo("Teste", Arg(lines, "seed") ?? Config.DefaultSeed);
                    SessionState.SetInt("sf_at_phase", 1); phaseStart = now; return;
                case 1: // wait until aboard
                    var me = PirateNet.Local;
                    bool ready = me != null && me.Started && Universe.Instance != null && Universe.Instance.Ready;
                    float wait = float.TryParse(Arg(lines, "wait") ?? "8", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var w) ? w : 8;
                    if (!ready) { if (now - phaseStart > 120) Finish(id, "timeout: o pirata nunca ficou a bordo"); return; }
                    if (now - phaseStart < wait) return;
                    // optional "walk x y seconds [run]": hold the move keys while the shots are taken
                    var wl = Arg(lines, "walk");
                    if (wl != null)
                    {
                        var wp = wl.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                        var ic = System.Globalization.CultureInfo.InvariantCulture; var fs = System.Globalization.NumberStyles.Float;
                        if (wp.Length >= 3 && float.TryParse(wp[0], fs, ic, out var wx) && float.TryParse(wp[1], fs, ic, out var wy) && float.TryParse(wp[2], fs, ic, out var ws))
                        {
                            Starfall.UI.GameInput.TestMove = new Vector2(wx, wy); Starfall.UI.GameInput.TestMoveUntil = Time.time + ws;
                            Starfall.UI.GameInput.TestSprint = wp.Length > 3 && wp[3] == "run";
                        }
                    }
                    // optional "onport dx dz": stand on the floating port's plaza, dx/dz metres from its centre
                    var op = Arg(lines, "onport");
                    if (op != null && Universe.Instance.Port != null)
                    {
                        var o = op.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                        var pc = Universe.Instance.Port.Center + new Vector3(F(o[0]), 0, o.Length > 1 ? F(o[1]) : 0);
                        var probe = pc + Vector3.up * 400;
                        if (Universe.Instance.Port.Ground(probe, out float top, 900f)) probe.y = top + .1f; else probe = pc + Vector3.up * 2;
                        me.Teleport(probe, Vector3.forward);
                        lock (log) log.AppendLine("[onport] " + probe);
                    }
                    // optional "cockpit": first-person view at the helm (use with pilot, shoot with target cam)
                    if (System.Array.Exists(lines, l => l.Trim() == "cockpit") && CameraRig.Instance) { CameraRig.Instance.Cockpit = true; lock (log) log.AppendLine("[cockpit] on"); }
                    // optional "skyboard": hop on the hover board (pirate must be on a planet or the port); combine with walk
                    if (System.Array.Exists(lines, l => l.Trim() == "skyboard")) { me.TestSkyboard(); lock (log) log.AppendLine("[skyboard] " + me.OnBoard); }
                    // optional "pilot yaw strafe seconds": take the helm of our ship and hold right-arrow (yaw) / A-D (strafe)
                    var pl = Arg(lines, "pilot");
                    if (pl != null && me.Ship != null)
                    {
                        var pp = pl.Split(' ', System.StringSplitOptions.RemoveEmptyEntries); var ic2 = System.Globalization.CultureInfo.InvariantCulture;
                        pilotShip = me.Ship; pilotFwd0 = me.Ship.transform.forward; pilotUp0 = me.Ship.transform.up;
                        me.TestHelm(me.Ship);
                        Starfall.UI.GameInput.TestYaw = float.Parse(pp[0], ic2);
                        Starfall.UI.GameInput.TestMove = new Vector2(float.Parse(pp[1], ic2), 0);
                        Starfall.UI.GameInput.TestMoveUntil = Time.time + float.Parse(pp[2], ic2);
                    }
                    // optional "aiprop <id> <right> <up> <forward>": an AI-generated model (Props/<id>) next to our ship;
                    // shots can then target "aiprop"
                    var ap = Arg(lines, "aiprop");
                    if (ap != null && me.Ship != null)
                    {
                        var a = ap.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                        var go = Starfall.Art.AiArt.Prop(a[0], null, false);
                        if (go != null && a.Length >= 4)
                        {
                            var st = me.Ship.transform;
                            go.transform.SetPositionAndRotation(st.position + st.right * F(a[1]) + st.up * F(a[2]) + st.forward * F(a[3]), st.rotation);
                        }
                        aiProp = go;
                        lock (log) log.AppendLine("[aiprop] " + a[0] + (go != null ? " ok" : " missing"));
                    }
                    SessionState.SetInt("sf_at_phase", 2); phaseStart = now; return;
                case 2: // shots, one per few frames
                    var shots = Shots(lines);
                    int i = SessionState.GetInt("sf_at_shot", 0);
                    if (i >= shots.Count) { Finish(id, "ok"); return; }
                    // "gap 0.1" in the request: shots this far apart (frame sequences for animation checks)
                    double gap = double.TryParse(Arg(lines, "gap") ?? ".6", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var gp) ? gp : .6;
                    if (now - phaseStart < gap) return;
                    // before the first shot, on a planet: wait (up to 45 s) until the terrain LOD under the pirate is fully
                    // refined (explore landings teleport late; coarse chunks can sit hundreds of metres off the ground on mesas)
                    if (i == 0 && SessionState.GetInt("sf_at_lod", 0) == 0)
                    {
                        var lme = PirateNet.Local;
                        float lsurf = float.MaxValue; var lb = lme ? Universe.Instance.Nearest(lme.transform.position, out lsurf) : null;
                        if (lb != null && !lb.IsStar && lsurf < 3000 && PlanetTerrain.Has(lb))
                        {
                            var ldir = lb.T.InverseTransformDirection((lme.transform.position - lb.Center).normalized);
                            float sampled = PlanetTerrain.Height(lb, ldir);
                            bool settled = !PlanetLod.RenderedHeight(lb, ldir, out float rendered) || Mathf.Abs(rendered - sampled) < 1.5f;
                            if (!settled && now - phaseStart < 45) return;
                            lock (log) log.AppendLine($"[lod] {(settled ? "settled" : "NOT settled")} sampled-rendered {sampled - rendered:0.0} m after {now - phaseStart:0}s");
                        }
                        SessionState.SetInt("sf_at_lod", 1); phaseStart = now;
                    }
                    // ground and staged-scene (go:) shots: park the camera first (the look reads the air around the camera) and give the terrain LOD a few seconds to stream in
                    if ((shots[i].Target == "ground" || shots[i].Target.StartsWith("go:")) && SessionState.GetInt("sf_at_posed", -1) != i)
                    {
                        try { Capture(id, shots[i], true); } catch (System.Exception e) { lock (log) log.AppendLine("[Pose] " + e.Message); }
                        SessionState.SetInt("sf_at_posed", i); phaseStart = now + 4.5; return;
                    }
                    try { Capture(id, shots[i]); } catch (System.Exception e) { lock (log) log.AppendLine("[Capture] " + shots[i].Name + ": " + e); }
                    SessionState.SetInt("sf_at_shot", i + 1); phaseStart = now; return;
            }
        }

        static Starfall.Net.ShipNet pilotShip; static Vector3 pilotFwd0, pilotUp0;
        static GameObject aiProp;

        static void Capture(string id, Shot s, bool poseOnly = false)
        {
            var cam = Camera.main; if (cam == null) throw new System.Exception("sem câmara");
            var rig = cam.GetComponent<CameraRig>();
            var me = PirateNet.Local; var U = Universe.Instance;
            Vector3 pivot; Quaternion frame = Quaternion.identity; float dist = s.Dist;
            switch (s.Target)
            {
                case "ship":
                    var sh = me != null && me.Ship != null ? me.Ship : null;
                    if (sh == null) foreach (var x in ShipNet.All) { sh = x; break; }
                    pivot = sh ? sh.transform.position : Vector3.zero; frame = sh ? sh.transform.rotation : Quaternion.identity; break;
                case "ait0": case "ait1": case "ait2": case "ait3": case "ait4": case "ait5": case "ait6": case "ait7":
                {   // the Nth AI-traffic ship (Starfall.Art.AiTraffic), framed with its own rotation
                    var tr = GameObject.Find("AI traffic"); int k = s.Target[3] - '0', seen = 0; Transform hit = null;
                    if (tr) foreach (Transform ch in tr.transform) if (ch.name.Contains("(tráfego)") && seen++ == k) { hit = ch; break; }
                    pivot = hit ? hit.position : Vector3.zero; frame = hit ? hit.rotation : Quaternion.identity; break;
                }
                case var named when named.StartsWith("go:"):
                {   // any scene object by name, e.g. go:AI_Bruto, framed with its own rotation, pivot 1 m above it
                    var g = GameObject.Find(named.Substring(3));
                    pivot = g ? g.transform.position + g.transform.up : Vector3.zero; frame = g ? g.transform.rotation : Quaternion.identity; break;
                }
                case "cam":
                    pivot = cam.transform.position + cam.transform.forward * dist; frame = cam.transform.rotation;
                    lock (log) log.AppendLine($"[cam] rig {(rig ? rig.CurrentMode + " cockpit " + rig.Cockpit + " enabled " + rig.enabled : "none")} pirate {(me ? me.Mode.ToString() : "-")} cockpitModel {(cam.transform.Find("Cockpit (1ª pessoa)") is Transform ct ? ct.gameObject.activeSelf.ToString() : "missing")}");
                    break;   // keep the game camera's own view (cockpit)
                case "aiprop": pivot = aiProp ? aiProp.transform.position + aiProp.transform.up * 4 : Vector3.zero; frame = aiProp ? aiProp.transform.rotation : Quaternion.identity; break;
                case "port": pivot = U.Port != null ? U.Port.Center + Vector3.up * 120 : Vector3.zero; break;
                case "star": pivot = U.Star != null ? U.Star.Center : Vector3.zero; break;
                case "planet":
                    var b = U.Nearest(me ? me.transform.position : Vector3.zero, out _); pivot = b != null ? b.Center : Vector3.zero; break;
                case "planetday":   // the nearest planet seen from its day side (sun behind the camera at yaw/pitch 0)
                {
                    var b2 = U.Nearest(me ? me.transform.position : Vector3.zero, out _);
                    pivot = b2 != null ? b2.Center : Vector3.zero;
                    if (b2 != null) { var sw = b2.T.TransformDirection(U.SunwardLocal(b2)); frame = Quaternion.LookRotation(-sw, Mathf.Abs(sw.y) > .95f ? Vector3.forward : Vector3.up); }
                    break;
                }
                case "wide":
                    pivot = me ? me.transform.position : Vector3.zero;
                    if (me && !me.Ship && U.Nearest(me.transform.position, out float wsurf) is Body wb && !wb.IsStar && wsurf < wb.Radius * .5f)
                    {
                        var wup = (me.transform.position - wb.Center).normalized;
                        var wf = Vector3.ProjectOnPlane(me.transform.forward, wup); if (wf.sqrMagnitude < .01f) wf = Vector3.ProjectOnPlane(Vector3.forward, wup);
                        frame = Quaternion.LookRotation(wf.normalized, wup);
                    }
                    break;
                case "ground":   // the terrain right under the pirate, framed with the local up
                {
                    var gb = U.Nearest(me ? me.transform.position : Vector3.zero, out _);
                    if (gb == null || gb.IsStar) { pivot = Vector3.zero; break; }
                    // start on the day side (between the sub-solar point and the pirate), then seek land
                    var gup = (gb.T.TransformDirection(U.SunwardLocal(gb)) * 2f + ((me ? me.transform.position : gb.Center + Vector3.up) - gb.Center).normalized).normalized;
                    // walk out in a spiral until we stand on land, so the shot shows hills rather than flat sea
                    var g0 = gup; var gside = Vector3.Cross(g0, Vector3.up); if (gside.sqrMagnitude < .01f) gside = Vector3.Cross(g0, Vector3.right);
                    gside.Normalize();
                    for (int k = 1; k < 600 && PlanetTerrain.IsSea(gb, gb.T.InverseTransformDirection(gup)); k++)
                    {
                        // golden-angle spiral around the start: ring radius grows with sqrt(k), reaching ~85° at k=600
                        var axis = Quaternion.AngleAxis(k * 137.5f, g0) * gside;
                        gup = Quaternion.AngleAxis(3.5f * Mathf.Sqrt(k), axis) * g0;
                    }
                    pivot = gb.Center + gup * (PlanetTerrain.GroundUnder(gb, gb.Center + gup) + 2f);
                    var tan = Vector3.ProjectOnPlane(Vector3.forward, gup); if (tan.sqrMagnitude < .01f) tan = Vector3.ProjectOnPlane(Vector3.right, gup);
                    frame = Quaternion.LookRotation(tan.normalized, gup); break;
                }
                default:
                    if (Starfall.Flight.FlightTestHooks.TryTarget(s.Target, out pivot, out frame)) break;
                    pivot = me ? me.transform.position + me.transform.up * 1.6f : Vector3.zero; frame = me && me.Ship ? me.Ship.transform.rotation : Quaternion.identity;
                    if (me && !me.Ship)
                    {
                        // on a planet: yaw around the local up, measured from the pirate's facing
                        var pb = U.Nearest(me.transform.position, out float psurf);
                        if (pb != null && !pb.IsStar && psurf < pb.Radius * .5f)
                        {
                            var pup = (me.transform.position - pb.Center).normalized;
                            var fwd = Vector3.ProjectOnPlane(me.transform.forward, pup); if (fwd.sqrMagnitude < .01f) fwd = Vector3.ProjectOnPlane(Vector3.forward, pup);
                            frame = Quaternion.LookRotation(fwd.normalized, pup); pivot = me.transform.position + pup * 1.6f;
                        }
                    }
                    break;
            }
            var rot = frame * Quaternion.Euler(s.Pitch, s.Yaw, 0);
            var pos = pivot - rot * Vector3.forward * dist;
            if (s.Target == "ground")
            {   // keep the lens above both the rendered ground and the sea surface, or the shot looks out from under the water
                var cb = U.Nearest(pos, out _);
                if (cb != null && !cb.IsStar && PlanetTerrain.Has(cb))
                {
                    var cu = (pos - cb.Center).normalized;
                    float floor = Mathf.Max(PlanetTerrain.GroundUnder(cb, pos), cb.Radius) + 1.5f;
                    if ((pos - cb.Center).magnitude < floor) pos = cb.Center + cu * floor;
                }
            }
            if (rig) rig.enabled = false;
            var oldPos = cam.transform.position; var oldRot = cam.transform.rotation;
            cam.transform.SetPositionAndRotation(pos, rot);
            if (poseOnly) return;   // the rig stays off so the camera holds still until the real capture
            var rt = RenderTexture.GetTemporary(1600, 900, 24, RenderTextureFormat.ARGB32);
            bool done = false;
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) { RenderPipeline.SubmitRenderRequest(cam, req); done = true; }
            if (!done) { var old = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = old; }
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var dir = Path.Combine(Root, "out", id); Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, s.Name + ".jpg"), tex.EncodeToJPG(88));
            Object.DestroyImmediate(tex);
            cam.transform.SetPositionAndRotation(oldPos, oldRot);
            if (rig) rig.enabled = true;
            if (pilotShip)
            {
                var t = pilotShip.transform;
                // ship forward is -Z: a positive signed angle of -forward about up means it turned to its right
                float yawDeg = Vector3.SignedAngle(-pilotFwd0, -t.forward, pilotUp0);
                var lv = Quaternion.Inverse(t.rotation) * pilotShip.Velocity;
                lock (log) log.AppendLine($"[helm] piloting {pilotShip.LocalPiloting} turned {yawDeg:0.0} deg (+ = right) localVel {lv} (right = -x)");
            }
            lock (log) log.AppendLine($"[shot] {s.Name} target={s.Target} pos={pos}" + (s.Target == "ground" ? "  " + PlanetLod.DebugInfo() : ""));
        }

        // "judge <shot> <concept ref>" lines: after the run, AutoTest/judge.ps1 (Gemini reviewer, key stays on this PC)
        // compares out/<id>/<shot>.jpg with AutoTest/concept/<ref>.* and writes out/<id>/judge_<shot>.txt
        static void StartJudges(string id)
        {
            var script = Path.Combine(Root, "judge.ps1"); if (!File.Exists(script)) return;
            string[] req = null;
            foreach (var f in Directory.GetFiles(Path.Combine(Root, "queue"), "*.txt"))
            {
                var l = File.ReadAllLines(f);
                if (System.Array.Exists(l, x => x.Trim() == "id " + id)) { req = l; break; }
            }
            if (req == null) return;
            var dir = Path.Combine(Root, "out", id);
            foreach (var line in req)
            {
                var p = line.Trim().Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 3 || p[0] != "judge") continue;
                var shot = Path.Combine(dir, p[1] + ".jpg");
                var refs = Directory.GetFiles(Path.Combine(Root, "concept"), p[2] + ".*");
                if (!File.Exists(shot) || refs.Length == 0) { File.WriteAllText(Path.Combine(dir, "judge_" + p[1] + ".txt"), "missing shot or ref " + p[2]); continue; }
                var outFile = Path.Combine(dir, "judge_" + p[1] + ".txt");
                // powershell writes the file itself, so the answer survives the domain reload when play mode ends
                string Q(string x) => "'" + x.Replace("'", "''") + "'";
                var cmd = $"& {Q(script)} {Q(refs[0])} {Q(shot)} *>&1 | Out-File -Encoding utf8 {Q(outFile)}";
                var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{cmd}\"")
                { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Root) };
                System.Diagnostics.Process.Start(psi);
            }
        }

        static void Finish(string id, string result)
        {
            pilotShip = null; Starfall.UI.GameInput.TestYaw = 0;
            try
            {
                var dir = Path.Combine(Root, "out", id); Directory.CreateDirectory(dir);
                frameMs.Sort();
                string fps = frameMs.Count > 10 ? $"frame ms: median {frameMs[frameMs.Count / 2]:0.0}, p95 {frameMs[(int)(frameMs.Count * .95f)]:0.0}" : "frame ms: n/a";
                var me = PirateNet.Local;
                string state = me != null ? $"pirate mode {me.Mode}, pos {me.transform.position}, ship {(me.Ship ? me.Ship.DisplayName : "-")}, health {me.Health:0} ({me.HurtLog})" : "no pirate";
                lock (log) File.WriteAllText(Path.Combine(dir, "log.txt"), $"result {result}\n{fps}\n{state}\nships {ShipNet.All.Count}\n\n{log}");
            }
            catch (System.Exception e) { Debug.LogException(e); }
            try { StartJudges(id); } catch (System.Exception e) { Debug.LogException(e); }
            EditorPrefs.SetString("sf_at_done", id);
            try { File.Delete(Path.Combine(Root, "active.txt")); } catch { }
            SessionState.SetString("sf_at_id", "");
            frameMs.Clear(); lastFrame = 0; phaseStart = 0;
            Status("finished " + id + " " + result);
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }
    }
}

// Editor-only test hook for unattended screenshot runs. While playing in the editor it reads
// <project>/AutoTest/explore.txt; once the pirate is aboard it runs the commands once per id:
//   id <text>                 run once per new id
//   land <PoiType> [dist] [PlanetType]  walk-in position dist metres south of the nearest POI of that type on the home world
//   fire <n>                  fire n shots toward the POI centre
//   give <BlasterType> <Rarity>  add and equip a blaster
//   throw                     lob an ether grenade toward the POI centre
//   swing                     holster and swing the sabre
// Nothing here runs in builds.
#if UNITY_EDITOR
using System.IO;
using Starfall.Gen;
using Starfall.Net;
using Starfall.UI;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class ExploreDebug : MonoBehaviour
    {
        static string done = "";
        float startedAt = -1; string[] lines; int line; float nextAt; Vector3 target; Body body;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { var go = new GameObject("Explore.Debug"); DontDestroyOnLoad(go); go.AddComponent<ExploreDebug>(); }

        void Update()
        {
            var me = PirateNet.Local; var U = Universe.Instance;
            if (me == null || U == null || !U.Ready || !me.Started) { startedAt = -1; return; }
            if (startedAt < 0) { startedAt = Time.time; lines = null; }
            if (Time.time - startedAt < 2f) return;
            if (lines == null)
            {
                var path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AutoTest", "explore.txt"));
                if (!File.Exists(path)) { startedAt = Time.time - 1f; return; }
                lines = File.ReadAllLines(path); line = 0;
                string id = ""; foreach (var l in lines) if (l.Trim().StartsWith("id ")) id = l.Trim().Substring(3);
                // only during the AutoTest run that carries this id (AutoTest/active.txt), never on other threads' runs
                var activePath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "AutoTest", "active.txt"));
                string active = File.Exists(activePath) ? File.ReadAllText(activePath).Trim() : "";
                if (id == "" || id == done || id != active) { lines = null; startedAt = Time.time - 1f; return; }
                done = id; Debug.Log("[Starfall] Explore test " + id);
            }
            if (Time.time < nextAt) return;
            while (line < lines.Length)
            {
                var p = lines[line++].Trim().Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
                if (p.Length == 0 || p[0].StartsWith("#") || p[0] == "id") continue;
                Run(p, me, U); nextAt = Time.time + .4f; return;
            }
        }

        void Run(string[] p, PirateNet me, Universe U)
        {
            switch (p[0])
            {
                case "land":
                {
                    var type = (PoiType)System.Enum.Parse(typeof(PoiType), p[1]);
                    float dist = p.Length > 2 ? float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture) : 20;
                    body = U.Bodies.Find(b => b.Planet != null && b.Planet.Index == U.Sys.HomePlanet);
                    if (body == null || !CreatureGen.Landable(body.Planet)) body = U.Bodies.Find(b => b.Planet != null && CreatureGen.Landable(b.Planet));
                    // optional "sol=0.2": pick the POI whose sun height (dot with the sun) is closest to it, e.g. golden hour
                    float wantSun = 2;
                    foreach (var tok in p) if (tok.StartsWith("sol=")) wantSun = float.Parse(tok.Substring(4), System.Globalization.CultureInfo.InvariantCulture);
                    if (p.Length > 3 && !p[3].Contains("="))   // optional planet type, e.g. "land Ruinas 30 Verdejante"
                    {
                        var want = (PlanetType)System.Enum.Parse(typeof(PlanetType), p[3]);
                        var typed = U.Bodies.Find(b => b.Planet != null && b.Planet.Type == want && CreatureGen.Landable(b.Planet));
                        if (typed != null) body = typed; else Debug.LogWarning("[Starfall] Explore test: no " + want + " world in this system");
                    }
                    PoiCache.Reset(U.Sys.Seed);
                    // the most sunlit POI of that type, so screenshots are taken in daylight
                    int n = PoiGen.CellsPerFace(body.Radius); Poi best = null; float bestSun = -10;
                    var star = U.Star; var sun = star != null ? body.T.InverseTransformDirection(star.Center - body.Center).normalized : Vector3.up;
                    for (int f = 0; f < 6; f++) for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
                        foreach (var poi in PoiCache.Cell(body, new CellKey(f, i, j)))
                            if (poi.Type == type) { float d = -Mathf.Abs(Vector3.Dot(poi.Dir, sun) - wantSun); if (d > bestSun) { bestSun = d; best = poi; } }
                    if (best == null) { Debug.LogWarning("[Starfall] Explore test: no POI of type " + type); return; }
                    var centre = SurfaceQuery.PoiPoint(body, best, Vector3.zero);
                    var stand = SurfaceQuery.PoiPoint(body, best, new Vector3(0, 0, -dist));
                    target = body.T.TransformPoint(centre + centre.normalized * 1.5f);
                    var w = body.T.TransformPoint(stand + stand.normalized * .05f);
                    me.Teleport(w, target - w);
                    var rig = CameraRig.Instance; if (rig) { rig.Yaw = 0; rig.Pitch = 8; }
                    Debug.Log($"[Starfall] Explore test: landed by {best.Name} ({type}) on {body.Name}, sun height {Vector3.Dot(best.Dir, sun):0.00}");
                    break;
                }
                case "sea":   // stand at the water's edge on the home world's day side, facing out to sea
                {
                    body = U.Bodies.Find(b => b.Planet != null && b.Planet.Index == U.Sys.HomePlanet);
                    if (body == null || !PlanetTerrain.Has(body)) { Debug.LogWarning("[Starfall] Explore test: no sea world"); return; }
                    var sunL = U.SunwardLocal(body); Vector3 seaDir = Vector3.zero, shore = Vector3.zero;
                    var side = Vector3.Cross(sunL, Vector3.up); if (side.sqrMagnitude < .01f) side = Vector3.Cross(sunL, Vector3.right); side.Normalize();
                    for (int k = 0; k < 4000 && shore == Vector3.zero; k++)
                    {
                        var axis = Quaternion.AngleAxis(k * 137.5f, sunL) * side;
                        var dsea = Quaternion.AngleAxis(1.2f * Mathf.Sqrt(k), axis) * sunL;
                        if (!PlanetTerrain.IsSea(body, dsea)) continue;
                        // walk toward land along a few headings; the last sea point before land is the shore
                        for (int hd = 0; hd < 8 && shore == Vector3.zero; hd++)
                        {
                            var head = Quaternion.AngleAxis(hd * 45f, dsea) * Vector3.Cross(dsea, axis).normalized;
                            for (int st = 1; st < 60; st++)
                            {
                                var dd = Quaternion.AngleAxis(st * 20f / body.Radius * Mathf.Rad2Deg, Vector3.Cross(dsea, head)) * dsea;
                                if (!PlanetTerrain.IsSea(body, dd)) { shore = dd; seaDir = dsea; break; }
                            }
                        }
                    }
                    if (shore == Vector3.zero) { Debug.LogWarning("[Starfall] Explore test: no shore found"); return; }
                    var standL = shore * (PlanetTerrain.Height(body, shore) + .1f);
                    var w = body.T.TransformPoint(standL);
                    target = body.T.TransformPoint(seaDir * body.Radius);
                    me.Teleport(w, target - w);
                    var rig = CameraRig.Instance; if (rig) { rig.Yaw = 0; rig.Pitch = 8; }
                    Debug.Log($"[Starfall] Explore test: at the shore on {body.Name}");
                    break;
                }
                case "give":
                {
                    var t = (BlasterType)System.Enum.Parse(typeof(BlasterType), p[1]); var r = (Rarity)System.Enum.Parse(typeof(Rarity), p[2]);
                    var net = ExplorerNet.Local; if (net == null) return;
                    net.Inv.Add(new ItemStack(ItemDb.Blaster, 1, BlasterGen.Compose((uint)Random.Range(1, 1 << 24) << 8, t, r)));
                    for (int i = 0; i < net.Inv.Slots.Length; i++) if (net.Inv.Slots[i].Id == ItemDb.Blaster && BlasterGen.Make(net.Inv.Slots[i].Seed).Type == t) net.Equip(i);
                    break;
                }
                case "throw": ExplorerNet.Local?.DebugThrow(target); break;
                case "swing": ExplorerNet.Local?.DebugSwing(); break;
                case "fire":
                {
                    var net = ExplorerNet.Local; if (net == null) return;
                    int count = p.Length > 1 ? int.Parse(p[1]) : 1;
                    for (int i = 0; i < count; i++) net.DebugFire(target);
                    break;
                }
            }
        }
    }
}
#endif

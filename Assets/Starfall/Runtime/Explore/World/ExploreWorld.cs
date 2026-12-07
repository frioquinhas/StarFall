// Director for planet exploration. Starts by itself after the scene loads.
// Server: runs ExploreServer (containers, creatures, bolts).
// Client: streams POI scenery around the local pirate, mirrors creatures from snapshots, keeps the
// opened-container set, announces discoveries and feeds the HUD markers.
using System.Collections.Generic;
using Starfall.Net;
using Starfall.UI;
using Starfall.World;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class Lootable { public ulong Id; public string Label; public bool Dig, Mine; public Vector3 World; }

    public sealed class ExploreWorld : MonoBehaviour
    {
        public static ExploreWorld Instance { get; private set; }
        public static ExploreServer Server { get; private set; }

        public const float BuildRange = 650f, KeepRange = 850f, MarkerRange = 1400f;

        sealed class PoiView { public Poi Poi; public Body Body; public GameObject Go; public readonly List<ContainerView> Boxes = new(); }

        readonly Dictionary<ulong, PoiView> views = new();
        readonly Dictionary<ulong, CreatureView> creatures = new();
        readonly Dictionary<ulong, CreatureView> carcasses = new();
        readonly HashSet<ulong> opened = new();
        readonly HashSet<ulong> discovered = new();
        readonly List<Poi> scratch = new(), markerPois = new();
        readonly List<ulong> drop = new();
        Body currentBody; float streamTimer, markerTimer; string discoveredKey;
        int buildBudget;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance) return;
            var go = new GameObject("Starfall.Explore"); DontDestroyOnLoad(go); go.AddComponent<ExploreWorld>();
        }

        void Awake() { Instance = this; FloatingOrigin.Shifted += Bolts.OnShift; }
        void OnDestroy() { FloatingOrigin.Shifted -= Bolts.OnShift; }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) { if (Server != null || views.Count > 0 || creatures.Count > 0) ResetAll(); return; }
            var U = Universe.Instance; if (U == null || !U.Ready || U.Sys == null) return;
            PoiCache.Reset(U.Sys.Seed);
            float dt = Time.deltaTime;
            if (nm.IsServer) { Server ??= new ExploreServer(); Server.Tick(dt); }
            if (Application.isBatchMode) return;

            Bolts.Tick(dt);
            var me = PirateNet.Local; if (me == null) return;
            streamTimer -= dt;
            if (streamTimer <= 0) { streamTimer = .4f; Stream(U, me); }
            if (!nm.IsServer) ExploreCollision.SetActive(ClientColliders());
            // creatures not heard of for a while are gone (out of range or despawned)
            drop.Clear();
            foreach (var kv in creatures) if (!kv.Value.Dead && Time.time - kv.Value.LastSeen > 1.5f) drop.Add(kv.Key);
            foreach (var id in drop) { if (creatures[id]) Destroy(creatures[id].gameObject); creatures.Remove(id); }
            Discoveries(me);
            Flora.Tick(me);
        }

        void ResetAll()
        {
            foreach (var v in views.Values) if (v.Go) Destroy(v.Go);
            foreach (var c in creatures.Values) if (c) Destroy(c.gameObject);
            foreach (var c in carcasses.Values) if (c) Destroy(c.gameObject);
            views.Clear(); creatures.Clear(); carcasses.Clear(); opened.Clear(); discovered.Clear(); discoveredKey = null;
            Server?.Dispose(); Server = null; currentBody = null; ExploreCollision.Clear(); Bolts.Clear(); Flora.Clear();
        }

        // ---------------- streaming ----------------
        void Stream(Universe U, PirateNet me)
        {
            buildBudget = 3;
            var body = U.Nearest(me.transform.position, out float surf);
            bool onPlanet = body?.Planet != null && CreatureGen.Landable(body.Planet) && surf < 4000;
            if (!onPlanet || body != currentBody)
            {
                foreach (var v in views.Values) if (v.Go) Destroy(v.Go);
                views.Clear();
                currentBody = onPlanet ? body : null;
                markerPois.Clear();
                if (!onPlanet) return;
            }
            var local = body.T.InverseTransformPoint(me.transform.position);
            PoiCache.Around(body, local, MarkerRange, scratch);
            markerPois.Clear();
            var ground = SurfaceQuery.Ground(body, local);
            foreach (var p in scratch)
            {
                float d = Vector3.Distance(SurfaceQuery.PoiPoint(body, p, Vector3.zero), ground);
                if (p.Discoverable) markerPois.Add(p);
                if (d < BuildRange && !views.ContainsKey(p.Id) && buildBudget-- > 0) Build(body, p);
            }
            drop.Clear();
            foreach (var kv in views) if (Vector3.Distance(SurfaceQuery.PoiPoint(body, kv.Value.Poi, Vector3.zero), ground) > KeepRange) drop.Add(kv.Key);
            foreach (var id in drop) { if (views[id].Go) Destroy(views[id].Go); views.Remove(id); }
        }

        void Build(Body body, Poi p)
        {
            var v = new PoiView { Poi = p, Body = body };
            bool bare = p.Type == PoiType.Manada || p.Type == PoiType.Jazida;
            v.Go = bare ? new GameObject(p.Type.ToString()) : PoiBuilder.Build(body, p);
            if (bare) v.Go.transform.SetParent(body.T, false);
            var stone = ExploreArt.Stone(body.Planet.Type);
            foreach (var c in p.Containers)
            {
                var at = SurfaceQuery.PoiPoint(body, p, c.Local);
                var cv = ContainerView.Build(v.Go.transform, at, SurfaceQuery.PoiRotation(body, p, c.Local, c.Yaw), c, stone);
                if (opened.Contains(c.Id)) cv.SetOpened(true);
                v.Boxes.Add(cv);
            }
            views[p.Id] = v;
        }

        public IEnumerable<(Body, Poi)> ClientColliders() { foreach (var v in views.Values) yield return (v.Body, v.Poi); }

        // ---------------- discoveries and markers ----------------
        void Discoveries(PirateNet me)
        {
            if (currentBody == null) return;
            var key = "starfall.found." + PoiCache.Seed + "." + StarfallGame.PlayerName;
            if (discoveredKey != key)
            {
                discoveredKey = key; discovered.Clear(); LoadMap();
                foreach (var s in PlayerPrefs.GetString(key, "").Split(',')) if (ulong.TryParse(s, out var id)) discovered.Add(id);
            }
            var local = currentBody.T.InverseTransformPoint(me.transform.position);
            foreach (var v in views.Values)
            {
                var p = v.Poi; if (!p.Discoverable || discovered.Contains(p.Id)) continue;
                if (Vector3.Distance(SurfaceQuery.PoiPoint(currentBody, p, Vector3.zero), local) > p.Radius + 12) continue;
                discovered.Add(p.Id);
                ExploreHud.Discover(p.Name, p.Lore);
                Sfx.Play(Sfx.Clip.Loot, me.transform.position, .5f, .7f);
                PlayerPrefs.SetString(key, string.Join(",", discovered)); PlayerPrefs.Save();
                if (p.Type == PoiType.Covil) Sfx.Play(Sfx.Clip.Roar, me.transform.position, .9f);
            }
        }

        public IEnumerable<(Vector3, string, Color)> Markers()
        {
            var me = PirateNet.Local; if (me == null || currentBody == null) yield break;
            var b = currentBody; var local = b.T.InverseTransformPoint(me.transform.position);
            foreach (var p in markerPois)
            {
                var at = SurfaceQuery.PoiPoint(b, p, Vector3.zero);
                float d = Vector3.Distance(at, local);
                if (d < p.Radius + 6) continue;
                bool known = discovered.Contains(p.Id);
                string icon = p.Type switch { PoiType.Ruinas => "⌂", PoiType.Gruta => "◠", PoiType.Posto => "⚑", PoiType.Destrocos => "⚓", PoiType.Esconderijo => "✕", PoiType.Covil => "☠", PoiType.Ninho => "◉", PoiType.Monolito => "▮", PoiType.Acampamento => "⚔", _ => "◇" };
                string label = known || d < 250 ? $"{icon} {p.Name}\n{d:0} m" : $"{icon} sinal desconhecido\n{d:0} m";
                var col = p.Type == PoiType.Covil || p.Type == PoiType.Acampamento ? new Color(1f, .5f, .4f) : known ? new Color(.75f, .72f, .65f) : new Color(.5f, .95f, .85f);
                yield return (b.T.TransformPoint(at + at.normalized * (p.Radius * .5f + 6)), label, col);
            }
            // a treasure map being followed
            if (mapPlanet == b.Planet.Index && !opened.Contains(mapBox))
            {
                float md = Vector3.Angle(local, mapDir) * Mathf.Deg2Rad * b.Radius;
                string dist = md > 1000 ? (md / 1000f).ToString("0.0") + " km" : md.ToString("0") + " m";
                if (md > 12) yield return (b.T.TransformPoint(mapDir * (SurfaceQuery.At(b, mapDir) + 25)), "✕ Tesouro do mapa\n" + dist, new Color(1f, .82f, .3f));
            }
            // the colossus lair is always on the map while you walk its world
            var lair = PoiGen.LairDir(PoiCache.Seed, b.Planet.Index);
            float ld = Vector3.Angle(local, lair) * Mathf.Deg2Rad * b.Radius;
            if (ld > MarkerRange) yield return (b.T.TransformPoint(lair * (SurfaceQuery.At(b, lair) + 60)), $"☠ Covil do colosso\n{ld / 1000f:0.0} km", new Color(1f, .45f, .3f));
        }

        // ---------------- looting ----------------
        public Lootable NearestLootable(Vector3 world, float range)
        {
            Lootable best = null; float bd = range;
            foreach (var v in views.Values)
                foreach (var c in v.Boxes)
                {
                    if (!c || c.Opened) continue;
                    float d = Vector3.Distance(c.transform.position, world);
                    if (d < bd) { bd = d; best = new Lootable { Id = c.Id, Label = c.Label + (c.Tier >= 3 ? " (raro)" : ""), Dig = c.Dig, Mine = c.Kind == ContainerKind.Veio, World = c.transform.position }; }
                }
            foreach (var c in carcasses.Values)
            {
                if (!c || c.Looted) continue;
                float d = Vector3.Distance(c.transform.position, world) - c.S.Size * .5f;
                if (d < bd) { bd = d; best = new Lootable { Id = c.CarcassId, Label = "Carcaça de " + c.S.Name, World = c.transform.position }; }
            }
            return best;
        }

        public Poi NearestReadable(Vector3 world, float range)
        {
            if (currentBody == null) return null;
            foreach (var v in views.Values)
            {
                if (v.Poi.Type != PoiType.Monolito && v.Poi.Type != PoiType.Ruinas) continue;
                var at = v.Body.T.TransformPoint(SurfaceQuery.PoiPoint(v.Body, v.Poi, Vector3.zero));
                if (Vector3.Distance(at, world) < range + (v.Poi.Type == PoiType.Ruinas ? 2.5f : 0)) return v.Poi;
            }
            return null;
        }

        public List<ItemStack> Contents(ulong id)
        {
            var U = Universe.Instance;
            if (PoiCache.Container(id, out var poi, out var spot))
            {
                var planet = U.Sys.Planets[poi.Planet];
                if (spot.Kind == ContainerKind.Veio) return LootGen.Vein(id, spot.Yield, spot.Tier);
                return LootGen.Roll(id, spot.Kind, spot.Tier, planet.Type, poi.Danger);
            }
            foreach (var c in carcasses.Values) if (c && c.CarcassId == id) return LootGen.Carcass(id, c.S);
            return null;
        }

        // ---------------- treasure maps ----------------
        int mapPlanet = -1; Vector3 mapDir; ulong mapBox; string mapName;
        string MapKey => "starfall.map." + PoiCache.Seed + "." + StarfallGame.PlayerName;

        void LoadMap()
        {
            mapPlanet = -1;
            var p = PlayerPrefs.GetString(MapKey, "").Split(':');
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            if (p.Length == 6 && int.TryParse(p[0], out var pl) && ulong.TryParse(p[4], out var box)
                && float.TryParse(p[1], System.Globalization.NumberStyles.Float, ic, out var x) && float.TryParse(p[2], System.Globalization.NumberStyles.Float, ic, out var y) && float.TryParse(p[3], System.Globalization.NumberStyles.Float, ic, out var z))
            { mapPlanet = pl; mapDir = new Vector3(x, y, z); mapBox = box; mapName = p[5]; }
        }

        /// <summary>Reads a torn star map: marks the nearest unopened buried cache on this world. False if there is none.</summary>
        public bool RevealTreasure(out string msg)
        {
            var me = PirateNet.Local;
            if (currentBody == null || me == null) { msg = "O mapa mostra a costa de um mundo. Lê-o à superfície de um planeta."; return false; }
            var b = currentBody; var local = b.T.InverseTransformPoint(me.transform.position).normalized;
            Poi best = null; ContainerSpot bestBox = null; float bestD = float.MaxValue;
            // only cells within a few km: real-scale worlds have thousands of cells
            foreach (var cellKey in PoiGen.CellsAround(local, b.Radius, Mathf.Min(4000f, b.Radius * 1.5f)))
                foreach (var poi in PoiCache.Cell(b, cellKey))
                {
                    if (poi.Type != PoiType.Esconderijo || poi.Containers.Count == 0) continue;
                    var box = poi.Containers[0]; if (opened.Contains(box.Id) || box.Id == mapBox) continue;
                    float d = Vector3.Angle(local, poi.Dir) * Mathf.Deg2Rad * b.Radius;
                    if (d < 150 || d >= bestD) continue;
                    bestD = d; best = poi; bestBox = box;
                }
            if (best == null) { msg = "O mapa não corresponde a nada neste mundo. Guarda-o para outro."; return false; }
            mapPlanet = b.Planet.Index; mapDir = best.Dir; mapBox = bestBox.Id; mapName = b.Planet.Name;
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            PlayerPrefs.SetString(MapKey, string.Join(":", mapPlanet, mapDir.x.ToString(ic), mapDir.y.ToString(ic), mapDir.z.ToString(ic), mapBox, mapName.Replace(":", " "))); PlayerPrefs.Save();
            msg = $"As linhas do mapa batem com este mundo! Um X marca um tesouro enterrado a {bestD / 1000f:0.0} km.";
            return true;
        }

        public void MarkOpened(ulong id)
        {
            if (id == mapBox && mapPlanet >= 0) { mapPlanet = -1; PlayerPrefs.DeleteKey(MapKey); ExploreHud.Discover("Tesouro do mapa", "O X não mentia. Alguém escondeu isto há muito tempo."); }
            opened.Add(id);
            foreach (var v in views.Values) foreach (var c in v.Boxes) if (c && c.Id == id) c.SetOpened();
            foreach (var c in carcasses.Values) if (c && c.CarcassId == id) c.MarkLooted();
        }

        // ---------------- creatures ----------------
        public void OnSnapshot(CreatureSnap[] snaps)
        {
            var U = Universe.Instance; if (U == null || !U.Ready || snaps == null) return;
            foreach (var s in snaps)
            {
                if (!creatures.TryGetValue(s.Id, out var v) || !v)
                {
                    var body = U.Bodies.Find(b => b.Planet != null && b.Planet.Index == s.Planet);
                    if (body == null) continue;
                    var list = CreatureGen.ForPlanet(U.Sys.Seed, body.Planet); if (s.Species >= list.Count) continue;
                    v = CreatureView.Build(body, list[s.Species], s.Id);
                    creatures[s.Id] = v;
                    if (list[s.Species].Temper == Temper.Predador && PirateNet.Local) Sfx.Play(Sfx.Clip.Growl, body.T.TransformPoint(s.Local), .6f, 1.4f / Mathf.Max(.6f, list[s.Species].Size * .5f));
                }
                v.Snap(s.Local, s.Fwd, s.Hp / 255f, (CreatureAct)s.State);
            }
        }

        public void OnCreatureDied(ulong id, byte planet, byte species, Vector3 local, Vector3 fwd, ulong carcass, ulong killer)
        {
            if (Application.isBatchMode) return;
            var U = Universe.Instance; if (U == null || !U.Ready) return;
            if (!creatures.TryGetValue(id, out var v) || !v)
            {
                var body = U.Bodies.Find(b => b.Planet != null && b.Planet.Index == planet); if (body == null) return;
                var list = CreatureGen.ForPlanet(U.Sys.Seed, body.Planet); if (species >= list.Count) return;
                v = CreatureView.Build(body, list[species], id); v.Snap(local, fwd, 0, CreatureAct.Dead);
            }
            creatures.Remove(id);
            v.Die(carcass); carcasses[carcass] = v;
            Sfx.Play(v.S.Boss ? Sfx.Clip.Roar : Sfx.Clip.Growl, v.transform.position, .8f, v.S.Boss ? .7f : 1.6f);
            if (v.S.Boss && PirateNet.Local && PirateNet.Local.OwnerClientId == killer) ExploreHud.Discover("Colosso abatido!", $"{v.S.Name} caiu. Revista a carcaça e o covil.");
            Destroy(v.gameObject, 300f);
            if (carcasses.Count > 40) { ulong oldest = 0; foreach (var k in carcasses.Keys) { oldest = k; break; } if (carcasses[oldest]) Destroy(carcasses[oldest].gameObject); carcasses.Remove(oldest); }
        }

        // ---------------- aiming and visual hits ----------------
        /// <summary>Distance along the ray to the first creature, other pirate, solid piece or ground; -1 if none.</summary>
        public float ClientRaycast(Ray ray, float range, ulong self)
        {
            float best = range;
            foreach (var c in creatures.Values)
            {
                if (!c || c.Dead) continue;
                float t = RaySphere(ray, c.CentreWorld, c.HitRadius); if (t > 0 && t < best) best = t;
            }
            foreach (var p in PirateNet.All)
            {
                if (p.OwnerClientId == self) continue;
                float t = RaySphere(ray, p.transform.position + p.transform.up, .55f); if (t > 0 && t < best) best = t;
            }
            if (currentBody != null)
            {
                // march to the ground
                const int steps = 48;
                for (int i = 1; i <= steps; i++)
                {
                    float t = best * i / steps; var w = ray.GetPoint(t); var l = currentBody.T.InverseTransformPoint(w);
                    if (l.magnitude < SurfaceQuery.At(currentBody, l)) { best = Mathf.Min(best, t); break; }
                }
                if (ExploreCollision.Raycast(currentBody, ray.origin, ray.GetPoint(best), out var hp)) best = Mathf.Min(best, Vector3.Distance(ray.origin, hp));
            }
            return best < range ? best : -1;
        }

        public bool VisualHit(Vector3 from, Vector3 to, out Vector3 at)
        {
            at = to; float best = 2; var seg = to - from; float len = seg.magnitude; if (len < 1e-4f) return false;
            var ray = new Ray(from, seg / len);
            foreach (var c in creatures.Values)
            {
                if (!c || c.Dead) continue;
                float t = RaySphere(ray, c.CentreWorld, c.HitRadius); if (t >= 0 && t <= len && t / len < best) best = t / len;
            }
            foreach (var p in PirateNet.All)
            {
                if (p.Mode == PirateMode.Helm) continue;
                float t = RaySphere(ray, p.transform.position + p.transform.up, .5f); if (t > .8f && t <= len && t / len < best) best = t / len;   // skip the shooter's own body at the muzzle
            }
            if (best > 1) return false;
            at = Vector3.Lerp(from, to, best); return true;
        }

        public CreatureView CreatureUnderCrosshair(float range)
        {
            var cam = Camera.main; if (!cam) return null;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            CreatureView best = null; float bt = range;
            foreach (var c in creatures.Values)
            {
                if (!c || c.Dead) continue;
                float t = RaySphere(ray, c.CentreWorld, c.HitRadius * 1.3f); if (t > 0 && t < bt) { bt = t; best = c; }
            }
            return best;
        }

        static float RaySphere(Ray r, Vector3 c, float rad)
        {
            var oc = r.origin - c; float b = Vector3.Dot(oc, r.direction), cc = oc.sqrMagnitude - rad * rad, h = b * b - cc;
            if (h < 0) return -1; h = Mathf.Sqrt(h); float t = -b - h; if (t < 0) t = -b + h; return t;
        }
    }
}

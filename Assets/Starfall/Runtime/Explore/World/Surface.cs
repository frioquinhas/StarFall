// Where the ground is, and the POI cache shared by server and clients.
// SurfaceQuery.Height is the seam with the planet terrain: the core terrain code replaces it with its own
// height sampler; until then planets are perfect spheres.
using System;
using System.Collections.Generic;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public static class SurfaceQuery
    {
        /// <summary>Distance in metres from the planet centre to the ground along a planet-local unit direction.</summary>
        public static Func<Body, Vector3, float> Height = (b, dir) => b.Radius;

        public static float At(Body b, Vector3 localDir) => Height(b, localDir.normalized);
        /// <summary>Planet-local ground point under a planet-local position.</summary>
        public static Vector3 Ground(Body b, Vector3 local, float lift = 0) { var d = local.normalized; return d * (Height(b, d) + lift); }
        /// <summary>Planet-local point of a POI-local offset (x east, y up, z north), dropped onto the ground.</summary>
        public static Vector3 PoiPoint(Body b, Poi poi, Vector3 offset)
        {
            var f = PoiGen.Frame(poi.Dir, poi.Yaw);
            var flat = poi.Dir * b.Radius + f * new Vector3(offset.x, 0, offset.z);
            var d = flat.normalized;
            return d * (Height(b, d) + offset.y);
        }
        public static Quaternion PoiRotation(Body b, Poi poi, Vector3 offset, float yaw)
        {
            var at = PoiPoint(b, poi, offset).normalized;
            var f = PoiGen.Frame(poi.Dir, poi.Yaw);
            var fwd = Vector3.ProjectOnPlane(f * Quaternion.Euler(0, yaw, 0) * Vector3.forward, at).normalized;
            return Quaternion.LookRotation(fwd, at);
        }
    }

    /// <summary>Generated POIs by planet and cell, plus lookups by container id.</summary>
    public static class PoiCache
    {
        static readonly Dictionary<(int, CellKey), List<Poi>> cells = new();
        static readonly Dictionary<ulong, (Poi poi, ContainerSpot spot)> containers = new();
        static readonly Dictionary<ulong, (Poi poi, CreatureSpot spot)> creatures = new();
        static string seed;

        public static void Reset(string s) { if (seed == s) return; seed = s; cells.Clear(); containers.Clear(); creatures.Clear(); }

        public static List<Poi> Cell(Body b, CellKey k)
        {
            var key = (b.Planet.Index, k);
            if (cells.TryGetValue(key, out var list)) return list;
            if (cells.Count > 6000) { cells.Clear(); containers.Clear(); creatures.Clear(); }   // a long walk: forget far cells
            list = PoiGen.Cell(seed, b.Planet, b.Radius, k);
            // nothing stands on open sea (the colossus lair stays: it is the planet's one boss)
            if (PlanetTerrain.Has(b)) list.RemoveAll(p => p.Type != PoiType.Covil && PlanetTerrain.IsSea(b, p.Dir));
            foreach (var p in list)
            {
                PoiLayout.Of(p);
                foreach (var c in p.Containers) containers[c.Id] = (p, c);
                foreach (var c in p.Creatures) creatures[c.Id] = (p, c);
            }
            cells[key] = list;
            return list;
        }

        public static void Around(Body b, Vector3 localPos, float range, List<Poi> into)
        {
            into.Clear();
            if (seed == null || b?.Planet == null || !CreatureGen.Landable(b.Planet)) return;
            var dir = localPos.normalized;
            foreach (var k in PoiGen.CellsAround(dir, b.Radius, range))
                foreach (var p in Cell(b, k))
                    if (Vector3.Angle(dir, p.Dir) * Mathf.Deg2Rad * b.Radius < range + p.Radius) into.Add(p);
        }

        public static bool Container(ulong id, out Poi poi, out ContainerSpot spot)
        {
            if (containers.TryGetValue(id, out var v)) { poi = v.poi; spot = v.spot; return true; }
            poi = null; spot = null; return false;
        }
        public static bool Creature(ulong id, out Poi poi, out CreatureSpot spot)
        {
            if (creatures.TryGetValue(id, out var v)) { poi = v.poi; spot = v.spot; return true; }
            poi = null; spot = null; return false;
        }
        public static string Seed => seed;
    }

    /// <summary>Keeps walkers and bolts out of solid POI pieces (pillars, walls, hulls, rocks).</summary>
    public static class ExploreCollision
    {
        static readonly List<(Body b, Poi poi)> active = new();
        public static void SetActive(IEnumerable<(Body, Poi)> list) { active.Clear(); active.AddRange(list); }
        public static void Add(Body b, Poi poi) { if (!active.Contains((b, poi))) active.Add((b, poi)); }
        public static void Remove(Body b, Poi poi) => active.Remove((b, poi));
        public static void Clear() => active.Clear();

        /// <summary>Pushes a world position out of any solid piece near it. Returns the corrected position.</summary>
        public static Vector3 Resolve(Body body, Vector3 world, ref Vector3 vel, float radius = .35f, bool flora = true)
        {
            if (body == null) return world;
            if (flora) world = ResolveFlora(body, world, ref vel, radius);
            if (active.Count == 0) return world;
            for (int n = 0; n < active.Count; n++)
            {
                var (b, poi) = active[n]; if (b != body) continue;
                var local = b.T.InverseTransformPoint(world);
                var f = PoiGen.Frame(poi.Dir, poi.Yaw);
                var centre = poi.Dir * SurfaceQuery.At(b, poi.Dir);
                var inPoi = Quaternion.Inverse(f) * (local - centre);
                if (new Vector2(inPoi.x, inPoi.z).sqrMagnitude > (poi.Radius + 20) * (poi.Radius + 20)) continue;
                bool moved = false;
                foreach (var o in poi.Obstacles)
                {
                    var d = inPoi - o.Local; if (d.y > o.Size.y || d.y < -3f) continue;
                    if (o.Round)
                    {
                        float rr = Mathf.Max(o.Size.x, o.Size.z) * .5f + radius;
                        var flat = new Vector2(d.x, d.z); float m = flat.magnitude;
                        if (m < rr && m > 1e-4f) { flat *= rr / m; inPoi.x = o.Local.x + flat.x; inPoi.z = o.Local.z + flat.y; moved = true; }
                    }
                    else
                    {
                        var q = Quaternion.Euler(0, o.Yaw, 0); var l = Quaternion.Inverse(q) * new Vector3(d.x, 0, d.z);
                        float hx = o.Size.x * .5f + radius, hz = o.Size.z * .5f + radius;
                        if (Mathf.Abs(l.x) < hx && Mathf.Abs(l.z) < hz)
                        {
                            float px = hx - Mathf.Abs(l.x), pz = hz - Mathf.Abs(l.z);
                            if (px < pz) l.x = Mathf.Sign(l.x) * hx; else l.z = Mathf.Sign(l.z) * hz;
                            var back = q * l; inPoi.x = o.Local.x + back.x; inPoi.z = o.Local.z + back.z; moved = true;
                        }
                    }
                }
                if (moved)
                {
                    var nl = centre + f * inPoi; var nw = b.T.TransformPoint(nl);
                    var push = nw - world; if (push.sqrMagnitude > 1e-6f) { var pn = push.normalized; float vn = Vector3.Dot(vel, pn); if (vn < 0) vel -= pn * vn; }
                    world = nw;
                }
            }
            return world;
        }

        static Vector3 ResolveFlora(Body body, Vector3 world, ref Vector3 vel, float radius)
        {
            if (Flora.SolidsBody != body) return world;
            var local = body.T.InverseTransformPoint(world); bool moved = false;
            foreach (var (g, r) in Flora.Solids)
            {
                var d = local - g; if (d.sqrMagnitude > 64) continue;
                var up = g.normalized; float h = Vector3.Dot(d, up); if (h > r * 6 + 2 || h < -1) continue;
                var flat = d - up * h; float m = flat.magnitude, rr = r + radius;
                if (m < rr && m > 1e-4f) { local += flat / m * (rr - m); moved = true; }
            }
            if (!moved) return world;
            var nw = body.T.TransformPoint(local); var push = (nw - world).normalized; float vn = Vector3.Dot(vel, push); if (vn < 0) vel -= push * vn;
            return nw;
        }

        /// <summary>True if the segment hits a solid piece; returns the hit point.</summary>
        public static bool Raycast(Body body, Vector3 from, Vector3 to, out Vector3 hit)
        {
            hit = to;
            if (body == null) return false;
            const int steps = 6; var prev = from;
            for (int i = 1; i <= steps; i++)
            {
                var p = Vector3.Lerp(from, to, i / (float)steps); var v = Vector3.zero;
                var q = Resolve(body, p, ref v, 0, false);
                if ((q - p).sqrMagnitude > 1e-4f) { hit = prev; return true; }
                prev = p;
            }
            return false;
        }
    }
}

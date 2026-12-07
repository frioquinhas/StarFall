// Turns a POI layout into scenery under the planet's transform: colonnades, caves with glowing crystals,
// tin outposts, wrecked galleons, bone gates of a colossus lair, monoliths with burning glyphs.
using System.Collections.Generic;
using Starfall.Core;
using Starfall.Gen;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public static class PoiBuilder
    {
        public static GameObject Build(Body body, Poi poi)
        {
            var root = new GameObject($"POI {poi.Type} {poi.Name}");
            root.transform.SetParent(body.T, false);
            var pt = body.Planet.Type;
            var stone = ExploreArt.Stone(pt); var wood = ExploreArt.Wood(); var brass = ExploreArt.Brass(); var bone = ExploreArt.Bone();
            var r = new Rng(poi.Seed ^ 0x51u);
            var glow = poi.Type == PoiType.Covil ? new Color(1f, .45f, .2f) : pt switch { PlanetType.Gelado => new Color(.45f, .85f, 1f), PlanetType.Vulcanico => new Color(1f, .5f, .15f), PlanetType.Exotico => new Color(.85f, .45f, 1f), PlanetType.Desertico => new Color(1f, .75f, .3f), _ => new Color(.35f, 1f, .8f) };

            // an artist-made scene for this kind of place replaces the procedural kit
            var art = ExploreArt.Prefab(poi.Type.ToString());
            if (art)
            {
                var inst = Object.Instantiate(art, root.transform);
                inst.transform.SetLocalPositionAndRotation(SurfaceQuery.PoiPoint(body, poi, Vector3.zero), SurfaceQuery.PoiRotation(body, poi, Vector3.zero, 0));
                return root;
            }

            foreach (var p in PoiLayout.Of(poi))
            {
                var at = SurfaceQuery.PoiPoint(body, poi, new Vector3(p.Local.x, 0, p.Local.z));
                // on hills, settle the piece to its lowest footprint corner so no edge hangs in the air
                {
                    float hx = Mathf.Min(p.Size.x * .5f, 8f), hz = Mathf.Min(p.Size.z * .5f, 8f), low = at.magnitude;
                    var yawQ = Quaternion.Euler(0, p.Yaw, 0);
                    for (int cx = -1; cx <= 1; cx += 2) for (int cz = -1; cz <= 1; cz += 2)
                    {
                        var o = yawQ * new Vector3(cx * hx, 0, cz * hz);
                        low = Mathf.Min(low, SurfaceQuery.PoiPoint(body, poi, new Vector3(p.Local.x + o.x, 0, p.Local.z + o.z)).magnitude);
                    }
                    at = at.normalized * Mathf.Max(low - .1f, at.magnitude - 6f);
                }
                var rot = SurfaceQuery.PoiRotation(body, poi, p.Local, p.Yaw) * Quaternion.Euler(p.Tilt, 0, 0);
                var t = new GameObject(p.Kind.ToString()).transform; t.SetParent(root.transform, false);
                t.SetLocalPositionAndRotation(at + at.normalized * p.Local.y, rot);
                var s = p.Size;
                switch (p.Kind)
                {
                    case PieceKind.Pillar:
                    case PieceKind.BrokenPillar:
                        ExploreArt.Part(t, ExploreArt.Block(r.Int(0, 3)), stone, new Vector3(0, -.3f, 0), Quaternion.identity, new Vector3(s.x * 1.5f, .55f, s.x * 1.5f));
                        ExploreArt.Part(t, ExploreArt.Column(p.Kind == PieceKind.BrokenPillar, r.Int(0, 5)), stone, new Vector3(0, .25f, 0), Quaternion.identity, new Vector3(s.x, s.y, s.x));
                        if (p.Kind == PieceKind.Pillar) ExploreArt.Part(t, ExploreArt.Block(r.Int(0, 3)), stone, new Vector3(0, s.y + .2f, 0), Quaternion.identity, new Vector3(s.x * 1.45f, .45f, s.x * 1.45f));
                        else for (int i = 0; i < 3; i++) ExploreArt.Part(t, ExploreArt.Rock(r.Int(0, 6)), stone, new Vector3(r.Range(-1.5f, 1.5f), 0, r.Range(-1.5f, 1.5f)), Quaternion.Euler(0, r.Range(0, 360), 0), Vector3.one * r.Range(.3f, .6f));
                        break;
                    case PieceKind.Wall:
                    {
                        int blocks = Mathf.Max(2, Mathf.RoundToInt(s.x / 1.2f)); int rows = Mathf.Max(1, Mathf.RoundToInt(s.y / .8f));
                        for (int y = 0; y < rows; y++)
                            for (int x = 0; x < blocks; x++)
                            {
                                if (y == rows - 1 && r.Chance(.35f)) continue;   // ragged top
                                float bw = s.x / blocks;
                                ExploreArt.Part(t, ExploreArt.Block(r.Int(0, 5)), stone, new Vector3(-s.x / 2 + bw * (x + .5f) + (y % 2) * bw * .5f, y * (s.y / rows), 0), Quaternion.Euler(0, r.Range(-3, 3), 0), new Vector3(bw * .97f, s.y / rows * .96f, s.z));
                            }
                        break;
                    }
                    case PieceKind.Arch:
                        ExploreArt.Part(t, ExploreArt.Column(false, 1), stone, new Vector3(-s.x / 2, 0, 0), Quaternion.identity, new Vector3(s.z, s.y * .7f, s.z));
                        ExploreArt.Part(t, ExploreArt.Column(false, 2), stone, new Vector3(s.x / 2, 0, 0), Quaternion.identity, new Vector3(s.z, s.y * .7f, s.z));
                        ExploreArt.Part(t, ExploreArt.Arc(Mathf.PI), stone, new Vector3(0, s.y * .7f, 0), Quaternion.Euler(0, 0, 0), new Vector3(s.x / 2, s.x / 2, s.z * 4));
                        ExploreArt.Part(t, ExploreArt.Block(4), stone, new Vector3(0, s.y * .7f + s.x / 2 - .2f, 0), Quaternion.identity, new Vector3(1.2f, 1f, s.z * 1.2f));   // keystone
                        break;
                    case PieceKind.Altar:
                        for (int i = 0; i < 3; i++) ExploreArt.Part(t, ExploreArt.Block(i), stone, new Vector3(0, i * s.y / 3, 0), Quaternion.identity, new Vector3(s.x * (1 - i * .22f), s.y / 3, s.z * (1 - i * .22f)));
                        ExploreArt.Part(t, ExploreArt.Cyl(), brass, new Vector3(0, s.y + .3f, 0), Quaternion.identity, new Vector3(.9f, .6f, .9f));   // brazier
                        break;
                    case PieceKind.Stairs:
                        for (int i = 0; i < 3; i++) ExploreArt.Part(t, ExploreArt.Block(i + 2), stone, new Vector3(0, i * s.y / 3, -i * s.z / 3 + s.z / 3), Quaternion.identity, new Vector3(s.x, s.y / 3, s.z / 3));
                        break;
                    case PieceKind.Rock:
                        ExploreArt.Part(t, ExploreArt.Rock(r.Int(0, 8)), stone, Vector3.zero, Quaternion.Euler(0, r.Range(0, 360), 0), new Vector3(s.x * 1.2f, s.y, s.z));
                        break;
                    case PieceKind.Boulder:
                        ExploreArt.Part(t, ExploreArt.Rock(r.Int(0, 8), .45f), stone, new Vector3(0, s.y * .35f, 0), Quaternion.Euler(r.Range(-10, 10), r.Range(0, 360), 0), s * (p.Variant == 1 ? 1.25f : 1f));
                        break;
                    case PieceKind.CaveShell:
                    {
                        var shell = ExploreArt.Part(t, ExploreArt.Shell(r.Int(0, 3)), DoubleSided(stone), Vector3.zero, Quaternion.identity, new Vector3(s.x * .55f, s.y, s.z * .55f));
                        ExploreArt.Part(t, ExploreArt.Rock(3, .2f), ExploreArt.Dirt(pt), new Vector3(0, -.15f, 0), Quaternion.identity, new Vector3(s.x * 1.05f, .5f, s.z * 1.05f));
                        ExploreArt.PointLight(t, new Vector3(0, 2.5f, 3), glow, 60, 16).gameObject.AddComponent<Flicker>();
                        break;
                    }
                    case PieceKind.Crystal:
                    {
                        var gm = ExploreArt.Glowing(Color.Lerp(glow, Color.white, .4f), glow, 1.6f);
                        int n = r.Int(3, 6);
                        for (int i = 0; i < n; i++)
                            ExploreArt.Part(t, ExploreArt.Crystal(), gm, new Vector3(r.Range(-.4f, .4f), s.y * .4f, r.Range(-.4f, .4f)), Quaternion.Euler(r.Range(-35, 35), r.Range(0, 360), r.Range(-35, 35)), new Vector3(s.x * r.Range(.4f, .9f), s.y * r.Range(.5f, 1.1f), s.x * r.Range(.4f, .9f)));
                        if (r.Chance(.35f)) ExploreArt.PointLight(t, new Vector3(0, .8f, 0), glow, 25, 7);
                        break;
                    }
                    case PieceKind.Hut:
                    {
                        var tin = ExploreArt.Metal(Color.HSVToRGB(r.Range(.05f, .6f), .25f, .55f), .6f);
                        // three walls and a door side with a gap
                        ExploreArt.Part(t, ExploreArt.Box(), tin, new Vector3(0, s.y / 2, s.z / 2), Quaternion.identity, new Vector3(s.x, s.y, .12f));
                        ExploreArt.Part(t, ExploreArt.Box(), tin, new Vector3(-s.x / 2, s.y / 2, 0), Quaternion.identity, new Vector3(.12f, s.y, s.z));
                        ExploreArt.Part(t, ExploreArt.Box(), tin, new Vector3(s.x / 2, s.y / 2, 0), Quaternion.identity, new Vector3(.12f, s.y, s.z));
                        ExploreArt.Part(t, ExploreArt.Box(), tin, new Vector3(-s.x * .32f, s.y / 2, -s.z / 2), Quaternion.identity, new Vector3(s.x * .36f, s.y, .12f));
                        ExploreArt.Part(t, ExploreArt.Box(), tin, new Vector3(s.x * .32f, s.y / 2, -s.z / 2), Quaternion.identity, new Vector3(s.x * .36f, s.y, .12f));
                        ExploreArt.Part(t, ExploreArt.Box(), tin, new Vector3(0, s.y + .25f, 0), Quaternion.Euler(0, 0, 8), new Vector3(s.x * 1.15f, .1f, s.z * 1.15f));
                        ExploreArt.Part(t, ExploreArt.Box(), wood, new Vector3(0, .06f, 0), Quaternion.identity, new Vector3(s.x, .12f, s.z));
                        break;
                    }
                    case PieceKind.Antenna:
                    {
                        var steel = ExploreArt.Metal(new Color(.5f, .5f, .52f), .4f);
                        ExploreArt.Part(t, ExploreArt.Cyl(), steel, new Vector3(0, s.y / 2, 0), Quaternion.identity, new Vector3(s.x, s.y, s.x));
                        for (int i = 0; i < 3; i++) { float a = i * 120f; ExploreArt.Part(t, ExploreArt.Cyl(), steel, Quaternion.Euler(0, a, 0) * new Vector3(0, s.y * .3f, 1.6f), Quaternion.Euler(0, a, 0) * Quaternion.Euler(-28, 0, 0), new Vector3(.06f, s.y * .66f, .06f)); }
                        ExploreArt.Part(t, ExploreArt.Sphere(), steel, new Vector3(0, s.y * .8f, .5f), Quaternion.Euler(70, 0, 0), new Vector3(2.4f, .3f, 2.4f));
                        ExploreArt.Glint(t, new Vector3(0, s.y + .3f, 0), new Color(3f, .4f, .3f), .7f);
                        break;
                    }
                    case PieceKind.Lantern:
                    {
                        float k = s.x;
                        ExploreArt.Part(t, ExploreArt.Cyl(), brass, new Vector3(0, .5f * k, 0), Quaternion.identity, new Vector3(.08f, 1f * k, .08f));
                        ExploreArt.Part(t, ExploreArt.Sphere(), ExploreArt.Glowing(new Color(1, .85f, .6f), new Color(1f, .6f, .25f), 2f), new Vector3(0, 1.15f * k, 0), Quaternion.identity, Vector3.one * .35f * k);
                        ExploreArt.Glint(t, new Vector3(0, 1.15f * k, 0), new Color(1.4f, .8f, .35f), 1.4f * k);
                        ExploreArt.PointLight(t, new Vector3(0, 1.2f * k, 0), p.Variant == 2 ? glow : new Color(1f, .7f, .4f), 45 * k, 12 * k).gameObject.AddComponent<Flicker>();
                        break;
                    }
                    case PieceKind.Campfire:
                    {
                        for (int i = 0; i < 4; i++) ExploreArt.Part(t, ExploreArt.Cyl(), wood, new Vector3(0, .12f, 0), Quaternion.Euler(0, i * 45, 75), new Vector3(.14f, 1.1f, .14f));
                        for (int i = 0; i < 8; i++) { float a = i / 8f * Mathf.PI * 2; ExploreArt.Part(t, ExploreArt.Rock(i), stone, new Vector3(Mathf.Cos(a) * .7f, 0, Mathf.Sin(a) * .7f), Quaternion.identity, Vector3.one * .3f); }
                        ExploreArt.Glint(t, new Vector3(0, .5f, 0), new Color(2.2f, .9f, .25f), 1.3f);
                        ExploreArt.PointLight(t, new Vector3(0, .8f, 0), new Color(1f, .55f, .2f), 70, 12).gameObject.AddComponent<Flicker>();
                        break;
                    }
                    case PieceKind.Tent:
                    {
                        var hide = ExploreArt.Cloth(Color.Lerp(new Color(.45f, .3f, .2f), ExploreArt.StoneTint(pt), .3f));
                        ExploreArt.Part(t, ExploreArt.Cyl(), wood, new Vector3(0, s.y / 2, 0), Quaternion.identity, new Vector3(.12f, s.y, .12f));
                        var tentMesh = ExploreArt.Tent();
                        ExploreArt.Part(t, tentMesh, hide, Vector3.zero, Quaternion.identity, new Vector3(s.x, s.y * .95f, s.z));
                        break;
                    }
                    case PieceKind.Banner:
                        ExploreArt.Part(t, ExploreArt.Cyl(), wood, new Vector3(0, s.y / 2, 0), Quaternion.identity, new Vector3(s.x, s.y, s.x));
                        ExploreArt.Part(t, ExploreArt.Sail(), ExploreArt.Cloth(new Color(.15f, .12f, .14f)), new Vector3(0, s.y - s.z * .4f, s.z * .5f), Quaternion.Euler(0, 90, 0), new Vector3(s.z, s.z * .7f, 1));
                        break;
                    case PieceKind.HullSection:
                    {
                        var hull = ExploreArt.Part(t, ExploreArt.HullPiece(p.Variant), DoubleSided(wood), new Vector3(0, s.y * .25f, 0), Quaternion.Euler(0, 0, 180), new Vector3(s.x, s.y, s.z));
                        ExploreArt.Part(t, ExploreArt.Box(), brass, new Vector3(0, s.y * .72f, 0), Quaternion.identity, new Vector3(.15f, .15f, s.z * .9f));   // gunwale trim
                        ExploreArt.Part(t, ExploreArt.Rock(2, .2f), ExploreArt.Dirt(pt), new Vector3(0, -.2f, 0), Quaternion.identity, new Vector3(s.x * 1.3f, .8f, s.z * 1.1f));
                        break;
                    }
                    case PieceKind.Rib:
                        ExploreArt.Part(t, ExploreArt.Arc(Mathf.PI), wood, new Vector3(0, 0, 0), Quaternion.identity, new Vector3(s.x / 2, s.y, 1.4f));
                        break;
                    case PieceKind.Mast:
                        ExploreArt.Part(t, ExploreArt.Cyl(), wood, new Vector3(0, s.y / 2, 0), Quaternion.identity, new Vector3(s.x, s.y, s.x));
                        if (s.y > 6) ExploreArt.Part(t, ExploreArt.Cyl(), wood, new Vector3(0, s.y * .7f, 0), Quaternion.Euler(0, 0, 90), new Vector3(s.x * .6f, s.y * .4f, s.x * .6f));
                        break;
                    case PieceKind.Monolith:
                    {
                        ExploreArt.Part(t, ExploreArt.Block(7, .03f), ExploreArt.Glyphs(glow), Vector3.zero, Quaternion.identity, s);
                        ExploreArt.Part(t, ExploreArt.Block(8), stone, new Vector3(0, -.3f, 0), Quaternion.identity, new Vector3(s.x * 2.2f, .5f, s.z * 3));
                        ExploreArt.PointLight(t, new Vector3(0, s.y * .5f, s.z), glow, 30, 9);
                        break;
                    }
                    case PieceKind.StoneMarker:
                        ExploreArt.Part(t, ExploreArt.Rock(r.Int(0, 8)), stone, Vector3.zero, Quaternion.Euler(0, r.Range(0, 360), 0), s);
                        break;
                    case PieceKind.DigMound:
                        ExploreArt.Part(t, ExploreArt.Rock(5, .15f), ExploreArt.Dirt(pt), new Vector3(0, -.1f, 0), Quaternion.identity, new Vector3(s.x, s.y, s.z));
                        ExploreArt.Part(t, ExploreArt.Box(), ExploreArt.Plain(new Color(.55f, .08f, .06f), .2f), new Vector3(0, s.y * .55f, 0), Quaternion.Euler(0, 45, 0), new Vector3(s.x * .9f, .06f, .22f));
                        ExploreArt.Part(t, ExploreArt.Box(), ExploreArt.Plain(new Color(.55f, .08f, .06f), .2f), new Vector3(0, s.y * .55f, 0), Quaternion.Euler(0, -45, 0), new Vector3(s.x * .9f, .06f, .22f));
                        break;
                    case PieceKind.Egg:
                    {
                        var shellM = ExploreArt.Glowing(Color.Lerp(glow, Color.white, .6f) * .7f, glow, .5f);
                        ExploreArt.Part(t, ExploreArt.Sphere(), shellM, new Vector3(0, s.y * .45f, 0), Quaternion.identity, new Vector3(s.x, s.y, s.z));
                        break;
                    }
                    case PieceKind.BoneArch:
                        ExploreArt.Part(t, ExploreArt.Arc(Mathf.PI * .92f), bone, Vector3.zero, Quaternion.Euler(0, 0, 7), new Vector3(s.x / 2, s.y, s.z * 5));
                        for (int i = 0; i < 4; i++) ExploreArt.Part(t, ExploreArt.Crystal(), bone, new Vector3(r.Range(-s.x * .45f, s.x * .45f), s.y * r.Range(.4f, .9f), 0), Quaternion.Euler(0, 0, r.Range(-50, 50)), new Vector3(.5f, 2.5f, .5f));
                        break;
                    case PieceKind.Skull:
                    {
                        float k = s.x;
                        ExploreArt.Part(t, ExploreArt.Sphere(), bone, new Vector3(0, .55f * k, 0), Quaternion.identity, new Vector3(1.1f, 1f, 1.3f) * k);
                        ExploreArt.Part(t, ExploreArt.Box(), bone, new Vector3(0, .2f * k, .35f * k), Quaternion.Euler(10, 0, 0), new Vector3(.8f, .3f, .7f) * k);
                        var dark = ExploreArt.Plain(new Color(.03f, .02f, .02f), .1f);
                        ExploreArt.Part(t, ExploreArt.Sphere(), dark, new Vector3(-.22f * k, .6f * k, .52f * k), Quaternion.identity, Vector3.one * .3f * k);
                        ExploreArt.Part(t, ExploreArt.Sphere(), dark, new Vector3(.22f * k, .6f * k, .52f * k), Quaternion.identity, Vector3.one * .3f * k);
                        break;
                    }
                }
            }
            return root;
        }

        static readonly Dictionary<Material, Material> twoSided = new();
        static Material DoubleSided(Material m)
        {
            if (twoSided.TryGetValue(m, out var d) && d) return d;
            d = new Material(m); d.SetFloat("_DoubleSidedEnable", 1); d.SetFloat("_DoubleSidedNormalMode", 1);
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(d);
            twoSided[m] = d; return d;
        }
    }
}

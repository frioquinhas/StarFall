// Pure data from the seed: star, planets, belt, nebula palette, parked ships.
// Nothing here touches Unity objects, so the server and every client generate the same system.
using System.Collections.Generic;
using Starfall.Core;
using UnityEngine;

namespace Starfall.Gen
{
    public enum PlanetType { Oceanico, Verdejante, Desertico, Gelado, Vulcanico, Exotico, Gasoso, Rochoso }
    public enum ShipClass : byte { Chalupa, Corveta, Galeao, Fragata, Bote }
    public enum Faction : byte { Livre, Coroa, Companhia, Irmandade }

    public sealed class PlanetTypeInfo
    {
        public string Label; public Color Atmo; public float Clouds, Sea; public bool HasAtmo;
        public PlanetTypeInfo(string label, uint atmo, float clouds, float sea) { Label = label; HasAtmo = atmo != 0; Atmo = Colors.Hex(atmo); Clouds = clouds; Sea = sea; }
    }

    public sealed class ShipClassInfo
    {
        public string Label; public float Scale; public int Masts; public float Hull, Accel, Turn; public int Crew, Value;
    }

    public sealed class StarInfo { public string Kind; public Color Color; public float Radius; }

    public sealed class PlanetInfo
    {
        public int Index; public PlanetType Type; public string Name, Lore, AtmoName, Danger;
        public float Radius, Orbit, Gravity, Phase, Incl, Tilt, Spin, Hue;
        public bool Rings; public int Moons;
        public Vector3 PositionAt(double t)
        {
            double w = 0.004 * System.Math.Pow(3000.0 / Orbit, 1.5), a = Phase + t * w;
            return new Vector3((float)(System.Math.Cos(a) * Orbit), (float)(System.Math.Sin(a) * Orbit * Incl), (float)(System.Math.Sin(a) * Orbit));
        }
    }

    public sealed class ParkedShip { public ShipClass Class; public Faction Faction; public string Name; public int Planet; public Vector3 Offset; public float Yaw; public int PaintSeed; }

    public sealed class StarSystem
    {
        public string Seed, Name; public StarInfo Star; public List<PlanetInfo> Planets = new();
        public float BeltInner, BeltOuter; public Color[] NebulaPalette; public Vector3 NebulaBand;
        public List<ParkedShip> Parked = new();
        public int HomePlanet;
        public string PortName; public Vector3 PortOffset; public int PortSeed;   // floating port near the home world (offset in design units)
    }

    public static class Colors
    {
        public static Color Hex(uint h) => new Color(((h >> 16) & 255) / 255f, ((h >> 8) & 255) / 255f, (h & 255) / 255f, 1f);
    }

    public static class SystemGenerator
    {
        static readonly string[] Syl = { "ka","vel","or","rin","tha","mar","sel","dra","qui","zen","lo","bar","neth","ys","ca","dor","fen","ira","mo","sab","tor","vex","ul","gar","ae","lis","pha","ro","sti","ven" };
        static readonly string[] Roman = { "I","II","III","IV","V","VI","VII","VIII","IX" };

        public static string Name(Rng r, int min = 2, int max = 3)
        {
            int n = r.Int(min, max); var s = "";
            for (int i = 0; i < n; i++) s += r.Pick(Syl);
            return char.ToUpper(s[0]) + s.Substring(1);
        }

        public static readonly Dictionary<PlanetType, PlanetTypeInfo> Types = new()
        {
            { PlanetType.Oceanico,   new PlanetTypeInfo("Mundo oceânico", 0x6fb8ff, .55f, .62f) },
            { PlanetType.Verdejante, new PlanetTypeInfo("Mundo verdejante", 0x8fd0ff, .45f, .5f) },
            { PlanetType.Desertico,  new PlanetTypeInfo("Mundo desértico", 0xffc58a, .08f, .12f) },
            { PlanetType.Gelado,     new PlanetTypeInfo("Mundo gelado", 0xcfe8ff, .3f, .35f) },
            { PlanetType.Vulcanico,  new PlanetTypeInfo("Mundo vulcânico", 0xff7a4a, .2f, 0f) },
            { PlanetType.Exotico,    new PlanetTypeInfo("Mundo de coral-estelar", 0xd18cff, .3f, .45f) },
            { PlanetType.Gasoso,     new PlanetTypeInfo("Gigante gasoso", 0xffe0b0, 0f, 0f) },
            { PlanetType.Rochoso,    new PlanetTypeInfo("Rocha estéril", 0, 0f, 0f) },
        };

        public static readonly Dictionary<ShipClass, ShipClassInfo> Classes = new()
        {
            { ShipClass.Chalupa, new ShipClassInfo { Label = "Chalupa", Scale = .72f, Masts = 1, Hull = 60, Accel = 70, Turn = 1.3f, Crew = 6, Value = 8000 } },
            { ShipClass.Corveta, new ShipClassInfo { Label = "Corveta", Scale = 1f, Masts = 3, Hull = 110, Accel = 58, Turn = 1f, Crew = 14, Value = 26000 } },
            { ShipClass.Galeao,  new ShipClassInfo { Label = "Galeão mercante", Scale = 1.4f, Masts = 3, Hull = 190, Accel = 34, Turn = .6f, Crew = 22, Value = 45000 } },
            { ShipClass.Fragata, new ShipClassInfo { Label = "Fragata da Coroa", Scale = 1.2f, Masts = 3, Hull = 170, Accel = 60, Turn = .9f, Crew = 30, Value = 70000 } },
            { ShipClass.Bote,    new ShipClassInfo { Label = "Bote salva-vidas", Scale = .3f, Masts = 1, Hull = 30, Accel = 95, Turn = 1.8f, Crew = 2, Value = 1500 } },
        };

        static readonly Dictionary<PlanetType, string[]> Lore = new()
        {
            { PlanetType.Oceanico, new[] { "Marés lentas cobrem quase tudo; diz-se que um galeão estelar repousa nos recifes do sul.", "Pescadores de nuvens vivem em jangadas presas a algas gigantes." } },
            { PlanetType.Verdejante, new[] { "Florestas densas e colónias livres que pagam tributo a quem as proteger.", "Antigos portos piratas jazem cobertos de musgo nas costas do norte." } },
            { PlanetType.Desertico, new[] { "Dunas de vidro e caravanas de contrabandistas que só viajam de noite.", "Ruínas de uma civilização solar aparecem quando as tempestades passam." } },
            { PlanetType.Gelado, new[] { "Gelo eterno sobre um oceano escondido; ecos estranhos sob a crosta.", "Uma estação de mineração abandonada ainda transmite um sinal de socorro." } },
            { PlanetType.Vulcanico, new[] { "Rios de lava e forjas clandestinas onde se fundem canhões ilegais.", "Os fumos escondem um estaleiro pirata de casco negro." } },
            { PlanetType.Exotico, new[] { "Corais luminosos crescem até às nuvens; os nativos falam com cores.", "Um tesouro lendário foi enterrado sob o recife maior, dizem as canções." } },
            { PlanetType.Gasoso, new[] { "Tempestades do tamanho de mundos; refinarias flutuantes colhem gás de impulso.", "Os anéis servem de esconderijo a frotas de saque." } },
            { PlanetType.Rochoso, new[] { "Rocha nua marcada por crateras e destroços de batalhas antigas.", "Mineiros independentes defendem as suas concessões a tiro." } },
        };

        public static StarSystem Generate(string seed)
        {
            var sys = new StarSystem { Seed = seed };
            var r = Rng.Stream(seed, "system");
            var stars = new (string k, uint c, float rad, float w)[] {
                ("Anã vermelha", 0xff8a5c, 260, .22f), ("Estrela laranja", 0xffb46b, 320, .28f), ("Estrela amarela", 0xfff0c8, 380, .26f),
                ("Estrela branca", 0xeef3ff, 440, .14f), ("Gigante azul", 0x9cc4ff, 560, .10f) };
            float x = r.Next(); var st = stars[0];
            foreach (var s in stars) { st = s; if ((x -= s.w) <= 0) break; }
            st.rad *= Config.PlanetScale;
            sys.Star = new StarInfo { Kind = st.k, Color = Colors.Hex(st.c), Radius = st.rad };
            sys.Name = Name(r) + " " + Name(r);

            int n = r.Int(4, 7);
            float orbit = st.rad * 5 + r.Range(400, 900);
            int beltAfter = r.Int(1, n - 2);
            for (int i = 0; i < n; i++)
            {
                var pr = Rng.Stream(seed, "planet" + i);
                float frac = i / (float)(n - 1);
                PlanetType[] pool = frac < .3f ? new[] { PlanetType.Vulcanico, PlanetType.Desertico, PlanetType.Rochoso, PlanetType.Desertico }
                    : frac < .65f ? new[] { PlanetType.Oceanico, PlanetType.Verdejante, PlanetType.Exotico, PlanetType.Desertico, PlanetType.Oceanico }
                    : new[] { PlanetType.Gasoso, PlanetType.Gelado, PlanetType.Gasoso, PlanetType.Exotico, PlanetType.Rochoso };
                var type = pr.Pick(pool);
                float radius = type == PlanetType.Gasoso ? pr.Range(140, 220) : type == PlanetType.Rochoso ? pr.Range(30, 55) : pr.Range(50, 95);
                var p = new PlanetInfo
                {
                    Index = i, Type = type, Radius = radius, Orbit = orbit,
                    Gravity = type == PlanetType.Gasoso ? pr.Range(1.8f, 3.2f) : radius / 70f * pr.Range(.7f, 1.2f),
                    Name = Name(pr) + " " + Roman[i],
                    Phase = pr.Range(0, Mathf.PI * 2), Incl = pr.Range(-.05f, .05f), Tilt = pr.Range(-.4f, .4f), Spin = pr.Range(.01f, .04f),
                    Hue = pr.Range(-1, 1),
                };
                p.Radius = radius *= Config.PlanetScale;   // after gravity: big worlds, walkable gravity
                p.Rings = type == PlanetType.Gasoso ? pr.Chance(.7f) : pr.Chance(.1f);
                p.Moons = type == PlanetType.Gasoso ? pr.Int(1, 3) : pr.Int(0, 1);
                p.Lore = pr.Pick(Lore[type]);
                p.AtmoName = type == PlanetType.Rochoso ? "nenhuma" : type == PlanetType.Gasoso ? "hidrogénio denso" : pr.Pick(new[] { "respirável", "fina", "tóxica", "densa", "respirável" });
                p.Danger = pr.Pick(new[] { "pacífico", "moderado", "perigoso", "mortal" });
                sys.Planets.Add(p);
                orbit += radius * 3 + r.Range(1400, 3200) + (i == beltAfter ? 2200 : 0);
            }
            sys.BeltInner = sys.Planets[beltAfter].Orbit + sys.Planets[beltAfter].Radius * 2.5f + 900;   // clear of the (big) planet and its moons
            sys.BeltOuter = sys.BeltInner + 1000;

            var neb = Rng.Stream(seed, "nebula");
            var pals = new[] {
                new uint[] { 0xe8a23a, 0x7a3fb8, 0xd8507a }, new uint[] { 0xf0c060, 0x5a2f9a, 0x2f8fa8 }, new uint[] { 0xd9783a, 0x9a4fc8, 0xf2d27a },
                new uint[] { 0xc8508a, 0xe8b04a, 0x4a3fb0 }, new uint[] { 0xf0a050, 0x6f3aa8, 0x38a8a0 } };
            var pal = neb.Pick(pals);
            sys.NebulaPalette = new[] { Colors.Hex(pal[0]), Colors.Hex(pal[1]), Colors.Hex(pal[2]) };
            sys.NebulaBand = new Vector3(neb.Range(-1, 1), neb.Range(-1, 1), neb.Range(-1, 1)).normalized;

            // home planet: the most welcoming world; ships wait there for anyone who wants to take them
            sys.HomePlanet = sys.Planets.FindIndex(pl => pl.Type is PlanetType.Verdejante or PlanetType.Oceanico or PlanetType.Exotico);
            if (sys.HomePlanet < 0) sys.HomePlanet = 1;
            var sr = Rng.Stream(seed, "parked");
            var names = new[] { "Fortuna", "Gaivota", "Estrela", "Bonança", "Esperança", "Tormenta", "Sereia", "Vigilante", "Corvo", "Brisa", "Leão", "Aurora" };
            var plan = new (ShipClass c, Faction f)[] { (ShipClass.Corveta, Faction.Livre), (ShipClass.Chalupa, Faction.Irmandade), (ShipClass.Galeao, Faction.Companhia), (ShipClass.Fragata, Faction.Coroa), (ShipClass.Chalupa, Faction.Livre) };
            float hr = sys.Planets[sys.HomePlanet].Radius;
            for (int i = 0; i < plan.Length; i++)
            {
                float ang = i * 0.45f + sr.Range(-.1f, .1f);
                sys.Parked.Add(new ParkedShip
                {
                    Class = plan[i].c, Faction = plan[i].f, Name = sr.Pick(names) + " " + Name(sr, 2, 2), Planet = sys.HomePlanet,
                    Offset = new Vector3(Mathf.Cos(ang) * (hr * 2.4f + 40), hr * .35f + sr.Range(-6, 6), Mathf.Sin(ang) * (hr * 2.4f + 40)),
                    Yaw = sr.Range(0, 360), PaintSeed = sr.Int(0, 1 << 20)
                });
            }
            var por = Rng.Stream(seed, "port");
            float pa = -1.3f + por.Range(-.2f, .2f);
            sys.PortName = "Porto " + Name(por, 2, 3);
            sys.PortOffset = new Vector3(Mathf.Cos(pa) * (hr * 3.0f + 90), hr * .15f, Mathf.Sin(pa) * (hr * 3.0f + 90));
            sys.PortSeed = por.Int(0, 1 << 20);
            return sys;
        }
    }
}

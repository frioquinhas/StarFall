// Blaster bolts on screen: a bright core streak inside a soft coloured sheath with a short comet tail,
// lighting the ground as it passes, bursting into sparks where it lands. Purely visual: the server
// decides hits. Positions are kept in the nearest planet's frame so a floating-origin shift is harmless.
using System.Collections.Generic;
using Starfall.Net;
using Starfall.World;
using UnityEngine;

namespace Starfall.Explore
{
    public static class Bolts
    {
        sealed class Bolt
        {
            public Transform Frame; public Body Body; public Vector3 Pos, Vel; public float Life, Len, Width; public Color Col; public ulong Shooter; public bool Mine;
            public Transform Core, Sheath; public Light Light; public float Splash, Grav; public bool Orb;
        }
        sealed class Spark { public Transform T; public Transform Frame; public Vector3 Pos, Vel; public float Life, Max, Size; }

        static readonly List<Bolt> bolts = new();
        static readonly List<Spark> sparks = new();
        static readonly Stack<Transform> pool = new();
        static Transform root;
        static int lights;

        static Transform Root { get { if (!root) { root = new GameObject("Explore.Bolts").transform; Object.DontDestroyOnLoad(root.gameObject); } return root; } }

        static Transform Quad(Color c, float size)
        {
            Transform t = pool.Count > 0 ? pool.Pop() : null;
            if (!t)
            {
                t = ExploreArt.Part(Root, ExploreArt.Quad(), ExploreArt.Additive(c), Vector3.zero, Quaternion.identity, Vector3.one, false);
            }
            t.GetComponent<MeshRenderer>().sharedMaterial = ExploreArt.Additive(c);
            t.gameObject.SetActive(true); t.localScale = Vector3.one * size;
            return t;
        }
        static void Release(Transform t) { if (!t) return; t.gameObject.SetActive(false); pool.Push(t); }

        public static void Shoot(Vector3 origin, Vector3 dir, BlasterSpec spec, uint shotSeed, bool mine)
        {
            var U = Universe.Instance; Body body = null;
            if (U != null && U.Ready) { body = U.Nearest(origin, out float surf); if (body == null || body.IsStar || surf > 3000) body = null; }
            float width = spec.Type == BlasterType.Trovao ? .5f : spec.Type == BlasterType.Mosquete ? .22f : spec.Type == BlasterType.Bacamarte ? .12f : .16f;
            float len = spec.Type == BlasterType.Mosquete ? 5.5f : spec.Type == BlasterType.Bacamarte ? 1.2f : spec.Type == BlasterType.Trovao ? 1.6f : 2.6f;
            int i = 0;
            foreach (var d in ExploreServer.Pellets(spec, dir, shotSeed))
            {
                var b = new Bolt { Body = body, Frame = body?.T, Life = spec.Range / spec.BoltSpeed, Len = len, Width = width, Col = spec.Bolt, Mine = mine, Splash = spec.Splash };
                b.Pos = b.Frame ? b.Frame.InverseTransformPoint(origin) : origin;
                b.Vel = (b.Frame ? b.Frame.InverseTransformDirection(d) : d) * spec.BoltSpeed;
                b.Core = Quad(Color.Lerp(spec.Bolt, Color.white, .75f) * 4f, 1);
                b.Sheath = Quad(spec.Bolt * 2.2f, 1);
                if (i == 0 && lights < 6) { b.Light = ExploreArt.PointLight(b.Core, Vector3.zero, spec.Bolt, 160 * (spec.Splash > 0 ? 2 : 1), 9); lights++; }
                bolts.Add(b); i++;
            }
            // muzzle flash
            Burst(origin, dir, spec.Bolt, spec.Splash > 0 ? 8 : 4, .25f, 4f, body?.T);
            Sfx.Shot(spec, origin);
        }

        static readonly Color GrenadeColor = new Color(.55f, .9f, 1f);

        /// <summary>An ether grenade arcing under the planet's gravity; same rules as the server's, so it bursts where the damage lands.</summary>
        public static void Lob(Vector3 origin, Vector3 vel)
        {
            var U = Universe.Instance; Body body = null;
            if (U != null && U.Ready) { body = U.Nearest(origin, out float surf); if (body == null || body.IsStar || surf > 3000) body = null; }
            var b = new Bolt { Body = body, Frame = body?.T, Life = ExploreServer.GrenadeFuse, Len = .3f, Width = .7f, Col = GrenadeColor, Splash = ExploreServer.GrenadeSplash, Grav = body != null ? body.SurfaceG : 0, Orb = true };
            b.Pos = b.Frame ? b.Frame.InverseTransformPoint(origin) : origin;
            b.Vel = b.Frame ? b.Frame.InverseTransformDirection(vel) : vel;
            b.Core = Quad(Color.Lerp(GrenadeColor, Color.white, .6f) * 3f, 1);
            b.Sheath = Quad(GrenadeColor * 1.6f, 1);
            if (lights < 6) { b.Light = ExploreArt.PointLight(b.Core, Vector3.zero, GrenadeColor, 90, 6); lights++; }
            bolts.Add(b);
            Sfx.Play(Sfx.Clip.Click, origin, .6f, .6f);
        }

        static void Burst(Vector3 at, Vector3 normal, Color c, int n, float size, float speed, Transform frame)
        {
            for (int i = 0; i < n; i++)
            {
                var s = new Spark { Frame = frame, Max = Random.Range(.15f, .4f), Size = size * Random.Range(.6f, 1.4f) };
                s.Life = s.Max;
                var v = (normal * .8f + Random.insideUnitSphere).normalized * speed * Random.Range(.4f, 1.2f);
                s.Pos = frame ? frame.InverseTransformPoint(at) : at; s.Vel = frame ? frame.InverseTransformDirection(v) : v;
                s.T = Quad(c * 3f, s.Size);
                sparks.Add(s);
            }
        }

        public static void Tick(float dt)
        {
            var cam = Camera.main; if (!cam) return;
            var W = ExploreWorld.Instance;
            for (int i = bolts.Count - 1; i >= 0; i--)
            {
                var b = bolts[i];
                var from = b.Frame ? b.Frame.TransformPoint(b.Pos) : b.Pos;
                if (b.Grav > 0 && b.Frame) b.Vel -= b.Pos.normalized * b.Grav * dt;
                b.Pos += b.Vel * dt; b.Life -= dt;
                var to = b.Frame ? b.Frame.TransformPoint(b.Pos) : b.Pos;
                bool hit = b.Orb && b.Life <= 0;   // grenades burst when the fuse runs out
                var at = to; var nrm = b.Orb && b.Frame ? b.Frame.TransformDirection(b.Pos.normalized) : -(to - from).normalized;
                bool armed = !b.Orb || ExploreServer.GrenadeFuse - b.Life > .2f;
                if (b.Body != null && armed)
                {
                    var lt = b.Body.T.InverseTransformPoint(to);
                    if (hit) { }
                    else if (lt.magnitude < SurfaceQuery.At(b.Body, lt)) { hit = true; nrm = b.Body.T.TransformDirection(lt.normalized); at = b.Body.T.TransformPoint(SurfaceQuery.Ground(b.Body, lt)); }
                    else if (ExploreCollision.Raycast(b.Body, from, to, out var hp)) { hit = true; at = hp; }
                }
                if (!hit && armed && W != null && W.VisualHit(from, to, out var vh)) { hit = true; at = vh; }
                if (hit || b.Life <= 0)
                {
                    if (hit)
                    {
                        Burst(at, nrm, b.Col, b.Splash > 0 ? 22 : 9, b.Splash > 0 ? .9f : .3f, b.Splash > 0 ? 9f : 5f, b.Frame);
                        if (b.Splash > 0) Burst(at, nrm, new Color(1f, .6f, .25f), 10, 2.2f, 3f, b.Frame);
                        if (b.Orb) { Burst(at, nrm, Color.white, 14, 3.2f, 2f, b.Frame); Burst(at, nrm, b.Col, 30, .5f, 14f, b.Frame); Flash(at, b.Col); }
                        Sfx.Impact(at, b.Splash > 0);
                    }
                    if (b.Light) { Object.Destroy(b.Light.gameObject); lights--; }
                    Release(b.Core); Release(b.Sheath); bolts.RemoveAt(i); continue;
                }
                if (b.Orb)
                {
                    // a pulsing glass orb: two camera-facing glows, the fuse quickens the pulse
                    float pulse = 1f + .35f * Mathf.Sin(Time.time * Mathf.Lerp(30f, 8f, b.Life / ExploreServer.GrenadeFuse));
                    var look = Quaternion.LookRotation(to - cam.transform.position);
                    b.Core.SetPositionAndRotation(to, look); b.Core.localScale = Vector3.one * .28f * pulse;
                    b.Sheath.SetPositionAndRotation(to, look); b.Sheath.localScale = Vector3.one * .9f * pulse;
                    continue;
                }
                // a streak from the head back along the velocity, turned to face the camera
                var dir = (to - from).normalized; if (dir.sqrMagnitude < .5f) dir = (b.Frame ? b.Frame.TransformDirection(b.Vel) : b.Vel).normalized;
                var mid = to - dir * b.Len * .5f;
                var toCam = (cam.transform.position - mid).normalized;
                var side = Vector3.Cross(dir, toCam).normalized; var face = Vector3.Cross(side, dir);
                var rot = Quaternion.LookRotation(face, dir);
                b.Core.SetPositionAndRotation(mid, rot); b.Core.localScale = new Vector3(b.Width * .45f, b.Len, 1);
                b.Sheath.SetPositionAndRotation(mid - dir * b.Len * .15f, rot); b.Sheath.localScale = new Vector3(b.Width * 2.2f, b.Len * 1.35f, 1);
            }
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                var s = sparks[i]; s.Life -= dt;
                if (s.Life <= 0) { Release(s.T); sparks.RemoveAt(i); continue; }
                s.Pos += s.Vel * dt; s.Vel *= Mathf.Exp(-dt * 4);
                var w = s.Frame ? s.Frame.TransformPoint(s.Pos) : s.Pos;
                s.T.SetPositionAndRotation(w, Quaternion.LookRotation(w - cam.transform.position));
                s.T.localScale = Vector3.one * s.Size * (s.Life / s.Max);
            }
        }

        /// <summary>A short bright light where a grenade bursts.</summary>
        static void Flash(Vector3 at, Color c)
        {
            var l = ExploreArt.PointLight(Root, Root.InverseTransformPoint(at), c, 900, 16);
            l.gameObject.AddComponent<FadeLight>();
        }

        /// <summary>Bolts and sparks flying in open space keep world positions: move them with the origin.</summary>
        public static void OnShift(Vector3 delta)
        {
            foreach (var b in bolts) if (!b.Frame) b.Pos -= delta;
            foreach (var s in sparks) if (!s.Frame) s.Pos -= delta;
        }

        public static void Clear()
        {
            foreach (var b in bolts) { Release(b.Core); Release(b.Sheath); if (b.Light) Object.Destroy(b.Light.gameObject); }
            foreach (var s in sparks) Release(s.T);
            bolts.Clear(); sparks.Clear(); lights = 0;
        }
    }

    /// <summary>Fades a light out over a short time and removes it.</summary>
    public sealed class FadeLight : MonoBehaviour
    {
        Light l; float t0, i0;
        void Start() { l = GetComponent<Light>(); t0 = Time.time; i0 = l ? l.intensity : 0; }
        void Update() { float k = 1 - (Time.time - t0) / .45f; if (k <= 0 || !l) { Destroy(gameObject); return; } l.intensity = i0 * k * k; }
    }
}

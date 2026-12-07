// Procedural sound effects, synthesised at startup (no audio files, no borrowed sounds): ether blaster
// shots with a crystal ring and a falling pitch, sizzling impacts, vents, coins, creature growls.
using System.Collections.Generic;
using UnityEngine;

namespace Starfall.Explore
{
    public static class Sfx
    {
        public enum Clip { Equip, Vent, Heal, Coins, Click, Overheat, Ready, Hurt, HitMark, Kill, Loot, Dig, Impact, Boom, Growl, Roar, Swish }
        const int Rate = 44100;
        static readonly Dictionary<Clip, AudioClip> clips = new();
        static readonly Dictionary<int, AudioClip> shots = new();
        static readonly List<AudioSource> sources = new();
        static Transform root; static int next;

        static AudioClip Make(string name, float seconds, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate); var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1, 1);
            var c = AudioClip.Create(name, n, 1, Rate, false); c.SetData(data, 0);
            return c;
        }

        static float Noise(float t) { uint x = (uint)(t * Rate) * 747796405u + 2891336453u; x = ((x >> (int)((x >> 28) + 4)) ^ x) * 277803737u; return ((x >> 22) ^ x) / (float)uint.MaxValue * 2 - 1; }
        static float Env(float t, float a, float d) => t < a ? t / a : Mathf.Exp(-(t - a) / d);

        static AudioClip Get(Clip c)
        {
            if (clips.TryGetValue(c, out var k) && k) return k;
            k = c switch
            {
                Clip.Equip => Make("equip", .25f, t => (Mathf.Sin(t * 900 * 6.283f) * .3f + Noise(t) * .2f) * Env(t, .002f, .03f) + Mathf.Sin(t * 1400 * 6.283f) * .2f * Env(t - .08f > 0 ? t - .08f : 0, .002f, .04f) * (t > .08f ? 1 : 0)),
                Clip.Vent => Make("vent", .9f, t => Noise(t) * .35f * Env(t, .02f, .35f) * (1 + Mathf.Sin(t * 40) * .3f)),
                Clip.Heal => Make("heal", .6f, t => (Mathf.Sin(t * (520 + t * 400) * 6.283f) + Mathf.Sin(t * (780 + t * 600) * 6.283f) * .5f) * .25f * Env(t, .05f, .25f)),
                Clip.Coins => Make("coins", .7f, t => { float s = 0; for (int i = 0; i < 6; i++) { float tt = t - i * .07f; if (tt > 0) s += Mathf.Sin(tt * (2600 + i * 310) * 6.283f) * Env(tt, .001f, .05f); } return s * .2f; }),
                Clip.Click => Make("click", .08f, t => Noise(t) * .4f * Env(t, .001f, .01f)),
                Clip.Overheat => Make("overheat", 1.2f, t => (Noise(t) * .3f + Mathf.Sin(t * 180 * 6.283f) * .2f) * Env(t, .01f, .5f)),
                Clip.Ready => Make("ready", .3f, t => Mathf.Sin(t * 1800 * 6.283f) * .2f * Env(t, .005f, .08f)),
                Clip.Hurt => Make("hurt", .3f, t => (Mathf.Sin(t * (160 - t * 200) * 6.283f) * .5f + Noise(t) * .3f) * Env(t, .003f, .08f)),
                Clip.HitMark => Make("hit", .09f, t => Mathf.Sin(t * 2400 * 6.283f) * .3f * Env(t, .001f, .02f)),
                Clip.Kill => Make("kill", .35f, t => (Mathf.Sin(t * 1600 * 6.283f) + Mathf.Sin(t * 2400 * 6.283f)) * .2f * Env(t, .002f, .12f)),
                Clip.Loot => Make("loot", .8f, t => { float s = 0; float[] f = { 660, 880, 1320 }; for (int i = 0; i < 3; i++) { float tt = t - i * .09f; if (tt > 0) s += Mathf.Sin(tt * f[i] * 6.283f) * Env(tt, .004f, .2f); } return s * .2f; }),
                Clip.Dig => Make("dig", .25f, t => Noise(t) * .5f * Env(t, .005f, .06f) * (1 - t * 3)),
                Clip.Impact => Make("impact", .45f, t => (Noise(t) * .6f * Env(t, .001f, .07f) + Mathf.Sin(t * (300 - t * 300) * 6.283f) * .3f * Env(t, .001f, .1f))),
                Clip.Boom => Make("boom", 1.6f, t => (Noise(t) * .7f * Env(t, .005f, .35f) + Mathf.Sin(t * (70 - t * 30) * 6.283f) * .6f * Env(t, .01f, .5f))),
                Clip.Growl => Make("growl", 1.1f, t => Mathf.Sin(t * 90 * 6.283f + Mathf.Sin(t * 31 * 6.283f) * 4) * .4f * Env(t, .15f, .4f) * (1 + Noise(t) * .3f)),
                Clip.Swish => Make("swish", .3f, t => { float n = Noise(t) * .5f + Noise(t + .0001f) * .5f; return n * Mathf.Sin(t * (900 + t * 2600) * 6.283f) * .45f * Env(t, .07f, .08f); }),
                _ => Make("roar", 2.4f, t => (Mathf.Sin(t * 55 * 6.283f + Mathf.Sin(t * 17 * 6.283f) * 7) * .5f + Noise(t) * .25f) * Env(t, .3f, .9f)),
            };
            clips[c] = k; return k;
        }

        /// <summary>A shot sound per blaster type and bolt colour, so every gun sounds a little different.</summary>
        static AudioClip ShotClip(BlasterSpec s)
        {
            int key = (int)s.Type * 16 + Mathf.RoundToInt(s.Bolt.r * 3) * 4 + Mathf.RoundToInt(s.Bolt.b * 3);
            if (shots.TryGetValue(key, out var c) && c) return c;
            float f0 = s.Type switch { BlasterType.Garrucha => 1250, BlasterType.Carabina => 1500, BlasterType.Mosquete => 900, BlasterType.Bacamarte => 520, _ => 300 };
            f0 *= 1 + (s.Bolt.r - s.Bolt.b) * .12f;
            float len = s.Type == BlasterType.Trovao ? .9f : s.Type == BlasterType.Mosquete ? .55f : .32f;
            float ring = s.Type == BlasterType.Bacamarte ? .2f : .55f;
            c = Make("shot" + key, len, t =>
            {
                // a falling "pew" carrier, a crystal ring overtone and a crackle of discharge
                float sweep = f0 * (1 + 2.2f * Mathf.Exp(-t * 30));
                float phase = sweep * t * 6.283f;
                float body = Mathf.Sin(phase + Mathf.Sin(phase * .5f) * 1.5f) * Env(t, .001f, len * .25f);
                float crystal = Mathf.Sin(t * f0 * 2.76f * 6.283f) * ring * Env(t, .002f, len * .45f);
                float crackle = Noise(t) * (s.Type == BlasterType.Bacamarte ? .6f : .25f) * Env(t, .0005f, .03f);
                float sub = s.Type == BlasterType.Trovao ? Mathf.Sin(t * 60 * 6.283f) * .6f * Env(t, .005f, .3f) : 0;
                return (body * .45f + crystal * .25f + crackle + sub) * .8f;
            });
            shots[key] = c; return c;
        }

        static AudioSource Source()
        {
            if (!root) { root = new GameObject("Explore.Sfx").transform; Object.DontDestroyOnLoad(root.gameObject); }
            if (sources.Count < 24)
            {
                var a = new GameObject("som").AddComponent<AudioSource>(); a.transform.SetParent(root, false);
                a.playOnAwake = false; a.spatialBlend = 1; a.rolloffMode = AudioRolloffMode.Logarithmic; a.minDistance = 3; a.maxDistance = 220; a.dopplerLevel = 0;
                sources.Add(a); return a;
            }
            var s = sources[next = (next + 1) % sources.Count]; return s;
        }

        public static void Play(Clip c, Vector3 at, float vol = 1, float pitch = 1)
        {
            if (Application.isBatchMode) return;
            var a = Source(); a.transform.position = at; a.pitch = pitch * Random.Range(.96f, 1.04f); a.volume = vol; a.clip = Get(c); a.Play();
        }

        public static void Shot(BlasterSpec s, Vector3 at)
        {
            if (Application.isBatchMode) return;
            var a = Source(); a.transform.position = at; a.pitch = Random.Range(.95f, 1.05f); a.volume = s.Type == BlasterType.Trovao ? 1f : .7f; a.clip = ShotClip(s); a.Play();
        }

        public static void Impact(Vector3 at, bool big) => Play(big ? Clip.Boom : Clip.Impact, at, big ? 1f : .5f);
    }
}

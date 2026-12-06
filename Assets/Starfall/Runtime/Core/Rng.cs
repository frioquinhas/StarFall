// Deterministic randomness. Every subsystem draws from its own stream (seed, tag),
// so adding a new generator never shifts what older generators produce.
// Same algorithms as the web prototype (string hash + mulberry32).
using System;
using System.Collections.Generic;

namespace Starfall.Core
{
    public sealed class Rng
    {
        public const int GeneratorVersion = 1;
        uint state;

        public Rng(uint seed) { state = seed; }
        public static Rng Stream(string seed, string tag) => new Rng(Hash(seed + "|" + tag));

        public static uint Hash(string s)
        {
            uint h = 1779033703u ^ (uint)s.Length;
            for (int i = 0; i < s.Length; i++)
            {
                h = (h ^ s[i]) * 3432918353u;
                h = (h << 13) | (h >> 19);
            }
            h = (h ^ (h >> 16)) * 2246822507u;
            h = (h ^ (h >> 13)) * 3266489909u;
            return h ^ (h >> 16);
        }

        // mulberry32
        public float Next()
        {
            state += 0x6D2B79F5u;
            uint t = state;
            t = (t ^ (t >> 15)) * (1u | t);
            t = (t + ((t ^ (t >> 7)) * (61u | t))) ^ t;
            return ((t ^ (t >> 14)) >> 8) / 16777216f;
        }
        public float Range(float a, float b) => a + (b - a) * Next();
        public int Int(int a, int bInclusive) => a + (int)Math.Floor((bInclusive - a + 1) * Next());
        public T Pick<T>(IReadOnlyList<T> list) => list[Math.Min(list.Count - 1, (int)(Next() * list.Count))];
        public bool Chance(float p) => Next() < p;
    }

    // Seeded 3D value noise with fractal sum, used for planets, clouds and nebulae.
    public sealed class Noise
    {
        readonly int[] p = new int[512];
        readonly float[] v = new float[256];

        public Noise(Rng r)
        {
            for (int i = 0; i < 256; i++) { p[i] = i; v[i] = r.Next() * 2f - 1f; }
            for (int i = 255; i > 0; i--) { int j = (int)(r.Next() * (i + 1)); (p[i], p[j]) = (p[j], p[i]); }
            for (int i = 0; i < 256; i++) p[i + 256] = p[i];
        }

        static float F(float t) => t * t * (3f - 2f * t);
        static float L(float a, float b, float t) => a + (b - a) * t;

        public float Sample(float x, float y, float z)
        {
            int X = (int)Math.Floor(x), Y = (int)Math.Floor(y), Z = (int)Math.Floor(z);
            int xi = X & 255, yi = Y & 255, zi = Z & 255;
            float u = F(x - X), w = F(y - Y), s = F(z - Z);
            int A = p[xi] + yi, AA = p[A] + zi, AB = p[A + 1] + zi, B = p[xi + 1] + yi, BA = p[B] + zi, BB = p[B + 1] + zi;
            return L(L(L(v[p[AA]], v[p[BA]], u), L(v[p[AB]], v[p[BB]], u), w),
                     L(L(v[p[AA + 1]], v[p[BA + 1]], u), L(v[p[AB + 1]], v[p[BB + 1]], u), w), s);
        }

        public float Fbm(float x, float y, float z, int octaves = 5)
        {
            float a = 0, amp = .5f, fr = 1;
            for (int i = 0; i < octaves; i++) { a += amp * Sample(x * fr, y * fr, z * fr); fr *= 2.03f; amp *= .5f; }
            return a;
        }
    }
}

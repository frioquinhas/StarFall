// Every sound of flight is synthesised at startup on a worker thread: no audio files, no licences.
// Loops are made seamless by crossfading their tail into their head. The music is a set of slow pad
// chords and glassy bell notes that MusicDirector strings together, so it never repeats exactly.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Starfall.Flight
{
    public sealed class SynthBank
    {
        public const int Rate = 44100;
        public AudioClip Rumble, Roar, Sail, Spool, Wind, JumpIn, JumpOut, Thunder, Shimmer;
        public AudioClip[] Chords, Bells;
        public bool Ready { get; private set; }

        sealed class Raw { public string Name; public float[] Data; public int Channels = 1; }

        public static SynthBank Start(MonoBehaviour host)
        {
            var bank = new SynthBank();
            var task = Task.Run(() => MakeAll());
            host.StartCoroutine(bank.Wait(task));
            return bank;
        }

        System.Collections.IEnumerator Wait(Task<List<Raw>> task)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) { Debug.LogException(task.Exception); yield break; }
            var map = new Dictionary<string, AudioClip>();
            foreach (var r in task.Result)
            {
                var c = AudioClip.Create(r.Name, r.Data.Length / r.Channels, r.Channels, Rate, false);
                c.SetData(r.Data, 0); map[r.Name] = c;
            }
            Rumble = map["rumble"]; Roar = map["roar"]; Sail = map["sail"]; Spool = map["spool"]; Wind = map["wind"];
            JumpIn = map["jumpin"]; JumpOut = map["jumpout"]; Thunder = map["thunder"]; Shimmer = map["shimmer"];
            var ch = new List<AudioClip>(); for (int i = 0; map.ContainsKey("chord" + i); i++) ch.Add(map["chord" + i]); Chords = ch.ToArray();
            var be = new List<AudioClip>(); for (int i = 0; map.ContainsKey("bell" + i); i++) be.Add(map["bell" + i]); Bells = be.ToArray();
            Ready = true;
        }

        // ---------------- building blocks ----------------
        sealed class Lp { float y; public float Run(float x, float a) => y += (x - y) * a; }       // one-pole low pass, a = 0..1
        sealed class Svf                                                                           // state-variable band pass
        {
            float lo, bp;
            public float Band(float x, float f, float q) { float F = 2 * Mathf.Sin(Mathf.PI * Mathf.Min(f, Rate / 6f) / Rate); float hp = x - lo - q * bp; bp += F * hp; lo += F * bp; return bp; }
        }
        static float A(float hz) => 1 - Mathf.Exp(-2 * Mathf.PI * hz / Rate);

        static float[] Loop(float[] buf, int fade)
        {
            // buf holds len + fade samples; fold the tail over the head
            int len = buf.Length - fade; var o = new float[len];
            Array.Copy(buf, o, len);
            for (int i = 0; i < fade; i++) { float t = i / (float)fade; o[i] = buf[len + i] * (1 - t) + buf[i] * t; }
            return o;
        }
        static void Normalize(float[] b, float peak) { float m = 1e-6f; foreach (var x in b) m = Mathf.Max(m, Mathf.Abs(x)); float k = peak / m; for (int i = 0; i < b.Length; i++) b[i] *= k; }

        static List<Raw> MakeAll()
        {
            var o = new List<Raw>();
            var rnd = new System.Random(1234);
            float N() => (float)(rnd.NextDouble() * 2 - 1);

            // engine: a soft, deep hum and a warm low rush, slowly breathing (no buzzy saws, no fast throb)
            {
                int len = Rate * 8, fade = Rate; var b = new float[len + fade]; var lp = new Lp(); var lp2 = new Lp(); float brown = 0;
                for (int i = 0; i < b.Length; i++)
                {
                    float t = i / (float)Rate;
                    brown = Mathf.Clamp(brown + N() * .02f, -1, 1) * .998f;
                    float hum = Mathf.Sin(t * Mathf.PI * 2 * 46f) + Mathf.Sin(t * Mathf.PI * 2 * 46.5f) * .7f + Mathf.Sin(t * Mathf.PI * 2 * 92f) * .25f;
                    float breathe = .8f + .2f * Mathf.Sin(t * Mathf.PI * 2 * .25f);   // 0.25 Hz, whole cycles in 8 s
                    b[i] = lp.Run(lp2.Run(brown * 3f, A(220)), A(140)) + hum * .22f * breathe;
                }
                Normalize(b, .8f); o.Add(new Raw { Name = "rumble", Data = Loop(b, fade) });
            }
            // boost roar: torn pink noise through a resonant band, crackle
            {
                int len = Rate * 3, fade = Rate / 3; var b = new float[len + fade]; var f1 = new Svf(); var f2 = new Svf(); var lp = new Lp();
                for (int i = 0; i < b.Length; i++)
                {
                    float t = i / (float)Rate;
                    float n = lp.Run(N(), .5f);
                    float sweep = 520 + 160 * Mathf.Sin(t * Mathf.PI * 2 * (2f / 3f) * 1);
                    b[i] = f1.Band(n, sweep * .7f, .45f) * 1.2f + f2.Band(n, 900, .6f) * .2f;   // a smooth rush, no crackle
                }
                Normalize(b, .8f); o.Add(new Raw { Name = "roar", Data = Loop(b, fade) });
            }
            // solar sails: soft wind whose colour drifts, plus a glassy shimmering chord (the sails singing in the light)
            {
                int len = Rate * 8, fade = Rate; var b = new float[len + fade]; var f = new Svf(); var lp = new Lp();
                float[] partials = { 220f, 277.18f, 329.63f, 440f, 554.37f, 659.26f, 880f };
                for (int i = 0; i < b.Length; i++)
                {
                    float t = i / (float)Rate;
                    float wind = f.Band(lp.Run(N(), .6f), 700 + 400 * Mathf.Sin(t * Mathf.PI * 2 / 8f) + 200 * Mathf.Sin(t * Mathf.PI * 2 / 4f), .25f);
                    float glass = 0;
                    for (int p = 0; p < partials.Length; p++) glass += Mathf.Sin(t * Mathf.PI * 2 * partials[p] * (1 + .0015f * Mathf.Sin(t * (p + 1) * .7f))) * (.5f + .5f * Mathf.Sin(t * Mathf.PI * 2 * (p + 1) / 8f)) / (p + 2);
                    b[i] = wind * .9f + glass * .12f;
                }
                Normalize(b, .7f); o.Add(new Raw { Name = "sail", Data = Loop(b, fade) });
            }
            // jump spool: a whine with harmonics and a fast tremolo; pitch is raised live as it charges
            {
                int len = Rate * 2, fade = Rate / 4; var b = new float[len + fade];
                for (int i = 0; i < b.Length; i++)
                {
                    float t = i / (float)Rate;
                    float w = Mathf.Sin(t * Mathf.PI * 2 * 220) + .5f * Mathf.Sin(t * Mathf.PI * 2 * 440) + .25f * Mathf.Sin(t * Mathf.PI * 2 * 663) + .15f * Mathf.Sin(t * Mathf.PI * 2 * 110);
                    b[i] = w * (.7f + .3f * Mathf.Sin(t * Mathf.PI * 2 * 12)) + N() * .05f;
                }
                Normalize(b, .6f); o.Add(new Raw { Name = "spool", Data = Loop(b, fade) });
            }
            // speed wind: airy rush that grows with the streaks
            {
                int len = Rate * 4, fade = Rate / 2; var b = new float[len + fade]; var f = new Svf(); var lp = new Lp();
                for (int i = 0; i < b.Length; i++) { float t = i / (float)Rate; b[i] = f.Band(N(), 1800 + 600 * Mathf.Sin(t * Mathf.PI * 2 / 4f), .6f) - lp.Run(N(), .02f) * .2f; }
                Normalize(b, .6f); o.Add(new Raw { Name = "wind", Data = Loop(b, fade) });
            }
            // shimmer: tiny high glints for stardust
            {
                int len = Rate * 4, fade = Rate / 2; var b = new float[len + fade]; var r2 = new System.Random(5);
                for (int k = 0; k < 60; k++)
                {
                    int at = r2.Next(len); float hz = 2000 + (float)r2.NextDouble() * 4000;
                    for (int i = 0; i < Rate / 3 && at + i < b.Length; i++) { float t = i / (float)Rate; b[at + i] += Mathf.Sin(t * Mathf.PI * 2 * hz) * Mathf.Exp(-t * 14) * .3f; }
                }
                Normalize(b, .5f); o.Add(new Raw { Name = "shimmer", Data = Loop(b, fade) });
            }
            // jump in: rising reverse swell, then a deep boom with a bright crack and a falling chime
            {
                int len = (int)(Rate * 3.2f); var b = new float[len]; var f = new Svf(); var lp = new Lp();
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)Rate, s = 0;
                    if (t < .6f) { float k = t / .6f; s += f.Band(N(), 400 + 4000 * k * k, .3f) * k * k * k * 1.4f; }
                    else
                    {
                        float u = t - .6f;
                        s += Mathf.Sin(2 * Mathf.PI * (55 * u - 30 * (1 - Mathf.Exp(-u * 3)) / 3f)) * Mathf.Exp(-u * 1.6f) * 1.2f;
                        s += lp.Run(N(), .4f) * Mathf.Exp(-u * 9) * 1.1f;
                        s += Mathf.Sin(2 * Mathf.PI * 1320 * u * (1 - u * .1f)) * Mathf.Exp(-u * 2.5f) * .15f;
                    }
                    b[i] = s;
                }
                Normalize(b, .95f); o.Add(new Raw { Name = "jumpin", Data = b });
            }
            // jump out: a whoomp with a closing sweep
            {
                int len = (int)(Rate * 2.4f); var b = new float[len]; var f = new Svf();
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)Rate;
                    b[i] = f.Band(N(), 3000 * Mathf.Exp(-t * 3) + 120, .4f) * Mathf.Exp(-t * 2.2f) * 1.3f + Mathf.Sin(2 * Mathf.PI * (70 * t - 20 * t * t)) * Mathf.Exp(-t * 2.5f);
                }
                Normalize(b, .9f); o.Add(new Raw { Name = "jumpout", Data = b });
            }
            // thunder: crack then long rolling rumble
            {
                int len = Rate * 5; var b = new float[len]; var lp = new Lp(); var lp2 = new Lp(); float brown = 0;
                for (int i = 0; i < len; i++)
                {
                    float t = i / (float)Rate;
                    brown = Mathf.Clamp(brown + N() * .05f, -1, 1) * .997f;
                    float roll = 1 + .6f * Mathf.Sin(t * 5.3f) * Mathf.Sin(t * 2.1f);
                    b[i] = lp.Run(N(), .7f) * Mathf.Exp(-t * 18) * 1.5f + lp2.Run(brown, A(200)) * 3 * Mathf.Exp(-t * .8f) * roll * Mathf.Clamp01(t * 20);
                }
                Normalize(b, .9f); o.Add(new Raw { Name = "thunder", Data = b });
            }

            // music: lush pads in a warm, wondering key (D lydian colours), stereo, with a simple reverb
            int[][] chords = { new[] { 50, 57, 62, 66, 69, 76 }, new[] { 47, 54, 62, 66, 69, 73 }, new[] { 43, 50, 59, 62, 66, 73 }, new[] { 45, 52, 61, 64, 69, 71 },
                               new[] { 40, 52, 59, 62, 66, 71 }, new[] { 42, 49, 57, 61, 64, 68 }, new[] { 48, 55, 64, 67, 71, 76 } };
            for (int c = 0; c < chords.Length; c++) o.Add(new Raw { Name = "chord" + c, Data = Pad(chords[c], 14f, new System.Random(100 + c)), Channels = 2 });
            int[] bells = { 74, 76, 78, 81, 83, 85, 86, 88, 90, 93 };
            for (int i = 0; i < bells.Length; i++) o.Add(new Raw { Name = "bell" + i, Data = Bell(bells[i], 5f), Channels = 2 });
            return o;
        }

        static float Saw(float phase) => 2 * (phase - Mathf.Floor(phase + .5f));
        static float Hz(int midi) => 440f * Mathf.Pow(2, (midi - 69) / 12f);

        static float[] Pad(int[] notes, float seconds, System.Random rnd)
        {
            int len = (int)(Rate * seconds); var L = new float[len]; var R = new float[len];
            foreach (int note in notes)
            {
                float f0 = Hz(note);
                for (int v = 0; v < 3; v++)
                {
                    float det = 1 + (v - 1) * .004f + (float)(rnd.NextDouble() - .5) * .002f, ph = (float)rnd.NextDouble(), pan = (float)rnd.NextDouble();
                    var lp = new Lp(); float a = A(note < 52 ? 500 : 1200);
                    for (int i = 0; i < len; i++)
                    {
                        float t = i / (float)Rate;
                        float env = Mathf.Clamp01(t / 4f) * Mathf.Clamp01((seconds - t) / 5f); env = env * env * (3 - 2 * env);
                        float s = lp.Run(Saw(ph + t * f0 * det), a * (.6f + .4f * Mathf.Sin(t * .4f + ph * 6))) * env * (note < 52 ? .7f : .35f);
                        L[i] += s * (1 - pan); R[i] += s * pan;
                    }
                }
            }
            Reverb(L, R, .55f);
            return Interleave(L, R, .55f);
        }

        static float[] Bell(int note, float seconds)
        {
            int len = (int)(Rate * seconds); var L = new float[len]; var R = new float[len]; float f = Hz(note);
            float[] ratios = { 1f, 2.0f, 2.76f, 5.4f, 8.93f }; float[] gains = { 1f, .5f, .35f, .2f, .1f }; float[] decay = { 1.2f, 1.8f, 2.6f, 4f, 6f };
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)Rate, s = 0;
                for (int k = 0; k < ratios.Length; k++) s += Mathf.Sin(2 * Mathf.PI * f * ratios[k] * t) * gains[k] * Mathf.Exp(-t * decay[k]);
                s *= Mathf.Clamp01(t * 400);
                L[i] = s; R[i] = s;
            }
            Reverb(L, R, .6f);
            return Interleave(L, R, .35f);
        }

        static void Reverb(float[] L, float[] R, float mix)
        {
            // Schroeder: four combs per channel, slightly different lengths left and right, then two all-passes
            int[] cl = { 1557, 1617, 1491, 1422 }, cr = { 1580, 1640, 1514, 1445 };
            ApplyRev(L, cl, mix); ApplyRev(R, cr, mix);
        }
        static void ApplyRev(float[] x, int[] combs, float mix)
        {
            var wet = new float[x.Length];
            foreach (int d0 in combs)
            {
                int d = d0 * 2; var buf = new float[d]; int p = 0; float lpS = 0;
                for (int i = 0; i < x.Length; i++) { float y = buf[p]; lpS += (y - lpS) * .35f; buf[p] = x[i] + lpS * .84f; p = (p + 1) % d; wet[i] += y * .25f; }
            }
            foreach (int d in new[] { 556, 441 })
            {
                var buf = new float[d]; int p = 0;
                for (int i = 0; i < wet.Length; i++) { float b = buf[p]; float y = -wet[i] + b; buf[p] = wet[i] + b * .5f; p = (p + 1) % d; wet[i] = y; }
            }
            for (int i = 0; i < x.Length; i++) x[i] = x[i] * (1 - mix * .5f) + wet[i] * mix;
        }
        static float[] Interleave(float[] L, float[] R, float peak)
        {
            var o = new float[L.Length * 2]; for (int i = 0; i < L.Length; i++) { o[i * 2] = L[i]; o[i * 2 + 1] = R[i]; }
            Normalize(o, peak);
            return o;
        }
    }
}

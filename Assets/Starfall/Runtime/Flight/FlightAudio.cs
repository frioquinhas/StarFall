// Sound of flight and of space.
//  - at the helm: engine rumble, boost roar, the singing solar sails, jump spool whine, speed rush, and
//    big one-shots when a jump starts and ends; stardust glitters, nebula lightning thunders;
//  - every other ship carries its own 3D engine sound, louder and higher with thrust;
//  - ambient music: slow pad chords chosen from a progression with glassy bells drifting over them;
//    the music darkens inside nebulae and swells on a jump.
using System.Collections.Generic;
using Starfall.Net;
using Starfall.UI;
using UnityEngine;

namespace Starfall.Flight
{
    public sealed class FlightAudio : MonoBehaviour
    {
        public static float MasterVolume = .7f, MusicVolume = .32f;

        SynthBank bank;
        AudioSource rumble, roar, sail, spool, wind, shimmer, oneShot;
        readonly Dictionary<ShipNet, AudioSource> shipSources = new();
        // music
        AudioSource[] pads; AudioSource bellSrc; AudioLowPassFilter musicLp;
        int padIndex, chord; float nextChord = 2, nextBell = 6;
        readonly System.Random rnd = new(99);
        float swell;

        void Start()
        {
            bank = SynthBank.Start(this);
            rumble = Loop("Motor"); roar = Loop("Impulso"); sail = Loop("Velas"); spool = Loop("Motor de salto"); wind = Loop("Rajada"); shimmer = Loop("Poeira");
            oneShot = gameObject.AddComponent<AudioSource>(); oneShot.playOnAwake = false; oneShot.spatialBlend = 0;
            var mgo = new GameObject("Música"); mgo.transform.SetParent(transform, false);
            pads = new[] { mgo.AddComponent<AudioSource>(), mgo.AddComponent<AudioSource>() };
            foreach (var p in pads) { p.playOnAwake = false; p.spatialBlend = 0; }
            bellSrc = mgo.AddComponent<AudioSource>(); bellSrc.playOnAwake = false; bellSrc.spatialBlend = 0;
            musicLp = mgo.AddComponent<AudioLowPassFilter>(); musicLp.cutoffFrequency = 22000;
            ShipDrive.JumpEvent += OnJump;
            Nebulae.Lightning += OnLightning;
        }

        void OnDestroy() { ShipDrive.JumpEvent -= OnJump; Nebulae.Lightning -= OnLightning; }

        AudioSource Loop(string name)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>(); s.loop = true; s.playOnAwake = false; s.spatialBlend = 0; s.volume = 0; s.dopplerLevel = 0;
            return s;
        }

        static void Ensure(AudioSource s, AudioClip c) { if (s.clip != c) { s.clip = c; s.timeSamples = 0; } if (!s.isPlaying && c != null) s.Play(); }

        void OnJump(ShipNet ship, bool entered)
        {
            if (!bank.Ready || ship == null) return;
            var clip = entered ? bank.JumpIn : bank.JumpOut;
            if (ship.LocalPiloting) { oneShot.PlayOneShot(clip, .9f * MasterVolume); swell = 1; }
            else Point(clip, ship.transform.position, .9f, 9000);
        }

        void OnLightning(Vector3 at)
        {
            if (!bank.Ready) return;
            var cam = Camera.main; float d = cam ? Vector3.Distance(cam.transform.position, at) : 1000;
            StartCoroutine(Delayed(d / 900f, () => oneShot.PlayOneShot(bank.Thunder, Mathf.Clamp01(1.2f - d / 3000f) * .8f * MasterVolume)));
        }

        System.Collections.IEnumerator Delayed(float s, System.Action a) { yield return new WaitForSeconds(s); a(); }

        void Point(AudioClip clip, Vector3 pos, float vol, float maxDist)
        {
            var go = new GameObject("Som"); go.transform.position = pos;
            var s = go.AddComponent<AudioSource>(); s.clip = clip; s.spatialBlend = 1; s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 100; s.maxDistance = maxDist; s.volume = vol * MasterVolume; s.dopplerLevel = 0;
            s.Play(); Destroy(go, clip.length + .1f);
        }

        void Update()
        {
            if (bank == null || !bank.Ready) return;
            float dt = Time.deltaTime;
            var ship = FlightFx.LocalShip;
            float k = 1 - Mathf.Exp(-dt * 6);
            float neb = Nebulae.Instance ? Nebulae.Instance.CurrentDensity : 0;
            var cloud = Nebulae.Instance ? Nebulae.Instance.Current : null;

            float vRumble = 0, pRumble = 1, vRoar = 0, pRoar = 1, vSail = 0, vSpool = 0, pSpool = 1, vWind = 0, pWind = 1;
            if (ship != null && !ship.Docked)
            {
                var d = ship.Drive; float th = Mathf.Abs(ship.ThrustLevel); float sp = ship.Speed;
                bool travel = d.Phase == JumpPhase.Travel;
                vRumble = ship.Disabled ? .03f : .07f + th * .2f + (travel ? .15f : 0);
                pRumble = travel ? .55f : .75f + th * .35f + (d.Tier == DriveTier.Impulso ? .15f : 0);
                vRoar = d.Tier == DriveTier.Impulso ? th * .3f : travel ? .25f : 0; pRoar = .9f + th * .25f;
                vSail = d.SailOpen * .3f;
                vSpool = d.Phase == JumpPhase.Spool ? .35f + d.Spool * .45f : 0; pSpool = .5f + d.Spool * d.Spool * 2.2f;
                float app = travel ? 1 : Mathf.Clamp01(FlightFx.ApparentSpeed(sp) / 900f);
                vWind = app * .25f; pWind = .8f + app * .6f;
                // re-entry: a deep roaring rush and the hull groaning
                float re = FlightFx.Reentry;
                vWind = Mathf.Max(vWind, re * .5f); pWind = Mathf.Lerp(pWind, .55f, re);
                vRoar = Mathf.Max(vRoar, re * .3f); vRumble += re * .1f;
            }
            Set(rumble, bank.Rumble, vRumble, pRumble, k);
            Set(roar, bank.Roar, vRoar, pRoar, k);
            Set(sail, bank.Sail, vSail, 1, k * .5f);
            Set(spool, bank.Spool, vSpool, pSpool, k * 2);
            Set(wind, bank.Wind, vWind, pWind, k);
            Set(shimmer, bank.Shimmer, cloud != null && cloud.Dust ? neb * .6f : neb * .15f, 1, k * .5f);

            ShipEngines();
            Music(dt, neb);
        }

        void Set(AudioSource s, AudioClip c, float vol, float pitch, float k)
        {
            s.volume = Mathf.Lerp(s.volume, vol * MasterVolume, k);
            s.pitch = Mathf.Lerp(s.pitch, pitch, k);
            if (s.volume > .002f) Ensure(s, c); else if (s.isPlaying) s.Pause();
        }

        void ShipEngines()
        {
            foreach (var s in ShipNet.All)
            {
                if (!s || s.LocalPiloting || s.Model == null) continue;
                if (!shipSources.TryGetValue(s, out var a) || !a)
                {
                    a = s.gameObject.AddComponent<AudioSource>(); a.clip = bank.Rumble; a.loop = true; a.spatialBlend = 1; a.rolloffMode = AudioRolloffMode.Logarithmic;
                    a.minDistance = s.Model.Scale * 14 * .8f; a.maxDistance = 2500; a.dopplerLevel = .4f; a.volume = 0;
                    a.timeSamples = rnd.Next(bank.Rumble.samples); a.Play();
                    shipSources[s] = a;
                }
                float th = Mathf.Abs(s.ThrustLevel);
                a.volume = (s.Docked || s.Disabled ? .01f : .04f + th * .18f) * MasterVolume;
                a.pitch = .7f + th * .4f + (s.Drive.Phase == JumpPhase.Spool ? s.Drive.Spool : 0);
            }
            // forget despawned ships
            List<ShipNet> dead = null;
            foreach (var kv in shipSources) if (!kv.Key) (dead ??= new()).Add(kv.Key);
            if (dead != null) foreach (var d in dead) shipSources.Remove(d);
        }

        // ---------------- music ----------------
        static readonly int[][] Next = { new[] { 1, 2, 3, 6 }, new[] { 2, 4, 0 }, new[] { 3, 0, 6 }, new[] { 0, 4, 1 }, new[] { 5, 2, 0 }, new[] { 2, 3, 0 }, new[] { 0, 3, 2 } };
        static readonly int[][] ChordBells = { new[] { 0, 2, 3, 6, 7 }, new[] { 0, 2, 3, 5, 7 }, new[] { 2, 3, 5, 7, 8 }, new[] { 1, 3, 4, 6, 8 }, new[] { 1, 2, 4, 6, 9 }, new[] { 1, 3, 5, 6, 8 }, new[] { 0, 1, 3, 4, 7 } };

        void Music(float dt, float neb)
        {
            if (bank.Chords == null || bank.Chords.Length == 0) return;
            swell = Mathf.Max(0, swell - dt * .25f);
            float vol = MusicVolume * MasterVolume * (1 + swell * .6f);
            foreach (var p in pads) p.volume = Mathf.MoveTowards(p.volume, vol, dt * .2f);
            musicLp.cutoffFrequency = Mathf.Lerp(musicLp.cutoffFrequency, Mathf.Lerp(22000, 1400, neb), dt * .7f);
            nextChord -= dt;
            if (nextChord <= 0)
            {
                var opts = Next[chord % Next.Length]; chord = opts[rnd.Next(opts.Length)] % bank.Chords.Length;
                padIndex ^= 1; var p = pads[padIndex];
                p.clip = bank.Chords[chord]; p.pitch = neb > .3f ? .944f : 1f;   // a semitone darker in a nebula
                p.Play();
                nextChord = bank.Chords[chord].length - 5.5f;
            }
            nextBell -= dt;
            if (nextBell <= 0 && bank.Bells.Length > 0)
            {
                var allowed = ChordBells[chord % ChordBells.Length];
                int b = allowed[rnd.Next(allowed.Length)] % bank.Bells.Length;
                bellSrc.panStereo = (float)(rnd.NextDouble() * 1.2 - .6);
                bellSrc.PlayOneShot(bank.Bells[b], (.18f + (float)rnd.NextDouble() * .12f) * MusicVolume / .32f * MasterVolume * (1 - neb * .5f));
                // bells come in little phrases
                nextBell = rnd.NextDouble() < .55 ? .45f + (float)rnd.NextDouble() * .5f : 4f + (float)rnd.NextDouble() * 7f;
            }
        }
    }
}

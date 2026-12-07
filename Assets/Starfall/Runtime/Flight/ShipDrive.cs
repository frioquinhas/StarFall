// The ship's drive: four speed tiers that the pilot climbs through.
//   Manobra   - normal thrusters, assisted flight, for fighting and docking.
//   Impulso   - Shift: the engines burn hot, about 4x the speed cap.
//   Cruzeiro  - J: the solar sails unfurl over a few seconds and catch the starlight; tens of km/s.
//   Salto     - G: the jump drive spools up, the ship turns to the target under the bow and leaps
//               across the system in a few seconds, dropping out at a safe distance from it.
// Nebulae get in the way: inside one the jump drive will not spool and the sails are throttled.
// Only the owner of a ship runs Step(); other clients mirror Tier/Phase/Level from ShipState.
using System;
using Starfall.Net;
using Starfall.World;
using UnityEngine;

namespace Starfall.Flight
{
    public enum DriveTier : byte { Manobra, Impulso, Cruzeiro, Salto }
    public enum JumpPhase : byte { None, Spool, Travel }

    public struct DriveInput { public bool Boost, Forward, Disabled; }

    public struct DriveOutput
    {
        public float Accel, Cap;      // m/s² and m/s for the ordinary flight model
        public bool ForceForward;     // the drive pushes the ship forward by itself (cruise)
        public bool Handled;          // the drive set velocity and rotation itself (jump travel)
    }

    /// <summary>Where a jump can go: a planet, moon, the star (never) or the port. Positions are read every frame.</summary>
    public sealed class JumpTarget
    {
        public string Name; public Func<Vector3> Center; public float Radius;
        public float ExitDistance => JumpMath.ExitDistance(Radius);
    }

    public static class Atmo
    {
        /// <summary>0 in space, 1 at the surface of a planet with air; also the planet's air colour.</summary>
        public static float Depth(Vector3 p, out Color air)
        {
            air = Color.white; var U = Universe.Instance; if (U == null || !U.Ready) return 0;
            var b = U.Nearest(p, out float alt);
            if (b == null || b.Planet == null || !Starfall.Gen.SystemGenerator.Types[b.Planet.Type].HasAtmo) return 0;
            air = Starfall.Gen.SystemGenerator.Types[b.Planet.Type].Atmo;
            float h = b.Radius * .08f + 400f;
            return Mathf.Clamp01(1 - alt / h);
        }
    }

    public static class JumpMath
    {
        public const float SpoolTime = 4.2f, AlignDegrees = 3f, MinJumpDistance = 6000f, PickCone = 22f;

        /// <summary>How far from a body's surface the ship drops out of a jump.</summary>
        public static float ExitDistance(float radius) => radius * 1.6f + 1800f;

        /// <summary>Top speed for a jump: the trip takes about seven seconds whatever the distance.</summary>
        public static float PeakSpeed(float distance) => Mathf.Max(3000f, distance / 6.5f);

        /// <summary>Speed for the next frame of jump travel: exponential climb to the peak, smooth braking to the exit point.</summary>
        public static float NextSpeed(float speed, float remaining, float peak, float dt)
        {
            speed = Mathf.Min(peak, Mathf.Max(300f, speed) * Mathf.Exp(dt * 2.4f));
            float brake = remaining * 1.9f + 220f;
            return Mathf.Max(0f, Mathf.Min(speed, brake));
        }
    }

    public sealed class ShipDrive
    {
        // tuning, public so the real-scale work can retune without touching the logic
        public static float CruiseAccel = 15000f, CruiseCap = 150000f, NebulaCruiseCap = 2500f, SailTime = 2.6f;

        public DriveTier Tier { get; private set; }
        public JumpPhase Phase { get; private set; }
        /// <summary>0..1: sails open in cruise, spool charge while spooling, fraction of peak speed in travel.</summary>
        public float Level { get; private set; }
        public float SailOpen { get; private set; }
        public float Spool { get; private set; }
        public float JumpSpeed { get; private set; }
        public JumpTarget Target { get; private set; }
        public float Remaining { get; private set; }
        public bool Cruise => Tier == DriveTier.Cruzeiro;
        public bool Jumping => Phase != JumpPhase.None;

        /// <summary>Raised on every machine for every ship: (ship, entered) when a jump begins travel (true) or drops out (false).</summary>
        public static event Action<ShipNet, bool> JumpEvent;
        /// <summary>Owner side: short messages for the pilot (target picked, blocked, interrupted).</summary>
        public static event Action<string> Notice;

        float peak; JumpPhase lastPhase; ShipNet ship;

        public void ToggleCruise(Transform ship)
        {
            if (Jumping) return;
            if (Tier == DriveTier.Cruzeiro) { Tier = DriveTier.Manobra; Say("Velas recolhidas"); return; }
            float d = Nebulae.DensityAt(ship.position);
            Tier = DriveTier.Cruzeiro;
            Say(d > .15f ? "Velas abertas, mas a nebulosa trava o cruzeiro" : "Cruzeiro solar: velas abertas à luz da estrela");
        }

        /// <summary>G: pick the body under the bow and start spooling; again to cancel or to drop out early.</summary>
        public void ToggleJump(Transform ship)
        {
            if (Phase == JumpPhase.Spool) { Phase = JumpPhase.None; Spool = 0; Target = null; Say("Salto cancelado"); return; }
            if (Phase == JumpPhase.Travel) { DropOut(); Say("Saída de emergência do salto"); return; }
            if (Nebulae.DensityAt(ship.position) > .15f) { Say("Interferência da nebulosa: o motor de salto não carrega aqui"); return; }
            var t = PickTarget(ship);
            if (t == null) { Say("Sem destino à proa: aponta a um planeta ou ao porto e carrega G"); return; }
            Target = t; Phase = JumpPhase.Spool; Spool = 0; Tier = DriveTier.Salto;
            Say($"Motor de salto a carregar: destino {t.Name}");
        }

        public static JumpTarget PickTarget(Transform ship)
        {
            var U = Universe.Instance; if (U == null || !U.Ready) return null;
            var fwd = ship.rotation * Vector3.back;   // ships fly toward -Z
            JumpTarget best = null; float bestAngle = JumpMath.PickCone;
            void Consider(string name, Func<Vector3> center, float radius)
            {
                var to = center() - ship.position; float dist = to.magnitude - radius;
                if (dist < JumpMath.ExitDistance(radius) + JumpMath.MinJumpDistance) return;
                float a = Vector3.Angle(fwd, to);
                if (a < bestAngle) { bestAngle = a; best = new JumpTarget { Name = name, Center = center, Radius = radius }; }
            }
            foreach (var b in U.Bodies) { if (b.IsStar) continue; var bb = b; Consider(b.Name, () => bb.Center, b.Radius); }
            if (U.Port != null) Consider(U.Port.Name, () => U.Port.Center, 500f);
            return best;
        }

        public DriveOutput Step(float dt, DriveInput inp, Transform ship, ref Vector3 vel, ShipClassInfoView info, Body near, float surf, ShipNet owner)
        {
            this.ship = owner;
            var o = new DriveOutput();
            float neb = Nebulae.DensityAt(ship.position);
            if (inp.Disabled && Tier != DriveTier.Manobra) { if (Phase == JumpPhase.Travel) DropOut(); Phase = JumpPhase.None; Tier = DriveTier.Manobra; Spool = 0; Say("Motores sem força: o casco está desfeito"); }

            // sails follow the cruise tier
            SailOpen = Mathf.MoveTowards(SailOpen, Tier == DriveTier.Cruzeiro ? 1 : 0, dt / SailTime);

            if (Tier == DriveTier.Cruzeiro && near != null && surf < near.Radius * .6f + 1500) { Tier = DriveTier.Manobra; Say("Cruzeiro interrompido: perto de " + near.Name); }

            switch (Phase)
            {
                case JumpPhase.Spool:
                {
                    if (Target == null) { Phase = JumpPhase.None; Tier = DriveTier.Manobra; break; }
                    var to = Target.Center() - ship.position;
                    // the navigator swings the bow onto the target while the drive charges
                    var want = Quaternion.LookRotation(-to.normalized, ship.rotation * Vector3.up);
                    ship.rotation = Quaternion.RotateTowards(ship.rotation, want, dt * 40f * Mathf.Max(.4f, info.Turn));
                    vel = Vector3.MoveTowards(vel, Vector3.zero, dt * 60f);
                    Spool = Mathf.Min(1, Spool + dt / JumpMath.SpoolTime);
                    float angle = Vector3.Angle(ship.rotation * Vector3.back, to);
                    if (neb > .15f) { Phase = JumpPhase.None; Tier = DriveTier.Manobra; Spool = 0; Say("A nebulosa abafou o motor de salto"); break; }
                    if (Spool >= 1 && angle < JumpMath.AlignDegrees)
                    {
                        Phase = JumpPhase.Travel;
                        float dist = to.magnitude - Target.Radius - Target.ExitDistance;
                        peak = JumpMath.PeakSpeed(dist); JumpSpeed = Mathf.Max(vel.magnitude, 400f);
                        Say($"Salto! Destino {Target.Name}");
                    }
                    o.Accel = info.Accel; o.Cap = info.Accel * 4.8f; o.Handled = true;
                    break;
                }
                case JumpPhase.Travel:
                {
                    var c = Target.Center(); var to = c - ship.position; float d = to.magnitude;
                    Remaining = d - Target.Radius - Target.ExitDistance;
                    var dir = to / Mathf.Max(d, 1f);
                    ship.rotation = Quaternion.RotateTowards(ship.rotation, Quaternion.LookRotation(-dir, ship.rotation * Vector3.up), dt * 30f);
                    JumpSpeed = JumpMath.NextSpeed(JumpSpeed, Remaining, peak, dt);
                    if (Remaining <= JumpSpeed * dt + 1f || neb > .5f) { string name = Target.Name; DropOut(); vel = dir * 260f; Say(neb > .5f ? "Arrancados do salto por uma nebulosa!" : "Chegada a " + name); break; }
                    vel = dir * JumpSpeed;
                    o.Handled = true;
                    break;
                }
            }

            if (!o.Handled)
            {
                float k = Config.ShipUnit;
                if (Tier == DriveTier.Cruzeiro)
                {
                    float cap = Mathf.Lerp(CruiseCap, NebulaCruiseCap, Mathf.Clamp01(neb * 2.5f));
                    // planets are huge now (tens of km): ease off when a surface is close, never above ~1/8 of the gap per second
                    if (near != null && !float.IsNaN(surf) && surf > 0) cap = Mathf.Min(cap, Mathf.Max(3000f, surf / 8f));
                    o.Accel = Mathf.Lerp(info.Accel * k, CruiseAccel, SailOpen * SailOpen);
                    o.Cap = Mathf.Lerp(info.Accel * 4.8f * k, cap, SailOpen);
                    o.ForceForward = SailOpen > .05f;
                }
                else
                {
                    bool boost = inp.Boost && !inp.Disabled;
                    if (Tier != DriveTier.Salto) Tier = boost ? DriveTier.Impulso : DriveTier.Manobra;
                    o.Accel = boost ? info.Accel * 2.9f * k : info.Accel * k;
                    o.Cap = boost ? info.Accel * 19 * k : info.Accel * 4.8f * k;
                }
                // nebula drag on everything
                o.Cap *= Mathf.Lerp(1f, .55f, Mathf.Clamp01(neb));
                // air: the deeper you go, the lower the top speed (re-entry heats the hull visibly in FlightFx)
                float air = Atmo.Depth(ship.position, out _);
                if (air > 0) { o.Cap = Mathf.Min(o.Cap, Mathf.Lerp(o.Cap, 450f, Mathf.SmoothStep(0, 1, air))); if (Tier == DriveTier.Cruzeiro && air > .2f) { Tier = DriveTier.Manobra; Say("Atmosfera: velas recolhidas"); } }
            }

            Level = Phase == JumpPhase.Spool ? Spool : Phase == JumpPhase.Travel ? Mathf.Clamp01(JumpSpeed / Mathf.Max(1, peak)) : Tier == DriveTier.Cruzeiro || SailOpen > 0 ? SailOpen : 0;
            Raise();
            return o;
        }

        void DropOut()
        {
            Phase = JumpPhase.None; Tier = DriveTier.Manobra; Spool = 0; JumpSpeed = 0; Remaining = 0;
            Raise();
            Target = null;
        }

        /// <summary>Owner lost or gained: start from rest.</summary>
        public void Reset() { Phase = JumpPhase.None; Tier = DriveTier.Manobra; Spool = 0; SailOpen = 0; JumpSpeed = 0; Target = null; Level = 0; }

        // ---- network mirror ----
        public byte Packed => (byte)((byte)Tier | ((byte)Phase << 4));
        public void ApplyRemote(byte packed, float level, ShipNet ship)
        {
            this.ship = ship;
            Tier = (DriveTier)(packed & 15); Phase = (JumpPhase)(packed >> 4); Level = level;
            SailOpen = Tier == DriveTier.Cruzeiro ? level : Mathf.MoveTowards(SailOpen, 0, Time.deltaTime / SailTime);
            Spool = Phase == JumpPhase.Spool ? level : 0;
            Raise();
        }

        void Raise()
        {
            if (Phase == lastPhase) return;
            bool entered = Phase == JumpPhase.Travel, left = lastPhase == JumpPhase.Travel;
            lastPhase = Phase;
            if (ship == null) return;
            if (entered) JumpEvent?.Invoke(ship, true);
            else if (left) JumpEvent?.Invoke(ship, false);
        }

        static void Say(string s) => Notice?.Invoke(s);
    }

    /// <summary>The two numbers of a ship class the drive needs (keeps the drive testable without generator data).</summary>
    public struct ShipClassInfoView { public float Accel, Turn; }
}

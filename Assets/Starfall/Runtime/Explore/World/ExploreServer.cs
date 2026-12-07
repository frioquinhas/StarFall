// Server-side truth for exploration: which containers are open, which creatures are alive and what
// they are doing, and where blaster bolts fly. Runs on the host or dedicated server only.
// Creatures are simulated only near players and sent to each player as compact snapshots.
using System.Collections.Generic;
using Starfall.Net;
using Starfall.World;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Explore
{
    public struct CreatureSnap : INetworkSerializable
    {
        public ulong Id; public byte Planet, Species, Hp, State; public Vector3 Local, Fwd;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Id); s.SerializeValue(ref Planet); s.SerializeValue(ref Species); s.SerializeValue(ref Hp); s.SerializeValue(ref State);
            s.SerializeValue(ref Local); s.SerializeValue(ref Fwd);
        }
    }

    public enum CreatureAct : byte { Idle, Walk, Run, Attack, Hurt, Dead }

    public sealed class CreatureState
    {
        public ulong Id; public Species S; public Body Body; public Vector3 Local, Home, Fwd, Goal, Face;
        public float Hp, Timer, AttackReady, FleeUntil, HurtUntil, AttackAnimUntil; public CreatureAct Act; public ulong Target = NoTarget; public bool Angry;
        public const ulong NoTarget = ulong.MaxValue;
        public Vector3 Up => Local.normalized;
        public float HitRadius => S.Plan == BodyPlan.Humanoide ? .5f : S.Boss ? S.Size * .45f : Mathf.Max(.45f, S.Size * .5f);
        public Vector3 CentreLocal => Local + Up * (S.Plan == BodyPlan.Serpente ? S.Size * .25f : S.Size * .55f);
    }

    public sealed class ExploreServer
    {
        public const float ActivateRange = 320f, DeactivateRange = 420f, SnapshotRange = 300f, RespawnSeconds = 240f;

        public readonly HashSet<ulong> Opened = new();
        public readonly Dictionary<ulong, CreatureState> Live = new();
        readonly Dictionary<ulong, float> deadUntil = new();
        readonly Dictionary<ulong, int> deaths = new();
        public readonly Dictionary<ulong, (int planet, int species)> Carcasses = new();
        readonly Dictionary<ulong, float> lastShot = new();
        readonly List<Poi> scratch = new();
        readonly List<ulong> remove = new();
        float activateTimer, snapTimer;

        sealed class Bolt { public Transform Frame; public Vector3 Pos, Vel; public float Dmg, Splash, Life, Grav, Age; public ulong Owner; public Body Body; public bool Npc; public string Cause; }
        readonly List<Bolt> bolts = new();

        static float Now => Time.time;

        /// <summary>Server: a creature died (creature, killer client id). Quests and bounties listen.</summary>
        public static event System.Action<CreatureState, ulong> CreatureKilled;
        /// <summary>Server: a container or carcass was opened (id, client id).</summary>
        public static event System.Action<ulong, ulong> ContainerOpened;
        /// <summary>Server: a resource vein was mined (id, client id).</summary>
        public static event System.Action<ulong, ulong> VeinMined;

        public ExploreServer() { FloatingOrigin.Shifted += OnShift; }
        public void Dispose() { FloatingOrigin.Shifted -= OnShift; }
        void OnShift(Vector3 delta) { foreach (var b in bolts) if (!b.Frame) b.Pos -= delta; }

        // ---------------- containers ----------------
        public bool TryOpen(ulong id, ulong client)
        {
            if (Opened.Contains(id)) return false;
            bool known = PoiCache.Container(id, out _, out var spot);
            if (!known && !Carcasses.ContainsKey(id)) return false;
            Opened.Add(id);
            if (known && spot.Kind == ContainerKind.Veio) VeinMined?.Invoke(id, client);   // mining is not looting: quests count it apart
            else ContainerOpened?.Invoke(id, client);
            return true;
        }

        // ---------------- shots ----------------
        public void Fire(ulong owner, Vector3 origin, Vector3 dir, uint weapon, uint shotSeed)
        {
            var spec = BlasterGen.Make(weapon);
            if (lastShot.TryGetValue(owner, out var t) && Now - t < spec.Interval * .6f) return;
            lastShot[owner] = Now;
            var U = Universe.Instance; Body body = null;
            if (U != null && U.Ready) { body = U.Nearest(origin, out float surf); if (body == null || body.IsStar || surf > 3000) body = null; }
            foreach (var d in Pellets(spec, dir, shotSeed))
            {
                var b = new Bolt { Frame = body?.T, Body = body, Dmg = spec.Damage, Splash = spec.Splash, Life = spec.Range / spec.BoltSpeed, Owner = owner };
                b.Pos = body != null ? body.T.InverseTransformPoint(origin) : origin;
                b.Vel = body != null ? body.T.InverseTransformDirection(d) * spec.BoltSpeed : d * spec.BoltSpeed;
                bolts.Add(b);
            }
        }

        public const float GrenadeSpeed = 17f, GrenadeFuse = 3.2f, GrenadeDamage = 85f, GrenadeSplash = 6.5f;
        readonly Dictionary<ulong, float> lastThrow = new();

        /// <summary>An ether grenade: lobbed under the planet's gravity, bursts on contact or when the fuse runs out.</summary>
        public void Throw(ulong owner, Vector3 origin, Vector3 vel)
        {
            if (lastThrow.TryGetValue(owner, out var t) && Now - t < .7f) return;
            lastThrow[owner] = Now;
            if (vel.magnitude > GrenadeSpeed * 1.6f) vel = vel.normalized * GrenadeSpeed * 1.6f;
            var U = Universe.Instance; Body body = null;
            if (U != null && U.Ready) { body = U.Nearest(origin, out float surf); if (body == null || body.IsStar || surf > 3000) body = null; }
            var b = new Bolt { Frame = body?.T, Body = body, Dmg = GrenadeDamage, Splash = GrenadeSplash, Life = GrenadeFuse, Owner = owner, Grav = body != null ? body.SurfaceG : 0, Cause = "Apanhado por uma granada de éter" };
            b.Pos = body != null ? body.T.InverseTransformPoint(origin) : origin;
            b.Vel = body != null ? body.T.InverseTransformDirection(vel) : vel;
            bolts.Add(b);
        }

        public const float SabreReach = 2.4f, SabreDamage = 34f;
        readonly Dictionary<ulong, float> lastSwing = new();

        /// <summary>A cutlass swing: hits everything within reach in a wide arc in front of the pirate.</summary>
        public void Melee(ulong owner, Vector3 origin, Vector3 fwd)
        {
            if (lastSwing.TryGetValue(owner, out var t) && Now - t < SabreView.SwingTime * .9f) return;
            lastSwing[owner] = Now;
            fwd = fwd.normalized;
            foreach (var c in new List<CreatureState>(Live.Values))
            {
                if (c.Act == CreatureAct.Dead) continue;
                var to = c.Body.T.TransformPoint(c.CentreLocal) - origin;
                float d = to.magnitude - c.HitRadius;
                if (d < SabreReach && (d < .4f || Vector3.Dot(to.normalized, fwd) > .3f)) DamageCreature(c, SabreDamage, owner);
            }
            foreach (var p in PirateNet.All)
            {
                if (p.OwnerClientId == owner || p.Mode == PirateMode.Helm) continue;
                var to = p.transform.position + p.transform.up - origin;
                if (to.magnitude < SabreReach + .3f && Vector3.Dot(to.normalized, fwd) > .3f) HurtPirate(p, SabreDamage * .75f, "Trespassado pelo sabre de " + NickOf(owner), owner);
            }
        }

        /// <summary>A raider fires its blaster at a pirate. Raiders miss more at range and do less damage than players.</summary>
        void FireNpc(CreatureState c, PirateNet target)
        {
            var spec = BlasterGen.Make(c.S.Weapon);
            var origin = c.Body.T.TransformPoint(c.Local + c.Up * c.S.Size * .7f) + c.Body.T.TransformDirection(c.Fwd) * .6f;
            var aimAt = target.transform.position + target.transform.up * 1.1f;
            float dist = Vector3.Distance(origin, aimAt);
            aimAt += Random.insideUnitSphere * Mathf.Lerp(.65f, 2.4f, dist / 40f);
            var dir = (aimAt - origin).normalized;
            uint seed = (uint)Random.Range(1, int.MaxValue);
            foreach (var d in Pellets(spec, dir, seed))
            {
                var b = new Bolt { Frame = c.Body.T, Body = c.Body, Dmg = spec.Damage * .55f, Splash = spec.Splash, Life = spec.Range / spec.BoltSpeed, Owner = c.Id, Npc = true };
                b.Pos = c.Body.T.InverseTransformPoint(origin); b.Vel = c.Body.T.InverseTransformDirection(d) * spec.BoltSpeed;
                bolts.Add(b);
            }
            FloatingOrigin.Encode(origin, out var sec, out var off);
            foreach (var p in PirateNet.All) if (p.TryGetComponent(out ExplorerNet en)) { en.NpcShotRpc(sec, off, dir, c.S.Weapon, seed); break; }
        }

        /// <summary>Pellet directions for a shot; identical on every machine for the same seed.</summary>
        public static IEnumerable<Vector3> Pellets(BlasterSpec spec, Vector3 dir, uint shotSeed)
        {
            var r = new Core.Rng(shotSeed * 1103515245u + 12345u);
            var right = Vector3.Cross(dir, Mathf.Abs(dir.y) < .95f ? Vector3.up : Vector3.forward).normalized; var up = Vector3.Cross(right, dir);
            for (int i = 0; i < spec.Pellets; i++)
            {
                float a = r.Range(0, Mathf.PI * 2), s = Mathf.Tan(spec.Spread * Mathf.Deg2Rad) * Mathf.Sqrt(r.Next());
                yield return (dir + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * s).normalized;
            }
        }

        void TickBolts(float dt)
        {
            for (int i = bolts.Count - 1; i >= 0; i--)
            {
                var b = bolts[i];
                var from = b.Frame ? b.Frame.TransformPoint(b.Pos) : b.Pos;
                if (b.Grav > 0 && b.Frame) b.Vel -= b.Pos.normalized * b.Grav * dt;
                b.Pos += b.Vel * dt; b.Life -= dt;
                var to = b.Frame ? b.Frame.TransformPoint(b.Pos) : b.Pos;
                bool done = b.Life <= 0;
                if (done && b.Grav > 0) Splash(b, to);   // fuse ran out
                else if (!done && (b.Grav <= 0 || (b.Age += dt) > .2f) && HitScan(b, from, to, out var at)) { if (b.Splash > 0) Splash(b, at); done = true; }   // grenades arm after 0.2 s
                if (done) bolts.RemoveAt(i);
            }
        }

        bool HitScan(Bolt b, Vector3 from, Vector3 to, out Vector3 at)
        {
            at = to;
            // creatures
            CreatureState best = null; float bestT = 2;
            if (!b.Npc) foreach (var c in Live.Values)
            {
                if (c.Act == CreatureAct.Dead) continue;
                var centre = c.Body.T.TransformPoint(c.CentreLocal);
                float t = SegSphere(from, to, centre, c.HitRadius);
                if (t >= 0 && t < bestT) { bestT = t; best = c; }
            }
            // pirates (not the shooter)
            PirateNet bestP = null;
            foreach (var p in PirateNet.All)
            {
                if (p.OwnerClientId == b.Owner || p.Mode == PirateMode.Helm) continue;
                var centre = p.transform.position + p.transform.up * 1f;
                float t = SegSphere(from, to, centre, .55f);
                if (t >= 0 && t < bestT) { bestT = t; best = null; bestP = p; }
            }
            // ground and solid pieces
            if (b.Body != null)
            {
                var lt = b.Body.T.InverseTransformPoint(to);
                if (lt.magnitude < SurfaceQuery.At(b.Body, lt)) { float tg = .9f; if (tg < bestT) { bestT = tg; best = null; bestP = null; } }
                if (ExploreCollision.Raycast(b.Body, from, to, out var hp)) { float tc = Vector3.Distance(from, hp) / Mathf.Max(.001f, Vector3.Distance(from, to)); if (tc < bestT) { bestT = tc; best = null; bestP = null; } }
            }
            if (bestT > 1) return false;
            at = Vector3.Lerp(from, to, bestT);
            if (b.Splash > 0) return true;   // splash handles damage
            if (best != null) DamageCreature(best, b.Dmg, b.Owner);
            else if (bestP != null) HurtPirate(bestP, b.Dmg, b.Npc ? "Abatido por um saqueador" : "Atingido por um blaster de " + NickOf(b.Owner), b.Npc ? ulong.MaxValue : b.Owner);
            return true;
        }

        void Splash(Bolt b, Vector3 at)
        {
            if (!b.Npc) foreach (var c in new List<CreatureState>(Live.Values))
            {
                if (c.Act == CreatureAct.Dead) continue;
                float d = Vector3.Distance(c.Body.T.TransformPoint(c.CentreLocal), at) - c.HitRadius;
                if (d < b.Splash) DamageCreature(c, b.Dmg * Mathf.Lerp(1f, .35f, Mathf.Clamp01(d / b.Splash)), b.Owner);
            }
            foreach (var p in PirateNet.All)
            {
                if (p.Mode == PirateMode.Helm) continue;
                float d = Vector3.Distance(p.transform.position + p.transform.up, at);
                if (d < b.Splash) HurtPirate(p, b.Dmg * Mathf.Lerp(.8f, .25f, d / b.Splash) * (p.OwnerClientId == b.Owner ? .3f : 1f), b.Cause ?? "Apanhado pela explosão de um trovão de mão", b.Npc ? ulong.MaxValue : b.Owner);
            }
        }

        static float SegSphere(Vector3 a, Vector3 b, Vector3 c, float r)
        {
            var d = b - a; float len2 = d.sqrMagnitude; if (len2 < 1e-8f) return (a - c).sqrMagnitude < r * r ? 0 : -1;
            float t = Mathf.Clamp01(Vector3.Dot(c - a, d) / len2);
            return (a + d * t - c).sqrMagnitude < r * r ? t : -1;
        }

        static string NickOf(ulong client) { foreach (var p in PirateNet.All) if (p.OwnerClientId == client) return p.NickName; return "alguém"; }

        void HurtPirate(PirateNet p, float dmg, string cause, ulong attacker)
        {
            // captain talents: Pontaria hits harder, Resistência takes hits better
            if (attacker != ulong.MaxValue) dmg *= Talents.Damage(attacker);
            dmg /= Talents.Health(p.OwnerClientId);
            if (p.TryGetComponent(out ExplorerNet en)) en.HurtRpc(dmg, new Unity.Collections.FixedString128Bytes(cause));
            if (attacker != ulong.MaxValue) ConfirmHit(attacker, false);
        }

        static void ConfirmHit(ulong client, bool kill)
        {
            foreach (var p in PirateNet.All) if (p.OwnerClientId == client && p.TryGetComponent(out ExplorerNet en)) { en.HitMarkRpc(kill); return; }
        }

        public void DamageCreature(CreatureState c, float dmg, ulong attacker)
        {
            if (c.Act == CreatureAct.Dead) return;
            dmg *= Talents.Damage(attacker);
            c.Hp -= dmg; c.HurtUntil = Now + .25f;
            if (c.S.Temper == Temper.Docil || c.S.Temper == Temper.Assustadico) c.FleeUntil = Now + 6f;
            else { c.Angry = true; c.Target = attacker; }
            if (c.Hp > 0) { ConfirmHit(attacker, false); return; }
            c.Act = CreatureAct.Dead; c.Hp = 0;
            deaths.TryGetValue(c.Id, out int n); deaths[c.Id] = ++n;
            ulong carcass = (c.Id & 0x0000FFFFFFFFFFFFul) | ((ulong)((n & 0x7FFF) + 1) << 48);
            Carcasses[carcass] = (c.S.Planet, c.S.Index);
            deadUntil[c.Id] = Now + (c.S.Boss ? RespawnSeconds * 4 : RespawnSeconds);
            ConfirmHit(attacker, true);
            CreatureKilled?.Invoke(c, attacker);
            // any player's component can broadcast to everyone
            foreach (var p in PirateNet.All)
                if (p.TryGetComponent(out ExplorerNet en)) { en.CreatureDiedRpc(c.Id, (byte)c.S.Planet, (byte)c.S.Index, c.Local, c.Fwd, carcass, attacker); break; }
        }

        // ---------------- creatures ----------------
        public void Tick(float dt)
        {
            var U = Universe.Instance; if (U == null || !U.Ready) return;
            PoiCache.Reset(U.Sys.Seed);
            TickBolts(dt);
            activateTimer -= dt;
            if (activateTimer <= 0) { activateTimer = .5f; Activate(U); }
            foreach (var c in Live.Values) Think(c, dt);
            snapTimer -= dt;
            if (snapTimer <= 0) { snapTimer = .1f; SendSnapshots(); }
        }

        void Activate(Universe U)
        {
            var wanted = new HashSet<ulong>();
            var colliders = new List<(Body, Poi)>();
            foreach (var p in PirateNet.All)
            {
                var body = U.Nearest(p.transform.position, out float surf);
                if (body?.Planet == null || !CreatureGen.Landable(body.Planet) || surf > 600) continue;
                var local = body.T.InverseTransformPoint(p.transform.position);
                PoiCache.Around(body, local, DeactivateRange, scratch);
                foreach (var poi in scratch)
                {
                    colliders.Add((body, poi));
                    foreach (var cs in poi.Creatures)
                    {
                        var home = SurfaceQuery.PoiPoint(body, poi, cs.Local);
                        float d = Vector3.Distance(home, local);
                        if (Live.ContainsKey(cs.Id)) { if (d < DeactivateRange) wanted.Add(cs.Id); continue; }
                        if (d > ActivateRange) continue;
                        if (deadUntil.TryGetValue(cs.Id, out var until) && Now < until) continue;
                        var sp = CreatureGen.ForPlanet(U.Sys.Seed, body.Planet)[cs.Species];
                        var c = new CreatureState { Id = cs.Id, S = sp, Body = body, Home = home, Local = SurfaceQuery.Ground(body, home, sp.FlyHeight), Fwd = PoiGen.Frame(home.normalized, cs.Id % 360) * Vector3.forward, Hp = sp.Hp, Timer = Random.Range(0, 3f) };
                        c.Goal = c.Local; Live[cs.Id] = c; wanted.Add(cs.Id);
                    }
                }
            }
            if (!Application.isBatchMode && ExploreWorld.Instance) colliders.AddRange(ExploreWorld.Instance.ClientColliders());
            ExploreCollision.SetActive(colliders);
            remove.Clear();
            foreach (var kv in Live) if (!wanted.Contains(kv.Key) || kv.Value.Act == CreatureAct.Dead) remove.Add(kv.Key);
            foreach (var id in remove) Live.Remove(id);
        }

        PirateNet NearestPirate(CreatureState c, float range, out float dist, out Vector3 local)
        {
            PirateNet best = null; dist = range; local = default;
            foreach (var p in PirateNet.All)
            {
                if (p.Mode == PirateMode.Helm) continue;
                var l = c.Body.T.InverseTransformPoint(p.transform.position);
                float d = Vector3.Distance(l, c.Local);
                if (d < dist) { dist = d; best = p; local = l; }
            }
            return best;
        }

        PirateNet ById(ulong client) { foreach (var p in PirateNet.All) if (p.OwnerClientId == client) return p; return null; }

        void Think(CreatureState c, float dt)
        {
            if (c.Act == CreatureAct.Dead) return;
            var s = c.S; float speed = 0; var up = c.Up; c.Face = Vector3.zero;
            c.Timer -= dt;
            var near = NearestPirate(c, Mathf.Max(s.AggroRange, 30f), out float nearD, out var nearL);

            if (Now < c.FleeUntil || (s.Temper == Temper.Assustadico && near != null && nearD < s.AggroRange))
            {
                if (near != null) c.Goal = c.Local + Vector3.ProjectOnPlane(c.Local - nearL, up).normalized * 12f;
                speed = s.Speed * 1.3f; c.Act = CreatureAct.Run;
            }
            else
            {
                PirateNet target = null; Vector3 tl = default; float td = 0;
                if (c.Target != CreatureState.NoTarget) { target = ById(c.Target); if (target) { tl = c.Body.T.InverseTransformPoint(target.transform.position); td = Vector3.Distance(tl, c.Local); } }
                if (target == null && near != null)
                {
                    if (s.Temper == Temper.Predador && nearD < s.AggroRange) { target = near; tl = nearL; td = nearD; }
                    else if (s.Temper == Temper.Territorial && nearD < s.AggroRange) { target = near; tl = nearL; td = nearD; }
                }
                float leash = s.Boss ? 55f : s.Temper == Temper.Predador ? 70f : 30f;
                if (target != null && (Vector3.Distance(c.Local, c.Home) > leash || td > s.AggroRange * 3f || target.Mode == PirateMode.Helm)) { target = null; c.Target = CreatureState.NoTarget; c.Angry = false; c.Goal = c.Home; }
                if (target != null && s.Ranged)
                {
                    // keep a firing distance, strafe, shoot when the cooldown allows
                    c.Target = target.OwnerClientId;
                    var away = Vector3.ProjectOnPlane(c.Local - tl, up).normalized; var strafe = Vector3.Cross(up, away) * ((c.Id & 1) == 0 ? 1 : -1);
                    float want = s.Index == CreatureGen.RaiderIndex + 1 ? 14f : 18f;
                    c.Goal = td > want + 6 ? tl : td < want - 6 ? c.Local + away * 6 : c.Local + strafe * 4;
                    speed = td > s.AttackRange ? s.Speed * 1.2f : s.Speed * .55f; c.Act = CreatureAct.Run;
                    if (td < s.AttackRange && Now >= c.AttackReady)
                    {
                        c.AttackReady = Now + s.AttackInterval * Random.Range(.8f, 1.3f); c.AttackAnimUntil = Now + .25f;
                        FireNpc(c, target);
                    }
                    // face the target while shooting
                    var face = Vector3.ProjectOnPlane(tl - c.Local, up); if (face.sqrMagnitude > .01f && td < s.AttackRange) c.Face = face.normalized;
                }
                else if (target != null)
                {
                    c.Target = target.OwnerClientId;
                    c.Goal = tl;
                    if (td <= s.AttackRange + .3f)
                    {
                        speed = 0; c.Act = CreatureAct.Attack;
                        if (Now >= c.AttackReady)
                        {
                            c.AttackReady = Now + s.AttackInterval; c.AttackAnimUntil = Now + .5f;
                            if (s.Boss) { foreach (var p in PirateNet.All) { var pl = c.Body.T.InverseTransformPoint(p.transform.position); if (Vector3.Distance(pl, c.Local) < s.AttackRange + 2) HurtPirate(p, s.Damage, $"Esmagado por {s.Name}", ulong.MaxValue); } }
                            else if (s.Damage > 0) HurtPirate(target, s.Damage, $"Mordido por um {s.Name}", ulong.MaxValue);
                        }
                    }
                    else { speed = s.Speed * (s.Temper == Temper.Predador ? 1.15f : 1f); c.Act = CreatureAct.Run; }
                }
                else
                {
                    // wander around home
                    if (c.Timer <= 0)
                    {
                        c.Timer = Random.Range(3f, 8f);
                        var f = PoiGen.Frame(c.Home.normalized, Random.Range(0, 360f));
                        c.Goal = Random.value < .35f ? c.Local : c.Home + f * Vector3.forward * Random.Range(0, s.Boss ? 14f : 12f);
                    }
                    float gd = Vector3.ProjectOnPlane(c.Goal - c.Local, up).magnitude;
                    speed = gd > 1f ? s.Speed * .35f : 0; c.Act = speed > 0 ? CreatureAct.Walk : CreatureAct.Idle;
                }
            }
            if (Now < c.HurtUntil && c.Act != CreatureAct.Run) c.Act = CreatureAct.Hurt;
            if (Now < c.AttackAnimUntil) c.Act = CreatureAct.Attack;

            var to = Vector3.ProjectOnPlane(c.Goal - c.Local, up);
            if (to.sqrMagnitude > .04f) c.Fwd = Vector3.Slerp(Vector3.ProjectOnPlane(c.Fwd, up).normalized, to.normalized, 1 - Mathf.Exp(-dt * 6f)).normalized;
            if (c.Face != Vector3.zero) c.Fwd = c.Face;
            if (speed > 0)
            {
                c.Local += (s.Ranged ? to.normalized : c.Fwd) * Mathf.Min(speed * dt, to.magnitude);
                float lift = s.FlyHeight > 0 ? s.FlyHeight + Mathf.Sin(Now * 1.3f + c.Id % 7) * 1.5f : 0;
                c.Local = SurfaceQuery.Ground(c.Body, c.Local, lift);
                if (s.FlyHeight <= 0)
                {
                    var v = Vector3.zero; var w = c.Body.T.TransformPoint(c.Local);
                    var w2 = ExploreCollision.Resolve(c.Body, w, ref v, c.HitRadius * .6f);
                    if ((w2 - w).sqrMagnitude > 1e-6f) c.Local = SurfaceQuery.Ground(c.Body, c.Body.T.InverseTransformPoint(w2));
                }
            }
            else c.Local = SurfaceQuery.Ground(c.Body, c.Local, s.FlyHeight > 0 ? s.FlyHeight + Mathf.Sin(Now * 1.3f + c.Id % 7) * 1.5f : 0);
        }

        readonly List<(float d, CreatureSnap s)> snapBuf = new();
        readonly Dictionary<ulong, int> lastSent = new();
        void SendSnapshots()
        {
            foreach (var p in PirateNet.All)
            {
                if (!p.TryGetComponent(out ExplorerNet en)) continue;
                snapBuf.Clear();
                var wp = p.transform.position;
                foreach (var c in Live.Values)
                {
                    if (c.Act == CreatureAct.Dead) continue;
                    float d = Vector3.Distance(c.Body.T.TransformPoint(c.Local), wp);
                    if (d > SnapshotRange) continue;
                    snapBuf.Add((d, new CreatureSnap { Id = c.Id, Planet = (byte)c.S.Planet, Species = (byte)c.S.Index, Hp = (byte)Mathf.CeilToInt(Mathf.Clamp01(c.Hp / c.S.Hp) * 255), State = (byte)c.Act, Local = c.Local, Fwd = c.Fwd }));
                }
                lastSent.TryGetValue(p.OwnerClientId, out int before);
                if (snapBuf.Count == 0 && before == 0) continue;   // nothing new to say
                lastSent[p.OwnerClientId] = snapBuf.Count;
                if (snapBuf.Count > 30) { snapBuf.Sort((a, b) => a.d.CompareTo(b.d)); snapBuf.RemoveRange(30, snapBuf.Count - 30); }
                var arr = new CreatureSnap[snapBuf.Count];
                for (int i = 0; i < arr.Length; i++) arr[i] = snapBuf[i].s;
                en.CreaturesRpc(arr);
            }
        }

        public ulong[] OpenedArray() { var a = new ulong[Opened.Count]; Opened.CopyTo(a); return a; }
    }

    /// <summary>Reads the captain progression (missions thread). Any failure means no bonus.</summary>
    static class Talents
    {
        public static float Damage(ulong client)
        {
            try { return Starfall.Gameplay.Progression.CaptainRules.DamageMultiplier(Starfall.Gameplay.Progression.CaptainServer.For(client)); }
            catch { return 1f; }
        }
        public static float Health(ulong client)
        {
            try { return Mathf.Max(.5f, Starfall.Gameplay.Progression.CaptainRules.HealthMultiplier(Starfall.Gameplay.Progression.CaptainServer.For(client))); }
            catch { return 1f; }
        }
    }
}

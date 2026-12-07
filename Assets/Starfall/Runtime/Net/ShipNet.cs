// A networked ship. Whoever holds the helm owns the object and simulates its flight;
// when nobody is at the helm the server owns it and keeps it station-keeping.
// Lifeboats are ships too: while docked they hang from a davit of their mother ship and follow it exactly.
// Cannons are server-authoritative: clients ask to fire, the server simulates the balls and applies hull damage.
using System.Collections.Generic;
using Starfall.Flight;
using Starfall.Gen;
using Starfall.Ship;
using Starfall.UI;
using Starfall.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Net
{
    public struct ShipSpec : INetworkSerializeByMemcpy
    {
        public byte Class, Faction; public int Paint; public FixedString32Bytes Name;
    }
    public struct ShipState : INetworkSerializeByMemcpy
    {
        public Vector3 Off, Vel; public Quaternion Rot; public float Thrust;
        public byte Drive; public float DriveLevel;   // ShipDrive tier/phase and level, for remote effects
        public Vector3Int Sec;                        // floating-origin sector; Off is the offset inside it
        /// <summary>Position in this machine's local coordinates.</summary>
        public Vector3 Pos { get => FloatingOrigin.Decode(Sec, Off); set => FloatingOrigin.Encode(value, out Sec, out Off); }
    }

    [DefaultExecutionOrder(-20)]
    public sealed class ShipNet : NetworkBehaviour
    {
        public static readonly List<ShipNet> All = new();
        public const ulong NoPilot = ulong.MaxValue;

        public NetworkVariable<ShipSpec> Spec = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<ShipState> State = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public NetworkVariable<ulong> Pilot = new(NoPilot, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<ulong> DockedTo = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<byte> DockSlot = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<float> Hull = new(100, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        /// <summary>Server only: (attacking ship, ship hit, shooter clientId, damage). For crime and reputation systems.</summary>
        public static event System.Action<ShipNet, ShipNet, ulong, float> ServerShipHit;

        public const float BallSpeed = 450f, BallDamage = 10f, ReloadTime = 2.5f;

        public ShipModel Model { get; private set; }
        public ShipClassInfo Info { get; private set; }
        public string DisplayName => Spec.Value.Name.ToString();
        public Vector3 Velocity => IsOwner ? vel : State.Value.Vel;
        public bool LocalPiloting => IsSpawned && Pilot.Value == NetworkManager.LocalClientId;
        public bool Assist { get; private set; } = true;
        public bool Cruise => Drive.Cruise;
        /// <summary>Speed tiers and jump drive (Starfall.Flight).</summary>
        public readonly ShipDrive Drive = new();
        public float Speed => Velocity.magnitude;
        public float ThrustLevel => thrust;
        public bool IsBoat => Spec.Value.Class == (byte)ShipClass.Bote;
        public bool Disabled => IsSpawned && Hull.Value <= 0.01f;
        public bool Docked => IsSpawned && DockedTo.Value != 0;
        public float MaxHull => Info != null ? Info.Hull : 100;

        Vector3 vel, ang; Vector2 stick; float thrust; float lastRecv;
        float[] reload; float lastHit;

        // NGO 2.x drops NetworkVariable writes made before Spawn, so the server keeps the
        // initial values here and applies them in OnNetworkSpawn.
        bool hasPending; ShipSpec pendingSpec; ShipState pendingState; float pendingHull;
        ulong pendingDock; byte pendingSlot;

        public void InitServer(ShipSpec spec, Vector3 pos, Quaternion rot)
        {
            hasPending = true;
            pendingSpec = spec;
            pendingHull = SystemGenerator.Classes[(ShipClass)spec.Class].Hull;
            pendingState = new ShipState { Pos = pos, Rot = rot };
            transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>Server, before Spawn: hang this boat from a davit of its mother ship.</summary>
        public void InitDockedServer(ShipNet mother, int slot)
        {
            pendingDock = mother.NetworkObjectId; pendingSlot = (byte)slot;
            if (TryDockPose(mother, slot, out var p, out var r)) { pendingState = new ShipState { Pos = p, Rot = r, Vel = mother.Velocity }; transform.SetPositionAndRotation(p, r); }
        }

        public static bool TryDockPose(ShipNet mother, int slot, out Vector3 pos, out Quaternion rot)
        {
            pos = default; rot = Quaternion.identity;
            if (mother == null || mother.Model == null || slot < 0 || slot >= mother.Model.Davits.Count) return false;
            var d = mother.Model.Davits[slot];
            pos = mother.transform.TransformPoint(d.position); rot = mother.transform.rotation * d.rotation;
            return true;
        }

        public ShipNet DockMother => IsSpawned && DockedTo.Value != 0 && NetworkManager != null && NetworkManager.SpawnManager != null && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(DockedTo.Value, out var no) && no.TryGetComponent(out ShipNet m) ? m : null;

        public static ShipNet BoatAt(ShipNet mother, int slot)
        {
            foreach (var s in All) if (s.IsSpawned && s.DockedTo.Value == mother.NetworkObjectId && s.DockSlot.Value == slot) return s;
            return null;
        }

        /// <summary>A free davit near this boat, if any (client-side check; the server checks again).</summary>
        public bool FindDock(out ShipNet mother, out int slot, float range = 22f)
        {
            mother = null; slot = -1; float best = range;
            foreach (var m in All)
            {
                if (m == this || m.Model == null || m.IsBoat) continue;
                for (int i = 0; i < m.Model.Davits.Count; i++)
                {
                    if (BoatAt(m, i) != null || !TryDockPose(m, i, out var p, out _)) continue;
                    float d = Vector3.Distance(transform.position, p);
                    if (d < best && (Velocity - m.Velocity).magnitude < 30f) { best = d; mother = m; slot = i; }
                }
            }
            return mother != null;
        }

        public int CannonMask(int side)
        {
            int mask = 0; if (Model == null) return 0;
            for (int i = 0; i < Model.Cannons.Count && i < 31; i++) if (Model.Cannons[i].Side == side) mask |= 1 << i;
            return mask;
        }

        /// <summary>Server only: raised just before a ship is torn apart (flew into the star).</summary>
        public static event System.Action<ShipNet> ServerShipDestroyed;

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer && hasPending)
            {
                hasPending = false;
                Spec.Value = pendingSpec; Hull.Value = pendingHull; State.Value = pendingState;
                if (pendingDock != 0) { DockedTo.Value = pendingDock; DockSlot.Value = pendingSlot; }
            }
            var s = Spec.Value;
            Info = SystemGenerator.Classes[(ShipClass)s.Class];
            Model = Application.isBatchMode ? ShipBuilder.Layout((ShipClass)s.Class) : ShipBuilder.Build((ShipClass)s.Class, (Faction)s.Faction, s.Paint);
            Model.Root.transform.SetParent(transform, false);
            transform.SetPositionAndRotation(State.Value.Pos, State.Value.Rot);
            vel = State.Value.Vel;
            reload = new float[Model.Cannons.Count];
            State.OnValueChanged += (_, _) => lastRecv = Time.time;
            Hull.OnValueChanged += (before, now) =>
            {
                if (before > 0.01f && now <= 0.01f && LocalPiloting) Hud.Toast($"A {DisplayName} foi desarvorada! Motores parados até reparar.");
                if (before <= 0.01f && now > 0.01f && LocalPiloting) Hud.Toast($"Reparações feitas: a {DisplayName} voa outra vez.");
            };
        }

        public override void OnNetworkDespawn() { All.Remove(this); }

        public override void OnGainedOwnership()
        {
            var st = State.Value;
            transform.SetPositionAndRotation(st.Pos, st.Rot);
            vel = st.Vel; ang = Vector3.zero; stick = Vector2.zero; Drive.Reset();
        }

        [Rpc(SendTo.Server)]
        public void RequestHelmRpc(RpcParams rpc = default)
        {
            ulong who = rpc.Receive.SenderClientId;
            if (Pilot.Value != NoPilot && Pilot.Value != who) return;
            if (DockedTo.Value != 0)
            {
                // launching a lifeboat: drop it off the davit with a little push away from the hull
                var m = DockMother;
                if (m != null)
                {
                    var side = Mathf.Sign(m.transform.InverseTransformPoint(transform.position).x);
                    State.Value = new ShipState { Pos = transform.position, Rot = transform.rotation, Vel = m.Velocity + m.transform.right * side * 5f + m.transform.up * -1.5f };
                    vel = State.Value.Vel;
                }
                DockedTo.Value = 0;
            }
            Pilot.Value = who;
            if (OwnerClientId != who) NetworkObject.ChangeOwnership(who);
        }

        /// <summary>The pilot of a lifeboat asks to hang it on a free davit. The helm is released either way.</summary>
        [Rpc(SendTo.Server)]
        public void DockRpc(ulong motherId, byte slot, RpcParams rpc = default)
        {
            if (Pilot.Value != rpc.Receive.SenderClientId || !IsBoat) return;
            if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(motherId, out var no) && no.TryGetComponent(out ShipNet m) && m != this && !m.IsBoat
                && BoatAt(m, slot) == null && TryDockPose(m, slot, out var p, out _) && Vector3.Distance(transform.position, p) < 40f)
            {
                DockedTo.Value = motherId; DockSlot.Value = slot;
            }
            ReleaseHelmServer();
        }

        [Rpc(SendTo.Server)]
        public void LeaveHelmRpc(RpcParams rpc = default)
        {
            if (Pilot.Value != rpc.Receive.SenderClientId) return;
            ReleaseHelmServer();
        }

        public void ReleaseHelmServer()
        {
            Pilot.Value = NoPilot;
            if (!IsOwnedByServer) NetworkObject.RemoveOwnership();
        }

        struct FlightInput { public float Pitch, Yaw, Roll; public Vector3 Move; public bool Boost; }

        void Update()
        {
            if (!IsSpawned) return;
            float dt = Time.deltaTime;
            if (IsServer) ServerTick(dt);
            if (DockedTo.Value != 0)
            {
                var m = DockMother;
                if (m != null) { vel = m.Velocity; thrust = 0; AnimateFlames(); return; }
            }
            if (IsOwner)
            {
                var inp = LocalPiloting ? ReadPilot(dt) : default;
                Simulate(dt, inp);
                State.Value = new ShipState { Pos = transform.position, Rot = transform.rotation, Vel = vel, Thrust = thrust, Drive = Drive.Packed, DriveLevel = Drive.Level };
            }
            else
            {
                var st = State.Value;
                var predicted = st.Pos + st.Vel * Mathf.Min(.5f, Time.time - lastRecv);
                float k = 1 - Mathf.Exp(-dt * 12);
                transform.position = Vector3.Lerp(transform.position, predicted, k);
                if ((transform.position - predicted).sqrMagnitude > 400 * 400) transform.position = predicted;
                transform.rotation = Quaternion.Slerp(transform.rotation, st.Rot, k);
                thrust = st.Thrust;
                Drive.ApplyRemote(st.Drive, st.DriveLevel, this);
            }
            AnimateFlames();
        }

        // docked boats are placed after every ship has moved this frame, so they never lag behind at speed
        void LateUpdate()
        {
            if (!IsSpawned || DockedTo.Value == 0) return;
            var m = DockMother;
            if (m == null || !TryDockPose(m, DockSlot.Value, out var p, out var r)) return;
            transform.SetPositionAndRotation(p, r);
            if (IsOwner) State.Value = new ShipState { Pos = p, Rot = r, Vel = m.Velocity };
        }

        void ServerTick(float dt)
        {
            // a boat whose mother is gone floats free
            if (DockedTo.Value != 0 && DockMother == null) DockedTo.Value = 0;
            // the star: heat strips the hull, touching it tears the ship apart
            var U = Universe.Instance;
            if (U != null && U.Ready && DockedTo.Value == 0)
            {
                if (U.InsideStar(transform.position, Info != null ? Info.Scale * 8f : 4f))
                {
                    if (Pilot.Value != NoPilot) ReleaseHelmServer();
                    ServerShipDestroyed?.Invoke(this);
                    NetworkObject.Despawn(true);
                    return;
                }
                float heat = U.HeatAt(transform.position);
                if (heat > 0 && Info != null)
                {
                    Hull.Value = Mathf.Max(0, Hull.Value - dt * heat * heat * Info.Hull * .2f * Starfall.Gameplay.Shipyard.ShipyardServer.HeatMul(this));
                    lastHit = Time.time;
                }
            }
            // crews patch the hull slowly once the shooting stops
            // (shipyard fitting at the helm: Remendos patches sooner and faster)
            if (Info != null && Hull.Value < Info.Hull && Time.time - lastHit > Starfall.Gameplay.Shipyard.ShipyardServer.RepairDelay(this))
                Hull.Value = Hull.Value <= 0.01f ? (Time.time - lastHit > 30f ? Info.Hull * .3f : 0) : Mathf.Min(Info.Hull, Hull.Value + dt * .02f * Info.Hull * Starfall.Gameplay.Shipyard.ShipyardServer.RepairMul(this));
        }

        // ---------- cannons ----------
        /// <summary>Ask the server to fire the cannons in mask (bit i = cannon i). aim: optional world direction for a manned gun.</summary>
        [Rpc(SendTo.Server)]
        public void FireRpc(int mask, Vector3 aim, RpcParams rpc = default)
        {
            ulong who = rpc.Receive.SenderClientId;
            if (Disabled || Docked || Model == null) return;
            bool pilot = Pilot.Value == who, gunner = false;
            if (!pilot && NetworkManager.ConnectedClients.TryGetValue(who, out var cl) && cl.PlayerObject && cl.PlayerObject.TryGetComponent(out PirateNet pn))
                gunner = pn.State.Value.Mode == PirateMode.Cannon && pn.State.Value.Ship == NetworkObjectId;
            if (!pilot && !gunner) return;
            for (int i = 0; i < Model.Cannons.Count && i < 31; i++)
            {
                if ((mask & (1 << i)) == 0 || Time.time < reload[i]) continue;
                reload[i] = Time.time + ReloadTime * Starfall.Gameplay.Shipyard.ShipyardServer.ReloadMul(this);
                var c = Model.Cannons[i];
                var dir = transform.rotation * c.Dir;
                if (aim.sqrMagnitude > .01f) dir = Vector3.RotateTowards(dir, aim.normalized, 40f * Mathf.Deg2Rad, 0);
                var muzzle = transform.TransformPoint(c.Muzzle);
                var bv = Velocity + dir * BallSpeed;
                Cannonballs.Fire(this, who, muzzle, bv);
                FloatingOrigin.Encode(muzzle, out var ms, out var mo);
                ShotFxRpc(ms, mo, bv);
            }
        }

        public void ApplyHitServer(ShipNet attacker, ulong shooter, Vector3 at, float damage)
        {
            lastHit = Time.time;
            damage /= Mathf.Max(1f, Starfall.Gameplay.Shipyard.ShipyardServer.ArmorFactor(this));   // shipyard Blindagem of whoever holds this helm
            Hull.Value = Mathf.Max(0, Hull.Value - damage);
            ImpactFx(at, true);
            ServerShipHit?.Invoke(attacker, this, shooter, damage);
        }

        // world positions in RPCs travel as floating-origin (sector, offset) pairs
        [Rpc(SendTo.Everyone)]
        void ShotFxRpc(Vector3Int sec, Vector3 off, Vector3 ballVel) { if (!Application.isBatchMode) CannonFx.Shot(FloatingOrigin.Decode(sec, off), ballVel); }

        /// <summary>Server: show an impact burst on every client.</summary>
        public void ImpactFx(Vector3 at, bool hitShip) { FloatingOrigin.Encode(at, out var s, out var o); ImpactFxRpc(s, o, hitShip); }
        [Rpc(SendTo.Everyone)]
        void ImpactFxRpc(Vector3Int sec, Vector3 off, bool hitShip) { if (!Application.isBatchMode) CannonFx.Impact(FloatingOrigin.Decode(sec, off), hitShip); }

        FlightInput ReadPilot(float dt)
        {
            if (Disabled) return default;
            if (GameInput.FireDown) FireRpc(CannonMask(0), Vector3.zero);
            if (GameInput.Down(KeyCode.Z)) FireRpc(CannonMask(-1), Vector3.zero);
            if (GameInput.Down(KeyCode.C)) FireRpc(CannonMask(1), Vector3.zero);
            if (GameInput.Down(KeyCode.X)) { Assist = !Assist; Hud.Toast(Assist ? "Assistência de voo ligada" : "Voo newtoniano puro: a nave mantém a inércia"); }
            if (GameInput.Down(KeyCode.J)) Drive.ToggleCruise(transform);
            if (GameInput.Down(KeyCode.G)) Drive.ToggleJump(transform);
            var look = GameInput.Look;
            stick = Vector2.ClampMagnitude(stick + look * .04f, 1f);
            stick *= Mathf.Exp(-dt * .8f);
            var mv = GameInput.Move;
            return new FlightInput
            {
                Pitch = Mathf.Clamp(stick.y + GameInput.Arrows(KeyCode.UpArrow, KeyCode.DownArrow), -1, 1),
                // ships fly toward -Z, so their right is -X: +yaw turns right, +roll dips the right side, and
                // strafing right is -X (Pedro 2026-12-07: right went left)
                Yaw = Mathf.Clamp(stick.x + GameInput.Arrows(KeyCode.RightArrow, KeyCode.LeftArrow) + GameInput.TestYawNow, -1, 1),
                Roll = -GameInput.Roll,
                Move = new Vector3(-mv.x, GameInput.Vertical, -mv.y),
                Boost = GameInput.Sprint
            };
        }

        void Simulate(float dt, FlightInput inp)
        {
            var U = Universe.Instance;
            float turn = Info.Turn;
            ang = Vector3.Lerp(ang, new Vector3(inp.Pitch * 1.1f * turn, inp.Yaw * .9f * turn, inp.Roll * 1.6f * turn), 1 - Mathf.Exp(-dt * 4));
            if (!Drive.Jumping) transform.rotation = (transform.rotation * Quaternion.Euler(ang * (Mathf.Rad2Deg * dt))).normalized;

            Body near = null; float surf = float.MaxValue;
            if (U && U.Ready) near = U.Nearest(transform.position, out surf);

            var drv = Drive.Step(dt, new DriveInput { Boost = inp.Boost, Forward = inp.Move.z < 0, Disabled = Disabled }, transform, ref vel,
                new ShipClassInfoView { Accel = Info.Accel, Turn = Info.Turn }, near, surf, this);
            float acc = drv.Accel, cap = drv.Cap;
            bool hot = inp.Boost || Drive.Cruise || Drive.Jumping;
            float wantThrust = Drive.Jumping ? 1 : (inp.Move.z < 0 || drv.ForceForward ? 1 : inp.Move.z > 0 ? -.5f : 0) * (hot ? 1 : .6f);
            thrust += (wantThrust - thrust) * Mathf.Min(1, dt * 5);
            if (!drv.Handled)
            {
                var move = drv.ForceForward ? new Vector3(0, 0, -1) : inp.Move;
                vel += transform.rotation * (move * acc) * dt;
                if (U && U.Ready) vel += U.Gravity(transform.position) * (.5f * dt);
                if (!Disabled && (Assist || !LocalPiloting))
                {
                    var local = Quaternion.Inverse(transform.rotation) * vel;
                    float brake = acc * 1.2f * dt;
                    if (move.x == 0) local.x -= Mathf.Sign(local.x) * Mathf.Min(Mathf.Abs(local.x), brake);
                    if (move.y == 0) local.y -= Mathf.Sign(local.y) * Mathf.Min(Mathf.Abs(local.y), brake);
                    if (move.z == 0) local.z -= Mathf.Sign(local.z) * Mathf.Min(Mathf.Abs(local.z), brake);
                    vel = transform.rotation * local;
                    float sp = vel.magnitude; if (sp > cap) vel *= 1 - Mathf.Min(1, dt * 2) * (1 - cap / sp);
                }
            }
            var pos = transform.position + vel * dt;
            // stay above surfaces; slow touches become landings
            if (U && U.Ready)
                foreach (var b in U.Bodies)
                {
                    if (b.IsStar) continue;   // the star is not a floor: the server tears the ship apart on contact
                    var d = pos - b.Center; float dist = d.magnitude, min = (dist < b.Radius * 1.1f ? PlanetTerrain.GroundUnder(b, pos) : b.Radius) + Model.Scale * 2.2f;
                    if (dist >= min) continue;
                    var n = d / dist; pos = b.Center + n * min;
                    float vn = Vector3.Dot(vel, n);
                    if (vn < 0) vel -= n * vn * (vel.magnitude < 25 ? 1f : 1.3f);
                    if (vel.magnitude < 25 && !b.IsStar)
                    {
                        vel = Vector3.MoveTowards(vel, Vector3.zero, 40 * dt);
                        var up = transform.rotation * Vector3.up;
                        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.FromToRotation(up, n) * transform.rotation, dt * 2);
                    }
                }
            if (U && U.Ready) CollideSolids(ref pos, dt, U);
            transform.position = pos;
        }

        // ---------- collisions with other ships and the port ----------
        // Each hull is three spheres along its keel (bow, middle, stern). The owner of each ship resolves its own side.
        public void HullSpheres(Vector3 at, Quaternion rot, Vector3[] centres, out float radius)
        {
            float s = Model != null ? Model.Scale : 1f;
            radius = 2.0f * s;
            for (int i = 0; i < 3; i++) centres[i] = at + rot * new Vector3(0, -.3f * s, (i - 1) * 4.2f * s);
        }

        readonly Vector3[] mine = new Vector3[3], theirs = new Vector3[3];
        float lastBump;

        void CollideSolids(ref Vector3 pos, float dt, Universe U)
        {
            if (Model == null) return;
            HullSpheres(pos, transform.rotation, mine, out float myR);
            float impact = 0;
            foreach (var o in All)
            {
                if (o == this || o.Model == null || !o.IsSpawned || o.Docked || (Docked && o == DockMother) || o.DockMother == this) continue;
                if ((o.transform.position - pos).sqrMagnitude > (Model.Radius + o.Model.Radius) * (Model.Radius + o.Model.Radius)) continue;
                o.HullSpheres(o.transform.position, o.transform.rotation, theirs, out float oR);
                for (int i = 0; i < 3; i++)
                    for (int j = 0; j < 3; j++)
                    {
                        var d = mine[i] - theirs[j]; float dist = d.magnitude, min = myR + oR;
                        if (dist >= min) continue;
                        var n = dist > 1e-3f ? d / dist : transform.up;
                        // lighter ships get pushed more
                        float share = Model.Scale / (Model.Scale + o.Model.Scale); share = 1 - share;
                        var push = n * ((min - dist) * Mathf.Clamp(share * 2f, .3f, 1f));
                        pos += push; for (int k = 0; k < 3; k++) mine[k] += push;
                        var rel = vel - o.Velocity; float vn = Vector3.Dot(rel, n);
                        if (vn < 0) { vel -= n * vn * 1.35f; impact = Mathf.Max(impact, -vn); ang *= .5f; }
                    }
            }
            var port = U.Port;
            if (port != null)
                for (int i = 0; i < 3; i++)
                {
                    var c = mine[i];
                    if (!port.PushOut(ref c, myR, out var n)) continue;
                    var push = c - mine[i]; pos += push; for (int k = 0; k < 3; k++) mine[k] += push;
                    float vn = Vector3.Dot(vel, n);
                    if (vn < 0) { vel -= n * vn * 1.4f; impact = Mathf.Max(impact, -vn); ang *= .5f; }
                }
            if (impact > 12f && Time.time - lastBump > .5f)
            {
                lastBump = Time.time;
                if (LocalPiloting) Hud.Toast(impact > 40f ? "Embate violento! O casco sofreu danos." : "Raspaste no casco.");
                CollisionDamageRpc(impact);
            }
        }

        [Rpc(SendTo.Server)]
        void CollisionDamageRpc(float impactSpeed, RpcParams rpc = default)
        {
            if (rpc.Receive.SenderClientId != OwnerClientId || Info == null) return;
            float dmg = Mathf.Clamp((impactSpeed - 12f) * .6f, 0, Info.Hull * .6f);
            if (dmg <= 0) return;
            Hull.Value = Mathf.Max(0, Hull.Value - dmg); lastHit = Time.time;
        }

        void AnimateFlames()
        {
            if (Model == null || Model.Flames.Count == 0) return;
            float th = Disabled || Docked ? 0.001f : Drive.Phase == JumpPhase.Travel ? 4.5f + Mathf.Sin(Time.time * 60) * .2f
                : Mathf.Max(0, thrust) * (Cruise ? 2.2f : 1.6f) + .2f + Drive.Spool * 1.4f + Mathf.Sin(Time.time * 40) * .03f;
            foreach (var f in Model.Flames) f.localScale = new Vector3(1, 1, th);
            if (Model.Art != null)
            {
                // solar sails glow with the starlight they catch (inverse square from the star, gentle curve)
                var U = Universe.Instance; float light = 1f;
                if (U != null && U.Ready && U.Star != null)
                {
                    var home = U.Bodies.Find(b => b.Planet != null && b.Planet.Index == U.Sys.HomePlanet);
                    float refD = home != null ? Vector3.Distance(home.Center, U.Star.Center) : 1f;
                    float d = Mathf.Max(1f, Vector3.Distance(transform.position, U.Star.Center));
                    light = Mathf.Clamp(Mathf.Sqrt(refD / d), .15f, 2f);
                }
                Model.Art.Starlight = light;
                Model.Art.Throttle = Disabled || Docked ? 0 : Mathf.Clamp01(Mathf.Max(0, thrust) * (Cruise ? 1.4f : 1f));
            }
        }

        public Vector3 HelmWorld => transform.TransformPoint(Model.HelmLocal);
    }
}

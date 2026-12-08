// The player's pirate. Walks on ship decks (in the ship's own frame, so it rides along at any speed),
// walks on planets, floats in open space with a jetpack, and takes the helm of any free ship.
// The owning client simulates its pirate; everyone else interpolates.
using Starfall.Ship;
using Starfall.UI;
using Starfall.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Starfall.Net
{
    public enum PirateMode : byte { Free = 0, Deck = 1, Helm = 2, Cannon = 3 }

    public struct PirateState : INetworkSerializeByMemcpy
    {
        public PirateMode Mode; public ulong Ship; public Vector3 Off; public Quaternion Rot; public float Speed; public byte Air; public sbyte Cannon; public byte Board;
        public Vector3Int Sec;
        /// <summary>Ship-local on a deck; in open space, this machine's local coordinates (sent as sector + offset). Set Mode first.</summary>
        public Vector3 Pos
        {
            get => Mode == PirateMode.Free ? FloatingOrigin.Decode(Sec, Off) : Off;
            set { if (Mode == PirateMode.Free) FloatingOrigin.Encode(value, out Sec, out Off); else { Off = value; Sec = default; } }
        }
    }

    [DefaultExecutionOrder(-10)]
    public sealed class PirateNet : NetworkBehaviour
    {
        public static PirateNet Local { get; private set; }
        public static readonly System.Collections.Generic.List<PirateNet> All = new();

        public NetworkVariable<PirateState> State = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public NetworkVariable<FixedString32Bytes> Nick = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public PirateMode Mode => mode;
        public ShipNet Ship => ship;
        public string NickName => Nick.Value.ToString();
        public bool Grounded => grounded;
        public Body StandingOn => standingOn;
        public bool OnPort => onPort && mode == PirateMode.Free;

        PirateModel model;
        /// <summary>The art thread's animated character, when available (else the simple procedural model).</summary>
        public Starfall.Art.CharacterArt Character { get; private set; }
        // owner simulation
        PirateMode mode = PirateMode.Free; ShipNet ship; Vector3 pos, vel; Quaternion facing = Quaternion.identity; bool grounded; Body standingOn;
        ShipNet pendingHelm; float pendingSince;
        int cannon = -1; float cannonReady;
        public int CannonIndex => cannon;
        public float CannonReload => Mathf.Max(0, cannonReady - Time.time);
        Quaternion spaceFrame = Quaternion.identity; bool onPort;
        bool started; float waitSince = -1;
        // health: only the star's heat hurts for now. Owner-simulated like the rest of the pirate.
        public const float MaxHealth = 100f;
        float health = MaxHealth; float lastHeatToast;
        public float Health => health;
        /// <summary>Last thing that hurt this pirate and how much in total (test logs).</summary>
        public string HurtLog { get; private set; } = "";
        float heatTaken, lastStarDist = 99f; int heatFrames;
        public bool Started => started;
        public float Heat { get; private set; }
        // skyboard (B): a hover board that rides 1 m over land and sea, owner-simulated like the rest of the pirate
        bool onBoard; GameObject boardGo; bool boardShown;
        public bool OnBoard => onBoard && mode == PirateMode.Free;
        // "Segura F — abordar": hold F near a ship's hull to grapple onto its deck
        float boardHold; ShipNet grappleTarget;
        public const float GrappleRange = 30f, GrappleHold = .6f;
        public float GrappleProgress => grappleTarget ? Mathf.Clamp01(boardHold / GrappleHold) : 0;

        void DriveCharacter(float speed, bool airborne, bool seated)
        {
            if (Character == null) return;
            Character.Speed = speed; Character.Grounded = !airborne; Character.Seated = seated;
        }

        void OnOriginShift(Vector3 d) { if (mode == PirateMode.Free) pos -= d; if (shownMode == PirateMode.Free) shownPos -= d; }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            FloatingOrigin.Shifted += OnOriginShift;
            if (!Application.isBatchMode)
            {
                try { Character = Starfall.Art.ArtLibrary.Character(OwnerClientId % 2 == 0 ? "Pirata" : "Pirata_F", transform); }
                catch (System.Exception e) { Debug.LogException(e); Character = null; }
                if (Character == null)
                {
                    var hue = (OwnerClientId * 0.161f + .02f) % 1f;
                    model = PirateModel.Build(transform, Color.HSVToRGB(hue, .65f, .55f));
                }
            }
            if (IsOwner)
            {
                Local = this;
                Nick.Value = new FixedString32Bytes(StarfallGame.PlayerName);
                var rig = CameraRig.Instance; if (rig) { rig.Target = transform; rig.CurrentMode = CameraRig.Mode.OnFoot; }
            }
        }
        public override void OnNetworkDespawn() { FloatingOrigin.Shifted -= OnOriginShift; All.Remove(this); if (Local == this) Local = null; }

        // server shows a short notice on this player's screen
        [Rpc(SendTo.Owner)]
        public void ToastRpc(FixedString128Bytes msg) { Hud.Toast(msg.ToString()); }

        // server tells the owner which ship they start aboard
        [Rpc(SendTo.Owner)]
        public void StartAboardRpc(ulong shipId)
        {
            if (NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(shipId, out var no) && no.TryGetComponent(out ShipNet s))
            {
                ship = s; mode = PirateMode.Deck; pos = s.Model.BoardLocal; vel = Vector3.zero; facing = Quaternion.Euler(0, 180, 0);
                if (CameraRig.Instance) CameraRig.Instance.Yaw = 180;
                started = true; health = MaxHealth; waitSince = -1;
            }
        }

        void Update()
        {
            if (!IsSpawned) return;
            float dt = Time.deltaTime;
            if (IsOwner) OwnerTick(dt); else RemoteTick(dt);
        }

        void OwnerTick(float dt)
        {
            var U = Universe.Instance;
            if (!started || U == null || !U.Ready)
            {
                // never wait at the world origin: that is the middle of the star
                if (U != null && U.Ready)
                {
                    mode = PirateMode.Free; ship = null; pos = U.HomeSpawn(0) + Vector3.up * 40f; vel = Vector3.zero;
                    transform.SetPositionAndRotation(pos, facing);
                    if (waitSince < 0) waitSince = Time.time;
                    else if (Time.time - waitSince > 4f) { waitSince = Time.time; RespawnRpc(); }
                }
                WriteState(0); return;
            }
            if (HeatTick(dt, U)) return;
            if (ship == null && mode != PirateMode.Free) { EnterFree(transform.position, Vector3.zero); }
            switch (mode)
            {
                case PirateMode.Deck: DeckTick(dt); break;
                case PirateMode.Free: FreeTick(dt, U); break;
                case PirateMode.Helm: HelmTick(); break;
                case PirateMode.Cannon: CannonTick(); break;
            }
            if (Starfall.Explore.ExplorerNet.LocalAiming) AimFacing();
            // pending helm request resolves when the server hands us the ship
            if (pendingHelm)
            {
                if (pendingHelm.LocalPiloting)
                {
                    ship = pendingHelm; mode = PirateMode.Helm; pendingHelm = null;
                    Hud.Toast(ship.IsBoat ? $"Bote lançado! Voa até outro navio e carrega em F junto a um turco livre para atracar." : $"Tens o leme da {ship.DisplayName}. F para largar.");
                }
                else if (Time.time - pendingSince > 2.5f) { Hud.Toast("Alguém já está ao leme dessa nave."); pendingHelm = null; }
            }
            ApplyTransform();
            UpdateCamera();
        }

        void DeckTick(float dt)
        {
            var sm = ship.Model; var rig = CameraRig.Instance;
            var mv = GameInput.Move; float speed = GameInput.Sprint ? 8f : 4.5f;
            var basis = Quaternion.Euler(0, rig ? rig.Yaw : 0, 0);
            var want = basis * new Vector3(mv.x, 0, mv.y);
            if (want.sqrMagnitude > 1) want.Normalize();
            var flat = Vector3.Lerp(new Vector3(vel.x, 0, vel.z), want * speed, 1 - Mathf.Exp(-dt * (grounded ? 12 : 2)));
            vel = new Vector3(flat.x, vel.y - 15f * dt, flat.z);
            if (grounded && GameInput.Jump) { vel.y = GameInput.Sprint ? 7.5f : 6.2f; grounded = false; if (GameInput.Sprint) { vel.x *= 1.25f; vel.z *= 1.25f; } }
            float feetBefore = pos.y;
            pos += vel * dt;
            if (want.sqrMagnitude > .01f) facing = Quaternion.Slerp(facing, Quaternion.LookRotation(want), dt * 12);

            if (ShipBuilder.DeckHeight(sm, pos, out float h, out Vector3 clamped, feetBefore))
            {
                bool overRail = pos.y > h + .9f;   // a good jump clears the rail
                if (!overRail) { pos.x = clamped.x; pos.z = clamped.z; }
                if (pos.y <= h) { pos.y = h; vel.y = 0; grounded = true; } else if (pos.y > h + .05f) grounded = false;
            }
            else
            {
                // off the deck: into open space, keeping the ship's velocity
                EnterFree(ship.transform.TransformPoint(pos), ship.Velocity + ship.transform.rotation * vel);
                Hud.Toast("Saltaste borda fora! Usa o jetpack (Espaço / Ctrl) para chegar a outro navio ou voltar.");
                return;
            }
            if (sm.Art) ResolveDeckObstacles();
            if (GameInput.Interact && !TryHelm()) TryCannon();
        }

        // masts, cabins, cannons and crates are solid: push the walker's capsule out sideways (floors and ceilings ignored)
        static CapsuleCollider probe; static readonly Collider[] hits = new Collider[24];
        void ResolveDeckObstacles()
        {
            if (!probe)
            {
                var pg = new GameObject("Sonda do pirata") { hideFlags = HideFlags.HideAndDontSave };
                probe = pg.AddComponent<CapsuleCollider>(); probe.isTrigger = true; probe.radius = .32f; probe.height = 1.5f; probe.direction = 1;
                pg.transform.position = new Vector3(0, -1e6f, 0);
            }
            var st = ship.transform; var rot = st.rotation;
            for (int it = 0; it < 3; it++)
            {
                var centre = st.TransformPoint(pos + Vector3.up * 1.0f);
                var up = st.up;
                int n = Physics.OverlapCapsuleNonAlloc(centre - up * .43f, centre + up * .43f, probe.radius, hits, ~0, QueryTriggerInteraction.Ignore);
                bool moved = false;
                for (int i = 0; i < n; i++)
                {
                    var c = hits[i]; if (!c || c == probe || !c.transform.IsChildOf(st)) continue;
                    if (!Physics.ComputePenetration(probe, centre, rot, c, c.transform.position, c.transform.rotation, out var dir, out float dist)) continue;
                    var ld = Quaternion.Inverse(rot) * dir; ld.y = 0;
                    if (ld.sqrMagnitude < .09f || dist > 1.2f) continue;   // floor/ceiling, or deep inside a big mesh: leave it to the deck clamp
                    ld.Normalize(); pos += ld * dist; moved = true;
                    var hv = new Vector3(vel.x, 0, vel.z); float vn = Vector3.Dot(hv, ld); if (vn < 0) vel -= ld * vn;
                }
                if (!moved) break;
            }
        }

        // ---- deck guns ----
        int NearestCannon(out float dist)
        {
            dist = 2.2f; int best = -1;
            if (ship == null || ship.Model == null) return -1;
            for (int i = 0; i < ship.Model.Cannons.Count; i++)
            {
                var c = ship.Model.Cannons[i];
                var stand = c.Pos - c.Dir * 1.1f;
                float d = new Vector2(pos.x - stand.x, pos.z - stand.z).magnitude;
                if (d < dist) { dist = d; best = i; }
            }
            return best;
        }

        public bool CannonInReach => mode == PirateMode.Deck && NearestCannon(out _) >= 0;

        void TryCannon()
        {
            int i = NearestCannon(out _); if (i < 0) return;
            foreach (var o in All) if (o != this && o.State.Value.Mode == PirateMode.Cannon && o.State.Value.Ship == ship.NetworkObjectId && o.State.Value.Cannon == i) { Hud.Toast("Esse canhão já tem artilheiro."); return; }
            cannon = i; mode = PirateMode.Cannon;
            var d = ship.Model.Cannons[i].Dir;
            if (CameraRig.Instance) { CameraRig.Instance.Yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; CameraRig.Instance.Pitch = 4; }
            Hud.Toast("Ao canhão! Aponta com o rato, clique para disparar, F para largar.");
        }

        void CannonTick()
        {
            if (ship == null || ship.Model == null || cannon < 0 || cannon >= ship.Model.Cannons.Count) { mode = PirateMode.Deck; cannon = -1; return; }
            var c = ship.Model.Cannons[cannon];
            var stand = c.Pos - c.Dir * 1.1f;
            ShipBuilder.DeckHeight(ship.Model, stand, out float h, out _);
            pos = new Vector3(stand.x, h, stand.z); vel = Vector3.zero; grounded = true;
            facing = Quaternion.LookRotation(c.Dir, Vector3.up);
            if (GameInput.FireDown && Time.time >= cannonReady)
            {
                var aim = CameraRig.Instance ? CameraRig.Instance.transform.forward : ship.transform.rotation * c.Dir;
                ship.FireRpc(1 << cannon, aim);
                cannonReady = Time.time + ShipNet.ReloadTime;
            }
            if (GameInput.Interact) { mode = PirateMode.Deck; cannon = -1; }
        }

        void FreeTick(float dt, Universe U)
        {
            var rig = CameraRig.Instance;
            var body = U.Nearest(pos, out float surf);
            var g = U.Gravity(pos);
            // height above the real terrain (hills rise hundreds of metres above the planet radius)
            float groundAlt = surf;
            if (body != null && !body.IsStar && surf < 2000f) groundAlt = (pos - body.Center).magnitude - Starfall.World.PlanetTerrain.FloorUnder(body, pos, 1.3f);
            float upVel = body != null ? Vector3.Dot(vel, (pos - body.Center).normalized) : 0;
            // stay walking down slopes (snap within a stride) unless we just jumped
            bool nearGround = body != null && !body.IsStar && (groundAlt < 0.05f || (grounded && groundAlt < 1.2f && upVel < 1f));
            var up = body != null && surf < body.Radius * .5f ? (pos - body.Center).normalized : spaceFrame * Vector3.up;
            // the floating port has its own gentle gravity over its plaza and dock arms
            var port = U.Port; float portTop = 0;
            bool overPort = port != null && port.Near(pos, 1500) && port.Ground(pos, out portTop);
            onPort = overPort && pos.y <= portTop + .05f;
            if (overPort) { up = Vector3.up; g = new Vector3(0, -12f, 0); spaceFrame = Quaternion.identity; }
            if (onPort) { nearGround = true; pos.y = portTop; if (vel.y < 0) vel.y = 0; }
            var mv = GameInput.Move;
            bool planetSide = body != null && !body.IsStar && surf < 2000f;
            if (GameInput.BoardToggle)
            {
                if (onBoard) { onBoard = false; Hud.Toast("Saltaste da prancha."); }
                else if ((nearGround || groundAlt < 3f) && (planetSide || overPort)) { onBoard = true; vel += up * 2f; Hud.Toast("Prancha voadora · Shift turbo · Espaço salto · B saltar"); }
            }
            if (onBoard && !(planetSide || overPort)) onBoard = false;
            if (onBoard) { BoardTick(dt, body, up, g, overPort, portTop, mv); return; }

            if (nearGround)
            {
                // walking on a planet (gravity to its centre) or on the port's decks
                standingOn = onPort ? null : body; grounded = true;
                var basis = rig ? rig.MoveBasis : Quaternion.identity;
                var fwd = Vector3.ProjectOnPlane(basis * Vector3.forward, up).normalized; var right = Vector3.Cross(up, fwd);
                var want = (fwd * mv.y + right * mv.x); if (want.sqrMagnitude > 1) want.Normalize();
                float speed = GameInput.Sprint ? 9f : 5f;
                var tangential = Vector3.ProjectOnPlane(vel, up);
                tangential = Vector3.Lerp(tangential, want * speed, 1 - Mathf.Exp(-dt * 10));
                vel = tangential;
                if (GameInput.Jump) vel += up * 6f;
                else if (!onPort && groundAlt > 0.01f) pos -= up * groundAlt;   // follow the ground down slopes
                if (want.sqrMagnitude > .01f) facing = Quaternion.Slerp(facing, Quaternion.LookRotation(want, up), dt * 12);
                else facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(facing * Vector3.forward, up).normalized, up);
            }
            else
            {
                grounded = false; standingOn = null;
                // jetpack: camera-relative thrust; gentle stabiliser so EVA stays controllable
                var cam = rig ? rig.transform : null;
                var f = cam ? cam.forward : Vector3.forward; var r = cam ? cam.right : Vector3.right;
                var thrust = (f * mv.y + r * mv.x + up * GameInput.Vertical);
                float power = GameInput.Sprint ? 18f : 7f;
                vel += (thrust * power + g) * dt;
                if (thrust.sqrMagnitude < .01f) vel *= Mathf.Exp(-dt * .15f);
                var faceDir = Vector3.ProjectOnPlane(cam ? cam.forward : facing * Vector3.forward, up);
                if (faceDir.sqrMagnitude > .01f) facing = Quaternion.Slerp(facing, Quaternion.LookRotation(faceDir.normalized, up), dt * 4);
            }
            pos += vel * dt;
            if (overPort && pos.y < portTop && pos.y > portTop - 1.2f) { pos.y = portTop; if (vel.y < 0) vel.y = 0; }
            if (body != null && !body.IsStar && !onPort)
            {
                var d = pos - body.Center; float dist = d.magnitude;
                float ground = Starfall.World.PlanetTerrain.FloorUnder(body, pos, 1.3f); if (dist < ground) { pos = body.Center + d / dist * ground; float vn = Vector3.Dot(vel, d / dist); if (vn < 0) vel -= d / dist * vn; }
                pos = Starfall.Explore.ExploreCollision.Resolve(body, pos, ref vel);   // ruins, wrecks and rocks on planets are solid
            }
            if (body != null && body.IsStar && surf < body.Radius * .3f) Hud.Toast("O calor da estrela está a queimar o teu casaco!");

            // the port's rock, spire and arms are solid
            if (port != null && port.PushOut(ref pos, .4f, out var pn)) { float vn = Vector3.Dot(vel, pn); if (vn < 0) vel -= pn * vn; }

            // land on any ship deck we drift onto; otherwise hulls are solid
            foreach (var s in ShipNet.All)
            {
                if (s.Model == null) continue;
                var local = s.transform.InverseTransformPoint(pos);
                if (local.sqrMagnitude > s.Model.Radius * s.Model.Radius) continue;
                bool onDeck = ShipBuilder.DeckHeight(s.Model, local, out float h, out _, local.y) && local.y > h - .4f && local.y < h + 1.6f;
                if (!onDeck && ShipBuilder.InsideHull(s.Model, local, .35f))
                {
                    // push out sideways or downwards, away from the keel line
                    var centre = new Vector3(0, local.y > 0 ? local.y : -.4f * s.Model.Scale, local.z);
                    var dir = local - centre; if (dir.sqrMagnitude < 1e-4f) dir = Vector3.right * Mathf.Sign(local.x + 1e-3f);
                    dir.Normalize();
                    for (int it = 0; it < 40 && ShipBuilder.InsideHull(s.Model, local, .35f); it++) local += dir * .1f;
                    pos = s.transform.TransformPoint(local);
                    var wn = s.transform.rotation * dir; var rel = vel - s.Velocity; float vn = Vector3.Dot(rel, wn);
                    if (vn < 0) vel -= wn * vn;
                    continue;
                }
                if (onDeck)
                {
                    var relVel = Quaternion.Inverse(s.transform.rotation) * (vel - s.Velocity);
                    if (relVel.y <= 1f) { ship = s; mode = PirateMode.Deck; pos = new Vector3(local.x, h, local.z); vel = new Vector3(relVel.x, 0, relVel.z) * .3f; grounded = true; facing = Quaternion.Inverse(s.transform.rotation) * facing; facing = Quaternion.Euler(0, facing.eulerAngles.y, 0); Hud.Toast("A bordo da " + s.DisplayName); return; }
                }
            }
            if (GameInput.Interact) TryHelm();
            GrappleTick(dt);
        }

        void BoardTick(float dt, Body body, Vector3 up, Vector3 g, bool overPort, float portTop, Vector2 mv)
        {
            var rig = CameraRig.Instance;
            // floor = land or the sea surface (draught 0), or the port's decks
            float floorAlt;
            if (overPort) floorAlt = pos.y - portTop;
            else floorAlt = (pos - body.Center).magnitude - Starfall.World.PlanetTerrain.FloorUnder(body, pos, 0f);
            const float hover = 1.1f;
            float upVel = Vector3.Dot(vel, up);
            // spring towards the hover height; above it, a slow glide
            float lift = floorAlt < hover * 2.5f ? (hover - floorAlt) * 30f - upVel * 7f : 0f;
            vel += (up * lift + g * (floorAlt < hover * 2.5f ? 1f : .45f)) * dt;
            var basis = rig ? rig.MoveBasis : Quaternion.identity;
            var fwd = Vector3.ProjectOnPlane(basis * Vector3.forward, up).normalized; var right = Vector3.Cross(up, fwd);
            var want = fwd * mv.y + right * mv.x; if (want.sqrMagnitude > 1) want.Normalize();
            float speed = GameInput.Sprint ? 42f : 22f;
            var tan = Vector3.ProjectOnPlane(vel, up);
            tan = Vector3.Lerp(tan, want * speed, 1 - Mathf.Exp(-dt * (want.sqrMagnitude > .01f ? 1.6f : .7f)));   // drifty, like a board
            vel = tan + up * Vector3.Dot(vel, up);
            if (GameInput.Jump && floorAlt < hover * 2.5f) vel += up * 9f;
            if (tan.sqrMagnitude > 1f)
            {
                // lean into turns: the facing follows the drift and banks a little with the stick
                var look = Quaternion.LookRotation(tan.normalized, Quaternion.AngleAxis(-mv.x * 12f, tan.normalized) * up);
                facing = Quaternion.Slerp(facing, look, dt * 6);
            }
            pos += vel * dt;
            grounded = false; standingOn = overPort ? null : body;
            if (overPort) { if (pos.y < portTop + .3f) { pos.y = portTop + .3f; if (vel.y < 0) vel.y = 0; } }
            else
            {
                var d = pos - body.Center; float dist = d.magnitude;
                float floor = Starfall.World.PlanetTerrain.FloorUnder(body, pos, 0f) + .3f;
                if (dist < floor) { pos = body.Center + d / dist * floor; float vn = Vector3.Dot(vel, d / dist); if (vn < 0) vel -= d / dist * vn; }
                pos = Starfall.Explore.ExploreCollision.Resolve(body, pos, ref vel);
            }
            var port = Universe.Instance.Port;
            if (port != null && port.PushOut(ref pos, .4f, out var pn)) { float vn = Vector3.Dot(vel, pn); if (vn < 0) vel -= pn * vn; }
            foreach (var s in ShipNet.All)
            {
                if (s.Model == null) continue;
                var local = s.transform.InverseTransformPoint(pos);
                if (local.sqrMagnitude > s.Model.Radius * s.Model.Radius || !ShipBuilder.InsideHull(s.Model, local, .6f)) continue;
                var wn = (pos - s.transform.position).normalized; float vn = Vector3.Dot(vel - s.Velocity, wn);
                if (vn < 0) vel -= wn * vn * 1.4f;
                pos += wn * .3f;
            }
            if (GameInput.Interact) TryHelm();
            GrappleTick(dt);
        }

        /// <summary>The ship whose hull is within grapple range while we are off its deck (null if none).</summary>
        public ShipNet GrappleCandidate()
        {
            if (mode != PirateMode.Free) return null;
            ShipNet best = null; float bestD = GrappleRange;
            foreach (var s in ShipNet.All)
            {
                if (s.Model == null || s.Docked) continue;
                float d = Vector3.Distance(pos, s.transform.position) - s.Model.Radius * .6f;
                if (d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        void GrappleTick(float dt)
        {
            var t = HelmInReach() == null ? GrappleCandidate() : null;
            if (t != grappleTarget) { grappleTarget = t; boardHold = 0; }
            if (!t || !GameInput.InteractHeld) { boardHold = 0; return; }
            boardHold += dt;
            if (boardHold < GrappleHold) return;
            // swing aboard: land on the boarding spot by the helm
            onBoard = false; boardHold = 0; grappleTarget = null;
            ship = t; mode = PirateMode.Deck; pos = t.Model.BoardLocal; vel = Vector3.zero; grounded = true;
            facing = Quaternion.identity;
            Hud.Toast("Abordagem! Estás no convés da " + t.DisplayName);
        }

        /// <summary>Test hook (AutoTest "pilot"): take the helm of a ship like pressing F there, so the camera follows.</summary>
        public void TestHelm(ShipNet s) { if (!s) return; pendingHelm = s; pendingSince = Time.time; s.RequestHelmRpc(); }

        /// <summary>Test hook (AutoTest "skyboard").</summary>
        public void TestSkyboard() { if (mode == PirateMode.Free) onBoard = true; }

        void ShowBoard(bool on)
        {
            if (on == boardShown) return;
            boardShown = on;
            if (on && !boardGo)
            {
                boardGo = Starfall.Art.AiArt.Prop("MESHY_PranchaJato", transform, false) ?? Starfall.Art.AiArt.Prop("MESHY_Prancha", transform, false);
                if (boardGo)
                {
                    // fit the model to a 2.2 m board under the feet
                    var rs = boardGo.GetComponentsInChildren<Renderer>();
                    if (rs.Length > 0)
                    {
                        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                        float len = Mathf.Max(b.size.x, b.size.z, .01f);
                        boardGo.transform.localScale *= 2.2f / len;
                    }
                }
                else
                {
                    boardGo = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(boardGo.GetComponent<Collider>());
                    boardGo.transform.SetParent(transform, false); boardGo.transform.localScale = new Vector3(.6f, .08f, 2.1f);
                    boardGo.GetComponent<Renderer>().sharedMaterial = Mats.Lit(new Color(.55f, .32f, .16f), .4f, 0f);
                }
                boardGo.name = "Prancha voadora";
                boardGo.transform.localPosition = new Vector3(0, -.05f, 0);
            }
            if (boardGo) boardGo.SetActive(on);
        }

        void HelmTick()
        {
            if (!ship.LocalPiloting) { LeaveHelmLocal(); return; }
            pos = ship.Model.HelmLocal; facing = Quaternion.Euler(0, 180, 0);
            if (!GameInput.Interact) return;
            if (ship.IsBoat && ship.FindDock(out var mother, out int slot))
            {
                // hang the boat on the davit and step aboard the big ship
                ship.DockRpc(mother.NetworkObjectId, (byte)slot);
                var dv = mother.Model.Davits[slot].position;
                float side = Mathf.Sign(dv.x);
                ship = mother; mode = PirateMode.Deck; vel = Vector3.zero; grounded = false;
                pos = new Vector3(dv.x - side * (ShipBuilder.SkiffHalfWidth + 2.2f), dv.y + 1f, dv.z);
                Hud.Toast($"Bote atracado. Estás a bordo da {mother.DisplayName}.");
                return;
            }
            ship.LeaveHelmRpc(); LeaveHelmLocal();
        }

        /// <summary>What F (and the mouse) would do right now, for the HUD.</summary>
        public string Prompt()
        {
            switch (mode)
            {
                case PirateMode.Helm:
                    if (ship.IsBoat) return ship.FindDock(out var m, out _) ? $"F — atracar o bote na {m.DisplayName}" : "F — largar o leme · aproxima-te de um turco livre para atracar";
                    return ship.Disabled ? "Navio desarvorado: a tripulação está a reparar · F largar o leme" : "Clique canhões de proa · Z bordada a bombordo · C bordada a estibordo · F largar o leme";
                case PirateMode.Cannon:
                    float r = CannonReload; return (r > 0 ? $"A carregar… {r:0.0}s" : "Clique — FOGO!") + " · F largar o canhão";
            }
            var helm = HelmInReach();
            if (helm != null)
            {
                if (helm.Pilot.Value != ShipNet.NoPilot && !helm.LocalPiloting) return $"{helm.DisplayName}: o leme está ocupado";
                if (helm.Disabled) return $"{helm.DisplayName} está desarvorada";
                return helm.Docked ? $"F — lançar o {helm.DisplayName}" : $"F — pegar no leme da {helm.DisplayName}";
            }
            if (CannonInReach) return "F — guarnecer o canhão";
            var gt = mode == PirateMode.Free ? GrappleCandidate() : null;
            if (gt != null) return $"Segura F — abordar a {gt.DisplayName}" + (boardHold > 0 ? $"  {new string('▮', Mathf.CeilToInt(GrappleProgress * 6))}{new string('▯', 6 - Mathf.CeilToInt(GrappleProgress * 6))}" : "");
            if (OnBoard) return "B — saltar da prancha · Shift turbo · Espaço salto";
            return "";
        }

        void LeaveHelmLocal()
        {
            mode = PirateMode.Deck; pos = ship.Model.BoardLocal; vel = Vector3.zero; grounded = true;
            if (CameraRig.Instance) CameraRig.Instance.Yaw = 180;
        }

        static float Reach(ShipNet s) => s.IsBoat ? 3.9f : 3.2f;

        bool TryHelm()
        {
            var best = HelmInReach();
            if (best == null) return false;
            if (best.Pilot.Value != ShipNet.NoPilot && !best.LocalPiloting) { Hud.Toast("Alguém já está ao leme."); return true; }
            if (best.Disabled) { Hud.Toast($"A {best.DisplayName} está desarvorada. Espera que a tripulação a repare."); return true; }
            pendingHelm = best; pendingSince = Time.time;
            best.RequestHelmRpc();
            return true;
        }

        public ShipNet HelmInReach()
        {
            var wp = transform.position; ShipNet best = null; float bestD = float.MaxValue;
            foreach (var s in ShipNet.All)
            {
                if (s.Model == null) continue;
                float d = Vector3.Distance(wp, s.HelmWorld);
                if (d < Reach(s) && d < bestD) { bestD = d; best = s; }
            }
            return best;
        }

        // the star cooks anyone who flies too close; returns true if the pirate just died
        bool HeatTick(float dt, Universe U)
        {
            Heat = U.HeatAt(transform.position);
            // a jump of the star distance in one frame is a floating-origin rebase or a ship handed over mid-frame,
            // not real flight: only trust heat once it has read the same for a few frames in a row
            var st = U.Star; float sd = st != null ? Vector3.Distance(transform.position, st.Center) / st.Radius : 99f;
            bool steady = Mathf.Abs(sd - lastStarDist) < .25f; lastStarDist = sd;
            heatFrames = Heat > 0 && steady ? heatFrames + 1 : 0;
            if (heatFrames < 4) Heat = 0;
            if (heatFrames == 1 && sd < 1.5f) Debug.Log($"[Starfall] calor: pirata {transform.position} estrela {st.Center} d {sd:0.00} modo {mode}");
            if (Heat <= 0) { if (Time.time - lastHurt > 6f) health = Mathf.Min(MaxHealth, health + dt * 4f); return false; }
            health -= dt * Heat * Heat * 35f; heatTaken += dt * Heat * Heat * 35f;
            HurtLog = $"calor {heatTaken:0.0} (heat {Heat:0.00}, d {sd:0.00}, modo {mode}, pos {transform.position}, estrela {st?.Center})";
            if (Time.time - lastHeatToast > 6f) { lastHeatToast = Time.time; Hud.Toast("Calor da estrela! Afasta-te antes que te queimes."); }
            if (health > 0) return false;
            Hud.Toast(U.InsideStar(transform.position) ? "Mergulhaste na estrela e ardeste. Voltas a acordar a bordo do teu navio." : "Morreste queimado pelo calor da estrela. Voltas a acordar a bordo do teu navio.");
            if (mode == PirateMode.Helm && ship) ship.LeaveHelmRpc();
            started = false; health = MaxHealth; Heat = 0; ship = null; mode = PirateMode.Free; pendingHelm = null;
            waitSince = Time.time;
            RespawnRpc();
            return true;
        }

        // ---- damage from blasters and creatures (Starfall.Explore calls these on the owner) ----
        float lastHurt = -99;
        /// <summary>On foot (deck, planet, port or jetpack) and not at a helm or cannon: hands free for a blaster.</summary>
        public bool HandsFree => started && (mode == PirateMode.Free || mode == PirateMode.Deck);
        public void Heal(float amount) { health = Mathf.Min(MaxHealth, health + amount); }
        public void ApplyDamage(float amount, string cause)
        {
            if (!IsOwner || !started || amount <= 0) return;
            health -= amount; lastHurt = Time.time; HurtLog = $"{cause} {amount:0.0}";
            Debug.Log($"[Starfall] dano {amount:0.0} ({cause}) vida {health:0}");
            if (health > 0) return;
            Hud.Toast((string.IsNullOrEmpty(cause) ? "Morreste." : cause + ". Morreste.") + " Voltas a acordar a bordo do teu navio.");
            if (mode == PirateMode.Helm && ship) ship.LeaveHelmRpc();
            started = false; health = MaxHealth; Heat = 0; ship = null; mode = PirateMode.Free; pendingHelm = null; cannon = -1;
            waitSince = Time.time;
            RespawnRpc();
        }

        /// <summary>Owner only: put the pirate on foot at a world position (tests, quest warps).</summary>
        public void Teleport(Vector3 world, Vector3 lookDir)
        {
            if (!IsOwner) return;
            if (mode == PirateMode.Helm && ship) ship.LeaveHelmRpc();
            mode = PirateMode.Free; ship = null; pendingHelm = null; cannon = -1; pos = world; vel = Vector3.zero; started = true; waitSince = -1;
            var body = Universe.Instance ? Universe.Instance.Nearest(world, out _) : null;
            var up = body != null && !body.IsStar ? (world - body.Center).normalized : Vector3.up;
            var f = Vector3.ProjectOnPlane(lookDir, up); if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(Vector3.forward, up);
            facing = Quaternion.LookRotation(f.normalized, up);
            transform.SetPositionAndRotation(pos, facing);
        }

        // while aiming a blaster the body turns with the camera
        void AimFacing()
        {
            var rig = CameraRig.Instance; if (!rig) return;
            var camF = rig.transform.forward;
            if (mode == PirateMode.Free)
            {
                var up = facing * Vector3.up; var f = Vector3.ProjectOnPlane(camF, up);
                if (f.sqrMagnitude > 1e-4f) facing = Quaternion.LookRotation(f.normalized, up);
            }
            else if (mode == PirateMode.Deck && ship)
            {
                var l = Quaternion.Inverse(ship.transform.rotation) * camF; l.y = 0;
                if (l.sqrMagnitude > 1e-4f) facing = Quaternion.LookRotation(l.normalized, Vector3.up);
            }
        }

        /// <summary>Owner asks to be put back aboard their own ship (after dying, or if the start message got lost).</summary>
        [Rpc(SendTo.Server)]
        void RespawnRpc(RpcParams rpc = default) { StarfallGame.Instance?.RespawnServer(rpc.Receive.SenderClientId); }

        void EnterFree(Vector3 worldPos, Vector3 worldVel)
        {
            spaceFrame = ship ? Quaternion.FromToRotation(Vector3.up, ship.transform.up) : spaceFrame;
            var worldFacing = ship ? ship.transform.rotation * facing : facing;
            mode = PirateMode.Free; ship = null; pos = worldPos; vel = worldVel; grounded = false; facing = worldFacing;
        }

        void ApplyTransform()
        {
            if (mode == PirateMode.Free) transform.SetPositionAndRotation(pos, facing);
            else transform.SetPositionAndRotation(ship.transform.TransformPoint(pos), ship.transform.rotation * facing);
            float groundSpeed = mode == PirateMode.Deck ? new Vector2(vel.x, vel.z).magnitude : mode == PirateMode.Free && grounded && !onBoard ? vel.magnitude : 0;
            ShowBoard(OnBoard);
            model?.Animate(groundSpeed, !grounded && mode != PirateMode.Helm, Time.deltaTime);
            DriveCharacter(groundSpeed, !grounded && !OnBoard && mode != PirateMode.Helm && mode != PirateMode.Cannon, mode == PirateMode.Helm);
            WriteState(groundSpeed);
        }

        void WriteState(float groundSpeed)
        {
            State.Value = new PirateState
            {
                Mode = mode, Ship = ship ? ship.NetworkObjectId : 0, Pos = pos, Rot = facing, Speed = groundSpeed, Air = (byte)(grounded || mode == PirateMode.Helm || mode == PirateMode.Cannon ? 0 : 1),
                Cannon = (sbyte)(mode == PirateMode.Cannon ? cannon : -1), Board = (byte)(OnBoard ? 1 : 0)
            };
        }

        void UpdateCamera()
        {
            var rig = CameraRig.Instance; if (!rig) return;
            if (mode == PirateMode.Helm) { rig.CurrentMode = CameraRig.Mode.Ship; rig.Target = ship.transform; rig.ShipLength = 14 * ship.Model.Scale; rig.EyeLocal = new Vector3(0, ship.Model.HelmLocal.y + 1.2f, -.62f * ShipBuilder.L * ship.Model.Scale); return; }   // cockpit eye: a nose pod just ahead of the bow (inside the hull the bowsprit and planks blocked the view)
            rig.CurrentMode = CameraRig.Mode.OnFoot; rig.Target = transform;
            if (mode == PirateMode.Deck || mode == PirateMode.Cannon) rig.Frame = ship.transform.rotation;
            else if (onPort) rig.Frame = Quaternion.Slerp(rig.Frame, Quaternion.identity, Time.deltaTime * 4);
            else if (standingOn != null || (Universe.Instance.Nearest(pos, out float s) is Body b && s < b.Radius * .5f && !b.IsStar))
            {
                var nb = standingOn ?? Universe.Instance.Nearest(pos, out _);
                var up = (pos - nb.Center).normalized;
                rig.Frame = Quaternion.FromToRotation(rig.Frame * Vector3.up, up) * rig.Frame;
            }
            else rig.Frame = Quaternion.Slerp(rig.Frame, spaceFrame, Time.deltaTime * 2);
        }

        // ---- other players ----
        Vector3 shownPos; Quaternion shownRot = Quaternion.identity; PirateMode shownMode; ulong shownShip;
        void RemoteTick(float dt)
        {
            var st = State.Value;
            if (st.Mode != shownMode || st.Ship != shownShip) { shownPos = st.Pos; shownRot = st.Rot; shownMode = st.Mode; shownShip = st.Ship; }
            float k = 1 - Mathf.Exp(-dt * 14);
            shownPos = Vector3.Lerp(shownPos, st.Pos, k); shownRot = Quaternion.Slerp(shownRot, st.Rot, k);
            if (st.Mode != PirateMode.Free && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(st.Ship, out var no))
                transform.SetPositionAndRotation(no.transform.TransformPoint(shownPos), no.transform.rotation * shownRot);
            else transform.SetPositionAndRotation(shownPos, shownRot);
            model?.Animate(st.Speed, st.Air == 1 && st.Board == 0, dt);
            DriveCharacter(st.Speed, st.Air == 1 && st.Board == 0, st.Mode == PirateMode.Helm);
            ShowBoard(st.Board == 1 && st.Mode == PirateMode.Free);
        }
    }
}

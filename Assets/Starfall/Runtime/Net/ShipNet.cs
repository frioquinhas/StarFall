// A networked ship. Whoever holds the helm owns the object and simulates its flight;
// when nobody is at the helm the server owns it and keeps it station-keeping.
using System.Collections.Generic;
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
        public Vector3 Pos, Vel; public Quaternion Rot; public float Thrust;
    }

    [DefaultExecutionOrder(-20)]
    public sealed class ShipNet : NetworkBehaviour
    {
        public static readonly List<ShipNet> All = new();
        public const ulong NoPilot = ulong.MaxValue;

        public NetworkVariable<ShipSpec> Spec = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public NetworkVariable<ShipState> State = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public NetworkVariable<ulong> Pilot = new(NoPilot, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public ShipModel Model { get; private set; }
        public ShipClassInfo Info { get; private set; }
        public string DisplayName => Spec.Value.Name.ToString();
        public Vector3 Velocity => IsOwner ? vel : State.Value.Vel;
        public bool LocalPiloting => IsSpawned && Pilot.Value == NetworkManager.LocalClientId;
        public bool Assist { get; private set; } = true;
        public bool Cruise { get; private set; }
        public float Speed => Velocity.magnitude;
        public float ThrustLevel => thrust;

        Vector3 vel, ang; Vector2 stick; float thrust; float lastRecv;

        public void InitServer(ShipSpec spec, Vector3 pos, Quaternion rot)
        {
            Spec.Value = spec;
            State.Value = new ShipState { Pos = pos, Rot = rot };
            transform.SetPositionAndRotation(pos, rot);
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            var s = Spec.Value;
            Info = SystemGenerator.Classes[(ShipClass)s.Class];
            Model = Application.isBatchMode ? ShipBuilder.Layout((ShipClass)s.Class) : ShipBuilder.Build((ShipClass)s.Class, (Faction)s.Faction, s.Paint);
            Model.Root.transform.SetParent(transform, false);
            transform.SetPositionAndRotation(State.Value.Pos, State.Value.Rot);
            vel = State.Value.Vel;
            State.OnValueChanged += (_, _) => lastRecv = Time.time;
        }

        public override void OnNetworkDespawn() { All.Remove(this); }

        public override void OnGainedOwnership()
        {
            var st = State.Value;
            transform.SetPositionAndRotation(st.Pos, st.Rot);
            vel = st.Vel; ang = Vector3.zero; stick = Vector2.zero; Cruise = false;
        }

        [Rpc(SendTo.Server)]
        public void RequestHelmRpc(RpcParams rpc = default)
        {
            ulong who = rpc.Receive.SenderClientId;
            if (Pilot.Value != NoPilot && Pilot.Value != who) return;
            Pilot.Value = who;
            if (OwnerClientId != who) NetworkObject.ChangeOwnership(who);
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
            if (IsOwner)
            {
                var inp = LocalPiloting ? ReadPilot(dt) : default;
                Simulate(dt, inp);
                State.Value = new ShipState { Pos = transform.position, Rot = transform.rotation, Vel = vel, Thrust = thrust };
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
            }
            AnimateFlames();
        }

        FlightInput ReadPilot(float dt)
        {
            if (GameInput.Down(KeyCode.X)) { Assist = !Assist; Hud.Toast(Assist ? "Assistência de voo ligada" : "Voo newtoniano puro: a nave mantém a inércia"); }
            if (GameInput.Down(KeyCode.J)) { Cruise = !Cruise; Hud.Toast(Cruise ? "Cruzeiro solar: velas abertas para longa distância" : "Cruzeiro desligado"); }
            var look = GameInput.Look;
            stick = Vector2.ClampMagnitude(stick + look * .04f, 1f);
            stick *= Mathf.Exp(-dt * .8f);
            var mv = GameInput.Move;
            return new FlightInput
            {
                Pitch = Mathf.Clamp(stick.y + GameInput.Arrows(KeyCode.UpArrow, KeyCode.DownArrow), -1, 1),
                Yaw = Mathf.Clamp(-stick.x + GameInput.Arrows(KeyCode.LeftArrow, KeyCode.RightArrow), -1, 1),
                Roll = GameInput.Roll,
                Move = new Vector3(mv.x, GameInput.Vertical, -mv.y),
                Boost = GameInput.Sprint
            };
        }

        void Simulate(float dt, FlightInput inp)
        {
            var U = Universe.Instance;
            float k = Config.ShipUnit;
            float turn = Info.Turn;
            ang = Vector3.Lerp(ang, new Vector3(inp.Pitch * 1.1f * turn, inp.Yaw * .9f * turn, inp.Roll * 1.6f * turn), 1 - Mathf.Exp(-dt * 4));
            transform.rotation = (transform.rotation * Quaternion.Euler(ang * (Mathf.Rad2Deg * dt))).normalized;

            Body near = null; float surf = float.MaxValue;
            if (U && U.Ready) near = U.Nearest(transform.position, out surf);
            if (Cruise && near != null && surf < near.Radius * .6f + 1500) { Cruise = false; Hud.Toast("Cruzeiro interrompido: perto de " + near.Name); }

            float acc = Cruise ? 6000 : inp.Boost ? Info.Accel * 2.9f * k : Info.Accel * k;
            float cap = Cruise ? 60000 : inp.Boost ? Info.Accel * 19 * k : Info.Accel * 4.8f * k;
            float wantThrust = (inp.Move.z < 0 ? 1 : inp.Move.z > 0 ? -.5f : 0) * (inp.Boost || Cruise ? 1 : .6f);
            thrust += (wantThrust - thrust) * Mathf.Min(1, dt * 5);
            var move = Cruise ? new Vector3(0, 0, -1) : inp.Move;
            vel += transform.rotation * (move * acc) * dt;
            if (U && U.Ready) vel += U.Gravity(transform.position) * (.5f * dt);
            if (Assist || !LocalPiloting)
            {
                var local = Quaternion.Inverse(transform.rotation) * vel;
                float brake = acc * 1.2f * dt;
                if (move.x == 0) local.x -= Mathf.Sign(local.x) * Mathf.Min(Mathf.Abs(local.x), brake);
                if (move.y == 0) local.y -= Mathf.Sign(local.y) * Mathf.Min(Mathf.Abs(local.y), brake);
                if (move.z == 0) local.z -= Mathf.Sign(local.z) * Mathf.Min(Mathf.Abs(local.z), brake);
                vel = transform.rotation * local;
                float sp = vel.magnitude; if (sp > cap) vel *= 1 - Mathf.Min(1, dt * 2) * (1 - cap / sp);
            }
            var pos = transform.position + vel * dt;
            // stay above surfaces; slow touches become landings
            if (U && U.Ready)
                foreach (var b in U.Bodies)
                {
                    var d = pos - b.Center; float dist = d.magnitude, min = b.Radius * (b.IsStar ? 1.3f : 1f) + Model.Scale * 2.2f;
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
            transform.position = pos;
        }

        void AnimateFlames()
        {
            if (Model == null || Model.Flames.Count == 0) return;
            float th = Mathf.Max(0, thrust) * (Cruise ? 2.2f : 1.6f) + .2f + Mathf.Sin(Time.time * 40) * .03f;
            foreach (var f in Model.Flames) f.localScale = new Vector3(1, 1, th);
        }

        public Vector3 HelmWorld => transform.TransformPoint(Model.HelmLocal);
    }
}

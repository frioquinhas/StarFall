// Third-person camera. On foot it orbits the pirate in the frame of whatever they stand on
// (a ship deck, a planet, or open space); at the helm it becomes a chase camera behind the ship.
using UnityEngine;

namespace Starfall.UI
{
    public sealed class CameraRig : MonoBehaviour
    {
        public static CameraRig Instance { get; private set; }
        public enum Mode { OnFoot, Ship }

        public Mode CurrentMode = Mode.OnFoot;
        public Transform Target;          // pirate or ship
        public Quaternion Frame = Quaternion.identity;   // "up" frame on foot
        public float Yaw, Pitch = 12f, Distance = 4.5f;
        public float ShipLength = 35f;
        // first-person cockpit at the helm (V): the eye sits at EyeLocal in the ship's frame, inside a brass cockpit model
        public bool Cockpit;
        public Vector3 EyeLocal;
        float fpYaw, fpPitch; GameObject cockpitGo; bool cockpitTried;
        Vector3 smoothPos; Quaternion smoothRot = Quaternion.identity; bool snapped;

        void Awake() { Instance = this; }

        // camera-relative movement basis in the current frame (flat yaw only)
        public Quaternion MoveBasis => Frame * Quaternion.Euler(0, Yaw, 0);
        public Vector3 Forward3D => transform.forward;

        void LateUpdate()
        {
            if (!Target) return;
            float dt = Time.deltaTime;
            ShowCockpit(Cockpit && CurrentMode == Mode.Ship);
            if (CurrentMode == Mode.OnFoot)
            {
                var look = GameInput.Look;
                Yaw += look.x * 2.2f; Pitch = Mathf.Clamp(Pitch - look.y * 2.2f, -70, 80);
                Distance = Mathf.Clamp(Distance - Input.mouseScrollDelta.y * .6f, 2f, 14f);
                var rot = Frame * Quaternion.Euler(Pitch, Yaw, 0);
                var pivot = Target.position + Frame * Vector3.up * 1.6f;
                transform.SetPositionAndRotation(pivot - rot * Vector3.forward * Distance + rot * Vector3.right * .45f, rot);
                snapped = false;
            }
            else if (Cockpit)
            {
                if (GameInput.Down(KeyCode.V)) Cockpit = false;
                var look = GameInput.Look;   // glance around a little; the view eases back to straight ahead
                fpYaw = Mathf.Clamp(fpYaw + look.x * .6f, -50, 50); fpPitch = Mathf.Clamp(fpPitch - look.y * .6f, -30, 30);
                fpYaw = Mathf.Lerp(fpYaw, 0, dt * 1.5f); fpPitch = Mathf.Lerp(fpPitch, 0, dt * 1.5f);
                transform.SetPositionAndRotation(Target.TransformPoint(EyeLocal), Target.rotation * Quaternion.Euler(fpPitch, 180 + fpYaw, 0));
                snapped = false;
            }
            else
            {
                if (GameInput.Down(KeyCode.V)) Cockpit = true;
                // ships fly toward -Z; sit above and behind. Only the rotation is smoothed, so the camera never falls behind at speed.
                if (!snapped) { smoothRot = Target.rotation; snapped = true; }
                smoothRot = Quaternion.Slerp(smoothRot, Target.rotation, 1 - Mathf.Exp(-dt * 5));
                smoothPos = Target.position + smoothRot * new Vector3(0, ShipLength * .32f, ShipLength * 1.05f);
                var camRot = smoothRot * Quaternion.Euler(8, 180, 0);
                transform.SetPositionAndRotation(smoothPos, camRot);
            }
        }

        void ShowCockpit(bool on)
        {
            if (on && !cockpitGo && !cockpitTried)
            {
                cockpitTried = true;
                var go = Starfall.Art.AiArt.Prop("MESHY_Cockpit", null, false);
                if (go)
                {
                    // measure it unrotated at the origin, then hang it on the camera with the eye at the pilot's seat:
                    // centred left-right, ~60% up, in the back third (the model faces +Z like the camera)
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var rs = go.GetComponentsInChildren<Renderer>();
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    // AutoTest cockpitdiag: the pilot of this model looks along its -Z (seat towards +Z, console towards -Z),
                    // so turn it 180° on the camera and put the eye just above the seat, ~65% up
                    var eye = new Vector3(b.center.x, b.min.y + b.size.y * .66f, b.max.z - b.size.z * .34f);
                    var turn = Quaternion.Euler(0, 180, 0);
                    go.transform.SetParent(transform, false);
                    go.transform.localRotation = turn; go.transform.localPosition = -(turn * eye);
                    foreach (var r in rs) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    go.name = "Cockpit (1ª pessoa)";
                    cockpitGo = go;
                }
            }
            if (cockpitGo && cockpitGo.activeSelf != on) cockpitGo.SetActive(on);
        }
    }
}

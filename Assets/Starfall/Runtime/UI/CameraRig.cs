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
        Vector3 smoothPos; Quaternion smoothRot = Quaternion.identity; bool snapped;

        void Awake() { Instance = this; }

        // camera-relative movement basis in the current frame (flat yaw only)
        public Quaternion MoveBasis => Frame * Quaternion.Euler(0, Yaw, 0);
        public Vector3 Forward3D => transform.forward;

        void LateUpdate()
        {
            if (!Target) return;
            float dt = Time.deltaTime;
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
            else
            {
                // ships fly toward -Z; sit above and behind. Only the rotation is smoothed, so the camera never falls behind at speed.
                if (!snapped) { smoothRot = Target.rotation; snapped = true; }
                smoothRot = Quaternion.Slerp(smoothRot, Target.rotation, 1 - Mathf.Exp(-dt * 5));
                smoothPos = Target.position + smoothRot * new Vector3(0, ShipLength * .32f, ShipLength * 1.05f);
                var camRot = smoothRot * Quaternion.Euler(8, 180, 0);
                transform.SetPositionAndRotation(smoothPos, camRot);
            }
        }
    }
}

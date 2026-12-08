// Keyboard and mouse through the classic Input Manager (works in a fresh project with no extra setup).
using UnityEngine;

namespace Starfall.UI
{
    public static class GameInput
    {
        public static bool Blocked;   // true while a menu has focus

        static float K(KeyCode k) => !Blocked && Input.GetKey(k) ? 1 : 0;
        public static bool Down(KeyCode k) => !Blocked && Input.GetKeyDown(k);

        // AutoTest can hold the movement keys for a while (walk/run animation and collision checks)
        public static Vector2 TestMove; public static float TestMoveUntil; public static bool TestSprint;
        public static float TestYaw;   // test runs: +1 = right arrow held while TestMoveUntil lasts
        public static float TestYawNow => Time.time < TestMoveUntil ? TestYaw : 0;
        public static Vector2 Move => Time.time < TestMoveUntil ? TestMove : new Vector2(K(KeyCode.D) - K(KeyCode.A), K(KeyCode.W) - K(KeyCode.S));
        public static float Vertical => K(KeyCode.Space) - K(KeyCode.LeftControl);
        public static float Roll => K(KeyCode.Q) - K(KeyCode.E);
        public static bool Sprint => K(KeyCode.LeftShift) > 0 || (TestSprint && Time.time < TestMoveUntil);
        public static bool Interact => Down(KeyCode.F);
        public static bool InteractHeld => K(KeyCode.F) > 0;
        public static bool BoardToggle => Down(KeyCode.B);
        public static bool Jump => Down(KeyCode.Space);
        public static bool FireDown => !Blocked && Cursor.lockState == CursorLockMode.Locked && Input.GetMouseButtonDown(0);
        public static Vector2 Look => Blocked || Cursor.lockState != CursorLockMode.Locked ? Vector2.zero : new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y"));
        public static float Arrows(KeyCode pos, KeyCode neg) => K(pos) - K(neg);
    }
}

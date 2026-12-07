// Keeps Windows from going to sleep while the Unity editor is open (the screen may still turn off).
// Uses SetThreadExecutionState, so nothing in the power plan changes and it stops when Unity closes.
using UnityEditor;
using UnityEngine;

namespace Starfall.EditorTools
{
    [InitializeOnLoad]
    static class KeepAwake
    {
#if UNITY_EDITOR_WIN
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern uint SetThreadExecutionState(uint flags);
        const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x00000001;
        static double next;

        static KeepAwake()
        {
            SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED);
            EditorApplication.update += () =>
            {
                // refresh every minute in case another thread of the editor cleared it
                if (EditorApplication.timeSinceStartup < next) return;
                next = EditorApplication.timeSinceStartup + 60;
                SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED);
            };
            Debug.Log("[Starfall] O PC não vai adormecer enquanto o Unity estiver aberto.");
        }
#endif
    }
}

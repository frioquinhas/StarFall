// Floating origin. Unity works in float, which loses precision far from (0,0,0), so the local scene is kept
// centred on the player: when they get far from the origin, every root object moves back by a whole number of
// sectors. Positions that travel over the network are sent as (sector, offset) pairs that are the same on every
// machine, and each machine turns them into its own local coordinates.
// Systems that keep world positions in plain fields (not transforms) must listen to Shifted and subtract delta.
using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Starfall.World
{
    public static class FloatingOrigin
    {
        public const float Sector = 4096f;
        /// <summary>Where this machine's local origin sits, in sectors of the shared world grid.</summary>
        public static Vector3Int OriginSector { get; private set; }
        /// <summary>Raised right after a rebase with the local shift (every local position moved by -delta).</summary>
        public static event Action<Vector3> Shifted;
        /// <summary>Rebase once the focus is further than this from the origin on any axis.</summary>
        public const float Threshold = Sector * .75f;

        public static void Encode(Vector3 local, out Vector3Int sector, out Vector3 offset)
        {
            var rel = new Vector3Int(Mathf.FloorToInt(local.x / Sector), Mathf.FloorToInt(local.y / Sector), Mathf.FloorToInt(local.z / Sector));
            sector = rel + OriginSector;
            offset = local - (Vector3)rel * Sector;
        }

        public static Vector3 Decode(Vector3Int sector, Vector3 offset) => (Vector3)(sector - OriginSector) * Sector + offset;

        /// <summary>Absolute position in metres as doubles (for distances that must not lose precision).</summary>
        public static Vector3d Absolute(Vector3 local) => new Vector3d(OriginSector.x * (double)Sector + local.x, OriginSector.y * (double)Sector + local.y, OriginSector.z * (double)Sector + local.z);

        public static void Reset() { OriginSector = Vector3Int.zero; }

        /// <summary>Move the local origin by whole sectors and shift every root object to match.</summary>
        public static void Rebase(Vector3Int by)
        {
            if (by == Vector3Int.zero) return;
            OriginSector += by;
            var delta = (Vector3)by * Sector;
            for (int i = 0; i < SceneManager.sceneCount; i++) ShiftRoots(SceneManager.GetSceneAt(i), delta);
            if (dontDestroyScene.IsValid()) ShiftRoots(dontDestroyScene, delta);
            Shifted?.Invoke(delta);
        }

        static Scene dontDestroyScene;
        /// <summary>Call once with any DontDestroyOnLoad object so its scene's roots move too.</summary>
        public static void Track(GameObject persistent) { dontDestroyScene = persistent.scene; }

        static readonly System.Collections.Generic.List<GameObject> roots = new();
        static void ShiftRoots(Scene scene, Vector3 delta)
        {
            if (!scene.isLoaded) return;
            roots.Clear(); scene.GetRootGameObjects(roots);
            foreach (var r in roots)
            {
                if (r.GetComponent<KeepPlace>() != null) continue;
                r.transform.position -= delta;
            }
        }
    }

    /// <summary>Marks a root object that must not move on rebase (managers, UI).</summary>
    public sealed class KeepPlace : MonoBehaviour { }

    public struct Vector3d
    {
        public double x, y, z;
        public Vector3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public double Distance(Vector3d o) { double dx = x - o.x, dy = y - o.y, dz = z - o.z; return Math.Sqrt(dx * dx + dy * dy + dz * dz); }
    }

    /// <summary>Watches the local player (or the camera) and rebases when they stray from the origin.</summary>
    public sealed class FloatingOriginDriver : MonoBehaviour
    {
        public Func<Vector3?> Focus;
        void LateUpdate()
        {
            var f = Focus?.Invoke(); if (f == null) return;
            var p = f.Value;
            if (Mathf.Abs(p.x) < FloatingOrigin.Threshold && Mathf.Abs(p.y) < FloatingOrigin.Threshold && Mathf.Abs(p.z) < FloatingOrigin.Threshold) return;
            FloatingOrigin.Rebase(new Vector3Int(Mathf.RoundToInt(p.x / FloatingOrigin.Sector), Mathf.RoundToInt(p.y / FloatingOrigin.Sector), Mathf.RoundToInt(p.z / FloatingOrigin.Sector)));
        }
    }
}

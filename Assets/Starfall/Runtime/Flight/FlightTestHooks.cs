// Extra camera targets for the editor AutoTest harness: nebula0.., dust0.. (cloud centres) and band/core
// (a point far along the galactic band or core seen from the home spawn, for sky shots).
using Starfall.World;
using UnityEngine;

namespace Starfall.Flight
{
    public static class FlightTestHooks
    {
        public static bool TryTarget(string name, out Vector3 pivot, out Quaternion frame)
        {
            pivot = Vector3.zero; frame = Quaternion.identity;
            var neb = Nebulae.Instance;
            if (neb != null && (name.StartsWith("nebula") || name.StartsWith("dust")) && int.TryParse(name.TrimStart("nebuladust".ToCharArray()), out int k))
            {
                bool dust = name.StartsWith("dust"); int seen = 0;
                foreach (var c in neb.Clouds)
                {
                    if (c.Dust != dust) continue;
                    if (seen++ == k) { pivot = c.Center; frame = c.Rotation; return true; }
                }
                return false;
            }
            if (name == "fx-boost" || name == "fx-cruise" || name == "fx-jump")
            {
                // open space well above the home ships, looking along +Z (the direction of the fake flight)
                var Uh = Universe.Instance;
                pivot = Uh != null && Uh.Ready ? Uh.HomeSpawn(0) + Vector3.up * 3000f : Vector3.zero;
                if (neb != null) neb.FogOff();   // the test camera jumps here straight out of a cloud
                FlightFx.DebugFly(Vector3.forward * (name == "fx-boost" ? 700f : name == "fx-cruise" ? 30000f : 200000f), name == "fx-jump");
                return true;
            }
            var U = Universe.Instance;
            if (U != null && U.Ready && U.Star != null && name == "starnear")
            {
                // just outside the photosphere (1.4 radii), looking at it along +Z: use yaw/pitch ~0 and distance 1
                pivot = U.Star.Center - Vector3.forward * U.Star.Radius * 1.4f;
                return true;
            }
            if (U != null && U.Ready && (name == "core" || name == "band"))
            {
                var d = name == "core" ? SkyPainter.GalacticCore(U.Sys) : Vector3.Cross(U.Sys.NebulaBand, SkyPainter.GalacticCore(U.Sys));
                pivot = U.HomeSpawn(0) + Vector3.up * 400f + d * 1e5f;   // camera ends up well above the masts
                frame = Quaternion.LookRotation(d);
                return true;
            }
            return false;
        }
    }
}

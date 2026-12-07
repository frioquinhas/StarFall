// Runtime side of an art ship model: fixes scale and bow direction from the Bow/Stern markers, exposes the
// gameplay markers (Helm, Board, Mast_n, Cannon_Pn/Sn/Bn, Davit_n, Engine_n, Sail_n) in ship-local metres and
// animates the solar sails (they brighten with starlight and pulse while the engine draws power).
using System.Collections.Generic;
using UnityEngine;

namespace Starfall.Art
{
    public sealed class ShipArt : MonoBehaviour
    {
        public const float DesignLength = 14f;
        public Transform Model;
        public float MetresPerUnit = 2.5f;
        public readonly Dictionary<string, Transform> Markers = new();
        public readonly List<Renderer> SailRenderers = new();
        readonly List<Material> sailMats = new();
        Color baseEmission;
        float glow = 1f, pulse;

        /// <summary>0 = dark (far from stars), 1 = normal, 2 = soaking up a lot of light.</summary>
        public float Starlight = 1f;
        /// <summary>0..1 how hard the engine is pulling (pulses run down the veins faster).</summary>
        public float Throttle;

        public void Init(Transform model, float metresPerUnit)
        {
            Model = model; MetresPerUnit = metresPerUnit;
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) Markers[t.name] = t;
            // the FBX should arrive in design units with the bow at -Z; correct it if an import setting differs
            if (Markers.TryGetValue("Bow", out var bow) && Markers.TryGetValue("Stern", out var stern))
            {
                Vector3 b = transform.InverseTransformPoint(bow.position), s = transform.InverseTransformPoint(stern.position);
                float len = (b - s).magnitude;
                if (len > 1e-4f) model.localScale *= DesignLength / len;
                b = transform.InverseTransformPoint(bow.position); s = transform.InverseTransformPoint(stern.position);
                if (b.z > s.z) model.localRotation = Quaternion.Euler(0, 180, 0) * model.localRotation;
            }
            transform.localScale = Vector3.one * metresPerUnit;
        }

        public void CollectRenderers()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.name.StartsWith("SFA_SolarSail"))
                    {
                        SailRenderers.Add(r);
                        // per-ship instance so each ship glows on its own
                        var mats = r.materials;
                        for (int i = 0; i < mats.Length; i++)
                            if (mats[i].name.StartsWith("SFA_SolarSail")) { sailMats.Add(mats[i]); baseEmission = mats[i].GetColor("_EmissiveColor"); }
                        break;
                    }
        }

        /// <summary>Marker position in the local space of the given transform (usually the ship root), in metres.</summary>
        public bool TryMarker(string name, Transform space, out Vector3 pos, out Vector3 forward)
        {
            pos = forward = Vector3.zero;
            if (!Markers.TryGetValue(name, out var t)) return false;
            pos = space.InverseTransformPoint(t.position);
            forward = space.InverseTransformDirection(t.forward);
            return true;
        }

        public List<Transform> MarkersWithPrefix(string prefix)
        {
            var list = new List<Transform>();
            foreach (var kv in Markers) if (kv.Key.StartsWith(prefix)) list.Add(kv.Value);
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list;
        }

        void Update()
        {
            if (sailMats.Count == 0) return;
            pulse += Time.deltaTime * (.6f + Throttle * 2.4f);
            float target = Mathf.Clamp(Starlight, 0, 2) * (.85f + .15f * Mathf.Sin(pulse * 2f)) + Throttle * .35f;
            glow = Mathf.Lerp(glow, target, Time.deltaTime * 3f);
            var c = baseEmission * glow;
            foreach (var m in sailMats) m.SetColor("_EmissiveColor", c);
        }
    }
}

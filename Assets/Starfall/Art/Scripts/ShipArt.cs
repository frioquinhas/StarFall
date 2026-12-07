// Runtime side of an art ship model: fixes scale and bow direction from the Bow/Stern markers, exposes the
// gameplay markers (Helm, Board, Mast_n, Cannon_Pn/Sn/Bn, Davit_n, Engine_n, Sail_n) in ship-local metres and
// animates the solar sails (they brighten with starlight and pulse while the engine draws power).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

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
            AddLights();
        }

        public readonly List<Light> Lights = new();

        // Warm lantern pools on deck plus one soft, specular-free fill over the ship, so the hull and deck read
        // like the film (amber lamplight, never pitch-black shadows) under the game's EV 0 space lighting.
        // Kept dim on purpose: Pedro found strong lights blinding.
        void AddLights()
        {
            float k = MetresPerUnit / 2.5f;                       // 1 for a corvette-sized ship
            Vector3 up = transform.up;
            foreach (var m in MarkersWithPrefix("Mast_"))
                Lamp("DeckLamp_" + m.name, m.position + up * 2.2f * k, new Color(1f, .7f, .42f), 220f * k * k, 12f * k, false);
            if (Markers.TryGetValue("Helm", out var helm))
                Lamp("HelmLamp", helm.position + up * 2.6f * k, new Color(1f, .68f, .38f), 180f * k * k, 10f * k, false);
            if (Markers.TryGetValue("Stern", out var stern))
                Lamp("SternLamp", stern.position + up * 1.5f * k, new Color(1f, .62f, .32f), 220f * k * k, 9f * k, false);
            // fill: high over mid-ship, lights deck, sails and hull sides softly, no highlights
            if (Markers.TryGetValue("Bow", out var bow) && Markers.TryGetValue("Stern", out var st))
            {
                var mid = (bow.position + st.position) * .5f + up * 14f * k;
                var f = Lamp("ShipFill", mid, new Color(.85f, .72f, .62f), 2600f * k * k, 48f * k, false);
                var hd = f.GetComponent<HDAdditionalLightData>(); if (hd) hd.affectSpecular = false;
            }
        }

        Light Lamp(string name, Vector3 worldPos, Color c, float lumen, float range, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = worldPos;
            var l = go.AddComponent<Light>();
            if (!go.GetComponent<HDAdditionalLightData>()) go.AddComponent<HDAdditionalLightData>();
            l.type = LightType.Point; l.color = c;
            l.intensity = lumen;                               // HDRP point lights are in lumen
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            Lights.Add(l);
            return l;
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

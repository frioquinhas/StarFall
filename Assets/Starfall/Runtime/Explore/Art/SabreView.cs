// The pirate's cutlass: drawn only for the swing. The art thread's Blender sabre when present, otherwise a
// curved steel blade with a brass basket hilt. A faint additive arc follows the edge so the cut reads at speed.
using UnityEngine;

namespace Starfall.Explore
{
    public sealed class SabreView
    {
        public const float SwingTime = .32f;
        Transform holder, blade, trail; Material trailMat; float swingT = -1, linger; bool flip;

        public static SabreView Attach(Transform owner)
        {
            var v = new SabreView();
            v.holder = new GameObject("Sabre").transform; v.holder.SetParent(owner, false);
            v.holder.localPosition = new Vector3(.3f, 1.25f, .2f);
            GameObject lib = null;
            var art = ExploreArt.Prefab("Sabre");
            if (art) lib = Object.Instantiate(art, v.holder);
            else try { lib = Starfall.Art.ArtLibrary.Weapon("Sabre", v.holder); } catch (System.Exception e) { Debug.LogException(e); }
            if (lib)
            {
                v.blade = lib.transform;
                var grip = FindDeep(lib.transform, "Grip"); var tip = FindDeep(lib.transform, "Tip");
                if (grip && tip)
                {
                    // blade along +Z whatever axis the Blender export used
                    var blade = v.holder.InverseTransformDirection(tip.position - grip.position);
                    if (blade.sqrMagnitude > 1e-6f) lib.transform.localRotation = Quaternion.FromToRotation(blade.normalized, Vector3.forward) * lib.transform.localRotation;
                }
                if (grip) lib.transform.localPosition += v.holder.InverseTransformPoint(lib.transform.position) - v.holder.InverseTransformPoint(grip.position);
            }
            else v.blade = BuildBlade(v.holder);
            v.trailMat = new Material(ExploreArt.Additive(new Color(.75f, .85f, 1f) * .6f));
            v.trail = ExploreArt.Part(v.holder, ExploreArt.Arc(Mathf.PI * .8f), v.trailMat, Vector3.zero, Quaternion.identity, new Vector3(.9f, .02f, .9f), false);
            v.holder.gameObject.SetActive(false);
            return v;
        }

        static Transform BuildBlade(Transform parent)
        {
            var root = new GameObject("Cutelo").transform; root.SetParent(parent, false);
            var steel = ExploreArt.Metal(new Color(.82f, .84f, .88f), .02f); var brass = ExploreArt.Brass(); var wood = ExploreArt.Plain(new Color(.25f, .14f, .08f), .4f);
            ExploreArt.Part(root, ExploreArt.Cyl(), wood, new Vector3(0, 0, 0), Quaternion.Euler(90, 0, 0), new Vector3(.032f, .1f, .032f), false);          // grip
            ExploreArt.Part(root, ExploreArt.Shell(0), brass, new Vector3(0, -.01f, .09f), Quaternion.Euler(0, 0, 0), new Vector3(.11f, .09f, .06f), false);  // basket guard
            ExploreArt.Part(root, ExploreArt.Sphere(), brass, new Vector3(0, 0, -.11f), Quaternion.identity, Vector3.one * .04f, false);                       // pommel
            // the blade: a few tapering segments bending gently backwards
            Vector3 p = new Vector3(0, 0, .12f); float bend = 0;
            for (int i = 0; i < 6; i++)
            {
                float len = .13f, w = Mathf.Lerp(.038f, .018f, i / 5f);
                var rot = Quaternion.Euler(-bend, 0, 0);
                var dir = rot * Vector3.forward;
                ExploreArt.Part(root, ExploreArt.Box(), steel, p + dir * len * .5f, rot, new Vector3(.006f, w, len * 1.02f), false);
                p += dir * len; bend += 3.2f;
            }
            return root;
        }

        public bool Swinging => swingT >= 0;

        public void Swing() { swingT = 0; linger = .5f; flip = !flip; holder.gameObject.SetActive(true); }

        public void Tick()
        {
            if (!holder || !holder.gameObject.activeSelf) return;
            float dt = Time.deltaTime;
            if (swingT >= 0)
            {
                swingT += dt / SwingTime;
                // a fast diagonal cut, ease-out; alternate forehand and backhand
                float k = 1 - Mathf.Pow(1 - Mathf.Clamp01(swingT), 3);
                float yaw = flip ? Mathf.Lerp(-80, 85, k) : Mathf.Lerp(85, -80, k);
                holder.localRotation = Quaternion.Euler(Mathf.Lerp(-25, 30, k), yaw, flip ? -35 : 35);
                trail.localScale = new Vector3(.95f, .02f, .95f);
                trailMat.SetColor("_UnlitColor", new Color(.75f, .85f, 1f) * (1 - k) * .8f);
                if (swingT >= 1) swingT = -1;
            }
            else
            {
                trail.localScale = Vector3.zero;
                linger -= dt;
                holder.localRotation = Quaternion.Slerp(holder.localRotation, Quaternion.Euler(40, 0, 0), 1 - Mathf.Exp(-dt * 10));
                if (linger <= 0) holder.gameObject.SetActive(false);
            }
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var f = FindDeep(t.GetChild(i), name); if (f) return f; }
            return null;
        }

        public void Dispose() { if (holder) Object.Destroy(holder.gameObject); }
    }
}

// AI-generated models (TRELLIS.2 on the local PC, converted by Tools/Blender/art/import_ai_glb.py).
// Each lives in Resources/StarfallArt/Props/<id>/ as <id>.fbx + <id>_A (albedo) + <id>_M (HDRP mask), and its
// FBX material is named "AI_<id>"; ArtLibrary.Get hands such slots to Material() below.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.Art
{
    public static class AiArt
    {
        static readonly Dictionary<string, Material> mats = new();
        /// <summary>Strength of the albedo self-light (HDR, same scale as Mats.SetEmissive).</summary>
        public static float SelfLight = .45f;   // screen-relative (exposure weight 0): bright skies set a dark exposure, the references light ships warm

        public static Material Material(string id)
        {
            if (mats.TryGetValue(id, out var cached) && cached) return cached;
            string dir = ArtLibrary.Root + "Props/" + id + "/" + id;
            var a = Resources.Load<Texture2D>(dir + "_A");
            if (a == null) return null;
            var m = Mats.Lit(Color.white, 1f, 1f, a);
            var mk = Resources.Load<Texture2D>(dir + "_M");
            if (mk)
            {
                m.SetTexture("_MaskMap", mk);
                m.SetFloat("_MetallicRemapMin", 0); m.SetFloat("_MetallicRemapMax", 1);
                m.SetFloat("_SmoothnessRemapMin", 0); m.SetFloat("_SmoothnessRemapMax", 1);
                m.SetFloat("_AORemapMin", 0); m.SetFloat("_AORemapMax", 1);
            }
            var n = Resources.Load<Texture2D>(dir + "_N");   // Meshy models ship a real normal map
            if (n) { m.SetTexture("_NormalMap", n); m.SetFloat("_NormalScale", 1f); m.EnableKeyword("_NORMALMAP"); m.EnableKeyword("_NORMALMAP_TANGENT_SPACE"); }
            bool meshy = id.StartsWith("MESHY_");   // proper PBR, lit albedo: needs much less self-light than TRELLIS
            var e = Resources.Load<Texture2D>(dir + "_E");   // engines, lamps, windows
            // TRELLIS albedo is de-lit and dark, and space has little ambient light, so the side away from the sun
            // went black. A faint self-light from the albedo keeps the painted look (the concept art never goes black).
            if (e) Mats.SetEmissive(m, Color.white * 2.5f, e);
            else Mats.SetEmissive(m, new Color(1f, .9f, .8f) * (meshy ? SelfLight * .75f : SelfLight), a);
            if (!e) m.SetFloat("_EmissiveExposureWeight", 0f);   // keep the self-light visible whatever the sky does to exposure
            HDMaterial.ValidateMaterial(m);
            m.name = "AI_" + id;
            mats[id] = m;
            return m;
        }

        /// <summary>Glowing exhausts at the stern (local -Z end of the bounds): TRELLIS does not bake emission, so
        /// the engines of the concept art are added here. nozzles: (x, y) in fractions of the half width / height.</summary>
        public static void AddEngineGlow(GameObject go, Color hdr, params Vector2[] nozzles)
        {
            var rs = go.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) return;
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            var t = go.transform;
            var c = t.InverseTransformPoint(b.center); var e = t.InverseTransformVector(b.extents);
            e = new Vector3(Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z));
            if (nozzles == null || nozzles.Length == 0) nozzles = new[] { new Vector2(-.3f, 0), new Vector2(.3f, 0) };
            glowMat ??= Mats.Glow(hdr);
            float size = Mathf.Min(e.x, e.y) * .3f;
            foreach (var n in nozzles)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(s.GetComponent<Collider>());
                s.name = "Motor (brilho)";
                s.transform.SetParent(t, false);
                s.transform.localPosition = new Vector3(c.x + n.x * e.x, c.y + n.y * e.y, c.z - e.z * .96f);
                s.transform.localScale = new Vector3(size, size, size * .5f);
                var mr = s.GetComponent<MeshRenderer>(); mr.sharedMaterial = glowMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var lg = new GameObject("Motor (luz)"); lg.transform.SetParent(t, false);
            lg.transform.localPosition = new Vector3(c.x, c.y, c.z - e.z * 1.1f);
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = hdr / Mathf.Max(hdr.maxColorComponent, 1e-3f);
            l.range = e.z * 1.5f; l.intensity = 2500f;
        }
        static Material glowMat;

        /// <summary>Spawns an AI model as a prop with its PBR material, inside a holder object, so callers can move
        /// and turn the holder freely (a one-mesh FBX carries its axis conversion on its own root). Null if missing.
        /// Ships face the holder's +Z, with +Y up.</summary>
        public static GameObject Prop(string id, Transform parent, bool collider = true, bool vehicle = false)
        {
            if (ArtLibrary.Model("Props/" + id + "/" + id) == null) return null;
            var holder = new GameObject(id);
            holder.transform.SetParent(parent, false);
            var go = ArtLibrary.Prop(id, holder.transform, collider);
            ArtLibrary.ApplyMaterials(go, Gen.Faction.Livre);
            if (vehicle) FaceForward(holder.transform, go.transform);
            // Meshy models face glTF +Z, which lands on the holder's -Z after the FBX round trip: turn them to +Z
            else if (id.StartsWith("MESHY_")) go.transform.RotateAround(holder.transform.position, holder.transform.up, 180f);
            Play(go, id, "Idle");
            return holder;
        }

        /// <summary>Loops a clip of a rigged Meshy character (clips Idle, Walk, Run live in its FBX). No-op for statics.</summary>
        public static void Play(GameObject model, string id, string clip)
        {
            var an = model.GetComponentInChildren<Animator>(); if (!an) return;
            AnimationClip pick = null;
            foreach (var c in Resources.LoadAll<AnimationClip>(ArtLibrary.Root + "Props/" + id + "/" + id))
                if (!c.name.StartsWith("__preview") && c.name.Contains(clip)) { pick = c; break; }
            if (!pick) return;
            an.applyRootMotion = false;
            var g = UnityEngine.Playables.PlayableGraph.Create(id);
            g.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.GameTime);
            var output = UnityEngine.Animations.AnimationPlayableOutput.Create(g, clip, an);
            var cp = UnityEngine.Animations.AnimationClipPlayable.Create(g, pick);
            output.SetSourcePlayable(cp);
            // a random start so a crowd does not breathe in unison
            UnityEngine.Playables.PlayableExtensions.SetTime(cp, Random.value * pick.length);
            g.Play();
        }

        /// <summary>Turns the model so its thinner end (the bow; engines make the stern bulky) points along +Z.</summary>
        static void FaceForward(Transform holder, Transform model)
        {
            var mf = model.GetComponentInChildren<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) return;
            var v = mf.sharedMesh.vertices; if (v.Length < 10) return;
            var toHolder = holder.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            float lo = float.MaxValue, hi = float.MinValue;
            var p = new Vector3[v.Length];
            for (int i = 0; i < v.Length; i++) { p[i] = toHolder.MultiplyPoint3x4(v[i]); lo = Mathf.Min(lo, p[i].z); hi = Mathf.Max(hi, p[i].z); }
            float band = (hi - lo) * .15f;
            Bounds? front = null, back = null;
            foreach (var q in p)
            {
                if (q.z > hi - band) { if (front is Bounds f) { f.Encapsulate(q); front = f; } else front = new Bounds(q, Vector3.zero); }
                else if (q.z < lo + band) { if (back is Bounds b) { b.Encapsulate(q); back = b; } else back = new Bounds(q, Vector3.zero); }
            }
            float Girth(Bounds? b) => b is Bounds x ? x.size.x * x.size.y : 0;
            if (Girth(front) > Girth(back)) model.RotateAround(holder.position, holder.up, 180f);
        }
    }
}

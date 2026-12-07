// STARFALL art loader. Models are made in Blender by Tools/Blender/art/*.py and live in
// Assets/Starfall/Art/Resources/StarfallArt. Every call returns null when a model is missing so callers keep
// their procedural fallback. Materials are rebuilt here as HDRP/Lit from the slot names (SFA_*) of the FBX.
using System.Collections.Generic;
using Starfall.Gen;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.Art
{
    public static class ArtLibrary
    {
        public const string Root = "StarfallArt/";
        static readonly Dictionary<string, GameObject> models = new();
        static readonly Dictionary<string, Material> mats = new();
        static readonly Dictionary<string, Texture2D> texs = new();

        // faction paint: (painted band, sail tint, hull wood tint)
        static readonly Dictionary<Faction, (Color paint, Color sail, Color wood)> Paint = new()
        {
            { Faction.Livre, (Hex(0x2b6f8a), Hex(0xfff0d8), Color.white) },
            { Faction.Coroa, (Hex(0x2a4a9a), Hex(0xf2f4ff), Hex(0xf2e6dc)) },
            { Faction.Companhia, (Hex(0xb03a2e), Hex(0xfff2dc), Hex(0xf6e2cc)) },
            { Faction.Irmandade, (Hex(0x6a1f2a), Hex(0x8a6a7a), Hex(0x9a7a6a)) },
        };
        static Color Hex(uint h) => Colors.Hex(h);

        // ------------------------------------------------------------------ models
        public static GameObject Model(string path)
        {
            if (!models.TryGetValue(path, out var go) || !go) { go = Resources.Load<GameObject>(Root + path); models[path] = go; }
            return go;
        }

        public static string ShipModelName(ShipClass cls)
        {
            string n = cls.ToString();
            if (Model("Ships/" + n) != null) return n;
            return cls switch { ShipClass.Bote => "Bote", ShipClass.Chalupa => "Chalupa", _ => "Galeao" };
        }

        /// <summary>Full ship model in metres, bow at -Z, pivot at design origin x scale. Null if missing.</summary>
        public static ShipArt Ship(ShipClass cls, Faction faction, Transform parent, float metresPerUnit)
        {
            var asset = Model("Ships/" + ShipModelName(cls));
            if (asset == null) return null;
            var holder = new GameObject("Modelo (arte)");
            holder.transform.SetParent(parent, false);
            var inst = Object.Instantiate(asset, holder.transform, false);
            inst.name = asset.name;
            var art = holder.AddComponent<ShipArt>();
            art.Init(inst.transform, metresPerUnit);
            ApplyMaterials(inst, faction);
            // distant LOD: a decimated copy with the same transform; LODGroup swaps them by screen size
            var lodAsset = Model("Ships/" + ShipModelName(cls) + "_LOD1");
            if (lodAsset != null)
            {
                var lod = Object.Instantiate(lodAsset, holder.transform, false);
                lod.name = lodAsset.name;
                lod.transform.localPosition = inst.transform.localPosition;
                lod.transform.localRotation = inst.transform.localRotation;
                lod.transform.localScale = inst.transform.localScale;
                ApplyMaterials(lod, faction);
                var group = holder.AddComponent<LODGroup>();
                group.SetLODs(new[]
                {
                    new LOD(.12f, inst.GetComponentsInChildren<Renderer>()),
                    new LOD(.004f, lod.GetComponentsInChildren<Renderer>()),
                });
                group.RecalculateBounds();
            }
            art.CollectRenderers();
            return art;
        }

        public static GameObject Cannon(Transform parent) => Spawn("Weapons/Canhao", parent, Faction.Livre);
        public static GameObject Weapon(string name, Transform parent) => Spawn("Weapons/" + name, parent, Faction.Livre);
        public static GameObject Port(string piece, Transform parent) => Spawn("Port/" + piece, parent, Faction.Livre);

        /// <summary>CC0 Poly Haven prop (Resources/StarfallArt/Props/id/id), keeps its own PBR materials.
        /// Gets a BoxCollider around its renderers so players don't walk through it.</summary>
        public static GameObject Prop(string id, Transform parent, bool collider = true)
        {
            var asset = Model("Props/" + id + "/" + id);
            if (asset == null) return null;
            var go = Object.Instantiate(asset, parent, false);
            go.name = id;
            if (collider)
            {
                var rs = go.GetComponentsInChildren<Renderer>();
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = go.transform.InverseTransformPoint(b.center);
                    var sz = go.transform.InverseTransformVector(b.size);
                    bc.size = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
                }
            }
            return go;
        }

        /// <summary>Animated character: "Pirata", "Tripulante", "Mercador", "Guarda", "Taberneiro", "Pirata_F"...</summary>
        public static CharacterArt Character(string kind, Transform parent)
        {
            var go = Spawn("Characters/" + kind, parent, Faction.Livre);
            if (go == null) return null;
            // the Quaternius rig faces -Z after import; turn it so the character looks along the parent's +Z (Unity forward)
            go.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var ca = go.AddComponent<CharacterArt>();
            ca.Init();
            return ca;
        }

        static GameObject Spawn(string path, Transform parent, Faction f)
        {
            var asset = Model(path);
            if (asset == null) return null;
            var go = Object.Instantiate(asset, parent, false);
            go.name = asset.name;
            ApplyMaterials(go, f);
            return go;
        }

        // ------------------------------------------------------------------ materials
        static Texture2D Tex(string name)
        {
            if (!texs.TryGetValue(name, out var t) || !t) { t = Resources.Load<Texture2D>(Root + "Textures/" + name); texs[name] = t; }
            return t;
        }

        public static void ApplyMaterials(GameObject go, Faction f)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var shared = r.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    string n = shared[i].name;
                    int cut = n.IndexOf(' '); if (cut > 0) n = n.Substring(0, cut);
                    int dot = n.IndexOf('.'); if (dot > 0) n = n.Substring(0, dot);
                    var m = Get(n, f, shared[i]);
                    if (m != null) shared[i] = m;
                }
                r.sharedMaterials = shared;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
        }

        public static Material Get(string slot, Faction f, Material original = null)
        {
            string key = slot + "/" + (int)f;
            // Unity-null check: runtime materials can be destroyed (scene/play-mode teardown) while the cache keeps the reference
            if (mats.TryGetValue(key, out var cached) && cached) return cached;
            var p = Paint[f];
            Material m = slot switch
            {
                "SFA_HullWood" => Textured("SFA_HullWood", p.wood, .3f, 0),
                "SFA_Deck" => Textured("SFA_Deck", Color.white, .2f, 0),
                "SFA_DarkWood" => Textured("SFA_DarkWood", Color.white, .35f, 0),
                "SFA_Spar" => Textured("SFA_Spar", Color.white, .3f, 0),
                "SFA_Paint" => Textured("SFA_Paint", p.paint, .5f, 0),
                "SFA_Brass" => Textured("SFA_Brass", Color.white, .7f, 1),
                "SFA_Iron" => Textured("SFA_Iron", Color.white, .5f, .9f),
                "SFA_Rope" => Textured("SFA_Rope", Color.white, .1f, 0),
                "SFA_Leather" => Textured("SFA_Leather", Color.white, .35f, 0),
                "SFA_Rock" => Textured("SFA_Rock", Color.white, .1f, 0),
                "SFA_SolarSail" => Sail(p.sail, f == Faction.Irmandade ? .6f : 1f),
                "SFA_FinSail" => Sail(p.sail * new Color(.5f, .4f, .34f), .5f),
                "SFA_Glass" => Emissive(new Color(.12f, .07f, .03f), new Color(1f, .6f, .26f) * .55f),
                "SFA_Lantern" => Emissive(new Color(1f, .85f, .55f), new Color(1f, .78f, .45f) * 1.3f),
                "SFA_EngineCore" => Emissive(new Color(.3f, .6f, 1f), new Color(.45f, .75f, 1f) * 1.0f),
                "SFA_Caulk" => Mats.Lit(new Color(.05f, .035f, .025f), .1f),
                "SFA_Cloth" => Mats.Lit(original ? original.color : new Color(.5f, .1f, .08f), .15f),
                _ => null,
            };
            if (m == null && original != null && slot.StartsWith("SFC_")) m = CharacterMat(slot, original);
            if (m == null && slot.StartsWith("AI_")) m = AiArt.Material(slot.Substring(3));   // AI-generated models
            if (m != null) m.name = key;
            mats[key] = m;
            return m;
        }

        static Material Textured(string stem, Color tint, float smooth, float metal)
        {
            var a = Tex(stem + "_A");
            var m = Mats.Lit(tint, smooth, metal, a);
            var n = Tex(stem + "_N");
            if (n) { m.SetTexture("_NormalMap", n); m.SetFloat("_NormalScale", 1f); }
            var mk = Tex(stem + "_M");
            if (mk)
            {
                m.SetTexture("_MaskMap", mk);
                m.SetFloat("_MetallicRemapMin", 0); m.SetFloat("_MetallicRemapMax", metal > 0 ? 1 : 0);
                m.SetFloat("_SmoothnessRemapMin", 0); m.SetFloat("_SmoothnessRemapMax", 1);
                m.SetFloat("_AORemapMin", 0); m.SetFloat("_AORemapMax", 1);
            }
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static Material Emissive(Color baseCol, Color hdr)
        {
            var m = Mats.Lit(baseCol, .6f);
            Mats.SetEmissive(m, hdr);
            return m;
        }

        /// <summary>Solar sails: woven canvas with thin-film cells and golden veins that glow (ShipArt animates the glow).</summary>
        static Material Sail(Color tint, float glow)
        {
            var m = Textured("SFA_SolarSail", tint, .25f, 0);
            m.SetFloat("_DoubleSidedEnable", 1);
            m.SetFloat("_DoubleSidedNormalMode", 1);   // mirror
            var e = Tex("SFA_SolarSail_E");
            Mats.SetEmissive(m, new Color(1f, .72f, .38f) * (.35f * glow), e);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        static Material CharacterMat(string slot, Material original)
        {
            // character slots keep their imported albedo texture (Quaternius atlases), rebuilt as HDRP/Lit
            // albedo baked by build_characters.py to Textures/Characters/<slot>_A (independent of FBX-embedded images)
            Texture tex = Tex("Characters/" + slot + "_A");
            var col = Color.white;
            if (tex == null)
            {
                tex = original.HasProperty("_BaseColorMap") ? original.GetTexture("_BaseColorMap") : original.mainTexture;
                col = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor") : original.color;
            }
            float smooth = slot.Contains("Metal") || slot.Contains("Brass") ? .65f : slot.Contains("Leather") ? .35f : slot.Contains("Skin") ? .4f : .2f;
            float metal = slot.Contains("Metal") || slot.Contains("Brass") ? 1 : 0;
            var m = Mats.Lit(col, smooth, metal, tex);
            if (slot.Contains("Glow")) Mats.SetEmissive(m, new Color(.5f, .8f, 1f) * 1.5f);
            return m;
        }

        public static Material SailMaterial(Faction f) => Get("SFA_SolarSail", f);
    }
}

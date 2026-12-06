// Material factory for HDRP. Uses templates in Resources (made by Starfall > Preparar projeto) so the
// shader variants are kept in builds, and falls back to creating materials from the shader in the editor.
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall
{
    public static class Mats
    {
        public const string TemplatePath = "Starfall/Materials/";
        static Material litT, litTransT, unlitAddT;

        static Material Template(ref Material cache, string name, System.Func<Material> make)
        {
            if (cache) return cache;
            cache = Resources.Load<Material>(TemplatePath + name);
            if (!cache) { cache = make(); Debug.LogWarning($"[Starfall] Falta o material {name} em Resources. Usa o menu Starfall > Preparar projeto antes de fazer uma build."); }
            return cache;
        }

        public static Material MakeLitTemplate(bool transparent)
        {
            var m = new Material(Shader.Find("HDRP/Lit"));
            if (transparent) { HDMaterial.SetSurfaceType(m, true); m.SetFloat("_BlendMode", 0); }
            HDMaterial.ValidateMaterial(m);
            return m;
        }
        public static Material MakeUnlitAdditiveTemplate()
        {
            var m = new Material(Shader.Find("HDRP/Unlit"));
            HDMaterial.SetSurfaceType(m, true);
            m.SetFloat("_BlendMode", 1); // 0 alpha, 1 additive, 4 premultiplied
            m.SetFloat("_DoubleSidedEnable", 1);
            m.SetFloat("_ZWrite", 0);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        public static Material Lit(Color color, float smoothness = .3f, float metallic = 0f, Texture albedo = null)
        {
            var m = new Material(Template(ref litT, "LitOpaque", () => MakeLitTemplate(false)));
            m.SetColor("_BaseColor", color);
            if (albedo) m.SetTexture("_BaseColorMap", albedo);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        public static Material LitTransparent(Color color, Texture albedo = null, float smoothness = .2f)
        {
            var m = new Material(Template(ref litTransT, "LitTransparent", () => MakeLitTemplate(true)));
            m.SetColor("_BaseColor", color);
            if (albedo) m.SetTexture("_BaseColorMap", albedo);
            m.SetFloat("_Smoothness", smoothness);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        public static void SetEmissive(Material m, Color hdr, Texture map = null)
        {
            if (map) m.SetTexture("_EmissiveColorMap", map);
            m.SetColor("_EmissiveColor", hdr);
            m.SetColor("_EmissiveColorLDR", new Color(Mathf.Min(1, hdr.r), Mathf.Min(1, hdr.g), Mathf.Min(1, hdr.b)));
            m.SetFloat("_UseEmissiveIntensity", 0);
            HDMaterial.ValidateMaterial(m);
        }

        public static void SetMask(Material m, Texture mask) { m.SetTexture("_MaskMap", mask); m.SetFloat("_SmoothnessRemapMin", 0); m.SetFloat("_SmoothnessRemapMax", 1); HDMaterial.ValidateMaterial(m); }

        // glowing, additive, unlit: flames, coronas, sparks
        public static Material Glow(Color hdr, Texture tex = null)
        {
            var m = new Material(Template(ref unlitAddT, "UnlitAdditive", MakeUnlitAdditiveTemplate));
            m.SetColor("_UnlitColor", hdr);
            if (tex) m.SetTexture("_UnlitColorMap", tex);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        public static Material Atmosphere(Color c, float intensity)
        {
            var sh = Shader.Find("Starfall/Atmosphere");
            if (sh == null || !sh.isSupported) return null;
            var m = new Material(sh); m.SetColor("_Color", c); m.SetFloat("_Intensity", intensity);
            m.renderQueue = 3000;
            return m;
        }
    }
}

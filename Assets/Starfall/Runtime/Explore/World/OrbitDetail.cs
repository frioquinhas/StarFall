// Planet surface detail seen from orbit: tileable land-texture detail maps (Resources/Starfall/Planets/DetalheOrbita0..2,
// made from Pedro's maps) on the planet's base sphere (equirect UV0, ~30 km per tile, land only via the mask map),
// and on the terrain chunks while the camera is high up (swapped back to the metre-scale ground detail below ~2.5 km).
// Clients only; boots itself.
using System.Collections.Generic;
using Starfall.Gen;
using Starfall.World;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.Explore
{
    public sealed class OrbitDetail : MonoBehaviour
    {
        const float TileMetres = 30000f, SwapAltitude = 2500f;
        readonly HashSet<Material> baseDone = new();
        readonly Dictionary<Material, (Texture tex, Vector2 scale, float albedo, float normal)> groundDetail = new();
        readonly Dictionary<Material, bool> orbitMode = new();
        static Texture2D[] maps;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var go = new GameObject("Detalhe orbital"); DontDestroyOnLoad(go); go.AddComponent<OrbitDetail>();
        }

        static Texture2D MapFor(PlanetType t)
        {
            maps ??= new[] { Resources.Load<Texture2D>("Starfall/Planets/DetalheOrbita0"), Resources.Load<Texture2D>("Starfall/Planets/DetalheOrbita1"), Resources.Load<Texture2D>("Starfall/Planets/DetalheOrbita2") };
            int i = t switch { PlanetType.Desertico or PlanetType.Vulcanico => 0, PlanetType.Gelado or PlanetType.Rochoso => 1, _ => 2 };
            return maps[i] != null ? maps[i] : maps[0];
        }

        void LateUpdate()
        {
            var U = Universe.Instance; var cam = Camera.main;
            if (U == null || !U.Ready || cam == null) return;
            foreach (var lod in PlanetLod.All)
            {
                if (lod == null || lod.PlanetBody == null || lod.PlanetBody.Planet == null) continue;
                var tex = MapFor(lod.PlanetBody.Planet.Type); if (tex == null) return;
                float R = lod.PlanetBody.Radius;

                // base sphere: once per planet, equirect tiling of ~30 km
                var bm = lod.BaseSphere ? lod.BaseSphere.sharedMaterial : null;
                if (bm != null && baseDone.Add(bm))
                {
                    bm.SetTexture("_DetailMap", tex);
                    bm.SetFloat("_UVDetail", 0);
                    bm.SetVector("_UVDetailsMappingMask", new Vector4(1, 0, 0, 0));
                    bm.SetTextureScale("_DetailMap", new Vector2(2 * Mathf.PI * R / TileMetres, Mathf.PI * R / TileMetres));
                    bm.SetFloat("_DetailAlbedoScale", .9f); bm.SetFloat("_DetailNormalScale", 0f); bm.SetFloat("_DetailSmoothnessScale", 1f);
                    bm.EnableKeyword("_DETAIL_MAP");
                    HDMaterial.ValidateMaterial(bm);
                }

                // chunks: orbit detail while high, the ground detail near the surface
                var cm = lod.ChunkMaterial; if (cm == null || cm == bm) continue;
                if (!groundDetail.ContainsKey(cm))
                    groundDetail[cm] = (cm.GetTexture("_DetailMap"), cm.GetTextureScale("_DetailMap"), cm.GetFloat("_DetailAlbedoScale"), cm.GetFloat("_DetailNormalScale"));
                float alt = Vector3.Distance(cam.transform.position, lod.PlanetBody.Center) - R;
                bool high = alt > SwapAltitude;
                if (orbitMode.TryGetValue(cm, out bool was) && was == high) continue;
                orbitMode[cm] = high;
                if (high)
                {
                    cm.SetTexture("_DetailMap", tex);
                    cm.SetTextureScale("_DetailMap", Vector2.one * (PlanetLod.DetailTile / TileMetres));   // UV1 is metres / DetailTile
                    cm.SetFloat("_DetailAlbedoScale", .9f); cm.SetFloat("_DetailNormalScale", 0f);
                }
                else
                {
                    var g = groundDetail[cm];
                    cm.SetTexture("_DetailMap", g.tex); cm.SetTextureScale("_DetailMap", g.scale);
                    cm.SetFloat("_DetailAlbedoScale", g.albedo); cm.SetFloat("_DetailNormalScale", g.normal);
                }
            }
        }
    }
}

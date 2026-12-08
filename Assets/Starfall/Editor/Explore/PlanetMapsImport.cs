// Import settings for the orbit maps in Resources/Starfall/Planets: the HDRP detail maps hold data (neutral normal
// in G/A), so they must be linear; the cloud map wraps in longitude and is clamped at the poles.
// Also the normal maps of the Meshy ground layers in Resources/Starfall/Ground.
using UnityEditor;
using UnityEngine;

namespace Starfall.EditorTools
{
    public sealed class PlanetMapsImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            var ti = (TextureImporter)assetImporter;
            if (assetPath.Contains("Resources/Starfall/Ground/") && assetPath.EndsWith("_N.png"))
            {
                // normal maps for the Meshy ground layers (made from the albedo's high-pass, OpenGL convention)
                ti.textureType = TextureImporterType.NormalMap; ti.wrapMode = TextureWrapMode.Repeat; ti.mipmapEnabled = true; ti.anisoLevel = 8; ti.maxTextureSize = 1024;
                return;
            }
            if (!assetPath.Contains("Resources/Starfall/Planets/")) return;
            ti.mipmapEnabled = true; ti.anisoLevel = 8;
            if (assetPath.Contains("DetalheOrbita")) { ti.sRGBTexture = false; ti.wrapMode = TextureWrapMode.Repeat; ti.maxTextureSize = 1024; }
            if (assetPath.Contains("NuvensMapa")) { ti.isReadable = true; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = TextureWrapMode.Clamp; ti.maxTextureSize = 2048; }
        }
    }
}

// Import settings for the orbit maps in Resources/Starfall/Planets: the HDRP detail maps hold data (neutral normal
// in G/A), so they must be linear; the cloud map wraps in longitude and is clamped at the poles.
using UnityEditor;
using UnityEngine;

namespace Starfall.EditorTools
{
    public sealed class PlanetMapsImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Contains("Resources/Starfall/Planets/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.mipmapEnabled = true; ti.anisoLevel = 8;
            if (assetPath.Contains("DetalheOrbita")) { ti.sRGBTexture = false; ti.wrapMode = TextureWrapMode.Repeat; ti.maxTextureSize = 1024; }
            if (assetPath.Contains("NuvensMapa")) { ti.isReadable = true; ti.textureCompression = TextureImporterCompression.Uncompressed; ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = TextureWrapMode.Clamp; ti.maxTextureSize = 2048; }
        }
    }
}

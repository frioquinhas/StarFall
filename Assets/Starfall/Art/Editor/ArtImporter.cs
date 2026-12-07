// Import rules for the STARFALL art in Assets/Starfall/Art (made by Tools/Blender/art/*.py):
// textures *_N are normal maps, *_M (HDRP mask) and *_E are linear/sRGB as needed; FBX models keep their
// material names (ArtLibrary swaps them for HDRP materials at runtime), characters get a Generic rig
// with the shared Quaternius skeleton so every clip in Characters/Anims plays on every character.
using UnityEditor;
using UnityEngine;

namespace Starfall.EditorTools
{
    public sealed class ArtImporter : AssetPostprocessor
    {
        const string Root = "Assets/Starfall/Art/";
        public override uint GetVersion() => 3;   // bump to force a reimport of the art after rule changes

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root)) return;
            var ti = (TextureImporter)assetImporter;
            string n = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            ti.mipmapEnabled = true;
            ti.anisoLevel = 8;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            string lower = n.ToLowerInvariant();
            if (lower.Contains("_nor_gl") || lower.Contains("_normal")) { ti.textureType = TextureImporterType.NormalMap; ti.sRGBTexture = false; return; }   // Poly Haven props
            if (lower.Contains("_arm") || lower.Contains("_rough") || lower.Contains("_metal") || lower.Contains("_ao")) { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; return; }
            if (n.EndsWith("_N")) { ti.textureType = TextureImporterType.NormalMap; ti.sRGBTexture = false; }
            else if (n.EndsWith("_M")) { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; }
            else { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = true; }
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            mi.importCameras = false; mi.importLights = false;
            mi.isReadable = true;                       // ships need readable meshes for MeshColliders
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.indexFormat = ModelImporterIndexFormat.UInt32;
            bool character = assetPath.Contains("/Characters/") || assetPath.Contains("/Weapons/Held");
            if (character)
            {
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = assetPath.Contains("/Anims");
                mi.optimizeGameObjects = false;
            }
            else
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
            }
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Root) || !assetPath.Contains("/Anims")) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                bool loop = c.name.Contains("Loop") || c.name.Contains("Idle");
                c.loopTime = loop; c.loopPose = loop;
                c.lockRootRotation = true; c.lockRootHeightY = true; c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = true; c.keepOriginalPositionY = true; c.keepOriginalPositionXZ = true;
            }
            mi.clipAnimations = clips;
        }

        // The Blender armature object is the FBX root: its baked transform keys (incl. the -90 deg axis
        // conversion) would tip every character onto its back. Keep only bone curves.
        void OnPostprocessAnimation(GameObject root, AnimationClip clip)
        {
            if (!assetPath.StartsWith(Root) || !assetPath.Contains("/Anims")) return;
            foreach (var b in AnimationUtility.GetCurveBindings(clip))
                if (string.IsNullOrEmpty(b.path) || b.path == "Armature")
                    AnimationUtility.SetEditorCurve(clip, b, null);
        }
    }
}

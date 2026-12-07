// One-click project preparation: HDRP asset, linear colour, material templates, network prefabs and the scene.
// Runs by itself the first time the packages are present; can be re-run from the Starfall menu.
using System.IO;
using Starfall.Net;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Starfall.EditorTools
{
    [InitializeOnLoad]
    public static class StarfallSetup
    {
        const string Root = "Assets/Starfall";
        const string ResDir = Root + "/Runtime/Resources/Starfall";
        const string ScenePath = Root + "/Scenes/Starfall.unity";

        static StarfallSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (!File.Exists(ResDir + "/Prefabs/Nave.prefab") || !File.Exists(ScenePath)) Prepare();
            };
        }

        [MenuItem("Starfall/Preparar projeto", priority = 1)]
        public static void Prepare()
        {
            Directory.CreateDirectory(ResDir + "/Materials");
            Directory.CreateDirectory(ResDir + "/Prefabs");
            Directory.CreateDirectory(Root + "/Settings");
            Directory.CreateDirectory(Root + "/Scenes");

            // HDRP needs linear colour and a pipeline asset
            PlayerSettings.colorSpace = ColorSpace.Linear;
            if (GraphicsSettings.defaultRenderPipeline == null)
            {
                var asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                AssetDatabase.CreateAsset(asset, Root + "/Settings/StarfallHDRP.asset");
                GraphicsSettings.defaultRenderPipeline = asset;
                QualitySettings.renderPipeline = asset;
                Debug.Log("[Starfall] Criado o HDRP asset. Se algo aparecer cor-de-rosa, abre Window > Rendering > HDRP Wizard e carrega em Fix All.");
            }

            // material templates (kept in Resources so their shader variants ship in builds)
            SaveMat("LitOpaque", Mats.MakeLitTemplate(false));
            SaveMat("LitTransparent", Mats.MakeLitTemplate(true));
            SaveMat("UnlitAdditive", Mats.MakeUnlitAdditiveTemplate());

            // network prefabs
            SavePrefab<PirateNet>("Pirata", false);
            SavePrefab<ShipNet>("Nave", true);
            SavePrefab<UniverseSync>("Universo", false);
            ExploreSetup.Ensure();   // exploration component on the player prefab

            // an empty scene: the game builds everything at runtime
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            if (EditorSceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            Debug.Log("[Starfall] Projeto preparado. Carrega em Play para jogar.");
        }

        static void SaveMat(string name, Material m)
        {
            var path = $"{ResDir}/Materials/{name}.mat";
            if (File.Exists(path)) return;
            m.name = name;
            AssetDatabase.CreateAsset(m, path);
        }

        static void SavePrefab<T>(string name, bool persistent) where T : Component
        {
            var path = $"{ResDir}/Prefabs/{name}.prefab";
            if (File.Exists(path)) return;
            var go = new GameObject(name);
            var no = go.AddComponent<NetworkObject>();
            no.DontDestroyWithOwner = persistent;
            go.AddComponent<T>();
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }
}

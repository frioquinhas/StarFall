// Adds the exploration component (ExplorerNet) to the player prefab, including prefabs made before this
// module existed. Runs after every script reload and from the Starfall menu.
using Starfall.Explore;
using Starfall.Net;
using UnityEditor;
using UnityEngine;

namespace Starfall.EditorTools
{
    [InitializeOnLoad]
    public static class ExploreSetup
    {
        const string PiratePrefab = "Assets/Starfall/Runtime/Resources/Starfall/Prefabs/Pirata.prefab";

        static ExploreSetup() { EditorApplication.delayCall += () => { if (!EditorApplication.isPlayingOrWillChangePlaymode) Ensure(); }; }

        [MenuItem("Starfall/Exploração: atualizar prefab do pirata", priority = 20)]
        public static void Ensure()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PiratePrefab);
            if (!prefab || prefab.GetComponent<ExplorerNet>()) return;
            var root = PrefabUtility.LoadPrefabContents(PiratePrefab);
            try
            {
                if (!root.GetComponent<PirateNet>()) return;
                root.AddComponent<ExplorerNet>();
                PrefabUtility.SaveAsPrefabAsset(root, PiratePrefab);
                Debug.Log("[Starfall] Exploração: ExplorerNet adicionado ao prefab do pirata.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}

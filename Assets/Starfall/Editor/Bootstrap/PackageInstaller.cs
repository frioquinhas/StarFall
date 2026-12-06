// Installs the packages STARFALL needs the first time the project opens.
// Lives in its own assembly with no dependencies, so it compiles even before the packages exist.
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace Starfall.Bootstrap
{
    [InitializeOnLoad]
    public static class PackageInstaller
    {
        // Package names without versions: Unity picks the version that matches the installed editor.
        static readonly string[] Required =
        {
            "com.unity.render-pipelines.high-definition",
            "com.unity.netcode.gameobjects",
            "com.unity.transport",
            "com.unity.collections"
        };

        static ListRequest list;
        static AddAndRemoveRequest add;

        static PackageInstaller()
        {
            if (SessionState.GetBool("Starfall.PackagesChecked", false)) return;
            SessionState.SetBool("Starfall.PackagesChecked", true);
            list = Client.List(true);
            EditorApplication.update += Poll;
        }

        [MenuItem("Starfall/Instalar pacotes em falta", priority = 0)]
        static void Manual()
        {
            list = Client.List(true);
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (list != null)
            {
                if (!list.IsCompleted) return;
                var have = new HashSet<string>(list.Status == StatusCode.Success ? list.Result.Select(p => p.name) : Enumerable.Empty<string>());
                list = null;
                var missing = Required.Where(n => !have.Contains(n)).ToArray();
                if (missing.Length == 0) { EditorApplication.update -= Poll; return; }
                Debug.Log("[Starfall] A instalar pacotes: " + string.Join(", ", missing));
                add = Client.AddAndRemove(missing, null);
                return;
            }
            if (add != null && add.IsCompleted)
            {
                if (add.Status == StatusCode.Success) Debug.Log("[Starfall] Pacotes instalados. Depois de compilar, usa o menu Starfall > Preparar projeto.");
                else Debug.LogError("[Starfall] Falha a instalar pacotes: " + add.Error?.message);
                add = null;
                EditorApplication.update -= Poll;
            }
        }
    }
}

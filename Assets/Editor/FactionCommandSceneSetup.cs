using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using FactionCommand.Menu;
using FactionCommand.Networking;

namespace FactionCommand.EditorTools
{
    /// <summary>
    /// Bootstraps TMP Essential Resources non-interactively, builds Assets/Scenes/MainMenu.unity,
    /// registers it as the primary build scene, and sets desktop quality settings.
    /// </summary>
    public static class FactionCommandSceneSetup
    {
        public const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";

        [MenuItem("FactionCommand/Setup MainMenu Scene", priority = 20)]
        public static void SetupMainMenuScene()
        {
            // Import TMP Essential Resources non-interactively so TextMeshProUGUI never throws null font errors
            if (!Directory.Exists("Assets/TextMesh Pro"))
            {
                TMP_PackageResourceImporter.ImportResources(true, false, false);
                AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            }

            // Set highest desktop quality tier
            string[] names = QualitySettings.names;
            if (names != null && names.Length > 0)
            {
                QualitySettings.SetQualityLevel(names.Length - 1, true);
            }

            PlayerSettings.companyName = "FactionCommand";
            PlayerSettings.productName = "FactionCommand";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.runInBackground = true;

            Directory.CreateDirectory("Assets/Scenes");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var backdropGo = new GameObject("WarTableBackdrop");
            backdropGo.AddComponent<WarTableBackdrop>();

            var netGo = new GameObject("VpnNetworkSession");
            netGo.AddComponent<VpnNetworkSession>();

            var menuGo = new GameObject("MainMenuController");
            menuGo.AddComponent<MainMenuController>();

            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true)
            };

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            Debug.Log("[FactionCommandSceneSetup] MainMenu scene built, TMP Essentials verified, and build settings saved.");
        }

        /// <summary>Headless CLI entry point (-executeMethod FactionCommand.EditorTools.FactionCommandSceneSetup.SetupFromCli).</summary>
        public static void SetupFromCli()
        {
            SetupMainMenuScene();
            EditorApplication.Exit(0);
        }
    }
}

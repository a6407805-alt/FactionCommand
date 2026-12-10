using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using FactionCommand.Menu;
using FactionCommand.Networking;
using FactionCommand.Units;
using FactionCommand.World;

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
            PlayerSettings.bundleVersion = "0.1.29";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;

            EnsureUrpTemplateMaterials();

            Directory.CreateDirectory("Assets/Scenes");
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var backdropGo = new GameObject("WarTableBackdrop");
            backdropGo.AddComponent<WarTableBackdrop>();

            var netGo = new GameObject("VpnNetworkSession");
            netGo.AddComponent<VpnNetworkSession>();

            var hexGo = new GameObject("InfiniteHexWorld");
            hexGo.AddComponent<InfiniteHexWorld>();

            var weatherGo = new GameObject("WeatherAndWindSystem");
            weatherGo.AddComponent<WeatherAndWindSystem>();

            var fogGo = new GameObject("HexFogOfWarSystem");
            fogGo.AddComponent<HexFogOfWarSystem>();

            var disGo = new GameObject("NaturalDisasterSystem");
            disGo.AddComponent<NaturalDisasterSystem>();

            var orbGo = new GameObject("OrbitalLayerSystem");
            orbGo.AddComponent<OrbitalLayerSystem>();

            var xrayGo = new GameObject("UndergroundXRaySystem");
            xrayGo.AddComponent<UndergroundXRaySystem>();

            var otsGo = new GameObject("InfantryThirdPersonAimSystem");
            otsGo.AddComponent<InfantryThirdPersonAimSystem>();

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

        private static void EnsureUrpTemplateMaterials()
        {
            Directory.CreateDirectory("Assets/Resources");
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null)
            {
                Debug.LogError("[FactionCommandSceneSetup] Universal Render Pipeline/Lit shader not found!");
                return;
            }

            CreateOrUpdateTemplateMat("Assets/Resources/FC_UrpLitBase.mat", litShader, emissive: false, bumped: false);
            CreateOrUpdateTemplateMat("Assets/Resources/FC_UrpLitEmissive.mat", litShader, emissive: true, bumped: false);
            CreateOrUpdateTemplateMat("Assets/Resources/FC_UrpLitBump.mat", litShader, emissive: false, bumped: true);

            // Also add Universal Render Pipeline/Lit to GraphicsSettings Always Included Shaders so Unity never strips it
            var graphicsAsset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (graphicsAsset != null && graphicsAsset.Length > 0)
            {
                var so = new SerializedObject(graphicsAsset[0]);
                var prop = so.FindProperty("m_AlwaysIncludedShaders");
                if (prop != null && prop.isArray)
                {
                    bool exists = false;
                    for (int i = 0; i < prop.arraySize; i++)
                    {
                        if (prop.GetArrayElementAtIndex(i).objectReferenceValue == litShader)
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (!exists)
                    {
                        int idx = prop.arraySize;
                        prop.InsertArrayElementAtIndex(idx);
                        prop.GetArrayElementAtIndex(idx).objectReferenceValue = litShader;
                        so.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
            }
        }

        private static void CreateOrUpdateTemplateMat(string assetPath, Shader shader, bool emissive, bool bumped)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", new Color(0.85f, 0.85f, 0.85f, 1f));
            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", new Color(0.2f, 0.5f, 0.9f, 1f));
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (bumped)
            {
                mat.EnableKeyword("_NORMALMAP");
                Texture2D nrm = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/HexTextures/Tex_GrassFlock_Normal.png");
                Texture2D alb = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/HexTextures/Tex_GrassFlock_Albedo.png");
                if (alb != null && mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", alb);
                if (nrm != null && mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", nrm);
                if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 1f);
            }
            EditorUtility.SetDirty(mat);
        }
    }
}

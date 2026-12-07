using UnityEditor;
using UnityEngine;

namespace FactionCommand.EditorTools
{
    /// <summary>
    /// Ensures Blender-exported FBX hex meshes in Assets/Resources/HexMeshes/ are CPU-readable for fast
    /// runtime infinite chunk batching, and ensures *_Normal.png textures in HexTextures/ import as Normal Maps.
    /// </summary>
    public sealed class HexAssetPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            string p = assetPath.Replace('\\', '/');
            if (!p.StartsWith("Assets/Resources/HexMeshes/")
                && !p.StartsWith("Assets/Resources/UnitMeshes/")
                && !p.StartsWith("Assets/Resources/RosterMeshes/")) return;

            var importer = (ModelImporter)assetImporter;
            importer.isReadable = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importAnimation = false;
            importer.importBlendShapes = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        private void OnPreprocessTexture()
        {
            string p = assetPath.Replace('\\', '/');
            if (!p.StartsWith("Assets/Resources/HexTextures/")) return;

            var importer = (TextureImporter)assetImporter;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 6;
            importer.mipmapEnabled = true;

            if (p.EndsWith("_Normal.png"))
            {
                importer.textureType = TextureImporterType.NormalMap;
            }
            else
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
            }
        }
    }
}

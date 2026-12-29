#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace AstralFrontier.Editor
{
    /// <summary>
    /// Normal maps shipped in Resources/ are loaded at runtime via Resources.Load and have no checked-in .meta.
    /// Unity's default import treats them as sRGB color textures, and on DX11/Windows UnpackNormalScale expects
    /// the NormalMap (DXT5nm/BC5) packing. Left as Default, the sampled sRGB-decoded values decode to skewed,
    /// over-tilted normals. This forces every Astral Frontier "*_Normal.png" / "*_normal.png" to
    /// TextureImporterType.NormalMap (linear) both on first import and for textures already imported as Default.
    /// </summary>
    public class AstralNormalMapPostprocessor : AssetPostprocessor
    {
        public static bool IsAstralNormalMap(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.Replace('\\', '/');
            if (!p.StartsWith("Assets/AstralFrontier/", System.StringComparison.OrdinalIgnoreCase)) return false;
            if (!p.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase)) return false;
            string file = System.IO.Path.GetFileNameWithoutExtension(p);
            return file.EndsWith("_normal", System.StringComparison.OrdinalIgnoreCase);
        }

        private void OnPreprocessTexture()
        {
            if (!IsAstralNormalMap(assetPath)) return;
            TextureImporter ti = assetImporter as TextureImporter;
            if (ti == null) return;
            if (ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            ti.sRGBTexture = false;
            ti.wrapMode = TextureWrapMode.Repeat;
        }
    }

    [InitializeOnLoad]
    public static class AstralNormalMapImportFix
    {
        static AstralNormalMapImportFix()
        {
            EditorApplication.delayCall += FixAlreadyImportedNormalMaps;
        }

        [MenuItem("Astral Frontier/Fix Normal Map Import Settings")]
        public static void FixAlreadyImportedNormalMaps()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (!AssetDatabase.IsValidFolder("Assets/AstralFrontier")) return;

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/AstralFrontier" });
            int fixedCount = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!AstralNormalMapPostprocessor.IsAstralNormalMap(path)) continue;

                TextureImporter ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                if (ti.textureType == TextureImporterType.NormalMap && !ti.sRGBTexture) continue;

                ti.textureType = TextureImporterType.NormalMap;
                ti.sRGBTexture = false;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.SaveAndReimport();
                fixedCount++;
            }

            if (fixedCount > 0)
            {
                Debug.Log("[Astral Frontier] Marked " + fixedCount + " normal map texture(s) as Normal Map (linear) so PBR normal mapping decodes correctly on Windows/DX11.");
            }
        }
    }
}
#endif

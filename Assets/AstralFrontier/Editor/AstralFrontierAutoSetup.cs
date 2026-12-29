#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AstralFrontier.Editor
{
    /// <summary>
    /// Automatically configures HunterCharacterRigged.fbx, builds HunterAnimatorController.controller,
    /// and updates AstralFrontier_Level01.unity on first load after sync—zero manual menu clicks needed.
    /// </summary>
    [InitializeOnLoad]
    public static class AstralFrontierAutoSetup
    {
        private const string AutoBuiltKey = "AstralFrontier_AutoBuilt_v9";
        private const string HunterFbxPath = "Assets/AstralFrontier/Models/HunterCharacterRigged.fbx";

        static AstralFrontierAutoSetup()
        {
            EditorApplication.delayCall += RunAutoSetupIfNeeded;
        }

        private static void RunAutoSetupIfNeeded()
        {
            if (EditorPrefs.GetBool(AutoBuiltKey, false)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (!File.Exists(HunterFbxPath)) return;

            // Set EditorPrefs FIRST so this can never infinite-loop even if anything throws
            EditorPrefs.SetBool(AutoBuiltKey, true);

            Debug.Log("[Astral Frontier] Auto-Setup v7 triggered: configuring rigged Hunter Animator & procedural world scene...");
            AstralFrontierLevelBuilder.BuildFullLevelScene();
        }

        [MenuItem("Astral Frontier/Reset Auto-Setup Flag")]
        public static void ResetAutoSetupFlag()
        {
            EditorPrefs.DeleteKey(AutoBuiltKey);
            Debug.Log("[Astral Frontier] Cleared " + AutoBuiltKey + ". Next domain reload will auto-build the scene.");
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace CleverVsSmart.Editor
{
    /// <summary>
    /// Extracts the uploaded Archivo_Black.zip into Assets/Fonts/ArchivoBlack/,
    /// generates a crisp 1024x1024 SDF TextMeshPro FontAsset, sets it as the global TMP Default Font,
    /// and applies it to all TextMeshProUGUI components in the open scene!
    /// </summary>
    [InitializeOnLoad]
    public static class ArchivoBlackFontInstaller
    {
        private const string UploadedZipPath = @"C:\Users\sreek\.gemini\antigravity\brain\b4c71ecc-43ae-4575-8968-ecc6983c6a74\.user_uploaded\media_1795526752786_75b2d80f.zip";
        private const string TargetFontsFolder = "Assets/Fonts/ArchivoBlack";
        private const string SdfOutputFolder = "Assets/TextMesh Pro/Resources/Fonts & Materials";
        private const string SdfAssetPath = SdfOutputFolder + "/ArchivoBlack-Regular SDF.asset";
        private const string InstalledPrefKey = "CvS_ArchivoBlack_Installed_v1";

        static ArchivoBlackFontInstaller()
        {
            if (!EditorPrefs.GetBool(InstalledPrefKey, false))
            {
                EditorApplication.delayCall += () => InstallFontEverywhere(silent: true);
            }
        }

        [MenuItem("Tools/CleverVsSmart/Install Archivo Black Font Everywhere")]
        public static void InstallFromMenu()
        {
            InstallFontEverywhere(silent: false);
        }

        public static void InstallFontEverywhere(bool silent)
        {
            try
            {
                // 1. Ensure Assets/Fonts/ArchivoBlack folder exists & extract zip if needed
                string absTargetDir = Path.GetFullPath(TargetFontsFolder);
                Directory.CreateDirectory(absTargetDir);

                bool hasTtfAlready = Directory.GetFiles(absTargetDir, "*.ttf", SearchOption.AllDirectories).Length > 0;
                if (!hasTtfAlready && File.Exists(UploadedZipPath))
                {
                    using (var archive = ZipFile.OpenRead(UploadedZipPath))
                    {
                        foreach (var entry in archive.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name)) continue;
                            string destPath = Path.Combine(absTargetDir, entry.Name);
                            entry.ExtractToFile(destPath, overwrite: true);
                        }
                    }
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    Debug.Log($"<color=#33FF66>[ArchivoBlackFontInstaller] Extracted Archivo_Black.zip into {TargetFontsFolder}!</color>");
                }

                // 2. Find the imported .ttf Font asset
                string[] fontGuids = AssetDatabase.FindAssets("t:Font", new[] { TargetFontsFolder });
                if (fontGuids == null || fontGuids.Length == 0)
                {
                    if (!silent) Debug.LogWarning($"[ArchivoBlackFontInstaller] No .ttf font found in {TargetFontsFolder}.");
                    return;
                }

                string fontPath = AssetDatabase.GUIDToAssetPath(fontGuids[0]);
                Font sourceFont = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
                if (sourceFont == null)
                {
                    if (!silent) Debug.LogWarning($"[ArchivoBlackFontInstaller] Failed to load Font at {fontPath}");
                    return;
                }

                // 3. Create or load the crisp 1024x1024 TMP_FontAsset (SDFAA)
                Directory.CreateDirectory(Path.GetFullPath(SdfOutputFolder));
                TMP_FontAsset sdfFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SdfAssetPath);
                if (sdfFont == null)
                {
                    sdfFont = TMP_FontAsset.CreateFontAsset(
                        sourceFont,
                        90,
                        9,
                        GlyphRenderMode.SDFAA,
                        1024,
                        1024,
                        AtlasPopulationMode.Dynamic,
                        true
                    );

                    if (sdfFont != null)
                    {
                        sdfFont.name = "ArchivoBlack-Regular SDF";
                        AssetDatabase.CreateAsset(sdfFont, SdfAssetPath);

                        if (sdfFont.atlasTexture != null)
                        {
                            sdfFont.atlasTexture.name = "ArchivoBlack-Regular Atlas";
                            AssetDatabase.AddObjectToAsset(sdfFont.atlasTexture, sdfFont);
                        }
                        if (sdfFont.material != null)
                        {
                            sdfFont.material.name = "ArchivoBlack-Regular Material";
                            AssetDatabase.AddObjectToAsset(sdfFont.material, sdfFont);
                        }

                        EditorUtility.SetDirty(sdfFont);
                        AssetDatabase.SaveAssets();
                        Debug.Log($"<color=#33FF66>[ArchivoBlackFontInstaller] Generated crisp SDF Font Asset at {SdfAssetPath}!</color>");
                    }
                }

                if (sdfFont == null) return;

                // 4. Set as Global TMP Default Font Asset inside TMP Settings
                var tmpSettings = TMP_Settings.instance;
                if (tmpSettings != null)
                {
                    var so = new SerializedObject(tmpSettings);
                    var defaultFontProp = so.FindProperty("m_defaultFontAsset");
                    if (defaultFontProp != null)
                    {
                        defaultFontProp.objectReferenceValue = sdfFont;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(tmpSettings);
                        AssetDatabase.SaveAssets();
                        Debug.Log("<color=#33FF66>[ArchivoBlackFontInstaller] Set ArchivoBlack-Regular SDF as global TMP Default Font!</color>");
                    }
                }

                // 5. Apply to all existing TMP_Text components in the currently open scene
                var allTexts = UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                int updatedCount = 0;
                foreach (var txt in allTexts)
                {
                    if (txt != null && txt.font != sdfFont)
                    {
                        Undo.RecordObject(txt, "Apply Archivo Black Font");
                        txt.font = sdfFont;
                        EditorUtility.SetDirty(txt);
                        updatedCount++;
                    }
                }

                if (updatedCount > 0)
                {
                    EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                }

                EditorPrefs.SetBool(InstalledPrefKey, true);
                Debug.Log($"<color=#00FF88><b>[ArchivoBlackFontInstaller] Done! Applied Archivo Black everywhere ({updatedCount} scene text elements updated).</b></color>");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ArchivoBlackFontInstaller] Failed: {ex.Message}");
            }
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CleverVsSmart.Presentation.UI;
using UnityEditor;
using UnityEngine;

namespace CleverVsSmart.Editor
{
    /// <summary>
    /// Automatically links all sliced sprites from Assets/Rules_Atlas/ into Assets/Resources/RulesModalSkin.asset
    /// so GameRulesModal renders the exact illustrated Rules UI in both Editor and Android/iOS builds.
    /// </summary>
    [InitializeOnLoad]
    public static class RulesSkinAutoLinker
    {
        private const string SkinAssetPath = "Assets/Resources/RulesModalSkin.asset";
        private const string RulesAtlasFolder = "Assets/Rules_Atlas";

        static RulesSkinAutoLinker()
        {
            EditorApplication.delayCall += () => LinkRulesSkin(silent: true);
        }

        [MenuItem("Tools/CleverVsSmart/Auto-Link Rules Atlas Sprites")]
        public static void LinkRulesSkinFromMenu()
        {
            LinkRulesSkin(silent: false);
        }

        public static void LinkRulesSkin(bool silent)
        {
            if (!AssetDatabase.IsValidFolder(RulesAtlasFolder))
            {
                if (!silent) Debug.LogWarning($"[RulesSkinAutoLinker] Folder not found: {RulesAtlasFolder}");
                return;
            }

            // Find the main Colorful How-To-Play sprite sheet in Assets/Rules_Atlas
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { RulesAtlasFolder });
            List<Sprite> atlasSprites = null;

            foreach (string guid in texGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = Path.GetFileNameWithoutExtension(path);
                if (fileName.StartsWith("Colorful", StringComparison.OrdinalIgnoreCase))
                {
                    var allAssets = AssetDatabase.LoadAllAssetsAtPath(path);
                    atlasSprites = allAssets.OfType<Sprite>().ToList();
                    break;
                }
            }

            if (atlasSprites == null || atlasSprites.Count < 15)
            {
                if (!silent) Debug.LogWarning($"[RulesSkinAutoLinker] Could not find 15+ sliced sprites starting with 'Colorful' in {RulesAtlasFolder}. Found: {atlasSprites?.Count ?? 0}");
                return;
            }

            // Sort by numeric suffix (_0, _1, ..., _14)
            atlasSprites.Sort((a, b) => ExtractTrailingIndex(a.name).CompareTo(ExtractTrailingIndex(b.name)));

            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }

            var skin = AssetDatabase.LoadAssetAtPath<RulesModalSkin>(SkinAssetPath);
            bool created = false;
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<RulesModalSkin>();
                AssetDatabase.CreateAsset(skin, SkinAssetPath);
                created = true;
            }

            // Map exact sliced indices from Assets/Rules_Atlas/Colorful...
            skin.windowFrame   = GetSprite(atlasSprites, 0);
            skin.banner1Blue   = GetSprite(atlasSprites, 1);
            skin.closeButton   = GetSprite(atlasSprites, 2);
            skin.ruleCardBg    = GetSprite(atlasSprites, 4);
            skin.gotItButton   = GetSprite(atlasSprites, 5);
            skin.banner2Orange = GetSprite(atlasSprites, 6);
            skin.banner3Green  = GetSprite(atlasSprites, 7);
            skin.banner4Purple = GetSprite(atlasSprites, 8);
            skin.icon1Teams    = GetSprite(atlasSprites, 9);
            skin.icon2Turns    = GetSprite(atlasSprites, 10);
            skin.icon3Squares  = GetSprite(atlasSprites, 11);
            skin.icon4Boosts   = GetSprite(atlasSprites, 12);
            skin.headerRibbon  = GetSprite(atlasSprites, 14);

            EditorUtility.SetDirty(skin);
            AssetDatabase.SaveAssets();

            if (!silent || created)
            {
                Debug.Log($"<color=#33FF66>[RulesSkinAutoLinker] Linked {atlasSprites.Count} Rules Atlas sprites into {SkinAssetPath}!</color>");
            }
        }

        private static Sprite GetSprite(List<Sprite> list, int idx)
        {
            return (idx >= 0 && idx < list.Count) ? list[idx] : null;
        }

        private static int ExtractTrailingIndex(string spriteName)
        {
            int underscore = spriteName.LastIndexOf('_');
            if (underscore >= 0 && underscore < spriteName.Length - 1)
            {
                if (int.TryParse(spriteName.Substring(underscore + 1), out int num))
                {
                    return num;
                }
            }
            return int.MaxValue;
        }
    }
}
#endif

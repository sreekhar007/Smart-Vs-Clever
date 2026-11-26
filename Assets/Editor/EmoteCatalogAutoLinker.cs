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
    /// Automatically links all 10 sliced sticker sprites from Assets/Emotes/ into Assets/Resources/EmoteCatalog.asset
    /// with 5 Free starter emotes + 5 Coin-Unlockable premium emotes.
    /// </summary>
    [InitializeOnLoad]
    public static class EmoteCatalogAutoLinker
    {
        private const string CatalogAssetPath = "Assets/Resources/EmoteCatalog.asset";
        private const string EmotesFolder = "Assets/Emotes";

        private static readonly string[] DefaultNames =
        {
            "Cappuccino Assassino",
            "Tralalero Tralala",
            "Bombardiro Crocodilo",
            "Aureo Oca",
            "Vaca Saturno",
            "Brr Brr Patapim",
            "Frigo Camelo",
            "Lirili Larila",
            "Tung Tung Sahur",
            "Ballerina Cappuccina"
        };

        // First 5 = FREE (0 coins), Next 5 = Coin Economy unlocks!
        private static readonly int[] DefaultCosts = { 0, 0, 0, 0, 0, 500, 750, 1000, 1500, 2500 };

        static EmoteCatalogAutoLinker()
        {
            EditorApplication.delayCall += () => LinkEmoteAtlas(silent: true);
        }

        [MenuItem("Tools/CleverVsSmart/Auto-Link Emote Sticker Sheet")]
        public static void LinkFromMenu()
        {
            LinkEmoteAtlas(silent: false);
        }

        public static void LinkEmoteAtlas(bool silent)
        {
            if (!AssetDatabase.IsValidFolder(EmotesFolder))
            {
                if (!silent) Debug.LogWarning($"[EmoteCatalogAutoLinker] Folder not found: {EmotesFolder}");
                return;
            }

            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { EmotesFolder });
            List<Sprite> sprites = new List<Sprite>();

            foreach (string guid in texGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var loaded = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToList();
                if (loaded.Count > 0)
                {
                    loaded.Sort((a, b) => ExtractTrailingIndex(a.name).CompareTo(ExtractTrailingIndex(b.name)));
                    sprites.AddRange(loaded);
                }
            }

            if (sprites.Count == 0)
            {
                if (!silent) Debug.LogWarning($"[EmoteCatalogAutoLinker] No sliced sprites found in {EmotesFolder}.");
                return;
            }

            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
            }

            var catalog = AssetDatabase.LoadAssetAtPath<EmoteCatalog>(CatalogAssetPath);
            bool created = false;
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<EmoteCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
                created = true;
            }

            catalog.emotes.Clear();
            for (int i = 0; i < sprites.Count; i++)
            {
                string label = i < DefaultNames.Length ? DefaultNames[i] : $"Emote {i + 1}";
                int cost = i < DefaultCosts.Length ? DefaultCosts[i] : (i < 5 ? 0 : 1000);
                catalog.emotes.Add(new EmoteItemData
                {
                    emoteName = label,
                    stickerSprite = sprites[i],
                    coinCost = cost
                });
            }

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();

            if (!silent || created)
            {
                Debug.Log($"<color=#00FF88><b>[EmoteCatalogAutoLinker] Linked {sprites.Count} Emote stickers into {CatalogAssetPath} (5 Free + {Mathf.Max(0, sprites.Count - 5)} Coin-Unlockable)!</b></color>");
            }
        }

        private static int ExtractTrailingIndex(string spriteName)
        {
            int underscore = spriteName.LastIndexOf('_');
            if (underscore >= 0 && underscore < spriteName.Length - 1 &&
                int.TryParse(spriteName.Substring(underscore + 1), out int num))
            {
                return num;
            }
            return int.MaxValue;
        }
    }
}
#endif

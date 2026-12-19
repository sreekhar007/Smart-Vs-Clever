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
            // Tier 1: Starter Pack (5 FREE)
            "Cappuccino Assassino",
            "Tralalero Tralala",
            "Bombardiro Crocodilo",
            "Aureo Oca",
            "Vaca Saturno",
            // Tier 2: Challenger Pack (5 Mid-Tier: 1,500 -> 7,000 Coins)
            "Brr Brr Patapim",
            "Frigo Camelo",
            "Lirili Larila",
            "Tung Tung Sahur",
            "Ballerina Cappuccina",
            // Tier 3: Legend Vault (10 Multi-Month Prestige: 10K -> 50K Coins)
            "Chimpanzini Bananini",
            "Boneca Ambalabu",
            "Trippi Troppi",
            "Glorbo Fruttodrillo",
            "Bombombini Gusini",
            "Shpioniro Golubiro",
            "La Vaca Saturnita",
            "Burbaloni Luliloli",
            "Tracotocutulu",
            "Grandmaster Brainrot"
        };

        // 20-Emote Anti-Inflation Pricing Ladder (matches SERVER_EMOTE_PRICES in firebase_backend/functions/index.js!)
        // Tier 1 (0..4):   5 FREE Starter Emotes
        // Tier 2 (5..9):   5 Challenger Emotes   (1,500 -> 7,000 coins)
        // Tier 3 (10..19): 10 Legend Vault Emotes (10,000 -> 50,000 coins | Total 268,500 coins)
        private static readonly int[] DefaultCosts =
        {
            0, 0, 0, 0, 0,
            1500, 2500, 3500, 5000, 7000,
            10000, 12000, 15000, 18000, 20000, 24000, 28000, 32000, 40000, 50000
        };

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
            var texPaths = texGuids.Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
            List<Sprite> sprites = new List<Sprite>();

            foreach (string path in texPaths)
            {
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

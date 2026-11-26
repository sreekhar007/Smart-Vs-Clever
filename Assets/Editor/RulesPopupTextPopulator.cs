#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CleverVsSmart.Editor
{
    /// <summary>
    /// Automatically creates and formats the 4 crisp Archivo Black TMP rule text boxes
    /// under Boxes, Boxes2, Boxes3, and Boxes4 in the user's hand-designed RulesPopup.
    /// </summary>
    [InitializeOnLoad]
    public static class RulesPopupTextPopulator
    {
        private const string DonePrefKey = "CvS_RulesPopupTexts_Added_v1";
        private const string SdfFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/ArchivoBlack-Regular SDF.asset";

        static RulesPopupTextPopulator()
        {
            if (!EditorPrefs.GetBool(DonePrefKey, false))
            {
                EditorApplication.delayCall += () => PopulateRuleTexts(silent: true);
            }
        }

        [MenuItem("Tools/CleverVsSmart/Populate 4 Rules Text Boxes")]
        public static void PopulateFromMenu()
        {
            PopulateRuleTexts(silent: false);
        }

        public static void PopulateRuleTexts(bool silent)
        {
            var boxNames = new[] { "Boxes", "Boxes2", "Boxes3", "Boxes4" };
            var ruleLines = new[]
            {
                "<color=#0D47A1>Smart (Blue)</color> vs <color=#C65102>Clever (Orange)</color> — score the most points before all 25 squares are claimed or time runs out!",
                "Tap any unfrozen tile and rotate it left or right before your 20s turn timer ends!",
                "Close a 4-pipe square to reveal tokens: Coin (+1), Gem (+2), Star (2X), or Skull (-2)!",
                "Uncover 15 hidden Mystery Boosts under tiles for +1, +2, or +3 instant bonus moves!"
            };

            // Load Archivo Black SDF font (fallback to global TMP default if not yet generated)
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SdfFontPath) ?? TMP_Settings.defaultFontAsset;

            int updated = 0;
            var allRects = Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            for (int i = 0; i < boxNames.Length; i++)
            {
                RectTransform targetBox = null;
                foreach (var rt in allRects)
                {
                    if (rt != null && rt.name == boxNames[i])
                    {
                        targetBox = rt;
                        break;
                    }
                }

                if (targetBox == null) continue;

                Transform existing = targetBox.Find("RuleText");
                GameObject textGo;
                TextMeshProUGUI tmp;

                if (existing != null)
                {
                    textGo = existing.gameObject;
                    tmp = textGo.GetComponent<TextMeshProUGUI>() ?? textGo.AddComponent<TextMeshProUGUI>();
                    Undo.RecordObject(textGo, "Update RuleText");
                }
                else
                {
                    textGo = new GameObject("RuleText", typeof(RectTransform), typeof(TextMeshProUGUI));
                    Undo.RegisterCreatedObjectUndo(textGo, "Create RuleText");
                    textGo.transform.SetParent(targetBox, false);
                    tmp = textGo.GetComponent<TextMeshProUGUI>();
                }

                // Anchor cleanly to the right of the icon (20%..94% width) and centered vertically inside the parchment box
                var rect = textGo.GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.20f, 0.10f);
                rect.anchorMax = new Vector2(0.93f, 0.90f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
                rect.localScale = Vector3.one;

                if (font != null) tmp.font = font;
                tmp.text = ruleLines[i];
                tmp.color = new Color(0.23f, 0.12f, 0.04f, 1f); // Rich dark espresso brown (#3B1F0A)
                tmp.alignment = TextAlignmentOptions.MidlineLeft;
                tmp.textWrappingMode = TextWrappingModes.Normal;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 12f;
                tmp.fontSizeMax = 24f;
                tmp.raycastTarget = false;

                EditorUtility.SetDirty(tmp);
                updated++;
            }

            if (updated > 0)
            {
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                EditorPrefs.SetBool(DonePrefKey, true);
                Debug.Log($"<color=#00FF88><b>[RulesPopupTextPopulator] Added/updated {updated} Archivo Black rule text boxes under Boxes..Boxes4! Press Ctrl+S to save.</b></color>");
            }
            else if (!silent)
            {
                Debug.LogWarning("[RulesPopupTextPopulator] Could not find Boxes / Boxes2 / Boxes3 / Boxes4 in the active scene.");
            }
        }
    }
}
#endif

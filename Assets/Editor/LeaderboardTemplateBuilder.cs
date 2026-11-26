#if UNITY_EDITOR
using CleverVsSmart.Containers.SecureServices.Leaderboard;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Editor
{
    /// <summary>
    /// Cleanly builds (or repairs) ONE single masked LeaderboardScrollView directly under Border
    /// and places your blue "leadeboard prefab" template inside it at Scale=(1,1,1) with 4 crisp
    /// Archivo Black columns: RANK | PLAYER | WINS | DAILY PRIZE.
    /// </summary>
    [InitializeOnLoad]
    public static class LeaderboardTemplateBuilder
    {
        private const string DonePrefKey = "CvS_LeaderboardTemplate_Built_v3";
        private const string SdfFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/ArchivoBlack-Regular SDF.asset";

        static LeaderboardTemplateBuilder()
        {
            if (!EditorPrefs.GetBool(DonePrefKey, false))
            {
                EditorApplication.delayCall += () => SetupLeaderboardTemplate(silent: true);
            }
        }

        [MenuItem("Tools/CleverVsSmart/Setup Leaderboard Row Template & ScrollView")]
        public static void SetupFromMenu()
        {
            SetupLeaderboardTemplate(silent: false);
        }

        public static void SetupLeaderboardTemplate(bool silent)
        {
            // 1. Locate the user's blue row bar ("leadeboard prefab")
            RectTransform rowRect = null;
            foreach (var rt in Object.FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (rt == null) continue;
                string n = rt.name.ToLowerInvariant();
                if (n == "leadeboard prefab" || n == "leaderboard prefab" || n == "leaderboardrowtemplate")
                {
                    rowRect = rt;
                    break;
                }
            }

            if (rowRect == null)
            {
                if (!silent) Debug.LogWarning("[LeaderboardTemplateBuilder] Could not find 'leadeboard prefab' in the open scene.");
                return;
            }

            // 2. Climb out of any previously nested LeaderboardScrollView / Content to find the true Border parent!
            Transform boardParent = rowRect.parent;
            while (boardParent != null && (boardParent.name == "Content" || boardParent.name == "LeaderboardScrollView"))
            {
                boardParent = boardParent.parent;
            }
            if (boardParent == null) return;

            // Safely reparent rowRect directly to boardParent first
            Undo.SetTransformParent(rowRect, boardParent, "Unwrap Leaderboard Template");

            // Destroy any old/duplicate LeaderboardScrollView objects under boardParent
            for (int i = boardParent.childCount - 1; i >= 0; i--)
            {
                var child = boardParent.GetChild(i);
                if (child.name == "LeaderboardScrollView")
                {
                    Undo.DestroyObjectImmediate(child.gameObject);
                }
            }

            // 3. Measure the wooden table width/position cleanly from Border or label_leadeboard
            //    (In the user's Hierarchy, Border has size 100x100 scaled up, so local units inside Border are ~75 wide x ~50 tall!)
            RectTransform labelRect = boardParent.Find("label_leadeboard") as RectTransform
                                   ?? boardParent.Find("label_leaderboard") as RectTransform;

            // Compute visual row size in boardParent's local coordinate space
            float rowW = Mathf.Abs(rowRect.sizeDelta.x * rowRect.localScale.x);
            float rowH = Mathf.Abs(rowRect.sizeDelta.y * rowRect.localScale.y);
            if (rowW < 10f || rowW > 200f) rowW = 74f;
            if (rowH < 2f || rowH > 40f) rowH = 10.5f;

            // Position ScrollView cleanly inside the wooden table right under the column header bar
            float scrollW = rowW * 1.02f;
            float scrollH = rowH * 4.4f;
            float scrollCenterX = (labelRect != null) ? labelRect.anchoredPosition.x : 0f;
            float scrollTopY = (labelRect != null) ? (labelRect.anchoredPosition.y - 6.5f) : 16f;

            // 4. Create ONE clean masked ScrollView directly under boardParent
            var scrollGo = new GameObject("LeaderboardScrollView", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            Undo.RegisterCreatedObjectUndo(scrollGo, "Create LeaderboardScrollView");
            scrollGo.transform.SetParent(boardParent, false);

            // Place right before "cross" so the red X button always renders on top
            Transform crossTransform = boardParent.Find("cross");
            if (crossTransform != null)
            {
                scrollGo.transform.SetSiblingIndex(crossTransform.GetSiblingIndex());
            }

            var sRect = scrollGo.GetComponent<RectTransform>();
            sRect.anchorMin = new Vector2(0.5f, 0.5f);
            sRect.anchorMax = new Vector2(0.5f, 0.5f);
            sRect.pivot = new Vector2(0.5f, 1f);
            sRect.sizeDelta = new Vector2(scrollW, scrollH);
            sRect.anchoredPosition = new Vector2(scrollCenterX, scrollTopY);
            sRect.localScale = Vector3.one;

            var sImg = scrollGo.GetComponent<Image>();
            sImg.color = new Color(0f, 0f, 0f, 0f);
            sImg.raycastTarget = true;

            // Content container (uniform scale 1,1,1)
            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollGo.transform, false);
            var contentRect = contentGo.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;
            contentRect.localScale = Vector3.one;

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = rowH * 0.14f;
            vlg.padding = new RectOffset(0, 0, 1, 2);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.content = contentRect;
            scroll.viewport = sRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 25f;

            // 5. Place leadeboard prefab inside Content at clean Scale=(1,1,1) with exact rowH!
            Undo.SetTransformParent(rowRect, contentRect, "Place Template In Content");
            Undo.RecordObject(rowRect, "Configure Template Row");
            rowRect.localScale = Vector3.one;
            rowRect.sizeDelta = new Vector2(rowW, rowH);
            rowRect.anchoredPosition = Vector2.zero;

            var le = rowRect.GetComponent<LayoutElement>() ?? rowRect.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = rowW;
            le.preferredHeight = rowH;
            le.minHeight = rowH;

            // 6. Add 4 Crisp Archivo Black Column Text Blocks (RANK | PLAYER | WINS | DAILY PRIZE)
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SdfFontPath) ?? TMP_Settings.defaultFontAsset;

            TMP_Text rankTxt = CreateOrUpdateColumnText(rowRect, "RankText", "#1", 0.02f, 0.17f, TextAlignmentOptions.Center, font, new Color(1f, 0.86f, 0.20f, 1f));
            TMP_Text playerTxt = CreateOrUpdateColumnText(rowRect, "PlayerText", "PlayerName", 0.19f, 0.51f, TextAlignmentOptions.MidlineLeft, font, Color.white);
            TMP_Text winsTxt = CreateOrUpdateColumnText(rowRect, "WinsText", "12", 0.52f, 0.67f, TextAlignmentOptions.Center, font, Color.white);
            TMP_Text prizeTxt = CreateOrUpdateColumnText(rowRect, "PrizeText", "+500", 0.69f, 0.96f, TextAlignmentOptions.Center, font, new Color(1f, 0.86f, 0.25f, 1f));

            // 7. Wire LeaderboardRowView & CustomLeaderboardView
            var rowView = rowRect.GetComponent<LeaderboardRowView>() ?? Undo.AddComponent<LeaderboardRowView>(rowRect.gameObject);
            rowView.SetReferences(rankTxt, playerTxt, winsTxt, prizeTxt, rowRect.GetComponent<Image>());
            EditorUtility.SetDirty(rowView);

            var popupRoot = boardParent.GetComponentInParent<Canvas>(true)?.gameObject ?? boardParent.gameObject;
            var binder = popupRoot.GetComponent<CustomLeaderboardView>() ?? Undo.AddComponent<CustomLeaderboardView>(popupRoot);
            binder.SetReferences(rowView, contentRect);
            EditorUtility.SetDirty(binder);

            // Select LeaderboardScrollView so user can nudge its position/height easily with Rect Tool (T)!
            Selection.activeGameObject = scrollGo;
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorPrefs.SetBool(DonePrefKey, true);
            Debug.Log("<color=#00FF88><b>[LeaderboardTemplateBuilder] Fixed duplicate ScrollView! Blue row template + 4 columns are now cleanly visible inside the wooden board.</b></color>");
        }

        private static TMP_Text CreateOrUpdateColumnText(
            RectTransform parentRow,
            string childName,
            string sampleText,
            float anchorMinX,
            float anchorMaxX,
            TextAlignmentOptions alignment,
            TMP_FontAsset font,
            Color color)
        {
            Transform existing = parentRow.Find(childName);
            GameObject go;
            TextMeshProUGUI tmp;

            if (existing != null)
            {
                go = existing.gameObject;
                tmp = go.GetComponent<TextMeshProUGUI>() ?? go.AddComponent<TextMeshProUGUI>();
            }
            else
            {
                go = new GameObject(childName, typeof(RectTransform), typeof(TextMeshProUGUI));
                Undo.RegisterCreatedObjectUndo(go, "Create " + childName);
                go.transform.SetParent(parentRow, false);
                tmp = go.GetComponent<TextMeshProUGUI>();
            }

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(anchorMinX, 0.18f);
            rt.anchorMax = new Vector2(anchorMaxX, 0.82f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;

            if (font != null) tmp.font = font;
            tmp.text = sampleText;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 2.0f;
            tmp.fontSizeMax = 4.5f;
            tmp.raycastTarget = false;

            EditorUtility.SetDirty(tmp);
            return tmp;
        }
    }
}
#endif

using System;
using System.Collections;
using System.IO;
using CleverVsSmart.Containers.SecureServices.Audio;
using CleverVsSmart.Containers.SecureServices.CloudData;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Official Downloadable & Shareable Jungle Supporter Badge Certificate Modal.
    /// - Cohesive Warm Jungle Wood, Burnished Gold & Cream Parchment color blending.
    /// - Equal "OFFICIAL INDIE SUPPORTER" recognition for every contributor.
    /// - Saves a crisp PNG certificate directly to Android Gallery (MediaStore) / Desktop.
    /// </summary>
    public class SupporterBadgeCardModal : MonoBehaviour
    {
        public static SupporterBadgeCardModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalRoot;
        private RectTransform _cardCaptureRect;
        private RectTransform _sunburstRt;
        private TextMeshProUGUI _playerNameText;
        private TextMeshProUGUI _tierBadgeText;
        private TextMeshProUGUI _memberRankText;
        private TextMeshProUGUI _statusFeedbackText;

        private CommunityPatronModel _currentPatron;
        private int _currentRank = 1;
        private bool _isCapturing = false;
        private static Sprite _sunburstSprite;
        private static Sprite _parchmentGradientSprite;

        // Harmonious Warm Jungle Wood, Burnished Gold & Parchment Palette
        private static readonly Color ColDeepWood = new Color(0.22f, 0.09f, 0.02f, 1f);
        private static readonly Color ColCarvedWood = new Color(0.36f, 0.16f, 0.04f, 1f);
        private static readonly Color ColBurnishedGold = new Color(0.92f, 0.70f, 0.18f, 1f);
        private static readonly Color ColSoftGold = new Color(0.98f, 0.86f, 0.42f, 1f);
        private static readonly Color ColHeaderWood = new Color(0.54f, 0.22f, 0.04f, 1f);
        private static readonly Color ColSealAmber = new Color(0.76f, 0.44f, 0.07f, 1f);
        private static readonly Color ColJungleEmerald = new Color(0.14f, 0.58f, 0.22f, 1f);
        private static readonly Color ColWarmAmberBtn = new Color(0.82f, 0.48f, 0.08f, 1f);
        private static readonly Color ColTerracottaClose = new Color(0.62f, 0.17f, 0.10f, 1f);
        private static readonly Color ColInkBrown = new Color(0.30f, 0.14f, 0.04f, 1f);

        public static void ShowForPatron(CommunityPatronModel patron, int hallOfFameRank)
        {
            if (patron == null) return;
            EnsureInstance();
            Instance.Open(patron, hallOfFameRank);
        }

        private static void EnsureInstance()
        {
            if (Instance != null) return;
            var existing = FindFirstObjectByType<SupporterBadgeCardModal>();
            if (existing != null) { Instance = existing; return; }
            var go = new GameObject("[SupporterBadgeCardModal]");
            Instance = go.AddComponent<SupporterBadgeCardModal>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            BuildUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (_modalRoot != null && _modalRoot.activeSelf && _sunburstRt != null)
            {
                _sunburstRt.Rotate(0f, 0f, -10f * Time.unscaledDeltaTime);
            }
        }

        public void Open(CommunityPatronModel patron, int rank)
        {
            _currentPatron = patron;
            _currentRank = Mathf.Max(1, rank);

            if (_playerNameText != null)
                _playerNameText.text = string.IsNullOrEmpty(patron.DisplayName) ? "SUPPORTER" : patron.DisplayName.ToUpperInvariant();
            if (_tierBadgeText != null)
                _tierBadgeText.text = "OFFICIAL INDIE SUPPORTER";
            if (_memberRankText != null)
                _memberRankText.text = $"HALL OF FAME  #{_currentRank}   •   {patron.FormattedDate}";
            if (_statusFeedbackText != null)
                _statusFeedbackText.text = "";

            _modalRoot.SetActive(true);
            StartCoroutine(PopInRoutine(_cardCaptureRect));
        }

        public void Hide()
        {
            if (_modalRoot != null) _modalRoot.SetActive(false);
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("SupporterBadgeCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 160;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // 100% Opaque Deep Espresso Blank Backdrop (completely hides all background UI for pure spotlight focus!)
            _modalRoot = new GameObject("BadgeBackdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRt = _modalRoot.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.05f, 0.025f, 0.01f, 1.0f);
            _modalRoot.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Hide();
            });

            // Full-Screen Rotating Golden Sunrise Rays (covers every corner of 16:9 and 20:9 screens!)
            var sunGo = new GameObject("BadgeSunburst", typeof(RectTransform), typeof(Image));
            sunGo.transform.SetParent(_modalRoot.transform, false);
            _sunburstRt = sunGo.GetComponent<RectTransform>();
            _sunburstRt.sizeDelta = new Vector2(2800f, 2800f);
            _sunburstRt.anchoredPosition = new Vector2(0f, 20f);
            var sunImg = sunGo.GetComponent<Image>();
            sunImg.sprite = GetSunburstSprite();
            sunImg.color = new Color(1.0f, 0.78f, 0.22f, 0.42f);
            sunImg.raycastTarget = false;

            // =================================================================
            // SHAREABLE GOLDEN JUNGLE CERTIFICATE CARD (Captured cleanly to PNG)
            // =================================================================
            var cardGo = new GameObject("SupporterCertificateCard", typeof(RectTransform), typeof(Image));
            cardGo.transform.SetParent(_modalRoot.transform, false);
            _cardCaptureRect = cardGo.GetComponent<RectTransform>();
            _cardCaptureRect.sizeDelta = new Vector2(880f, 520f);
            _cardCaptureRect.anchoredPosition = new Vector2(0f, 48f);

            // Layer 1: Outer Deep Carved Mahogany Wood Frame
            var outerImg = cardGo.GetComponent<Image>();
            outerImg.sprite = CreditsModal.GetRoundedPanelSprite();
            outerImg.type = Image.Type.Sliced;
            outerImg.color = ColCarvedWood;

            // Layer 2: Burnished Gold Inner Trim
            var goldTrim = new GameObject("GoldTrimFrame", typeof(RectTransform), typeof(Image));
            goldTrim.transform.SetParent(cardGo.transform, false);
            var gtRt = goldTrim.GetComponent<RectTransform>();
            gtRt.anchorMin = Vector2.zero;
            gtRt.anchorMax = Vector2.one;
            gtRt.offsetMin = new Vector2(12f, 12f);
            gtRt.offsetMax = new Vector2(-12f, -12f);
            var gtImg = goldTrim.GetComponent<Image>();
            gtImg.sprite = CreditsModal.GetRoundedPanelSprite();
            gtImg.type = Image.Type.Sliced;
            gtImg.color = ColBurnishedGold;

            // Layer 3: Warm Cream-to-Honey Gradient Parchment Certificate Body
            var innerGo = new GameObject("ParchmentCert", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(goldTrim.transform, false);
            var inRt = innerGo.GetComponent<RectTransform>();
            inRt.anchorMin = Vector2.zero;
            inRt.anchorMax = Vector2.one;
            inRt.offsetMin = new Vector2(6f, 6f);
            inRt.offsetMax = new Vector2(-6f, -6f);
            var inImg = innerGo.GetComponent<Image>();
            inImg.sprite = GetParchmentGradientSprite();
            inImg.type = Image.Type.Simple;
            inImg.color = Color.white;

            var vlg = innerGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(44, 44, 30, 26);
            vlg.spacing = 14f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;

            // 1. Top Brand Crest Ribbon (Deep Wood + Burnished Gold Accent)
            var topRib = new GameObject("BrandRibbon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            topRib.transform.SetParent(innerGo.transform, false);
            var trLe = topRib.GetComponent<LayoutElement>();
            trLe.minHeight = 60f;
            trLe.preferredHeight = 60f;
            var trImg = topRib.GetComponent<Image>();
            trImg.sprite = CreditsModal.GetRoundedPillSprite();
            trImg.type = Image.Type.Sliced;
            trImg.color = ColHeaderWood;

            var brandTxt = CreateText(topRib.transform, "SMART VS CLEVER   •   HALL OF FAME", 25f, ColSoftGold, font);
            brandTxt.outlineWidth = 0.16f;
            brandTxt.outlineColor = new Color32(36, 14, 2, 255);

            // 2. Subtitle
            var subGo = new GameObject("CertifiedSub", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            subGo.transform.SetParent(innerGo.transform, false);
            subGo.GetComponent<LayoutElement>().preferredHeight = 30f;
            var subTmp = subGo.GetComponent<TextMeshProUGUI>();
            if (font != null) subTmp.font = font;
            subTmp.text = "PROUDLY RECOGNIZED FOR SUPPORTING OUR INDIE JOURNEY";
            subTmp.fontSize = 16f;
            subTmp.alignment = TextAlignmentOptions.Center;
            subTmp.color = new Color(0.46f, 0.22f, 0.05f, 1f);
            subTmp.raycastTarget = false;

            // 3. Hero Carved Espresso Plaque with Golden Trim Ring
            var nameBorder = new GameObject("NamePlaqueGoldRing", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            nameBorder.transform.SetParent(innerGo.transform, false);
            var nbLe = nameBorder.GetComponent<LayoutElement>();
            nbLe.minHeight = 128f;
            nbLe.preferredHeight = 128f;
            var nbBorderImg = nameBorder.GetComponent<Image>();
            nbBorderImg.sprite = CreditsModal.GetRoundedPanelSprite();
            nbBorderImg.type = Image.Type.Sliced;
            nbBorderImg.color = ColBurnishedGold;

            var nameBox = new GameObject("NamePlaque", typeof(RectTransform), typeof(Image));
            nameBox.transform.SetParent(nameBorder.transform, false);
            var nbRt = nameBox.GetComponent<RectTransform>();
            nbRt.anchorMin = Vector2.zero;
            nbRt.anchorMax = Vector2.one;
            nbRt.offsetMin = new Vector2(5f, 5f);
            nbRt.offsetMax = new Vector2(-5f, -5f);
            var nbImg = nameBox.GetComponent<Image>();
            nbImg.sprite = CreditsModal.GetRoundedPanelSprite();
            nbImg.type = Image.Type.Sliced;
            nbImg.color = ColDeepWood;

            _playerNameText = CreateText(nameBox.transform, "SUPPORTER NAME", 50f, new Color(1f, 0.90f, 0.34f, 1f), font);
            _playerNameText.outlineWidth = 0.18f;
            _playerNameText.outlineColor = new Color32(28, 10, 2, 255);

            // 4. Harmonious Warm Amber-Gold Equal Supporter Seal (centered pill, not stretched wall-to-wall)
            var pillRow = new GameObject("PillRow", typeof(RectTransform), typeof(LayoutElement));
            pillRow.transform.SetParent(innerGo.transform, false);
            pillRow.GetComponent<LayoutElement>().preferredHeight = 50f;

            var tierPill = new GameObject("SupporterSealPill", typeof(RectTransform), typeof(Image));
            tierPill.transform.SetParent(pillRow.transform, false);
            var tpRt = tierPill.GetComponent<RectTransform>();
            tpRt.anchorMin = new Vector2(0.5f, 0.5f);
            tpRt.anchorMax = new Vector2(0.5f, 0.5f);
            tpRt.sizeDelta = new Vector2(460f, 48f);
            var tpImg = tierPill.GetComponent<Image>();
            tpImg.sprite = CreditsModal.GetRoundedPillSprite();
            tpImg.type = Image.Type.Sliced;
            tpImg.color = ColSealAmber;
            _tierBadgeText = CreateText(tierPill.transform, "OFFICIAL INDIE SUPPORTER", 21f, new Color(1f, 0.97f, 0.86f, 1f), font);

            // 5. Subtle Golden Divider + Rank & Date Footer
            var rankGo = new GameObject("RankFooter", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
            rankGo.transform.SetParent(innerGo.transform, false);
            rankGo.GetComponent<LayoutElement>().preferredHeight = 32f;
            _memberRankText = rankGo.GetComponent<TextMeshProUGUI>();
            if (font != null) _memberRankText.font = font;
            _memberRankText.text = "HALL OF FAME  #1";
            _memberRankText.fontSize = 18f;
            _memberRankText.alignment = TextAlignmentOptions.Center;
            _memberRankText.color = ColInkBrown;
            _memberRankText.raycastTarget = false;

            // =================================================================
            // EXTERNAL ACTION BUTTONS ROW (Clean 2-button layout: DOWNLOAD PNG + CLOSE)
            // =================================================================
            var actionRow = new GameObject("BadgeActionsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            actionRow.transform.SetParent(_modalRoot.transform, false);
            var arRt = actionRow.GetComponent<RectTransform>();
            arRt.sizeDelta = new Vector2(620f, 68f);
            arRt.anchoredPosition = new Vector2(0f, -276f);
            var hlg = actionRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 28f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            CreateActionButton(actionRow.transform, "DOWNLOAD PNG", ColJungleEmerald, font, () => StartCoroutine(CaptureAndSaveOrShareRoutine(shareAfterSave: false)));
            CreateActionButton(actionRow.transform, "CLOSE", ColTerracottaClose, font, () =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Hide();
            });

            // Status Feedback Line
            var fbGo = new GameObject("StatusFeedback", typeof(RectTransform), typeof(TextMeshProUGUI));
            fbGo.transform.SetParent(_modalRoot.transform, false);
            var fbRt = fbGo.GetComponent<RectTransform>();
            fbRt.sizeDelta = new Vector2(980f, 42f);
            fbRt.anchoredPosition = new Vector2(0f, -342f);
            _statusFeedbackText = fbGo.GetComponent<TextMeshProUGUI>();
            if (font != null) _statusFeedbackText.font = font;
            _statusFeedbackText.text = "";
            _statusFeedbackText.fontSize = 20f;
            _statusFeedbackText.alignment = TextAlignmentOptions.Center;
            _statusFeedbackText.color = ColSoftGold;
            _statusFeedbackText.raycastTarget = false;

            _modalRoot.SetActive(false);
        }

        private IEnumerator CaptureAndSaveOrShareRoutine(bool shareAfterSave)
        {
            if (_isCapturing || _cardCaptureRect == null) yield break;
            _isCapturing = true;
            AudioManager.Instance?.PlayButtonClick();

            if (_statusFeedbackText != null) _statusFeedbackText.text = "";

            yield return new WaitForEndOfFrame();

            string savedPath = "";
            bool savedToGallery = false;
            try
            {
                Vector3[] corners = new Vector3[4];
                _cardCaptureRect.GetWorldCorners(corners);

                int xMin = Mathf.Clamp(Mathf.FloorToInt(corners[0].x), 0, Screen.width - 1);
                int yMin = Mathf.Clamp(Mathf.FloorToInt(corners[0].y), 0, Screen.height - 1);
                int xMax = Mathf.Clamp(Mathf.CeilToInt(corners[2].x), 1, Screen.width);
                int yMax = Mathf.Clamp(Mathf.CeilToInt(corners[2].y), 1, Screen.height);

                int w = Mathf.Max(64, xMax - xMin);
                int h = Mathf.Max(64, yMax - yMin);

                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(xMin, yMin, w, h), 0, 0);
                tex.Apply();

                byte[] pngBytes = tex.EncodeToPNG();
                Destroy(tex);

                string safeName = (_currentPatron != null && !string.IsNullOrEmpty(_currentPatron.DisplayName))
                    ? System.Text.RegularExpressions.Regex.Replace(_currentPatron.DisplayName, "[^a-zA-Z0-9_-]", "")
                    : "Supporter";
                if (string.IsNullOrEmpty(safeName)) safeName = "Supporter";

                string fileName = $"SmartVsClever_Badge_{safeName}.png";

                // Always save a copy in persistentDataPath
                savedPath = Path.Combine(Application.persistentDataPath, fileName);
                File.WriteAllBytes(savedPath, pngBytes);

#if UNITY_ANDROID && !UNITY_EDITOR
                // Save directly into Phone Gallery (Pictures/SmartVsClever) via Android MediaStore (Android 10-16+ safe!)
                savedToGallery = SavePngToAndroidGallery(pngBytes, fileName);
#else
                // On Desktop / Unity Editor: also save straight to Pictures or Desktop so user can find it immediately!
                try
                {
                    string picturesDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                    if (string.IsNullOrEmpty(picturesDir)) picturesDir = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    if (!string.IsNullOrEmpty(picturesDir))
                    {
                        string outDir = Path.Combine(picturesDir, "SmartVsClever");
                        Directory.CreateDirectory(outDir);
                        savedPath = Path.Combine(outDir, fileName);
                        File.WriteAllBytes(savedPath, pngBytes);
                        savedToGallery = true;
                    }
                }
                catch { }
#endif
                Debug.Log($"<color=#33FF66>[SupporterBadgeCardModal] Saved PNG badge -> {savedPath}</color>");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupporterBadgeCardModal] PNG capture error: {ex.Message}");
            }

            if (!string.IsNullOrEmpty(savedPath))
            {
                if (shareAfterSave)
                {
                    ShareBadgeNative(savedPath);
                    if (_statusFeedbackText != null) _statusFeedbackText.text = "BADGE SAVED & READY TO SHARE!";
                }
                else
                {
                    if (_statusFeedbackText != null)
                    {
                        _statusFeedbackText.text = savedToGallery
                            ? $"PNG SAVED TO PICTURES / GALLERY: {Path.GetFileName(savedPath)}"
                            : $"PNG SAVED: {Path.GetFileName(savedPath)}";
                    }
                }
            }
            else if (_statusFeedbackText != null)
            {
                _statusFeedbackText.text = "COULD NOT SAVE PNG. PLEASE TRY AGAIN.";
            }

            _isCapturing = false;
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static bool SavePngToAndroidGallery(byte[] pngBytes, string fileName)
        {
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var resolver = activity.Call<AndroidJavaObject>("getContentResolver"))
                using (var values = new AndroidJavaObject("android.content.ContentValues"))
                using (var mediaImages = new AndroidJavaClass("android.provider.MediaStore$Images$Media"))
                {
                    values.Call("put", "_display_name", fileName);
                    values.Call("put", "mime_type", "image/png");
                    values.Call("put", "relative_path", "Pictures/SmartVsClever");

                    var externalUri = mediaImages.GetStatic<AndroidJavaObject>("EXTERNAL_CONTENT_URI");
                    var imageUri = resolver.Call<AndroidJavaObject>("insert", externalUri, values);
                    if (imageUri != null)
                    {
                        using (var outStream = resolver.Call<AndroidJavaObject>("openOutputStream", imageUri))
                        {
                            if (outStream != null)
                            {
                                outStream.Call("write", pngBytes);
                                outStream.Call("flush");
                                outStream.Call("close");
                                return true;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupporterBadgeCardModal] MediaStore gallery save fallback: {ex.Message}");
            }
            return false;
        }
#endif

        private void ShareBadgeNative(string filePath)
        {
            string shareText = $"I'm an Official Supporter (#{_currentRank}) of Smart vs Clever! Come challenge me on Google Play!";

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var intentClass = new AndroidJavaClass("android.content.Intent"))
                using (var intentObj = new AndroidJavaObject("android.content.Intent"))
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var currentActivity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    intentObj.Call<AndroidJavaObject>("setAction", intentClass.GetStatic<string>("ACTION_SEND"));
                    intentObj.Call<AndroidJavaObject>("setType", "text/plain");
                    intentObj.Call<AndroidJavaObject>("putExtra", intentClass.GetStatic<string>("EXTRA_SUBJECT"), "Smart vs Clever — Official Supporter Badge");
                    intentObj.Call<AndroidJavaObject>("putExtra", intentClass.GetStatic<string>("EXTRA_TEXT"), shareText);

                    var chooser = intentClass.CallStatic<AndroidJavaObject>("createChooser", intentObj, "Share Your Supporter Badge");
                    currentActivity.Call("startActivity", chooser);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SupporterBadgeCardModal] Android Share warning: {ex.Message}");
                GUIUtility.systemCopyBuffer = shareText;
            }
#else
            GUIUtility.systemCopyBuffer = shareText;
            Debug.Log($"[SupporterBadgeCardModal] Saved PNG at {filePath} & copied share caption to clipboard!");
#endif
        }

        private static TextMeshProUGUI CreateText(Transform parent, string text, float maxFont, Color color, TMP_FontAsset font)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(14f, 4f);
            rt.offsetMax = new Vector2(-14f, -4f);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = maxFont;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 13f;
            tmp.fontSizeMax = maxFont;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void CreateActionButton(Transform parent, string label, Color bgColor, TMP_FontAsset font, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = CreditsModal.GetRoundedPillSprite();
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            var outl = go.AddComponent<Outline>();
            outl.effectColor = ColDeepWood;
            outl.effectDistance = new Vector2(2f, -2f);

            go.GetComponent<Button>().onClick.AddListener(onClick);

            var tmp = CreateText(go.transform, label, 21f, Color.white, font);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.outlineWidth = 0.14f;
            tmp.outlineColor = new Color32(36, 14, 2, 255);
        }

        private IEnumerator PopInRoutine(RectTransform target)
        {
            if (target == null) yield break;
            float elapsed = 0f;
            const float dur = 0.25f;
            target.localScale = Vector3.one * 0.80f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                target.localScale = Vector3.one * Mathf.LerpUnclamped(0.80f, 1f, eased);
                yield return null;
            }
            target.localScale = Vector3.one;
        }

        private static Sprite GetParchmentGradientSprite()
        {
            if (_parchmentGradientSprite != null) return _parchmentGradientSprite;
            const int w = 256;
            const int h = 256;
            const float radius = 18f;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color topCol = new Color(0.99f, 0.92f, 0.72f, 1f);
            Color botCol = new Color(0.93f, 0.79f, 0.50f, 1f);

            for (int y = 0; y < h; y++)
            {
                float v = y / (float)(h - 1);
                Color grad = Color.Lerp(botCol, topCol, v);
                for (int x = 0; x < w; x++)
                {
                    float dx = 0f;
                    float dy = 0f;
                    if (x < radius) dx = radius - x;
                    else if (x > w - 1 - radius) dx = x - (w - 1 - radius);
                    if (y < radius) dy = radius - y;
                    else if (y > h - 1 - radius) dy = y - (h - 1 - radius);

                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius - dist + 0.5f);
                    tex.SetPixel(x, y, new Color(grad.r, grad.g, grad.b, a));
                }
            }
            tex.Apply();
            _parchmentGradientSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return _parchmentGradientSprite;
        }

        private static Sprite GetSunburstSprite()
        {
            if (_sunburstSprite != null) return _sunburstSprite;
            const int sz = 256;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            float half = sz * 0.5f;

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r >= 1f) { tex.SetPixel(x, y, Color.clear); continue; }
                    float angle = Mathf.Atan2(dy, dx);
                    float rays = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle * 16f)), 2.2f);
                    float fade = Mathf.Pow(1f - r, 1.15f);
                    float alpha = Mathf.Clamp01((rays * 0.72f + 0.22f) * fade);
                    tex.SetPixel(x, y, new Color(1f, 0.88f, 0.36f, alpha));
                }
            }
            tex.Apply();
            _sunburstSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _sunburstSprite;
        }
    }
}

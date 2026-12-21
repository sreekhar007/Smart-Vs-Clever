using System;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using CleverVsSmart.Containers.SecureServices.Audio;
using CleverVsSmart.Containers.SecureServices.CloudData;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Native Jungle-Themed Hall of Fame & Indie Team Modal.
    /// - Reuses the game's real hand-crafted wooden frame & close button artwork when available,
    ///   paired with crisp procedural rounded 9-slice panels so nothing ever looks flat or boxy.
    /// - Treats every single supporter 100% equally (no money tiers or hierarchy).
    /// - Cleanly hides the parent Settings popup while open and restores it on close.
    /// </summary>
    public class CreditsModal : MonoBehaviour
    {
        public static CreditsModal Instance { get; private set; }
        public const string PrivacyPolicyUrl = "https://sreekhar007.github.io/Smart-Vs-Clever/privacy-policy.html";
        public static bool IsOpen => Instance != null &&
            ((Instance._modalRoot != null && Instance._modalRoot.activeInHierarchy) ||
             (Instance._sceneCreditsRoot != null && Instance._sceneCreditsRoot.activeInHierarchy));

        private Canvas _canvas;
        private GameObject _modalRoot;
        private RectTransform _windowRt;
        private Image _outerFrameImg;
        private Image _closeBtnImg;
        private GameObject _closeXFallbackText;
        private RectTransform _innerContentRoot;

        // Scene-mounted Credits popup support (mounts directly inside HomeSceen -> Credits -> RulesPopup -> Frame -> Border!)
        private GameObject _sceneCreditsRoot;
        private GameObject _sceneCreditsPopup;
        private Transform _sceneCreditsDim;
        private bool _usingSceneCreditsPopup = false;
        private Button _wiredSceneCrossBtn;
        private RectTransform _sceneFrameRt;
        private Vector3 _sceneFrameBaseScale = Vector3.zero;

        // Warm Jungle Wood & Soft Cream-Parchment Palette (matches Settings & Leaderboard artwork!)
        private static readonly Color ColWarmWoodBorder = new Color(0.76f, 0.36f, 0.08f, 1f);
        private static readonly Color ColDarkWoodOutline = new Color(0.36f, 0.16f, 0.04f, 1f);
        private static readonly Color ColCardOutline = new Color(0.74f, 0.42f, 0.12f, 0.85f);
        private static readonly Color ColParchmentBg = new Color(0.96f, 0.85f, 0.61f, 1f);
        private static readonly Color ColParchmentWell = new Color(0.99f, 0.94f, 0.78f, 0.96f);
        private static readonly Color ColCreamCard = new Color(0.99f, 0.92f, 0.72f, 0.94f);
        private static readonly Color ColCreamCardAlt = new Color(0.97f, 0.88f, 0.64f, 0.94f);
        private static readonly Color ColActiveTab = new Color(0.84f, 0.34f, 0.05f, 1f);
        private static readonly Color ColInactiveTab = new Color(0.76f, 0.48f, 0.18f, 0.95f);
        private static readonly Color ColGold = new Color(0.98f, 0.74f, 0.14f, 1f);
        private static readonly Color ColEmerald = new Color(0.16f, 0.68f, 0.24f, 1f);
        private static readonly Color ColCrimson = new Color(0.84f, 0.18f, 0.14f, 1f);
        private static readonly Color ColInkDark = new Color(0.28f, 0.12f, 0.03f, 1f);
        private static readonly Color ColInkAccent = new Color(0.68f, 0.24f, 0.03f, 1f);
        private static readonly Color ColInkSubtle = new Color(0.45f, 0.23f, 0.07f, 1f);

        // Shared crisp procedural rounded-corner 9-slice sprites
        private static Sprite _roundedPanelSprite;
        private static Sprite _roundedPillSprite;
        private static Sprite _circleSprite;

        // Optional hand-crafted sprites borrowed from Settings popup at runtime
        private Sprite _customFrameSprite;
        private Sprite _customCloseSprite;

        // Tabs
        private Image _hallTabImg;
        private Image _teamTabImg;
        private TextMeshProUGUI _hallTabLabel;
        private TextMeshProUGUI _teamTabLabel;

        // Views
        private GameObject _hallViewRoot;
        private GameObject _teamViewRoot;

        // Hall of Fame Dynamic UI
        private TMP_InputField _searchInput;
        private Transform _supportersScrollContent;
        private readonly List<GameObject> _spawnedRows = new List<GameObject>();
        private TextMeshProUGUI _countText;
        private TMP_FontAsset _font;

        private bool _isHallTabActive = true;
        private Action _onClosedCallback;

        // Dynamic Firebase Indie Team Credits (fetched from Firestore app_config/indie_team)
        private struct TeamCreditEntry
        {
            public string Role;
            public string Name;
            public string Subtitle;
        }

        private readonly List<TeamCreditEntry> _teamCredits = new List<TeamCreditEntry>
        {
            new TeamCreditEntry { Role = "PROGRAMMING, GAME DESIGN & SFX", Name = "Sreekhar", Subtitle = "Gameplay Architecture, Strategy Mechanics & Audio Design" },
            new TeamCreditEntry { Role = "ART & UI DESIGN", Name = "Vasishta", Subtitle = "Handcrafted Jungle Visuals, Boards & UI Elements" },
            new TeamCreditEntry { Role = "GAME PRODUCER & MARKETING", Name = "Jaswanth", Subtitle = "Game Production, Growth Strategy & Community Outreach" },
            new TeamCreditEntry { Role = "SPECIAL THANKS", Name = "Our Families, Testers & Every Supporter", Subtitle = "Every supporter — big or small — keeps our indie journey alive!" }
        };
        private readonly List<GameObject> _spawnedTeamCards = new List<GameObject>();
        private float _lastTeamFetchTime = -9999f;
        private bool _isFetchingTeamCredits = false;
        private const float TeamCreditsCacheTtlSeconds = 600f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null)
            {
                var go = new GameObject("[CreditsModal]");
                go.AddComponent<CreditsModal>();
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            BuildUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Supplies the game's real hand-crafted wooden frame & red X button sprites
        /// from the Settings popup so Hall of Fame looks 100% native to the art style.
        /// </summary>
        public void ApplyThemeSprites(Sprite woodFrameSprite, Sprite redCloseSprite)
        {
            if (woodFrameSprite != null) _customFrameSprite = woodFrameSprite;
            if (redCloseSprite != null) _customCloseSprite = redCloseSprite;
            RefreshFrameSprites();
        }

        private void EnsureUIIntact()
        {
            // If _innerContentRoot was previously reparented into a scene popup that got unloaded,
            // rebuild the modal UI cleanly so Credits / Hall of Fame can NEVER open blank!
            if (_modalRoot == null || _innerContentRoot == null)
            {
                if (_modalRoot != null)
                {
                    Destroy(_modalRoot);
                    _modalRoot = null;
                }
                _innerContentRoot = null;
                _spawnedRows.Clear();
                _spawnedTeamCards.Clear();
                BuildUI();
            }
        }

        /// <summary>
        /// Mounts the Hall of Fame & Indie Team UI directly inside the scene's hand-crafted
        /// 'Credits -> RulesPopup -> Frame -> Border' popup (zero procedural outer box!).
        /// </summary>
        public void ShowInScenePopup(GameObject creditsRoot, GameObject creditsPopup, Transform borderTransform, Button crossButton, Transform dimBackdrop, bool openPatronsTab = true, Action onClosed = null)
        {
            EnsureUIIntact();

            _onClosedCallback = onClosed;
            _sceneCreditsRoot = creditsRoot;
            _sceneCreditsPopup = creditsPopup;
            _sceneCreditsDim = dimBackdrop;
            _usingSceneCreditsPopup = (creditsPopup != null && borderTransform != null);

            if (!_usingSceneCreditsPopup)
            {
                Show(openPatronsTab, onClosed);
                return;
            }

            // Ensure fallback overlay stays hidden
            if (_modalRoot != null) _modalRoot.SetActive(false);

            // Activate the hand-crafted Credits popup
            if (_sceneCreditsRoot != null && !_sceneCreditsRoot.activeSelf) _sceneCreditsRoot.SetActive(true);
            if (_sceneCreditsDim != null) _sceneCreditsDim.gameObject.SetActive(true);
            _sceneCreditsPopup.SetActive(true);

            // Wire the scene's own red X ('cross') button cleanly to Hide()
            if (crossButton != null && _wiredSceneCrossBtn != crossButton)
            {
                _wiredSceneCrossBtn = crossButton;
                crossButton.onClick.RemoveAllListeners();
                crossButton.onClick.AddListener(() =>
                {
                    AudioManager.Instance?.PlayButtonClick();
                    Hide(invokeOnClosed: true);
                });
            }

            // Reparent our inner content container directly into Border with exact 1:1 unstretched canvas sizing!
            if (_innerContentRoot != null)
            {
                _innerContentRoot.SetParent(borderTransform, false);

                var borderRt = borderTransform.GetComponent<RectTransform>();
                var rootCanvas = borderTransform.GetComponentInParent<Canvas>(true);
                float canvasScaleX = (rootCanvas != null && Mathf.Abs(rootCanvas.transform.lossyScale.x) > 0.0001f) ? Mathf.Abs(rootCanvas.transform.lossyScale.x) : 1f;
                float canvasScaleY = (rootCanvas != null && Mathf.Abs(rootCanvas.transform.lossyScale.y) > 0.0001f) ? Mathf.Abs(rootCanvas.transform.lossyScale.y) : 1f;

                float relX = Mathf.Max(0.01f, Mathf.Abs(borderTransform.lossyScale.x) / canvasScaleX);
                float relY = Mathf.Max(0.01f, Mathf.Abs(borderTransform.lossyScale.y) / canvasScaleY);

                float parentW = borderRt != null ? Mathf.Max(10f, borderRt.rect.width) : 100f;
                float parentH = borderRt != null ? Mathf.Max(10f, borderRt.rect.height) : 100f;
                float realW = parentW * relX;
                float realH = parentH * relY;

                _innerContentRoot.anchorMin = new Vector2(0.5f, 0.5f);
                _innerContentRoot.anchorMax = new Vector2(0.5f, 0.5f);
                _innerContentRoot.pivot = new Vector2(0.5f, 0.5f);
                // Center dead-middle inside the parchment opening (equal margins on top, bottom, left, right!)
                _innerContentRoot.anchoredPosition = new Vector2(parentW * 0.006f, parentH * 0.028f);
                _innerContentRoot.localScale = new Vector3(1f / relX, 1f / relY, 1f);
                _innerContentRoot.sizeDelta = new Vector2(realW * 0.71f, realH * 0.66f);

                // Make InnerParchment transparent so the artist's real textured parchment shows natively!
                var ipImg = _innerContentRoot.GetComponent<Image>();
                if (ipImg != null) ipImg.color = new Color(1f, 1f, 1f, 0f);

                // Keep the scene's red 'cross' button on top of our content!
                if (crossButton != null) crossButton.transform.SetAsLastSibling();
            }

            // Add a sleek matching wooden Header Ribbon on the top beam if not already present
            EnsureSceneHeaderRibbon(borderTransform);

            // Pop-in animation preserving Frame's exact original localScale (never force Vector3.one!)
            var frameRt = borderTransform.parent != null ? borderTransform.parent.GetComponent<RectTransform>() : borderTransform.GetComponent<RectTransform>();
            if (frameRt != null)
            {
                if (_sceneFrameRt != frameRt || _sceneFrameBaseScale == Vector3.zero)
                {
                    _sceneFrameRt = frameRt;
                    _sceneFrameBaseScale = frameRt.localScale;
                }
                StartCoroutine(PopInRoutine(frameRt, _sceneFrameBaseScale));
            }

            SwitchTab(openPatronsTab);
            RefreshSupporterList(_searchInput != null ? _searchInput.text : "");

            if (CommunityPatronService.Instance != null)
            {
                _ = RefreshFromCloudLiveAsync();
            }
            _ = FetchDynamicTeamCreditsAsync();
        }

        private void EnsureSceneHeaderRibbon(Transform borderTransform)
        {
            if (borderTransform == null) return;
            Transform existing = borderTransform.Find("__CreditsHeaderRibbon");
            if (existing != null)
            {
                existing.SetAsLastSibling();
                if (_wiredSceneCrossBtn != null) _wiredSceneCrossBtn.transform.SetAsLastSibling();
                return;
            }

            var borderRt = borderTransform.GetComponent<RectTransform>();
            var rootCanvas = borderTransform.GetComponentInParent<Canvas>(true);
            float canvasScaleX = (rootCanvas != null && Mathf.Abs(rootCanvas.transform.lossyScale.x) > 0.0001f) ? Mathf.Abs(rootCanvas.transform.lossyScale.x) : 1f;
            float canvasScaleY = (rootCanvas != null && Mathf.Abs(rootCanvas.transform.lossyScale.y) > 0.0001f) ? Mathf.Abs(rootCanvas.transform.lossyScale.y) : 1f;

            float relX = Mathf.Max(0.01f, Mathf.Abs(borderTransform.lossyScale.x) / canvasScaleX);
            float relY = Mathf.Max(0.01f, Mathf.Abs(borderTransform.lossyScale.y) / canvasScaleY);
            float parentH = borderRt != null ? Mathf.Max(10f, borderRt.rect.height) : 100f;

            var hdr = new GameObject("__CreditsHeaderRibbon", typeof(RectTransform), typeof(Image));
            hdr.transform.SetParent(borderTransform, false);
            var hRt = hdr.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0.5f, 0.5f);
            hRt.anchorMax = new Vector2(0.5f, 0.5f);
            hRt.pivot = new Vector2(0.5f, 0.5f);
            hRt.anchoredPosition = new Vector2(0f, parentH * 0.44f);
            hRt.localScale = new Vector3(1f / relX, 1f / relY, 1f);
            hRt.sizeDelta = new Vector2(500f, 62f);

            var hImg = hdr.GetComponent<Image>();
            hImg.sprite = GetRoundedPillSprite();
            hImg.type = Image.Type.Sliced;
            hImg.color = ColActiveTab;
            var hOut = hdr.AddComponent<Outline>();
            hOut.effectColor = ColDarkWoodOutline;
            hOut.effectDistance = new Vector2(3f, -3f);

            var hTxt = CreateText(hdr.transform, "HALL OF FAME & TEAM", 28f, Color.white, TextAlignmentOptions.Center);
            hTxt.outlineWidth = 0.18f;
            hTxt.outlineColor = new Color32(48, 18, 4, 255);

            if (_wiredSceneCrossBtn != null) _wiredSceneCrossBtn.transform.SetAsLastSibling();
        }

        public void Show(bool openPatronsTab = true, Action onClosed = null)
        {
            EnsureUIIntact();

            _usingSceneCreditsPopup = false;
            _onClosedCallback = onClosed;

            // Restore _innerContentRoot back to our fallback Window if it was previously mounted in a scene popup
            if (_innerContentRoot != null && _windowRt != null && _innerContentRoot.parent != _windowRt)
            {
                _innerContentRoot.SetParent(_windowRt, false);
                _innerContentRoot.anchorMin = Vector2.zero;
                _innerContentRoot.anchorMax = Vector2.one;
                _innerContentRoot.pivot = new Vector2(0.5f, 0.5f);
                _innerContentRoot.localScale = Vector3.one;
                _innerContentRoot.offsetMin = new Vector2(126f, 94f);
                _innerContentRoot.offsetMax = new Vector2(-126f, -96f);
                var ipImg = _innerContentRoot.GetComponent<Image>();
                if (ipImg != null) ipImg.color = new Color(ColParchmentBg.r, ColParchmentBg.g, ColParchmentBg.b, 0.92f);
            }

            RefreshFrameSprites();

            _modalRoot.SetActive(true);
            if (_windowRt != null) StartCoroutine(PopInRoutine(_windowRt, Vector3.one));

            SwitchTab(openPatronsTab);
            RefreshSupporterList(_searchInput != null ? _searchInput.text : "");

            if (CommunityPatronService.Instance != null)
            {
                _ = RefreshFromCloudLiveAsync();
            }
            _ = FetchDynamicTeamCreditsAsync();
        }

        public void Hide(bool invokeOnClosed = true)
        {
            if (_usingSceneCreditsPopup)
            {
                // Reparent _innerContentRoot safely back into DontDestroyOnLoad _windowRt so scene unloads never destroy it!
                if (_innerContentRoot != null && _windowRt != null && _innerContentRoot.parent != _windowRt)
                {
                    _innerContentRoot.SetParent(_windowRt, false);
                }
                if (_sceneCreditsPopup != null) _sceneCreditsPopup.SetActive(false);
                if (_sceneCreditsDim != null) _sceneCreditsDim.gameObject.SetActive(false);
                _usingSceneCreditsPopup = false;
            }

            if (_modalRoot != null) _modalRoot.SetActive(false);

            var cb = _onClosedCallback;
            _onClosedCallback = null;
            if (invokeOnClosed) cb?.Invoke();
        }

        private async System.Threading.Tasks.Task RefreshFromCloudLiveAsync()
        {
            await CommunityPatronService.Instance.FetchPatronsFromCloudAsync(forceRefresh: true);
            bool isOpen = (_modalRoot != null && _modalRoot.activeSelf) ||
                          (_usingSceneCreditsPopup && _sceneCreditsPopup != null && _sceneCreditsPopup.activeInHierarchy);
            if (isOpen)
            {
                UpdateTabLabels();
                if (_isHallTabActive)
                {
                    RefreshSupporterList(_searchInput != null ? _searchInput.text : "");
                }
            }
        }

        private void RefreshFrameSprites()
        {
            if (_outerFrameImg != null)
            {
                if (_customFrameSprite != null)
                {
                    _outerFrameImg.sprite = _customFrameSprite;
                    _outerFrameImg.type = Image.Type.Simple;
                    _outerFrameImg.preserveAspect = false;
                    _outerFrameImg.color = Color.white;
                }
                else
                {
                    _outerFrameImg.sprite = GetRoundedPanelSprite();
                    _outerFrameImg.type = Image.Type.Sliced;
                    _outerFrameImg.color = ColWarmWoodBorder;
                }
            }

            if (_closeBtnImg != null)
            {
                if (_customCloseSprite != null)
                {
                    _closeBtnImg.sprite = _customCloseSprite;
                    _closeBtnImg.type = Image.Type.Simple;
                    _closeBtnImg.preserveAspect = true;
                    _closeBtnImg.color = Color.white;
                    if (_closeXFallbackText != null) _closeXFallbackText.SetActive(false);
                }
                else
                {
                    _closeBtnImg.sprite = GetCircleSprite();
                    _closeBtnImg.type = Image.Type.Simple;
                    _closeBtnImg.color = ColCrimson;
                    if (_closeXFallbackText != null) _closeXFallbackText.SetActive(true);
                }
            }
        }

        private IEnumerator PopInRoutine(RectTransform rt, Vector3 targetScale)
        {
            float elapsed = 0f;
            const float dur = 0.24f;
            Vector3 startScale = targetScale * 0.84f;
            rt.localScale = startScale;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                rt.localScale = Vector3.LerpUnclamped(startScale, targetScale, eased);
                yield return null;
            }
            rt.localScale = targetScale;
        }

        #region Tab Switching

        private void SwitchTab(bool toHallOfFame)
        {
            _isHallTabActive = toHallOfFame;

            if (_hallViewRoot != null) _hallViewRoot.SetActive(toHallOfFame);
            if (_teamViewRoot != null) _teamViewRoot.SetActive(!toHallOfFame);

            if (_hallTabImg != null) _hallTabImg.color = toHallOfFame ? ColActiveTab : ColInactiveTab;
            if (_teamTabImg != null) _teamTabImg.color = !toHallOfFame ? ColActiveTab : ColInactiveTab;

            UpdateTabLabels();

            if (toHallOfFame)
            {
                RefreshSupporterList(_searchInput != null ? _searchInput.text : "");
            }
        }

        private void UpdateTabLabels()
        {
            int count = CommunityPatronService.Instance != null ? CommunityPatronService.Instance.CachedPatrons.Count : 0;
            string hallLabel = count > 0 ? $"HALL OF FAME ({count})" : "HALL OF FAME";

            if (_hallTabLabel != null)
            {
                _hallTabLabel.text = _isHallTabActive
                    ? $"<color=#FFFFFF>{hallLabel}</color>"
                    : $"<color=#FFF3D6>{hallLabel}</color>";
            }
            if (_teamTabLabel != null)
            {
                _teamTabLabel.text = !_isHallTabActive
                    ? "<color=#FFFFFF>INDIE TEAM</color>"
                    : "<color=#FFF3D6>INDIE TEAM</color>";
            }
        }

        #endregion

        #region Hall of Fame List (100% Equal Supporters)

        public void RefreshSupporterList(string searchQuery)
        {
            foreach (var go in _spawnedRows)
            {
                if (go != null) Destroy(go);
            }
            _spawnedRows.Clear();

            if (_supportersScrollContent == null) return;

            var supporters = CommunityPatronService.Instance != null
                ? CommunityPatronService.Instance.SearchPatrons(searchQuery)
                : new List<CommunityPatronModel>();

            if (_countText != null)
            {
                if (supporters.Count == 0 && string.IsNullOrWhiteSpace(searchQuery))
                    _countText.text = "Every supporter is equal — be the first to shine here!";
                else if (supporters.Count == 0)
                    _countText.text = $"No supporters matching \"{searchQuery}\"";
                else if (supporters.Count == 1)
                    _countText.text = "1 proud supporter helping keep our servers alive:";
                else
                    _countText.text = $"{supporters.Count} proud supporters — all honored equally:";
            }

            if (supporters.Count == 0)
            {
                _spawnedRows.Add(CreateEmptyStateCard(_supportersScrollContent, string.IsNullOrWhiteSpace(searchQuery)));
                return;
            }

            for (int i = 0; i < supporters.Count; i++)
            {
                _spawnedRows.Add(CreateSupporterRow(_supportersScrollContent, supporters[i], i + 1));
            }
        }

        private GameObject CreateEmptyStateCard(Transform parent, bool isListEmpty)
        {
            var card = new GameObject("EmptyStateCard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            card.transform.SetParent(parent, false);
            card.GetComponent<LayoutElement>().preferredHeight = 140f;

            var img = card.GetComponent<Image>();
            img.sprite = GetRoundedPanelSprite();
            img.type = Image.Type.Sliced;
            img.color = new Color(0.95f, 0.85f, 0.62f, 0.9f);

            string msg = isListEmpty
                ? "OUR HALL OF FAME IS READY FOR YOU!\n<size=18><color=#5B2B08>Every contribution — big or small — earns the exact same\nOfficial Supporter golden badge & permanent Hall of Fame spot.</color></size>"
                : "NO MATCHING NAME FOUND\n<size=18><color=#5B2B08>Try searching a different player name.</color></size>";

            var tmp = CreateText(card.transform, msg, 22f, new Color(0.55f, 0.20f, 0.03f, 1f), TextAlignmentOptions.Center);
            tmp.textWrappingMode = TextWrappingModes.Normal;
            return card;
        }

        private GameObject CreateSupporterRow(Transform parent, CommunityPatronModel p, int index)
        {
            var rowGo = new GameObject("SupporterRow_" + p.DisplayName, typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            rowGo.transform.SetParent(parent, false);

            var le = rowGo.GetComponent<LayoutElement>();
            le.preferredHeight = 62f;
            le.minHeight = 62f;

            var img = rowGo.GetComponent<Image>();
            img.sprite = GetRoundedPillSprite();
            img.type = Image.Type.Sliced;
            img.color = (index % 2 == 0) ? ColCreamCardAlt : ColCreamCard;

            var rowOut = rowGo.AddComponent<Outline>();
            rowOut.effectColor = ColCardOutline;
            rowOut.effectDistance = new Vector2(1.5f, -1.5f);

            var hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(22, 16, 8, 8);
            hlg.spacing = 14f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;

            // Left: Rank + Equal Supporter Name (high-contrast warm wood ink on cream parchment!)
            var nameBox = new GameObject("NameSlot", typeof(RectTransform), typeof(LayoutElement));
            nameBox.transform.SetParent(rowGo.transform, false);
            var nameLe = nameBox.GetComponent<LayoutElement>();
            nameLe.flexibleWidth = 1f;
            nameLe.minWidth = 220f;

            var nameTmp = CreateText(nameBox.transform, $"<color=#B84405>#{index}</color>   <color=#3A1704>{p.DisplayName}</color>", 22f, ColInkDark, TextAlignmentOptions.Left);
            nameTmp.enableAutoSizing = true;
            nameTmp.fontSizeMin = 15f;
            nameTmp.fontSizeMax = 22f;

            // Middle: Uniform Equal Supporter Pill (warm caramel-amber — 100% equal for everyone!)
            var tagGo = new GameObject("EqualSupporterPill", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            tagGo.transform.SetParent(rowGo.transform, false);
            var tagLe = tagGo.GetComponent<LayoutElement>();
            tagLe.preferredWidth = 205f;
            tagLe.minWidth = 190f;

            var tagImg = tagGo.GetComponent<Image>();
            tagImg.sprite = GetRoundedPillSprite();
            tagImg.type = Image.Type.Sliced;
            tagImg.color = new Color(0.80f, 0.46f, 0.10f, 1f);

            var tagTxt = CreateText(tagGo.transform, "OFFICIAL SUPPORTER", 14f, new Color(1f, 0.97f, 0.88f, 1f), TextAlignmentOptions.Center);
            tagTxt.enableAutoSizing = true;
            tagTxt.fontSizeMin = 11f;
            tagTxt.fontSizeMax = 14f;

            // Right: Glossy Rounded BADGE Button (Download & Share Certificate)
            var badgeBtnGo = new GameObject("GetBadgeBtn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            badgeBtnGo.transform.SetParent(rowGo.transform, false);
            var bbLe = badgeBtnGo.GetComponent<LayoutElement>();
            bbLe.preferredWidth = 118f;
            bbLe.minWidth = 112f;

            var bbImg = badgeBtnGo.GetComponent<Image>();
            bbImg.sprite = GetRoundedPillSprite();
            bbImg.type = Image.Type.Sliced;
            bbImg.color = ColGold;

            var capturedSupporter = p;
            int capturedRank = index;
            badgeBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                SupporterBadgeCardModal.ShowForPatron(capturedSupporter, capturedRank);
            });

            var btnLbl = CreateText(badgeBtnGo.transform, "BADGE", 16f, ColInkDark, TextAlignmentOptions.Center);
            btnLbl.raycastTarget = false;

            return rowGo;
        }

        #endregion

        #region UI Construction (Native Jungle Wood & Parchment)

        private void BuildUI()
        {
            _font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;

            var canvasGo = new GameObject("CreditsCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 140;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Warm Dark Jungle Backdrop (tap outside to close cleanly)
            _modalRoot = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRt = _modalRoot.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.05f, 0.025f, 0.01f, 0.78f);
            _modalRoot.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Hide();
            });

            // Main Jungle Wooden Frame (Balanced footprint matching Settings popup: 1120 x 760)
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalRoot.transform, false);
            _windowRt = winGo.GetComponent<RectTransform>();
            _windowRt.sizeDelta = new Vector2(1120f, 760f);
            _windowRt.anchoredPosition = new Vector2(0f, -8f);
            _outerFrameImg = winGo.GetComponent<Image>();
            _outerFrameImg.sprite = GetRoundedPanelSprite();
            _outerFrameImg.type = Image.Type.Sliced;
            _outerFrameImg.color = ColWarmWoodBorder;

            // Inner Content Area (tucked strictly INSIDE the wooden beams & corner bolts!)
            var innerParchment = new GameObject("InnerParchment", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            innerParchment.transform.SetParent(winGo.transform, false);
            var ipRt = innerParchment.GetComponent<RectTransform>();
            _innerContentRoot = ipRt;
            ipRt.anchorMin = Vector2.zero;
            ipRt.anchorMax = Vector2.one;
            ipRt.offsetMin = new Vector2(126f, 94f);
            ipRt.offsetMax = new Vector2(-126f, -96f);

            var ipImg = innerParchment.GetComponent<Image>();
            ipImg.sprite = GetRoundedPanelSprite();
            ipImg.type = Image.Type.Sliced;
            ipImg.color = new Color(ColParchmentBg.r, ColParchmentBg.g, ColParchmentBg.b, 0.92f);

            var mainVlg = innerParchment.GetComponent<VerticalLayoutGroup>();
            mainVlg.padding = new RectOffset(20, 20, 14, 14);
            mainVlg.spacing = 12f;
            mainVlg.childAlignment = TextAnchor.MiddleCenter;
            mainVlg.childControlWidth = true;
            mainVlg.childControlHeight = true;
            mainVlg.childForceExpandWidth = true;
            mainVlg.childForceExpandHeight = false;

            // Overlapping Glossy Wooden Header Ribbon (sits cleanly on the top wood beam)
            var headerGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(winGo.transform, false);
            var hRt = headerGo.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0.5f, 1f);
            hRt.anchorMax = new Vector2(0.5f, 1f);
            hRt.pivot = new Vector2(0.5f, 0.5f);
            hRt.sizeDelta = new Vector2(560f, 68f);
            hRt.anchoredPosition = new Vector2(0f, -44f);
            var hImg = headerGo.GetComponent<Image>();
            hImg.sprite = GetRoundedPillSprite();
            hImg.type = Image.Type.Sliced;
            hImg.color = ColActiveTab;
            var hdrOut = headerGo.AddComponent<Outline>();
            hdrOut.effectColor = ColDarkWoodOutline;
            hdrOut.effectDistance = new Vector2(3f, -3f);

            var hdrTxt = CreateText(headerGo.transform, "HALL OF FAME & TEAM", 30f, Color.white, TextAlignmentOptions.Center);
            hdrTxt.outlineWidth = 0.18f;
            hdrTxt.outlineColor = new Color32(48, 18, 4, 255);

            // Top-Right Round Red X Close Button (sits right on the top-right wooden corner!)
            var closeBtnGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeBtnGo.transform.SetParent(winGo.transform, false);
            var clbRt = closeBtnGo.GetComponent<RectTransform>();
            clbRt.anchorMin = new Vector2(1f, 1f);
            clbRt.anchorMax = new Vector2(1f, 1f);
            clbRt.pivot = new Vector2(0.5f, 0.5f);
            clbRt.sizeDelta = new Vector2(78f, 78f);
            clbRt.anchoredPosition = new Vector2(-84f, -64f);

            _closeBtnImg = closeBtnGo.GetComponent<Image>();
            _closeBtnImg.sprite = GetCircleSprite();
            _closeBtnImg.color = ColCrimson;

            closeBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Hide();
            });
            var closeTmp = CreateText(closeBtnGo.transform, "X", 32f, Color.white, TextAlignmentOptions.Center);
            closeTmp.raycastTarget = false;
            _closeXFallbackText = closeTmp.gameObject;

            // -------------------------------------------------------------
            // 1. ROUNDED TAB BAR (HALL OF FAME | INDIE TEAM) — fixed sleek height!
            // -------------------------------------------------------------
            var tabsRow = new GameObject("TabsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            tabsRow.transform.SetParent(innerParchment.transform, false);
            var tabsLe = tabsRow.GetComponent<LayoutElement>();
            tabsLe.minHeight = 50f;
            tabsLe.preferredHeight = 50f;
            tabsLe.flexibleHeight = 0f;
            var tabsHlg = tabsRow.GetComponent<HorizontalLayoutGroup>();
            tabsHlg.spacing = 14f;
            tabsHlg.childControlWidth = true;
            tabsHlg.childControlHeight = true;
            tabsHlg.childForceExpandWidth = true;
            tabsHlg.childForceExpandHeight = true;

            _hallTabImg = CreateTabButton(tabsRow.transform, "HallTabBtn", "HALL OF FAME", out _hallTabLabel, () =>
            {
                AudioManager.Instance?.PlayButtonClick();
                SwitchTab(true);
            });
            _teamTabImg = CreateTabButton(tabsRow.transform, "TeamTabBtn", "INDIE TEAM", out _teamTabLabel, () =>
            {
                AudioManager.Instance?.PlayButtonClick();
                SwitchTab(false);
            });

            // -------------------------------------------------------------
            // 2. VIEW A: HALL OF FAME (Flexible height — zero dead space!)
            // -------------------------------------------------------------
            _hallViewRoot = new GameObject("HallViewRoot", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            _hallViewRoot.transform.SetParent(innerParchment.transform, false);
            var hvrLe = _hallViewRoot.GetComponent<LayoutElement>();
            hvrLe.flexibleHeight = 1f;
            var hvrVlg = _hallViewRoot.GetComponent<VerticalLayoutGroup>();
            hvrVlg.spacing = 10f;
            hvrVlg.childControlWidth = true;
            hvrVlg.childControlHeight = true;
            hvrVlg.childForceExpandWidth = true;
            hvrVlg.childForceExpandHeight = false;

            // Rounded Cream/Wood Search Input Pill
            var searchBoxGo = new GameObject("SearchBox", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            searchBoxGo.transform.SetParent(_hallViewRoot.transform, false);
            var sbLe = searchBoxGo.GetComponent<LayoutElement>();
            sbLe.minHeight = 46f;
            sbLe.preferredHeight = 46f;
            sbLe.flexibleHeight = 0f;
            var sbImg = searchBoxGo.GetComponent<Image>();
            sbImg.sprite = GetRoundedPillSprite();
            sbImg.type = Image.Type.Sliced;
            sbImg.color = ColParchmentWell;
            var sbOut = searchBoxGo.AddComponent<Outline>();
            sbOut.effectColor = new Color(0.55f, 0.28f, 0.08f, 0.75f);
            sbOut.effectDistance = new Vector2(2f, -2f);

            var inputGo = new GameObject("InputField", typeof(RectTransform), typeof(TMP_InputField));
            inputGo.transform.SetParent(searchBoxGo.transform, false);
            var ifRt = inputGo.GetComponent<RectTransform>();
            ifRt.anchorMin = Vector2.zero;
            ifRt.anchorMax = Vector2.one;
            ifRt.offsetMin = new Vector2(20f, 4f);
            ifRt.offsetMax = new Vector2(-20f, -4f);

            _searchInput = inputGo.GetComponent<TMP_InputField>();
            var txtTmp = CreateText(inputGo.transform, "", 20f, ColInkDark, TextAlignmentOptions.Left);
            _searchInput.textComponent = txtTmp;
            var phTmp = CreateText(inputGo.transform, "Search your name in Hall of Fame...", 19f, new Color(0.52f, 0.34f, 0.18f, 0.85f), TextAlignmentOptions.Left);
            _searchInput.placeholder = phTmp;
            _searchInput.onValueChanged.AddListener(RefreshSupporterList);

            // Count / Equal Treatment Line
            var countGo = new GameObject("CountLine", typeof(RectTransform), typeof(LayoutElement));
            countGo.transform.SetParent(_hallViewRoot.transform, false);
            var cntLe = countGo.GetComponent<LayoutElement>();
            cntLe.minHeight = 26f;
            cntLe.preferredHeight = 26f;
            cntLe.flexibleHeight = 0f;
            _countText = CreateText(countGo.transform, "Proud community supporters:", 17f, ColInkDark, TextAlignmentOptions.Left);

            // Scrollable Parchment Well (Fills remaining height cleanly!)
            var scrollWell = new GameObject("ScrollWell", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollWell.transform.SetParent(_hallViewRoot.transform, false);
            scrollWell.GetComponent<LayoutElement>().flexibleHeight = 1f;
            var swImg = scrollWell.GetComponent<Image>();
            swImg.sprite = GetRoundedPanelSprite();
            swImg.type = Image.Type.Sliced;
            swImg.color = new Color(0.84f, 0.62f, 0.28f, 0.26f);

            var scroll = scrollWell.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 28f;

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            viewportGo.transform.SetParent(scrollWell.transform, false);
            var vpRt = viewportGo.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(10f, 10f);
            vpRt.offsetMax = new Vector2(-10f, -10f);
            viewportGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.001f);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var cRt = contentGo.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f);
            cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            cRt.sizeDelta = Vector2.zero;

            var cVlg = contentGo.GetComponent<VerticalLayoutGroup>();
            cVlg.spacing = 8f;
            cVlg.childControlWidth = true;
            cVlg.childControlHeight = true;
            cVlg.childForceExpandWidth = true;
            cVlg.childForceExpandHeight = false;

            contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = vpRt;
            scroll.content = cRt;
            _supportersScrollContent = contentGo.transform;

            // Compact Bottom CTA Row: Support Indie Team + Privacy Policy (matches Jungle Carved-Wood aesthetic)
            var ctaRow = new GameObject("CtaRow", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            ctaRow.transform.SetParent(_hallViewRoot.transform, false);
            var ctaRowLe = ctaRow.GetComponent<LayoutElement>();
            ctaRowLe.minHeight = 50f;
            ctaRowLe.preferredHeight = 50f;
            ctaRowLe.flexibleHeight = 0f;
            var ctaHlg = ctaRow.GetComponent<HorizontalLayoutGroup>();
            ctaHlg.spacing = 14f;
            ctaHlg.padding = new RectOffset(8, 8, 2, 2);
            ctaHlg.childAlignment = TextAnchor.MiddleCenter;
            ctaHlg.childControlWidth = true;
            ctaHlg.childControlHeight = true;
            ctaHlg.childForceExpandWidth = false;
            ctaHlg.childForceExpandHeight = true;

            var ctaBtnGo = new GameObject("SupportCtaBtn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            ctaBtnGo.transform.SetParent(ctaRow.transform, false);
            var ctaLe = ctaBtnGo.GetComponent<LayoutElement>();
            ctaLe.flexibleWidth = 1f;
            ctaLe.minWidth = 300f;
            var ctaImg = ctaBtnGo.GetComponent<Image>();
            ctaImg.sprite = GetRoundedPillSprite();
            ctaImg.type = Image.Type.Sliced;
            ctaImg.color = ColEmerald;
            var ctaOut = ctaBtnGo.AddComponent<Outline>();
            ctaOut.effectColor = ColDarkWoodOutline;
            ctaOut.effectDistance = new Vector2(2f, -2f);

            ctaBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Hide(invokeOnClosed: true);
            });
            var ctaTxt = CreateText(ctaBtnGo.transform, "+ SUPPORT OUR INDIE TEAM", 18f, Color.white, TextAlignmentOptions.Center);
            ctaTxt.raycastTarget = false;

            CreatePrivacyPolicyButton(ctaRow.transform, preferredWidth: 230f, preferredHeight: 46f);

            // -------------------------------------------------------------
            // 3. VIEW B: INDIE TEAM CREDITS (Clean parent padding & spacing inside parchment!)
            // -------------------------------------------------------------
            _teamViewRoot = new GameObject("TeamViewRoot", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            _teamViewRoot.transform.SetParent(innerParchment.transform, false);
            _teamViewRoot.GetComponent<LayoutElement>().flexibleHeight = 1f;
            var tvrVlg = _teamViewRoot.GetComponent<VerticalLayoutGroup>();
            tvrVlg.padding = new RectOffset(16, 16, 10, 14);
            tvrVlg.spacing = 14f;
            tvrVlg.childAlignment = TextAnchor.MiddleCenter;
            tvrVlg.childControlWidth = true;
            tvrVlg.childControlHeight = true;
            tvrVlg.childForceExpandWidth = true;
            tvrVlg.childForceExpandHeight = true;

            RebuildTeamCards();

            _modalRoot.SetActive(false);
        }

        private void RebuildTeamCards()
        {
            if (_teamViewRoot == null) return;
            foreach (var go in _spawnedTeamCards)
            {
                if (go != null) Destroy(go);
            }
            _spawnedTeamCards.Clear();

            for (int i = 0; i < _teamCredits.Count; i++)
            {
                var c = _teamCredits[i];
                _spawnedTeamCards.Add(CreateCreditCard(_teamViewRoot.transform, c.Role, c.Name, c.Subtitle));
            }

            // Always show Privacy Policy link at the bottom of the Indie Team / Credits tab too
            var privacyFooter = new GameObject("PrivacyPolicyFooter", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            privacyFooter.transform.SetParent(_teamViewRoot.transform, false);
            var pfLe = privacyFooter.GetComponent<LayoutElement>();
            pfLe.minHeight = 50f;
            pfLe.preferredHeight = 50f;
            pfLe.flexibleHeight = 0f;
            var pfHlg = privacyFooter.GetComponent<HorizontalLayoutGroup>();
            pfHlg.childAlignment = TextAnchor.MiddleCenter;
            pfHlg.childControlWidth = true;
            pfHlg.childControlHeight = true;
            pfHlg.childForceExpandWidth = false;
            pfHlg.childForceExpandHeight = false;

            CreatePrivacyPolicyButton(privacyFooter.transform, preferredWidth: 280f, preferredHeight: 46f);
            _spawnedTeamCards.Add(privacyFooter);
        }

        private GameObject CreatePrivacyPolicyButton(Transform parent, float preferredWidth, float preferredHeight)
        {
            var btnGo = new GameObject("PrivacyPolicyBtn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            btnGo.transform.SetParent(parent, false);
            var le = btnGo.GetComponent<LayoutElement>();
            le.minWidth = preferredWidth;
            le.preferredWidth = preferredWidth;
            le.minHeight = preferredHeight;
            le.preferredHeight = preferredHeight;
            le.flexibleWidth = 0f;
            le.flexibleHeight = 0f;

            var img = btnGo.GetComponent<Image>();
            img.sprite = GetRoundedPillSprite();
            img.type = Image.Type.Sliced;
            img.color = new Color(0.46f, 0.21f, 0.06f, 1f); // Rich carved mahogany pill

            var outline = btnGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.98f, 0.78f, 0.22f, 0.95f); // Warm golden trim
            outline.effectDistance = new Vector2(2f, -2f);

            btnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Application.OpenURL(PrivacyPolicyUrl);
            });

            var lbl = CreateText(btnGo.transform, "PRIVACY POLICY", 17f, new Color(1f, 0.92f, 0.52f, 1f), TextAlignmentOptions.Center);
            lbl.raycastTarget = false;
            return btnGo;
        }

        private async System.Threading.Tasks.Task FetchDynamicTeamCreditsAsync()
        {
            if (_isFetchingTeamCredits) return;
            if (Application.internetReachability == NetworkReachability.NotReachable) return;
            if ((Time.realtimeSinceStartup - _lastTeamFetchTime) < TeamCreditsCacheTtlSeconds) return;

            _isFetchingTeamCredits = true;
            try
            {
                const string url = "https://firestore.googleapis.com/v1/projects/smartvsclever/databases/(default)/documents/app_config/indie_team";
                using (var req = UnityWebRequest.Get(url))
                {
                    req.timeout = 6;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await System.Threading.Tasks.Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        string json = req.downloadHandler.text;
                        var fetched = new List<TeamCreditEntry>();
                        for (int i = 1; i <= 8; i++)
                        {
                            string role = ExtractFirestoreString(json, $"card{i}_role");
                            string name = ExtractFirestoreString(json, $"card{i}_name");
                            string subtitle = ExtractFirestoreString(json, $"card{i}_subtitle");
                            if (!string.IsNullOrEmpty(role) || !string.IsNullOrEmpty(name))
                            {
                                fetched.Add(new TeamCreditEntry
                                {
                                    Role = role,
                                    Name = name,
                                    Subtitle = subtitle
                                });
                            }
                        }

                        if (fetched.Count > 0)
                        {
                            _teamCredits.Clear();
                            _teamCredits.AddRange(fetched);
                            _lastTeamFetchTime = Time.realtimeSinceStartup;
                            RebuildTeamCards();
                        }
                    }
                }
            }
            catch { }
            finally
            {
                _isFetchingTeamCredits = false;
            }
        }

        private static string ExtractFirestoreString(string json, string fieldName)
        {
            if (string.IsNullOrEmpty(json)) return "";
            var m = Regex.Match(json, $"\"{fieldName}\"\\s*:\\s*\\{{\\s*\"stringValue\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            return m.Groups[1].Value.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\");
        }

        private Image CreateTabButton(Transform parent, string name, string label, out TextMeshProUGUI labelTmp, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = GetRoundedPillSprite();
            img.type = Image.Type.Sliced;
            img.color = ColInactiveTab;

            var outl = go.AddComponent<Outline>();
            outl.effectColor = ColDarkWoodOutline;
            outl.effectDistance = new Vector2(2f, -2f);

            go.GetComponent<Button>().onClick.AddListener(() => onClick?.Invoke());
            labelTmp = CreateText(go.transform, label, 20f, Color.white, TextAlignmentOptions.Center);
            labelTmp.raycastTarget = false;
            return img;
        }

        private GameObject CreateCreditCard(Transform parent, string role, string title, string subtitle)
        {
            var card = new GameObject("CreditCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            card.transform.SetParent(parent, false);
            var img = card.GetComponent<Image>();
            img.sprite = GetRoundedPanelSprite();
            img.type = Image.Type.Sliced;
            img.color = ColCreamCard;

            var outl = card.AddComponent<Outline>();
            outl.effectColor = ColCardOutline;
            outl.effectDistance = new Vector2(1.8f, -1.8f);

            var vlg = card.GetComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(24, 24, 10, 10);
            vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            var rTmp = CreateText(card.transform, role, 14f, ColInkAccent, TextAlignmentOptions.Center);
            var tTmp = CreateText(card.transform, title, 21f, ColInkDark, TextAlignmentOptions.Center);
            var sTmp = CreateText(card.transform, subtitle, 15f, ColInkSubtle, TextAlignmentOptions.Center);
            rTmp.raycastTarget = tTmp.raycastTarget = sTmp.raycastTarget = false;
            return card;
        }

        private TextMeshProUGUI CreateText(Transform parent, string text, float fontSize, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        #endregion

        #region Procedural Crisp Rounded 9-Slice Sprites

        public static Sprite GetRoundedPanelSprite()
        {
            if (_roundedPanelSprite == null) _roundedPanelSprite = CreateRoundedRectSprite(96, 96, 22);
            return _roundedPanelSprite;
        }

        public static Sprite GetRoundedPillSprite()
        {
            if (_roundedPillSprite == null) _roundedPillSprite = CreateRoundedRectSprite(96, 96, 30);
            return _roundedPillSprite;
        }

        public static Sprite GetCircleSprite()
        {
            if (_circleSprite == null) _circleSprite = CreateRoundedRectSprite(96, 96, 46);
            return _circleSprite;
        }

        private static Sprite CreateRoundedRectSprite(int w, int h, int radius)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var pixels = new Color32[w * h];
            float r = Mathf.Clamp(radius, 2, Mathf.Min(w, h) / 2 - 1);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = 0f;
                    float dy = 0f;
                    if (x < r) dx = r - x;
                    else if (x > w - 1 - r) dx = x - (w - 1 - r);

                    if (y < r) dy = r - y;
                    else if (y > h - 1 - r) dy = y - (h - 1 - r);

                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(r - dist + 0.5f);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();

            int border = Mathf.Clamp(radius + 2, 4, Mathf.Min(w, h) / 2 - 2);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        #endregion
    }
}

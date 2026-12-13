using System.Collections;
using CleverVsSmart.Containers.SecureServices.Auth;
using CleverVsSmart.Containers.SecureServices.CloudData;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Visually rich Left-Side Slide-In Player Profile Drawer handcrafted to match the Jungle carved-wood aesthetic:
    /// - Thick beveled orange-wood frame with 4 metallic corner rivets & dark espresso outline
    /// - Elastic spring slide-in + staggered card cascade + domino form-circle pop + animated stat count-up
    /// - Device auto-detected Country Code ([IN] INDIA), Official Supporter shimmer badge,
    ///   Last 5 Matches form strip, Career Won/Lost/Win Rate (with animated fill bar), & Match Coin Profit/Loss.
    /// </summary>
    public class PlayerProfileSideDrawer : MonoBehaviour
    {
        public static PlayerProfileSideDrawer Instance { get; private set; }
        public static bool IsOpen { get; private set; } = false;

        // Authentic Jungle Carved-Wood & Golden Parchment Palette
        private static readonly Color ColBackdrop = new Color(0.05f, 0.02f, 0.005f, 0.64f);
        private static readonly Color ColWoodOuter = new Color(0.84f, 0.42f, 0.07f, 1f);     // Bright carved jungle wood
        private static readonly Color ColWoodInnerRim = new Color(0.46f, 0.20f, 0.04f, 1f);  // Deep inset bevel
        private static readonly Color ColDarkMahogany = new Color(0.28f, 0.12f, 0.04f, 1f);  // Rich plaque fill
        private static readonly Color ColParchment = new Color(0.96f, 0.86f, 0.65f, 1f);     // Warm golden parchment
        private static readonly Color ColCardWarm = new Color(0.90f, 0.76f, 0.50f, 1f);      // Warm sandstone card
        private static readonly Color ColStatInset = new Color(0.36f, 0.17f, 0.06f, 1f);     // Deep mahogany stat box
        private static readonly Color ColGold = new Color(1.00f, 0.84f, 0.24f, 1f);
        private static readonly Color ColGoldDeep = new Color(0.92f, 0.62f, 0.08f, 1f);
        private static readonly Color ColInk = new Color(0.22f, 0.10f, 0.03f, 1f);
        private static readonly Color ColCreamText = new Color(1.00f, 0.95f, 0.80f, 1f);
        private static readonly Color ColEmerald = new Color(0.18f, 0.82f, 0.34f, 1f);
        private static readonly Color ColEmeraldDark = new Color(0.09f, 0.56f, 0.22f, 1f);
        private static readonly Color ColCoralRed = new Color(0.92f, 0.26f, 0.20f, 1f);
        private static readonly Color ColAmberDraw = new Color(0.94f, 0.66f, 0.12f, 1f);
        private static readonly Color ColEmptySlot = new Color(0.48f, 0.28f, 0.13f, 0.55f);

        private Canvas _canvas;
        private GameObject _rootGo;
        private Image _backdropImg;
        private RectTransform _drawerRt;

        // Animated card sections for staggered cascade
        private CanvasGroup[] _sectionGroups = new CanvasGroup[4];
        private RectTransform[] _sectionRts = new RectTransform[4];

        // Dynamic UI fields
        private TextMeshProUGUI _playerNameTxt;
        private TextMeshProUGUI _countryBadgeTxt;
        private GameObject _supporterRibbonGo;
        private Image _supporterRibbonImg;
        private TextMeshProUGUI _streakBadgeTxt;
        private Image[] _formCircleImgs = new Image[5];
        private RectTransform[] _formCircleRts = new RectTransform[5];
        private TextMeshProUGUI[] _formCircleTxts = new TextMeshProUGUI[5];

        private TextMeshProUGUI _wonValTxt;
        private TextMeshProUGUI _lostValTxt;
        private TextMeshProUGUI _winRateValTxt;
        private Image _winRateBarFill;

        private TextMeshProUGUI _coinsWonValTxt;
        private TextMeshProUGUI _coinsLostValTxt;
        private TextMeshProUGUI _netProfitValTxt;

        private Coroutine _slideCoroutine;
        private Coroutine _juiceCoroutine;

        private static Sprite _roundedRectSprite;
        private static Sprite _circleSprite;
        private static Sprite _rivetSprite;

        private const float DrawerWidth = 576f;
        private const float DrawerHeight = 790f;
        private const float HiddenX = -630f;
        private const float ShownX = 28f;

        public static void ShowDrawer()
        {
            if (Instance == null)
            {
                var go = new GameObject("[PlayerProfileSideDrawer]");
                Instance = go.AddComponent<PlayerProfileSideDrawer>();
            }
            Instance.Open();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            BuildUI();
        }

        private void OnDestroy()
        {
            IsOpen = false;
            if (PlayerProfileStatsService.Instance != null)
            {
                PlayerProfileStatsService.Instance.OnStatsChanged -= HandleStatsUpdated;
            }
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!IsOpen) return;

            // Subtle living golden shimmer on Supporter ribbon
            if (_supporterRibbonGo != null && _supporterRibbonGo.activeSelf && _supporterRibbonImg != null)
            {
                float s = (Mathf.Sin(Time.unscaledTime * 3.6f) + 1f) * 0.5f;
                _supporterRibbonImg.color = Color.Lerp(ColGoldDeep, new Color(1f, 0.88f, 0.34f, 1f), s);
            }
        }

        public void Open()
        {
            if (_rootGo == null) BuildUI();

            if (PlayerProfileStatsService.Instance == null)
            {
                var svcGo = new GameObject("[PlayerProfileStatsService]");
                svcGo.AddComponent<PlayerProfileStatsService>();
            }
            PlayerProfileStatsService.Instance.EnsureLoadedForCurrentUid();
            PlayerProfileStatsService.Instance.RefreshDeviceCountryCode();
            PlayerProfileStatsService.Instance.OnStatsChanged -= HandleStatsUpdated;
            PlayerProfileStatsService.Instance.OnStatsChanged += HandleStatsUpdated;
            _ = PlayerProfileStatsService.Instance.FetchFromFirestoreAsync();

            RefreshStaticHeaderAndForm();
            _rootGo.SetActive(true);
            IsOpen = true;

            if (_slideCoroutine != null) StopCoroutine(_slideCoroutine);
            if (_juiceCoroutine != null) StopCoroutine(_juiceCoroutine);
            _slideCoroutine = StartCoroutine(SlideRoutine(opening: true));
            _juiceCoroutine = StartCoroutine(PlayOpenJuiceAnimations());
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (_slideCoroutine != null) StopCoroutine(_slideCoroutine);
            if (_juiceCoroutine != null) StopCoroutine(_juiceCoroutine);
            _slideCoroutine = StartCoroutine(SlideRoutine(opening: false));
        }

        private void HandleStatsUpdated(PlayerProfileStats _)
        {
            if (IsOpen)
            {
                RefreshStaticHeaderAndForm();
                ApplyFinalNumbers();
            }
        }

        private IEnumerator SlideRoutine(bool opening)
        {
            float duration = opening ? 0.34f : 0.20f;
            float elapsed = 0f;

            float startX = _drawerRt.anchoredPosition.x;
            float endX = opening ? ShownX : HiddenX;
            float startAlpha = _backdropImg.color.a;
            float endAlpha = opening ? ColBackdrop.a : 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / duration);

                float eased;
                if (opening)
                {
                    // Smooth elastic back-out overshoot for tactile Jungle drawer feel
                    const float c1 = 1.35f;
                    const float c3 = c1 + 1f;
                    eased = 1f + c3 * Mathf.Pow(u - 1f, 3f) + c1 * Mathf.Pow(u - 1f, 2f);
                }
                else
                {
                    eased = u * u;
                }

                _drawerRt.anchoredPosition = new Vector2(Mathf.LerpUnclamped(startX, endX, eased), 0f);
                Color bc = ColBackdrop;
                bc.a = Mathf.Lerp(startAlpha, endAlpha, u);
                _backdropImg.color = bc;
                yield return null;
            }

            _drawerRt.anchoredPosition = new Vector2(endX, 0f);
            Color finalC = ColBackdrop;
            finalC.a = endAlpha;
            _backdropImg.color = finalC;

            if (!opening && _rootGo != null)
            {
                _rootGo.SetActive(false);
            }
            _slideCoroutine = null;
        }

        private IEnumerator PlayOpenJuiceAnimations()
        {
            // Prepare staggered sections & form circles
            for (int i = 0; i < _sectionGroups.Length; i++)
            {
                if (_sectionGroups[i] != null) _sectionGroups[i].alpha = 0f;
                if (_sectionRts[i] != null) _sectionRts[i].localScale = new Vector3(0.92f, 0.92f, 1f);
            }
            for (int i = 0; i < 5; i++)
            {
                if (_formCircleRts[i] != null) _formCircleRts[i].localScale = Vector3.zero;
            }
            if (_winRateBarFill != null) _winRateBarFill.fillAmount = 0f;

            // Launch staggered section fade + pop
            for (int i = 0; i < _sectionGroups.Length; i++)
            {
                StartCoroutine(PopSectionRoutine(i, i * 0.055f));
            }

            // Launch domino pop for the 5 form circles
            for (int i = 0; i < 5; i++)
            {
                StartCoroutine(PopCircleRoutine(i, 0.16f + i * 0.055f));
            }

            // Smooth count-up for career numbers, coins, and win-rate bar
            var stats = PlayerProfileStatsService.Instance != null ? PlayerProfileStatsService.Instance.Stats : new PlayerProfileStats();
            float countDur = 0.55f;
            float elapsed = 0f;
            yield return new WaitForSecondsRealtime(0.14f);

            while (elapsed < countDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / countDur), 3f);

                int curWon = Mathf.RoundToInt(stats.MatchesWon * t);
                int curLost = Mathf.RoundToInt(stats.MatchesLost * t);
                int curRate = Mathf.RoundToInt(stats.WinRatePercent * t);
                int curCWon = Mathf.RoundToInt(stats.TotalCoinsWon * t);
                int curCLost = Mathf.RoundToInt(stats.TotalCoinsLost * t);
                int curNet = Mathf.RoundToInt(stats.NetCoinProfit * t);

                if (_wonValTxt != null) _wonValTxt.text = curWon.ToString("N0");
                if (_lostValTxt != null) _lostValTxt.text = curLost.ToString("N0");
                if (_winRateValTxt != null) _winRateValTxt.text = $"{curRate}%";
                if (_winRateBarFill != null) _winRateBarFill.fillAmount = (stats.WinRatePercent / 100f) * t;

                if (_coinsWonValTxt != null) _coinsWonValTxt.text = $"+{curCWon:N0}";
                if (_coinsLostValTxt != null) _coinsLostValTxt.text = $"-{curCLost:N0}";
                if (_netProfitValTxt != null)
                {
                    _netProfitValTxt.text = curNet >= 0 ? $"+{curNet:N0}" : $"{curNet:N0}";
                    _netProfitValTxt.color = stats.NetCoinProfit >= 0 ? ColGold : ColCoralRed;
                }
                yield return null;
            }

            ApplyFinalNumbers();
            _juiceCoroutine = null;
        }

        private IEnumerator PopSectionRoutine(int idx, float delay)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            var cg = _sectionGroups[idx];
            var rt = _sectionRts[idx];
            if (cg == null || rt == null) yield break;

            float dur = 0.24f;
            float el = 0f;
            while (el < dur)
            {
                el += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(el / dur);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                cg.alpha = ease;
                float s = Mathf.Lerp(0.92f, 1.0f, ease);
                rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            cg.alpha = 1f;
            rt.localScale = Vector3.one;
        }

        private IEnumerator PopCircleRoutine(int idx, float delay)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            var rt = _formCircleRts[idx];
            if (rt == null) yield break;

            float dur = 0.26f;
            float el = 0f;
            while (el < dur)
            {
                el += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(el / dur);
                float s = u < 0.65f
                    ? Mathf.Lerp(0f, 1.18f, u / 0.65f)
                    : Mathf.Lerp(1.18f, 1.00f, (u - 0.65f) / 0.35f);
                rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            rt.localScale = Vector3.one;
        }

        private void RefreshStaticHeaderAndForm()
        {
            var svc = PlayerProfileStatsService.Instance;
            var stats = svc != null ? svc.Stats : new PlayerProfileStats();

            // 1. Player Name
            string displayName = ResolvePlayerName();
            if (_playerNameTxt != null) _playerNameTxt.text = displayName;

            // 2. Auto-Detected Country Code + Name
            string iso = string.IsNullOrEmpty(stats.CountryCode) ? "IN" : stats.CountryCode.ToUpperInvariant();
            string countryName = PlayerProfileStatsService.GetCountryDisplayName(iso);
            if (_countryBadgeTxt != null) _countryBadgeTxt.text = $"[{iso}]  {countryName}";

            // 3. Official Supporter Ribbon
            bool isSupporter = false;
            if (CommunityPatronService.Instance != null)
            {
                string uid = svc != null ? svc.ResolveUid() : "";
                isSupporter = CommunityPatronService.Instance.IsPatron(uid, displayName);
            }
            if (_supporterRibbonGo != null) _supporterRibbonGo.SetActive(isSupporter);

            // 4. Last 5 Matches Form Strip (gracefully backfills from existing W/L counts if legacy account has no form string yet)
            string form = stats.Last5Results ?? "";
            if (string.IsNullOrEmpty(form) && (stats.MatchesWon > 0 || stats.MatchesLost > 0))
            {
                int wFill = Mathf.Min(5, stats.MatchesWon);
                int lFill = Mathf.Min(5 - wFill, stats.MatchesLost);
                form = new string('L', lFill) + new string('W', wFill);
            }

            int padEmpty = Mathf.Max(0, 5 - form.Length);
            for (int i = 0; i < 5; i++)
            {
                if (i < padEmpty)
                {
                    _formCircleImgs[i].color = ColEmptySlot;
                    _formCircleTxts[i].text = "-";
                    _formCircleTxts[i].color = new Color(0.95f, 0.85f, 0.68f, 0.7f);
                }
                else
                {
                    char ch = form[i - padEmpty];
                    if (ch == 'W')
                    {
                        _formCircleImgs[i].color = ColEmeraldDark;
                        _formCircleTxts[i].text = "W";
                        _formCircleTxts[i].color = Color.white;
                    }
                    else if (ch == 'L')
                    {
                        _formCircleImgs[i].color = ColCoralRed;
                        _formCircleTxts[i].text = "L";
                        _formCircleTxts[i].color = Color.white;
                    }
                    else
                    {
                        _formCircleImgs[i].color = ColAmberDraw;
                        _formCircleTxts[i].text = "D";
                        _formCircleTxts[i].color = Color.white;
                    }
                }
            }

            if (_streakBadgeTxt != null)
            {
                if (stats.CurrentWinStreak >= 2)
                {
                    _streakBadgeTxt.text = $"{stats.CurrentWinStreak} WIN STREAK!";
                    _streakBadgeTxt.color = ColEmeraldDark;
                }
                else if (stats.CurrentWinStreak == 1)
                {
                    _streakBadgeTxt.text = "1 WIN STREAK";
                    _streakBadgeTxt.color = ColEmeraldDark;
                }
                else if (stats.TotalMatches == 0)
                {
                    _streakBadgeTxt.text = "READY TO PLAY";
                    _streakBadgeTxt.color = ColInk;
                }
                else
                {
                    _streakBadgeTxt.text = $"BEST STREAK: {Mathf.Max(stats.BestWinStreak, stats.MatchesWon > 0 ? 1 : 0)}";
                    _streakBadgeTxt.color = ColInk;
                }
            }
        }

        private void ApplyFinalNumbers()
        {
            var stats = PlayerProfileStatsService.Instance != null ? PlayerProfileStatsService.Instance.Stats : new PlayerProfileStats();

            if (_wonValTxt != null) _wonValTxt.text = stats.MatchesWon.ToString("N0");
            if (_lostValTxt != null) _lostValTxt.text = stats.MatchesLost.ToString("N0");
            if (_winRateValTxt != null) _winRateValTxt.text = $"{stats.WinRatePercent}%";
            if (_winRateBarFill != null) _winRateBarFill.fillAmount = stats.WinRatePercent / 100f;

            if (_coinsWonValTxt != null) _coinsWonValTxt.text = $"+{stats.TotalCoinsWon:N0}";
            if (_coinsLostValTxt != null) _coinsLostValTxt.text = $"-{stats.TotalCoinsLost:N0}";
            if (_netProfitValTxt != null)
            {
                int net = stats.NetCoinProfit;
                _netProfitValTxt.text = net >= 0 ? $"+{net:N0}" : $"{net:N0}";
                _netProfitValTxt.color = net >= 0 ? ColGold : ColCoralRed;
            }
        }

        private static string ResolvePlayerName()
        {
            if (GoogleFirebaseAuthManager.Instance != null &&
                GoogleFirebaseAuthManager.Instance.CurrentUser != null &&
                !string.IsNullOrEmpty(GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName))
            {
                return GoogleFirebaseAuthManager.Instance.CurrentUser.DisplayName;
            }
            if (FirebaseCloudSaveManager.Instance != null &&
                FirebaseCloudSaveManager.Instance.CachedData != null &&
                !string.IsNullOrEmpty(FirebaseCloudSaveManager.Instance.CachedData.DisplayName))
            {
                return FirebaseCloudSaveManager.Instance.CachedData.DisplayName;
            }
            string cached = PlayerPrefs.GetString("CVS_GooglePlayAccountName", "");
            return !string.IsNullOrEmpty(cached) ? cached : "Player";
        }

        #region UI Construction

        private void BuildUI()
        {
            if (_rootGo != null) return;

            var canvasGo = new GameObject("PlayerProfileDrawerCanvas");
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 220;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            _rootGo = canvasGo;

            // 1. Full-screen dim backdrop (tap outside to close)
            var dimGo = new GameObject("BackdropDim", typeof(RectTransform), typeof(Image), typeof(Button));
            dimGo.transform.SetParent(canvasGo.transform, false);
            var dimRt = dimGo.GetComponent<RectTransform>();
            dimRt.anchorMin = Vector2.zero;
            dimRt.anchorMax = Vector2.one;
            dimRt.sizeDelta = Vector2.zero;
            _backdropImg = dimGo.GetComponent<Image>();
            _backdropImg.color = new Color(ColBackdrop.r, ColBackdrop.g, ColBackdrop.b, 0f);
            dimGo.GetComponent<Button>().onClick.AddListener(Close);

            // 2. Carved Jungle Orange-Wood Outer Frame (matches OFFLINE / ONLINE wooden frames!)
            var drawerGo = new GameObject("WoodenSideDrawer", typeof(RectTransform), typeof(Image));
            drawerGo.transform.SetParent(canvasGo.transform, false);
            _drawerRt = drawerGo.GetComponent<RectTransform>();
            _drawerRt.anchorMin = new Vector2(0f, 0.5f);
            _drawerRt.anchorMax = new Vector2(0f, 0.5f);
            _drawerRt.pivot = new Vector2(0f, 0.5f);
            _drawerRt.sizeDelta = new Vector2(DrawerWidth, DrawerHeight);
            _drawerRt.anchoredPosition = new Vector2(HiddenX, 0f);

            var drawerImg = drawerGo.GetComponent<Image>();
            drawerImg.sprite = GetRoundedRectSprite();
            drawerImg.type = Image.Type.Sliced;
            drawerImg.color = ColWoodOuter;

            var outerOutline = drawerGo.AddComponent<Outline>();
            outerOutline.effectColor = new Color(0.18f, 0.07f, 0.01f, 1f);
            outerOutline.effectDistance = new Vector2(5f, -5f);

            // Deep dark-wood inner rim for beveled 3D depth
            var rimGo = new GameObject("WoodBevelRim", typeof(RectTransform), typeof(Image));
            rimGo.transform.SetParent(drawerGo.transform, false);
            var rimRt = rimGo.GetComponent<RectTransform>();
            rimRt.anchorMin = Vector2.zero;
            rimRt.anchorMax = Vector2.one;
            rimRt.offsetMin = new Vector2(14f, 14f);
            rimRt.offsetMax = new Vector2(-14f, -14f);
            var rimImg = rimGo.GetComponent<Image>();
            rimImg.sprite = GetRoundedRectSprite();
            rimImg.type = Image.Type.Sliced;
            rimImg.color = ColWoodInnerRim;

            // Warm Golden Parchment Interior
            var innerGo = new GameObject("ParchmentInner", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(rimGo.transform, false);
            var innerRt = innerGo.GetComponent<RectTransform>();
            innerRt.anchorMin = Vector2.zero;
            innerRt.anchorMax = Vector2.one;
            innerRt.offsetMin = new Vector2(6f, 6f);
            innerRt.offsetMax = new Vector2(-6f, -6f);

            var innerImg = innerGo.GetComponent<Image>();
            innerImg.sprite = GetRoundedRectSprite();
            innerImg.type = Image.Type.Sliced;
            innerImg.color = ColParchment;

            var vLayout = innerGo.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(20, 20, 20, 20);
            vLayout.spacing = 14f;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            // --- SECTION 0: Carved Mahogany Header Plaque ---
            var headerGo = CreateAnimatedCard(innerGo.transform, "HeaderPlaque", 156f, ColDarkMahogany, 0);
            var hdrOutline = headerGo.AddComponent<Outline>();
            hdrOutline.effectColor = ColGold;
            hdrOutline.effectDistance = new Vector2(2.5f, -2.5f);

            var hdrLayout = headerGo.AddComponent<VerticalLayoutGroup>();
            hdrLayout.padding = new RectOffset(20, 66, 14, 14);
            hdrLayout.spacing = 8f;
            hdrLayout.childAlignment = TextAnchor.MiddleLeft;
            hdrLayout.childControlWidth = true;
            hdrLayout.childControlHeight = false;
            hdrLayout.childForceExpandWidth = true;

            var tagTxt = CreateLabel(headerGo.transform, "ProfileTag", "PLAYER PROFILE", 15f, ColGold, FontStyles.Bold, TextAlignmentOptions.Left, 20f);
            tagTxt.characterSpacing = 3.5f;

            _playerNameTxt = CreateLabel(headerGo.transform, "PlayerName", "Player", 32f, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, 40f);
            _playerNameTxt.enableAutoSizing = true;
            _playerNameTxt.fontSizeMin = 20f;
            _playerNameTxt.fontSizeMax = 34f;
            _playerNameTxt.outlineWidth = 0.18f;
            _playerNameTxt.outlineColor = new Color32(24, 10, 2, 255);

            var badgeRow = new GameObject("BadgeRow", typeof(RectTransform));
            badgeRow.transform.SetParent(headerGo.transform, false);
            badgeRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 36f);
            var brLayout = badgeRow.AddComponent<HorizontalLayoutGroup>();
            brLayout.spacing = 10f;
            brLayout.childControlWidth = false;
            brLayout.childControlHeight = true;
            brLayout.childForceExpandWidth = false;

            // Read-only Auto-Detected Country Badge
            var countryBadgeGo = new GameObject("CountryBadge", typeof(RectTransform), typeof(Image));
            countryBadgeGo.transform.SetParent(badgeRow.transform, false);
            countryBadgeGo.GetComponent<RectTransform>().sizeDelta = new Vector2(215f, 36f);
            var cbImg = countryBadgeGo.GetComponent<Image>();
            cbImg.sprite = GetRoundedRectSprite();
            cbImg.type = Image.Type.Sliced;
            cbImg.color = new Color(0.54f, 0.27f, 0.08f, 1f);
            cbImg.raycastTarget = false;
            var cbOut = countryBadgeGo.AddComponent<Outline>();
            cbOut.effectColor = new Color(0.88f, 0.56f, 0.18f, 0.8f);
            cbOut.effectDistance = new Vector2(1.5f, -1.5f);

            _countryBadgeTxt = CreateLabel(countryBadgeGo.transform, "CountryText", "[IN]  INDIA", 17f, ColCreamText, FontStyles.Bold, TextAlignmentOptions.Center, 36f);
            StretchFill(_countryBadgeTxt.rectTransform, 8f, 2f);

            // Optional Official Supporter Shimmer Badge
            _supporterRibbonGo = new GameObject("SupporterRibbon", typeof(RectTransform), typeof(Image));
            _supporterRibbonGo.transform.SetParent(badgeRow.transform, false);
            _supporterRibbonGo.GetComponent<RectTransform>().sizeDelta = new Vector2(158f, 36f);
            _supporterRibbonImg = _supporterRibbonGo.GetComponent<Image>();
            _supporterRibbonImg.sprite = GetRoundedRectSprite();
            _supporterRibbonImg.type = Image.Type.Sliced;
            _supporterRibbonImg.color = ColGoldDeep;
            _supporterRibbonImg.raycastTarget = false;
            var supTxt = CreateLabel(_supporterRibbonGo.transform, "SupTxt", "SUPPORTER", 15f, ColDarkMahogany, FontStyles.Bold, TextAlignmentOptions.Center, 36f);
            StretchFill(supTxt.rectTransform, 6f, 2f);
            _supporterRibbonGo.SetActive(false);

            // --- SECTION 1: Last 5 Matches Form Strip ---
            var formCard = CreateAnimatedCard(innerGo.transform, "Last5Card", 160f, ColCardWarm, 1);
            var formOut = formCard.AddComponent<Outline>();
            formOut.effectColor = new Color(0.58f, 0.34f, 0.12f, 0.7f);
            formOut.effectDistance = new Vector2(2f, -2f);

            var formLayout = formCard.AddComponent<VerticalLayoutGroup>();
            formLayout.padding = new RectOffset(18, 18, 14, 14);
            formLayout.spacing = 12f;
            formLayout.childControlWidth = true;
            formLayout.childControlHeight = false;
            formLayout.childForceExpandWidth = true;

            var formHeaderRow = new GameObject("FormHeader", typeof(RectTransform));
            formHeaderRow.transform.SetParent(formCard.transform, false);
            formHeaderRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 28f);
            var fhLayout = formHeaderRow.AddComponent<HorizontalLayoutGroup>();
            fhLayout.childControlWidth = true;
            fhLayout.childControlHeight = true;

            CreateLabel(formHeaderRow.transform, "FormTitle", "LAST 5 MATCHES", 19f, ColInk, FontStyles.Bold, TextAlignmentOptions.Left, 28f);
            _streakBadgeTxt = CreateLabel(formHeaderRow.transform, "StreakBadge", "READY TO PLAY", 17f, ColEmeraldDark, FontStyles.Bold, TextAlignmentOptions.Right, 28f);

            var circlesRow = new GameObject("CirclesRow", typeof(RectTransform));
            circlesRow.transform.SetParent(formCard.transform, false);
            circlesRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 82f);
            var crH = circlesRow.AddComponent<HorizontalLayoutGroup>();
            crH.spacing = 16f;
            crH.childAlignment = TextAnchor.MiddleCenter;
            crH.childControlWidth = false;
            crH.childControlHeight = false;

            for (int i = 0; i < 5; i++)
            {
                var cGo = new GameObject($"Form_{i}", typeof(RectTransform), typeof(Image));
                cGo.transform.SetParent(circlesRow.transform, false);
                var cRt = cGo.GetComponent<RectTransform>();
                cRt.sizeDelta = new Vector2(74f, 74f);
                var cImg = cGo.GetComponent<Image>();
                cImg.sprite = GetCircleSprite();
                cImg.color = ColEmptySlot;
                cImg.raycastTarget = false;
                var cOut = cGo.AddComponent<Outline>();
                cOut.effectColor = new Color(0.24f, 0.10f, 0.03f, 0.85f);
                cOut.effectDistance = new Vector2(2.5f, -2.5f);

                _formCircleRts[i] = cRt;
                _formCircleImgs[i] = cImg;

                var cTxt = CreateLabel(cGo.transform, "Sym", "-", 32f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, 74f);
                StretchFill(cTxt.rectTransform, 0f, 0f);
                _formCircleTxts[i] = cTxt;
            }

            // --- SECTION 2: Career Record + Animated Win Rate Bar ---
            var careerCard = CreateAnimatedCard(innerGo.transform, "CareerCard", 190f, ColCardWarm, 2);
            var carOut = careerCard.AddComponent<Outline>();
            carOut.effectColor = new Color(0.58f, 0.34f, 0.12f, 0.7f);
            carOut.effectDistance = new Vector2(2f, -2f);

            var careerV = careerCard.AddComponent<VerticalLayoutGroup>();
            careerV.padding = new RectOffset(18, 18, 14, 14);
            careerV.spacing = 10f;
            careerV.childControlWidth = true;
            careerV.childControlHeight = false;
            careerV.childForceExpandWidth = true;

            CreateLabel(careerCard.transform, "CareerTitle", "MATCH RECORD", 19f, ColInk, FontStyles.Bold, TextAlignmentOptions.Left, 26f);

            var careerRow = new GameObject("CareerRow", typeof(RectTransform));
            careerRow.transform.SetParent(careerCard.transform, false);
            careerRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 94f);
            var careerH = careerRow.AddComponent<HorizontalLayoutGroup>();
            careerH.spacing = 10f;
            careerH.childControlWidth = true;
            careerH.childControlHeight = true;
            careerH.childForceExpandWidth = true;
            careerH.childForceExpandHeight = true;

            _wonValTxt = CreateMahoganyStatTile(careerRow.transform, "WON", "0", ColEmerald);
            _lostValTxt = CreateMahoganyStatTile(careerRow.transform, "LOST", "0", ColCoralRed);
            _winRateValTxt = CreateMahoganyStatTile(careerRow.transform, "WIN RATE", "0%", ColGold);

            // Animated Win Rate Progress Bar
            var barBg = new GameObject("WinRateBarBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(careerCard.transform, false);
            barBg.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 16f);
            var barBgImg = barBg.GetComponent<Image>();
            barBgImg.sprite = GetRoundedRectSprite();
            barBgImg.type = Image.Type.Sliced;
            barBgImg.color = ColDarkMahogany;

            var barFillGo = new GameObject("WinRateBarFill", typeof(RectTransform), typeof(Image));
            barFillGo.transform.SetParent(barBg.transform, false);
            var bfRt = barFillGo.GetComponent<RectTransform>();
            bfRt.anchorMin = Vector2.zero;
            bfRt.anchorMax = Vector2.one;
            bfRt.offsetMin = new Vector2(2f, 2f);
            bfRt.offsetMax = new Vector2(-2f, -2f);
            _winRateBarFill = barFillGo.GetComponent<Image>();
            _winRateBarFill.sprite = GetRoundedRectSprite();
            _winRateBarFill.type = Image.Type.Filled;
            _winRateBarFill.fillMethod = Image.FillMethod.Horizontal;
            _winRateBarFill.fillOrigin = 0;
            _winRateBarFill.color = ColEmerald;
            _winRateBarFill.fillAmount = 0f;

            // --- SECTION 3: Match Coin Profit & Loss ---
            var coinCard = CreateAnimatedCard(innerGo.transform, "CoinStatsCard", 162f, ColCardWarm, 3);
            var coinOut = coinCard.AddComponent<Outline>();
            coinOut.effectColor = new Color(0.58f, 0.34f, 0.12f, 0.7f);
            coinOut.effectDistance = new Vector2(2f, -2f);

            var coinV = coinCard.AddComponent<VerticalLayoutGroup>();
            coinV.padding = new RectOffset(18, 18, 14, 14);
            coinV.spacing = 10f;
            coinV.childControlWidth = true;
            coinV.childControlHeight = false;
            coinV.childForceExpandWidth = true;

            CreateLabel(coinCard.transform, "CoinTitle", "MATCH COIN STATS", 19f, ColInk, FontStyles.Bold, TextAlignmentOptions.Left, 26f);

            var coinRow = new GameObject("CoinRow", typeof(RectTransform));
            coinRow.transform.SetParent(coinCard.transform, false);
            coinRow.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 94f);
            var coinH = coinRow.AddComponent<HorizontalLayoutGroup>();
            coinH.spacing = 10f;
            coinH.childControlWidth = true;
            coinH.childControlHeight = true;
            coinH.childForceExpandWidth = true;
            coinH.childForceExpandHeight = true;

            _coinsWonValTxt = CreateMahoganyStatTile(coinRow.transform, "COINS WON", "+0", ColEmerald);
            _coinsLostValTxt = CreateMahoganyStatTile(coinRow.transform, "COINS LOST", "-0", ColCoralRed);
            _netProfitValTxt = CreateMahoganyStatTile(coinRow.transform, "NET PROFIT", "+0", ColGold);

            // 4 Metallic Jungle Rivets on the 4 corners of the wooden outer frame!
            CreateCornerRivet(drawerGo.transform, new Vector2(0f, 1f), new Vector2(18f, -18f));
            CreateCornerRivet(drawerGo.transform, new Vector2(0f, 0f), new Vector2(18f, 18f));
            CreateCornerRivet(drawerGo.transform, new Vector2(1f, 0f), new Vector2(-18f, 18f));

            // Crisp Red Close 'X' button with dark wood outline at top-right corner
            var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(drawerGo.transform, false);
            var closeRt = closeGo.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 1f);
            closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(1f, 1f);
            closeRt.anchoredPosition = new Vector2(-12f, -12f);
            closeRt.sizeDelta = new Vector2(58f, 58f);
            var closeImg = closeGo.GetComponent<Image>();
            closeImg.sprite = GetCircleSprite();
            closeImg.color = ColCoralRed;
            var closeOut = closeGo.AddComponent<Outline>();
            closeOut.effectColor = ColDarkMahogany;
            closeOut.effectDistance = new Vector2(3f, -3f);
            closeGo.GetComponent<Button>().onClick.AddListener(Close);

            var xTxt = CreateLabel(closeGo.transform, "X", "X", 28f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, 58f);
            xTxt.outlineWidth = 0.2f;
            xTxt.outlineColor = new Color32(40, 8, 4, 255);
            StretchFill(xTxt.rectTransform, 0f, 0f);

            _rootGo.SetActive(false);
        }

        private GameObject CreateAnimatedCard(Transform parent, string name, float height, Color color, int sectionIndex)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(0f, height);
            var img = go.GetComponent<Image>();
            img.sprite = GetRoundedRectSprite();
            img.type = Image.Type.Sliced;
            img.color = color;

            _sectionRts[sectionIndex] = rt;
            _sectionGroups[sectionIndex] = go.GetComponent<CanvasGroup>();
            return go;
        }

        private TextMeshProUGUI CreateMahoganyStatTile(Transform parent, string title, string initialVal, Color valColor)
        {
            var box = new GameObject($"Stat_{title}", typeof(RectTransform), typeof(Image));
            box.transform.SetParent(parent, false);
            var img = box.GetComponent<Image>();
            img.sprite = GetRoundedRectSprite();
            img.type = Image.Type.Sliced;
            img.color = ColStatInset;

            var outl = box.AddComponent<Outline>();
            outl.effectColor = new Color(0.84f, 0.56f, 0.18f, 0.65f);
            outl.effectDistance = new Vector2(1.8f, -1.8f);

            var v = box.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(8, 8, 10, 10);
            v.spacing = 4f;
            v.childAlignment = TextAnchor.MiddleCenter;
            v.childControlWidth = true;
            v.childControlHeight = false;
            v.childForceExpandWidth = true;

            var valTxt = CreateLabel(box.transform, "Val", initialVal, 30f, valColor, FontStyles.Bold, TextAlignmentOptions.Center, 42f);
            valTxt.enableAutoSizing = true;
            valTxt.fontSizeMin = 18f;
            valTxt.fontSizeMax = 30f;
            valTxt.outlineWidth = 0.16f;
            valTxt.outlineColor = new Color32(20, 8, 2, 255);

            CreateLabel(box.transform, "Lbl", title, 13f, ColCreamText, FontStyles.Bold, TextAlignmentOptions.Center, 20f);
            return valTxt;
        }

        private void CreateCornerRivet(Transform parent, Vector2 anchor, Vector2 offset)
        {
            var rGo = new GameObject("WoodRivet", typeof(RectTransform), typeof(Image));
            rGo.transform.SetParent(parent, false);
            var rt = rGo.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(22f, 22f);
            var img = rGo.GetComponent<Image>();
            img.sprite = GetRivetSprite();
            img.raycastTarget = false;
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float size, Color color, FontStyles style, TextAlignmentOptions align, float height)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            go.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, height);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        private static void StretchFill(RectTransform rt, float padX, float padY)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        private static Sprite GetRoundedRectSprite()
        {
            if (_roundedRectSprite != null) return _roundedRectSprite;
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float r = 14f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float cx = Mathf.Clamp(x, r, sz - 1 - r);
                    float cy = Mathf.Clamp(y, r, sz - 1 - r);
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                    float a = Mathf.Clamp01(r - d + 0.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _roundedRectSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));
            return _roundedRectSprite;
        }

        private static Sprite GetCircleSprite()
        {
            if (_circleSprite != null) return _circleSprite;
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    float a = Mathf.Clamp01(half - 1f - d + 0.8f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            _circleSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _circleSprite;
        }

        private static Sprite GetRivetSprite()
        {
            if (_rivetSprite != null) return _rivetSprite;
            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (r > 1f) { tex.SetPixel(x, y, Color.clear); continue; }
                    if (r > 0.80f) { tex.SetPixel(x, y, new Color(0.20f, 0.10f, 0.04f, 1f)); continue; }
                    float spec = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(dx, dy), new Vector2(-0.30f, 0.35f)) * 1.4f);
                    Color baseMetal = new Color(0.52f, 0.56f, 0.62f, 1f);
                    tex.SetPixel(x, y, Color.Lerp(baseMetal, Color.white, spec * 0.85f));
                }
            }
            tex.Apply();
            _rivetSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            return _rivetSprite;
        }

        #endregion
    }
}

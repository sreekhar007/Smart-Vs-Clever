using System.Collections;
using System.Collections.Generic;
using CleverVsSmart.Containers.SecureServices.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    /// <summary>
    /// Jungle-styled Daily Free Ads Popup (5 Daily Rewarded Ads x +100 Coins each = +500 Coins/day).
    /// Triggered from Store -> FREE DAILY COINS button via HomeButtonAction (Action Type = OpenFreeAds).
    /// </summary>
    public class FreeAdsModal : MonoBehaviour
    {
        public static FreeAdsModal Instance { get; private set; }
        public static bool IsOpen { get; private set; } = false;

        // Jungle Carved-Wood & Golden Parchment Palette (matches STORE & OFFERS)
        private static readonly Color ColBackdrop = new Color(0.05f, 0.02f, 0.005f, 0.72f);
        private static readonly Color ColWoodOuter = new Color(0.84f, 0.42f, 0.07f, 1f);
        private static readonly Color ColWoodInnerRim = new Color(0.46f, 0.20f, 0.04f, 1f);
        private static readonly Color ColDarkMahogany = new Color(0.28f, 0.12f, 0.04f, 1f);
        private static readonly Color ColParchment = new Color(0.97f, 0.88f, 0.68f, 1f);
        private static readonly Color ColCardWarm = new Color(0.91f, 0.78f, 0.54f, 1f);
        private static readonly Color ColGold = new Color(1.00f, 0.84f, 0.24f, 1f);
        private static readonly Color ColInk = new Color(0.22f, 0.10f, 0.03f, 1f);
        private static readonly Color ColEmerald = new Color(0.14f, 0.72f, 0.26f, 1f);
        private static readonly Color ColCoralRed = new Color(0.88f, 0.20f, 0.14f, 1f);
        private static readonly Color ColClaimedBg = new Color(0.56f, 0.46f, 0.32f, 0.75f);

        private Canvas _canvas;
        private GameObject _modalRoot;
        private RectTransform _windowRt;
        private Transform _cardsContainer;
        private TextMeshProUGUI _progressHeaderText;
        private Image _progressBarFill;
        private TextMeshProUGUI _feedbackToastText;
        private readonly List<GameObject> _tierCardGameObjects = new List<GameObject>();
        private Coroutine _popCoroutine;
        private bool _isAdInFlight = false;

        private static Sprite _roundedRectSprite;
        private static Sprite _circleSprite;
        private static Sprite _rivetSprite;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                BuildUI();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            IsOpen = false;
            if (Instance == this) Instance = null;
        }

        public void Show()
        {
            if (FreeAdsManager.Instance == null)
            {
                var mgrGo = new GameObject("[FreeAdsManager]");
                mgrGo.AddComponent<FreeAdsManager>();
            }
            if (_modalRoot == null)
            {
                BuildUI();
            }

            _isAdInFlight = false;
            if (_feedbackToastText != null) _feedbackToastText.text = "";
            _modalRoot.SetActive(true);
            IsOpen = true;
            RefreshTierCards();

            // Sync live daily claimed ad slots from Firebase users/{uid} and refresh immediately
            if (FreeAdsManager.Instance != null)
            {
                FreeAdsManager.Instance.OnCloudSyncCompleted -= HandleCloudSyncRefresh;
                FreeAdsManager.Instance.OnCloudSyncCompleted += HandleCloudSyncRefresh;
                _ = FreeAdsManager.Instance.SyncDailyAdsFromFirebaseAsync();
            }

            if (_popCoroutine != null) StopCoroutine(_popCoroutine);
            _popCoroutine = StartCoroutine(PopInRoutine());
        }

        private void HandleCloudSyncRefresh()
        {
            if (IsOpen) RefreshTierCards();
        }

        public void Hide()
        {
            IsOpen = false;
            if (_popCoroutine != null)
            {
                StopCoroutine(_popCoroutine);
                _popCoroutine = null;
            }
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        private IEnumerator PopInRoutine()
        {
            if (_windowRt == null) yield break;
            float dur = 0.28f;
            float el = 0f;
            while (el < dur)
            {
                el += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(el / dur);
                const float c1 = 1.6f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(u - 1f, 3f) + c1 * Mathf.Pow(u - 1f, 2f);
                _windowRt.localScale = Vector3.one * Mathf.LerpUnclamped(0.68f, 1.0f, eased);
                yield return null;
            }
            _windowRt.localScale = Vector3.one;
            _popCoroutine = null;
        }

        public void RefreshTierCards()
        {
            for (int i = 0; i < _tierCardGameObjects.Count; i++)
            {
                if (_tierCardGameObjects[i] != null) Destroy(_tierCardGameObjects[i]);
            }
            _tierCardGameObjects.Clear();

            if (_cardsContainer == null || FreeAdsManager.Instance == null) return;

            int claimedCount = 0;
            int totalSlots = FreeAdsManager.Tiers.Length;
            for (int i = 0; i < totalSlots; i++)
            {
                if (FreeAdsManager.Instance.IsTierClaimed(i)) claimedCount++;
                var card = CreateAdSlotRow(_cardsContainer, FreeAdsManager.Tiers[i]);
                _tierCardGameObjects.Add(card);
            }

            if (_progressHeaderText != null)
            {
                int earnedToday = claimedCount * 40;
                int maxDaily = totalSlots * 40;
                _progressHeaderText.text = claimedCount >= totalSlots
                    ? $"ALL 5 DAILY ADS CLAIMED!  (+{earnedToday} COINS EARNED)"
                    : $"DAILY PROGRESS: {claimedCount} / {totalSlots} ADS   •   +{earnedToday} / {maxDaily} COINS";
            }

            if (_progressBarFill != null)
            {
                _progressBarFill.fillAmount = totalSlots > 0 ? (float)claimedCount / totalSlots : 0f;
            }
        }

        private GameObject CreateAdSlotRow(Transform parent, FreeAdTier tier)
        {
            bool isClaimed = FreeAdsManager.Instance.IsTierClaimed(tier.TierIndex);
            bool canClaim = FreeAdsManager.Instance.CanClaim(tier.TierIndex);

            var rowGo = new GameObject($"AdSlot_{tier.TierIndex + 1}", typeof(RectTransform), typeof(Image));
            rowGo.transform.SetParent(parent, false);
            rowGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 66f);

            var bg = rowGo.GetComponent<Image>();
            bg.sprite = GetRoundedRectSprite();
            bg.type = Image.Type.Sliced;
            bg.color = isClaimed ? ColClaimedBg : ColCardWarm;

            var rowOut = rowGo.AddComponent<Outline>();
            rowOut.effectColor = isClaimed ? new Color(0.36f, 0.24f, 0.12f, 0.5f) : new Color(0.56f, 0.30f, 0.08f, 0.85f);
            rowOut.effectDistance = new Vector2(2f, -2f);

            var hlg = rowGo.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 12, 8, 8);
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // 1. Left Badge: AD 1 .. AD 5
            var badgeGo = new GameObject("AdNumberBadge", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            badgeGo.transform.SetParent(rowGo.transform, false);
            var bLe = badgeGo.GetComponent<LayoutElement>();
            bLe.minWidth = 86f;
            bLe.preferredWidth = 86f;
            bLe.preferredHeight = 46f;
            var bImg = badgeGo.GetComponent<Image>();
            bImg.sprite = GetRoundedRectSprite();
            bImg.type = Image.Type.Sliced;
            bImg.color = isClaimed ? new Color(0.32f, 0.24f, 0.16f, 0.9f) : ColDarkMahogany;

            var bTxt = CreateLabel(badgeGo.transform, "Num", $"AD {tier.TierIndex + 1}", 19f, isClaimed ? new Color(0.75f, 0.70f, 0.60f, 1f) : ColGold, FontStyles.Bold, TextAlignmentOptions.Center);
            StretchFill(bTxt.rectTransform, 4f, 2f);

            // 2. Center Reward Column: +100 COINS + Subtitle
            var midGo = new GameObject("RewardInfo", typeof(RectTransform), typeof(LayoutElement));
            midGo.transform.SetParent(rowGo.transform, false);
            var mLe = midGo.GetComponent<LayoutElement>();
            mLe.flexibleWidth = 1f;
            mLe.preferredHeight = 48f;
            var mV = midGo.AddComponent<VerticalLayoutGroup>();
            mV.spacing = 1f;
            mV.childAlignment = TextAnchor.MiddleLeft;
            mV.childControlWidth = true;
            mV.childControlHeight = false;

            var rewardTxt = CreateLabel(midGo.transform, "Coins", $"+{tier.CoinReward:N0} COINS", 22f, isClaimed ? new Color(0.32f, 0.26f, 0.18f, 1f) : new Color(0.08f, 0.46f, 0.14f, 1f), FontStyles.Bold, TextAlignmentOptions.Left);
            rewardTxt.rectTransform.sizeDelta = new Vector2(0f, 26f);

            string subMsg = isClaimed
                ? "Completed for today"
                : (canClaim ? "Ad watched! Tap to claim" : "Watch 1 short video ad");
            var subTxt = CreateLabel(midGo.transform, "Sub", subMsg, 14f, isClaimed ? new Color(0.38f, 0.30f, 0.22f, 1f) : ColInk, FontStyles.Bold, TextAlignmentOptions.Left);
            subTxt.rectTransform.sizeDelta = new Vector2(0f, 18f);

            // 3. Right Action Button (WATCH AD / CLAIM / CLAIMED)
            var btnGo = new GameObject("ActionBtn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            btnGo.transform.SetParent(rowGo.transform, false);
            var btnLe = btnGo.GetComponent<LayoutElement>();
            btnLe.minWidth = 166f;
            btnLe.preferredWidth = 166f;
            btnLe.preferredHeight = 46f;

            var btnImg = btnGo.GetComponent<Image>();
            btnImg.sprite = GetRoundedRectSprite();
            btnImg.type = Image.Type.Sliced;

            var btn = btnGo.GetComponent<Button>();
            int idx = tier.TierIndex;

            if (isClaimed)
            {
                btnImg.color = new Color(0.40f, 0.34f, 0.26f, 0.9f);
                btn.interactable = false;
                var lbl = CreateLabel(btnGo.transform, "Lbl", "CLAIMED", 20f, new Color(0.82f, 0.78f, 0.70f, 1f), FontStyles.Bold, TextAlignmentOptions.Center);
                StretchFill(lbl.rectTransform, 6f, 2f);
            }
            else if (canClaim)
            {
                btnImg.color = ColGold;
                var btnOut = btnGo.AddComponent<Outline>();
                btnOut.effectColor = ColDarkMahogany;
                btnOut.effectDistance = new Vector2(2f, -2f);
                btn.onClick.AddListener(() => OnClaimClicked(idx));
                var lbl = CreateLabel(btnGo.transform, "Lbl", $"CLAIM +{tier.CoinReward}", 20f, ColDarkMahogany, FontStyles.Bold, TextAlignmentOptions.Center);
                StretchFill(lbl.rectTransform, 6f, 2f);
            }
            else
            {
                btnImg.color = ColEmerald;
                var btnOut = btnGo.AddComponent<Outline>();
                btnOut.effectColor = new Color(0.04f, 0.30f, 0.08f, 1f);
                btnOut.effectDistance = new Vector2(2f, -2f);
                btn.onClick.AddListener(() => OnWatchAdClicked(idx));
                var lbl = CreateLabel(btnGo.transform, "Lbl", "WATCH AD", 21f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
                lbl.outlineWidth = 0.18f;
                lbl.outlineColor = new Color32(14, 48, 12, 255);
                StretchFill(lbl.rectTransform, 6f, 2f);
            }

            return rowGo;
        }

        private void OnWatchAdClicked(int tierIndex)
        {
            if (_isAdInFlight) return;
            _isAdInFlight = true;
            AudioManager.Instance?.PlayButtonClick();
            ShowToast("Loading rewarded video ad...");

            if (LevelPlayMediationService.Instance != null)
            {
                LevelPlayMediationService.Instance.ShowRewardedAdWithOutcome($"free_coins_daily_{tierIndex + 1}", (outcome, detail) =>
                {
                    _isAdInFlight = false;
                    if (outcome == RewardedAdOutcome.Completed && FreeAdsManager.Instance != null)
                    {
                        FreeAdsManager.Instance.WatchAd(tierIndex);
                        // Auto-claim immediately upon watching 1 ad so the player gets +40 coins in 1 tap!
                        OnClaimClicked(tierIndex);
                    }
                    else if (outcome == RewardedAdOutcome.SkippedEarly)
                    {
                        ShowToast("Ad closed early — watch full ad to earn +40 Coins!");
                        RefreshTierCards();
                    }
                    else
                    {
                        ShowToast("No ad ready right now — please try again in a few seconds!");
                        RefreshTierCards();
                    }
                });
                return;
            }

            // Strictly Editor-only fallback when mediation SDK isn't present — NEVER grant coins without a real ad on mobile!
            _isAdInFlight = false;
#if UNITY_EDITOR
            if (FreeAdsManager.Instance != null)
            {
                FreeAdsManager.Instance.WatchAd(tierIndex);
                OnClaimClicked(tierIndex);
            }
#else
            ShowToast("Ad is still loading — please try again in a moment!");
            RefreshTierCards();
#endif
        }

        private async void OnClaimClicked(int tierIndex)
        {
            if (FreeAdsManager.Instance == null) return;
            bool claimed = await FreeAdsManager.Instance.ClaimRewardAsync(tierIndex);
            if (claimed)
            {
                AudioManager.Instance?.PlayCoinSfx();
                ShowToast($"+{FreeAdsManager.Tiers[tierIndex].CoinReward} COINS CREDITED TO YOUR WALLET!");
                RefreshTierCards();
            }
            else
            {
                ShowToast("Already claimed today or connection issue. Try again!");
                RefreshTierCards();
            }
        }

        private void ShowToast(string msg)
        {
            if (_feedbackToastText == null) return;
            _feedbackToastText.text = msg;
            CancelInvoke(nameof(ClearToast));
            Invoke(nameof(ClearToast), 3.2f);
        }

        private void ClearToast()
        {
            if (_feedbackToastText != null) _feedbackToastText.text = "";
        }

        #region Jungle UI Construction

        private void BuildUI()
        {
            if (_modalRoot != null) return;

            var canvasGo = new GameObject("FreeAdsModalCanvas");
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 230; // Opens cleanly above STORE & OFFERS!

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            _modalRoot = canvasGo;

            // 1. Backdrop Dim (tap outside to close)
            var dimGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            dimGo.transform.SetParent(canvasGo.transform, false);
            StretchFill(dimGo.GetComponent<RectTransform>(), 0f, 0f);
            dimGo.GetComponent<Image>().color = ColBackdrop;
            dimGo.GetComponent<Button>().onClick.AddListener(Hide);

            // 2. Compact Carved Jungle Orange-Wood Window (fits cleanly INSIDE STORE & OFFERS without overshadowing it!)
            var winGo = new GameObject("JungleWoodWindow", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(canvasGo.transform, false);
            _windowRt = winGo.GetComponent<RectTransform>();
            _windowRt.sizeDelta = new Vector2(720f, 550f);
            _windowRt.anchoredPosition = new Vector2(0f, -38f);

            var winImg = winGo.GetComponent<Image>();
            winImg.sprite = GetRoundedRectSprite();
            winImg.type = Image.Type.Sliced;
            winImg.color = ColWoodOuter;

            var winOut = winGo.AddComponent<Outline>();
            winOut.effectColor = new Color(0.18f, 0.07f, 0.01f, 1f);
            winOut.effectDistance = new Vector2(4f, -4f);

            // Deep dark-wood inner bevel
            var rimGo = new GameObject("BevelRim", typeof(RectTransform), typeof(Image));
            rimGo.transform.SetParent(winGo.transform, false);
            StretchFill(rimGo.GetComponent<RectTransform>(), 12f, 12f);
            var rimImg = rimGo.GetComponent<Image>();
            rimImg.sprite = GetRoundedRectSprite();
            rimImg.type = Image.Type.Sliced;
            rimImg.color = ColWoodInnerRim;

            // Warm Golden Parchment Interior
            var innerGo = new GameObject("ParchmentInterior", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(rimGo.transform, false);
            StretchFill(innerGo.GetComponent<RectTransform>(), 5f, 5f);
            var inImg = innerGo.GetComponent<Image>();
            inImg.sprite = GetRoundedRectSprite();
            inImg.type = Image.Type.Sliced;
            inImg.color = ColParchment;

            var vLayout = innerGo.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(20, 20, 42, 12);
            vLayout.spacing = 10f;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = false;
            vLayout.childForceExpandWidth = true;

            // 3. Daily Progress Header + Fill Bar
            var progBox = new GameObject("ProgressBox", typeof(RectTransform), typeof(Image));
            progBox.transform.SetParent(innerGo.transform, false);
            progBox.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 54f);
            var pbImg = progBox.GetComponent<Image>();
            pbImg.sprite = GetRoundedRectSprite();
            pbImg.type = Image.Type.Sliced;
            pbImg.color = ColDarkMahogany;

            var pbV = progBox.AddComponent<VerticalLayoutGroup>();
            pbV.padding = new RectOffset(14, 14, 8, 8);
            pbV.spacing = 6f;
            pbV.childControlWidth = true;
            pbV.childControlHeight = false;
            pbV.childForceExpandWidth = true;

            _progressHeaderText = CreateLabel(progBox.transform, "ProgTxt", "DAILY PROGRESS: 0 / 5 ADS   •   +0 / 200 COINS", 16f, ColGold, FontStyles.Bold, TextAlignmentOptions.Center);
            _progressHeaderText.rectTransform.sizeDelta = new Vector2(0f, 20f);

            var barBg = new GameObject("BarBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(progBox.transform, false);
            barBg.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 12f);
            var barBgImg = barBg.GetComponent<Image>();
            barBgImg.sprite = GetRoundedRectSprite();
            barBgImg.type = Image.Type.Sliced;
            barBgImg.color = new Color(0.14f, 0.06f, 0.02f, 1f);

            var barFillGo = new GameObject("BarFill", typeof(RectTransform), typeof(Image));
            barFillGo.transform.SetParent(barBg.transform, false);
            StretchFill(barFillGo.GetComponent<RectTransform>(), 2f, 2f);
            _progressBarFill = barFillGo.GetComponent<Image>();
            _progressBarFill.sprite = GetRoundedRectSprite();
            _progressBarFill.type = Image.Type.Filled;
            _progressBarFill.fillMethod = Image.FillMethod.Horizontal;
            _progressBarFill.fillOrigin = 0;
            _progressBarFill.color = ColEmerald;
            _progressBarFill.fillAmount = 0f;

            // 4. 5 Daily Ad Slots Container
            var listGo = new GameObject("AdSlotsContainer", typeof(RectTransform));
            listGo.transform.SetParent(innerGo.transform, false);
            listGo.GetComponent<RectTransform>().sizeDelta = new Vector2(0f, 366f);
            var listV = listGo.AddComponent<VerticalLayoutGroup>();
            listV.spacing = 8f;
            listV.childControlWidth = true;
            listV.childControlHeight = false;
            listV.childForceExpandWidth = true;
            _cardsContainer = listGo.transform;

            // 5. Feedback Toast Footer
            _feedbackToastText = CreateLabel(innerGo.transform, "ToastFooter", "", 17f, new Color(0.08f, 0.44f, 0.14f, 1f), FontStyles.Bold, TextAlignmentOptions.Center);
            _feedbackToastText.rectTransform.sizeDelta = new Vector2(0f, 24f);

            // 6. Overlapping Top Carved-Wood Header Ribbon ("FREE DAILY COINS")
            var ribbonGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            ribbonGo.transform.SetParent(winGo.transform, false);
            var ribRt = ribbonGo.GetComponent<RectTransform>();
            ribRt.anchorMin = new Vector2(0.5f, 1f);
            ribRt.anchorMax = new Vector2(0.5f, 1f);
            ribRt.pivot = new Vector2(0.5f, 0.5f);
            ribRt.anchoredPosition = new Vector2(0f, -4f);
            ribRt.sizeDelta = new Vector2(410f, 60f);
            var ribImg = ribbonGo.GetComponent<Image>();
            ribImg.sprite = GetRoundedRectSprite();
            ribImg.type = Image.Type.Sliced;
            ribImg.color = new Color(0.80f, 0.34f, 0.05f, 1f);
            var ribOut = ribbonGo.AddComponent<Outline>();
            ribOut.effectColor = ColDarkMahogany;
            ribOut.effectDistance = new Vector2(3f, -3f);

            var titleTxt = CreateLabel(ribbonGo.transform, "Title", "FREE DAILY COINS", 27f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            titleTxt.outlineWidth = 0.22f;
            titleTxt.outlineColor = new Color32(42, 16, 4, 255);
            StretchFill(titleTxt.rectTransform, 12f, 4f);

            // 7. 3 Corner Metallic Rivets + Red Circular 'X' Close Button
            CreateCornerRivet(winGo.transform, new Vector2(0f, 1f), new Vector2(18f, -18f));
            CreateCornerRivet(winGo.transform, new Vector2(0f, 0f), new Vector2(18f, 18f));
            CreateCornerRivet(winGo.transform, new Vector2(1f, 0f), new Vector2(-18f, 18f));

            var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(winGo.transform, false);
            var closeRt = closeGo.GetComponent<RectTransform>();
            closeRt.anchorMin = new Vector2(1f, 1f);
            closeRt.anchorMax = new Vector2(1f, 1f);
            closeRt.pivot = new Vector2(0.5f, 0.5f);
            closeRt.anchoredPosition = new Vector2(-10f, -10f);
            closeRt.sizeDelta = new Vector2(54f, 54f);
            var closeImg = closeGo.GetComponent<Image>();
            closeImg.sprite = GetCircleSprite();
            closeImg.color = ColCoralRed;
            var closeOut = closeGo.AddComponent<Outline>();
            closeOut.effectColor = ColDarkMahogany;
            closeOut.effectDistance = new Vector2(3f, -3f);
            closeGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.Instance?.PlayButtonClick();
                Hide();
            });

            var xTxt = CreateLabel(closeGo.transform, "X", "X", 26f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center);
            xTxt.outlineWidth = 0.22f;
            xTxt.outlineColor = new Color32(42, 8, 4, 255);
            StretchFill(xTxt.rectTransform, 0f, 0f);

            _modalRoot.SetActive(false);
        }

        private void CreateCornerRivet(Transform parent, Vector2 anchor, Vector2 offset)
        {
            var rGo = new GameObject("Rivet", typeof(RectTransform), typeof(Image));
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

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float size, Color color, FontStyles style, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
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

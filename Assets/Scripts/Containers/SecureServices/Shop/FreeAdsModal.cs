using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    /// <summary>
    /// Free Ads Modal displaying the 5 Daily Rewarded Ad tiers.
    /// Tiers:
    /// - Tier 1: 100 Coins (1 Ad)
    /// - Tier 2: 150 Coins (2 Ads)
    /// - Tier 3: 200 Coins (2 Ads)
    /// - Tier 4: 250 Coins (3 Ads)
    /// - Tier 5: 300 Coins (4 Ads)
    /// </summary>
    public class FreeAdsModal : MonoBehaviour
    {
        public static FreeAdsModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalRoot;
        private Transform _cardsContainer;
        private TextMeshProUGUI _feedbackToastText;
        private List<GameObject> _tierCardGameObjects = new List<GameObject>();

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

        public void Show()
        {
            if (_modalRoot == null)
            {
                BuildUI();
            }

            _modalRoot.SetActive(true);
            RefreshTierCards();
        }

        public void Hide()
        {
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        public void RefreshTierCards()
        {
            foreach (var go in _tierCardGameObjects)
            {
                if (go != null) Destroy(go);
            }
            _tierCardGameObjects.Clear();

            if (_cardsContainer == null || FreeAdsManager.Instance == null) return;

            for (int i = 0; i < FreeAdsManager.Tiers.Length; i++)
            {
                var card = CreateTierCard(_cardsContainer, FreeAdsManager.Tiers[i]);
                _tierCardGameObjects.Add(card);
            }
        }

        private GameObject CreateTierCard(Transform parent, FreeAdTier tier)
        {
            var card = new GameObject($"TierCard_{tier.TierIndex}", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(parent, false);

            var rt = card.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(820, 85);

            var img = card.GetComponent<Image>();
            img.color = new Color(0.14f, 0.09f, 0.06f, 0.95f); // Deep wood

            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color(0.65f, 0.45f, 0.20f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);

            int watched = FreeAdsManager.Instance.GetAdsWatched(tier.TierIndex);
            bool isClaimed = FreeAdsManager.Instance.IsTierClaimed(tier.TierIndex);
            bool canClaim = FreeAdsManager.Instance.CanClaim(tier.TierIndex);

            // 1. Tier Name & Icon
            string tierTitle = $"TIER {tier.TierIndex + 1}";
            CreateText(card.transform, $"<color=#FFD700><b>{tierTitle}</b></color>", 24, new Vector2(-320, 16), TextAlignmentOptions.Left, 160);

            // 2. Coin Reward
            CreateText(card.transform, $"<color=#00FF88><b>+{tier.CoinReward:N0} COINS</b></color>", 26, new Vector2(-320, -18), TextAlignmentOptions.Left, 220);

            // 3. Ad Requirement Progress
            string progressText = isClaimed
                ? "<color=#888888>Completed for today!</color>"
                : $"Progress: <color=#00E5FF><b>{watched} / {tier.AdsRequired}</b> Ads Watched</color>";
            CreateText(card.transform, progressText, 21, new Vector2(-60, 0), TextAlignmentOptions.Left, 280);

            // 4. Action Button (Watch Ad / Claim / Claimed)
            var btnGo = new GameObject("ActionBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(card.transform, false);
            var btnRt = btnGo.GetComponent<RectTransform>();
            btnRt.sizeDelta = new Vector2(210, 52);
            btnRt.anchoredPosition = new Vector2(285, 0);

            var btnImg = btnGo.GetComponent<Image>();
            var btn = btnGo.GetComponent<Button>();

            if (isClaimed)
            {
                btnImg.color = new Color(0.25f, 0.25f, 0.25f, 1f); // Disabled gray
                btn.interactable = false;
                CreateText(btnGo.transform, "<color=#888888>CLAIMED</color>", 20, Vector2.zero, TextAlignmentOptions.Center, 200);
            }
            else if (canClaim)
            {
                btnImg.color = new Color(0.95f, 0.75f, 0.15f, 1f); // Bright Gold
                var btnOutline = btnGo.AddComponent<Outline>();
                btnOutline.effectColor = new Color(1f, 1f, 0.5f, 1f);
                btnOutline.effectDistance = new Vector2(2f, -2f);

                int idx = tier.TierIndex;
                btn.onClick.AddListener(() => OnClaimClicked(idx));
                CreateText(btnGo.transform, "<color=#000000><b>CLAIM!</b></color>", 22, Vector2.zero, TextAlignmentOptions.Center, 200);
            }
            else
            {
                btnImg.color = new Color(0.08f, 0.65f, 0.25f, 1f); // Vibrant Green
                int idx = tier.TierIndex;
                btn.onClick.AddListener(() => OnWatchAdClicked(idx));
                CreateText(btnGo.transform, "<b>WATCH AD</b>", 20, Vector2.zero, TextAlignmentOptions.Center, 200);
            }

            return card;
        }

        private void OnWatchAdClicked(int tierIndex)
        {
            if (LevelPlayMediationService.Instance != null)
            {
                LevelPlayMediationService.Instance.ShowRewardedAd($"free_coins_tier_{tierIndex + 1}", (completed) =>
                {
                    if (completed)
                    {
                        if (FreeAdsManager.Instance != null)
                        {
                            FreeAdsManager.Instance.WatchAd(tierIndex);
                            RefreshTierCards();

                            if (FreeAdsManager.Instance.CanClaim(tierIndex))
                            {
                                ShowToast($"<color=#00FF88>Ad completed! Click CLAIM to get your coins!</color>");
                            }
                            else
                            {
                                int current = FreeAdsManager.Instance.GetAdsWatched(tierIndex);
                                int total = FreeAdsManager.Tiers[tierIndex].AdsRequired;
                                ShowToast($"Ad completed ({current}/{total})! Watch {total - current} more to unlock.");
                            }
                        }
                    }
                    else
                    {
                        ShowToast("Ad was skipped or incomplete. Watch full ad to unlock coins!");
                    }
                });
            }
            else
            {
                // Fallback simulation
                if (FreeAdsManager.Instance != null)
                {
                    FreeAdsManager.Instance.WatchAd(tierIndex);
                    RefreshTierCards();
                }
            }
        }

        private async void OnClaimClicked(int tierIndex)
        {
            if (FreeAdsManager.Instance == null) return;

            int reward = FreeAdsManager.Tiers[tierIndex].CoinReward;
            bool success = await FreeAdsManager.Instance.ClaimRewardAsync(tierIndex);
            if (success)
            {
                ShowToast($"<color=#FFD700><b>Awesome! +{reward:N0} Coins added to your account!</b></color>");
                RefreshTierCards();
            }
        }

        private async void ShowToast(string message)
        {
            if (_feedbackToastText != null)
            {
                _feedbackToastText.text = message;
                _feedbackToastText.gameObject.SetActive(true);
                await Task.Delay(3000);
                if (_feedbackToastText != null)
                {
                    _feedbackToastText.gameObject.SetActive(false);
                }
            }
        }

        #region UI Construction Pipeline

        private void BuildUI()
        {
            var canvasGo = new GameObject("FreeAdsCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 97; // Above Coin Shop

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Fullscreen backdrop
            _modalRoot = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalRoot.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.02f, 0.02f, 0.04f, 0.88f);

            // Main Wood Window (Same 920x820 dimensions as Leaderboard)
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalRoot.transform, false);
            var winRect = winGo.GetComponent<RectTransform>();
            winRect.sizeDelta = new Vector2(920, 820);
            winRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.15f, 0.09f, 0.05f, 0.98f); // Deep wood

            // Gold Outer Border
            var outline = winGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.65f, 0.25f, 1f); // Rich gold
            outline.effectDistance = new Vector2(5f, -5f);

            // Header Ribbon
            var headerGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(winGo.transform, false);
            var hRect = headerGo.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.sizeDelta = new Vector2(0, 90);
            headerGo.GetComponent<Image>().color = new Color(0.25f, 0.14f, 0.07f, 1f);

            // Title Text
            CreateText(headerGo.transform, "<color=#FFD700><b>FREE DAILY COINS</b></color>", 38, new Vector2(0, -28), TextAlignmentOptions.Center, 800);

            // Subtitle
            CreateText(winGo.transform, "Watch short video ads to claim free coins daily!", 22, new Vector2(0, 310), TextAlignmentOptions.Center, 800);
            CreateText(winGo.transform, "<color=#00E5FF>Complete each tier to unlock up to +1,000 Free Coins every day!</color>", 19, new Vector2(0, 278), TextAlignmentOptions.Center, 800);

            // Cards Container
            var containerGo = new GameObject("CardsContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
            containerGo.transform.SetParent(winGo.transform, false);
            var cRect = containerGo.GetComponent<RectTransform>();
            cRect.sizeDelta = new Vector2(840, 480);
            cRect.anchoredPosition = new Vector2(0, -10);
            var vlg = containerGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            _cardsContainer = containerGo.transform;

            // Toast / Feedback Bar
            var toastGo = CreateText(winGo.transform, "", 21, new Vector2(0, -290), TextAlignmentOptions.Center, 800);
            _feedbackToastText = toastGo.GetComponent<TextMeshProUGUI>();
            _feedbackToastText.gameObject.SetActive(false);

            // Close Button (Top-Right X)
            var closeBtnGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeBtnGo.transform.SetParent(winGo.transform, false);
            var clbRect = closeBtnGo.GetComponent<RectTransform>();
            clbRect.anchorMin = new Vector2(1f, 1f);
            clbRect.anchorMax = new Vector2(1f, 1f);
            clbRect.sizeDelta = new Vector2(60, 60);
            clbRect.anchoredPosition = new Vector2(-20, -20);
            closeBtnGo.GetComponent<Image>().color = new Color(0.75f, 0.15f, 0.15f, 1f); // Red
            closeBtnGo.GetComponent<Button>().onClick.AddListener(Hide);
            CreateText(closeBtnGo.transform, "<b>X</b>", 28, Vector2.zero, TextAlignmentOptions.Center, 60);

            // Back to Shop Button
            var backBtnGo = new GameObject("BackBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            backBtnGo.transform.SetParent(winGo.transform, false);
            var bbRect = backBtnGo.GetComponent<RectTransform>();
            bbRect.sizeDelta = new Vector2(260, 52);
            bbRect.anchoredPosition = new Vector2(0, -345);
            backBtnGo.GetComponent<Image>().color = new Color(0.30f, 0.20f, 0.12f, 1f); // Brown
            var bbOutline = backBtnGo.AddComponent<Outline>();
            bbOutline.effectColor = new Color(0.7f, 0.5f, 0.2f, 1f);
            bbOutline.effectDistance = new Vector2(2f, -2f);
            backBtnGo.GetComponent<Button>().onClick.AddListener(Hide);
            CreateText(backBtnGo.transform, "<color=#FFD700><b>BACK TO STORE</b></color>", 20, Vector2.zero, TextAlignmentOptions.Center, 240);

            _modalRoot.SetActive(false);
        }

        private GameObject CreateText(Transform parent, string content, float fontSize, Vector2 anchoredPos, TextAlignmentOptions alignment, float width = 400)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 40);
            rt.anchoredPosition = anchoredPos;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = content;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.color = Color.white;

            return go;
        }

        #endregion
    }
}

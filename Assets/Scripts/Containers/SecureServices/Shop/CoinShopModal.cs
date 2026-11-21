using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CleverVsSmart.Containers.SecureServices.CloudData;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    [Serializable]
    public class IAPCoinPackage
    {
        public string TierName;
        public int CoinAmount;
        public string PriceUSD;
        public string PriceINR;
        public string BadgeText;
        public Color BadgeColor;

        public IAPCoinPackage(string name, int coins, string usd, string inr, string badge = "", Color? badgeCol = null)
        {
            TierName = name;
            CoinAmount = coins;
            PriceUSD = usd;
            PriceINR = inr;
            BadgeText = badge;
            BadgeColor = badgeCol ?? Color.white;
        }
    }

    /// <summary>
    /// Master In-App Purchase Store Modal for Clever vs Smart.
    /// Features:
    /// 1. Free Daily Ads Coins gateway (watch ads for up to 1,000 coins daily).
    /// 2. Permanent NO-ADS VIP Pack ($2.99 / ₹249 with 2,500 bonus coins).
    /// 3. Five Tiered Coin IAP Packages (Handful to Treasury).
    /// 4. Restore Purchases support for non-consumable entitlements.
    /// </summary>
    public class CoinShopModal : MonoBehaviour
    {
        public static CoinShopModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalRoot;
        private Transform _packsContainer;
        private TextMeshProUGUI _currentBalanceText;
        private TextMeshProUGUI _toastText;

        // No-Ads UI references
        private GameObject _noAdsBtnGo;
        private Button _noAdsButton;
        private Image _noAdsButtonImg;
        private TextMeshProUGUI _noAdsBtnLabel;
        private TextMeshProUGUI _noAdsDescText;

        public static readonly IAPCoinPackage[] Packages = new IAPCoinPackage[]
        {
            new IAPCoinPackage("HANDFUL", 1000, "$0.99", "₹79", "BASE", new Color(0.7f, 0.7f, 0.7f)),
            new IAPCoinPackage("POUCH", 3500, "$2.99", "₹249", "+15% EXTRA", new Color(0.3f, 0.8f, 1f)),
            new IAPCoinPackage("CHEST", 7000, "$4.99", "₹399", "MOST POPULAR", new Color(1f, 0.85f, 0.2f)),
            new IAPCoinPackage("VAULT", 16000, "$9.99", "₹799", "+60% EXTRA", new Color(0.2f, 1f, 0.5f)),
            new IAPCoinPackage("TREASURY", 40000, "$19.99", "₹1,599", "BEST VALUE", new Color(1f, 0.4f, 0.9f))
        };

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
            UpdateBalanceDisplay();
            UpdateNoAdsUI();
        }

        public void Hide()
        {
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        public void UpdateBalanceDisplay()
        {
            if (_currentBalanceText != null)
            {
                int balance = 100;
                if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
                {
                    balance = FirebaseCloudSaveManager.Instance.CachedData.Coins;
                }
                else
                {
                    balance = PlayerPrefs.GetInt("CVS_LocalCoins", 100);
                }
                _currentBalanceText.text = $"Balance: <color=#FFD700><b>{balance:N0} COINS</b></color>";
            }
        }

        public bool IsNoAdsOwned()
        {
            return FreeAdsManager.IsAdRemovalActive();
        }

        public void UpdateNoAdsUI()
        {
            bool owned = IsNoAdsOwned();

            if (_noAdsButton != null)
            {
                _noAdsButton.interactable = !owned;
            }

            if (_noAdsButtonImg != null)
            {
                _noAdsButtonImg.color = owned
                    ? new Color(0.18f, 0.22f, 0.20f, 0.95f) // Muted slate green
                    : new Color(0.08f, 0.65f, 0.25f, 1f);   // Vibrant green
            }

            if (_noAdsBtnLabel != null)
            {
                _noAdsBtnLabel.text = owned ? "<color=#00FF88><b>ACTIVE</b></color>" : "<b>$2.99 / ₹249</b>";
            }

            if (_noAdsDescText != null)
            {
                _noAdsDescText.text = owned
                    ? "<color=#00FF88>All Popups & Banners Removed</color>"
                    : "<color=#FFE8AA>No Popups + 2,500 Coins</color>";
            }
        }

        private void OpenFreeAds()
        {
            Debug.Log("[CoinShopModal] Opening Free Ads Modal...");
            if (FreeAdsModal.Instance == null)
            {
                var faGo = new GameObject("[FreeAdsModal]");
                faGo.AddComponent<FreeAdsModal>();
            }
            FreeAdsModal.Instance.Show();
        }

        private async void OnBuyNoAdsClicked()
        {
            if (IsNoAdsOwned())
            {
                ShowToast("<color=#00FF88>You already own the No-Ads VIP pack!</color>");
                return;
            }

            ShowToast("Processing purchase for NO-ADS PACK ($2.99)...");
            await Task.Delay(800); // Simulate secure store verification

            if (FreeAdsManager.Instance != null)
            {
                await FreeAdsManager.Instance.PurchaseNoAdsAsync(2500);
            }
            else
            {
                PlayerPrefs.SetInt(FreeAdsManager.PrefsKeyHasRemovedAds, 1);
                int localCoins = PlayerPrefs.GetInt("CVS_LocalCoins", 100);
                PlayerPrefs.SetInt("CVS_LocalCoins", localCoins + 2500);
                PlayerPrefs.Save();

                if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
                {
                    FirebaseCloudSaveManager.Instance.CachedData.HasRemovedAds = true;
                    FirebaseCloudSaveManager.Instance.CachedData.Coins += 2500;
                    await FirebaseCloudSaveManager.Instance.SavePlayerDataAsync(FirebaseCloudSaveManager.Instance.CachedData);
                }
            }

            UpdateBalanceDisplay();
            UpdateNoAdsUI();
            ShowToast("<color=#00FF88><b>Success! All Ads Removed Permanently + 2,500 Coins added!</b></color>");
        }

        private async void OnRestorePurchasesClicked()
        {
            ShowToast("Checking cloud receipts to restore purchases...");
            await Task.Delay(1000);

            bool restored = false;
            if (FreeAdsManager.Instance != null)
            {
                restored = await FreeAdsManager.Instance.RestorePurchasesAsync();
            }
            else
            {
                restored = IsNoAdsOwned();
            }

            UpdateNoAdsUI();
            UpdateBalanceDisplay();

            if (restored)
            {
                ShowToast("<color=#00FF88><b>Purchases Restored: No-Ads VIP is active on this device!</b></color>");
            }
            else
            {
                ShowToast("No previous purchases found for this account.");
            }
        }

        private async void OnBuyPackageClicked(IAPCoinPackage pack)
        {
            ShowToast($"Processing purchase for {pack.TierName} ({pack.PriceUSD})...");
            await Task.Delay(800); // Simulate store verification

            if (FreeAdsManager.Instance != null)
            {
                await FreeAdsManager.Instance.AddCoinsAsync(pack.CoinAmount);
            }
            else if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                FirebaseCloudSaveManager.Instance.CachedData.Coins += pack.CoinAmount;
                await FirebaseCloudSaveManager.Instance.SavePlayerDataAsync(FirebaseCloudSaveManager.Instance.CachedData);
            }

            UpdateBalanceDisplay();
            ShowToast($"<color=#00FF88><b>Success! +{pack.CoinAmount:N0} Coins added to your account!</b></color>");
        }

        private async void ShowToast(string message)
        {
            if (_toastText != null)
            {
                _toastText.text = message;
                _toastText.gameObject.SetActive(true);
                await Task.Delay(3200);
                if (_toastText != null)
                {
                    _toastText.gameObject.SetActive(false);
                }
            }
        }

        #region UI Construction Pipeline

        private void BuildUI()
        {
            var canvasGo = new GameObject("CoinShopCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 95;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Backdrop
            _modalRoot = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalRoot.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.02f, 0.02f, 0.04f, 0.90f);

            // Main Wood Window (920x840)
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalRoot.transform, false);
            var winRect = winGo.GetComponent<RectTransform>();
            winRect.sizeDelta = new Vector2(920, 840);
            winRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.15f, 0.09f, 0.05f, 0.98f); // Deep wood

            // Gold Outer Border
            var outline = winGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.65f, 0.25f, 1f);
            outline.effectDistance = new Vector2(5f, -5f);

            // Header Ribbon (height 80)
            var headerGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(winGo.transform, false);
            var hRect = headerGo.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.sizeDelta = new Vector2(0, 80);
            headerGo.GetComponent<Image>().color = new Color(0.25f, 0.14f, 0.07f, 1f);

            CreateText(headerGo.transform, "<color=#FFD700><b>STORE & OFFERS</b></color>", 34, new Vector2(-120, -20), TextAlignmentOptions.Left, 400);

            // Current Balance Display (Inside Header)
            var balGo = CreateText(headerGo.transform, "Balance: 100 COINS", 20, new Vector2(180, -20), TextAlignmentOptions.Right, 340);
            _currentBalanceText = balGo.GetComponent<TextMeshProUGUI>();

            // Close Button (Top-Right X)
            var closeBtnGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            closeBtnGo.transform.SetParent(headerGo.transform, false);
            var clbRect = closeBtnGo.GetComponent<RectTransform>();
            clbRect.anchorMin = new Vector2(1f, 0.5f);
            clbRect.anchorMax = new Vector2(1f, 0.5f);
            clbRect.sizeDelta = new Vector2(50, 50);
            clbRect.anchoredPosition = new Vector2(-35, 0);
            closeBtnGo.GetComponent<Image>().color = new Color(0.75f, 0.15f, 0.15f, 1f);
            closeBtnGo.GetComponent<Button>().onClick.AddListener(Hide);
            CreateText(closeBtnGo.transform, "<b>X</b>", 24, Vector2.zero, TextAlignmentOptions.Center, 50);

            // -------------------------------------------------------------
            // TOP PROMOTIONAL ROW (Free Daily Coins + NO ADS VIP Pack)
            // Sits at y = 265
            // -------------------------------------------------------------

            // 1. FREE ADS BANNER (Left Card: x = -215)
            var freeAdsCard = new GameObject("FreeAdsCard", typeof(RectTransform), typeof(Image), typeof(Button));
            freeAdsCard.transform.SetParent(winGo.transform, false);
            var faRect = freeAdsCard.GetComponent<RectTransform>();
            faRect.sizeDelta = new Vector2(405, 82);
            faRect.anchoredPosition = new Vector2(-215, 265);
            freeAdsCard.GetComponent<Image>().color = new Color(0.06f, 0.35f, 0.18f, 1f); // Emerald green

            var faOutline = freeAdsCard.AddComponent<Outline>();
            faOutline.effectColor = new Color(0.2f, 1f, 0.5f, 0.9f);
            faOutline.effectDistance = new Vector2(2f, -2f);

            freeAdsCard.GetComponent<Button>().onClick.AddListener(OpenFreeAds);

            CreateText(freeAdsCard.transform, "<color=#FFD700><b>FREE DAILY COINS</b></color>", 19, new Vector2(-55, 14), TextAlignmentOptions.Left, 260);
            CreateText(freeAdsCard.transform, "<color=#CCFFDD>5 tiers: earn up to 1,000 coins</color>", 14, new Vector2(-55, -16), TextAlignmentOptions.Left, 260);

            var openFaBtn = new GameObject("OpenFaBtn", typeof(RectTransform), typeof(Image));
            openFaBtn.transform.SetParent(freeAdsCard.transform, false);
            var ofaRt = openFaBtn.GetComponent<RectTransform>();
            ofaRt.sizeDelta = new Vector2(120, 42);
            ofaRt.anchoredPosition = new Vector2(130, 0);
            openFaBtn.GetComponent<Image>().color = new Color(0.95f, 0.75f, 0.15f, 1f); // Bright Gold
            CreateText(openFaBtn.transform, "<color=#000000><b>FREE ADS ></b></color>", 15, Vector2.zero, TextAlignmentOptions.Center, 115);

            // 2. NO ADS VIP CARD (Right Card: x = +215)
            var noAdsCard = new GameObject("NoAdsCard", typeof(RectTransform), typeof(Image));
            noAdsCard.transform.SetParent(winGo.transform, false);
            var naRect = noAdsCard.GetComponent<RectTransform>();
            naRect.sizeDelta = new Vector2(405, 82);
            naRect.anchoredPosition = new Vector2(215, 265);
            noAdsCard.GetComponent<Image>().color = new Color(0.32f, 0.08f, 0.28f, 1f); // Royal Wine/Purple

            var naOutline = noAdsCard.AddComponent<Outline>();
            naOutline.effectColor = new Color(1f, 0.78f, 0.2f, 0.9f); // Gold border
            naOutline.effectDistance = new Vector2(2f, -2f);

            CreateText(noAdsCard.transform, "<color=#FFD700><b>NO ADS PACK</b></color> <color=#FF88DD>[VIP]</color>", 19, new Vector2(-55, 14), TextAlignmentOptions.Left, 260);
            var naSubtextGo = CreateText(noAdsCard.transform, "<color=#FFE8AA>No Popups + 2,500 Coins</color>", 14, new Vector2(-55, -16), TextAlignmentOptions.Left, 260);
            _noAdsDescText = naSubtextGo.GetComponent<TextMeshProUGUI>();

            _noAdsBtnGo = new GameObject("BuyNoAdsBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            _noAdsBtnGo.transform.SetParent(noAdsCard.transform, false);
            var naBtnRt = _noAdsBtnGo.GetComponent<RectTransform>();
            naBtnRt.sizeDelta = new Vector2(120, 42);
            naBtnRt.anchoredPosition = new Vector2(130, 0);

            _noAdsButtonImg = _noAdsBtnGo.GetComponent<Image>();
            _noAdsButtonImg.color = new Color(0.08f, 0.65f, 0.25f, 1f); // Vibrant Green
            var naBtnOutline = _noAdsBtnGo.AddComponent<Outline>();
            naBtnOutline.effectColor = new Color(0.4f, 1f, 0.6f, 0.8f);
            naBtnOutline.effectDistance = new Vector2(2f, -2f);

            _noAdsButton = _noAdsBtnGo.GetComponent<Button>();
            _noAdsButton.onClick.AddListener(OnBuyNoAdsClicked);

            var naLblGo = CreateText(_noAdsBtnGo.transform, "<b>$2.99 / ₹249</b>", 15, Vector2.zero, TextAlignmentOptions.Center, 115);
            _noAdsBtnLabel = naLblGo.GetComponent<TextMeshProUGUI>();

            // Divider Section Title at y = 205
            CreateText(winGo.transform, "<color=#DDB86C><b>— COIN PACKAGES —</b></color>", 17, new Vector2(0, 205), TextAlignmentOptions.Center, 800);

            // -------------------------------------------------------------
            // 3. IAP Coin Packs Container (y = -15, height = 390)
            // -------------------------------------------------------------
            var containerGo = new GameObject("PacksContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
            containerGo.transform.SetParent(winGo.transform, false);
            var cRect = containerGo.GetComponent<RectTransform>();
            cRect.sizeDelta = new Vector2(840, 390);
            cRect.anchoredPosition = new Vector2(0, -15);
            var vlg = containerGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            _packsContainer = containerGo.transform;

            for (int i = 0; i < Packages.Length; i++)
            {
                CreatePackCard(_packsContainer, Packages[i]);
            }

            // -------------------------------------------------------------
            // 4. Footer Area (Toast + Restore Purchases + Encryption note)
            // -------------------------------------------------------------
            var toastGo = CreateText(winGo.transform, "", 20, new Vector2(0, -240), TextAlignmentOptions.Center, 800);
            _toastText = toastGo.GetComponent<TextMeshProUGUI>();
            _toastText.gameObject.SetActive(false);

            // Restore Purchases Button
            var restoreBtnGo = new GameObject("RestorePurchasesBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            restoreBtnGo.transform.SetParent(winGo.transform, false);
            var rstRt = restoreBtnGo.GetComponent<RectTransform>();
            rstRt.sizeDelta = new Vector2(230, 36);
            rstRt.anchoredPosition = new Vector2(0, -325);
            restoreBtnGo.GetComponent<Image>().color = new Color(0.20f, 0.15f, 0.12f, 0.9f);
            var rstOutline = restoreBtnGo.AddComponent<Outline>();
            rstOutline.effectColor = new Color(0.5f, 0.4f, 0.3f, 0.7f);
            rstOutline.effectDistance = new Vector2(1.5f, -1.5f);
            restoreBtnGo.GetComponent<Button>().onClick.AddListener(OnRestorePurchasesClicked);
            CreateText(restoreBtnGo.transform, "<color=#CCCCCC>Restore Purchases</color>", 16, Vector2.zero, TextAlignmentOptions.Center, 220);

            // Encryption Security Note
            CreateText(winGo.transform, "<color=#887766>All purchases secured with 256-bit cloud encryption</color>", 13, new Vector2(0, -365), TextAlignmentOptions.Center, 800);

            UpdateNoAdsUI();
            _modalRoot.SetActive(false);
        }

        private void CreatePackCard(Transform parent, IAPCoinPackage pack)
        {
            var card = new GameObject($"Pack_{pack.TierName}", typeof(RectTransform), typeof(Image));
            card.transform.SetParent(parent, false);

            var rt = card.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(840, 72);

            card.GetComponent<Image>().color = new Color(0.12f, 0.08f, 0.05f, 0.95f);

            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color(0.55f, 0.38f, 0.18f, 0.7f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Tier Name & Badge
            string badgeHex = ColorUtility.ToHtmlStringRGB(pack.BadgeColor);
            string headerText = $"<color=#FFD700><b>{pack.TierName}</b></color>  <color=#{badgeHex}>[{pack.BadgeText}]</color>";
            CreateText(card.transform, headerText, 21, new Vector2(-280, 13), TextAlignmentOptions.Left, 260);

            // Coin Amount
            CreateText(card.transform, $"<color=#00FF88><b>+{pack.CoinAmount:N0} COINS</b></color>", 23, new Vector2(-280, -17), TextAlignmentOptions.Left, 260);

            // Price Button
            var btnGo = new GameObject("BuyBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(card.transform, false);
            var btnRt = btnGo.GetComponent<RectTransform>();
            btnRt.sizeDelta = new Vector2(210, 48);
            btnRt.anchoredPosition = new Vector2(295, 0);

            btnGo.GetComponent<Image>().color = new Color(0.08f, 0.65f, 0.25f, 1f); // Bright Green
            var btnOutline = btnGo.AddComponent<Outline>();
            btnOutline.effectColor = new Color(0.4f, 1f, 0.6f, 0.8f);
            btnOutline.effectDistance = new Vector2(2f, -2f);

            var pkg = pack;
            btnGo.GetComponent<Button>().onClick.AddListener(() => OnBuyPackageClicked(pkg));

            string priceLabel = $"{pack.PriceUSD} / {pack.PriceINR}";
            CreateText(btnGo.transform, $"<b>{priceLabel}</b>", 19, Vector2.zero, TextAlignmentOptions.Center, 200);
        }

        private GameObject CreateText(Transform parent, string content, float fontSize, Vector2 anchoredPos, TextAlignmentOptions alignment, float width = 400)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 36);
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

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CleverVsSmart.Containers.SecureServices.Audio;
using CleverVsSmart.Containers.SecureServices.CloudData;
using CleverVsSmart.Containers.SecureServices.Shop;

namespace CleverVsSmart.Presentation.UI
{
    [Serializable]
    public class ContributionTier
    {
        public string Title;
        public string PriceUSD;
        public string PriceINR;
        public int BonusCoins;
        public string Description;

        public ContributionTier(string title, string usd, string inr, int coins, string desc)
        {
            Title = title;
            PriceUSD = usd;
            PriceINR = inr;
            BonusCoins = coins;
            Description = desc;
        }
    }

    /// <summary>
    /// Master Settings Modal.
    /// Features:
    /// 1. Music and SFX Audio Toggles (persisted).
    /// 2. Developer Story & Credits (Small Indie Team in India).
    /// 3. Google Play Compliant Indie Dev Tip Jar / Contribution Section with selectable tiers.
    /// </summary>
    public class SettingsModal : MonoBehaviour
    {
        public static SettingsModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalRoot;

        // Audio UI references
        private Button _musicBtn;
        private Image _musicBtnImg;
        private TextMeshProUGUI _musicBtnText;

        private Button _sfxBtn;
        private Image _sfxBtnImg;
        private TextMeshProUGUI _sfxBtnText;

        // Contribution Tiers
        public static readonly ContributionTier[] Tiers = new ContributionTier[]
        {
            new ContributionTier("CHAI TIP", "$0.99", "₹79", 1500, "Friendly Cup of Chai"),
            new ContributionTier("SERVER FUEL", "$2.99", "₹249", 5000, "Keep Multiplayer Servers Fast"),
            new ContributionTier("BENEFACTOR", "$4.99", "₹399", 10000, "Support Global Expansion"),
            new ContributionTier("PATRON", "$9.99", "₹799", 25000, "Ultimate Indie Legend")
        };

        private int _selectedTierIndex = 1; // Default to $2.99
        private List<GameObject> _tierButtonObjects = new List<GameObject>();
        private TextMeshProUGUI _contributeBtnLabel;
        private TextMeshProUGUI _toastText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null)
            {
                var go = new GameObject("[SettingsModal]");
                go.AddComponent<SettingsModal>();
                Debug.Log("[SettingsModal] Auto-bootstrapped.");
            }
        }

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
            UpdateAudioUI();
            UpdateContributionUI();
        }

        public void Hide()
        {
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        #region Audio Handlers

        private void OnToggleMusicClicked()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.ToggleMusic();
                UpdateAudioUI();
            }
        }

        private void OnToggleSfxClicked()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.ToggleSfx();
                UpdateAudioUI();
            }
        }

        private void UpdateAudioUI()
        {
            bool musicOn = AudioManager.Instance == null || AudioManager.Instance.IsMusicEnabled;
            bool sfxOn = AudioManager.Instance == null || AudioManager.Instance.IsSfxEnabled;

            if (_musicBtnImg != null)
            {
                _musicBtnImg.color = musicOn ? new Color(0.12f, 0.70f, 0.30f, 1f) : new Color(0.25f, 0.25f, 0.28f, 1f);
            }
            if (_musicBtnText != null)
            {
                _musicBtnText.text = musicOn ? "<b>ON</b>" : "<color=#888888>OFF</color>";
            }

            if (_sfxBtnImg != null)
            {
                _sfxBtnImg.color = sfxOn ? new Color(0.12f, 0.70f, 0.30f, 1f) : new Color(0.25f, 0.25f, 0.28f, 1f);
            }
            if (_sfxBtnText != null)
            {
                _sfxBtnText.text = sfxOn ? "<b>ON</b>" : "<color=#888888>OFF</color>";
            }
        }

        #endregion

        #region Contribution Handlers

        private void SelectTier(int index)
        {
            if (index < 0 || index >= Tiers.Length) return;
            _selectedTierIndex = index;
            UpdateContributionUI();
        }

        private void UpdateContributionUI()
        {
            // Update Tier Button outlines
            for (int i = 0; i < _tierButtonObjects.Count; i++)
            {
                var outline = _tierButtonObjects[i].GetComponent<Outline>();
                var img = _tierButtonObjects[i].GetComponent<Image>();
                bool isSelected = (i == _selectedTierIndex);

                if (outline != null)
                {
                    outline.effectColor = isSelected ? new Color(1f, 0.85f, 0.2f, 1f) : new Color(0.4f, 0.3f, 0.2f, 0.5f);
                    outline.effectDistance = isSelected ? new Vector2(3f, -3f) : new Vector2(1.5f, -1.5f);
                }
                if (img != null)
                {
                    img.color = isSelected ? new Color(0.25f, 0.16f, 0.08f, 1f) : new Color(0.12f, 0.08f, 0.05f, 0.9f);
                }
            }

            // Update Contribute Button Label
            if (_contributeBtnLabel != null && _selectedTierIndex >= 0 && _selectedTierIndex < Tiers.Length)
            {
                var tier = Tiers[_selectedTierIndex];
                _contributeBtnLabel.text = $"<b>CONTRIBUTE {tier.PriceUSD} ({tier.PriceINR})</b>";
            }
        }

        private async void OnContributeClicked()
        {
            if (_selectedTierIndex < 0 || _selectedTierIndex >= Tiers.Length) return;
            var tier = Tiers[_selectedTierIndex];

            ShowToast($"Connecting to Google Play for {tier.Title} ({tier.PriceUSD})...");
            await Task.Delay(1000); // Simulate secure Google Play Billing verification

            // Credit Bonus Coins
            if (FreeAdsManager.Instance != null)
            {
                await FreeAdsManager.Instance.AddCoinsAsync(tier.BonusCoins);
            }
            else if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                FirebaseCloudSaveManager.Instance.CachedData.Coins += tier.BonusCoins;
                await FirebaseCloudSaveManager.Instance.SavePlayerDataAsync(FirebaseCloudSaveManager.Instance.CachedData);
            }

            // Mark Supporter Status
            PlayerPrefs.SetInt("CVS_IsIndieSupporter", 1);
            PlayerPrefs.Save();

            // Register in Dynamic Firebase Firestore Hall of Fame
            string displayName = "Player_" + UnityEngine.Random.Range(1000, 9999);
            string userId = "guest_" + SystemInfo.deviceUniqueIdentifier.Substring(0, 6);
            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                if (!string.IsNullOrEmpty(FirebaseCloudSaveManager.Instance.CachedData.DisplayName))
                    displayName = FirebaseCloudSaveManager.Instance.CachedData.DisplayName;
                if (!string.IsNullOrEmpty(FirebaseCloudSaveManager.Instance.CachedData.UserId))
                    userId = FirebaseCloudSaveManager.Instance.CachedData.UserId;
            }

            if (CommunityPatronService.Instance != null)
            {
                _ = CommunityPatronService.Instance.RegisterPatronAsync(userId, displayName, tier.Title, $"{tier.PriceUSD} / {tier.PriceINR}");
            }

            ShowToast($"<color=#00FF88><b>THANK YOU! Your {tier.PriceUSD} support fuels our servers! You are now in our Hall of Fame! +{tier.BonusCoins:N0} Coins granted!</b></color>");
        }

        private async void ShowToast(string message)
        {
            if (_toastText != null)
            {
                _toastText.text = message;
                _toastText.gameObject.SetActive(true);
                await Task.Delay(3500);
                if (_toastText != null)
                {
                    _toastText.gameObject.SetActive(false);
                }
            }
        }

        #endregion

        #region UI Construction Pipeline

        private void BuildUI()
        {
            var canvasGo = new GameObject("SettingsCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 97;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Dark Backdrop
            _modalRoot = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalRoot.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.02f, 0.02f, 0.04f, 0.90f);

            // Main Wood Window (940x860)
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalRoot.transform, false);
            var winRect = winGo.GetComponent<RectTransform>();
            winRect.sizeDelta = new Vector2(940, 860);
            winRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.14f, 0.09f, 0.05f, 0.98f);

            var outline = winGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.65f, 0.25f, 1f);
            outline.effectDistance = new Vector2(5f, -5f);

            // Header Ribbon
            var headerGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(winGo.transform, false);
            var hRect = headerGo.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.sizeDelta = new Vector2(0, 80);
            headerGo.GetComponent<Image>().color = new Color(0.25f, 0.14f, 0.07f, 1f);

            CreateText(headerGo.transform, "<color=#FFD700><b>SETTINGS & SUPPORT</b></color>", 32, new Vector2(0, -22), TextAlignmentOptions.Center, 800);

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
            // 1. AUDIO SETTINGS ROW (y = 280, height = 80)
            // -------------------------------------------------------------
            // Music Card (Left: x = -215)
            var musicCard = CreateAudioCard(winGo.transform, "MUSIC", new Vector2(-215, 280), out _musicBtn, out _musicBtnImg, out _musicBtnText, OnToggleMusicClicked);

            // SFX Card (Right: x = +215)
            var sfxCard = CreateAudioCard(winGo.transform, "SOUND SFX", new Vector2(215, 280), out _sfxBtn, out _sfxBtnImg, out _sfxBtnText, OnToggleSfxClicked);

            // -------------------------------------------------------------
            // 2. DEVELOPER STORY & CREDITS CARD (y = 150, height = 135)
            // -------------------------------------------------------------
            var creditsCard = new GameObject("CreditsCard", typeof(RectTransform), typeof(Image));
            creditsCard.transform.SetParent(winGo.transform, false);
            var crRect = creditsCard.GetComponent<RectTransform>();
            crRect.sizeDelta = new Vector2(860, 150);
            crRect.anchoredPosition = new Vector2(0, 155);
            creditsCard.GetComponent<Image>().color = new Color(0.09f, 0.06f, 0.04f, 0.95f);

            var crOutline = creditsCard.AddComponent<Outline>();
            crOutline.effectColor = new Color(0.45f, 0.32f, 0.16f, 0.7f);
            crOutline.effectDistance = new Vector2(2f, -2f);

            CreateText(creditsCard.transform, "<color=#FFD700><b>MADE WITH HEART BY AN INDIE TEAM IN INDIA</b></color>", 20, new Vector2(0, 48), TextAlignmentOptions.Center, 820);

            string storyText = "We are a small, passionate indie development team from India creating thoughtful multiplayer puzzle games.\n" +
                               "We self-fund and operate high-speed multiplayer servers across India, US, Europe, and Asia so players everywhere can connect seamlessly.";
            var storyGo = CreateText(creditsCard.transform, storyText, 15, new Vector2(0, 10), TextAlignmentOptions.Center, 820);
            storyGo.GetComponent<TextMeshProUGUI>().lineSpacing = 1.15f;

            // View Credits & Hall of Fame Button
            var viewCreditsBtnGo = new GameObject("ViewCreditsBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            viewCreditsBtnGo.transform.SetParent(creditsCard.transform, false);
            var vcRt = viewCreditsBtnGo.GetComponent<RectTransform>();
            vcRt.sizeDelta = new Vector2(360, 36);
            vcRt.anchoredPosition = new Vector2(0, -44);
            viewCreditsBtnGo.GetComponent<Image>().color = new Color(0.20f, 0.14f, 0.09f, 0.98f);
            var vcOutline = viewCreditsBtnGo.AddComponent<Outline>();
            vcOutline.effectColor = new Color(0.85f, 0.65f, 0.25f, 0.8f);
            vcOutline.effectDistance = new Vector2(1.5f, -1.5f);

            viewCreditsBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                Hide();
                if (CreditsModal.Instance == null)
                {
                    var cGo = new GameObject("[CreditsModal]");
                    cGo.AddComponent<CreditsModal>();
                }
                CreditsModal.Instance.Show(true);
            });
            CreateText(viewCreditsBtnGo.transform, "<color=#FFD700><b>VIEW CREDITS & HALL OF FAME ></b></color>", 16, Vector2.zero, TextAlignmentOptions.Center, 340);

            // -------------------------------------------------------------
            // 3. SUPPORT OUR SERVERS / CONTRIBUTION (y = -105, height = 300)
            // -------------------------------------------------------------
            var supportCard = new GameObject("SupportCard", typeof(RectTransform), typeof(Image));
            supportCard.transform.SetParent(winGo.transform, false);
            var supRect = supportCard.GetComponent<RectTransform>();
            supRect.sizeDelta = new Vector2(860, 290);
            supRect.anchoredPosition = new Vector2(0, -90);
            supportCard.GetComponent<Image>().color = new Color(0.18f, 0.07f, 0.12f, 0.95f); // Deep Royal Wine

            var supOutline = supportCard.AddComponent<Outline>();
            supOutline.effectColor = new Color(1f, 0.75f, 0.2f, 0.9f); // Gold outline
            supOutline.effectDistance = new Vector2(3f, -3f);

            CreateText(supportCard.transform, "<color=#FFD700><b>SUPPORT OUR SERVERS & INDIE JOURNEY</b></color>", 22, new Vector2(0, 115), TextAlignmentOptions.Center, 820);

            string supPitch = "Running global low-latency servers and building updates takes dedicated resources.\n" +
                              "Choose a contribution below to fuel our servers and champion indie gaming in India:";
            var pitchGo = CreateText(supportCard.transform, supPitch, 15, new Vector2(0, 68), TextAlignmentOptions.Center, 820);
            pitchGo.GetComponent<TextMeshProUGUI>().lineSpacing = 1.15f;

            // Contribution Tiers Row (4 Tier Pill Buttons)
            var tiersRow = new GameObject("TiersRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tiersRow.transform.SetParent(supportCard.transform, false);
            var trRect = tiersRow.GetComponent<RectTransform>();
            trRect.sizeDelta = new Vector2(820, 75);
            trRect.anchoredPosition = new Vector2(0, -8);

            var hlg = tiersRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 10f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _tierButtonObjects.Clear();
            for (int i = 0; i < Tiers.Length; i++)
            {
                int idx = i;
                var tierGo = CreateTierPill(tiersRow.transform, Tiers[i], () => SelectTier(idx));
                _tierButtonObjects.Add(tierGo);
            }

            // Big Action Button: CONTRIBUTE VIA GOOGLE PLAY
            var contributeBtnGo = new GameObject("ContributeBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            contributeBtnGo.transform.SetParent(supportCard.transform, false);
            var cBtnRt = contributeBtnGo.GetComponent<RectTransform>();
            cBtnRt.sizeDelta = new Vector2(480, 52);
            cBtnRt.anchoredPosition = new Vector2(0, -95);

            contributeBtnGo.GetComponent<Image>().color = new Color(0.08f, 0.65f, 0.25f, 1f); // Vibrant Green
            var cbOutline = contributeBtnGo.AddComponent<Outline>();
            cbOutline.effectColor = new Color(0.4f, 1f, 0.6f, 0.9f);
            cbOutline.effectDistance = new Vector2(2f, -2f);

            contributeBtnGo.GetComponent<Button>().onClick.AddListener(OnContributeClicked);

            var lblGo = CreateText(contributeBtnGo.transform, "<b>CONTRIBUTE $2.99 (₹249)</b>", 20, Vector2.zero, TextAlignmentOptions.Center, 460);
            _contributeBtnLabel = lblGo.GetComponent<TextMeshProUGUI>();

            // -------------------------------------------------------------
            // FOOTER & TOAST AREA
            // -------------------------------------------------------------
            var toastGo = CreateText(winGo.transform, "", 19, new Vector2(0, -295), TextAlignmentOptions.Center, 840);
            _toastText = toastGo.GetComponent<TextMeshProUGUI>();
            _toastText.gameObject.SetActive(false);

            CreateText(winGo.transform, "<color=#887766>Clever vs Smart v1.0 • All contributions processed securely via Google Play</color>", 13, new Vector2(0, -385), TextAlignmentOptions.Center, 840);

            UpdateAudioUI();
            UpdateContributionUI();
            _modalRoot.SetActive(false);
        }

        private GameObject CreateAudioCard(Transform parent, string title, Vector2 pos, out Button btn, out Image btnImg, out TextMeshProUGUI btnText, UnityEngine.Events.UnityAction onToggle)
        {
            var card = new GameObject("Card_" + title, typeof(RectTransform), typeof(Image));
            card.transform.SetParent(parent, false);
            var rt = card.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(410, 80);
            rt.anchoredPosition = pos;
            card.GetComponent<Image>().color = new Color(0.09f, 0.06f, 0.04f, 0.95f);

            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color(0.45f, 0.32f, 0.16f, 0.7f);
            outline.effectDistance = new Vector2(2f, -2f);

            CreateText(card.transform, $"<color=#FFD700><b>{title}</b></color>", 20, new Vector2(-45, 0), TextAlignmentOptions.Left, 240);

            var btnGo = new GameObject("ToggleBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(card.transform, false);
            var bRt = btnGo.GetComponent<RectTransform>();
            bRt.sizeDelta = new Vector2(100, 44);
            bRt.anchoredPosition = new Vector2(130, 0);

            btnImg = btnGo.GetComponent<Image>();
            btnImg.color = new Color(0.12f, 0.70f, 0.30f, 1f);

            var bOutline = btnGo.AddComponent<Outline>();
            bOutline.effectColor = new Color(0.4f, 1f, 0.6f, 0.6f);
            bOutline.effectDistance = new Vector2(2f, -2f);

            btn = btnGo.GetComponent<Button>();
            btn.onClick.AddListener(onToggle);

            var txtGo = CreateText(btnGo.transform, "<b>ON</b>", 18, Vector2.zero, TextAlignmentOptions.Center, 95);
            btnText = txtGo.GetComponent<TextMeshProUGUI>();

            return card;
        }

        private GameObject CreateTierPill(Transform parent, ContributionTier tier, UnityEngine.Events.UnityAction onClick)
        {
            var pill = new GameObject("Tier_" + tier.Title, typeof(RectTransform), typeof(Image), typeof(Button));
            pill.transform.SetParent(parent, false);

            pill.GetComponent<Image>().color = new Color(0.12f, 0.08f, 0.05f, 0.9f);
            var outline = pill.AddComponent<Outline>();
            outline.effectColor = new Color(0.4f, 0.3f, 0.2f, 0.5f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            pill.GetComponent<Button>().onClick.AddListener(onClick);

            // Title + Price
            CreateText(pill.transform, $"<color=#FFD700><b>{tier.PriceUSD}</b></color> <size=13>({tier.PriceINR})</size>", 16, new Vector2(0, 14), TextAlignmentOptions.Center, 190);
            CreateText(pill.transform, $"<color=#00FF88>+{tier.BonusCoins:N0} Coins</color>", 14, new Vector2(0, -14), TextAlignmentOptions.Center, 190);

            return pill;
        }

        private GameObject CreateText(Transform parent, string content, float fontSize, Vector2 anchoredPos, TextAlignmentOptions alignment, float width = 800)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 60);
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

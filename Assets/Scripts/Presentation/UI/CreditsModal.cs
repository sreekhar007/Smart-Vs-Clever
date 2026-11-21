using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CleverVsSmart.Containers.SecureServices.CloudData;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Master Credits and Hall of Fame Modal.
    /// Features:
    /// 1. Core Development Team credits.
    /// 2. Dynamic Community Patrons fetched live from Firebase Firestore.
    /// 3. Instant Search Bar to filter through hundreds or thousands of supporters in real time.
    /// 4. Direct entry point to become a supporter.
    /// </summary>
    public class CreditsModal : MonoBehaviour
    {
        public static CreditsModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalRoot;

        // Tabs
        private GameObject _teamTabBtn;
        private GameObject _patronsTabBtn;
        private Image _teamTabImg;
        private Image _patronsTabImg;
        private TextMeshProUGUI _teamTabLabel;
        private TextMeshProUGUI _patronsTabLabel;

        // Views
        private GameObject _teamViewRoot;
        private GameObject _patronsViewRoot;

        // Patrons Dynamic UI
        private TMP_InputField _searchInput;
        private Transform _patronsScrollContent;
        private List<GameObject> _spawnedPatronCards = new List<GameObject>();
        private TextMeshProUGUI _patronsCountText;

        private bool _isPatronsTabActive = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null)
            {
                var go = new GameObject("[CreditsModal]");
                go.AddComponent<CreditsModal>();
                Debug.Log("[CreditsModal] Auto-bootstrapped.");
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

        public void Show(bool openPatronsTab = false)
        {
            if (_modalRoot == null)
            {
                BuildUI();
            }

            _modalRoot.SetActive(true);
            SwitchTab(openPatronsTab);
            RefreshPatronList("");
        }

        public void Hide()
        {
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        #region Tab Switching

        private void SwitchTab(bool toPatrons)
        {
            _isPatronsTabActive = toPatrons;

            if (_teamViewRoot != null) _teamViewRoot.SetActive(!toPatrons);
            if (_patronsViewRoot != null) _patronsViewRoot.SetActive(toPatrons);

            if (_teamTabImg != null)
            {
                _teamTabImg.color = !toPatrons ? new Color(0.25f, 0.16f, 0.08f, 1f) : new Color(0.12f, 0.08f, 0.05f, 0.9f);
            }
            if (_teamTabLabel != null)
            {
                _teamTabLabel.text = !toPatrons ? "<color=#FFD700><b>CORE DEV TEAM</b></color>" : "<color=#888888>CORE DEV TEAM</color>";
            }

            if (_patronsTabImg != null)
            {
                _patronsTabImg.color = toPatrons ? new Color(0.25f, 0.16f, 0.08f, 1f) : new Color(0.12f, 0.08f, 0.05f, 0.9f);
            }
            if (_patronsTabLabel != null)
            {
                int count = CommunityPatronService.Instance != null ? CommunityPatronService.Instance.CachedPatrons.Count : 0;
                string label = $"COMMUNITY PATRONS ({count})";
                _patronsTabLabel.text = toPatrons ? $"<color=#FFD700><b>{label}</b></color>" : $"<color=#888888>{label}</color>";
            }

            if (toPatrons)
            {
                RefreshPatronList(_searchInput != null ? _searchInput.text : "");
            }
        }

        #endregion

        #region Patron List & Search Filtering

        public void RefreshPatronList(string searchQuery)
        {
            foreach (var go in _spawnedPatronCards)
            {
                if (go != null) Destroy(go);
            }
            _spawnedPatronCards.Clear();

            if (_patronsScrollContent == null || CommunityPatronService.Instance == null) return;

            var patrons = CommunityPatronService.Instance.SearchPatrons(searchQuery);

            if (_patronsCountText != null)
            {
                _patronsCountText.text = $"Showing <b>{patrons.Count}</b> incredible community supporters:";
            }

            for (int i = 0; i < patrons.Count; i++)
            {
                var card = CreatePatronRow(_patronsScrollContent, patrons[i], i + 1);
                _spawnedPatronCards.Add(card);
            }
        }

        private GameObject CreatePatronRow(Transform parent, CommunityPatronModel p, int index)
        {
            var rowGo = new GameObject("PatronRow_" + p.DisplayName, typeof(RectTransform), typeof(Image));
            rowGo.transform.SetParent(parent, false);
            var rt = rowGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(800, 64);

            rowGo.GetComponent<Image>().color = (index % 2 == 0)
                ? new Color(0.14f, 0.09f, 0.06f, 0.95f)
                : new Color(0.10f, 0.07f, 0.05f, 0.95f);

            var outline = rowGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.35f, 0.25f, 0.15f, 0.6f);
            outline.effectDistance = new Vector2(1f, -1f);

            // Display Name
            CreateText(rowGo.transform, $"<b>{index}. {p.DisplayName}</b>", 20, new Vector2(-150, 0), TextAlignmentOptions.Left, 400);

            // Badge Color based on Tier
            Color badgeCol = new Color(0.2f, 1f, 0.5f); // Green for Chai Tip
            if (p.Tier.Contains("PATRON")) badgeCol = new Color(1f, 0.85f, 0.2f); // Gold
            else if (p.Tier.Contains("BENEFACTOR")) badgeCol = new Color(1f, 0.35f, 0.85f); // Magenta
            else if (p.Tier.Contains("FUEL")) badgeCol = new Color(0.2f, 0.85f, 1f); // Cyan

            string badgeHex = ColorUtility.ToHtmlStringRGB(badgeCol);
            CreateText(rowGo.transform, $"<color=#{badgeHex}><b>[{p.Tier}]</b></color>", 16, new Vector2(160, 0), TextAlignmentOptions.Center, 200);

            // Date
            CreateText(rowGo.transform, $"<color=#888888>{p.FormattedDate}</color>", 14, new Vector2(320, 0), TextAlignmentOptions.Right, 130);

            return rowGo;
        }

        #endregion

        #region UI Construction Pipeline

        private void BuildUI()
        {
            var canvasGo = new GameObject("CreditsCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 98;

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

            CreateText(headerGo.transform, "<color=#FFD700><b>GAME CREDITS & HALL OF FAME</b></color>", 32, new Vector2(0, -22), TextAlignmentOptions.Center, 800);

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
            // TOP SWITCHER TABS (y = 295, height = 48)
            // -------------------------------------------------------------
            var tabsRow = new GameObject("TabsRow", typeof(RectTransform));
            tabsRow.transform.SetParent(winGo.transform, false);
            var tbRect = tabsRow.GetComponent<RectTransform>();
            tbRect.sizeDelta = new Vector2(860, 48);
            tbRect.anchoredPosition = new Vector2(0, 295);

            // Tab 1: Core Team
            _teamTabBtn = new GameObject("TeamTabBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            _teamTabBtn.transform.SetParent(tabsRow.transform, false);
            var ttRt = _teamTabBtn.GetComponent<RectTransform>();
            ttRt.sizeDelta = new Vector2(415, 46);
            ttRt.anchoredPosition = new Vector2(-215, 0);
            _teamTabImg = _teamTabBtn.GetComponent<Image>();
            _teamTabImg.color = new Color(0.25f, 0.16f, 0.08f, 1f);
            var ttOutline = _teamTabBtn.AddComponent<Outline>();
            ttOutline.effectColor = new Color(0.6f, 0.45f, 0.2f, 0.8f);
            ttOutline.effectDistance = new Vector2(1.5f, -1.5f);
            _teamTabBtn.GetComponent<Button>().onClick.AddListener(() => SwitchTab(false));
            var ttLbl = CreateText(_teamTabBtn.transform, "<color=#FFD700><b>CORE DEV TEAM</b></color>", 18, Vector2.zero, TextAlignmentOptions.Center, 380);
            _teamTabLabel = ttLbl.GetComponent<TextMeshProUGUI>();

            // Tab 2: Community Patrons
            _patronsTabBtn = new GameObject("PatronsTabBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            _patronsTabBtn.transform.SetParent(tabsRow.transform, false);
            var ptRt = _patronsTabBtn.GetComponent<RectTransform>();
            ptRt.sizeDelta = new Vector2(415, 46);
            ptRt.anchoredPosition = new Vector2(215, 0);
            _patronsTabImg = _patronsTabBtn.GetComponent<Image>();
            _patronsTabImg.color = new Color(0.12f, 0.08f, 0.05f, 0.9f);
            var ptOutline = _patronsTabBtn.AddComponent<Outline>();
            ptOutline.effectColor = new Color(0.6f, 0.45f, 0.2f, 0.8f);
            ptOutline.effectDistance = new Vector2(1.5f, -1.5f);
            _patronsTabBtn.GetComponent<Button>().onClick.AddListener(() => SwitchTab(true));
            var ptLbl = CreateText(_patronsTabBtn.transform, "<color=#888888>COMMUNITY PATRONS</color>", 18, Vector2.zero, TextAlignmentOptions.Center, 380);
            _patronsTabLabel = ptLbl.GetComponent<TextMeshProUGUI>();

            // -------------------------------------------------------------
            // VIEW 1: CORE DEV TEAM VIEW
            // -------------------------------------------------------------
            _teamViewRoot = new GameObject("TeamViewRoot", typeof(RectTransform));
            _teamViewRoot.transform.SetParent(winGo.transform, false);
            var tvrRt = _teamViewRoot.GetComponent<RectTransform>();
            tvrRt.sizeDelta = new Vector2(860, 520);
            tvrRt.anchoredPosition = new Vector2(0, -10);

            var vlgTeam = _teamViewRoot.AddComponent<VerticalLayoutGroup>();
            vlgTeam.spacing = 8f;
            vlgTeam.childControlWidth = true;
            vlgTeam.childControlHeight = false;
            vlgTeam.childForceExpandWidth = true;
            vlgTeam.childForceExpandHeight = false;

            CreateCreditCard(_teamViewRoot.transform, "GAME DIRECTOR & LEAD DEV", "Clever vs Smart Indie Studio (India)", "Game Vision, Mechanics & Architecture");
            CreateCreditCard(_teamViewRoot.transform, "MULTIPLAYER & SERVER INFRASTRUCTURE", "Global Photon / Unity Relay Coordinator", "Low-Latency Room Coordination Across All Regions");
            CreateCreditCard(_teamViewRoot.transform, "ART & UI / UX DESIGN", "Handcrafted Nature & 2D Board Elements", "Dynamic Animations, Responsive Layouts & Sound Juicing");
            CreateCreditCard(_teamViewRoot.transform, "SPECIAL THANKS", "Our Families, Beta Testers & Community", "To every player worldwide supporting independent game development!");

            // -------------------------------------------------------------
            // VIEW 2: COMMUNITY PATRONS (Dynamic from Firebase)
            // -------------------------------------------------------------
            _patronsViewRoot = new GameObject("PatronsViewRoot", typeof(RectTransform));
            _patronsViewRoot.transform.SetParent(winGo.transform, false);
            var pvrRt = _patronsViewRoot.GetComponent<RectTransform>();
            pvrRt.sizeDelta = new Vector2(860, 540);
            pvrRt.anchoredPosition = new Vector2(0, -15);

            // Search Bar at Top of Patrons View (y = 230)
            var searchBoxGo = new GameObject("SearchBox", typeof(RectTransform), typeof(Image));
            searchBoxGo.transform.SetParent(_patronsViewRoot.transform, false);
            var sbRt = searchBoxGo.GetComponent<RectTransform>();
            sbRt.sizeDelta = new Vector2(840, 48);
            sbRt.anchoredPosition = new Vector2(0, 230);
            searchBoxGo.GetComponent<Image>().color = new Color(0.08f, 0.05f, 0.03f, 0.98f);
            var sbOutline = searchBoxGo.AddComponent<Outline>();
            sbOutline.effectColor = new Color(0.6f, 0.45f, 0.2f, 0.8f);
            sbOutline.effectDistance = new Vector2(1.5f, -1.5f);

            var inputFieldGo = new GameObject("InputField", typeof(RectTransform), typeof(TMP_InputField));
            inputFieldGo.transform.SetParent(searchBoxGo.transform, false);
            var ifRt = inputFieldGo.GetComponent<RectTransform>();
            ifRt.anchorMin = Vector2.zero;
            ifRt.anchorMax = Vector2.one;
            ifRt.sizeDelta = new Vector2(-20, -6);
            ifRt.anchoredPosition = Vector2.zero;

            _searchInput = inputFieldGo.GetComponent<TMP_InputField>();

            // Text Component
            var txtGo = CreateText(inputFieldGo.transform, "", 18, Vector2.zero, TextAlignmentOptions.Left, 800);
            _searchInput.textComponent = txtGo.GetComponent<TextMeshProUGUI>();

            // Placeholder Component
            var phGo = CreateText(inputFieldGo.transform, "<color=#777777>🔍 Search by Supporter Name or Tier...</color>", 18, Vector2.zero, TextAlignmentOptions.Left, 800);
            _searchInput.placeholder = phGo.GetComponent<TextMeshProUGUI>();

            _searchInput.onValueChanged.AddListener((query) => RefreshPatronList(query));

            // Count Text
            var countGo = CreateText(_patronsViewRoot.transform, "Showing 6 incredible community supporters:", 16, new Vector2(-15, 192), TextAlignmentOptions.Left, 820);
            _patronsCountText = countGo.GetComponent<TextMeshProUGUI>();

            // Scroll View for Patrons
            var scrollGo = new GameObject("PatronsScrollView", typeof(RectTransform), typeof(ScrollRect));
            scrollGo.transform.SetParent(_patronsViewRoot.transform, false);
            var sRt = scrollGo.GetComponent<RectTransform>();
            sRt.sizeDelta = new Vector2(840, 340);
            sRt.anchoredPosition = new Vector2(0, -10);

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 25f;

            var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var vpRt = viewportGo.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.sizeDelta = Vector2.zero;
            viewportGo.GetComponent<Image>().color = Color.white;
            viewportGo.GetComponent<Mask>().showMaskGraphic = false;

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(viewportGo.transform, false);
            var cRt = contentGo.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0, 1);
            cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1);
            cRt.sizeDelta = new Vector2(0, 0);

            var vlgPatrons = contentGo.GetComponent<VerticalLayoutGroup>();
            vlgPatrons.spacing = 4f;
            vlgPatrons.childControlWidth = true;
            vlgPatrons.childControlHeight = false;
            vlgPatrons.childForceExpandWidth = true;
            vlgPatrons.childForceExpandHeight = false;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = vpRt;
            scroll.content = cRt;
            _patronsScrollContent = contentGo.transform;

            // Bottom CTA Button: Become a Supporter
            var becomeBtnGo = new GameObject("BecomeSupporterBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            becomeBtnGo.transform.SetParent(_patronsViewRoot.transform, false);
            var bsRt = becomeBtnGo.GetComponent<RectTransform>();
            bsRt.sizeDelta = new Vector2(460, 46);
            bsRt.anchoredPosition = new Vector2(0, -220);
            becomeBtnGo.GetComponent<Image>().color = new Color(0.12f, 0.65f, 0.25f, 1f);
            var bsOutline = becomeBtnGo.AddComponent<Outline>();
            bsOutline.effectColor = new Color(0.4f, 1f, 0.6f, 0.8f);
            bsOutline.effectDistance = new Vector2(2f, -2f);

            becomeBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                Hide();
                if (SettingsModal.Instance != null)
                {
                    SettingsModal.Instance.Show();
                }
            });

            CreateText(becomeBtnGo.transform, "<b>+ SUPPORT & GET YOUR NAME HERE ></b>", 18, Vector2.zero, TextAlignmentOptions.Center, 440);

            // Default State
            _patronsViewRoot.SetActive(false);
            _teamViewRoot.SetActive(true);
            _modalRoot.SetActive(false);
        }

        private void CreateCreditCard(Transform parent, string role, string name, string subtext)
        {
            var card = new GameObject("Card_" + role, typeof(RectTransform), typeof(Image));
            card.transform.SetParent(parent, false);
            var rt = card.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(840, 105);

            card.GetComponent<Image>().color = new Color(0.09f, 0.06f, 0.04f, 0.95f);
            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color(0.45f, 0.32f, 0.16f, 0.7f);
            outline.effectDistance = new Vector2(2f, -2f);

            CreateText(card.transform, $"<color=#FFD700><b>{role}</b></color>", 19, new Vector2(0, 30), TextAlignmentOptions.Center, 800);
            CreateText(card.transform, $"<b>{name}</b>", 21, new Vector2(0, 0), TextAlignmentOptions.Center, 800);
            CreateText(card.transform, $"<color=#AAAAAA>{subtext}</color>", 15, new Vector2(0, -26), TextAlignmentOptions.Center, 800);
        }

        private GameObject CreateText(Transform parent, string content, float fontSize, Vector2 anchoredPos, TextAlignmentOptions alignment, float width = 800)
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

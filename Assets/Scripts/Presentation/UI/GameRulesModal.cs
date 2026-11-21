using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Modal displaying complete game rules, turn mechanics, square capture, and strategic features.
    /// Opens when tapping the Book / Rules button on the Home Screen.
    /// </summary>
    public class GameRulesModal : MonoBehaviour
    {
        public static GameRulesModal Instance { get; private set; }

        private Canvas _canvas;
        private GameObject _modalRoot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null)
            {
                var go = new GameObject("[GameRulesModal]");
                go.AddComponent<GameRulesModal>();
                Debug.Log("[GameRulesModal] Auto-bootstrapped.");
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
        }

        public void Hide()
        {
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        #region UI Construction

        private void BuildUI()
        {
            var canvasGo = new GameObject("GameRulesCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 96;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Fullscreen Dark Backdrop
            _modalRoot = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalRoot.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.sizeDelta = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.02f, 0.02f, 0.04f, 0.90f);

            // Main Wood Window (940x840)
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image));
            winGo.transform.SetParent(_modalRoot.transform, false);
            var winRect = winGo.GetComponent<RectTransform>();
            winRect.sizeDelta = new Vector2(940, 840);
            winRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.14f, 0.09f, 0.05f, 0.98f); // Deep wood

            // Gold Outer Border
            var outline = winGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.65f, 0.25f, 1f);
            outline.effectDistance = new Vector2(5f, -5f);

            // Top Header Ribbon (height 80)
            var headerGo = new GameObject("HeaderRibbon", typeof(RectTransform), typeof(Image));
            headerGo.transform.SetParent(winGo.transform, false);
            var hRect = headerGo.GetComponent<RectTransform>();
            hRect.anchorMin = new Vector2(0f, 1f);
            hRect.anchorMax = new Vector2(1f, 1f);
            hRect.pivot = new Vector2(0.5f, 1f);
            hRect.sizeDelta = new Vector2(0, 80);
            headerGo.GetComponent<Image>().color = new Color(0.25f, 0.14f, 0.07f, 1f);

            CreateText(headerGo.transform, "<color=#FFD700><b>HOW TO PLAY & RULES</b></color>", 32, new Vector2(0, -22), TextAlignmentOptions.Center, 800);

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
            // RULE CARDS CONTAINER (Vertical List)
            // -------------------------------------------------------------
            var containerGo = new GameObject("RulesContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
            containerGo.transform.SetParent(winGo.transform, false);
            var cRect = containerGo.GetComponent<RectTransform>();
            cRect.sizeDelta = new Vector2(860, 600);
            cRect.anchoredPosition = new Vector2(0, 15);

            var vlg = containerGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Card 1: OBJECTIVE & TEAMS
            CreateRuleCard(containerGo.transform,
                "1. OBJECTIVE & TEAMS",
                new Color(0.2f, 0.6f, 1f),
                "<b>Smart (Blue)</b> competes against <b>Clever (Orange)</b> on a 6x6 grid of 36 rotatable tiles.\n" +
                "The board contains <b>25 capturable vertex squares</b>. The player with the highest score when all squares are claimed wins the match!");

            // Card 2: TURNS & MOVES
            CreateRuleCard(containerGo.transform,
                "2. TURNS & MOVEMENT",
                new Color(1f, 0.85f, 0.2f),
                "Players take turns with <b>2 base moves per turn</b>.\n" +
                "Tap any available tile to select it, then tap <b>Clockwise</b> or <b>Counter-Clockwise</b> to rotate lines into position.");

            // Card 3: CLOSING SQUARES & SCORING
            CreateRuleCard(containerGo.transform,
                "3. CLOSING SQUARES & SCORING",
                new Color(0.1f, 0.85f, 0.4f),
                "Connect the 4 surrounding tile edges around any center node to form a continuous closed loop.\n" +
                "The player who completes the final 4th edge <b>captures the square</b>, revealing its hidden token and scoring points!");

            // Card 4: TILE FREEZE & MYSTERY BOOSTS
            CreateRuleCard(containerGo.transform,
                "4. TILE FREEZE & MYSTERY BOOSTS",
                new Color(1f, 0.45f, 0.9f),
                "<b>Tile Freeze:</b> A tile rotated on your turn freezes temporarily so your opponent cannot instantly undo it.\n" +
                "<b>Mystery Boosts:</b> 15 mystery boosts are hidden beneath tiles! Uncovering one grants <b>+1, +2, or +3 bonus moves</b> immediately!");

            // -------------------------------------------------------------
            // BOTTOM "GOT IT" BUTTON
            // -------------------------------------------------------------
            var gotItBtnGo = new GameObject("GotItBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            gotItBtnGo.transform.SetParent(winGo.transform, false);
            var gRt = gotItBtnGo.GetComponent<RectTransform>();
            gRt.sizeDelta = new Vector2(340, 56);
            gRt.anchoredPosition = new Vector2(0, -350);

            gotItBtnGo.GetComponent<Image>().color = new Color(0.10f, 0.65f, 0.25f, 1f); // Vibrant Emerald
            var gOutline = gotItBtnGo.AddComponent<Outline>();
            gOutline.effectColor = new Color(0.4f, 1f, 0.6f, 0.9f);
            gOutline.effectDistance = new Vector2(3f, -3f);

            gotItBtnGo.GetComponent<Button>().onClick.AddListener(Hide);
            CreateText(gotItBtnGo.transform, "<b>GOT IT! LET'S PLAY ></b>", 22, Vector2.zero, TextAlignmentOptions.Center, 320);

            _modalRoot.SetActive(false);
        }

        private void CreateRuleCard(Transform parent, string title, Color accentColor, string bodyText)
        {
            var card = new GameObject("Card_" + title, typeof(RectTransform), typeof(Image));
            card.transform.SetParent(parent, false);

            var rt = card.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(860, 135);

            card.GetComponent<Image>().color = new Color(0.09f, 0.06f, 0.04f, 0.95f); // Dark inner plate

            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color(0.45f, 0.32f, 0.16f, 0.7f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Title Banner
            string accentHex = ColorUtility.ToHtmlStringRGB(accentColor);
            var titleGo = CreateText(card.transform, $"<color=#{accentHex}><b>{title}</b></color>", 22, new Vector2(0, 38), TextAlignmentOptions.Left, 800);
            titleGo.GetComponent<RectTransform>().anchoredPosition = new Vector2(0, 38);

            // Body Text
            var bodyGo = CreateText(card.transform, bodyText, 18, new Vector2(0, -18), TextAlignmentOptions.Left, 800);
            var bodyTmp = bodyGo.GetComponent<TextMeshProUGUI>();
            bodyTmp.lineSpacing = 1.2f;
            bodyTmp.color = new Color(0.92f, 0.92f, 0.94f, 1f);
        }

        private GameObject CreateText(Transform parent, string content, float fontSize, Vector2 anchoredPos, TextAlignmentOptions alignment, float width = 800)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);

            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 70);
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

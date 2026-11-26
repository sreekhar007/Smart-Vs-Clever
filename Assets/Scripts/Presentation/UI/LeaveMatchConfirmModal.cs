using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// In-Game "Leave Match?" confirmation popup (works in Offline, Random/Bot, and Online matches).
    /// Prevents accidental exits and warns players when leaving an online match will forfeit.
    /// </summary>
    public class LeaveMatchConfirmModal : MonoBehaviour
    {
        public static LeaveMatchConfirmModal Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._modalRoot != null && Instance._modalRoot.activeInHierarchy;

        private GameObject _modalRoot;
        private RectTransform _windowRect;
        private TextMeshProUGUI _messageText;
        private Action _onConfirmLeave;
        private Coroutine _popRoutine;

        public static void ShowConfirm(bool isOnlineMatch, Action onConfirmLeave)
        {
            if (Instance == null)
            {
                var existing = FindFirstObjectByType<LeaveMatchConfirmModal>();
                if (existing != null)
                {
                    Instance = existing;
                }
                else
                {
                    var go = new GameObject("[LeaveMatchConfirmModal]");
                    Instance = go.AddComponent<LeaveMatchConfirmModal>();
                }
            }

            Instance.Open(isOnlineMatch, onConfirmLeave);
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                BuildUI();
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Open(bool isOnlineMatch, Action onConfirmLeave)
        {
            if (_modalRoot == null) BuildUI();

            _onConfirmLeave = onConfirmLeave;

            if (_messageText != null)
            {
                _messageText.text = isOnlineMatch
                    ? "Are you sure you want to leave?\nLeaving an online match will forfeit the game to your opponent."
                    : "Are you sure you want to leave this match and return to the Home Screen?";
            }

            _modalRoot.SetActive(true);
            if (_popRoutine != null) StopCoroutine(_popRoutine);
            _popRoutine = StartCoroutine(PopInRoutine());
        }

        public void Hide()
        {
            if (_popRoutine != null)
            {
                StopCoroutine(_popRoutine);
                _popRoutine = null;
            }
            if (_modalRoot != null)
            {
                _modalRoot.SetActive(false);
            }
        }

        private IEnumerator PopInRoutine()
        {
            if (_windowRect == null) yield break;
            float elapsed = 0f;
            const float duration = 0.20f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float c1 = 1.70158f;
                float c3 = c1 + 1f;
                float ease = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                _windowRect.localScale = Vector3.one * Mathf.LerpUnclamped(0.75f, 1.0f, ease);
                yield return null;
            }
            _windowRect.localScale = Vector3.one;
            _popRoutine = null;
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("LeaveMatchCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 250; // Above in-game HUD

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Fullscreen edge-to-edge dimmed backdrop (blocks all outside clicks — player MUST choose NO or YES!)
            _modalRoot = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRect = _modalRoot.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = new Vector2(-20f, -20f);
            bgRect.offsetMax = new Vector2(20f, 20f);
            var bgImg = _modalRoot.GetComponent<Image>();
            bgImg.color = new Color(0.03f, 0.02f, 0.02f, 0.78f);
            bgImg.raycastTarget = true;

            // Warm Wood Popup Window (760 x 400)
            var winGo = new GameObject("Window", typeof(RectTransform), typeof(Image), typeof(Button));
            winGo.transform.SetParent(_modalRoot.transform, false);
            _windowRect = winGo.GetComponent<RectTransform>();
            _windowRect.sizeDelta = new Vector2(760, 400);
            _windowRect.anchoredPosition = Vector2.zero;
            winGo.GetComponent<Image>().color = new Color(0.24f, 0.13f, 0.06f, 0.98f);
            winGo.GetComponent<Button>().transition = Selectable.Transition.None;

            var outline = winGo.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.78f, 0.22f, 1f);
            outline.effectDistance = new Vector2(5f, -5f);

            // Inner parchment panel
            var innerGo = new GameObject("InnerPanel", typeof(RectTransform), typeof(Image));
            innerGo.transform.SetParent(winGo.transform, false);
            var inRect = innerGo.GetComponent<RectTransform>();
            inRect.anchorMin = Vector2.zero;
            inRect.anchorMax = Vector2.one;
            inRect.offsetMin = new Vector2(22, 22);
            inRect.offsetMax = new Vector2(-22, -88);
            innerGo.GetComponent<Image>().color = new Color(0.96f, 0.85f, 0.62f, 1f);

            // Title ("LEAVE MATCH?")
            CreateLabel(winGo.transform, "LEAVE MATCH?", 38, new Vector2(0, 152), new Vector2(680, 56), new Color(1f, 0.88f, 0.30f, 1f));

            // Message Body
            _messageText = CreateLabel(innerGo.transform, "", 24, new Vector2(0, 42), new Vector2(650, 130), new Color(0.23f, 0.12f, 0.04f, 1f));
            _messageText.textWrappingMode = TextWrappingModes.Normal;

            // NO (Stay) Button - Vibrant Green
            CreateButton(innerGo.transform, "NO, STAY", new Vector2(-165, -72), new Vector2(270, 74), new Color(0.15f, 0.72f, 0.28f, 1f), Hide);

            // YES (Leave) Button - Crimson Red
            CreateButton(innerGo.transform, "YES, LEAVE", new Vector2(165, -72), new Vector2(270, 74), new Color(0.84f, 0.20f, 0.18f, 1f), () =>
            {
                Hide();
                _onConfirmLeave?.Invoke();
            });

            _modalRoot.SetActive(false);
        }

        private TextMeshProUGUI CreateLabel(Transform parent, string text, float fontSize, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        private void CreateButton(Transform parent, string label, Vector2 pos, Vector2 size, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var btnGo = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            var rt = btnGo.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            btnGo.GetComponent<Image>().color = bgColor;

            var outline = btnGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.15f, 0.08f, 0.03f, 0.9f);
            outline.effectDistance = new Vector2(3f, -3f);

            btnGo.GetComponent<Button>().onClick.AddListener(onClick);
            CreateLabel(btnGo.transform, label, 24, Vector2.zero, size, Color.white);
        }
    }
}

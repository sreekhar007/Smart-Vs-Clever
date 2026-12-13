using System.Collections;
using System.Collections.Generic;
using CleverVsSmart.Containers.SecureServices.CloudData;
using CleverVsSmart.Core.Enums;
using CleverVsSmart.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Dedicated, non-intrusive Side Emotes Popup for MainGameesceeen.
    /// - Shows a compact EMOTES button on the bottom-right corner that pops open an organized 5x2 sticker grid
    ///   without dimming or disturbing the live game board.
    /// - Supports 5 Free Starter Emotes + Coin-Unlockable Premium Emotes (persisted via PlayerPrefs & Cloud Save).
    /// - Syncs live over Unity Relay via NetworkMatchController.SendQuickEmote(emoteId).
    /// - Auto-loads Assets/Resources/EmoteCatalog.asset OR accepts manual sprite overrides in Inspector!
    /// </summary>
    public class EmotePanelController : MonoBehaviour
    {
        public static EmotePanelController Instance { get; private set; }

        [Header("Optional Manual Sprite Overrides (Auto-loads EmoteCatalog if empty)")]
        [Tooltip("You can optionally drag your sliced Emote sprites here. Leave empty to auto-load from Resources/EmoteCatalog.")]
        [SerializeField] private Sprite[] customEmoteSprites;

        private const string UnlockPrefsPrefix = "CVS_EmoteUnlocked_";

        private List<EmoteItemData> _emotes = new List<EmoteItemData>();
        private RectTransform _safeAreaRoot;
        private Rect _lastSafeArea = Rect.zero;

        private GameObject _trayPanelGo;
        private TextMeshProUGUI _coinsHeaderText;
        private TextMeshProUGUI _feedbackToastText;
        private Coroutine _toastRoutine;

        // Per-slot UI references so unlocking updates the grid instantly
        private readonly List<GameObject> _lockOverlays = new List<GameObject>();
        private readonly List<Image> _slotIcons = new List<Image>();

        // Live animated sticker popups above Smart (Left) & Clever (Right)
        private GameObject _smartBubbleGo;
        private Image _smartBubbleImg;
        private Coroutine _smartBubbleRoutine;
        private GameObject _cleverBubbleGo;
        private Image _cleverBubbleImg;
        private Coroutine _cleverBubbleRoutine;

        private bool _subscribedNetwork = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            CheckAndBootstrap(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            CheckAndBootstrap(scene);
        }

        private static void CheckAndBootstrap(Scene scene)
        {
            if (scene.name == "MainGameesceeen" || scene.name == "MainGameScene")
            {
                if (FindFirstObjectByType<EmotePanelController>() == null)
                {
                    var go = new GameObject("[EmotePanelController]");
                    go.AddComponent<EmotePanelController>();
                }
            }
        }

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else { Destroy(gameObject); return; }

            LoadEmoteCatalog();
            BuildEmoteUI();
        }

        private void Update()
        {
            ApplySafeAreaIfNeeded();
            EnsureSubscribedToNetwork();
        }

        private void OnDestroy()
        {
            if (_subscribedNetwork && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnQuickEmoteReceived -= HandleEmoteReceived;
            }
            if (Instance == this) Instance = null;
        }

        private void EnsureSubscribedToNetwork()
        {
            if (_subscribedNetwork) return;
            if (NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnQuickEmoteReceived -= HandleEmoteReceived;
                NetworkMatchController.Instance.OnQuickEmoteReceived += HandleEmoteReceived;
                _subscribedNetwork = true;
            }
        }

        private void LoadEmoteCatalog()
        {
            _emotes.Clear();

            // 1. If user manually dragged sprites into the Inspector array, use those!
            if (customEmoteSprites != null && customEmoteSprites.Length > 0)
            {
                for (int i = 0; i < customEmoteSprites.Length; i++)
                {
                    if (customEmoteSprites[i] == null) continue;
                    int cost = (i < 5) ? 0 : (500 + (i - 5) * 350);
                    _emotes.Add(new EmoteItemData
                    {
                        emoteName = customEmoteSprites[i].name,
                        stickerSprite = customEmoteSprites[i],
                        coinCost = cost
                    });
                }
                return;
            }

            // 2. Otherwise auto-load from Resources/EmoteCatalog.asset (built from Assets/Emotes/)
            var catalog = Resources.Load<EmoteCatalog>("EmoteCatalog");
            if (catalog != null && catalog.emotes != null && catalog.emotes.Count > 0)
            {
                _emotes.AddRange(catalog.emotes);
            }
        }

        public bool IsEmoteUnlocked(int index)
        {
            if (index < 0 || index >= _emotes.Count) return false;
            if (_emotes[index].coinCost <= 0 || index < 5) return true;
            return PlayerPrefs.GetInt(UnlockPrefsPrefix + index, 0) == 1;
        }

        private int GetPlayerCoins()
        {
            if (FirebaseCloudSaveManager.Instance != null &&
                FirebaseCloudSaveManager.Instance.CachedData != null &&
                FirebaseCloudSaveManager.Instance.CachedData.Coins > 0)
            {
                return FirebaseCloudSaveManager.Instance.CachedData.Coins;
            }
            return PlayerPrefs.GetInt(HomeTopBarPresenter.LocalCoinsPrefsKey, HomeTopBarPresenter.DefaultStartingCoins);
        }

        private bool TrySpendCoins(int amount)
        {
            int current = GetPlayerCoins();
            if (current < amount) return false;

            int updated = current - amount;
            PlayerPrefs.SetInt(HomeTopBarPresenter.LocalCoinsPrefsKey, updated);
            PlayerPrefs.Save();

            if (FirebaseCloudSaveManager.Instance != null && FirebaseCloudSaveManager.Instance.CachedData != null)
            {
                FirebaseCloudSaveManager.Instance.CachedData.Coins = updated;
            }
            return true;
        }

        #region Non-Intrusive Side Popup UI

        private void BuildEmoteUI()
        {
            var canvasGo = new GameObject("EmotesCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 55; // Above gameplay HUD, below Leave/GameOver modals

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1.0f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // Safe Area Container
            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform));
            safeGo.transform.SetParent(canvasGo.transform, false);
            _safeAreaRoot = safeGo.GetComponent<RectTransform>();
            _safeAreaRoot.anchorMin = Vector2.zero;
            _safeAreaRoot.anchorMax = Vector2.one;
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;
            ApplySafeAreaIfNeeded();

            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;

            // 1. Compact Bottom-Right EMOTES Toggle Pill (never covers board or rotation buttons)
            var toggleGo = new GameObject("EmotesToggleBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            toggleGo.transform.SetParent(_safeAreaRoot, false);
            var tRect = toggleGo.GetComponent<RectTransform>();
            tRect.anchorMin = new Vector2(1f, 0f);
            tRect.anchorMax = new Vector2(1f, 0f);
            tRect.pivot = new Vector2(1f, 0f);
            tRect.sizeDelta = new Vector2(148, 52);
            tRect.anchoredPosition = new Vector2(-24, 20);
            toggleGo.GetComponent<Image>().color = new Color(0.24f, 0.13f, 0.06f, 0.94f);
            var tOutline = toggleGo.AddComponent<Outline>();
            tOutline.effectColor = new Color(1f, 0.80f, 0.22f, 0.95f);
            tOutline.effectDistance = new Vector2(2.5f, -2.5f);

            var tLbl = CreateLabel(toggleGo.transform, "EMOTES", 20, font, new Color(1f, 0.92f, 0.45f, 1f));
            tLbl.rectTransform.anchorMin = Vector2.zero;
            tLbl.rectTransform.anchorMax = Vector2.one;
            tLbl.rectTransform.sizeDelta = Vector2.zero;

            // 2. Organized Side Popup Tray (5 Columns x 2 Rows — floats cleanly on the right side without blocking gameplay!)
            _trayPanelGo = new GameObject("EmoteSidePopup", typeof(RectTransform), typeof(Image));
            _trayPanelGo.transform.SetParent(_safeAreaRoot, false);
            var trayRect = _trayPanelGo.GetComponent<RectTransform>();
            trayRect.anchorMin = new Vector2(1f, 0f);
            trayRect.anchorMax = new Vector2(1f, 0f);
            trayRect.pivot = new Vector2(1f, 0f);
            trayRect.sizeDelta = new Vector2(610, 326);
            trayRect.anchoredPosition = new Vector2(-24, 82);
            _trayPanelGo.GetComponent<Image>().color = new Color(0.18f, 0.10f, 0.05f, 0.95f);
            var trayOutline = _trayPanelGo.AddComponent<Outline>();
            trayOutline.effectColor = new Color(1f, 0.78f, 0.22f, 0.95f);
            trayOutline.effectDistance = new Vector2(3f, -3f);

            // Header bar inside tray ("EMOTES" + live Coins balance)
            var titleLbl = CreateLabel(_trayPanelGo.transform, "EMOTES", 20, font, new Color(1f, 0.88f, 0.30f, 1f));
            titleLbl.alignment = TextAlignmentOptions.MidlineLeft;
            titleLbl.rectTransform.anchorMin = new Vector2(0f, 1f);
            titleLbl.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            titleLbl.rectTransform.pivot = new Vector2(0f, 1f);
            titleLbl.rectTransform.anchoredPosition = new Vector2(18, -8);
            titleLbl.rectTransform.sizeDelta = new Vector2(0, 34);

            _coinsHeaderText = CreateLabel(_trayPanelGo.transform, $"COINS: {GetPlayerCoins()}", 18, font, new Color(1f, 0.92f, 0.45f, 1f));
            _coinsHeaderText.alignment = TextAlignmentOptions.MidlineRight;
            _coinsHeaderText.rectTransform.anchorMin = new Vector2(0.45f, 1f);
            _coinsHeaderText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _coinsHeaderText.rectTransform.pivot = new Vector2(1f, 1f);
            _coinsHeaderText.rectTransform.anchoredPosition = new Vector2(-18, -8);
            _coinsHeaderText.rectTransform.sizeDelta = new Vector2(0, 34);

            // Organized 5x2 Grid Container
            var gridGo = new GameObject("EmoteGrid", typeof(RectTransform), typeof(GridLayoutGroup));
            gridGo.transform.SetParent(_trayPanelGo.transform, false);
            var gRect = gridGo.GetComponent<RectTransform>();
            gRect.anchorMin = Vector2.zero;
            gRect.anchorMax = Vector2.one;
            gRect.offsetMin = new Vector2(14, 14);
            gRect.offsetMax = new Vector2(-14, -46);

            var glg = gridGo.GetComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(108, 122);
            glg.spacing = new Vector2(10, 10);
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 5;
            glg.childAlignment = TextAnchor.MiddleCenter;

            _lockOverlays.Clear();
            _slotIcons.Clear();

            for (int i = 0; i < _emotes.Count; i++)
            {
                int emoteIndex = i;
                var data = _emotes[i];

                var slotGo = new GameObject($"EmoteSlot_{i}", typeof(RectTransform), typeof(Image), typeof(Button));
                slotGo.transform.SetParent(gridGo.transform, false);
                slotGo.GetComponent<Image>().color = new Color(0.96f, 0.87f, 0.68f, 0.96f); // Warm parchment cell
                var sOut = slotGo.AddComponent<Outline>();
                sOut.effectColor = new Color(0.50f, 0.28f, 0.10f, 0.9f);
                sOut.effectDistance = new Vector2(2f, -2f);

                // Sticker Sprite
                var iconGo = new GameObject("Sticker", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(slotGo.transform, false);
                var iRect = iconGo.GetComponent<RectTransform>();
                iRect.anchorMin = new Vector2(0.06f, 0.08f);
                iRect.anchorMax = new Vector2(0.94f, 0.94f);
                iRect.offsetMin = Vector2.zero;
                iRect.offsetMax = Vector2.zero;
                var iImg = iconGo.GetComponent<Image>();
                iImg.sprite = data.stickerSprite;
                iImg.preserveAspect = true;
                iImg.raycastTarget = false;
                _slotIcons.Add(iImg);

                // Lock / Price Tag Overlay (shown only for locked coin emotes)
                var lockGo = new GameObject("LockOverlay", typeof(RectTransform), typeof(Image));
                lockGo.transform.SetParent(slotGo.transform, false);
                var lRect = lockGo.GetComponent<RectTransform>();
                lRect.anchorMin = new Vector2(0f, 0f);
                lRect.anchorMax = new Vector2(1f, 0.30f);
                lRect.offsetMin = Vector2.zero;
                lRect.offsetMax = Vector2.zero;
                lockGo.GetComponent<Image>().color = new Color(0.10f, 0.06f, 0.03f, 0.90f);
                lockGo.GetComponent<Image>().raycastTarget = false;

                var priceLbl = CreateLabel(lockGo.transform, $"{data.coinCost} C", 15, font, new Color(1f, 0.85f, 0.20f, 1f));
                priceLbl.rectTransform.anchorMin = Vector2.zero;
                priceLbl.rectTransform.anchorMax = Vector2.one;
                priceLbl.rectTransform.sizeDelta = Vector2.zero;
                _lockOverlays.Add(lockGo);

                slotGo.GetComponent<Button>().onClick.AddListener(() => OnEmoteSlotClicked(emoteIndex));
            }

            // Quick status toast inside tray (e.g. "UNLOCKED!" or "Need 500 Coins!")
            _feedbackToastText = CreateLabel(_trayPanelGo.transform, "", 16, font, new Color(1f, 0.45f, 0.35f, 1f));
            _feedbackToastText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _feedbackToastText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _feedbackToastText.rectTransform.pivot = new Vector2(0.5f, 0f);
            _feedbackToastText.rectTransform.anchoredPosition = new Vector2(0, 6);
            _feedbackToastText.rectTransform.sizeDelta = new Vector2(0, 28);
            _feedbackToastText.gameObject.SetActive(false);

            RefreshSlotLockStates();
            _trayPanelGo.SetActive(false);

            toggleGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                if (_trayPanelGo != null)
                {
                    bool nextState = !_trayPanelGo.activeSelf;
                    _trayPanelGo.SetActive(nextState);
                    if (nextState) RefreshSlotLockStates();
                }
            });

            // 3. Animated Sticker Display Bubbles (Left for Smart P1, Right for Clever P2)
            _smartBubbleGo = CreateStickerDisplayBubble(_safeAreaRoot, isSmart: true, out _smartBubbleImg);
            _cleverBubbleGo = CreateStickerDisplayBubble(_safeAreaRoot, isSmart: false, out _cleverBubbleImg);
        }

        private GameObject CreateStickerDisplayBubble(Transform parent, bool isSmart, out Image stickerImg)
        {
            var go = new GameObject(isSmart ? "SmartStickerBubble" : "CleverStickerBubble", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rect.anchorMax = isSmart ? new Vector2(0f, 1f) : new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(168, 168);
            rect.anchoredPosition = isSmart ? new Vector2(215, -138) : new Vector2(-215, -138);

            stickerImg = go.GetComponent<Image>();
            stickerImg.preserveAspect = true;
            stickerImg.raycastTarget = false;
            go.SetActive(false);
            return go;
        }

        private void RefreshSlotLockStates()
        {
            if (_coinsHeaderText != null)
            {
                _coinsHeaderText.text = $"COINS: {GetPlayerCoins():N0}";
            }

            for (int i = 0; i < _emotes.Count && i < _lockOverlays.Count; i++)
            {
                bool unlocked = IsEmoteUnlocked(i);
                _lockOverlays[i].SetActive(!unlocked);
                if (i < _slotIcons.Count && _slotIcons[i] != null)
                {
                    _slotIcons[i].color = unlocked ? Color.white : new Color(0.55f, 0.55f, 0.55f, 0.85f);
                }
            }
        }

        private void OnEmoteSlotClicked(int index)
        {
            if (index < 0 || index >= _emotes.Count) return;

            if (!IsEmoteUnlocked(index))
            {
                int cost = _emotes[index].coinCost;
                if (TrySpendCoins(cost))
                {
                    PlayerPrefs.SetInt(UnlockPrefsPrefix + index, 1);
                    PlayerPrefs.Save();
                    RefreshSlotLockStates();
                    ShowTrayToast($"UNLOCKED {_emotes[index].emoteName.ToUpper()}!", new Color(0.30f, 1f, 0.45f, 1f));
                }
                else
                {
                    ShowTrayToast($"NEED {cost} COINS TO UNLOCK!", new Color(1f, 0.40f, 0.35f, 1f));
                    return;
                }
            }

            // Close tray cleanly & fire emote!
            if (_trayPanelGo != null) _trayPanelGo.SetActive(false);

            byte emoteId = (byte)index;
            if (GameManager.IsOnlineMatch && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.SendQuickEmote(emoteId);
            }
            else
            {
                PlayerId sender = GameManager.Instance != null ? GameManager.Instance.LocalPlayerId : PlayerId.Smart;
                HandleEmoteReceived(sender, emoteId);
            }
        }

        private void HandleEmoteReceived(PlayerId sender, byte emoteId)
        {
            if (emoteId >= _emotes.Count || _emotes[emoteId].stickerSprite == null) return;
            Sprite sprite = _emotes[emoteId].stickerSprite;

            // Play synced Emote alert SFX on both sender & receiver across Offline, Online, and Random modes!
            CleverVsSmart.Containers.SecureServices.Audio.AudioManager.Instance?.PlayEmoteSfx();

            if (sender == PlayerId.Smart)
            {
                if (_smartBubbleRoutine != null) StopCoroutine(_smartBubbleRoutine);
                _smartBubbleRoutine = StartCoroutine(AnimateStickerBubble(_smartBubbleGo, _smartBubbleImg, sprite));
            }
            else
            {
                if (_cleverBubbleRoutine != null) StopCoroutine(_cleverBubbleRoutine);
                _cleverBubbleRoutine = StartCoroutine(AnimateStickerBubble(_cleverBubbleGo, _cleverBubbleImg, sprite));
            }
        }

        private IEnumerator AnimateStickerBubble(GameObject bubbleGo, Image img, Sprite sprite)
        {
            if (bubbleGo == null || img == null) yield break;

            img.sprite = sprite;
            img.color = Color.white;
            bubbleGo.SetActive(true);

            var rt = bubbleGo.GetComponent<RectTransform>();
            float popDur = 0.24f;
            float elapsed = 0f;
            while (elapsed < popDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / popDur);
                float c1 = 1.70158f;
                float c3 = c1 + 1f;
                float ease = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                rt.localScale = Vector3.one * Mathf.LerpUnclamped(0.2f, 1.0f, ease);
                yield return null;
            }
            rt.localScale = Vector3.one;

            yield return new WaitForSecondsRealtime(2.2f);

            // Smooth fade-out
            float fadeDur = 0.25f;
            elapsed = 0f;
            while (elapsed < fadeDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(elapsed / fadeDur);
                img.color = new Color(1f, 1f, 1f, 1f - k);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.85f, k);
                yield return null;
            }

            bubbleGo.SetActive(false);
        }

        private void ShowTrayToast(string msg, Color color)
        {
            if (_feedbackToastText == null) return;
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(ToastRoutine(msg, color));
        }

        private IEnumerator ToastRoutine(string msg, Color color)
        {
            _feedbackToastText.text = msg;
            _feedbackToastText.color = color;
            _feedbackToastText.gameObject.SetActive(true);
            yield return new WaitForSecondsRealtime(2.0f);
            _feedbackToastText.gameObject.SetActive(false);
        }

        private void ApplySafeAreaIfNeeded()
        {
            if (_safeAreaRoot == null || Screen.width <= 0 || Screen.height <= 0) return;
            Rect sa = Screen.safeArea;
            if (sa == _lastSafeArea) return;
            _lastSafeArea = sa;

            Vector2 min = sa.position;
            Vector2 max = sa.position + sa.size;
            min.x /= Screen.width;
            min.y /= Screen.height;
            max.x /= Screen.width;
            max.y /= Screen.height;
            _safeAreaRoot.anchorMin = min;
            _safeAreaRoot.anchorMax = max;
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string text, float fontSize, TMP_FontAsset font, Color color)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var tmp = go.GetComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = color;
            tmp.raycastTarget = false;
            return tmp;
        }

        #endregion
    }
}

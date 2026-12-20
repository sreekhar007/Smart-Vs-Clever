using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using Unity.Services.LevelPlay;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    public enum RewardedAdOutcome
    {
        Completed,
        SkippedEarly,
        NotReady
    }
    /// <summary>
    /// Master Mediation Service for Unity LevelPlay 9.6.0 (ironSource).
    /// Handles Real-Time In-App Bidding across Unity Ads, Google AdMob, Meta, and Mintegral.
    /// - Real LevelPlayInterstitialAd & LevelPlayRewardedAd load/show/reward/close lifecycle on mobile.
    /// - Automatic audio pause/resume during full-screen ads.
    /// - Automatic ad preloading & retry with exponential backoff.
    /// - Clean Editor-only Dev Simulator (NEVER shows fake popups on real Android/iOS builds!).
    /// </summary>
    public class LevelPlayMediationService : MonoBehaviour
    {
        public static LevelPlayMediationService Instance { get; private set; }

        [Header("Configuration (Auto-loads Resources/LevelPlayConfig if unassigned)")]
        [SerializeField] private LevelPlayConfig config;

        [Header("Runtime State (Read Only)")]
        [SerializeField] private bool isInitialized = false;
        [SerializeField] private bool isRewardedLoaded = false;
        [SerializeField] private bool isInterstitialLoaded = false;

        public bool IsInitialized => isInitialized;
        public bool IsRewardedLoaded => isRewardedLoaded;
        public bool IsInterstitialLoaded => isInterstitialLoaded;
        public LevelPlayConfig ActiveConfig => config;

        public event Action OnSdkInitialized;
        public event Action<bool> OnRewardedAdAvailabilityChanged;
        public event Action<bool> OnInterstitialAdAvailabilityChanged;

        private LevelPlayInterstitialAd _interstitialAd;
        private LevelPlayRewardedAd _rewardedAd;

        public static bool IsFullScreenAdShowing { get; private set; } = false;

        private Action<bool> _pendingRewardedCallback;
        private Action<RewardedAdOutcome, string> _pendingDetailedRewardedCallback;
        private bool _rewardEarnedInCurrentAd = false;
        private Action _pendingInterstitialCallback;
        private bool _wasAudioPausedByAd = false;
        private bool _wasGameFrozenByAd = false;
        private float _savedTimeScale = 1f;
        private float _savedAudioVolume = 1f;
        private Coroutine _adFocusFailsafeRoutine;
        private int _interstitialRetryCount = 0;
        private int _rewardedRetryCount = 0;
        private bool _isInitializing = false;
        private string _lastRewardedError = "";
        private Coroutine _waitAndShowRewardedRoutine;

        private readonly Queue<Action> _mainThreadQueue = new Queue<Action>();
        private readonly object _queueLock = new object();

        public string LastRewardedError => _lastRewardedError;

        private void EnqueueMainThread(Action action)
        {
            if (action == null) return;
            lock (_queueLock)
            {
                _mainThreadQueue.Enqueue(action);
            }
        }

        private void Update()
        {
            while (true)
            {
                Action act = null;
                lock (_queueLock)
                {
                    if (_mainThreadQueue.Count > 0)
                        act = _mainThreadQueue.Dequeue();
                }
                if (act == null) break;
                try { act.Invoke(); }
                catch (Exception ex) { Debug.LogWarning($"[LevelPlayMediationService] Main-thread callback exception: {ex.Message}"); }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null)
            {
                var go = new GameObject("[LevelPlayMediationService]");
                go.AddComponent<LevelPlayMediationService>();
                Debug.Log("<color=#FFD700><b>[LevelPlayMediationService] Auto-bootstrapped successfully.</b></color>");
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                LoadConfig();
                InitializeSdk();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            ResumeAudioAfterAd();
            LevelPlay.OnInitSuccess -= HandleLevelPlayInitSuccess;
            LevelPlay.OnInitFailed -= HandleLevelPlayInitFailed;
            _interstitialAd?.DestroyAd();
            _rewardedAd?.DestroyAd();
            if (Instance == this) Instance = null;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && IsFullScreenAdShowing)
            {
                // Safety net: if Android killed an ad activity without firing OnAdClosed, auto-restore after 1.2s
                if (_adFocusFailsafeRoutine != null) StopCoroutine(_adFocusFailsafeRoutine);
                _adFocusFailsafeRoutine = StartCoroutine(AdFocusFailsafeRoutine());
            }
            else if (!hasFocus && _adFocusFailsafeRoutine != null)
            {
                StopCoroutine(_adFocusFailsafeRoutine);
                _adFocusFailsafeRoutine = null;
            }
        }

        private IEnumerator AdFocusFailsafeRoutine()
        {
            yield return new WaitForSecondsRealtime(1.2f);
            if (IsFullScreenAdShowing)
            {
                Debug.LogWarning("[LevelPlayMediationService] Focus returned without OnAdClosed — safely restoring game & audio.");
                ResumeAudioAfterAd();
            }
            _adFocusFailsafeRoutine = null;
        }

        private void LoadConfig()
        {
            if (config == null)
            {
                config = Resources.Load<LevelPlayConfig>("LevelPlayConfig");
            }
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<LevelPlayConfig>();
            }
        }

        #region Initialization Pipeline

        public void InitializeSdk()
        {
            if (isInitialized || _isInitializing) return;

            string appKey = config != null ? config.ActiveAppKey : "2a3c969b5";
            Debug.Log($"<color=#FFD700>[LevelPlayMediationService] Initializing Unity LevelPlay 9.6.0 with AppKey: {appKey}...</color>");

#if UNITY_EDITOR
            Debug.Log("<color=#00E5FF>[LevelPlayMediationService] Unity Editor detected -> LevelPlay Dev Simulator active.</color>");
            isInitialized = true;
            isRewardedLoaded = true;
            isInterstitialLoaded = true;
            OnSdkInitialized?.Invoke();
            OnInterstitialAdAvailabilityChanged?.Invoke(true);
            OnRewardedAdAvailabilityChanged?.Invoke(true);
#else
            _isInitializing = true;
            LevelPlay.OnInitSuccess -= HandleLevelPlayInitSuccess;
            LevelPlay.OnInitFailed -= HandleLevelPlayInitFailed;
            LevelPlay.OnInitSuccess += HandleLevelPlayInitSuccess;
            LevelPlay.OnInitFailed += HandleLevelPlayInitFailed;
            LevelPlay.Init(appKey);
#endif
        }

        private void HandleLevelPlayInitSuccess(LevelPlayConfiguration lpConfig)
        {
            EnqueueMainThread(() =>
            {
                Debug.Log("<color=#33FF33>[LevelPlayMediationService] LevelPlay 9.6.0 Init SUCCESS! Preloading Interstitial & Rewarded ads...</color>");
                _isInitializing = false;
                isInitialized = true;
                _lastRewardedError = "";
                OnSdkInitialized?.Invoke();

                CreateAndLoadInterstitial();
                CreateAndLoadRewarded();
            });
        }

        private void HandleLevelPlayInitFailed(LevelPlayInitError error)
        {
            EnqueueMainThread(() =>
            {
                _isInitializing = false;
                _lastRewardedError = $"Init failed: {error}";
                Debug.LogWarning($"[LevelPlayMediationService] LevelPlay Init failed: {error}");
            });
        }

        #endregion

        #region Interstitial Ads (Post-Match Behavioral Breaks)

        private void CreateAndLoadInterstitial()
        {
            string adUnitId = config != null ? config.ActiveInterstitialAdUnitId : "";
            if (string.IsNullOrWhiteSpace(adUnitId)) return;

            _interstitialAd?.DestroyAd();
            _interstitialAd = new LevelPlayInterstitialAd(adUnitId);

            _interstitialAd.OnAdLoaded += (adInfo) =>
            {
                EnqueueMainThread(() =>
                {
                    _interstitialRetryCount = 0;
                    isInterstitialLoaded = true;
                    OnInterstitialAdAvailabilityChanged?.Invoke(true);
                    Debug.Log($"<color=#33FF99>[LevelPlayMediationService] Interstitial READY ({adInfo?.AdNetwork})</color>");
                });
            };

            _interstitialAd.OnAdLoadFailed += (error) =>
            {
                EnqueueMainThread(() =>
                {
                    isInterstitialLoaded = false;
                    OnInterstitialAdAvailabilityChanged?.Invoke(false);
                    Debug.LogWarning($"[LevelPlayMediationService] Interstitial load failed: {error}");
                    StartCoroutine(RetryLoadInterstitialRoutine());
                });
            };

            _interstitialAd.OnAdDisplayFailed += (adInfo, error) =>
            {
                EnqueueMainThread(() =>
                {
                    isInterstitialLoaded = false;
                    ResumeAudioAfterAd();
                    Debug.LogWarning($"[LevelPlayMediationService] Interstitial display failed: {error}");
                    var cb = _pendingInterstitialCallback;
                    _pendingInterstitialCallback = null;
                    cb?.Invoke();
                    _interstitialAd?.LoadAd();
                });
            };

            _interstitialAd.OnAdClosed += (adInfo) =>
            {
                EnqueueMainThread(() =>
                {
                    isInterstitialLoaded = false;
                    ResumeAudioAfterAd();
                    OnInterstitialAdAvailabilityChanged?.Invoke(false);
                    var cb = _pendingInterstitialCallback;
                    _pendingInterstitialCallback = null;
                    cb?.Invoke();
                    _interstitialAd?.LoadAd(); // Immediately preload next interstitial
                });
            };

            _interstitialAd.LoadAd();
        }

        private IEnumerator RetryLoadInterstitialRoutine()
        {
            _interstitialRetryCount = Mathf.Min(_interstitialRetryCount + 1, 5);
            float delay = Mathf.Pow(2f, _interstitialRetryCount) * 3f; // 6s, 12s, 24s, 48s, 96s
            yield return new WaitForSecondsRealtime(delay);
            if (_interstitialAd != null && !isInterstitialLoaded)
            {
                _interstitialAd.LoadAd();
            }
        }

        /// <summary>
        /// Displays a LevelPlay Interstitial Ad during post-match transitions.
        /// Automatically checks No-Ads VIP status. Never shows fake simulator on real mobile builds.
        /// </summary>
        public void ShowInterstitialAd(string placementTag, Action onClosed)
        {
            if (AdManager.HasRemovedAds)
            {
                Debug.Log($"<color=#00FF88>[LevelPlayMediationService] Interstitial bypassed for '{placementTag}': No-Ads VIP active.</color>");
                onClosed?.Invoke();
                return;
            }

#if UNITY_EDITOR
            _pendingInterstitialCallback = onClosed;
            ShowSimulatedInterstitialOverlay(placementTag, () =>
            {
                var cb = _pendingInterstitialCallback;
                _pendingInterstitialCallback = null;
                cb?.Invoke();
            });
#else
            if (_interstitialAd != null && _interstitialAd.IsAdReady())
            {
                _pendingInterstitialCallback = onClosed;
                PauseAudioForAd();
                _interstitialAd.ShowAd(placementTag);
            }
            else
            {
                Debug.Log($"[LevelPlayMediationService] Interstitial not ready yet for '{placementTag}'. Continuing cleanly & preloading.");
                _interstitialAd?.LoadAd();
                onClosed?.Invoke();
            }
#endif
        }

        #endregion

        #region Rewarded Video Ads (Opt-In Free Coins)

        private void CreateAndLoadRewarded()
        {
            string adUnitId = config != null ? config.ActiveRewardedAdUnitId : "";
            if (string.IsNullOrWhiteSpace(adUnitId)) return;

            _rewardedAd?.DestroyAd();
            _rewardedAd = new LevelPlayRewardedAd(adUnitId);

            _rewardedAd.OnAdLoaded += (adInfo) =>
            {
                EnqueueMainThread(() =>
                {
                    _rewardedRetryCount = 0;
                    _lastRewardedError = "";
                    isRewardedLoaded = true;
                    OnRewardedAdAvailabilityChanged?.Invoke(true);
                    Debug.Log($"<color=#33FF99>[LevelPlayMediationService] Rewarded Video READY ({adInfo?.AdNetwork})</color>");
                });
            };

            _rewardedAd.OnAdLoadFailed += (error) =>
            {
                EnqueueMainThread(() =>
                {
                    isRewardedLoaded = false;
                    _lastRewardedError = error != null ? $"{error.ErrorCode}: {error.ErrorMessage}" : "No ad fill";
                    OnRewardedAdAvailabilityChanged?.Invoke(false);
                    Debug.LogWarning($"[LevelPlayMediationService] Rewarded load failed: {_lastRewardedError}");
                    StartCoroutine(RetryLoadRewardedRoutine());
                });
            };

            _rewardedAd.OnAdRewarded += (adInfo, reward) =>
            {
                EnqueueMainThread(() =>
                {
                    _rewardEarnedInCurrentAd = true;
                    Debug.Log($"<color=#FFD700>[LevelPlayMediationService] Rewarded Video completed! Reward granted ({reward?.Name}: {reward?.Amount}).</color>");
                });
            };

            _rewardedAd.OnAdDisplayFailed += (adInfo, error) =>
            {
                EnqueueMainThread(() =>
                {
                    isRewardedLoaded = false;
                    _lastRewardedError = error != null ? $"Display failed: {error.ErrorMessage}" : "Display failed";
                    ResumeAudioAfterAd();
                    Debug.LogWarning($"[LevelPlayMediationService] Rewarded display failed: {error}");
                    _rewardEarnedInCurrentAd = false;
                    InvokePendingRewardedCallbacks(RewardedAdOutcome.NotReady, _lastRewardedError);
                    _rewardedAd?.LoadAd();
                });
            };

            _rewardedAd.OnAdClosed += (adInfo) =>
            {
                EnqueueMainThread(() =>
                {
                    isRewardedLoaded = false;
                    ResumeAudioAfterAd();
                    OnRewardedAdAvailabilityChanged?.Invoke(false);
                    bool earned = _rewardEarnedInCurrentAd;
                    _rewardEarnedInCurrentAd = false;
                    InvokePendingRewardedCallbacks(earned ? RewardedAdOutcome.Completed : RewardedAdOutcome.SkippedEarly, "");
                    _rewardedAd?.LoadAd(); // Preload next rewarded video
                });
            };

            _rewardedAd.LoadAd();
        }

        private void InvokePendingRewardedCallbacks(RewardedAdOutcome outcome, string detail)
        {
            var simpleCb = _pendingRewardedCallback;
            var detailedCb = _pendingDetailedRewardedCallback;
            _pendingRewardedCallback = null;
            _pendingDetailedRewardedCallback = null;
            simpleCb?.Invoke(outcome == RewardedAdOutcome.Completed);
            detailedCb?.Invoke(outcome, detail);
        }

        private IEnumerator RetryLoadRewardedRoutine()
        {
            _rewardedRetryCount = Mathf.Min(_rewardedRetryCount + 1, 5);
            float delay = Mathf.Pow(2f, _rewardedRetryCount) * 3f;
            yield return new WaitForSecondsRealtime(delay);
            if (_rewardedAd != null && !isRewardedLoaded)
            {
                _rewardedAd.LoadAd();
            }
        }

        /// <summary>
        /// Displays a LevelPlay Rewarded Video ad for free coins.
        /// </summary>
        public void ShowRewardedAd(string placementTag, Action<bool> onResult)
        {
            ShowRewardedAdWithOutcome(placementTag, (outcome, _) => onResult?.Invoke(outcome == RewardedAdOutcome.Completed));
        }

        /// <summary>
        /// Displays a LevelPlay Rewarded Video ad and distinguishes Completed vs SkippedEarly vs NotReady.
        /// Automatically retries initialization/loading and waits up to 4 seconds if an ad is still loading.
        /// </summary>
        public void ShowRewardedAdWithOutcome(string placementTag, Action<RewardedAdOutcome, string> onResult)
        {
            Debug.Log($"<color=#FFD700>[LevelPlayMediationService] Requesting Rewarded Video Ad for '{placementTag}'...</color>");

#if UNITY_EDITOR
            _pendingDetailedRewardedCallback = onResult;
            ShowSimulatedRewardedAdOverlay(placementTag, (success) =>
            {
                InvokePendingRewardedCallbacks(success ? RewardedAdOutcome.Completed : RewardedAdOutcome.SkippedEarly, "");
            });
#else
            if (_rewardedAd != null && _rewardedAd.IsAdReady())
            {
                _pendingDetailedRewardedCallback = onResult;
                _rewardEarnedInCurrentAd = false;
                PauseAudioForAd();
                _rewardedAd.ShowAd(placementTag);
                return;
            }

            // Not ready yet: retry init/load and wait up to 4 seconds for an ad fill before reporting NotReady!
            if (!isInitialized)
            {
                InitializeSdk();
            }
            else if (_rewardedAd == null)
            {
                CreateAndLoadRewarded();
            }
            else
            {
                _rewardedAd.LoadAd();
            }

            if (_waitAndShowRewardedRoutine != null) StopCoroutine(_waitAndShowRewardedRoutine);
            _waitAndShowRewardedRoutine = StartCoroutine(WaitAndShowRewardedRoutine(placementTag, onResult));
#endif
        }

        private IEnumerator WaitAndShowRewardedRoutine(string placementTag, Action<RewardedAdOutcome, string> onResult)
        {
            float waited = 0f;
            while (waited < 4.5f)
            {
                if (_rewardedAd != null && _rewardedAd.IsAdReady())
                {
                    _waitAndShowRewardedRoutine = null;
                    _pendingDetailedRewardedCallback = onResult;
                    _rewardEarnedInCurrentAd = false;
                    PauseAudioForAd();
                    _rewardedAd.ShowAd(placementTag);
                    yield break;
                }
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            _waitAndShowRewardedRoutine = null;
            string reason = string.IsNullOrEmpty(_lastRewardedError) ? "No ad available right now" : _lastRewardedError;
            Debug.LogWarning($"[LevelPlayMediationService] Rewarded ad still not ready after 4.5s ({reason}).");
            onResult?.Invoke(RewardedAdOutcome.NotReady, reason);
        }

        #endregion

        #region Game & Audio Freeze / Resume Around Full-Screen Ads

        private void PauseAudioForAd()
        {
            IsFullScreenAdShowing = true;
            if (_adFocusFailsafeRoutine != null)
            {
                StopCoroutine(_adFocusFailsafeRoutine);
                _adFocusFailsafeRoutine = null;
            }

            if (config != null && !config.PauseGameDuringAd) return;

            if (!_wasAudioPausedByAd)
            {
                _savedAudioVolume = AudioListener.volume > 0.001f ? AudioListener.volume : 1f;
                AudioListener.volume = 0f;
                AudioListener.pause = true;
                _wasAudioPausedByAd = true;
            }

            if (!_wasGameFrozenByAd)
            {
                _savedTimeScale = Time.timeScale > 0.001f ? Time.timeScale : 1f;
                Time.timeScale = 0f;
                _wasGameFrozenByAd = true;
            }
        }

        private void ResumeAudioAfterAd()
        {
            IsFullScreenAdShowing = false;
            if (_adFocusFailsafeRoutine != null)
            {
                StopCoroutine(_adFocusFailsafeRoutine);
                _adFocusFailsafeRoutine = null;
            }

            if (_wasAudioPausedByAd)
            {
                AudioListener.pause = false;
                AudioListener.volume = _savedAudioVolume > 0.001f ? _savedAudioVolume : 1f;
                _wasAudioPausedByAd = false;
            }

            if (_wasGameFrozenByAd)
            {
                Time.timeScale = _savedTimeScale > 0.001f ? _savedTimeScale : 1f;
                _wasGameFrozenByAd = false;
            }
        }

        #endregion

        #region Editor-Only Dev Simulator

#if UNITY_EDITOR
        private void ShowSimulatedRewardedAdOverlay(string placementTag, Action<bool> onComplete)
        {
            var canvasGo = CreateOverlayCanvas();
            var boxGo = CreateOverlayBox(canvasGo.transform);

            CreateText(boxGo.transform, "<color=#00E5FF><b>UNITY LEVELPLAY 9.6 (EDITOR SIMULATOR)</b></color>", 24, new Vector2(0, 170));
            CreateText(boxGo.transform, "<color=#FFD700><b>REWARDED VIDEO AD</b></color>", 30, new Vector2(0, 120));
            CreateText(boxGo.transform, $"Placement: {placementTag}", 20, new Vector2(0, 50));
            CreateText(boxGo.transform, "Simulating rewarded video in Editor.\nOn Android, real LevelPlay 9.6.0 ads will play here.", 18, new Vector2(0, -20));

            var claimBtnGo = CreateButton(boxGo.transform, "COMPLETE & CLAIM REWARD", new Vector2(0, -110), new Vector2(340, 56), new Color(0.1f, 0.65f, 0.25f, 1f));
            claimBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                Destroy(canvasGo);
                onComplete?.Invoke(true);
            });

            var skipBtnGo = CreateButton(boxGo.transform, "Skip (No Reward)", new Vector2(0, -180), new Vector2(220, 42), new Color(0.3f, 0.3f, 0.35f, 1f));
            skipBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                Destroy(canvasGo);
                onComplete?.Invoke(false);
            });
        }

        private void ShowSimulatedInterstitialOverlay(string placementTag, Action onClosed)
        {
            var canvasGo = CreateOverlayCanvas();
            var boxGo = CreateOverlayBox(canvasGo.transform);

            CreateText(boxGo.transform, "<color=#00E5FF><b>UNITY LEVELPLAY 9.6 (EDITOR SIMULATOR)</b></color>", 24, new Vector2(0, 170));
            CreateText(boxGo.transform, "<color=#FFD700><b>INTERSTITIAL AD BREAK</b></color>", 30, new Vector2(0, 120));
            CreateText(boxGo.transform, $"Segment: {AdManager.CurrentSegment}  |  Placement: {placementTag}", 20, new Vector2(0, 50));
            CreateText(boxGo.transform, "Editor preview only — real Android builds use live LevelPlay SDK.", 18, new Vector2(0, -20));

            var closeBtnGo = CreateButton(boxGo.transform, "RESUME GAME >", new Vector2(0, -130), new Vector2(280, 56), new Color(0.12f, 0.65f, 0.35f, 1f));
            closeBtnGo.GetComponent<Button>().onClick.AddListener(() =>
            {
                Destroy(canvasGo);
                onClosed?.Invoke();
            });
        }

        private GameObject CreateOverlayCanvas()
        {
            var canvasGo = new GameObject("[LevelPlayOverlayCanvas]", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(canvasGo);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            var bgGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(canvasGo.transform, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.sizeDelta = Vector2.zero;
            bgGo.GetComponent<Image>().color = new Color(0.03f, 0.03f, 0.05f, 0.98f);

            return canvasGo;
        }

        private GameObject CreateOverlayBox(Transform parent)
        {
            var boxGo = new GameObject("Box", typeof(RectTransform), typeof(Image));
            boxGo.transform.SetParent(parent, false);
            var bRt = boxGo.GetComponent<RectTransform>();
            bRt.sizeDelta = new Vector2(780, 520);
            bRt.anchoredPosition = Vector2.zero;
            boxGo.GetComponent<Image>().color = new Color(0.12f, 0.08f, 0.05f, 1f);

            var outline = boxGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.85f, 0.65f, 0.25f, 1f);
            outline.effectDistance = new Vector2(4f, -4f);

            return boxGo;
        }

        private GameObject CreateButton(Transform parent, string label, Vector2 pos, Vector2 size, Color color)
        {
            var btnGo = new GameObject("Btn_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(parent, false);
            var rt = btnGo.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;

            btnGo.GetComponent<Image>().color = color;

            var outline = btnGo.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 1f, 1f, 0.4f);
            outline.effectDistance = new Vector2(2f, -2f);

            CreateText(btnGo.transform, $"<b>{label}</b>", 20, Vector2.zero, size.x - 20);

            return btnGo;
        }

        private GameObject CreateText(Transform parent, string text, float size, Vector2 pos, float width = 720)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 60);
            rt.anchoredPosition = pos;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;
            return go;
        }
#endif

        #endregion
    }
}

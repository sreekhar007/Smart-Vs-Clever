using System;
using System.Collections;
using CleverVsSmart.AI;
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
    /// Real-Time Pre-Match Coin Bidding Window (Jungle-Parchment HUD style).
    /// Opens automatically at the start of Random Match, Custom Room, and Bot Matches in MainGameesceeen.
    /// Pauses the Match Timer, Turn Timer, and Board Input until BOTH players lock their bids
    /// (minimum 10 coins, asymmetric bets supported e.g. 50 vs 1000 => 1050 total pot)
    /// and Firebase Escrow confirms!
    /// Also displays a live in-match 'POT' pill during gameplay and settles winnings on match over.
    /// </summary>
    public class PreMatchBiddingModal : MonoBehaviour
    {
        public static PreMatchBiddingModal Instance { get; private set; }
        public static bool IsBiddingActive { get; private set; } = false;

        private const float BiddingCountdownSeconds = 15f;

        private Canvas _canvas;
        private GameObject _modalRoot;
        private GameObject _potBadgeRoot;
        private TextMeshProUGUI _potBadgeText;

        private TextMeshProUGUI _timerText;
        private TextMeshProUGUI _walletText;
        private TextMeshProUGUI _yourBidText;
        private TextMeshProUGUI _opponentBidText;
        private TextMeshProUGUI _totalPotText;
        private TextMeshProUGUI _statusText;
        private Button _lockBidButton;
        private TextMeshProUGUI _lockBidButtonText;

        private int _localBid = FirebaseEconomyService.MinimumBidCoins;
        private int _opponentBid = FirebaseEconomyService.MinimumBidCoins;
        private string _opponentUid = "bot_clever";
        private string _opponentName = "Opponent";

        private bool _localLocked = false;
        private bool _opponentLocked = false;
        private bool _escrowStarted = false;
        private float _countdown = BiddingCountdownSeconds;
        private bool _isSubscribedNet = false;
        private bool _isSubscribedMatchOver = false;
        private bool _isOnlineMatch = false;
        private bool _isBotMatch = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitSceneHook()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            CheckAndBootstrap(SceneManager.GetActiveScene());
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            IsBiddingActive = false;
            CheckAndBootstrap(scene);
        }

        private static void CheckAndBootstrap(Scene scene)
        {
            if (scene.name == "MainGameesceeen" || scene.name == "MainGameScene")
            {
                if (FindFirstObjectByType<PreMatchBiddingModal>() == null)
                {
                    var go = new GameObject("[PreMatchBiddingModal]");
                    go.AddComponent<PreMatchBiddingModal>();
                }
            }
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

        private async void Start()
        {
            _isBotMatch = CleverBotEngine.IsBotMatch;
            _isOnlineMatch = !_isBotMatch && (GameManager.IsOnlineMatch ||
                (ConnectionManager.Instance != null && ConnectionManager.Instance.IsConnected));

            // Offline local Pass & Play does not use Firebase coin bidding
            if (!_isOnlineMatch && !_isBotMatch)
            {
                IsBiddingActive = false;
                if (_modalRoot != null) _modalRoot.SetActive(false);
                if (_potBadgeRoot != null) _potBadgeRoot.SetActive(false);
                return;
            }

            // Ensure FirebaseEconomyService exists and refresh authoritative balance
            if (FirebaseEconomyService.Instance == null)
            {
                new GameObject("[FirebaseEconomyService]").AddComponent<FirebaseEconomyService>();
            }
            await FirebaseEconomyService.Instance.RefreshWalletFromFirebaseAsync(force: true);

            SubscribeEvents();
            BeginBiddingPhase();
        }

        private void OnDestroy()
        {
            IsBiddingActive = false;
            if (_isSubscribedNet && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnRemoteBidUpdated -= HandleRemoteBidUpdated;
                NetworkMatchController.Instance.OnRemoteBidLocked -= HandleRemoteBidLocked;
                NetworkMatchController.Instance.OnBiddingCompleteReceived -= HandleBiddingCompleteReceived;
            }
            if (_isSubscribedMatchOver && GameManager.Instance != null && GameManager.Instance.Context != null)
            {
                GameManager.Instance.Context.OnMatchOver -= HandleMatchOverSettlement;
            }
            if (Instance == this) Instance = null;
        }

        private void SubscribeEvents()
        {
            if (!_isSubscribedNet && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.OnRemoteBidUpdated += HandleRemoteBidUpdated;
                NetworkMatchController.Instance.OnRemoteBidLocked += HandleRemoteBidLocked;
                NetworkMatchController.Instance.OnBiddingCompleteReceived += HandleBiddingCompleteReceived;
                _isSubscribedNet = true;
            }

            if (!_isSubscribedMatchOver && GameManager.Instance != null && GameManager.Instance.Context != null)
            {
                GameManager.Instance.Context.OnMatchOver += HandleMatchOverSettlement;
                _isSubscribedMatchOver = true;
            }
        }

        public void BeginBiddingPhase()
        {
            IsBiddingActive = true;
            _localLocked = false;
            _opponentLocked = false;
            _escrowStarted = false;
            _countdown = BiddingCountdownSeconds;

            int wallet = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.LiveCoins : 500;
            _localBid = Mathf.Clamp(FirebaseEconomyService.MinimumBidCoins, 1, Mathf.Max(1, wallet));
            _opponentBid = FirebaseEconomyService.MinimumBidCoins;
            _opponentUid = _isBotMatch ? "bot_clever" : "opponent";
            _opponentName = _isBotMatch ? "Clever Bot" : "Opponent";

            if (_modalRoot != null) _modalRoot.SetActive(true);
            if (_potBadgeRoot != null) _potBadgeRoot.SetActive(false);
            if (_lockBidButton != null) _lockBidButton.interactable = true;
            if (_lockBidButtonText != null) _lockBidButtonText.text = "LOCK BID";

            RefreshBiddingUI();

            if (_isBotMatch)
            {
                StartCoroutine(BotBiddingRoutine());
            }
        }

        private void Update()
        {
            SubscribeEvents();
            if (!IsBiddingActive) return;

            _countdown -= Time.unscaledDeltaTime;
            if (_countdown < 0f) _countdown = 0f;

            if (_timerText != null)
            {
                _timerText.text = $"BIDDING ENDS IN {Mathf.CeilToInt(_countdown)}s";
            }

            // Auto-lock when 15-second bidding window expires
            if (_countdown <= 0f)
            {
                if (!_localLocked)
                {
                    OnLockBidClicked();
                }
                else if (!_opponentLocked && !_escrowStarted)
                {
                    // Fallback if opponent packet was delayed on timeout: lock opponent at current preview bid
                    _opponentLocked = true;
                    TryFinalizeEscrow();
                }
            }
        }

        private IEnumerator BotBiddingRoutine()
        {
            yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(1.2f, 2.6f));
            if (!IsBiddingActive) yield break;

            // Bot chooses a realistic dynamic stake near player's bid (min 10, up to 250)
            int[] presets = { 10, 25, 50, 100, 150, 250 };
            _opponentBid = presets[UnityEngine.Random.Range(0, presets.Length)];
            _opponentName = (CleverBotEngine.CurrentPersona != null && !string.IsNullOrEmpty(CleverBotEngine.CurrentPersona.DisplayName))
                ? CleverBotEngine.CurrentPersona.DisplayName
                : "Clever Bot";
            RefreshBiddingUI();

            yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(0.9f, 1.8f));
            if (!IsBiddingActive) yield break;

            _opponentLocked = true;
            RefreshBiddingUI();
            TryFinalizeEscrow();
        }

        private void AdjustLocalBid(int delta)
        {
            if (_localLocked) return;
            int wallet = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.LiveCoins : 500;
            int maxAllowed = Mathf.Max(FirebaseEconomyService.MinimumBidCoins, wallet);
            _localBid = Mathf.Clamp(_localBid + delta, FirebaseEconomyService.MinimumBidCoins, maxAllowed);
            RefreshBiddingUI();

            if (_isOnlineMatch && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.SendBidUpdate(_localBid);
            }
        }

        private void SetLocalBidExact(int amount)
        {
            if (_localLocked) return;
            int wallet = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.LiveCoins : 500;
            int maxAllowed = Mathf.Max(FirebaseEconomyService.MinimumBidCoins, wallet);
            _localBid = Mathf.Clamp(amount, FirebaseEconomyService.MinimumBidCoins, maxAllowed);
            RefreshBiddingUI();

            if (_isOnlineMatch && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.SendBidUpdate(_localBid);
            }
        }

        private void OnLockBidClicked()
        {
            if (_localLocked) return;
            _localLocked = true;
            CleverVsSmart.Containers.SecureServices.Shop.AdManager.RecordMatchBid(_localBid);

            if (_lockBidButton != null) _lockBidButton.interactable = false;
            if (_lockBidButtonText != null) _lockBidButtonText.text = "BID LOCKED!";

            if (_isOnlineMatch && NetworkMatchController.Instance != null)
            {
                string uid = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.ResolvePlayerUid() : "player";
                string name = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.ResolveDisplayName() : "Player";
                NetworkMatchController.Instance.SendBidLocked(_localBid, uid, name);
            }

            RefreshBiddingUI();
            TryFinalizeEscrow();
        }

        private void HandleRemoteBidUpdated(PlayerId sender, int bidAmount)
        {
            if (!IsBiddingActive) return;
            _opponentBid = Mathf.Max(FirebaseEconomyService.MinimumBidCoins, bidAmount);
            RefreshBiddingUI();
        }

        private void HandleRemoteBidLocked(PlayerId sender, int bidAmount, string uid, string displayName)
        {
            if (!IsBiddingActive) return;
            _opponentBid = Mathf.Max(FirebaseEconomyService.MinimumBidCoins, bidAmount);
            _opponentUid = uid;
            _opponentName = string.IsNullOrEmpty(displayName) ? "Opponent" : displayName;
            _opponentLocked = true;
            RefreshBiddingUI();
            TryFinalizeEscrow();
        }

        private async void TryFinalizeEscrow()
        {
            if (!_localLocked || !_opponentLocked || _escrowStarted) return;

            bool isHost = _isBotMatch || (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost);

            // In online matches, Host authoritatively creates the roomId & broadcasts BiddingComplete so both phones start together
            if (_isOnlineMatch && !isHost)
            {
                if (_statusText != null) _statusText.text = "LOCKING COINS IN FIREBASE ESCROW...";
                return;
            }

            _escrowStarted = true;
            if (_statusText != null) _statusText.text = "LOCKING POT IN FIREBASE...";

            string localUid = FirebaseEconomyService.Instance.ResolvePlayerUid();
            string localName = FirebaseEconomyService.Instance.ResolveDisplayName();
            string roomId = (LobbyManager.Instance != null && !string.IsNullOrEmpty(LobbyManager.Instance.CurrentLobbyCode))
                ? $"{LobbyManager.Instance.CurrentLobbyCode}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}"
                : $"room_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}_{UnityEngine.Random.Range(100, 999)}";
            bool isPrivateCustom = LobbyManager.Instance != null &&
                                   LobbyManager.Instance.CurrentLobby != null &&
                                   LobbyManager.Instance.CurrentLobby.IsPrivate;
            string roomType = _isBotMatch ? "bot" : (isPrivateCustom ? "custom" : "random");
            int durationSec = Mathf.RoundToInt(GameManager.GetEffectiveMatchDurationSeconds());

            // Host is always Smart (P1), Client/Bot is always Clever (P2)
            int p1Bid = _localBid;
            int p2Bid = _opponentBid;

            await FirebaseEconomyService.Instance.LockMatchEscrowAsync(
                roomId, roomType, durationSec,
                localUid, localName, p1Bid,
                _opponentUid, _opponentName, p2Bid,
                localIsSmart: true,
                isHostOrSolo: true);

            if (_isOnlineMatch && NetworkMatchController.Instance != null)
            {
                NetworkMatchController.Instance.SendBiddingComplete(roomId, p1Bid, p2Bid);
            }

            CompleteBiddingAndStartMatch(p1Bid + p2Bid);
        }

        private async void HandleBiddingCompleteReceived(string roomId, int p1Bid, int p2Bid)
        {
            if (_escrowStarted) return;
            _escrowStarted = true;

            string localUid = FirebaseEconomyService.Instance.ResolvePlayerUid();
            string localName = FirebaseEconomyService.Instance.ResolveDisplayName();
            int durationSec = Mathf.RoundToInt(GameManager.GetEffectiveMatchDurationSeconds());

            // Client is always Clever (P2)
            await FirebaseEconomyService.Instance.LockMatchEscrowAsync(
                roomId, "online", durationSec,
                _opponentUid, _opponentName, p1Bid,
                localUid, localName, p2Bid,
                localIsSmart: false,
                isHostOrSolo: false);

            CompleteBiddingAndStartMatch(p1Bid + p2Bid);
        }

        private void CompleteBiddingAndStartMatch(int totalPot)
        {
            IsBiddingActive = false;
            if (_modalRoot != null) _modalRoot.SetActive(false);

            if (_potBadgeRoot != null)
            {
                _potBadgeRoot.SetActive(true);
                if (_potBadgeText != null) _potBadgeText.text = $"POT: {totalPot:N0} COINS";
            }

            // Refresh turn controls now that gameplay is unlocked!
            GameManager.Instance?.UpdateRotationButtonStates();
            Debug.Log($"<color=#33FF66>[PreMatchBiddingModal] Bidding complete! Total Pot = {totalPot} coins. Match Timer & Gameplay STARTED!</color>");
        }

        private async void HandleMatchOverSettlement(PlayerId? winner)
        {
            if (FirebaseEconomyService.Instance == null || FirebaseEconomyService.Instance.ActiveEscrow == null) return;

            int p1Score = GameManager.Instance?.ScoreService?.GetScore(PlayerId.Smart) ?? 0;
            int p2Score = GameManager.Instance?.ScoreService?.GetScore(PlayerId.Clever) ?? 0;
            string endReason = (NetworkMatchController.Instance != null && NetworkMatchController.Instance.IsForfeitWin)
                ? "forfeit"
                : "normal";
            bool isHostOrSolo = _isBotMatch || (ConnectionManager.Instance != null && ConnectionManager.Instance.IsHost);

            await FirebaseEconomyService.Instance.SettleActiveMatchAsync(winner, p1Score, p2Score, endReason, isHostOrSolo);
        }

        private void RefreshBiddingUI()
        {
            int wallet = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.LiveCoins : 500;
            if (_walletText != null) _walletText.text = $"YOUR WALLET: {wallet:N0} COINS";
            if (_yourBidText != null) _yourBidText.text = $"{_localBid:N0}";
            if (_opponentBidText != null)
            {
                string lockTag = _opponentLocked ? " (LOCKED)" : "";
                _opponentBidText.text = $"{_opponentBid:N0}{lockTag}";
            }
            if (_totalPotText != null) _totalPotText.text = $"WINNER TAKES: {(_localBid + _opponentBid):N0} COINS";

            if (_statusText != null)
            {
                if (_localLocked && !_opponentLocked)
                    _statusText.text = "WAITING FOR OPPONENT TO LOCK BID...";
                else if (!_localLocked && _opponentLocked)
                    _statusText.text = $"{_opponentName.ToUpper()} LOCKED {_opponentBid:N0}! TAP LOCK BID TO START!";
                else if (!_localLocked)
                    _statusText.text = "MIN 10 COINS  •  BET ANY AMOUNT  •  WINNER TAKES FULL POT!";
            }
        }

        #region Jungle-Parchment UI Builder

        private void BuildUI()
        {
            var canvasGo = new GameObject("PreMatchBiddingCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);

            _canvas = canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 120;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // 1. In-Match Live Pot Pill (bottom-left above SafeArea, visible during match)
            _potBadgeRoot = new GameObject("InMatchPotPill", typeof(RectTransform), typeof(Image));
            _potBadgeRoot.transform.SetParent(canvasGo.transform, false);
            var potRt = _potBadgeRoot.GetComponent<RectTransform>();
            potRt.anchorMin = new Vector2(0f, 0f);
            potRt.anchorMax = new Vector2(0f, 0f);
            potRt.pivot = new Vector2(0f, 0f);
            potRt.anchoredPosition = new Vector2(28f, 22f);
            potRt.sizeDelta = new Vector2(260f, 52f);

            var potBg = _potBadgeRoot.GetComponent<Image>();
            potBg.color = new Color(0.28f, 0.14f, 0.04f, 0.94f);
            var potOutline = _potBadgeRoot.AddComponent<Outline>();
            potOutline.effectColor = new Color(0.95f, 0.72f, 0.16f, 1f);
            potOutline.effectDistance = new Vector2(3f, -3f);

            _potBadgeText = CreateLabel(_potBadgeRoot.transform, "PotText", Vector2.zero, Vector2.one,
                "POT: 20 COINS", 24f, new Color(1f, 0.90f, 0.30f, 1f));
            _potBadgeRoot.SetActive(false);

            // 2. Full-Screen Dimmed Backdrop (blocks all board/HUD touches while bidding)
            _modalRoot = new GameObject("BiddingBackdrop", typeof(RectTransform), typeof(Image));
            _modalRoot.transform.SetParent(canvasGo.transform, false);
            var bgRt = _modalRoot.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            _modalRoot.GetComponent<Image>().color = new Color(0.08f, 0.04f, 0.01f, 0.80f);

            // Wooden Outer Frame
            var frame = new GameObject("WoodenFrame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(_modalRoot.transform, false);
            var fRt = frame.GetComponent<RectTransform>();
            fRt.sizeDelta = new Vector2(920f, 650f);
            fRt.anchoredPosition = Vector2.zero;
            frame.GetComponent<Image>().color = new Color(0.45f, 0.22f, 0.06f, 1f);
            var fOut = frame.AddComponent<Outline>();
            fOut.effectColor = new Color(0.96f, 0.74f, 0.20f, 1f);
            fOut.effectDistance = new Vector2(5f, -5f);

            // Warm Parchment Inner Card
            var inner = new GameObject("ParchmentInner", typeof(RectTransform), typeof(Image));
            inner.transform.SetParent(frame.transform, false);
            var iRt = inner.GetComponent<RectTransform>();
            iRt.anchorMin = Vector2.zero;
            iRt.anchorMax = Vector2.one;
            iRt.offsetMin = new Vector2(18f, 18f);
            iRt.offsetMax = new Vector2(-18f, -18f);
            inner.GetComponent<Image>().color = new Color(0.95f, 0.80f, 0.50f, 1f);

            // Top Wooden Banner Header
            var header = new GameObject("HeaderBanner", typeof(RectTransform), typeof(Image));
            header.transform.SetParent(frame.transform, false);
            var hRt = header.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0.14f, 0.90f);
            hRt.anchorMax = new Vector2(0.86f, 1.05f);
            hRt.offsetMin = Vector2.zero;
            hRt.offsetMax = Vector2.zero;
            header.GetComponent<Image>().color = new Color(0.78f, 0.34f, 0.06f, 1f);
            var hOut = header.AddComponent<Outline>();
            hOut.effectColor = new Color(1f, 0.86f, 0.30f, 1f);
            hOut.effectDistance = new Vector2(3f, -3f);

            CreateLabel(header.transform, "Title", Vector2.zero, Vector2.one,
                "MATCH BIDDING  •  PLACE YOUR STAKE", 32f, Color.white);

            // Countdown + Live Wallet Strip
            _timerText = CreateLabel(inner.transform, "TimerText",
                new Vector2(0.04f, 0.82f), new Vector2(0.50f, 0.91f),
                "BIDDING ENDS IN 15s", 24f, new Color(0.75f, 0.14f, 0.08f, 1f), TextAlignmentOptions.MidlineLeft);

            _walletText = CreateLabel(inner.transform, "WalletText",
                new Vector2(0.50f, 0.82f), new Vector2(0.96f, 0.91f),
                "YOUR WALLET: 500 COINS", 24f, new Color(0.32f, 0.16f, 0.04f, 1f), TextAlignmentOptions.MidlineRight);

            // Two Wooden Bid Cards: YOUR BID (Left) vs OPPONENT BID (Right)
            _yourBidText = CreateBidCard(inner.transform, "YourBidCard",
                new Vector2(0.04f, 0.52f), new Vector2(0.48f, 0.80f),
                "YOUR BID", new Color(0.12f, 0.44f, 0.78f, 1f), new Color(1f, 0.92f, 0.35f, 1f));

            _opponentBidText = CreateBidCard(inner.transform, "OpponentBidCard",
                new Vector2(0.52f, 0.52f), new Vector2(0.96f, 0.80f),
                "OPPONENT BID", new Color(0.78f, 0.20f, 0.14f, 1f), new Color(1f, 0.84f, 0.58f, 1f));

            // Total Pot Banner
            var potStrip = new GameObject("TotalPotStrip", typeof(RectTransform), typeof(Image));
            potStrip.transform.SetParent(inner.transform, false);
            var psRt = potStrip.GetComponent<RectTransform>();
            psRt.anchorMin = new Vector2(0.04f, 0.38f);
            psRt.anchorMax = new Vector2(0.96f, 0.49f);
            psRt.offsetMin = Vector2.zero;
            psRt.offsetMax = Vector2.zero;
            potStrip.GetComponent<Image>().color = new Color(0.26f, 0.12f, 0.03f, 0.95f);
            var psOut = potStrip.AddComponent<Outline>();
            psOut.effectColor = new Color(1f, 0.84f, 0.22f, 1f);
            psOut.effectDistance = new Vector2(2f, -2f);

            _totalPotText = CreateLabel(potStrip.transform, "PotTotalLabel", Vector2.zero, Vector2.one,
                "WINNER TAKES: 20 COINS", 30f, new Color(1f, 0.90f, 0.26f, 1f));

            // Quick-Bet Chips Row (MIN 10, +10, +50, +100, +500, MAX)
            var chipRow = new GameObject("ChipRow", typeof(RectTransform));
            chipRow.transform.SetParent(inner.transform, false);
            var crRt = chipRow.GetComponent<RectTransform>();
            crRt.anchorMin = new Vector2(0.04f, 0.22f);
            crRt.anchorMax = new Vector2(0.96f, 0.35f);
            crRt.offsetMin = Vector2.zero;
            crRt.offsetMax = Vector2.zero;

            var hlg = chipRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 12f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            CreateChipButton(chipRow.transform, "MIN 10", new Color(0.54f, 0.30f, 0.10f, 1f), () => SetLocalBidExact(FirebaseEconomyService.MinimumBidCoins));
            CreateChipButton(chipRow.transform, "+10", new Color(0.18f, 0.56f, 0.20f, 1f), () => AdjustLocalBid(10));
            CreateChipButton(chipRow.transform, "+50", new Color(0.16f, 0.50f, 0.78f, 1f), () => AdjustLocalBid(50));
            CreateChipButton(chipRow.transform, "+100", new Color(0.56f, 0.24f, 0.72f, 1f), () => AdjustLocalBid(100));
            CreateChipButton(chipRow.transform, "+500", new Color(0.84f, 0.42f, 0.08f, 1f), () => AdjustLocalBid(500));
            CreateChipButton(chipRow.transform, "ALL-IN", new Color(0.78f, 0.14f, 0.14f, 1f), () =>
            {
                int w = FirebaseEconomyService.Instance != null ? FirebaseEconomyService.Instance.LiveCoins : 500;
                SetLocalBidExact(w);
            });

            // Status Line
            _statusText = CreateLabel(inner.transform, "StatusText",
                new Vector2(0.04f, 0.14f), new Vector2(0.96f, 0.21f),
                "MIN 10 COINS  •  BET ANY AMOUNT  •  WINNER TAKES FULL POT!", 19f, new Color(0.32f, 0.15f, 0.04f, 1f));

            // Big Green LOCK BID Button
            var lockGo = new GameObject("LockBidBtn", typeof(RectTransform), typeof(Image), typeof(Button));
            lockGo.transform.SetParent(inner.transform, false);
            var lRt = lockGo.GetComponent<RectTransform>();
            lRt.anchorMin = new Vector2(0.24f, 0.02f);
            lRt.anchorMax = new Vector2(0.76f, 0.13f);
            lRt.offsetMin = Vector2.zero;
            lRt.offsetMax = Vector2.zero;
            lockGo.GetComponent<Image>().color = new Color(0.14f, 0.72f, 0.18f, 1f);
            var lOut = lockGo.AddComponent<Outline>();
            lOut.effectColor = new Color(1f, 0.90f, 0.24f, 1f);
            lOut.effectDistance = new Vector2(3f, -3f);

            _lockBidButton = lockGo.GetComponent<Button>();
            _lockBidButton.onClick.AddListener(OnLockBidClicked);
            _lockBidButtonText = CreateLabel(lockGo.transform, "LockLabel", Vector2.zero, Vector2.one,
                "LOCK BID", 30f, Color.white);

            _modalRoot.SetActive(false);
        }

        private TextMeshProUGUI CreateBidCard(Transform parent, string name, Vector2 min, Vector2 max, string title, Color headerColor, Color valueColor)
        {
            var card = new GameObject(name, typeof(RectTransform), typeof(Image));
            card.transform.SetParent(parent, false);
            var rt = card.GetComponent<RectTransform>();
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            card.GetComponent<Image>().color = new Color(0.34f, 0.17f, 0.05f, 1f);

            var hdr = new GameObject("Header", typeof(RectTransform), typeof(Image));
            hdr.transform.SetParent(card.transform, false);
            var hRt = hdr.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 0.68f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.offsetMin = Vector2.zero;
            hRt.offsetMax = Vector2.zero;
            hdr.GetComponent<Image>().color = headerColor;

            CreateLabel(hdr.transform, "Title", Vector2.zero, Vector2.one, title, 22f, Color.white);
            return CreateLabel(card.transform, "Value", new Vector2(0.05f, 0.08f), new Vector2(0.95f, 0.64f), "10", 44f, valueColor);
        }

        private void CreateChipButton(Transform parent, string label, Color bgColor, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Chip_" + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bgColor;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.88f, 0.35f, 0.9f);
            outline.effectDistance = new Vector2(2f, -2f);

            go.GetComponent<Button>().onClick.AddListener(onClick);
            CreateLabel(go.transform, "Label", Vector2.zero, Vector2.one, label, 22f, Color.white);
        }

        private TextMeshProUGUI CreateLabel(Transform parent, string name, Vector2 min, Vector2 max, string text, float fontSize, Color color, TextAlignmentOptions align = TextAlignmentOptions.Midline)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 12f;
            tmp.fontSizeMax = fontSize;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        #endregion
    }
}

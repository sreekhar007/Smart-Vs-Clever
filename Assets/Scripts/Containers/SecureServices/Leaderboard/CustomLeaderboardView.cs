using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CleverVsSmart.Containers.SecureServices.Leaderboard
{
    /// <summary>
    /// Populates your hand-designed Daily Leaderboard ScrollView with Top 10 live players
    /// (plus your own standing) by cloning your reusable LeaderboardRowView template.
    /// Includes auto-bound live Daily Reset Countdown beside the clock + alive popup & row animations.
    /// </summary>
    public class CustomLeaderboardView : MonoBehaviour
    {
        [Header("Template & Scroll Content")]
        [SerializeField] private LeaderboardRowView rowTemplate;
        [SerializeField] private RectTransform scrollContent;
        [SerializeField] private TMP_Text resetTimerText;

        [Header("Row Spacing (Adjust live in Inspector!)")]
        [Tooltip("Negative values tighten out transparent top/bottom padding on the blue pill sprite.")]
        [SerializeField] private float rowSpacing = -2.2f;

        private readonly List<GameObject> _spawnedRows = new List<GameObject>();
        private ScrollRect _scrollRect;
        private float _timerTick = 0f;
        private string _lastTimerStr = "";
        private Coroutine _popupAnimRoutine;
        private Coroutine _rowsCascadeRoutine;
        private Coroutine _timerPulseRoutine;
        private Vector3 _basePopupScale = Vector3.one;
        private bool _capturedBaseScale = false;

        public void SetReferences(LeaderboardRowView template, RectTransform content, TMP_Text timerText = null)
        {
            rowTemplate = template;
            scrollContent = content;
            resetTimerText = timerText;
        }

        private void Awake()
        {
            if (!_capturedBaseScale && transform.localScale.sqrMagnitude > 0.0001f)
            {
                _basePopupScale = transform.localScale;
                _capturedBaseScale = true;
            }

            // Keep the template row hidden at runtime so only cloned live rows appear
            if (rowTemplate != null && rowTemplate.gameObject.scene.IsValid())
            {
                rowTemplate.gameObject.SetActive(false);
            }
            ConfigureSmoothScrollingAndTightLayout();
            EnsureResetTimerLabel();
        }

        private void ConfigureSmoothScrollingAndTightLayout()
        {
            if (scrollContent == null) return;

            // 1. Tighten vertical spacing (negative value removes built-in transparent padding on the blue pill sprite)
            var vlg = scrollContent.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                vlg.spacing = rowSpacing;
                vlg.padding = new RectOffset(0, 0, 0, 2);
            }

            // 2. Tune ScrollRect for buttery-smooth mobile momentum & mouse-wheel scrolling
            _scrollRect = scrollContent.GetComponentInParent<ScrollRect>();
            if (_scrollRect != null)
            {
                _scrollRect.horizontal = false;
                _scrollRect.vertical = true;
                _scrollRect.inertia = true;
                _scrollRect.decelerationRate = 0.03f; // Silky mobile glide instead of abrupt stop
                _scrollRect.elasticity = 0.08f;
                _scrollRect.scrollSensitivity = 6f;   // Smooth calibrated speed for local scale

                // Keep viewport cleanly inside the dark brown wooden inner frame so rows never spill over the bottom orange wood
                var vpRect = _scrollRect.viewport ?? _scrollRect.GetComponent<RectTransform>();
                if (vpRect != null && vpRect.sizeDelta.y > 41f)
                {
                    vpRect.sizeDelta = new Vector2(vpRect.sizeDelta.x, 38.5f);
                }
            }
        }

        private void OnEnable()
        {
            // Only activate leaderboard UI & countdown if this is a real configured Leaderboard popup
            if (rowTemplate == null || scrollContent == null) return;

            EnsureLeaderboardManagerExists();
            EnsureResetTimerLabel();
            if (resetTimerText != null) resetTimerText.gameObject.SetActive(true);

            if (!_capturedBaseScale && transform.localScale.sqrMagnitude > 0.0001f)
            {
                _basePopupScale = transform.localScale;
                _capturedBaseScale = true;
            }

            // Elastic pop-in feel whenever the Daily Leaderboard popup opens
            if (_popupAnimRoutine != null) StopCoroutine(_popupAnimRoutine);
            _popupAnimRoutine = StartCoroutine(PopupEntranceRoutine());

            if (DailyLeaderboardManager.Instance != null)
            {
                DailyLeaderboardManager.Instance.OnLeaderboardRefreshed -= HandleLeaderboardRefreshed;
                DailyLeaderboardManager.Instance.OnLeaderboardRefreshed += HandleLeaderboardRefreshed;

                // Show cached data immediately while cloud fetch refreshes
                if (DailyLeaderboardManager.Instance.CachedTop10 != null && DailyLeaderboardManager.Instance.CachedTop10.Count > 0)
                {
                    RenderEntries(DailyLeaderboardManager.Instance.CachedTop10, DailyLeaderboardManager.Instance.CurrentPlayerEntry);
                }

                _ = DailyLeaderboardManager.Instance.FetchDailyLeaderboardAsync();
                _ = DailyLeaderboardManager.Instance.CheckAndAutoClaimYesterdayPrizeAsync();
            }
            else
            {
                RenderFallbackPreview();
            }

            _lastTimerStr = "";
            UpdateResetTimerText(pulseOnChange: false);
        }

        private void OnDisable()
        {
            if (DailyLeaderboardManager.Instance != null)
            {
                DailyLeaderboardManager.Instance.OnLeaderboardRefreshed -= HandleLeaderboardRefreshed;
            }
            if (_popupAnimRoutine != null) { StopCoroutine(_popupAnimRoutine); _popupAnimRoutine = null; }
            if (_rowsCascadeRoutine != null) { StopCoroutine(_rowsCascadeRoutine); _rowsCascadeRoutine = null; }
            if (_timerPulseRoutine != null) { StopCoroutine(_timerPulseRoutine); _timerPulseRoutine = null; }
            if (_capturedBaseScale) transform.localScale = _basePopupScale;

            // Strictly hide the auto-created countdown label whenever the Leaderboard closes so it NEVER leaks onto Store/Settings!
            if (resetTimerText != null)
            {
                resetTimerText.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            _timerTick += Time.unscaledDeltaTime;
            if (_timerTick >= 0.5f)
            {
                _timerTick = 0f;
                UpdateResetTimerText(pulseOnChange: true);
            }

            // Subtle alive prestige shimmer on the #1 rank row
            if (_spawnedRows.Count > 0 && _spawnedRows[0] != null && _rowsCascadeRoutine == null)
            {
                float s = 1f + Mathf.Sin(Time.unscaledTime * 3.0f) * 0.012f;
                _spawnedRows[0].transform.localScale = new Vector3(s, s, 1f);
            }
        }

        private void EnsureResetTimerLabel()
        {
            if (rowTemplate == null || scrollContent == null) return;
            if (resetTimerText != null) return;

            // 1. Check if there is already a timer TMP_Text child in the popup
            foreach (var tmp in GetComponentsInChildren<TMP_Text>(true))
            {
                string n = tmp.gameObject.name.ToLowerInvariant();
                if (n.Contains("timer") || n.Contains("reset") || n.Contains("countdown") || n.Contains("clock"))
                {
                    resetTimerText = tmp;
                    return;
                }
            }

            // 2. Auto-create a crisp countdown label on the popup's unscaled root RectTransform
            //    anchored dead-center inside the cream timer pill right beside the stopwatch icon!
            RectTransform hostRect = GetComponent<RectTransform>() ?? GetComponentInParent<Canvas>()?.GetComponent<RectTransform>();
            if (hostRect == null) return;

            var go = new GameObject("Auto_DailyResetCountdown", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(hostRect, false);
            var rt = go.GetComponent<RectTransform>();

            // Centered inside the cream pill with equal breathing space from both the clock and right edge
            rt.anchorMin = new Vector2(0.410f, 0.684f);
            rt.anchorMax = new Vector2(0.615f, 0.758f);
            rt.offsetMin = new Vector2(4f, 2f);
            rt.offsetMax = new Vector2(-4f, -2f);

            var tmpText = go.GetComponent<TextMeshProUGUI>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;
            if (font != null) tmpText.font = font;
            tmpText.text = "<color=#3E1804>ENDS IN</color> <color=#0E58B8>00h 00m 00s</color>";
            tmpText.fontSize = 30f;
            tmpText.enableAutoSizing = true;
            tmpText.fontSizeMin = 14f;
            tmpText.fontSizeMax = 30f;
            tmpText.fontStyle = FontStyles.Bold;
            tmpText.alignment = TextAlignmentOptions.Midline;
            tmpText.characterSpacing = -1.5f;
            tmpText.wordSpacing = -4f;
            tmpText.color = Color.white;
            tmpText.outlineWidth = 0.08f;
            tmpText.outlineColor = new Color32(40, 14, 2, 160);
            tmpText.textWrappingMode = TextWrappingModes.NoWrap;
            tmpText.raycastTarget = false;

            go.transform.SetAsLastSibling();

            resetTimerText = tmpText;
        }

        private void UpdateResetTimerText(bool pulseOnChange = false)
        {
            EnsureResetTimerLabel();
            if (resetTimerText == null || DailyLeaderboardManager.Instance == null) return;

            string formatted = DailyLeaderboardManager.Instance.GetFormattedTimeUntilReset();
            string nextText = $"<color=#3E1804>ENDS IN</color> <color=#0E58B8>{formatted}</color>";
            if (nextText != _lastTimerStr)
            {
                _lastTimerStr = nextText;
                resetTimerText.text = nextText;

                if (pulseOnChange && isActiveAndEnabled)
                {
                    if (_timerPulseRoutine != null) StopCoroutine(_timerPulseRoutine);
                    _timerPulseRoutine = StartCoroutine(TimerTickPulseRoutine(resetTimerText.rectTransform));
                }
            }
        }

        private void EnsureLeaderboardManagerExists()
        {
            if (DailyLeaderboardManager.Instance == null)
            {
                var go = new GameObject("[DailyLeaderboardManager]");
                go.AddComponent<DailyLeaderboardManager>();
            }
        }

        private void HandleLeaderboardRefreshed(List<LeaderboardEntryModel> top10, LeaderboardEntryModel currentPlayer)
        {
            RenderEntries(top10, currentPlayer);
        }

        public void RenderEntries(List<LeaderboardEntryModel> top10, LeaderboardEntryModel currentPlayer)
        {
            if (rowTemplate == null || scrollContent == null) return;

            ClearSpawnedRows();

            int count = (top10 != null) ? Mathf.Min(10, top10.Count) : 0;
            bool localAlreadyShown = false;

            for (int i = 0; i < count; i++)
            {
                var entry = top10[i];
                if (entry.IsCurrentPlayer) localAlreadyShown = true;
                SpawnRow(entry);
            }

            // If no entries exist yet today, show the current player's entry so the board is never blank
            if (count == 0 && currentPlayer != null)
            {
                SpawnRow(currentPlayer);
                localAlreadyShown = true;
            }
            else if (!localAlreadyShown && currentPlayer != null)
            {
                // Clean visual gap + "YOUR RANKING" divider between #10 and the player's own rank!
                SpawnGapDivider("•  •  •   YOUR RANKING   •  •  •");
                SpawnRow(currentPlayer);
            }

            // Force immediate layout rebuild & snap cleanly to Top (#1)
            LayoutRebuilder.ForceRebuildLayoutImmediate(scrollContent);
            if (_scrollRect != null)
            {
                _scrollRect.verticalNormalizedPosition = 1f;
            }

            // Staggered elastic cascade-in animation for each leaderboard row
            if (isActiveAndEnabled && _spawnedRows.Count > 0)
            {
                if (_rowsCascadeRoutine != null) StopCoroutine(_rowsCascadeRoutine);
                _rowsCascadeRoutine = StartCoroutine(CascadeRowsRoutine());
            }
        }

        private IEnumerator PopupEntranceRoutine()
        {
            Vector3 target = _capturedBaseScale ? _basePopupScale : Vector3.one;
            float elapsed = 0f;
            const float dur = 0.28f;
            transform.localScale = target * 0.84f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                transform.localScale = target * Mathf.LerpUnclamped(0.84f, 1f, eased);
                yield return null;
            }
            transform.localScale = target;
            _popupAnimRoutine = null;
        }

        private IEnumerator TimerTickPulseRoutine(RectTransform rt)
        {
            if (rt == null) yield break;
            float elapsed = 0f;
            const float dur = 0.16f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                float s = 1f + Mathf.Sin(t * Mathf.PI) * 0.045f;
                rt.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            rt.localScale = Vector3.one;
            _timerPulseRoutine = null;
        }

        private IEnumerator CascadeRowsRoutine()
        {
            for (int i = 0; i < _spawnedRows.Count; i++)
            {
                if (_spawnedRows[i] != null) _spawnedRows[i].transform.localScale = new Vector3(0.86f, 0.86f, 1f);
            }

            for (int i = 0; i < _spawnedRows.Count; i++)
            {
                var row = _spawnedRows[i];
                if (row == null) continue;
                StartCoroutine(PopSingleRowRoutine(row.transform));
                yield return new WaitForSecondsRealtime(0.055f);
            }

            yield return new WaitForSecondsRealtime(0.24f);
            _rowsCascadeRoutine = null;
        }

        private IEnumerator PopSingleRowRoutine(Transform tr)
        {
            if (tr == null) yield break;
            float elapsed = 0f;
            const float dur = 0.22f;
            while (elapsed < dur && tr != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                const float c1 = 1.70158f;
                const float c3 = c1 + 1f;
                float eased = 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
                tr.localScale = Vector3.one * Mathf.LerpUnclamped(0.86f, 1f, eased);
                yield return null;
            }
            if (tr != null) tr.localScale = Vector3.one;
        }

        private void RenderFallbackPreview()
        {
            var local = new LeaderboardEntryModel(1, "local", "You", 0, 500, isCurrentPlayer: true);
            RenderEntries(new List<LeaderboardEntryModel> { local }, local);
        }

        private void SpawnRow(LeaderboardEntryModel entry)
        {
            var rowGo = Instantiate(rowTemplate.gameObject, scrollContent, false);
            rowGo.name = $"Row_Rank{entry.Rank}_{entry.DisplayName}";
            rowGo.SetActive(true);

            var rowView = rowGo.GetComponent<LeaderboardRowView>();
            if (rowView != null)
            {
                rowView.Bind(entry);
            }
            _spawnedRows.Add(rowGo);
        }

        private void SpawnGapDivider(string label)
        {
            var gapGo = new GameObject("YourRankingGapDivider", typeof(RectTransform), typeof(LayoutElement));
            gapGo.transform.SetParent(scrollContent, false);

            // Match rowTemplate's height scale cleanly so the gap is balanced and crisp
            float rowH = 10f;
            var tplRt = rowTemplate.GetComponent<RectTransform>();
            if (tplRt != null && tplRt.rect.height > 1f) rowH = tplRt.rect.height;

            var rt = gapGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(tplRt != null ? tplRt.rect.width : 100f, rowH * 0.55f);
            var le = gapGo.GetComponent<LayoutElement>();
            le.preferredHeight = rowH * 0.55f;
            le.minHeight = rowH * 0.45f;

            var txtGo = new GameObject("DividerText", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(gapGo.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var tmp = txtGo.GetComponent<TextMeshProUGUI>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/ArchivoBlack-Regular SDF") ?? TMP_Settings.defaultFontAsset;
            if (font != null) tmp.font = font;
            tmp.text = label;
            tmp.fontSize = Mathf.Max(2f, rowH * 0.24f);
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 1.5f;
            tmp.fontSizeMax = Mathf.Max(4f, rowH * 0.30f);
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = new Color(1.0f, 0.86f, 0.38f, 0.92f);
            tmp.raycastTarget = false;

            _spawnedRows.Add(gapGo);
        }

        private void ClearSpawnedRows()
        {
            for (int i = 0; i < _spawnedRows.Count; i++)
            {
                if (_spawnedRows[i] != null) Destroy(_spawnedRows[i]);
            }
            _spawnedRows.Clear();
        }
    }
}

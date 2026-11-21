using System;
using UnityEngine;
using UnityEngine.EventSystems;
using CleverVsSmart.Presentation.UI;

namespace CleverVsSmart.Containers.SecureServices.Leaderboard
{
    /// <summary>
    /// Attach this script directly to the Trophy / Leaderboard Button sprite
    /// in HomeSceen.unity (or any menu scene).
    /// Handles touches, clicks, button juice animations, and opens the Daily Leaderboard Modal.
    /// </summary>
    public class LeaderboardButton : MonoBehaviour, IPointerClickHandler
    {
        private UIButtonJuice _juice;

        private void Reset()
        {
            if (GetComponent<Collider2D>() == null)
            {
                gameObject.AddComponent<BoxCollider2D>();
            }
        }

        private void Awake()
        {
            // Ensure Collider2D exists for 2D raycasting
            if (GetComponent<Collider2D>() == null && GetComponent<SpriteRenderer>() != null)
            {
                gameObject.AddComponent<BoxCollider2D>();
            }

            _juice = GetComponent<UIButtonJuice>();
            if (_juice == null)
            {
                _juice = gameObject.AddComponent<UIButtonJuice>();
            }

            _juice.onClick.RemoveListener(HandleClick);
            _juice.onClick.AddListener(HandleClick);

            EnsureLeaderboardServices();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            HandleClick();
        }

        private void OnMouseDown()
        {
            HandleClick();
        }

        public void HandleClick()
        {
            Debug.Log("<color=#FFD700><b>[LeaderboardButton] Clicked! Opening Daily Leaderboard...</b></color>");

            EnsureLeaderboardServices();

            if (LeaderboardModal.Instance != null)
            {
                LeaderboardModal.Instance.Show();
            }
        }

        private void EnsureLeaderboardServices()
        {
            if (DailyLeaderboardManager.Instance == null)
            {
                var mgrGo = new GameObject("[DailyLeaderboardManager]");
                mgrGo.AddComponent<DailyLeaderboardManager>();
            }

            if (LeaderboardModal.Instance == null)
            {
                var modalGo = new GameObject("[LeaderboardModal]");
                modalGo.AddComponent<LeaderboardModal>();
            }
        }
    }
}

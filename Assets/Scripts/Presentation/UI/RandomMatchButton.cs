using System;
using UnityEngine;
using UnityEngine.EventSystems;
using CleverVsSmart.Networking;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Attach this script directly to the 'JOIN ROOM' sprite under the 'RANDOM MATCH' card
    /// in Online_Sceen.unity.
    /// Handles touches, clicks, and triggers the seamless Hybrid Random Matchmaking with Bot Fallback.
    /// </summary>
    public class RandomMatchButton : MonoBehaviour, IPointerClickHandler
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
            Debug.Log("<color=#00FF88><b>[RandomMatchButton] Clicked! Starting Hybrid Matchmaking...</b></color>");
            
            var onlineMenu = FindFirstObjectByType<OnlineMenuUI>();
            if (onlineMenu != null)
            {
                onlineMenu.OnRandomMatchClicked();
                return;
            }

            if (MatchmakingCoordinator.Instance != null)
            {
                MatchmakingCoordinator.Instance.StartRandomMatchmaking();
            }
            else
            {
                var coordGo = new GameObject("[MatchmakingCoordinator]");
                var coord = coordGo.AddComponent<MatchmakingCoordinator>();
                coord.StartRandomMatchmaking();
            }
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Attach this script to the Book / Rules button sprite in HomeSceen.unity.
    /// (Target: 'Smart vs Clever Game UI Sprite Sheet (1)_9' or wooden container '(1)_3 (4)').
    /// Handles touches, clicks, juice bounce animation, and opens the Game Rules Modal.
    /// </summary>
    public class RulesButton : MonoBehaviour, IPointerClickHandler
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

            EnsureRulesModal();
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
            Debug.Log("<color=#FFD700><b>[RulesButton] Clicked! Opening Game Rules Modal...</b></color>");
            EnsureRulesModal();

            if (GameRulesModal.Instance != null)
            {
                GameRulesModal.Instance.Show();
            }
        }

        private void EnsureRulesModal()
        {
            if (GameRulesModal.Instance == null)
            {
                var go = new GameObject("[GameRulesModal]");
                go.AddComponent<GameRulesModal>();
            }
        }
    }
}

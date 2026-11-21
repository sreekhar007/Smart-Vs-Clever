using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Attach this script to the Settings Gear button in HomeSceen.unity.
    /// (Target: 'Smart vs Clever Game UI Sprite Sheet (1)_6' at position x=8.01, y=4.15).
    /// Handles touches, clicks, juice bounce animation, and opens the Settings & Support Modal.
    /// </summary>
    public class SettingsButton : MonoBehaviour, IPointerClickHandler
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

            EnsureSettingsModal();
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
            Debug.Log("<color=#FFD700><b>[SettingsButton] Clicked! Opening Settings Modal...</b></color>");
            EnsureSettingsModal();

            if (SettingsModal.Instance != null)
            {
                SettingsModal.Instance.Show();
            }
        }

        private void EnsureSettingsModal()
        {
            if (SettingsModal.Instance == null)
            {
                var go = new GameObject("[SettingsModal]");
                go.AddComponent<SettingsModal>();
            }
        }
    }
}

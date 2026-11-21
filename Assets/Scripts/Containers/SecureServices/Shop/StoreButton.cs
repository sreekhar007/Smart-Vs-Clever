using System;
using UnityEngine;
using UnityEngine.EventSystems;
using CleverVsSmart.Presentation.UI;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    /// <summary>
    /// Attach this script directly to the Cart / Store Button sprite in HomeSceen.unity.
    /// Handles touches, clicks, button juice animations, and opens the Coin Shop Modal.
    /// </summary>
    public class StoreButton : MonoBehaviour, IPointerClickHandler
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

            EnsureShopServices();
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
            Debug.Log("<color=#FFD700><b>[StoreButton] Clicked! Opening Coin Shop...</b></color>");

            EnsureShopServices();

            if (CoinShopModal.Instance != null)
            {
                CoinShopModal.Instance.Show();
            }
        }

        private void EnsureShopServices()
        {
            if (FreeAdsManager.Instance == null)
            {
                var faMgrGo = new GameObject("[FreeAdsManager]");
                faMgrGo.AddComponent<FreeAdsManager>();
            }

            if (CoinShopModal.Instance == null)
            {
                var shopGo = new GameObject("[CoinShopModal]");
                shopGo.AddComponent<CoinShopModal>();
            }

            if (FreeAdsModal.Instance == null)
            {
                var faModalGo = new GameObject("[FreeAdsModal]");
                faModalGo.AddComponent<FreeAdsModal>();
            }
        }
    }
}

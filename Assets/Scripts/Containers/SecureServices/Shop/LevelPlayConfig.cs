using System;
using UnityEngine;

namespace CleverVsSmart.Containers.SecureServices.Shop
{
    /// <summary>
    /// Configuration container for Unity LevelPlay (ironSource) Mediation.
    /// Stores App Keys and Ad Unit IDs for Android and iOS.
    /// </summary>
    [CreateAssetMenu(fileName = "LevelPlayConfig", menuName = "CleverVsSmart/LevelPlay Config")]
    public class LevelPlayConfig : ScriptableObject
    {
        [Header("Android Configuration")]
        [Tooltip("Your LevelPlay Android App Key from the Unity Cloud / ironSource Dashboard")]
        public string AndroidAppKey = "1f782d8d5"; // Placeholder / Test Key
        public string AndroidRewardedAdUnitId = "DefaultRewardedVideo";
        public string AndroidInterstitialAdUnitId = "DefaultInterstitial";
        public string AndroidBannerAdUnitId = "DefaultBanner";

        [Header("iOS Configuration")]
        [Tooltip("Your LevelPlay iOS App Key from the Unity Cloud / ironSource Dashboard")]
        public string IosAppKey = "1f782d8d5";
        public string IosRewardedAdUnitId = "DefaultRewardedVideo";
        public string IosInterstitialAdUnitId = "DefaultInterstitial";
        public string IosBannerAdUnitId = "DefaultBanner";

        [Header("General Settings")]
        [Tooltip("Enable test ads during development and testing")]
        public bool EnableTestMode = true;

        [Tooltip("Automatically pause game engine and audio during full-screen ads")]
        public bool PauseGameDuringAd = true;

        public string ActiveAppKey
        {
            get
            {
#if UNITY_ANDROID
                return AndroidAppKey;
#elif UNITY_IOS || UNITY_IPHONE
                return IosAppKey;
#else
                return AndroidAppKey;
#endif
            }
        }

        public string ActiveRewardedAdUnitId
        {
            get
            {
#if UNITY_ANDROID
                return AndroidRewardedAdUnitId;
#elif UNITY_IOS || UNITY_IPHONE
                return IosRewardedAdUnitId;
#else
                return AndroidRewardedAdUnitId;
#endif
            }
        }

        public string ActiveInterstitialAdUnitId
        {
            get
            {
#if UNITY_ANDROID
                return AndroidInterstitialAdUnitId;
#elif UNITY_IOS || UNITY_IPHONE
                return IosInterstitialAdUnitId;
#else
                return AndroidInterstitialAdUnitId;
#endif
            }
        }

        public string ActiveBannerAdUnitId
        {
            get
            {
#if UNITY_ANDROID
                return AndroidBannerAdUnitId;
#elif UNITY_IOS || UNITY_IPHONE
                return IosBannerAdUnitId;
#else
                return AndroidBannerAdUnitId;
#endif
            }
        }
    }
}

using System;
using UnityEngine;

namespace CleverVsSmart.Containers.SecureServices.Audio
{
    /// <summary>
    /// Global Audio Manager handling Music and Sound Effects (SFX) states.
    /// Persists preferences across sessions in PlayerPrefs.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        private const string PrefsKeyMusic = "CVS_MusicEnabled";
        private const string PrefsKeySfx = "CVS_SfxEnabled";

        private bool _isMusicEnabled = true;
        private bool _isSfxEnabled = true;

        public bool IsMusicEnabled => _isMusicEnabled;
        public bool IsSfxEnabled => _isSfxEnabled;

        public event Action<bool> OnMusicStateChanged;
        public event Action<bool> OnSfxStateChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance == null)
            {
                var go = new GameObject("[AudioManager]");
                go.AddComponent<AudioManager>();
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                LoadPreferences();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void LoadPreferences()
        {
            _isMusicEnabled = PlayerPrefs.GetInt(PrefsKeyMusic, 1) == 1;
            _isSfxEnabled = PlayerPrefs.GetInt(PrefsKeySfx, 1) == 1;
            ApplyAudioSettings();
        }

        public void SetMusicEnabled(bool enabled)
        {
            _isMusicEnabled = enabled;
            PlayerPrefs.SetInt(PrefsKeyMusic, enabled ? 1 : 0);
            PlayerPrefs.Save();
            ApplyAudioSettings();
            OnMusicStateChanged?.Invoke(_isMusicEnabled);
            Debug.Log($"[AudioManager] Music is now: {(_isMusicEnabled ? "ON" : "OFF")}");
        }

        public void SetSfxEnabled(bool enabled)
        {
            _isSfxEnabled = enabled;
            PlayerPrefs.SetInt(PrefsKeySfx, enabled ? 1 : 0);
            PlayerPrefs.Save();
            ApplyAudioSettings();
            OnSfxStateChanged?.Invoke(_isSfxEnabled);
            Debug.Log($"[AudioManager] SFX is now: {(_isSfxEnabled ? "ON" : "OFF")}");
        }

        public void ToggleMusic()
        {
            SetMusicEnabled(!_isMusicEnabled);
        }

        public void ToggleSfx()
        {
            SetSfxEnabled(!_isSfxEnabled);
        }

        private void ApplyAudioSettings()
        {
            // If both are off, mute AudioListener completely
            // When separate audio sources exist, they check IsMusicEnabled / IsSfxEnabled
            if (!_isMusicEnabled && !_isSfxEnabled)
            {
                AudioListener.volume = 0f;
            }
            else
            {
                AudioListener.volume = 1f;
            }
        }
    }
}

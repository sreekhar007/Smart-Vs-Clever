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

        private AudioSource _bgmSource;
        private AudioSource _sfxSource;
        private AudioSource _rewardSfxSource;
        private AudioSource _emoteSfxSource;
        private AudioSource _animSfxSource;
        private AudioClip _defaultButtonClickClip;
        private AudioClip _rotationClip;
        private AudioClip _coinClip;
        private AudioClip _diamondClip;
        private AudioClip _skullClip;
        private AudioClip _multiplierClip;
        private AudioClip _emoteClip;
        private AudioClip _animationClip;
        private AudioClip _freezeTileClip;
        private float _buttonClickStartTime = 0f;
        private float _rotationStartTime = 0f;
        private float _coinStartTime = 0f;
        private float _diamondStartTime = 0f;
        private float _skullStartTime = 0f;
        private float _multiplierStartTime = 0f;
        private float _emoteStartTime = 0f;
        private float _animationStartTime = 0f;
        private float _freezeTileStartTime = 0f;
        private float _musicVolume = 0.80f;
        private float _sfxVolume = 0.85f;
        private float _rotationVolume = 0.90f;
        private float _coinVolume = 0.95f;
        private float _diamondVolume = 1.0f;
        private float _skullVolume = 0.95f;
        private float _multiplierVolume = 1.0f;
        private float _emoteVolume = 0.95f;
        private float _animationVolume = 0.90f;
        private float _freezeTileVolume = 0.95f;
        private float _lastAnimSfxPlayTime = -10f;
        private const float ButtonClickPitch = 1.40f; // Crisp, snappy UI click speed
        private const float RotationPitchClockwise = 1.25f;
        private const float RotationPitchCounterClockwise = 1.15f;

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
                SetupBackgroundMusicSource();
                LoadPreferences();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void SetupBackgroundMusicSource()
        {
            _bgmSource = gameObject.GetComponent<AudioSource>();
            if (_bgmSource == null)
            {
                _bgmSource = gameObject.AddComponent<AudioSource>();
            }
            _bgmSource.playOnAwake = false;
            _bgmSource.loop = true;
            _bgmSource.spatialBlend = 0f; // Pure 2D background music
            _bgmSource.ignoreListenerPause = false;

            var config = Resources.Load<AudioLibraryConfig>("AudioLibraryConfig");
            if (config != null)
            {
                if (config.backgroundMusic != null)
                {
                    _bgmSource.clip = config.backgroundMusic;
                    _musicVolume = Mathf.Clamp01(config.musicVolume);
                    _bgmSource.volume = _musicVolume;
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded BGM '{config.backgroundMusic.name}' (Looping).</color>");
                }

                if (config.buttonClickSfx != null)
                {
                    _defaultButtonClickClip = config.buttonClickSfx;
                    _defaultButtonClickClip.LoadAudioData(); // Pre-warm into RAM for 0ms tap latency
                    _buttonClickStartTime = ComputeTrimmedStartTime(_defaultButtonClickClip);
                    _sfxVolume = Mathf.Clamp01(config.sfxVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Button SFX '{config.buttonClickSfx.name}' (trimStart={_buttonClickStartTime:F3}s, pitch={ButtonClickPitch}x).</color>");
                }

                if (config.rotationSfx != null)
                {
                    _rotationClip = config.rotationSfx;
                    _rotationClip.LoadAudioData();
                    _rotationStartTime = ComputeTrimmedStartTime(_rotationClip);
                    _rotationVolume = Mathf.Clamp01(config.rotationVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Rotation SFX '{config.rotationSfx.name}' (trimStart={_rotationStartTime:F3}s).</color>");
                }

                if (config.coinSfx != null)
                {
                    _coinClip = config.coinSfx;
                    _coinClip.LoadAudioData();
                    _coinStartTime = ComputeTrimmedStartTime(_coinClip);
                    _coinVolume = Mathf.Clamp01(config.coinVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Coin SFX '{config.coinSfx.name}' (trimStart={_coinStartTime:F3}s).</color>");
                }

                if (config.diamondSfx != null)
                {
                    _diamondClip = config.diamondSfx;
                    _diamondClip.LoadAudioData();
                    _diamondStartTime = ComputeTrimmedStartTime(_diamondClip);
                    _diamondVolume = Mathf.Clamp01(config.diamondVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Diamond SFX '{config.diamondSfx.name}' (trimStart={_diamondStartTime:F3}s).</color>");
                }

                if (config.skullSfx != null)
                {
                    _skullClip = config.skullSfx;
                    _skullClip.LoadAudioData();
                    _skullStartTime = ComputeTrimmedStartTime(_skullClip);
                    _skullVolume = Mathf.Clamp01(config.skullVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Skull SFX '{config.skullSfx.name}' (trimStart={_skullStartTime:F3}s).</color>");
                }

                if (config.multiplierSfx != null)
                {
                    _multiplierClip = config.multiplierSfx;
                    _multiplierClip.LoadAudioData();
                    _multiplierStartTime = ComputeTrimmedStartTime(_multiplierClip);
                    _multiplierVolume = Mathf.Clamp01(config.multiplierVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Multiplier SFX '{config.multiplierSfx.name}' (trimStart={_multiplierStartTime:F3}s).</color>");
                }

                if (config.emoteSfx != null)
                {
                    _emoteClip = config.emoteSfx;
                    _emoteClip.LoadAudioData();
                    _emoteStartTime = ComputeTrimmedStartTime(_emoteClip);
                    _emoteVolume = Mathf.Clamp01(config.emoteVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Emote SFX '{config.emoteSfx.name}' (trimStart={_emoteStartTime:F3}s).</color>");
                }

                if (config.animationSfx != null)
                {
                    _animationClip = config.animationSfx;
                    _animationClip.LoadAudioData();
                    _animationStartTime = ComputeTrimmedStartTime(_animationClip);
                    _animationVolume = Mathf.Clamp01(config.animationVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Animation SFX '{config.animationSfx.name}' (trimStart={_animationStartTime:F3}s).</color>");
                }

                if (config.freezeTileSfx != null)
                {
                    _freezeTileClip = config.freezeTileSfx;
                    _freezeTileClip.LoadAudioData();
                    _freezeTileStartTime = ComputeTrimmedStartTime(_freezeTileClip);
                    _freezeTileVolume = Mathf.Clamp01(config.freezeTileVolume);
                    Debug.Log($"<color=#33FF99>[AudioManager] Loaded Freeze Tile SFX '{config.freezeTileSfx.name}' (trimStart={_freezeTileStartTime:F3}s).</color>");
                }
            }
            else
            {
                // Optional fallback if an AudioClip is placed directly in Resources
                var fallbackClip = Resources.Load<AudioClip>("Game_Background");
                if (fallbackClip != null)
                {
                    _bgmSource.clip = fallbackClip;
                    _bgmSource.volume = _musicVolume;
                }
            }

            // Dedicated 2D SFX AudioSource (controlled strictly by IsSfxEnabled / Settings SOUND SFX toggle)
            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.playOnAwake = false;
            _sfxSource.loop = false;
            _sfxSource.spatialBlend = 0f;
            _sfxSource.volume = _sfxVolume;
            _sfxSource.pitch = ButtonClickPitch;

            // Dedicated Reward SFX AudioSource so coin/diamond/skull/2x chimes never cut off or get pitch-shifted by tile rotations
            _rewardSfxSource = gameObject.AddComponent<AudioSource>();
            _rewardSfxSource.playOnAwake = false;
            _rewardSfxSource.loop = false;
            _rewardSfxSource.spatialBlend = 0f;
            _rewardSfxSource.volume = _coinVolume;
            _rewardSfxSource.pitch = 1.0f;

            // Dedicated Emote SFX AudioSource so emotes play cleanly without interrupting rotations or reward chimes
            _emoteSfxSource = gameObject.AddComponent<AudioSource>();
            _emoteSfxSource.playOnAwake = false;
            _emoteSfxSource.loop = false;
            _emoteSfxSource.spatialBlend = 0f;
            _emoteSfxSource.volume = _emoteVolume;
            _emoteSfxSource.pitch = 1.0f;

            // Dedicated HUD Animation SFX AudioSource so top-bar tracker bursts never interrupt reward chimes or button clicks
            _animSfxSource = gameObject.AddComponent<AudioSource>();
            _animSfxSource.playOnAwake = false;
            _animSfxSource.loop = false;
            _animSfxSource.spatialBlend = 0f;
            _animSfxSource.volume = _animationVolume;
            _animSfxSource.pitch = 1.0f;
        }

        /// <summary>
        /// Scans the PCM waveform to skip any leading silence in the button sound clip
        /// so the audio transient hits on frame 0 with zero perceived lag!
        /// </summary>
        private static float ComputeTrimmedStartTime(AudioClip clip)
        {
            if (clip == null || clip.samples <= 0 || clip.frequency <= 0) return 0f;
            try
            {
                int channels = Mathf.Max(1, clip.channels);
                int maxScanSamples = Mathf.Min(clip.samples, clip.frequency); // Scan up to first 1.0s
                float[] data = new float[maxScanSamples * channels];
                if (!clip.GetData(data, 0)) return 0f;

                const float threshold = 0.015f;
                for (int i = 0; i < data.Length; i += channels)
                {
                    if (Mathf.Abs(data[i]) >= threshold)
                    {
                        float sec = (float)(i / channels) / clip.frequency;
                        return Mathf.Max(0f, sec - 0.005f); // 5ms lead-in for clean attack
                    }
                }
            }
            catch
            {
                // Compressed/streaming clip fallback
            }
            return 0f;
        }

        public void PlayButtonClick(AudioClip overrideClip = null)
        {
            if (!_isSfxEnabled) return;
            AudioClip clip = overrideClip != null ? overrideClip : _defaultButtonClickClip;
            if (clip == null || _sfxSource == null) return;

            _sfxSource.Stop();
            _sfxSource.clip = clip;
            _sfxSource.volume = _sfxVolume;
            _sfxSource.pitch = ButtonClickPitch;
            float startSec = (clip == _defaultButtonClickClip) ? _buttonClickStartTime : ComputeTrimmedStartTime(clip);
            _sfxSource.time = Mathf.Clamp(startSec, 0f, Mathf.Max(0f, clip.length - 0.02f));
            _sfxSource.Play();
        }

        public void PlayRotationSfx(bool clockwise)
        {
            if (!_isSfxEnabled || _rotationClip == null || _sfxSource == null) return;

            _sfxSource.Stop();
            _sfxSource.clip = _rotationClip;
            _sfxSource.volume = _rotationVolume;
            _sfxSource.pitch = clockwise ? RotationPitchClockwise : RotationPitchCounterClockwise;
            _sfxSource.time = Mathf.Clamp(_rotationStartTime, 0f, Mathf.Max(0f, _rotationClip.length - 0.02f));
            _sfxSource.Play();
        }

        public void PlayCoinSfx()
        {
            if (!_isSfxEnabled || _coinClip == null || _rewardSfxSource == null) return;

            _rewardSfxSource.Stop();
            _rewardSfxSource.clip = _coinClip;
            _rewardSfxSource.volume = _coinVolume;
            _rewardSfxSource.pitch = 1.0f;
            _rewardSfxSource.time = Mathf.Clamp(_coinStartTime, 0f, Mathf.Max(0f, _coinClip.length - 0.02f));
            _rewardSfxSource.Play();
        }

        public void PlayEmoteSfx()
        {
            if (!_isSfxEnabled || _emoteClip == null || _emoteSfxSource == null) return;

            _emoteSfxSource.Stop();
            _emoteSfxSource.clip = _emoteClip;
            _emoteSfxSource.volume = _emoteVolume;
            _emoteSfxSource.pitch = 1.0f;
            _emoteSfxSource.time = Mathf.Clamp(_emoteStartTime, 0f, Mathf.Max(0f, _emoteClip.length - 0.02f));
            _emoteSfxSource.Play();
        }

        public void PlayDiamondSfx()
        {
            if (!_isSfxEnabled || _diamondClip == null || _rewardSfxSource == null) return;

            _rewardSfxSource.Stop();
            _rewardSfxSource.clip = _diamondClip;
            _rewardSfxSource.volume = _diamondVolume;
            _rewardSfxSource.pitch = 1.0f;
            _rewardSfxSource.time = Mathf.Clamp(_diamondStartTime, 0f, Mathf.Max(0f, _diamondClip.length - 0.02f));
            _rewardSfxSource.Play();
        }

        public void PlaySkullSfx()
        {
            if (!_isSfxEnabled || _skullClip == null || _rewardSfxSource == null) return;

            _rewardSfxSource.Stop();
            _rewardSfxSource.clip = _skullClip;
            _rewardSfxSource.volume = _skullVolume;
            _rewardSfxSource.pitch = 1.0f;
            _rewardSfxSource.time = Mathf.Clamp(_skullStartTime, 0f, Mathf.Max(0f, _skullClip.length - 0.02f));
            _rewardSfxSource.Play();
        }

        public void PlayMultiplierSfx()
        {
            if (!_isSfxEnabled || _multiplierClip == null || _rewardSfxSource == null) return;

            _rewardSfxSource.Stop();
            _rewardSfxSource.clip = _multiplierClip;
            _rewardSfxSource.volume = _multiplierVolume;
            _rewardSfxSource.pitch = 1.0f;
            _rewardSfxSource.time = Mathf.Clamp(_multiplierStartTime, 0f, Mathf.Max(0f, _multiplierClip.length - 0.02f));
            _rewardSfxSource.Play();
        }

        public void PlayAnimationSfx()
        {
            if (!_isSfxEnabled || _animationClip == null || _animSfxSource == null) return;
            // Prevent audio stutter/clipping when multiple top-bar trackers impact on the exact same frame
            if ((Time.unscaledTime - _lastAnimSfxPlayTime) < 0.18f) return;
            _lastAnimSfxPlayTime = Time.unscaledTime;

            _animSfxSource.Stop();
            _animSfxSource.clip = _animationClip;
            _animSfxSource.volume = _animationVolume;
            _animSfxSource.pitch = 1.0f;
            _animSfxSource.time = Mathf.Clamp(_animationStartTime, 0f, Mathf.Max(0f, _animationClip.length - 0.02f));
            _animSfxSource.Play();
        }

        public void PlayFreezeTileSfx()
        {
            if (!_isSfxEnabled || _freezeTileClip == null || _sfxSource == null) return;

            _sfxSource.Stop();
            _sfxSource.clip = _freezeTileClip;
            _sfxSource.volume = _freezeTileVolume;
            _sfxSource.pitch = 1.0f;
            _sfxSource.time = Mathf.Clamp(_freezeTileStartTime, 0f, Mathf.Max(0f, _freezeTileClip.length - 0.02f));
            _sfxSource.Play();
        }

        public void PlaySfx(AudioClip clip, float volumeScale = 1f)
        {
            if (!_isSfxEnabled || clip == null || _sfxSource == null) return;
            _sfxSource.PlayOneShot(clip, Mathf.Clamp01(_sfxVolume * volumeScale));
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
            if (!_isMusicEnabled && !_isSfxEnabled)
            {
                AudioListener.volume = 0f;
            }
            else
            {
                AudioListener.volume = 1f;
            }

            if (_bgmSource != null)
            {
                _bgmSource.volume = _musicVolume;
                _bgmSource.mute = !_isMusicEnabled;

                if (_isMusicEnabled)
                {
                    if (_bgmSource.clip != null && !_bgmSource.isPlaying)
                    {
                        _bgmSource.Play();
                    }
                }
                else
                {
                    if (_bgmSource.isPlaying)
                    {
                        _bgmSource.Pause();
                    }
                }
            }
        }
    }
}

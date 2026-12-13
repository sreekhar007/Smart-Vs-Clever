using UnityEngine;

namespace CleverVsSmart.Containers.SecureServices.Audio
{
    /// <summary>
    /// Stores the game's Background Music AudioClip so AudioManager can load it at runtime
    /// on Android/iOS builds from Resources/AudioLibraryConfig.asset.
    /// Auto-populated by Editor/AudioAutoLinker.cs from Assets/GameSounds/.
    /// </summary>
    [CreateAssetMenu(fileName = "AudioLibraryConfig", menuName = "CleverVsSmart/Audio Library Config")]
    public class AudioLibraryConfig : ScriptableObject
    {
        [Header("Background Music (Auto-linked from Assets/GameSounds/)")]
        public AudioClip backgroundMusic;
        [Range(0f, 1f)]
        public float musicVolume = 0.80f;

        [Header("Button Click SFX (Auto-linked from Assets/GameSounds/)")]
        public AudioClip buttonClickSfx;
        [Range(0f, 1f)]
        public float sfxVolume = 0.85f;

        [Header("Tile Rotation SFX (Auto-linked from Assets/GameSounds/)")]
        public AudioClip rotationSfx;
        [Range(0f, 1f)]
        public float rotationVolume = 0.90f;

        [Header("Coin Pickup SFX (Auto-linked from Assets/GameSounds/)")]
        public AudioClip coinSfx;
        [Range(0f, 1f)]
        public float coinVolume = 0.95f;

        [Header("Diamond Pickup SFX (Auto-linked from Assets/GameSounds/)")]
        public AudioClip diamondSfx;
        [Range(0f, 1f)]
        public float diamondVolume = 1.0f;

        [Header("Skull Trap SFX (Auto-linked from Assets/GameSounds/)")]
        public AudioClip skullSfx;
        [Range(0f, 1f)]
        public float skullVolume = 0.95f;

        [Header("2x Multiplier / Star SFX (Auto-linked from Assets/GameSounds/)")]
        public AudioClip multiplierSfx;
        [Range(0f, 1f)]
        public float multiplierVolume = 1.0f;

        [Header("Emote Notification SFX (Auto-linked from Assets/GameSounds/)")]
        public AudioClip emoteSfx;
        [Range(0f, 1f)]
        public float emoteVolume = 0.95f;

        [Header("Top HUD / UI Animation SFX (Auto-linked from Assets/GameSounds/animationSounds)")]
        public AudioClip animationSfx;
        [Range(0f, 1f)]
        public float animationVolume = 0.90f;

        [Header("Frozen / Locked Tile SFX (Auto-linked from Assets/GameSounds/freezetile)")]
        public AudioClip freezeTileSfx;
        [Range(0f, 1f)]
        public float freezeTileVolume = 0.95f;
    }
}

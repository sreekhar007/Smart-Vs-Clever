#if UNITY_EDITOR
using System.IO;
using CleverVsSmart.Containers.SecureServices.Audio;
using UnityEditor;
using UnityEngine;

namespace CleverVsSmart.Editor
{
    /// <summary>
    /// Automatically finds the background music clip inside Assets/GameSounds/
    /// and links it into Assets/Resources/AudioLibraryConfig.asset so AudioManager
    /// loops it seamlessly on game launch (both in Editor and Android builds).
    /// </summary>
    [InitializeOnLoad]
    public static class AudioAutoLinker
    {
        private const string ResourcesDir = "Assets/Resources";
        private const string AssetPath = "Assets/Resources/AudioLibraryConfig.asset";

        static AudioAutoLinker()
        {
            EditorApplication.delayCall += AutoLinkIfNeeded;
        }

        [MenuItem("Tools/CleverVsSmart/Auto-Link Background Music")]
        public static void AutoLinkBackgroundMusicMenu()
        {
            LinkNow(forceLog: true);
        }

        private static void AutoLinkIfNeeded()
        {
            LinkNow(forceLog: false);
        }

        private static void LinkNow(bool forceLog)
        {
            if (!AssetDatabase.IsValidFolder("Assets/GameSounds")) return;

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/GameSounds" });
            if (guids == null || guids.Length == 0) return;

            AudioClip chosenBgm = null;
            AudioClip chosenButtonSfx = null;
            AudioClip chosenRotationSfx = null;
            AudioClip chosenCoinSfx = null;
            AudioClip chosenDiamondSfx = null;
            AudioClip chosenSkullSfx = null;
            AudioClip chosenMultiplierSfx = null;
            AudioClip chosenEmoteSfx = null;
            AudioClip chosenAnimationSfx = null;
            AudioClip chosenFreezeTileSfx = null;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null) continue;
                string lower = clip.name.ToLowerInvariant();
                if (lower.Contains("bonous") || lower.Contains("bonus") || lower.Contains("extramove"))
                {
                    continue; // Unused clip — do not link as BGM or multiplier
                }
                else if (lower.Contains("freeze") || lower.Contains("ice"))
                {
                    if (chosenFreezeTileSfx == null) chosenFreezeTileSfx = clip;
                }
                else if (lower.Contains("anim"))
                {
                    if (chosenAnimationSfx == null) chosenAnimationSfx = clip;
                }
                else if (lower.Contains("emote"))
                {
                    if (chosenEmoteSfx == null) chosenEmoteSfx = clip;
                }
                else if (lower.Contains("multipl") || lower.Contains("star") || lower.Contains("2x"))
                {
                    if (chosenMultiplierSfx == null) chosenMultiplierSfx = clip;
                }
                else if (lower.Contains("skull") || lower.Contains("trap"))
                {
                    if (chosenSkullSfx == null) chosenSkullSfx = clip;
                }
                else if (lower.Contains("diamond") || lower.Contains("gem"))
                {
                    if (chosenDiamondSfx == null) chosenDiamondSfx = clip;
                }
                else if (lower.Contains("coin"))
                {
                    if (chosenCoinSfx == null) chosenCoinSfx = clip;
                }
                else if (lower.Contains("rotat") || lower.Contains("spin") || lower.Contains("turn"))
                {
                    if (chosenRotationSfx == null) chosenRotationSfx = clip;
                }
                else if (lower.Contains("button") || lower.Contains("click") || lower.Contains("sfx") || lower.Contains("tap"))
                {
                    if (chosenButtonSfx == null) chosenButtonSfx = clip;
                }
                else if (lower.Contains("backgr") || lower.Contains("bgm") || lower.Contains("music"))
                {
                    if (chosenBgm == null) chosenBgm = clip;
                }
                else if (chosenBgm == null)
                {
                    chosenBgm = clip;
                }
            }

            if (chosenBgm == null && chosenButtonSfx == null && chosenRotationSfx == null && chosenCoinSfx == null && chosenDiamondSfx == null && chosenSkullSfx == null && chosenMultiplierSfx == null && chosenEmoteSfx == null && chosenAnimationSfx == null && chosenFreezeTileSfx == null) return;

            if (!AssetDatabase.IsValidFolder(ResourcesDir))
            {
                Directory.CreateDirectory(Path.Combine(Application.dataPath, "Resources"));
                AssetDatabase.Refresh();
            }

            var config = AssetDatabase.LoadAssetAtPath<AudioLibraryConfig>(AssetPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<AudioLibraryConfig>();
                config.backgroundMusic = chosenBgm;
                config.musicVolume = 0.80f;
                config.buttonClickSfx = chosenButtonSfx;
                config.sfxVolume = 0.85f;
                config.rotationSfx = chosenRotationSfx;
                config.rotationVolume = 0.90f;
                config.coinSfx = chosenCoinSfx;
                config.coinVolume = 0.95f;
                config.diamondSfx = chosenDiamondSfx;
                config.diamondVolume = 1.0f;
                config.skullSfx = chosenSkullSfx;
                config.skullVolume = 0.95f;
                config.multiplierSfx = chosenMultiplierSfx;
                config.multiplierVolume = 1.0f;
                config.emoteSfx = chosenEmoteSfx;
                config.emoteVolume = 0.95f;
                config.animationSfx = chosenAnimationSfx;
                config.animationVolume = 0.90f;
                config.freezeTileSfx = chosenFreezeTileSfx;
                config.freezeTileVolume = 0.95f;
                AssetDatabase.CreateAsset(config, AssetPath);
                AssetDatabase.SaveAssets();
                Debug.Log($"<color=#33FF99>[AudioAutoLinker] Created {AssetPath} (FreezeSFX='{chosenFreezeTileSfx?.name}', AnimationSFX='{chosenAnimationSfx?.name}')!</color>");
            }
            else if (config.backgroundMusic != chosenBgm || config.buttonClickSfx != chosenButtonSfx || config.rotationSfx != chosenRotationSfx || config.coinSfx != chosenCoinSfx || config.diamondSfx != chosenDiamondSfx || config.skullSfx != chosenSkullSfx || config.multiplierSfx != chosenMultiplierSfx || config.emoteSfx != chosenEmoteSfx || config.animationSfx != chosenAnimationSfx || config.freezeTileSfx != chosenFreezeTileSfx)
            {
                if (chosenBgm != null) config.backgroundMusic = chosenBgm;
                if (chosenButtonSfx != null) config.buttonClickSfx = chosenButtonSfx;
                if (chosenRotationSfx != null) config.rotationSfx = chosenRotationSfx;
                if (chosenCoinSfx != null) config.coinSfx = chosenCoinSfx;
                if (chosenDiamondSfx != null) config.diamondSfx = chosenDiamondSfx;
                if (chosenSkullSfx != null) config.skullSfx = chosenSkullSfx;
                if (chosenMultiplierSfx != null) config.multiplierSfx = chosenMultiplierSfx;
                if (chosenEmoteSfx != null) config.emoteSfx = chosenEmoteSfx;
                if (chosenAnimationSfx != null) config.animationSfx = chosenAnimationSfx;
                if (chosenFreezeTileSfx != null) config.freezeTileSfx = chosenFreezeTileSfx;
                EditorUtility.SetDirty(config);
                AssetDatabase.SaveAssets();
                Debug.Log($"<color=#33FF99>[AudioAutoLinker] Updated {AssetPath} (FreezeSFX='{config.freezeTileSfx?.name}', AnimationSFX='{config.animationSfx?.name}')!</color>");
            }
            else if (forceLog)
            {
                Debug.Log($"[AudioAutoLinker] Already linked (BGM='{config.backgroundMusic?.name}', ButtonSFX='{config.buttonClickSfx?.name}', RotationSFX='{config.rotationSfx?.name}', CoinSFX='{config.coinSfx?.name}', DiamondSFX='{config.diamondSfx?.name}', SkullSFX='{config.skullSfx?.name}', MultiplierSFX='{config.multiplierSfx?.name}').");
            }
        }
    }
}
#endif

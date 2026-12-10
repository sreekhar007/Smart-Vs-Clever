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

            if (chosenBgm == null && chosenButtonSfx == null && chosenRotationSfx == null && chosenCoinSfx == null && chosenDiamondSfx == null && chosenSkullSfx == null && chosenMultiplierSfx == null && chosenEmoteSfx == null) return;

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
                config.musicVolume = 0.45f;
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
                AssetDatabase.CreateAsset(config, AssetPath);
                AssetDatabase.SaveAssets();
                Debug.Log($"<color=#33FF99>[AudioAutoLinker] Created {AssetPath} (BGM='{chosenBgm?.name}', ButtonSFX='{chosenButtonSfx?.name}', RotationSFX='{chosenRotationSfx?.name}', CoinSFX='{chosenCoinSfx?.name}', DiamondSFX='{chosenDiamondSfx?.name}', SkullSFX='{chosenSkullSfx?.name}', MultiplierSFX='{chosenMultiplierSfx?.name}', EmoteSFX='{chosenEmoteSfx?.name}')!</color>");
            }
            else if (config.backgroundMusic != chosenBgm || config.buttonClickSfx != chosenButtonSfx || config.rotationSfx != chosenRotationSfx || config.coinSfx != chosenCoinSfx || config.diamondSfx != chosenDiamondSfx || config.skullSfx != chosenSkullSfx || config.multiplierSfx != chosenMultiplierSfx || config.emoteSfx != chosenEmoteSfx)
            {
                if (chosenBgm != null) config.backgroundMusic = chosenBgm;
                if (chosenButtonSfx != null) config.buttonClickSfx = chosenButtonSfx;
                if (chosenRotationSfx != null) config.rotationSfx = chosenRotationSfx;
                if (chosenCoinSfx != null) config.coinSfx = chosenCoinSfx;
                if (chosenDiamondSfx != null) config.diamondSfx = chosenDiamondSfx;
                if (chosenSkullSfx != null) config.skullSfx = chosenSkullSfx;
                if (chosenMultiplierSfx != null) config.multiplierSfx = chosenMultiplierSfx;
                if (chosenEmoteSfx != null) config.emoteSfx = chosenEmoteSfx;
                EditorUtility.SetDirty(config);
                AssetDatabase.SaveAssets();
                Debug.Log($"<color=#33FF99>[AudioAutoLinker] Updated {AssetPath} (BGM='{config.backgroundMusic?.name}', ButtonSFX='{config.buttonClickSfx?.name}', RotationSFX='{config.rotationSfx?.name}', CoinSFX='{config.coinSfx?.name}', DiamondSFX='{config.diamondSfx?.name}', SkullSFX='{config.skullSfx?.name}', MultiplierSFX='{config.multiplierSfx?.name}', EmoteSFX='{config.emoteSfx?.name}')!</color>");
            }
            else if (forceLog)
            {
                Debug.Log($"[AudioAutoLinker] Already linked (BGM='{config.backgroundMusic?.name}', ButtonSFX='{config.buttonClickSfx?.name}', RotationSFX='{config.rotationSfx?.name}', CoinSFX='{config.coinSfx?.name}', DiamondSFX='{config.diamondSfx?.name}', SkullSFX='{config.skullSfx?.name}', MultiplierSFX='{config.multiplierSfx?.name}').");
            }
        }
    }
}
#endif

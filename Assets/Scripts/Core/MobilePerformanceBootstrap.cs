using UnityEngine;
using UnityEngine.SceneManagement;

namespace CleverVsSmart.Core
{
    /// <summary>
    /// Global Mobile Performance, Battery & Memory Optimizer.
    /// 1. Caps Android framerate at a silky 60 FPS (prevents 120Hz/144Hz thermal throttling & 2x battery drain).
    /// 2. Frees unused textures & audio assets cleanly on scene transitions so RAM stays flat over long sessions.
    /// 3. Keeps screen awake ONLY during active matches and restores system sleep on menus.
    /// </summary>
    public static class MobilePerformanceBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;

            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            bool isMatchScene = scene.name == "MainGameesceeen" || scene.name == "MainGameScene";
            Screen.sleepTimeout = isMatchScene ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;

            // Async non-blocking asset cleanup on scene transitions keeps Android RAM flat & low
            Resources.UnloadUnusedAssets();
        }
    }
}

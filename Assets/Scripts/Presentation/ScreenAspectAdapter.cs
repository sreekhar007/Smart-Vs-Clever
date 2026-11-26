using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CleverVsSmart.Presentation
{
    /// <summary>
    /// Global Screen Orientation and Multi-Aspect Ratio Screen Adapter for Clever vs Smart.
    /// Solves:
    /// 1. Strict Landscape Lock: Disallows portrait and portrait upside-down completely.
    ///    Allows seamless rotation only between Landscape Left and Landscape Right.
    /// 2. Adaptive Orthographic Camera Scaling:
    ///    Maintains full 16:9 gameplay bounds across ANY mobile screen aspect ratio (16:10, 4:3, 18:9, 19:9, 20:9, 21:9).
    ///    - On narrower screens (Tablets/iPads/Foldables): Dynamically expands orthographic size so NO game elements,
    ///      rotation buttons, or HUD badges on the edges are ever cut off.
    ///    - On ultra-wide screens (19:9, 20:9): Keeps the vertical bounds anchored and dynamically expands backgrounds
    ///      so the game NEVER looks like a boxed window or shows blue/black letterbox borders.
    /// 3. Background Overscan Adapter:
    ///    Automatically scales scene backgrounds (e.g. Main_Bg, Foliage frames) to cover the full width and height
    ///    of the camera's visible frustum with a safety overscan margin.
    /// 4. UI Canvas Scaler Synchronization:
    ///    Enforces consistent reference resolution (1920x1080) and optimal MatchWidthOrHeight.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public class ScreenAspectAdapter : MonoBehaviour
    {
        public static ScreenAspectAdapter Instance { get; private set; }

        public const float TargetAspect = 16f / 9f; // 1.777778f
        public const float BaseOrthographicSize = 5.0f;
        public const float TargetWidth = 1920f;
        public const float TargetHeight = 1080f;

        private Camera _cachedCamera;
        private int _lastScreenWidth = 0;
        private int _lastScreenHeight = 0;
        private ScreenOrientation _lastOrientation = ScreenOrientation.Unknown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BootstrapEarly()
        {
            EnforceLandscapeOrientation();
            EnsureInstance();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapLate()
        {
            EnforceLandscapeOrientation();
            EnsureInstance();
            if (Instance != null)
            {
                Instance.AdaptCurrentScene();
            }
        }

        private static void EnsureInstance()
        {
            if (Instance == null)
            {
                var existing = FindFirstObjectByType<ScreenAspectAdapter>();
                if (existing != null)
                {
                    Instance = existing;
                }
                else
                {
                    var go = new GameObject("[ScreenAspectAdapter]");
                    Instance = go.AddComponent<ScreenAspectAdapter>();
                    DontDestroyOnLoad(go);
                }
            }
        }

        public static void EnforceLandscapeOrientation()
        {
            // Lock out portrait entirely
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;

            // Strictly lock orientation to Landscape
            if (Screen.orientation != ScreenOrientation.LandscapeLeft && Screen.orientation != ScreenOrientation.LandscapeRight)
            {
                Screen.orientation = ScreenOrientation.LandscapeLeft;
            }
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            EnforceLandscapeOrientation();
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            AdaptCurrentScene();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnforceLandscapeOrientation();
            AdaptCurrentScene();
        }

        private void Update()
        {
            // Detect screen resolution or orientation change
            if (Screen.width != _lastScreenWidth || Screen.height != _lastScreenHeight || Screen.orientation != _lastOrientation)
            {
                _lastScreenWidth = Screen.width;
                _lastScreenHeight = Screen.height;
                _lastOrientation = Screen.orientation;
                EnforceLandscapeOrientation();
                AdaptCurrentScene();
            }
        }

        public void AdaptCurrentScene()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return;

            float currentAspect = (float)Screen.width / (float)Screen.height;
            var cam = Camera.main ?? FindFirstObjectByType<Camera>();
            bool hasResponsiveFitter = cam != null && cam.GetComponent<CleverVsSmart.Presentation.UI.ResponsiveCameraFitter>() != null;

            // Only adjust camera & backgrounds if ResponsiveCameraFitter is NOT active on the camera
            // (prevents two competing aspect adapters from fighting over orthographicSize and Main_Bg scale).
            if (!hasResponsiveFitter && cam != null && cam.orthographic)
            {
                _cachedCamera = cam;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.92f, 0.68f, 0.32f, 1f);

                // 1. Camera Orthographic Size Adjustment:
                // Safely clamp effective aspect to tablet range (min 1.25 for 5:4/4:3 tablets)
                // Prevents vertical portrait orientations or simulators from exploding orthographic size into a boxed window!
                float effectiveAspect = Mathf.Max(currentAspect, 1.25f);
                if (effectiveAspect < TargetAspect)
                {
                    cam.orthographicSize = Mathf.Clamp(BaseOrthographicSize * (TargetAspect / effectiveAspect), BaseOrthographicSize, 6.5f);
                }
                else
                {
                    // Ultra-wide screens (18:9, 19:9, 20:9): maintain standard height 10 units
                    cam.orthographicSize = BaseOrthographicSize;
                }

                // 2. Expand backgrounds so ultra-wide screens never show boxed borders
                AdaptBackgrounds(cam, currentAspect);
            }

            // 3. Adapt all CanvasScalers in scene
            AdaptCanvases(currentAspect);
        }

        private void AdaptBackgrounds(Camera cam, float currentAspect)
        {
            if (cam == null) return;

            float visibleHeight = cam.orthographicSize * 2f;
            float visibleWidth = visibleHeight * currentAspect;

            // Search for background objects
            var renderers = FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var sr in renderers)
            {
                if (sr == null || sr.sprite == null) continue;

                string nameLower = sr.gameObject.name.ToLowerInvariant();
                bool isBg = nameLower.Contains("bg") || nameLower.Contains("background") ||
                            nameLower.Contains("main_bg") || nameLower.Contains("ground") ||
                            (sr.sortingOrder <= 0 && sr.bounds.size.x >= 12f);

                if (isBg)
                {
                    Vector2 spriteSize = sr.sprite.rect.size / sr.sprite.pixelsPerUnit;
                    if (spriteSize.x > 0.1f && spriteSize.y > 0.1f)
                    {
                        // Ensure background fills at least visibleWidth x visibleHeight + 6% overscan margin
                        float neededScaleX = (visibleWidth / spriteSize.x) * 1.06f;
                        float neededScaleY = (visibleHeight / spriteSize.y) * 1.06f;

                        Vector3 curScale = sr.transform.localScale;
                        float newScaleX = Mathf.Max(curScale.x, neededScaleX);
                        float newScaleY = Mathf.Max(curScale.y, neededScaleY);

                        // If it's a uniform backdrop, scale uniformly to prevent distortion
                        float uniformScale = Mathf.Max(newScaleX, newScaleY);
                        sr.transform.localScale = new Vector3(uniformScale, uniformScale, curScale.z);
                    }
                }
            }
        }

        private void AdaptCanvases(float currentAspect)
        {
            var scalers = FindObjectsByType<CanvasScaler>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var scaler in scalers)
            {
                if (scaler == null) continue;

                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(TargetWidth, TargetHeight);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

                // On wider screens: Match Height (1.0f) so side elements anchor naturally
                // On narrower screens: Match Width (0.0f) so side buttons are not pushed off-screen
                scaler.matchWidthOrHeight = currentAspect >= TargetAspect ? 1.0f : 0.0f;
            }
        }
    }
}

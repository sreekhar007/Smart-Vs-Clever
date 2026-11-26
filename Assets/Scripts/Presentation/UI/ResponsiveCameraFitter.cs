using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Ensures true edge-to-edge fullscreen display on all mobile devices and screen aspect ratios.
    /// Completely eliminates black bars, letterboxing, and pillarboxing.
    /// Dynamically scales background textures to cover ultra-wide displays (18:9, 19.5:9, 20:9, 21:9)
    /// and smoothly anchors edge UI and framing foliage to mobile phone borders.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DisallowMultipleComponent]
    public class ResponsiveCameraFitter : MonoBehaviour
    {
        public const float ReferenceAspect = 16.0f / 9.0f; // 1.777778f
        public const float ReferenceOrthoSize = 5.0f;
        public const float ReferenceHalfWidth = ReferenceOrthoSize * ReferenceAspect; // 8.888889f

        private Camera _cam;
        private int _lastWidth = -1;
        private int _lastHeight = -1;

        // Cache initial positions and scales of scene objects to prevent compounding offsets
        private readonly Dictionary<Transform, Vector3> _initialPositions = new Dictionary<Transform, Vector3>();
        private readonly Dictionary<Transform, Vector3> _initialScales = new Dictionary<Transform, Vector3>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void EnforceMobileLandscapeSettings()
        {
            // 1. Force Landscape orientation only (allow both Landscape Left & Right)
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            if (Screen.orientation != ScreenOrientation.LandscapeLeft && Screen.orientation != ScreenOrientation.LandscapeRight)
            {
                Screen.orientation = ScreenOrientation.LandscapeLeft;
            }

            // 2. Enable Fullscreen / Immersive Mode
            Screen.fullScreen = true;
            Application.targetFrameRate = 60;

#if UNITY_ANDROID && !UNITY_EDITOR
            ApplyAndroidImmersiveMode();
#endif

            // 3. Listen to scene loads to auto-attach to Camera.main in every scene
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                AttachToMainCamera();
#if UNITY_ANDROID && !UNITY_EDITOR
                ApplyAndroidImmersiveMode();
#endif
            };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnInitialSceneLoaded()
        {
            AttachToMainCamera();
#if UNITY_ANDROID && !UNITY_EDITOR
            ApplyAndroidImmersiveMode();
#endif
        }

        public static void AttachToMainCamera()
        {
            var cam = Camera.main;
            if (cam != null && cam.GetComponent<ResponsiveCameraFitter>() == null)
            {
                cam.gameObject.AddComponent<ResponsiveCameraFitter>();
            }
        }

        private void Awake()
        {
            _cam = GetComponent<Camera>();

            // Remove any legacy letterbox camera
            var legacyBg = transform.Find("LetterboxBackgroundCamera");
            if (legacyBg != null)
            {
                Destroy(legacyBg.gameObject);
            }

            // Set warm background clear color matching sand parchment
            if (_cam != null)
            {
                _cam.rect = new Rect(0f, 0f, 1f, 1f);
                _cam.clearFlags = CameraClearFlags.SolidColor;
                _cam.backgroundColor = new Color(0.92f, 0.68f, 0.32f, 1f);
            }

            CacheSceneTransforms();
            ApplyFullscreenLayout();
        }

        private void Start()
        {
            CacheSceneTransforms();
            ApplyFullscreenLayout();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            _initialPositions.Clear();
            _initialScales.Clear();
            CacheSceneTransforms();
            ApplyFullscreenLayout();
#if UNITY_ANDROID && !UNITY_EDITOR
            ApplyAndroidImmersiveMode();
#endif
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                ApplyAndroidImmersiveMode();
#endif
                ApplyFullscreenLayout();
            }
        }

        private void Update()
        {
            if (Screen.width != _lastWidth || Screen.height != _lastHeight)
            {
                ApplyFullscreenLayout();
            }
        }

        private void CacheSceneTransforms()
        {
            var allRenderers = FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Exclude);
            foreach (var sr in allRenderers)
            {
                var t = sr.transform;
                if (!_initialPositions.ContainsKey(t))
                {
                    _initialPositions[t] = t.localPosition;
                    _initialScales[t] = t.localScale;
                }
            }
        }

        public void ApplyFullscreenLayout()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null) return;

            _lastWidth = Screen.width;
            _lastHeight = Screen.height;

            if (_lastWidth <= 0 || _lastHeight <= 0) return;

            // 1. CAMERA VIEWPORT: ALWAYS 100% FULL SCREEN. ZERO BLACK BARS!
            _cam.rect = new Rect(0f, 0f, 1f, 1f);
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.92f, 0.68f, 0.32f, 1f);

            // 2. ORTHOGRAPHIC SIZING:
            float currentAspect = (float)_lastWidth / (float)_lastHeight;
            if (currentAspect < 1.0f)
            {
                Screen.orientation = ScreenOrientation.LandscapeLeft;
            }

            float effectiveAspect = Mathf.Max(currentAspect, 1.25f);
            if (effectiveAspect < ReferenceAspect)
            {
                _cam.orthographicSize = Mathf.Clamp(ReferenceOrthoSize * (ReferenceAspect / effectiveAspect), ReferenceOrthoSize, 6.5f);
            }
            else
            {
                _cam.orthographicSize = ReferenceOrthoSize;
            }

            float visibleHeight = 2f * _cam.orthographicSize;
            float visibleWidth = visibleHeight * currentAspect;
            float currentHalfWidth = visibleWidth * 0.5f;

            // 3. BACKGROUND AUTO-COVER:
            CoverBackgrounds(visibleWidth, visibleHeight);

            // 4. EDGE DECORATIONS & CORNER BUTTONS:
            if (currentAspect > ReferenceAspect)
            {
                float extraHalfWidth = currentHalfWidth - ReferenceHalfWidth;
                AnchorEdgeDecorations(extraHalfWidth);
            }
            else
            {
                AnchorEdgeDecorations(0f);
            }
        }

        private void CoverBackgrounds(float visibleWidth, float visibleHeight)
        {
            foreach (var kvp in _initialScales)
            {
                var t = kvp.Key;
                if (t == null) continue;

                string objName = t.gameObject.name;
                bool isOnlineScene = SceneManager.GetActiveScene().name == "Online_Sceen" || SceneManager.GetActiveScene().name == "OnlineScene";
                bool isBg = objName.Contains("Main_Bg") ||
                            (isOnlineScene && objName.Contains("Online_bg")) ||
                            objName.Contains("Jungle Parchment Game Background") ||
                            objName.ToLowerInvariant().Contains("background");

                if (isBg)
                {
                    var sr = t.GetComponent<SpriteRenderer>();
                    if (sr != null && sr.sprite != null)
                    {
                        var sprite = sr.sprite;
                        float spriteW = sprite.rect.width / sprite.pixelsPerUnit;
                        float spriteH = sprite.rect.height / sprite.pixelsPerUnit;

                        if (spriteW > 0.01f && spriteH > 0.01f)
                        {
                            float scaleX = (visibleWidth + 0.5f) / spriteW;
                            float scaleY = (visibleHeight + 0.5f) / spriteH;
                            float uniformScale = Mathf.Max(scaleX, scaleY);

                            t.localScale = new Vector3(uniformScale, uniformScale, t.localScale.z);
                            t.position = new Vector3(_cam.transform.position.x, _cam.transform.position.y, t.position.z);
                        }
                    }
                }
            }
        }

        private void AnchorEdgeDecorations(float extraHalfWidth)
        {
            foreach (var kvp in _initialPositions)
            {
                var t = kvp.Key;
                if (t == null) continue;

                if (t.parent != null && t.parent != transform) continue;

                string objName = t.gameObject.name;

                if (objName.Contains("Main_Bg") ||
                    objName.Contains("Online_bg") ||
                    objName.Contains("Jungle Parchment") ||
                    objName.Contains("Foliage-Framed Wooden Game Board") ||
                    objName.Contains("Tail") ||
                    objName.Contains("Smartlogo") ||
                    objName.Contains("clever") ||
                    objName.Contains("Logo_bg") ||
                    objName.Contains("Main_game_screnn_elements_0") ||
                    objName.Contains("Main_game_screnn_elements_2") ||
                    objName.Contains("Main_game_screnn_elements_3") ||
                    objName.Contains("Main_game_screnn_elements_6") ||
                    objName.Contains("Rotate") ||
                    objName.Contains("offline_button") ||
                    objName.Contains("online_button"))
                {
                    continue;
                }

                Vector3 initialPos = kvp.Value;

                if (initialPos.x < -5.5f)
                {
                    t.localPosition = new Vector3(initialPos.x - extraHalfWidth, initialPos.y, initialPos.z);
                }
                else if (initialPos.x > 5.5f)
                {
                    t.localPosition = new Vector3(initialPos.x + extraHalfWidth, initialPos.y, initialPos.z);
                }
                else
                {
                    t.localPosition = initialPos;
                }
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        public static void ApplyAndroidImmersiveMode()
        {
            // In Unity 6, native PlayerSettings (androidStartInFullscreen, androidSystemBarsBehavior: 2)
            // handles immersive full screen directly in the C++ runtime.
            // Bypassing obsolete JNI reflection avoids AndroidJavaRunnable NullReferenceExceptions on mobile.
        }
#endif
    }
}

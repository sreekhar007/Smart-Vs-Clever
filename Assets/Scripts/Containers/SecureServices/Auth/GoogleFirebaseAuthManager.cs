using System;
using System.Threading.Tasks;
using UnityEngine;
using GooglePlayGames;
using GooglePlayGames.BasicApi;

namespace CleverVsSmart.Containers.SecureServices.Auth
{
    /// <summary>
    /// Manages real Google Play Games sign-in on Android devices
    /// with graceful mock fallback for Unity Editor testing.
    /// </summary>
    public class GoogleFirebaseAuthManager : MonoBehaviour, IAuthService
    {
        public static GoogleFirebaseAuthManager Instance { get; private set; }

        [Header("Configuration")]
        [SerializeField] private bool autoSignInOnStart = true;
        [SerializeField] private bool useMockInEditor = true;
        [SerializeField] private string firebaseWebClientId = "435883344720.apps.googleusercontent.com";

        [Header("Status (Read Only)")]
        [SerializeField] private bool isSignedIn = false;
        [SerializeField] private UserProfile currentUser;

        public bool IsSignedIn => isSignedIn;
        public UserProfile CurrentUser => currentUser;

        public event Action<bool, UserProfile> OnAuthStateChanged;
        public event Action<string> OnAuthError;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private async void Start()
        {
            if (autoSignInOnStart)
            {
                Debug.Log("[GoogleFirebaseAuthManager] Auto-sign-in initiated on Start...");
                await AutoSignInAsync();
            }
        }

        public async Task<bool> AutoSignInAsync()
        {
            Debug.Log("[GoogleFirebaseAuthManager] Attempting background auto-sign-in...");
            return await ExecuteSignInFlow(isSilent: true);
        }

        public async Task<bool> SignInAsync()
        {
            Debug.Log("[GoogleFirebaseAuthManager] User requested interactive Sign In...");
            return await ExecuteSignInFlow(isSilent: false);
        }

        public Task SignOutAsync()
        {
            Debug.Log("[GoogleFirebaseAuthManager] Signing out...");

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                // PlayGamesPlatform.Instance.SignOut();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GoogleFirebaseAuthManager] Signout warning: {ex.Message}");
            }
#endif

            isSignedIn = false;
            currentUser = null;
            OnAuthStateChanged?.Invoke(false, null);
            Debug.Log("[GoogleFirebaseAuthManager] Signed out successfully.");
            return Task.CompletedTask;
        }

        private async Task<bool> ExecuteSignInFlow(bool isSilent)
        {
#if UNITY_EDITOR
            if (useMockInEditor)
            {
                return await SimulateMockSignIn(isSilent);
            }
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
            return await ExecuteNativeGooglePlayGamesSignIn(isSilent);
#else
            return await SimulateMockSignIn(isSilent);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private Task<bool> ExecuteNativeGooglePlayGamesSignIn(bool isSilent)
        {
            var tcs = new TaskCompletionSource<bool>();

            try
            {
                Debug.Log("[GoogleFirebaseAuthManager] Activating native Google Play Games Platform...");
                PlayGamesPlatform.DebugLogEnabled = true;
                PlayGamesPlatform.Activate();

                Debug.Log($"[GoogleFirebaseAuthManager] Requesting {(isSilent ? "Silent" : "Interactive")} Google Play Games login...");

                Action<SignInStatus> callback = null;
                bool triedManualFallback = false;

                callback = (status) =>
                {
                    if (status == SignInStatus.Success)
                    {
                        string gpgsUserId = PlayGamesPlatform.Instance.GetUserId();
                        string gpgsDisplayName = PlayGamesPlatform.Instance.GetUserDisplayName();
                        string gpgsAvatarUrl = PlayGamesPlatform.Instance.GetUserImageUrl();

                        Debug.Log($"<color=#33FF33>[GoogleFirebaseAuthManager] REAL Google Play Games LOGIN SUCCESS! Gamer: {gpgsDisplayName} (ID: {gpgsUserId})</color>");

                        currentUser = new UserProfile
                        {
                            UserId = gpgsUserId,
                            DisplayName = gpgsDisplayName,
                            Email = gpgsDisplayName + "@playgames",
                            AvatarUrl = gpgsAvatarUrl,
                            Provider = AuthProviderType.GooglePlayGames
                        };

                        isSignedIn = true;
                        OnAuthStateChanged?.Invoke(true, currentUser);
                        tcs.TrySetResult(true);
                    }
                    else if (isSilent && !triedManualFallback)
                    {
                        // Play Games v2 best practice: if silent sign-in returns Canceled on first Play Store install,
                        // automatically prompt interactive ManuallyAuthenticate once so the player can pick their account!
                        triedManualFallback = true;
                        Debug.LogWarning($"[GoogleFirebaseAuthManager] Silent sign-in returned {status}. Retrying with interactive ManuallyAuthenticate...");
                        PlayGamesPlatform.Instance.ManuallyAuthenticate(callback);
                    }
                    else
                    {
                        string err = $"Google Play Games sign-in returned status: {status}";
                        Debug.LogWarning($"[GoogleFirebaseAuthManager] {err}");
                        OnAuthError?.Invoke(err);
                        tcs.TrySetResult(false);
                    }
                };

                if (isSilent)
                {
                    PlayGamesPlatform.Instance.Authenticate(callback);
                }
                else
                {
                    PlayGamesPlatform.Instance.ManuallyAuthenticate(callback);
                }
            }
            catch (Exception ex)
            {
                string err = $"Native GPGS exception: {ex.Message}";
                Debug.LogError($"[GoogleFirebaseAuthManager] {err}");
                OnAuthError?.Invoke(err);
                tcs.TrySetResult(false);
            }

            return tcs.Task;
        }
#endif

        private async Task<bool> SimulateMockSignIn(bool isSilent)
        {
            Debug.Log($"[GoogleFirebaseAuthManager] [MOCK] Starting simulated {(isSilent ? "Silent" : "Interactive")} Google Play login...");
            await Task.Delay(500);

            string mockFirebaseUid = "firebase_user_" + SystemInfo.deviceUniqueIdentifier.Substring(0, 8);
            
            currentUser = new UserProfile
            {
                UserId = mockFirebaseUid,
                DisplayName = "TestCommander_" + UnityEngine.Random.Range(100, 999),
                Email = "clever_commander@example.com",
                AvatarUrl = "https://placeholder.url/avatar.png",
                Provider = AuthProviderType.GooglePlayGames,
                IdToken = "mock_jwt_token_sha256_" + Guid.NewGuid().ToString("N")
            };

            isSignedIn = true;
            Debug.Log($"[GoogleFirebaseAuthManager] [MOCK] Sign-in SUCCESS! Signed in as: {currentUser}");
            OnAuthStateChanged?.Invoke(true, currentUser);
            return true;
        }
    }
}

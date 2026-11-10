using System;
using System.Threading.Tasks;

namespace CleverVsSmart.Containers.SecureServices.Auth
{
    [Serializable]
    public enum AuthProviderType
    {
        Guest,
        GooglePlayGames,
        FirebaseAuth
    }

    [Serializable]
    public class UserProfile
    {
        public string UserId;
        public string DisplayName;
        public string Email;
        public string AvatarUrl;
        public AuthProviderType Provider;
        public string IdToken;

        public override string ToString()
        {
            return $"[{Provider}] {DisplayName} (UID: {UserId}, Email: {Email})";
        }
    }

    public interface IAuthService
    {
        bool IsSignedIn { get; }
        UserProfile CurrentUser { get; }

        event Action<bool, UserProfile> OnAuthStateChanged;
        event Action<string> OnAuthError;

        Task<bool> AutoSignInAsync();
        Task<bool> SignInAsync();
        Task SignOutAsync();
    }
}

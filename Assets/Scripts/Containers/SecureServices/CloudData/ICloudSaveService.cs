using System;
using System.Threading.Tasks;
using CleverVsSmart.Containers.SecureServices.Model;

namespace CleverVsSmart.Containers.SecureServices.CloudData
{
    public interface ICloudSaveService
    {
        PlayerDataModel CachedData { get; }

        event Action<PlayerDataModel> OnDataLoaded;
        event Action<bool, string> OnDataSaved;
        event Action<string> OnTamperDetected;

        Task<PlayerDataModel> LoadPlayerDataAsync(string userId);
        Task<bool> SavePlayerDataAsync(PlayerDataModel data);
        void ClearLocalCache();
    }
}

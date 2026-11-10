using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace CleverVsSmart.Containers.SecureServices.Model
{
    [Serializable]
    public class PlayerDataModel
    {
        public string UserId = "";
        public string DisplayName = "Guest Player";
        public string Email = "";
        public int Coins = 100;
        public int MatchesWon = 0;
        public int MatchesLost = 0;
        public bool HasRemovedAds = false;
        public List<string> Inventory = new List<string>() { "DefaultWoodTheme" };
        public long LastUpdatedTimestampUtc = 0;
        public string TamperChecksum = "";

        private const string SaltKey = "CleverVsSmart_SecuritySalt_2026";

        public void StampChecksum()
        {
            LastUpdatedTimestampUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            TamperChecksum = ComputeHash();
        }

        public bool ValidateChecksum()
        {
            if (string.IsNullOrEmpty(TamperChecksum)) return false;
            return TamperChecksum == ComputeHash();
        }

        private string ComputeHash()
        {
            string payload = $"{UserId}_{Coins}_{MatchesWon}_{MatchesLost}_{HasRemovedAds}_{LastUpdatedTimestampUtc}_{SaltKey}";
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(payload));
                return Convert.ToBase64String(bytes);
            }
        }
    }
}

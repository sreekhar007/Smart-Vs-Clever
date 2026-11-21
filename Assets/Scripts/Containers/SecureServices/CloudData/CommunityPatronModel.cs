using System;

namespace CleverVsSmart.Containers.SecureServices.CloudData
{
    [Serializable]
    public class CommunityPatronModel
    {
        public string UserId = "";
        public string DisplayName = "Anonymous Supporter";
        public string Tier = "CHAI TIP";
        public string Amount = "$0.99 / ₹79";
        public long Timestamp = 0;

        public string FormattedDate
        {
            get
            {
                if (Timestamp <= 0) return "Recent Supporter";
                try
                {
                    return DateTimeOffset.FromUnixTimeSeconds(Timestamp).ToString("MMM dd, yyyy");
                }
                catch
                {
                    return "Recent Supporter";
                }
            }
        }
    }
}

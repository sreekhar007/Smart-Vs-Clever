using System;
using System.Collections.Generic;

namespace CleverVsSmart.Containers.SecureServices.Billing
{
    public enum IAPProductType
    {
        Consumable,
        NonConsumable,
        Subscription
    }

    [Serializable]
    public class InAppProduct
    {
        public string ProductId;
        public IAPProductType Type;
        public string Title;
        public string Description;
        public string PriceString;
        public int CoinReward;

        public InAppProduct(string id, IAPProductType type, string title, string description, string price, int coinReward = 0)
        {
            ProductId = id;
            Type = type;
            Title = title;
            Description = description;
            PriceString = price;
            CoinReward = coinReward;
        }
    }

    public static class ProductCatalog
    {
        public const string Coins100 = "clever_coins_100";
        public const string Coins500 = "clever_coins_500";
        public const string RemoveAds = "clever_remove_ads";
        public const string VipPass = "clever_vip_pass";

        public static readonly Dictionary<string, InAppProduct> Products = new Dictionary<string, InAppProduct>
        {
            {
                Coins100,
                new InAppProduct(Coins100, IAPProductType.Consumable, "Pouch of 100 Coins", "100 Gold Coins for Board Customization", "$0.99", 100)
            },
            {
                Coins500,
                new InAppProduct(Coins500, IAPProductType.Consumable, "Chest of 500 Coins", "500 Gold Coins + 10% Bonus", "$3.99", 500)
            },
            {
                RemoveAds,
                new InAppProduct(RemoveAds, IAPProductType.NonConsumable, "Remove All Ads", "Permanently disable banner and interstitial ads", "$1.99", 0)
            },
            {
                VipPass,
                new InAppProduct(VipPass, IAPProductType.Subscription, "VIP Monthly Pass", "Exclusive Jungle Board themes and daily coins", "$4.99/mo", 50)
            }
        };

        public static InAppProduct Get(string productId)
        {
            if (Products.TryGetValue(productId, out var prod))
            {
                return prod;
            }
            return null;
        }
    }
}

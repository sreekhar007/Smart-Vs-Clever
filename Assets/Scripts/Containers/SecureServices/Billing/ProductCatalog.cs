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
        public float PriceUsd;
        public int CoinReward;
        public bool GrantsNoAds;

        public InAppProduct(string id, IAPProductType type, string title, string description, string price, int coinReward = 0, float priceUsd = 0f, bool grantsNoAds = false)
        {
            ProductId = id;
            Type = type;
            Title = title;
            Description = description;
            PriceString = price;
            CoinReward = coinReward;
            PriceUsd = priceUsd;
            GrantsNoAds = grantsNoAds;
        }
    }

    public static class ProductCatalog
    {
        // Legacy / Starter Coin Packs
        public const string Coins100 = "clever_coins_100";
        public const string Coins500 = "clever_coins_500";

        // Main Shop Coin Packs (Anti-Inflation Store Ladder)
        public const string Coins1000 = "clever_coins_1000";
        public const string Coins2200 = "clever_coins_2200";
        public const string Coins5000 = "clever_coins_5000";
        public const string Coins9000 = "clever_coins_9000";
        // Legacy Coin Packs (kept for backwards compatibility with existing Play Console SKUs)
        public const string Coins3500 = "clever_coins_3500";
        public const string Coins7000 = "clever_coins_7000";
        public const string Coins16000 = "clever_coins_16000";
        public const string Coins40000 = "clever_coins_40000";

        // VIP & No-Ads
        public const string RemoveAds = "clever_remove_ads";
        public const string VipPass = "clever_vip_pass";

        // Indie Support / Donation Tiers (Settings Popup)
        public const string Support010 = "clever_support_01";
        public const string Support020 = "clever_support_02";
        public const string Support050 = "clever_support_05";
        public const string Support100 = "clever_support_10";
        public const string Support299 = "clever_support_299";

        public static readonly Dictionary<string, InAppProduct> Products = new Dictionary<string, InAppProduct>
        {
            // Coin Packs (Aligned with Firebase VERIFIED_PRODUCT_CATALOG)
            { Coins100,   new InAppProduct(Coins100,   IAPProductType.Consumable, "100 Coins",           "100 Gold Coins",                          "$0.99",  100,   0.99f) },
            { Coins500,   new InAppProduct(Coins500,   IAPProductType.Consumable, "500 Coins",           "500 Gold Coins",                          "$3.99",  500,   3.99f) },
            { Coins1000,  new InAppProduct(Coins1000,  IAPProductType.Consumable, "Handful (1,000)",     "1,000 Gold Coins",                        "$0.30",  1000,  0.30f) },
            { Coins2200,  new InAppProduct(Coins2200,  IAPProductType.Consumable, "Pouch (2,200)",       "2,200 Gold Coins (+10% Bonus)",           "$0.50",  2200,  0.50f) },
            { Coins5000,  new InAppProduct(Coins5000,  IAPProductType.Consumable, "Chest (5,000)",       "5,000 Gold Coins (Most Popular)",         "$1.00",  5000,  1.00f) },
            { Coins9000,  new InAppProduct(Coins9000,  IAPProductType.Consumable, "Vault (9,000)",       "9,000 Gold Coins (Best Value)",           "$1.50",  9000,  1.50f) },
            { Coins3500,  new InAppProduct(Coins3500,  IAPProductType.Consumable, "Pouch (3,500)",       "3,500 Gold Coins (+15% Extra)",           "$2.99",  3500,  2.99f) },
            { Coins7000,  new InAppProduct(Coins7000,  IAPProductType.Consumable, "Chest (7,000)",       "7,000 Gold Coins (Most Popular)",         "$4.99",  7000,  4.99f) },
            { Coins16000, new InAppProduct(Coins16000, IAPProductType.Consumable, "Vault (16,000)",      "16,000 Gold Coins (+60% Extra)",          "$9.99",  16000, 9.99f) },
            { Coins40000, new InAppProduct(Coins40000, IAPProductType.Consumable, "Treasury (40,000)",   "40,000 Gold Coins (Best Value)",          "$19.99", 40000, 19.99f) },

            // VIP & Ad Removal
            { RemoveAds,  new InAppProduct(RemoveAds,  IAPProductType.NonConsumable, "Remove All Ads VIP", "Permanently remove forced ads + 2,500 bonus coins", "$2.99", 2500, 2.99f, grantsNoAds: true) },
            { VipPass,    new InAppProduct(VipPass,    IAPProductType.Subscription,  "VIP Monthly Pass",   "Ad-free VIP + exclusive perks",                      "$4.99/mo", 500, 4.99f, grantsNoAds: true) },

            // Settings Support / Donations
            { Support010, new InAppProduct(Support010, IAPProductType.Consumable, "Support ($0.10)",     "Indie Server Support ($0.10)",            "$0.10", 0, 0.10f) },
            { Support020, new InAppProduct(Support020, IAPProductType.Consumable, "Support ($0.20)",     "Indie Server Support ($0.20)",            "$0.20", 0, 0.20f) },
            { Support050, new InAppProduct(Support050, IAPProductType.Consumable, "Support ($0.50)",     "Indie Server Support ($0.50)",            "$0.50", 0, 0.50f) },
            { Support100, new InAppProduct(Support100, IAPProductType.Consumable, "Support ($1.00)",     "Indie Server Support ($1.00)",            "$1.00", 0, 1.00f) },
            { Support299, new InAppProduct(Support299, IAPProductType.Consumable, "Contribute ($2.99)",  "Indie Journey Contribution ($2.99)",      "$2.99", 0, 2.99f) }
        };

        public static InAppProduct Get(string productId)
        {
            if (!string.IsNullOrEmpty(productId) && Products.TryGetValue(productId, out var prod))
            {
                return prod;
            }
            return null;
        }
    }
}

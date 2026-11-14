using System;
using System.Threading.Tasks;

namespace CleverVsSmart.Containers.SecureServices.Billing
{
    public interface IBillingService
    {
        bool IsInitialized { get; }

        event Action<bool> OnBillingInitialized;
        event Action<string, string> OnPurchaseSuccess; // productId, transactionId
        event Action<string, string> OnPurchaseFailed;  // productId, reason
        event Action<string> OnReceiptVerificationFailed;

        void Initialize();
        void PurchaseProduct(string productId);
        void RestorePurchases();
        Task<bool> VerifyReceiptServerAuthoritative(string productId, string purchaseToken, string receiptJson);
    }
}

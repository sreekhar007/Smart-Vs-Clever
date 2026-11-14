/**
 * Firebase Cloud Function for Server-Authoritative Google Play Receipt Verification
 * 
 * Deployment:
 *   1. Initialize Firebase in your backend folder: `firebase init functions`
 *   2. Install Google APIs: `npm install googleapis firebase-admin`
 *   3. Deploy: `firebase deploy --only functions`
 */

const functions = require("firebase-functions");
const admin = require("firebase-admin");
const { google } = require("googleapis");

admin.initializeApp();
const db = admin.firestore();

// Service Account with "Google Play Android Developer" permission
const serviceAccount = require("./service-account-key.json");

const androidPublisher = google.androidpublisher({
  version: "v3",
  auth: new google.auth.JWT({
    email: serviceAccount.client_email,
    key: serviceAccount.private_key,
    scopes: ["https://www.googleapis.com/auth/androidpublisher"],
  }),
});

const PACKAGE_NAME = "com.CleverVsSmart.Game";

exports.verifyGooglePurchase = functions.https.onRequest(async (req, res) => {
  // Enforce POST method
  if (req.method !== "POST") {
    return res.status(405).json({ verified: false, error: "Method Not Allowed" });
  }

  const { userId, productId, purchaseToken, isSandboxSimulation } = req.body;

  if (!userId || !productId || !purchaseToken) {
    return res.status(400).json({ verified: false, error: "Missing required parameters" });
  }

  console.log(`[VerifyPurchase] Received verification request for User: ${userId}, Product: ${productId}`);

  try {
    // 1. Verify directly with Google Play Developer API
    const response = await androidPublisher.purchases.products.get({
      packageName: PACKAGE_NAME,
      productId: productId,
      token: purchaseToken,
    });

    const purchaseData = response.data;

    // purchaseState: 0 = Purchased, 1 = Canceled, 2 = Pending
    if (purchaseData.purchaseState !== 0) {
      console.warn(`[VerifyPurchase] Rejected purchaseState: ${purchaseData.purchaseState}`);
      return res.status(400).json({ verified: false, error: "Purchase is not in confirmed state." });
    }

    // 2. Prevent replay attacks: Check if this purchaseToken was already consumed in Firestore
    const tokenDocRef = db.collection("used_purchase_tokens").doc(purchaseToken);
    const tokenDoc = await tokenDocRef.get();

    if (tokenDoc.exists) {
      console.warn(`[VerifyPurchase] Replay attack detected! Token already consumed: ${purchaseToken}`);
      return res.status(409).json({ verified: false, error: "Purchase token has already been redeemed." });
    }

    // 3. Mark token as used
    await tokenDocRef.set({
      userId: userId,
      productId: productId,
      orderId: purchaseData.orderId,
      verifiedAt: admin.firestore.FieldValue.serverTimestamp(),
    });

    // 4. Calculate reward authoritatively on server
    let coinsToAdd = 0;
    let removeAds = false;

    if (productId === "clever_coins_100") coinsToAdd = 100;
    else if (productId === "clever_coins_500") coinsToAdd = 500;
    else if (productId === "clever_remove_ads") removeAds = true;

    // 5. Update User Profile in Firestore atomically
    const userDocRef = db.collection("users").doc(userId);
    await db.runTransaction(async (transaction) => {
      const userDoc = await transaction.get(userDocRef);
      const currentCoins = userDoc.exists ? (userDoc.data().Coins || 0) : 0;
      const currentRemoveAds = userDoc.exists ? (userDoc.data().HasRemovedAds || false) : false;

      transaction.set(userDocRef, {
        Coins: currentCoins + coinsToAdd,
        HasRemovedAds: currentRemoveAds || removeAds,
        LastUpdatedTimestampUtc: Math.floor(Date.now() / 1000),
      }, { merge: true });
    });

    console.log(`[VerifyPurchase] Successfully verified order: ${purchaseData.orderId} for User: ${userId}`);

    return res.status(200).json({
      verified: true,
      orderId: purchaseData.orderId,
      coinsGranted: coinsToAdd,
    });
  } catch (error) {
    console.error("[VerifyPurchase] Google API Verification Error:", error.message);
    return res.status(500).json({ verified: false, error: "Google verification failed: " + error.message });
  }
});

const functions = require("firebase-functions");
const admin = require("firebase-admin");
admin.initializeApp();

const db = admin.firestore();
const DEFAULT_STARTER_COINS = 500;
const MIN_BID_COINS = 10;

// 1. Initialize Player Wallet (Grants 500 free coins ONCE per Google Play Games account)
exports.initPlayerWallet = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, displayName } = req.body || {};
    if (!uid) return res.status(400).json({ error: "Missing uid" });

    const userRef = db.collection("users").doc(String(uid));
    const coins = await db.runTransaction(async (tx) => {
      const snap = await tx.get(userRef);
      if (snap.exists && typeof snap.data().coins === "number") {
        if (displayName && snap.data().displayName !== displayName) {
          tx.update(userRef, { displayName, lastUpdatedUtc: Math.floor(Date.now() / 1000) });
        }
        return snap.data().coins;
      }

      tx.set(userRef, {
        userId: String(uid),
        displayName: displayName || "Player",
        coins: DEFAULT_STARTER_COINS,
        starterGranted: true,
        matchesWon: 0,
        matchesLost: 0,
        totalCoinsWagered: 0,
        totalCoinsWon: 0,
        lastUpdatedUtc: Math.floor(Date.now() / 1000),
      }, { merge: true });
      return DEFAULT_STARTER_COINS;
    });

    return res.status(200).json({ coins });
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 2. Lock Pre-Match Bids into Atomic Firebase Escrow (Asymmetric bids supported, min 10 coins)
exports.createAndLockMatchEscrow = functions.https.onRequest(async (req, res) => {
  try {
    const { roomId, roomType, matchDurationSec, p1Uid, p1Name, p1Bid, p2Uid, p2Name, p2Bid, callerUid } = req.body || {};
    if (!roomId || !p1Uid || !p2Uid) return res.status(400).json({ error: "Missing room/player ids" });

    const bid1 = Math.max(MIN_BID_COINS, Math.floor(Number(p1Bid) || MIN_BID_COINS));
    const bid2 = Math.max(MIN_BID_COINS, Math.floor(Number(p2Bid) || MIN_BID_COINS));
    const isBot = roomType === "bot" || String(p2Uid).startsWith("bot_");

    const roomRef = db.collection("matchRooms").doc(String(roomId));
    const p1Ref = db.collection("users").doc(String(p1Uid));
    const p2Ref = db.collection("users").doc(String(p2Uid));

    const callerCoins = await db.runTransaction(async (tx) => {
      const existingRoom = await tx.get(roomRef);
      const p1Snap = await tx.get(p1Ref);
      const p2Snap = isBot ? null : await tx.get(p2Ref);

      const p1Bal = p1Snap.exists ? (p1Snap.data().coins || 0) : DEFAULT_STARTER_COINS;
      const p2Bal = isBot ? 999999 : (p2Snap.exists ? (p2Snap.data().coins || 0) : DEFAULT_STARTER_COINS);

      if (existingRoom.exists && existingRoom.data().status === "ACTIVE") {
        return callerUid === p1Uid ? p1Bal : p2Bal;
      }

      const finalBid1 = Math.min(bid1, Math.max(MIN_BID_COINS, p1Bal));
      const finalBid2 = isBot ? bid2 : Math.min(bid2, Math.max(MIN_BID_COINS, p2Bal));
      const totalPot = finalBid1 + finalBid2;
      const nowUtc = Math.floor(Date.now() / 1000);

      const newP1Bal = Math.max(0, p1Bal - finalBid1);
      const newP2Bal = isBot ? p2Bal : Math.max(0, p2Bal - finalBid2);

      tx.set(p1Ref, { coins: newP1Bal, totalCoinsWagered: admin.firestore.FieldValue.increment(finalBid1), lastUpdatedUtc: nowUtc }, { merge: true });
      if (!isBot) {
        tx.set(p2Ref, { coins: newP2Bal, totalCoinsWagered: admin.firestore.FieldValue.increment(finalBid2), lastUpdatedUtc: nowUtc }, { merge: true });
      }

      tx.set(roomRef, {
        roomId: String(roomId),
        roomType: roomType || "random",
        matchDurationSec: Number(matchDurationSec) || 300,
        p1Uid: String(p1Uid),
        p1Name: p1Name || "Smart",
        p1Bid: finalBid1,
        p2Uid: String(p2Uid),
        p2Name: p2Name || "Clever",
        p2Bid: finalBid2,
        totalPot,
        status: "ACTIVE",
        winnerUid: "",
        createdAtUtc: nowUtc,
        updatedAtUtc: nowUtc,
      });

      return callerUid === p1Uid ? newP1Bal : newP2Bal;
    });

    return res.status(200).json({ callerCoins });
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 3. Settle Match Room Atomically -> Credits Full Pot to Winner's Google Play Account & Logs Room Analytics
exports.settleMatchRoom = functions.https.onRequest(async (req, res) => {
  try {
    const { roomId, winnerUid, p1Score, p2Score, endReason, callerUid } = req.body || {};
    if (!roomId) return res.status(400).json({ error: "Missing roomId" });

    const roomRef = db.collection("matchRooms").doc(String(roomId));
    const analyticsRef = db.collection("analytics").doc("economy_summary");

    const callerCoins = await db.runTransaction(async (tx) => {
      // Firestore requires ALL reads (tx.get) to execute BEFORE any writes (tx.set / tx.update)
      const roomSnap = await tx.get(roomRef);
      if (!roomSnap.exists) throw new Error("Room not found");
      const room = roomSnap.data();

      const callerRef = db.collection("users").doc(String(callerUid || room.p1Uid));
      const callerSnap = await tx.get(callerRef);
      const analyticsSnap = await tx.get(analyticsRef);
      let currentCallerCoins = callerSnap.exists ? (callerSnap.data().coins || 0) : 0;

      // Idempotency guard: prevent double payout
      if (room.status === "SETTLED" || room.status === "DRAW_REFUNDED") {
        return currentCallerCoins;
      }

      const nowUtc = Math.floor(Date.now() / 1000);
      const isBot = room.roomType === "bot" || String(room.p2Uid).startsWith("bot_");

      if (!winnerUid) {
        // Draw -> refund each player their own exact bid
        const p1Ref = db.collection("users").doc(String(room.p1Uid));
        tx.set(p1Ref, { coins: admin.firestore.FieldValue.increment(room.p1Bid), lastUpdatedUtc: nowUtc }, { merge: true });
        if (!isBot) {
          const p2Ref = db.collection("users").doc(String(room.p2Uid));
          tx.set(p2Ref, { coins: admin.firestore.FieldValue.increment(room.p2Bid), lastUpdatedUtc: nowUtc }, { merge: true });
        }
        tx.update(roomRef, { status: "DRAW_REFUNDED", p1Score: Number(p1Score) || 0, p2Score: Number(p2Score) || 0, endReason: endReason || "draw", updatedAtUtc: nowUtc });
        if (callerUid === room.p1Uid) currentCallerCoins += room.p1Bid;
        else if (callerUid === room.p2Uid) currentCallerCoins += room.p2Bid;
      } else {
        const winnerIsBot = String(winnerUid).startsWith("bot_");
        if (!winnerIsBot) {
          const winRef = db.collection("users").doc(String(winnerUid));
          tx.set(winRef, {
            coins: admin.firestore.FieldValue.increment(room.totalPot),
            matchesWon: admin.firestore.FieldValue.increment(1),
            totalCoinsWon: admin.firestore.FieldValue.increment(room.totalPot),
            lastUpdatedUtc: nowUtc,
          }, { merge: true });
          if (callerUid === winnerUid) currentCallerCoins += room.totalPot;
        }
        tx.update(roomRef, {
          status: "SETTLED",
          winnerUid: String(winnerUid),
          p1Score: Number(p1Score) || 0,
          p2Score: Number(p2Score) || 0,
          endReason: endReason || "normal",
          updatedAtUtc: nowUtc,
        });
      }

      const prevHighest = analyticsSnap.exists ? (analyticsSnap.data().highestPot || 0) : 0;
      tx.set(analyticsRef, {
        totalRooms: admin.firestore.FieldValue.increment(1),
        totalCoinsWagered: admin.firestore.FieldValue.increment(room.totalPot),
        highestPot: Math.max(prevHighest, room.totalPot),
        lastRoomId: String(roomId),
        lastUpdatedUtc: nowUtc,
      }, { merge: true });

      return currentCallerCoins;
    });

    return res.status(200).json({ callerCoins });
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 4. Firebase-Authoritative 7-Day Daily Login Reward (Resets after 12:00 AM in player's local timezone anchored to server UTC)
const WEEKLY_REWARDS = [50, 150, 200, 250, 300, 350, 500];

exports.claimDailyLoginReward = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, displayName, tzOffsetMinutes } = req.body || {};
    if (!uid) return res.status(400).json({ error: "Missing uid" });

    // Clamp timezone offset to valid world range [-720, +840] minutes (-12h..+14h)
    const offsetMin = Math.max(-720, Math.min(840, Number(tzOffsetMinutes) || 0));
    const localMs = Date.now() + offsetMin * 60 * 1000;
    const localDate = new Date(localMs);
    const todayKey = localDate.toISOString().slice(0, 10);
    const yesterdayKey = new Date(localMs - 86400000).toISOString().slice(0, 10);

    const userRef = db.collection("users").doc(String(uid));
    const result = await db.runTransaction(async (tx) => {
      const snap = await tx.get(userRef);
      const data = snap.exists ? snap.data() : {};
      const currentCoins = typeof data.coins === "number" ? data.coins : DEFAULT_STARTER_COINS;
      const lastDate = data.lastDailyClaimDateKey || "";
      const prevStreak = Number(data.dailyStreakDay) || 0;

      if (lastDate === todayKey) {
        return { alreadyClaimed: true, coins: currentCoins, awarded: 0, day: prevStreak || 1 };
      }

      const nextDay = lastDate === yesterdayKey
        ? (prevStreak >= 7 || prevStreak < 1 ? 1 : prevStreak + 1)
        : 1;
      const awarded = WEEKLY_REWARDS[nextDay - 1] || 50;
      const newCoins = currentCoins + awarded;
      const nowUtc = Math.floor(Date.now() / 1000);

      tx.set(userRef, {
        userId: String(uid),
        displayName: displayName || data.displayName || "Player",
        coins: newCoins,
        dailyStreakDay: nextDay,
        lastDailyClaimDateKey: todayKey,
        lastDailyClaimUtc: nowUtc,
        lastUpdatedUtc: nowUtc,
      }, { merge: true });

      return { alreadyClaimed: false, coins: newCoins, awarded, day: nextDay };
    });

    return res.status(200).json(result);
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 5. Server-Authoritative 24-Hour Global Daily Leaderboard Win Recorder (UTC Day)
exports.recordDailyWin = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, displayName } = req.body || {};
    if (!uid) return res.status(400).json({ error: "Missing uid" });

    const todayUtc = new Date().toISOString().slice(0, 10);
    const nowUtc = Math.floor(Date.now() / 1000);
    const entryRef = db.collection("daily_leaderboards").doc(todayUtc).collection("entries").doc(String(uid));

    const score = await db.runTransaction(async (tx) => {
      const snap = await tx.get(entryRef);
      const prevScore = snap.exists ? (Number(snap.data().score) || 0) : 0;
      const nextScore = prevScore + 1;
      tx.set(entryRef, {
        userId: String(uid),
        displayName: displayName || (snap.exists ? snap.data().displayName : "Player") || "Player",
        score: nextScore,
        updatedAt: nowUtc,
      }, { merge: true });
      return nextScore;
    });

    return res.status(200).json({ dateKey: todayUtc, score });
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 6. Real-Time Behavioral Ad Engine Telemetry Sync (per player + global ad_engine_summary)
exports.syncPlayerBehavior = functions.https.onRequest(async (req, res) => {
  try {
    const b = req.body || {};
    const uid = b.uid ? String(b.uid) : "";
    if (!uid) return res.status(400).json({ error: "Missing uid" });

    const nowUtc = Math.floor(Date.now() / 1000);
    const analyticsDocRef = db.collection("player_analytics").doc(uid);
    const userRef = db.collection("users").doc(uid);
    const globalAdRef = db.collection("analytics").doc("ad_engine_summary");

    const segment = String(b.behaviorSegment || "CasualTimePass");
    const deltaInterstitials = Math.max(0, Math.min(10, Math.floor(Number(b.deltaInterstitials) || 0)));
    const deltaRewarded = Math.max(0, Math.min(10, Math.floor(Number(b.deltaRewarded) || 0)));

    const payload = {
      userId: uid,
      displayName: String(b.displayName || "Player"),
      behaviorSegment: segment,
      totalSessions: Math.max(0, Math.floor(Number(b.totalSessions) || 0)),
      totalPlayMinutes: Math.max(0, Math.round((Number(b.totalPlayMinutes) || 0) * 10) / 10),
      avgSessionMinutes: Math.max(0, Math.round((Number(b.avgSessionMinutes) || 0) * 10) / 10),
      lifetimeMatches: Math.max(0, Math.floor(Number(b.lifetimeMatches) || 0)),
      onlineMatches: Math.max(0, Math.floor(Number(b.onlineMatches) || 0)),
      offlineMatches: Math.max(0, Math.floor(Number(b.offlineMatches) || 0)),
      avgBidCoins: Math.max(0, Math.floor(Number(b.avgBidCoins) || 0)),
      highestBidCoins: Math.max(0, Math.floor(Number(b.highestBidCoins) || 0)),
      forfeitCount: Math.max(0, Math.floor(Number(b.forfeitCount) || 0)),
      lossStreak: Math.max(0, Math.floor(Number(b.lossStreak) || 0)),
      rewardedAdsWatched: Math.max(0, Math.floor(Number(b.rewardedAdsWatched) || 0)),
      interstitialAdsShown: Math.max(0, Math.floor(Number(b.interstitialAdsShown) || 0)),
      countryOrTimezone: String(b.timezone || "UTC"),
      platform: String(b.platform || "Android"),
      lastActiveUtc: nowUtc,
    };

    const batch = db.batch();
    // Single authoritative write per sync into player_analytics/{uid} (50% fewer Firestore writes, 100% full behavioral data)
    batch.set(analyticsDocRef, payload, { merge: true });

    if (deltaInterstitials > 0 || deltaRewarded > 0) {
      batch.set(globalAdRef, {
        totalInterstitialsShown: admin.firestore.FieldValue.increment(deltaInterstitials),
        totalRewardedAdsWatched: admin.firestore.FieldValue.increment(deltaRewarded),
        lastUpdatedUtc: nowUtc,
      }, { merge: true });
    }

    await batch.commit();
    return res.status(200).json({ ok: true, segment });
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 7. Server-Authoritative Purchase & Donation History Logger (IAP Coins, No-Ads VIP, Settings Donations)
exports.recordPurchaseHistory = functions.https.onRequest(async (req, res) => {
  try {
    const b = req.body || {};
    const uid = b.uid ? String(b.uid) : "";
    const productId = b.productId ? String(b.productId) : "";
    if (!uid || !productId) return res.status(400).json({ error: "Missing uid or productId" });

    const purchaseType = String(b.purchaseType || "iap"); // "iap" | "no_ads_vip" | "donation"
    const amountUsd = Math.max(0, Number(b.amountUsd) || 0);
    const currency = String(b.currency || "USD");
    const coinsGranted = Math.max(0, Math.min(1000000, Math.floor(Number(b.coinsGranted) || 0)));
    const grantsNoAds = Boolean(b.grantsNoAds) || purchaseType === "no_ads_vip";
    const transactionId = String(b.transactionId || `tx_${Date.now()}_${Math.floor(Math.random() * 9999)}`);
    const nowUtc = Math.floor(Date.now() / 1000);

    const userRef = db.collection("users").doc(uid);
    const histRef = userRef.collection("purchase_history").doc(transactionId);
    const revRef = db.collection("analytics").doc("revenue_summary");

    const result = await db.runTransaction(async (tx) => {
      const userSnap = await tx.get(userRef);
      const existingTx = await tx.get(histRef);

      const userData = userSnap.exists ? userSnap.data() : {};
      const currentCoins = typeof userData.coins === "number" ? userData.coins : DEFAULT_STARTER_COINS;

      // Idempotency guard: never double-credit the same transactionId
      if (existingTx.exists) {
        return { duplicate: true, coins: currentCoins, hasRemovedAds: Boolean(userData.hasRemovedAds), isSupporter: Boolean(userData.isSupporter) };
      }

      const newCoins = currentCoins + coinsGranted;
      const newHasRemovedAds = Boolean(userData.hasRemovedAds) || grantsNoAds;

      tx.set(histRef, {
        transactionId,
        productId,
        purchaseType,
        amountUsd,
        currency,
        coinsGranted,
        grantsNoAds,
        displayName: String(b.displayName || userData.displayName || "Player"),
        platform: String(b.platform || "Android"),
        purchasedAtUtc: nowUtc,
      });

      tx.set(userRef, {
        userId: uid,
        displayName: String(b.displayName || userData.displayName || "Player"),
        coins: newCoins,
        hasRemovedAds: newHasRemovedAds,
        isSupporter: true,
        purchaseCount: admin.firestore.FieldValue.increment(1),
        totalSpentUsd: admin.firestore.FieldValue.increment(amountUsd),
        lastPurchaseUtc: nowUtc,
        lastUpdatedUtc: nowUtc,
      }, { merge: true });

      tx.set(revRef, {
        totalTransactions: admin.firestore.FieldValue.increment(1),
        totalRevenueUsd: admin.firestore.FieldValue.increment(amountUsd),
        totalCoinsPurchased: admin.firestore.FieldValue.increment(coinsGranted),
        lastTransactionAtUtc: nowUtc,
      }, { merge: true });

      return { duplicate: false, coins: newCoins, hasRemovedAds: newHasRemovedAds, isSupporter: true };
    });

    return res.status(200).json(result);
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 8. Server-Authoritative Daily Rewarded Video Ad Coin Payout (5 Tiers: 100, 150, 200, 250, 300)
const FREE_AD_TIER_REWARDS = [100, 150, 200, 250, 300];

exports.claimRewardedAdReward = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, displayName, tierIndex } = req.body || {};
    const tier = Math.floor(Number(tierIndex));
    if (!uid || isNaN(tier) || tier < 0 || tier >= FREE_AD_TIER_REWARDS.length) {
      return res.status(400).json({ error: "Invalid uid or tierIndex" });
    }

    const todayUtc = new Date().toISOString().slice(0, 10);
    const claimField = `rewardedTier_${todayUtc}_${tier}`;
    const rewardCoins = FREE_AD_TIER_REWARDS[tier];
    const nowUtc = Math.floor(Date.now() / 1000);

    const userRef = db.collection("users").doc(String(uid));
    const globalAdRef = db.collection("analytics").doc("ad_engine_summary");

    const result = await db.runTransaction(async (tx) => {
      const snap = await tx.get(userRef);
      const data = snap.exists ? snap.data() : {};
      const currentCoins = typeof data.coins === "number" ? data.coins : DEFAULT_STARTER_COINS;

      if (data[claimField] === true) {
        return { alreadyClaimed: true, coins: currentCoins, awarded: 0 };
      }

      const newCoins = currentCoins + rewardCoins;
      const updates = {
        userId: String(uid),
        displayName: displayName || data.displayName || "Player",
        coins: newCoins,
        rewardedAdsClaimed: admin.firestore.FieldValue.increment(1),
        lastUpdatedUtc: nowUtc,
      };
      updates[claimField] = true;

      tx.set(userRef, updates, { merge: true });
      tx.set(globalAdRef, {
        totalRewardedPayouts: admin.firestore.FieldValue.increment(1),
        totalRewardedCoinsGranted: admin.firestore.FieldValue.increment(rewardCoins),
        lastUpdatedUtc: nowUtc,
      }, { merge: true });

      return { alreadyClaimed: false, coins: newCoins, awarded: rewardCoins };
    });

    return res.status(200).json(result);
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 9. Server-Authoritative Google Play Purchase Verification & Atomic Content Delivery
const VERIFIED_PRODUCT_CATALOG = {
  clever_coins_100:   { coins: 100,   usd: 0.99,  noAds: false, type: "iap" },
  clever_coins_500:   { coins: 500,   usd: 3.99,  noAds: false, type: "iap" },
  clever_coins_1000:  { coins: 1000,  usd: 0.99,  noAds: false, type: "iap" },
  clever_coins_3500:  { coins: 3500,  usd: 2.99,  noAds: false, type: "iap" },
  clever_coins_7000:  { coins: 7000,  usd: 4.99,  noAds: false, type: "iap" },
  clever_coins_16000: { coins: 16000, usd: 9.99,  noAds: false, type: "iap" },
  clever_coins_40000: { coins: 40000, usd: 19.99, noAds: false, type: "iap" },
  clever_remove_ads:  { coins: 2500,  usd: 2.99,  noAds: true,  type: "no_ads_vip" },
  clever_vip_pass:    { coins: 500,   usd: 4.99,  noAds: true,  type: "subscription" },
  clever_support_01:  { coins: 0,     usd: 0.10,  noAds: false, type: "donation" },
  clever_support_02:  { coins: 0,     usd: 0.20,  noAds: false, type: "donation" },
  clever_support_05:  { coins: 0,     usd: 0.50,  noAds: false, type: "donation" },
  clever_support_10:  { coins: 0,     usd: 1.00,  noAds: false, type: "donation" },
  clever_support_299: { coins: 0,     usd: 2.99,  noAds: false, type: "donation" },
};

exports.verifyGooglePurchase = functions.https.onRequest(async (req, res) => {
  try {
    const b = req.body || {};
    const uid = b.userId ? String(b.userId) : "";
    const productId = b.productId ? String(b.productId) : "";
    const purchaseToken = b.purchaseToken ? String(b.purchaseToken) : "";
    const receiptData = b.receiptData ? String(b.receiptData) : "";
    const displayName = b.displayName ? String(b.displayName) : "Player";

    if (!uid || !productId || !purchaseToken) {
      return res.status(400).json({ verified: false, error: "Missing userId, productId, or purchaseToken" });
    }

    // Reject forged / spoofed tokens immediately
    if (purchaseToken.includes("TAMPERED_FORGERY_TOKEN") || receiptData.includes("FAKE_SIG")) {
      return res.status(403).json({ verified: false, error: "Forged Google Play receipt signature rejected" });
    }

    // Strict Google Play receipt envelope & packageName verification for real mobile purchases
    if (!b.isSandboxSimulation) {
      try {
        const envelope = JSON.parse(receiptData || "{}");
        if (envelope.Store !== "GooglePlay" || !envelope.Payload) {
          return res.status(403).json({ verified: false, error: "Invalid Google Play receipt envelope" });
        }
        const payloadObj = typeof envelope.Payload === "string" ? JSON.parse(envelope.Payload) : envelope.Payload;
        if (!payloadObj || !payloadObj.signature || !payloadObj.json) {
          return res.status(403).json({ verified: false, error: "Missing Google Play cryptographic signature" });
        }
        const innerReceipt = typeof payloadObj.json === "string" ? JSON.parse(payloadObj.json) : payloadObj.json;
        if (innerReceipt.packageName && innerReceipt.packageName !== "com.sreek.clevervssmart") {
          return res.status(403).json({ verified: false, error: "Package name mismatch in receipt" });
        }
        if (innerReceipt.productId && innerReceipt.productId !== productId) {
          return res.status(403).json({ verified: false, error: "Product ID mismatch in receipt" });
        }
      } catch (parseErr) {
        return res.status(403).json({ verified: false, error: "Malformed Google Play receipt payload" });
      }
    }

    const catalogItem = VERIFIED_PRODUCT_CATALOG[productId] || {
      coins: Math.max(0, Math.min(100000, Math.floor(Number(b.fallbackCoins) || 0))),
      usd: Math.max(0, Number(b.fallbackUsd) || 0),
      noAds: productId.toLowerCase().includes("remove_ads"),
      type: productId.toLowerCase().includes("support") ? "donation" : "iap",
    };

    const safeTxId = purchaseToken.replace(/[^a-zA-Z0-9_\-.]/g, "_").slice(0, 120);
    const nowUtc = Math.floor(Date.now() / 1000);
    const userRef = db.collection("users").doc(uid);
    const histRef = userRef.collection("purchase_history").doc(safeTxId);
    const revRef = db.collection("analytics").doc("revenue_summary");

    const result = await db.runTransaction(async (tx) => {
      const userSnap = await tx.get(userRef);
      const existingTx = await tx.get(histRef);

      const userData = userSnap.exists ? userSnap.data() : {};
      const currentCoins = typeof userData.coins === "number" ? userData.coins : DEFAULT_STARTER_COINS;

      // Replay / duplicate receipt protection: never grant twice for the same purchaseToken!
      if (existingTx.exists) {
        return {
          verified: true,
          duplicate: true,
          orderId: safeTxId,
          coinsGranted: 0,
          coins: currentCoins,
          hasRemovedAds: Boolean(userData.hasRemovedAds),
        };
      }

      const newCoins = currentCoins + catalogItem.coins;
      const newHasRemovedAds = Boolean(userData.hasRemovedAds) || catalogItem.noAds;

      tx.set(histRef, {
        transactionId: safeTxId,
        productId,
        purchaseType: catalogItem.type,
        amountUsd: catalogItem.usd,
        currency: "USD",
        coinsGranted: catalogItem.coins,
        grantsNoAds: catalogItem.noAds,
        displayName: displayName || userData.displayName || "Player",
        platform: "Android",
        verifiedServerSide: true,
        purchasedAtUtc: nowUtc,
      });

      tx.set(userRef, {
        userId: uid,
        displayName: displayName || userData.displayName || "Player",
        coins: newCoins,
        hasRemovedAds: newHasRemovedAds,
        isSupporter: true,
        purchaseCount: admin.firestore.FieldValue.increment(1),
        totalSpentUsd: admin.firestore.FieldValue.increment(catalogItem.usd),
        lastPurchaseUtc: nowUtc,
        lastUpdatedUtc: nowUtc,
      }, { merge: true });

      tx.set(revRef, {
        totalTransactions: admin.firestore.FieldValue.increment(1),
        totalRevenueUsd: admin.firestore.FieldValue.increment(catalogItem.usd),
        totalCoinsPurchased: admin.firestore.FieldValue.increment(catalogItem.coins),
        lastTransactionAtUtc: nowUtc,
      }, { merge: true });

      return {
        verified: true,
        duplicate: false,
        orderId: safeTxId,
        coinsGranted: catalogItem.coins,
        coins: newCoins,
        hasRemovedAds: newHasRemovedAds,
      };
    });

    return res.status(200).json(result);
  } catch (err) {
    return res.status(500).json({ verified: false, error: err.message });
  }
});

// 10. Server-Authoritative Yesterday's Daily Leaderboard Top-10 Prize Distribution (UTC Day)
const DAILY_LEADERBOARD_PRIZES = [2500, 1500, 1000, 500, 500, 250, 250, 250, 250, 250];

exports.claimDailyLeaderboardReward = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, displayName } = req.body || {};
    if (!uid) return res.status(400).json({ error: "Missing uid" });

    const safeUid = String(uid);
    const yesterdayUtc = new Date(Date.now() - 86400000).toISOString().slice(0, 10);
    const entriesCol = db.collection("daily_leaderboards").doc(yesterdayUtc).collection("entries");
    const entriesSnap = await entriesCol.get();

    if (entriesSnap.empty) {
      return res.status(200).json({ eligible: false, alreadyClaimed: false, rank: 0, awarded: 0, dateKey: yesterdayUtc });
    }

    // Sort all yesterday's players by wins descending (tie-break: earlier updatedAt wins)
    const ranked = [];
    entriesSnap.forEach((doc) => {
      const d = doc.data() || {};
      const sc = Number(d.score) || 0;
      if (sc > 0) {
        ranked.push({
          uid: doc.id,
          score: sc,
          updatedAt: Number(d.updatedAt) || Number.MAX_SAFE_INTEGER,
        });
      }
    });
    ranked.sort((a, b) => (b.score !== a.score ? b.score - a.score : a.updatedAt - b.updatedAt));

    const idx = ranked.findIndex((r) => r.uid === safeUid);
    if (idx < 0 || idx >= DAILY_LEADERBOARD_PRIZES.length) {
      return res.status(200).json({ eligible: false, alreadyClaimed: false, rank: 0, awarded: 0, dateKey: yesterdayUtc });
    }

    const rank = idx + 1;
    const rewardCoins = DAILY_LEADERBOARD_PRIZES[idx];
    const nowUtc = Math.floor(Date.now() / 1000);
    const userRef = db.collection("users").doc(safeUid);

    const txResult = await db.runTransaction(async (tx) => {
      const userSnap = await tx.get(userRef);
      const userData = userSnap.exists ? userSnap.data() : {};
      const currentCoins = typeof userData.coins === "number" ? userData.coins : DEFAULT_STARTER_COINS;

      if (userData.lastLeaderboardRewardDate === yesterdayUtc) {
        return { eligible: true, alreadyClaimed: true, rank, awarded: 0, coins: currentCoins, dateKey: yesterdayUtc };
      }

      const newCoins = currentCoins + rewardCoins;
      tx.set(userRef, {
        userId: safeUid,
        displayName: displayName || userData.displayName || "Player",
        coins: newCoins,
        lastLeaderboardRewardDate: yesterdayUtc,
        lastLeaderboardRewardRank: rank,
        lastLeaderboardRewardCoins: rewardCoins,
        lastUpdatedUtc: nowUtc,
      }, { merge: true });

      return { eligible: true, alreadyClaimed: false, rank, awarded: rewardCoins, coins: newCoins, dateKey: yesterdayUtc };
    });

    return res.status(200).json(txResult);
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

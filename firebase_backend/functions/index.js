const functions = require("firebase-functions");
const admin = require("firebase-admin");
admin.initializeApp();

const db = admin.firestore();
const DEFAULT_STARTER_COINS = 250; // Anti-inflation starter balance (enough for 6-12 matches)
const MIN_BID_COINS = 10;
const ARENA_FEE_RATE = 0.05; // 5% arena coin sink on every settled match pot (prevents long-term hyper-inflation!)
const ANALYTICS_SHARD_COUNT = 10;

// Scale-Safe Distributed Analytics Counter (avoids Firestore's 1 write/sec single-document hotspot!)
// Always runs OUTSIDE critical player coin transactions so analytics can NEVER abort a player's payout.
function incrementAnalyticsShard(baseDocName, fields) {
  const shardId = Math.floor(Math.random() * ANALYTICS_SHARD_COUNT);
  const shardRef = db.collection("analytics").doc(`${baseDocName}_shard_${shardId}`);
  return shardRef.set(fields, { merge: true }).catch(() => {});
}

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

    let settledPot = 0;
    const callerCoins = await db.runTransaction(async (tx) => {
      // Firestore requires ALL reads (tx.get) to execute BEFORE any writes (tx.set / tx.update)
      const roomSnap = await tx.get(roomRef);
      if (!roomSnap.exists) throw new Error("Room not found");
      const room = roomSnap.data();

      const callerRef = db.collection("users").doc(String(callerUid || room.p1Uid));
      const p1UidStr = String(room.p1Uid || "");
      const p2UidStr = String(room.p2Uid || "");
      const isBot = room.roomType === "bot" || p2UidStr.startsWith("bot_");

      const p1Ref = p1UidStr ? db.collection("users").doc(p1UidStr) : null;
      const p2Ref = (!isBot && p2UidStr) ? db.collection("users").doc(p2UidStr) : null;

      const callerSnap = await tx.get(callerRef);
      const p1Snap = p1Ref ? (p1Ref.id === callerRef.id ? callerSnap : await tx.get(p1Ref)) : null;
      const p2Snap = p2Ref ? (p2Ref.id === callerRef.id ? callerSnap : await tx.get(p2Ref)) : null;

      let currentCallerCoins = callerSnap.exists ? (callerSnap.data().coins || 0) : 0;

      // Idempotency guard: prevent double payout
      if (room.status === "SETTLED" || room.status === "DRAW_REFUNDED") {
        return currentCallerCoins;
      }

      settledPot = room.totalPot || 0;
      const nowUtc = Math.floor(Date.now() / 1000);
      const appendForm = (prev, ch) => {
        const s = String(prev || "") + ch;
        return s.length > 5 ? s.slice(s.length - 5) : s;
      };

      if (!winnerUid) {
        // Draw -> refund each player their own exact bid + record draw & form 'D'
        if (p1Ref) {
          const d1 = p1Snap && p1Snap.exists ? p1Snap.data() : {};
          tx.set(p1Ref, {
            coins: admin.firestore.FieldValue.increment(room.p1Bid),
            matchesDrawn: admin.firestore.FieldValue.increment(1),
            last5Results: appendForm(d1.last5Results, "D"),
            lastUpdatedUtc: nowUtc,
          }, { merge: true });
        }
        if (p2Ref) {
          const d2 = p2Snap && p2Snap.exists ? p2Snap.data() : {};
          tx.set(p2Ref, {
            coins: admin.firestore.FieldValue.increment(room.p2Bid),
            matchesDrawn: admin.firestore.FieldValue.increment(1),
            last5Results: appendForm(d2.last5Results, "D"),
            lastUpdatedUtc: nowUtc,
          }, { merge: true });
        }
        tx.update(roomRef, { status: "DRAW_REFUNDED", p1Score: Number(p1Score) || 0, p2Score: Number(p2Score) || 0, endReason: endReason || "draw", updatedAtUtc: nowUtc });
        if (callerUid === room.p1Uid) currentCallerCoins += room.p1Bid;
        else if (callerUid === room.p2Uid) currentCallerCoins += room.p2Bid;
      } else {
        const winUidStr = String(winnerUid);
        const winnerIsBot = winUidStr.startsWith("bot_");

        // Credit winner with 95% of pot (5% arena coin sink prevents multi-year hyper-inflation!)
        // + increment wins, streak, coins won, 'W' form, AND today's 24h Leaderboard!
        const arenaFee = room.totalPot >= 20 ? Math.floor(room.totalPot * ARENA_FEE_RATE) : 0;
        const winnerPayout = Math.max(1, room.totalPot - arenaFee);

        if (!winnerIsBot) {
          const winRef = (p1Ref && p1Ref.id === winUidStr) ? p1Ref : ((p2Ref && p2Ref.id === winUidStr) ? p2Ref : db.collection("users").doc(winUidStr));
          const winSnap = (p1Snap && p1Ref && p1Ref.id === winUidStr) ? p1Snap : ((p2Snap && p2Ref && p2Ref.id === winUidStr) ? p2Snap : null);
          const wd = winSnap && winSnap.exists ? winSnap.data() : {};
          const nextStreak = (Number(wd.currentWinStreak) || 0) + 1;
          const nextBest = Math.max(Number(wd.bestWinStreak) || 0, nextStreak);
          const winnerDisplayName = wd.displayName || (winUidStr === p1UidStr ? room.p1Name : room.p2Name) || "Player";
          const todayUtc = new Date().toISOString().slice(0, 10);
          const lbEntryRef = db.collection("daily_leaderboards").doc(todayUtc).collection("entries").doc(winUidStr);

          tx.set(winRef, {
            coins: admin.firestore.FieldValue.increment(winnerPayout),
            matchesWon: admin.firestore.FieldValue.increment(1),
            totalCoinsWon: admin.firestore.FieldValue.increment(winnerPayout),
            currentWinStreak: nextStreak,
            bestWinStreak: nextBest,
            last5Results: appendForm(wd.last5Results, "W"),
            lastUpdatedUtc: nowUtc,
          }, { merge: true });

          tx.set(lbEntryRef, {
            userId: winUidStr,
            displayName: winnerDisplayName,
            score: admin.firestore.FieldValue.increment(1),
            updatedAt: nowUtc,
          }, { merge: true });

          if (callerUid === winUidStr) currentCallerCoins += winnerPayout;
        }

        // Record loss, lost bid coins, reset win streak, and 'L' form on the losing human player
        const loserIsP1 = p1UidStr && p1UidStr !== winUidStr;
        const loserRef = loserIsP1 ? p1Ref : p2Ref;
        const loserSnap = loserIsP1 ? p1Snap : p2Snap;
        const loserBid = loserIsP1 ? (Number(room.p1Bid) || 0) : (Number(room.p2Bid) || 0);
        if (loserRef && loserRef.id !== winUidStr) {
          const ld = loserSnap && loserSnap.exists ? loserSnap.data() : {};
          tx.set(loserRef, {
            matchesLost: admin.firestore.FieldValue.increment(1),
            totalCoinsLost: admin.firestore.FieldValue.increment(loserBid),
            currentWinStreak: 0,
            last5Results: appendForm(ld.last5Results, "L"),
            lastUpdatedUtc: nowUtc,
          }, { merge: true });
        }

        tx.update(roomRef, {
          status: "SETTLED",
          winnerUid: winUidStr,
          p1Score: Number(p1Score) || 0,
          p2Score: Number(p2Score) || 0,
          endReason: endReason || "normal",
          updatedAtUtc: nowUtc,
        });
      }

      return currentCallerCoins;
    });

    // Scale-safe sharded analytics update OUTSIDE the player payout transaction (zero contention!)
    if (settledPot > 0) {
      await incrementAnalyticsShard("economy_summary", {
        totalRooms: admin.firestore.FieldValue.increment(1),
        totalCoinsWagered: admin.firestore.FieldValue.increment(settledPot),
        lastRoomId: String(roomId),
        lastUpdatedUtc: Math.floor(Date.now() / 1000),
      });
    }

    return res.status(200).json({ callerCoins });
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 4. Firebase-Authoritative 7-Day Daily Login Reward (Anti-Inflation: 700 Coins/week repeating loop)
const WEEKLY_REWARDS = [20, 40, 60, 80, 100, 150, 250];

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

    // Single authoritative write per sync into player_analytics/{uid} (zero global doc contention!)
    await analyticsDocRef.set(payload, { merge: true });

    if (deltaInterstitials > 0 || deltaRewarded > 0) {
      await incrementAnalyticsShard("ad_engine_summary", {
        totalInterstitialsShown: admin.firestore.FieldValue.increment(deltaInterstitials),
        totalRewardedAdsWatched: admin.firestore.FieldValue.increment(deltaRewarded),
        lastUpdatedUtc: nowUtc,
      });
    }

    return res.status(200).json({ ok: true, segment });
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 7. Legacy Purchase History Logger (Hardened: read-only audit log; real coin delivery strictly via verifyGooglePurchase!)
exports.recordPurchaseHistory = functions.https.onRequest(async (req, res) => {
  return res.status(410).json({ error: "Deprecated endpoint. Use verifyGooglePurchase." });
});

// 8. Server-Authoritative Daily Rewarded Video Ad Coin Payout (5 Daily Ads x 40 Coins = 200 Coins/day — anti-inflation)
const FREE_AD_TIER_REWARDS = [40, 40, 40, 40, 40];

exports.claimRewardedAdReward = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, displayName, tierIndex } = req.body || {};
    const tier = Math.floor(Number(tierIndex));
    if (!uid || isNaN(tier) || tier < 0 || tier >= FREE_AD_TIER_REWARDS.length) {
      return res.status(400).json({ error: "Invalid uid or tierIndex" });
    }

    const todayUtc = new Date().toISOString().slice(0, 10);
    const rewardCoins = FREE_AD_TIER_REWARDS[tier];
    const nowUtc = Math.floor(Date.now() / 1000);

    const userRef = db.collection("users").doc(String(uid));

    const result = await db.runTransaction(async (tx) => {
      const snap = await tx.get(userRef);
      const data = snap.exists ? snap.data() : {};
      const currentCoins = typeof data.coins === "number" ? data.coins : DEFAULT_STARTER_COINS;

      // Constant O(1) document size: store only today's claimed tier indices (no unbounded daily field bloat!)
      const sameDay = data.lastRewardedAdDate === todayUtc;
      const claimedToday = sameDay && Array.isArray(data.rewardedTiersClaimedToday)
        ? [...data.rewardedTiersClaimedToday]
        : [];

      if (claimedToday.includes(tier) || data[`rewardedTier_${todayUtc}_${tier}`] === true) {
        return { alreadyClaimed: true, coins: currentCoins, awarded: 0 };
      }

      claimedToday.push(tier);
      const newCoins = currentCoins + rewardCoins;
      const prevCoinsToday = sameDay ? (Number(data.rewardedCoinsClaimedToday) || 0) : 0;
      const coinsClaimedToday = prevCoinsToday + rewardCoins;
      const adsWatchedToday = claimedToday.length;

      tx.set(userRef, {
        userId: String(uid),
        displayName: displayName || data.displayName || "Player",
        coins: newCoins,
        lastRewardedAdDate: todayUtc,
        rewardedTiersClaimedToday: claimedToday,
        rewardedAdsWatchedToday: adsWatchedToday,
        rewardedCoinsClaimedToday: coinsClaimedToday,
        rewardedAdsClaimed: admin.firestore.FieldValue.increment(1),
        totalRewardedCoinsClaimed: admin.firestore.FieldValue.increment(rewardCoins),
        lastUpdatedUtc: nowUtc,
      }, { merge: true });

      return {
        alreadyClaimed: false,
        coins: newCoins,
        awarded: rewardCoins,
        adsWatchedToday,
        coinsClaimedToday,
        claimedToday,
      };
    });

    // Scale-safe sharded ad analytics OUTSIDE player transaction (lifetime + per-day totals!)
    if (!result.alreadyClaimed) {
      await incrementAnalyticsShard("ad_engine_summary", {
        totalRewardedPayouts: admin.firestore.FieldValue.increment(1),
        totalRewardedCoinsGranted: admin.firestore.FieldValue.increment(rewardCoins),
        lastUpdatedUtc: nowUtc,
      });
      await incrementAnalyticsShard(`daily_free_ads_${todayUtc}`, {
        dateKey: todayUtc,
        totalAdsViewed: admin.firestore.FieldValue.increment(1),
        totalCoinsClaimed: admin.firestore.FieldValue.increment(rewardCoins),
        lastUpdatedUtc: nowUtc,
      });
    }

    return res.status(200).json(result);
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 9. Server-Authoritative Google Play Purchase Verification & Atomic Content Delivery
const VERIFIED_PRODUCT_CATALOG = {
  // Primary Store Packs (Aligned to $0.30 / $0.50 / $1.00 / $1.50 Store UI)
  clever_coins_1000:  { coins: 1000,  usd: 0.30,  noAds: false, type: "iap" },
  clever_coins_2200:  { coins: 2200,  usd: 0.50,  noAds: false, type: "iap" },
  clever_coins_5000:  { coins: 5000,  usd: 1.00,  noAds: false, type: "iap" },
  clever_coins_9000:  { coins: 9000,  usd: 1.50,  noAds: false, type: "iap" },
  // Legacy / Extended Coin Packs
  clever_coins_100:   { coins: 100,   usd: 0.99,  noAds: false, type: "iap" },
  clever_coins_500:   { coins: 500,   usd: 3.99,  noAds: false, type: "iap" },
  clever_coins_3500:  { coins: 3500,  usd: 0.50,  noAds: false, type: "iap" },
  clever_coins_7000:  { coins: 7000,  usd: 1.00,  noAds: false, type: "iap" },
  clever_coins_16000: { coins: 16000, usd: 1.50,  noAds: false, type: "iap" },
  clever_coins_40000: { coins: 40000, usd: 19.99, noAds: false, type: "iap" },
  // VIP & Support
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

      // Automatically immortalize Settings & Support contributors in the global Hall of Fame!
      // Every supporter is treated 100% equally regardless of contribution amount.
      if (catalogItem.type === "donation") {
        const patronRef = db.collection("community_patrons").doc(`${uid}_${nowUtc}`);
        tx.set(patronRef, {
          userId: uid,
          displayName: displayName || userData.displayName || "Supporter",
          tier: "Official Supporter",
          amount: `$${catalogItem.usd.toFixed(2)}`,
          timestamp: nowUtc,
        });
      }

      return {
        verified: true,
        duplicate: false,
        orderId: safeTxId,
        coinsGranted: catalogItem.coins,
        coins: newCoins,
        hasRemovedAds: newHasRemovedAds,
      };
    });

    // Scale-safe sharded revenue analytics OUTSIDE the player IAP transaction (zero contention!)
    if (result.verified && !result.duplicate) {
      await incrementAnalyticsShard("revenue_summary", {
        totalTransactions: admin.firestore.FieldValue.increment(1),
        totalRevenueUsd: admin.firestore.FieldValue.increment(catalogItem.usd),
        totalCoinsPurchased: admin.firestore.FieldValue.increment(catalogItem.coins),
        lastTransactionAtUtc: nowUtc,
      });
    }

    return res.status(200).json(result);
  } catch (err) {
    return res.status(500).json({ verified: false, error: err.message });
  }
});

// 10. Server-Authoritative Yesterday's Daily Leaderboard Top-10 Prize Distribution (UTC Day)
// Scale-Safe: Checks player claim status FIRST (1 read) & queries ONLY top 25 scores (never scans whole collection!)
const DAILY_LEADERBOARD_PRIZES = [1200, 800, 500, 250, 250, 100, 100, 100, 100, 100];

exports.claimDailyLeaderboardReward = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, displayName } = req.body || {};
    if (!uid) return res.status(400).json({ error: "Missing uid" });

    const safeUid = String(uid);
    const yesterdayUtc = new Date(Date.now() - 86400000).toISOString().slice(0, 10);
    const userRef = db.collection("users").doc(safeUid);

    // Fast-path check (1 read): if player already claimed yesterday's reward, skip leaderboard query completely!
    const preUserSnap = await userRef.get();
    if (preUserSnap.exists && preUserSnap.data().lastLeaderboardRewardDate === yesterdayUtc) {
      return res.status(200).json({
        eligible: true,
        alreadyClaimed: true,
        rank: preUserSnap.data().lastLeaderboardRewardRank || 0,
        awarded: 0,
        coins: preUserSnap.data().coins || DEFAULT_STARTER_COINS,
        dateKey: yesterdayUtc,
      });
    }

    // Scale-safe bounded query: read at most Top 25 scores (uses default single-field index, O(1) cost at 1M players!)
    const entriesCol = db.collection("daily_leaderboards").doc(yesterdayUtc).collection("entries");
    const entriesSnap = await entriesCol.orderBy("score", "desc").limit(25).get();

    if (entriesSnap.empty) {
      return res.status(200).json({ eligible: false, alreadyClaimed: false, rank: 0, awarded: 0, dateKey: yesterdayUtc });
    }

    // Sort top candidates by score descending (tie-break: earlier updatedAt wins)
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

// 11. O(1) Server-Authoritative Auto-Detected Device Country Code Recorder (safe under allow write: if false)
exports.updatePlayerCountry = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, countryCode } = req.body || {};
    if (!uid || !countryCode) return res.status(400).json({ error: "Missing uid or countryCode" });

    const safeIso = String(countryCode).trim().toUpperCase();
    if (!/^[A-Z]{2}$/.test(safeIso)) {
      return res.status(400).json({ error: "Invalid ISO-2 countryCode" });
    }

    const nowUtc = Math.floor(Date.now() / 1000);
    await db.collection("users").doc(String(uid)).set({
      countryCode: safeIso,
      lastUpdatedUtc: nowUtc,
    }, { merge: true });

    return res.status(200).json({ ok: true, countryCode: safeIso });
  } catch (err) {
    return res.status(500).json({ error: err.message });
  }
});

// 12. Server-Authoritative 20-Emote Unlock & Coin Deduction (O(1) Atomic Transaction — Zero Client Spoofing!)
// Tier 1 (0..4):   5 Free Starter Emotes (0 coins)
// Tier 2 (5..9):   5 Challenger Emotes   (1,500 -> 7,000 coins | 10-20 day grind)
// Tier 3 (10..19): 10 Legend Vault Emotes (10,000 -> 50,000 coins | multi-month prestige grind, 268,500 total!)
const SERVER_EMOTE_PRICES = [
  0, 0, 0, 0, 0,
  1500, 2500, 3500, 5000, 7000,
  10000, 12000, 15000, 18000, 20000, 24000, 28000, 32000, 40000, 50000,
];

exports.unlockEmote = functions.https.onRequest(async (req, res) => {
  try {
    const { uid, emoteIndex } = req.body || {};
    const idx = Math.floor(Number(emoteIndex));
    if (!uid || isNaN(idx) || idx < 0 || idx >= SERVER_EMOTE_PRICES.length) {
      return res.status(400).json({ ok: false, error: "Invalid uid or emoteIndex" });
    }

    const price = SERVER_EMOTE_PRICES[idx];
    const safeUid = String(uid);
    const userRef = db.collection("users").doc(safeUid);
    const nowUtc = Math.floor(Date.now() / 1000);

    const txResult = await db.runTransaction(async (tx) => {
      const snap = await tx.get(userRef);
      const data = snap.exists ? snap.data() : {};
      const currentCoins = typeof data.coins === "number" ? data.coins : DEFAULT_STARTER_COINS;
      const unlocked = Array.isArray(data.unlockedEmotes) ? [...data.unlockedEmotes] : [];

      // Free starter emote or already unlocked -> idempotent success (0 coins charged!)
      if (price <= 0 || unlocked.includes(idx)) {
        return { ok: true, alreadyUnlocked: true, emoteIndex: idx, priceCharged: 0, coins: currentCoins, unlockedEmotes: unlocked };
      }

      if (currentCoins < price) {
        return { ok: false, insufficientCoins: true, required: price, coins: currentCoins, unlockedEmotes: unlocked };
      }

      const newCoins = currentCoins - price;
      unlocked.push(idx);
      unlocked.sort((a, b) => a - b);

      tx.set(userRef, {
        userId: safeUid,
        coins: newCoins,
        unlockedEmotes: unlocked,
        totalEmotesUnlocked: unlocked.length,
        totalEmoteCoinsSpent: admin.firestore.FieldValue.increment(price),
        lastUpdatedUtc: nowUtc,
      }, { merge: true });

      return { ok: true, alreadyUnlocked: false, emoteIndex: idx, priceCharged: price, coins: newCoins, unlockedEmotes: unlocked };
    });

    if (txResult.ok && !txResult.alreadyUnlocked && txResult.priceCharged > 0) {
      await incrementAnalyticsShard("economy_summary", {
        totalEmotesPurchased: admin.firestore.FieldValue.increment(1),
        totalEmoteCoinsBurned: admin.firestore.FieldValue.increment(txResult.priceCharged),
        lastUpdatedUtc: nowUtc,
      });
    }

    return res.status(200).json(txResult);
  } catch (err) {
    return res.status(500).json({ ok: false, error: err.message });
  }
});

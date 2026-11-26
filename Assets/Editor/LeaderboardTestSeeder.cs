#if UNITY_EDITOR
using System;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace CleverVsSmart.Editor
{
    /// <summary>
    /// 1-click Editor tool to seed (or clear) 20 realistic test players into your live Firebase Firestore
    /// Daily Leaderboard (daily_leaderboards/{today}/entries/) so you can immediately test scrolling
    /// Top 10 rankings + your own player standing!
    /// </summary>
    public static class LeaderboardTestSeeder
    {
        private const string FirebaseProjectId = "smartvsclever";

        private static readonly (string id, string name, int wins)[] TestPlayers =
        {
            ("seed_player_01", "Aarav_Pro",     29),
            ("seed_player_02", "Meera_Clever",  26),
            ("seed_player_03", "Ryu_Ken",       24),
            ("seed_player_04", "Vikram_99",     21),
            ("seed_player_05", "Zoya_Smart",    19),
            ("seed_player_06", "Karan_Blitz",   17),
            ("seed_player_07", "Elena_Star",    16),
            ("seed_player_08", "Kabir_King",    15),
            ("seed_player_09", "Priya_Wins",    13),
            ("seed_player_10", "Liam_Tactix",   12),
            ("seed_player_11", "Dev_Master",    11),
            ("seed_player_12", "Ananya_GG",     10),
            ("seed_player_13", "Sora_Nova",      9),
            ("seed_player_14", "Rohan_X",        8),
            ("seed_player_15", "Maya_Grid",      7),
            ("seed_player_16", "Arjun_Ace",      6),
            ("seed_player_17", "Nikhil_OP",      5),
            ("seed_player_18", "Chloe_V",        4),
            ("seed_player_19", "Toby_Snap",      3),
            ("seed_player_20", "Sam_Rookie",     2)
        };

        [MenuItem("Tools/CleverVsSmart/Seed 20 Test Players to Firebase")]
        public static async void Seed20PlayersToFirebase()
        {
            string dateKey = DateTime.UtcNow.ToString("yyyy-MM-dd");
            long nowTs = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            int okCount = 0;

            Debug.Log($"<color=#00E5FF>[LeaderboardTestSeeder] Pushing 20 test players to Firestore daily_leaderboards/{dateKey}/entries...</color>");

            foreach (var p in TestPlayers)
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{FirebaseProjectId}/databases/(default)/documents/daily_leaderboards/{dateKey}/entries/{p.id}";
                string jsonBody = $"{{\"fields\":{{" +
                                  $"\"userId\":{{\"stringValue\":\"{p.id}\"}}," +
                                  $"\"displayName\":{{\"stringValue\":\"{p.name}\"}}," +
                                  $"\"score\":{{\"integerValue\":\"{p.wins}\"}}," +
                                  $"\"updatedAt\":{{\"integerValue\":\"{nowTs}\"}}" +
                                  $"}}}}";

                using (var req = new UnityWebRequest(url, "PATCH"))
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonBody));
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.SetRequestHeader("Content-Type", "application/json");
                    req.timeout = 8;

                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();

                    if (req.result == UnityWebRequest.Result.Success)
                    {
                        okCount++;
                    }
                    else
                    {
                        Debug.LogWarning($"[LeaderboardTestSeeder] Failed for {p.name}: {req.responseCode} - {req.error}");
                    }
                }
            }

            Debug.Log($"<color=#00FF88><b>[LeaderboardTestSeeder] Done! Seeded {okCount}/20 players into Firebase ({dateKey}). Hit Play and open Leaderboard to see Top 10 + your standing scroll!</b></color>");
        }

        [MenuItem("Tools/CleverVsSmart/Clear 20 Test Players from Firebase")]
        public static async void Clear20PlayersFromFirebase()
        {
            string dateKey = DateTime.UtcNow.ToString("yyyy-MM-dd");
            int deleted = 0;

            foreach (var p in TestPlayers)
            {
                string url = $"https://firestore.googleapis.com/v1/projects/{FirebaseProjectId}/databases/(default)/documents/daily_leaderboards/{dateKey}/entries/{p.id}";
                using (var req = UnityWebRequest.Delete(url))
                {
                    req.timeout = 8;
                    var op = req.SendWebRequest();
                    while (!op.isDone) await Task.Yield();
                    if (req.result == UnityWebRequest.Result.Success) deleted++;
                }
            }

            Debug.Log($"<color=#FFCC00><b>[LeaderboardTestSeeder] Cleared {deleted} seeded test players from Firebase ({dateKey}).</b></color>");
        }
    }
}
#endif

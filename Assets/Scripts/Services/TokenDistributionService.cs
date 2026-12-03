using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;
using CleverVsSmart.Model;
using System.Collections.Generic;
using UnityEngine;

namespace CleverVsSmart.Services
{
    public class TokenDistributionService
    {
        /// <summary>
        /// Generates a randomized pool of tokens summing up to count (default 25).
        /// Varies token counts dynamically every match while maintaining competitive game balance.
        /// </summary>
        public static List<TokenType> GenerateTokenPool(int count = 25, int seed = -1)
        {
            var rnd = seed != -1 ? new System.Random(seed) : new System.Random();

            // Dynamic randomized distribution for 25 vertices:
            // Skull Traps (-1): 3 to 5 (higher tension & risk/reward)
            // Star Multipliers (2x): 1 to 3
            // Gems (+2): 5 to 6 (high-value swing tokens)
            // Coins (+1): remainder to make the total exactly count (11 to 16)
            int skullCount = rnd.Next(3, 6);       // 3, 4, or 5
            int starCount = rnd.Next(1, 4);        // 1, 2, or 3
            int gemCount = rnd.Next(5, 7);         // 5 or 6

            int coinCount = count - (skullCount + starCount + gemCount);
            if (coinCount < 1)
            {
                coinCount = 1;
                gemCount = count - (skullCount + starCount + 1);
            }

            var pool = new List<TokenType>(count);
            for (int i = 0; i < coinCount; i++) pool.Add(TokenType.PlusOne);
            for (int i = 0; i < gemCount; i++) pool.Add(TokenType.PlusTwo);
            for (int i = 0; i < starCount; i++) pool.Add(TokenType.DoubleBonus);
            for (int i = 0; i < skullCount; i++) pool.Add(TokenType.SkullTrap);

            // Fisher-Yates shuffle
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int k = rnd.Next(0, i + 1);
                var temp = pool[i];
                pool[i] = pool[k];
                pool[k] = temp;
            }

            Debug.Log($"[TokenDistributionService] Generated {pool.Count} Tokens for 25 Vertices: " +
                      $"{coinCount} Coins (+1), {gemCount} Gems (+2), {starCount} Stars (2x), {skullCount} Skull Traps (-1)");

            return pool;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace CleverVsSmart.AI
{
    [Serializable]
    public class BotPersona
    {
        public string DisplayName;
        public string CountryCode;
        public string CountryFlag;
        public int Level;
        public int BasePingMs;

        public BotPersona(string name, string code, string flag, int level, int basePing)
        {
            DisplayName = name;
            CountryCode = code;
            CountryFlag = flag;
            Level = level;
            BasePingMs = basePing;
        }
    }

    /// <summary>
    /// Database of realistic player identities for seamless ghost matchmaking.
    /// Employs natural, diverse gamer tags and international player profiles.
    /// </summary>
    public static class BotPersonaDatabase
    {
        private static readonly List<(string Code, string Flag)> Countries = new List<(string, string)>
        {
            ("US", "[US]"),
            ("UK", "[UK]"),
            ("IN", "[IN]"),
            ("BR", "[BR]"),
            ("DE", "[DE]"),
            ("JP", "[JP]"),
            ("CA", "[CA]"),
            ("FR", "[FR]"),
            ("ES", "[ES]"),
            ("AU", "[AU]"),
            ("IT", "[IT]"),
            ("KR", "[KR]"),
            ("MX", "[MX]")
        };

        private static readonly string[] Names = new string[]
        {
            "Alex_Miller92", "ShadowGamer", "Lucas_Silva", "NeonKnight", "Kiran_K",
            "PixelPanda", "Ezio_99", "Liam_V", "CyberFox", "Sarah_T",
            "ApexRider", "NovaStrike", "Mateo_X", "Chloe_99", "Zack_Attack",
            "Oliver_P", "Sophia_Star", "Kai_Phoenix", "Viper_07", "GhostRider",
            "Elena_R", "ThunderBolt", "Ryu_Ken", "AlphaWolf", "Stella_G",
            "FrostBite", "Max_Power", "Zero_Cool", "BlueDragon", "Samurai_Jack",
            "AeroGlide", "IronClad", "SpeedyGonz", "DarkMatter", "Blaze_99",
            "TitanPulse", "SilentEcho", "Vortex_7", "SwiftBlade", "CosmoDiver",
            "Echo_Fox", "SolarFlare", "Quantum_X", "AeroStrike", "HyperGamer",
            "Luna_Eclipse", "Rogue_One", "Omega_Zero", "StarLord_88", "WildCard"
        };

        public static BotPersona GenerateRandomPersona()
        {
            string name = Names[UnityEngine.Random.Range(0, Names.Length)];
            
            // 40% chance to append random 2 digits to mimic real online handles
            if (UnityEngine.Random.value < 0.4f && !name.Contains("_") && !char.IsDigit(name[name.Length - 1]))
            {
                name += UnityEngine.Random.Range(10, 99).ToString();
            }

            var (code, flag) = Countries[UnityEngine.Random.Range(0, Countries.Count)];
            int level = UnityEngine.Random.Range(4, 19);
            int basePing = UnityEngine.Random.Range(42, 74); // Realistic 42ms - 74ms

            return new BotPersona(name, code, flag, level, basePing);
        }
    }
}

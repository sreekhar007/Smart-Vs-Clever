using UnityEngine;

namespace CleverVsSmart.Presentation.UI
{
    /// <summary>
    /// Holds the sliced Rules Atlas sprites for GameRulesModal.
    /// Auto-populated at Assets/Resources/RulesModalSkin.asset by RulesSkinAutoLinker so it works in Editor & Android/iOS builds.
    /// </summary>
    [CreateAssetMenu(fileName = "RulesModalSkin", menuName = "CleverVsSmart/Rules Modal Skin")]
    public class RulesModalSkin : ScriptableObject
    {
        [Header("Window Chrome")]
        public Sprite windowFrame;
        public Sprite headerRibbon;
        public Sprite closeButton;
        public Sprite gotItButton;
        public Sprite ruleCardBg;

        [Header("4 Rule Title Banners")]
        public Sprite banner1Blue;
        public Sprite banner2Orange;
        public Sprite banner3Green;
        public Sprite banner4Purple;

        [Header("4 Rule Icons")]
        public Sprite icon1Teams;
        public Sprite icon2Turns;
        public Sprite icon3Squares;
        public Sprite icon4Boosts;
    }
}

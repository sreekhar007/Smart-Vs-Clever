using System;
using System.Collections.Generic;
using UnityEngine;

namespace CleverVsSmart.Presentation.UI
{
    [Serializable]
    public class EmoteItemData
    {
        public string emoteName = "Emote";
        public Sprite stickerSprite;
        public int coinCost = 0; // 0 = Free starter emote
    }

    /// <summary>
    /// Stores your illustrated Emote stickers and coin prices (5 Free + 5 Coin-Unlockable).
    /// Auto-populated at Assets/Resources/EmoteCatalog.asset from Assets/Emotes/.
    /// </summary>
    [CreateAssetMenu(fileName = "EmoteCatalog", menuName = "CleverVsSmart/Emote Catalog")]
    public class EmoteCatalog : ScriptableObject
    {
        public List<EmoteItemData> emotes = new List<EmoteItemData>();
    }
}

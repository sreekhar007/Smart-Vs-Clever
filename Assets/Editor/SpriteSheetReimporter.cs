using UnityEditor;
using UnityEngine;

namespace CleverVsSmart.Editor
{
    public static class SpriteSheetReimporter
    {
        [MenuItem("Tools/Fix Corrupted Home Screen Sprites")]
        public static void ForceReimport()
        {
            string assetPath = "Assets/CleverVsSmart_asserts/Smart vs Clever Game UI Sprite Sheet (1).png";
            Debug.Log($"[Fixer] Force re-importing {assetPath} to repair corrupted virtual artifact...");
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log("[Fixer] Sprite sheet successfully re-imported!");
        }
    }
}

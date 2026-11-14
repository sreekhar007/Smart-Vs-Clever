using CleverVsSmart.Core.Enums;
using CleverVsSmart.Model;
using TMPro;
using UnityEngine;

namespace CleverVsSmart.Presentation
{
    public class TokenRadarView : MonoBehaviour
    {
        [Header("Count TextMeshPro Labels")]
        [SerializeField] private TMP_Text plusOneCountText;
        [SerializeField] private TMP_Text plusTwoCountText;
        [SerializeField] private TMP_Text doubleBonusCountText;
        [SerializeField] private TMP_Text skullTrapCountText;

        private GridBoardModel _gridModel;

        public void Initialize(GridBoardModel gridModel)
        {
            _gridModel = gridModel;
            if (_gridModel != null)
            {
                _gridModel.OnVertexStateChanged += HandleVertexStateChanged;
            }
            RefreshRadar();
        }

        private void OnDestroy()
        {
            if (_gridModel != null)
            {
                _gridModel.OnVertexStateChanged -= HandleVertexStateChanged;
            }
        }

        private void HandleVertexStateChanged(int u, int v, TokenType token, VertexState state, int pointDelta)
        {
            RefreshRadar();
        }

        public void RefreshRadar()
        {
            if (_gridModel == null) return;

            int plusOne = _gridModel.CountRemainingHiddenTokens(TokenType.PlusOne);
            int plusTwo = _gridModel.CountRemainingHiddenTokens(TokenType.PlusTwo);
            int doubleBonus = _gridModel.CountRemainingHiddenTokens(TokenType.DoubleBonus);
            int skullTrap = _gridModel.CountRemainingHiddenTokens(TokenType.SkullTrap);

            if (plusOneCountText != null) plusOneCountText.text = plusOne.ToString();
            if (plusTwoCountText != null) plusTwoCountText.text = plusTwo.ToString();
            if (doubleBonusCountText != null) doubleBonusCountText.text = doubleBonus.ToString();
            if (skullTrapCountText != null) skullTrapCountText.text = skullTrap.ToString();
        }
    }
}

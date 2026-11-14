using CleverVsSmart.Core.Enums;
using CleverVsSmart.Model;

namespace CleverVsSmart.Commands
{
    public class RotateTileCommand : ICommand
    {
        private readonly GridBoardModel _grid;
        private readonly int _x;
        private readonly int _y;
        private readonly RotationDirection _direction;
        private readonly PlayerId _player;

        public int X => _x;
        public int Y => _y;
        public RotationDirection Direction => _direction;
        public PlayerId Player => _player;

        public RotateTileCommand(GridBoardModel grid, int x, int y, RotationDirection direction, PlayerId player = PlayerId.Smart)
        {
            _grid = grid;
            _x = x;
            _y = y;
            _direction = direction;
            _player = player;
        }

        public bool Execute()
        {
            if (_grid == null) return false;
            return _grid.RotateTile(_x, _y, _direction);
        }

        public void Undo()
        {
            if (_grid == null) return;
            var reverse = _direction == RotationDirection.Clockwise 
                ? RotationDirection.CounterClockwise 
                : RotationDirection.Clockwise;
            _grid.RotateTile(_x, _y, reverse);
        }
    }
}

using CleverVsSmart.Core.Enums;
using CleverVsSmart.Core.Interfaces;

namespace CleverVsSmart.Model
{
    public class TilePieceModel : ITileModel
    {
        public int X { get; }
        public int Y { get; }
        public TileOrientation Orientation { get; private set; }

        public TilePieceModel(int x, int y, TileOrientation initialOrientation)
        {
            X = x;
            Y = y;
            Orientation = initialOrientation;
        }

        public void Rotate(RotationDirection direction)
        {
            int current = (int)Orientation;
            if (direction == RotationDirection.Clockwise)
            {
                current = (current + 3) % 4; // Decrements orientation / -90 deg Z angle
            }
            else
            {
                current = (current + 1) % 4; // Increments orientation / +90 deg Z angle
            }
            Orientation = (TileOrientation)current;
        }

        public void SetOrientationDirect(TileOrientation orientation)
        {
            Orientation = orientation;
        }
    }
}

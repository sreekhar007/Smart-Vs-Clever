namespace CleverVsSmart.Core.Enums
{
    public enum PlayerId : byte
    {
        Smart = 0,   // Player 1 (Blue)
        Clever = 1   // Player 2 (Orange/Red)
    }

    public enum TokenType : byte
    {
        PlusOne,        // Standard +1 point
        PlusTwo,        // Rare +2 points
        DoubleBonus,    // 2x Multiplier
        SkullTrap,      // -2 Danger Penalty
        UsedTrap        // -1 Hazard after claim
    }

    public enum VertexState : byte
    {
        Hidden,         // Shown as wooden '?' stud
        Revealed,       // Active claimed state (+1, +2, etc.)
        UsedHazard      // Converted to -1 trap
    }

    public enum TileOrientation : byte
    {
        NorthEast = 0,  // 0 deg: Corner at South-West pointing North-East
        NorthWest = 1,  // 90 deg: Corner at South-East pointing North-West
        SouthWest = 2,  // 180 deg: Corner at North-East pointing South-West
        SouthEast = 3   // 270 deg: Corner at North-West pointing South-East
    }

    public enum RotationDirection : byte
    {
        Clockwise,
        CounterClockwise
    }
}

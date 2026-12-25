namespace ClassicUO.Game.UI.Gumps;

public enum GridSortMode
{
    GraphicAndHue = 0,
    Name = 1,
    Layer = 2,

    /// <summary>Heaviest first; items whose weight is unknown go last</summary>
    Weight = 3
}
namespace Ballast.Core.Visualization;

/// <summary>
/// Axis-aligned rectangle in treemap pixel space. Plain Core type so the layout
/// math stays free of UI dependencies; the App layer converts to its own geometry.
/// </summary>
public readonly record struct TreemapRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Half-open containment (bottom/right edges excluded) so adjacent tiles don't double-hit.</summary>
    public bool Contains(double px, double py) =>
        px >= X && px < Right && py >= Y && py < Bottom;

    public TreemapRect Deflate(double dx, double dy) => new(
        X + dx,
        Y + dy,
        Math.Max(0, Width - (2 * dx)),
        Math.Max(0, Height - (2 * dy)));
}

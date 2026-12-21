namespace WeatherDashboard.Core;

public sealed record HitRegion(
    float X,
    float Y,
    float Width,
    float Height,
    DashboardHitAction Action,
    int PayloadIndex = -1,
    string? PayloadText = null)
{
    public bool Contains(float px, float py)
        => px >= X && px <= X + Width && py >= Y && py <= Y + Height;
}

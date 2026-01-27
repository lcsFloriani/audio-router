namespace AudioRouter.Models;

public enum LatencyMode
{
    Low,      // ~30ms - May cause glitches on slower systems
    Medium,   // ~50ms - Good balance (default)
    High      // ~100ms - Most stable, higher delay
}

public static class LatencySettings
{
    public static (int outputLatencyMs, int bufferMs) GetSettings(LatencyMode mode)
    {
        return mode switch
        {
            LatencyMode.Low => (20, 200),
            LatencyMode.Medium => (50, 500),
            LatencyMode.High => (100, 1000),
            _ => (50, 500)
        };
    }

    public static string GetDescription(LatencyMode mode)
    {
        return mode switch
        {
            LatencyMode.Low => "Low (~30ms) - May cause glitches",
            LatencyMode.Medium => "Medium (~50ms) - Recommended",
            LatencyMode.High => "High (~100ms) - Most stable",
            _ => "Medium"
        };
    }
}

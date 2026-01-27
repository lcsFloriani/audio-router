namespace AudioRouter.Models;

public class RoutingProfile
{
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime ModifiedAt { get; set; } = DateTime.Now;
    
    /// <summary>
    /// List of source device IDs that should be selected
    /// </summary>
    public List<string> SourceDeviceIds { get; set; } = new();
    
    /// <summary>
    /// List of destination device IDs that should be selected
    /// </summary>
    public List<string> DestinationDeviceIds { get; set; } = new();

    /// <summary>
    /// Volume settings per source device (device ID -> volume 0.0-1.0)
    /// </summary>
    public Dictionary<string, float> SourceVolumes { get; set; } = new();

    /// <summary>
    /// Mute state per source device (device ID -> is muted)
    /// </summary>
    public Dictionary<string, bool> SourceMuted { get; set; } = new();

    /// <summary>
    /// Master volume (0.0-1.0)
    /// </summary>
    public float MasterVolume { get; set; } = 1.0f;

    /// <summary>
    /// Latency mode setting
    /// </summary>
    public LatencyMode LatencyMode { get; set; } = LatencyMode.Medium;
}

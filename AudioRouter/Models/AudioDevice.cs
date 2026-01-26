using NAudio.CoreAudioApi;

namespace AudioRouter.Models;

/// <summary>
/// Represents an audio output device
/// </summary>
public class AudioDevice
{
    public string Id { get; init; } = string.Empty;
    public string FriendlyName { get; init; } = string.Empty;
    public string DeviceName { get; init; } = string.Empty;
    public bool IsDefault { get; init; }
    public DeviceState State { get; init; }
    public MMDevice? MMDevice { get; init; }

    public override string ToString() => FriendlyName;

    public override bool Equals(object? obj)
    {
        if (obj is AudioDevice other)
            return Id == other.Id;
        return false;
    }

    public override int GetHashCode() => Id.GetHashCode();
}

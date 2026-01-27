using CommunityToolkit.Mvvm.ComponentModel;
using AudioRouter.Models;

namespace AudioRouter.ViewModels;

/// <summary>
/// ViewModel for an audio device that can be selected as a routing source
/// </summary>
public partial class SourceDeviceViewModel : ObservableObject
{
    public AudioDevice Device { get; }

    public string Id => Device.Id;
    public string FriendlyName => Device.FriendlyName;
    public string DeviceName => Device.DeviceName;
    public bool IsDefault => Device.IsDefault;
    public bool IsInputDevice => Device.IsInputDevice;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private float _audioLevel;

    /// <summary>
    /// Volume level from 0.0 to 1.0 (default 1.0 = 100%)
    /// </summary>
    [ObservableProperty]
    private float _volume = 1.0f;

    /// <summary>
    /// Volume as percentage (0-100) for display
    /// </summary>
    public int VolumePercent
    {
        get => (int)(Volume * 100);
        set => Volume = value / 100f;
    }

    /// <summary>
    /// Whether the source is muted
    /// </summary>
    [ObservableProperty]
    private bool _isMuted;

    /// <summary>
    /// Effective volume considering mute state
    /// </summary>
    public float EffectiveVolume => IsMuted ? 0f : Volume;

    public SourceDeviceViewModel(AudioDevice device)
    {
        Device = device;
    }

    public void UpdateLevel(float level)
    {
        AudioLevel = level;
    }

    partial void OnVolumeChanged(float value)
    {
        OnPropertyChanged(nameof(VolumePercent));
        OnPropertyChanged(nameof(EffectiveVolume));
    }

    partial void OnIsMutedChanged(bool value)
    {
        OnPropertyChanged(nameof(EffectiveVolume));
    }
}

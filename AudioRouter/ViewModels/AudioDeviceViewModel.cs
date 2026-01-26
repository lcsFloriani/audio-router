using CommunityToolkit.Mvvm.ComponentModel;
using AudioRouter.Models;

namespace AudioRouter.ViewModels;

/// <summary>
/// ViewModel for an audio device that can be selected as a routing destination
/// </summary>
public partial class AudioDeviceViewModel : ObservableObject
{
    public AudioDevice Device { get; }

    public string Id => Device.Id;
    public string FriendlyName => Device.FriendlyName;
    public string DeviceName => Device.DeviceName;
    public bool IsDefault => Device.IsDefault;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private float _audioLevel;

    [ObservableProperty]
    private bool _isRouting;

    public AudioDeviceViewModel(AudioDevice device)
    {
        Device = device;
    }

    /// <summary>
    /// Updates the audio level (0.0 to 1.0)
    /// </summary>
    public void UpdateLevel(float level)
    {
        AudioLevel = level;
    }
}

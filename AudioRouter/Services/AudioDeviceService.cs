using System.Collections.ObjectModel;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using AudioRouter.Models;

namespace AudioRouter.Services;

/// <summary>
/// Service for enumerating and monitoring audio devices
/// </summary>
public class AudioDeviceService : IMMNotificationClient, IDisposable
{
    private readonly MMDeviceEnumerator _enumerator;
    private readonly object _lock = new();
    private bool _disposed;

    public ObservableCollection<AudioDevice> OutputDevices { get; } = new();
    public ObservableCollection<AudioDevice> InputDevices { get; } = new();

    public event EventHandler? DevicesChanged;

    public AudioDeviceService()
    {
        _enumerator = new MMDeviceEnumerator();
        _enumerator.RegisterEndpointNotificationCallback(this);
        RefreshDevices();
    }

    /// <summary>
    /// Gets the default audio output device
    /// </summary>
    public AudioDevice? GetDefaultDevice()
    {
        try
        {
            var defaultDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return OutputDevices.FirstOrDefault(d => d.Id == defaultDevice.ID);
        }
        catch
        {
            return OutputDevices.FirstOrDefault();
        }
    }

    /// <summary>
    /// Refreshes the list of audio devices
    /// </summary>
    public void RefreshDevices()
    {
        lock (_lock)
        {
            var outputDevices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            var inputDevices = _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            
            string? defaultOutputId = null;
            string? defaultInputId = null;
            try
            {
                var defaultOutput = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                defaultOutputId = defaultOutput?.ID;
            }
            catch { }
            
            try
            {
                var defaultInput = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Multimedia);
                defaultInputId = defaultInput?.ID;
            }
            catch { }

            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                OutputDevices.Clear();
                InputDevices.Clear();

                foreach (var device in outputDevices)
                {
                    try
                    {
                        var audioDevice = new AudioDevice
                        {
                            Id = device.ID,
                            FriendlyName = device.FriendlyName,
                            DeviceName = device.DeviceFriendlyName,
                            IsDefault = device.ID == defaultOutputId,
                            State = device.State,
                            MMDevice = device,
                            IsInputDevice = false
                        };
                        OutputDevices.Add(audioDevice);
                    }
                    catch
                    {
                        // Skip devices that fail to enumerate
                    }
                }

                foreach (var device in inputDevices)
                {
                    try
                    {
                        var audioDevice = new AudioDevice
                        {
                            Id = device.ID,
                            FriendlyName = device.FriendlyName,
                            DeviceName = device.DeviceFriendlyName,
                            IsDefault = device.ID == defaultInputId,
                            State = device.State,
                            MMDevice = device,
                            IsInputDevice = true
                        };
                        InputDevices.Add(audioDevice);
                    }
                    catch
                    {
                        // Skip devices that fail to enumerate
                    }
                }

                DevicesChanged?.Invoke(this, EventArgs.Empty);
            });
        }
    }

    /// <summary>
    /// Gets an MMDevice by its ID
    /// </summary>
    public MMDevice? GetDeviceById(string deviceId)
    {
        try
        {
            return _enumerator.GetDevice(deviceId);
        }
        catch
        {
            return null;
        }
    }

    #region IMMNotificationClient Implementation

    public void OnDeviceStateChanged(string deviceId, DeviceState newState)
    {
        RefreshDevices();
    }

    public void OnDeviceAdded(string pwstrDeviceId)
    {
        RefreshDevices();
    }

    public void OnDeviceRemoved(string deviceId)
    {
        RefreshDevices();
    }

    public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
    {
        if (flow == DataFlow.Render)
        {
            RefreshDevices();
        }
    }

    public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
    {
        // Ignore property changes
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            _enumerator.UnregisterEndpointNotificationCallback(this);
        }
        catch { }

        _enumerator.Dispose();
        GC.SuppressFinalize(this);
    }
}

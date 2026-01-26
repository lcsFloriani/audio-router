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
            var devices = _enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            
            string? defaultDeviceId = null;
            try
            {
                var defaultDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                defaultDeviceId = defaultDevice?.ID;
            }
            catch { }

            // Run on UI thread if needed
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                OutputDevices.Clear();

                foreach (var device in devices)
                {
                    try
                    {
                        var audioDevice = new AudioDevice
                        {
                            Id = device.ID,
                            FriendlyName = device.FriendlyName,
                            DeviceName = device.DeviceFriendlyName,
                            IsDefault = device.ID == defaultDeviceId,
                            State = device.State,
                            MMDevice = device
                        };
                        OutputDevices.Add(audioDevice);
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

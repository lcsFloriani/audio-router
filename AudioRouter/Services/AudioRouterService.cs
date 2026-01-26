using NAudio.CoreAudioApi;
using NAudio.Wave;
using AudioRouter.Models;

namespace AudioRouter.Services;

/// <summary>
/// Manages audio routing from a source device to multiple destination devices
/// </summary>
public class AudioRouterService : IDisposable
{
    private readonly AudioDeviceService _deviceService;
    private readonly AudioCaptureService _captureService;
    private readonly Dictionary<string, OutputRoute> _routes = new();
    private readonly object _routeLock = new();
    private bool _disposed;
    private bool _isRouting;

    public bool IsRouting => _isRouting;
    public AudioDevice? SourceDevice { get; private set; }

    public event EventHandler<OutputRouteEventArgs>? RouteAdded;
    public event EventHandler<OutputRouteEventArgs>? RouteRemoved;
    public event EventHandler<OutputRouteLevelEventArgs>? OutputLevelChanged;
    public event EventHandler<Exception>? RoutingError;
    public event EventHandler<float>? SourceLevelChanged;
    public event EventHandler? RoutingStarted;
    public event EventHandler? RoutingStopped;

    public AudioRouterService(AudioDeviceService deviceService)
    {
        _deviceService = deviceService;
        _captureService = new AudioCaptureService();
        _captureService.PeakLevelChanged += (s, level) => SourceLevelChanged?.Invoke(this, level);
        _captureService.CaptureStopped += OnCaptureStopped;
        _captureService.CaptureError += (s, ex) => RoutingError?.Invoke(this, ex);
    }

    /// <summary>
    /// Sets the source device to capture audio from
    /// </summary>
    public void SetSourceDevice(AudioDevice device)
    {
        if (_isRouting)
            throw new InvalidOperationException("Cannot change source device while routing is active.");

        SourceDevice = device;
    }

    /// <summary>
    /// Starts routing audio to all configured destinations
    /// </summary>
    public void StartRouting()
    {
        if (_isRouting) return;
        if (SourceDevice?.MMDevice == null)
            throw new InvalidOperationException("Source device not set.");

        try
        {
            // Initialize capture
            _captureService.Initialize(SourceDevice.MMDevice);
            
            // Start all routes
            lock (_routeLock)
            {
                foreach (var route in _routes.Values)
                {
                    StartRoute(route);
                }
            }

            // Start capture
            _captureService.Start();
            _isRouting = true;
            RoutingStarted?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            StopRouting();
            RoutingError?.Invoke(this, ex);
            throw;
        }
    }

    /// <summary>
    /// Stops all audio routing
    /// </summary>
    public void StopRouting()
    {
        if (!_isRouting) return;

        lock (_routeLock)
        {
            foreach (var route in _routes.Values)
            {
                StopRoute(route);
            }
        }

        _captureService.Stop();
        _isRouting = false;
        RoutingStopped?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Adds a destination device to route audio to
    /// </summary>
    public void AddDestination(AudioDevice device)
    {
        if (device.Id == SourceDevice?.Id)
            throw new InvalidOperationException("Cannot route audio to the source device.");

        lock (_routeLock)
        {
            if (_routes.ContainsKey(device.Id))
                return;

            var route = new OutputRoute
            {
                Device = device,
                IsEnabled = true
            };

            _routes[device.Id] = route;

            if (_isRouting)
            {
                StartRoute(route);
            }

            RouteAdded?.Invoke(this, new OutputRouteEventArgs(device));
        }
    }

    /// <summary>
    /// Removes a destination device
    /// </summary>
    public void RemoveDestination(AudioDevice device)
    {
        lock (_routeLock)
        {
            if (_routes.TryGetValue(device.Id, out var route))
            {
                StopRoute(route);
                _routes.Remove(device.Id);
                RouteRemoved?.Invoke(this, new OutputRouteEventArgs(device));
            }
        }
    }

    /// <summary>
    /// Checks if a device is currently a destination
    /// </summary>
    public bool IsDestination(string deviceId)
    {
        lock (_routeLock)
        {
            return _routes.ContainsKey(deviceId);
        }
    }

    /// <summary>
    /// Gets all current destination devices
    /// </summary>
    public IEnumerable<AudioDevice> GetDestinations()
    {
        lock (_routeLock)
        {
            return _routes.Values.Select(r => r.Device).ToList();
        }
    }

    private void StartRoute(OutputRoute route)
    {
        if (route.Output != null || _captureService.Buffer == null || route.Device.MMDevice == null)
            return;

        try
        {
            // Create a reader from the shared buffer
            route.Reader = _captureService.Buffer.CreateReader();
            
            // Create output for this device
            route.Output = new WasapiOut(route.Device.MMDevice, AudioClientShareMode.Shared, true, 100);
            
            // Create a volume sample provider for level monitoring
            var volumeProvider = new VolumeMeteringProvider(route.Reader);
            volumeProvider.PeakLevelChanged += (s, level) => 
                OutputLevelChanged?.Invoke(this, new OutputRouteLevelEventArgs(route.Device, level));
            route.VolumeProvider = volumeProvider;

            route.Output.Init(volumeProvider);
            route.Output.Play();
        }
        catch (Exception ex)
        {
            StopRoute(route);
            RoutingError?.Invoke(this, new Exception($"Failed to start output to {route.Device.FriendlyName}: {ex.Message}", ex));
        }
    }

    private void StopRoute(OutputRoute route)
    {
        try
        {
            route.Output?.Stop();
            route.Output?.Dispose();
        }
        catch { }

        route.Reader?.Dispose();
        route.Output = null;
        route.Reader = null;
        route.VolumeProvider = null;
    }

    private void OnCaptureStopped(object? sender, EventArgs e)
    {
        if (_isRouting)
        {
            _isRouting = false;
            
            lock (_routeLock)
            {
                foreach (var route in _routes.Values)
                {
                    StopRoute(route);
                }
            }
            
            RoutingStopped?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        StopRouting();
        _captureService.Dispose();

        lock (_routeLock)
        {
            _routes.Clear();
        }

        GC.SuppressFinalize(this);
    }

    private class OutputRoute
    {
        public AudioDevice Device { get; init; } = null!;
        public bool IsEnabled { get; set; }
        public WasapiOut? Output { get; set; }
        public BufferReader? Reader { get; set; }
        public VolumeMeteringProvider? VolumeProvider { get; set; }
    }
}

public class OutputRouteEventArgs : EventArgs
{
    public AudioDevice Device { get; }
    public OutputRouteEventArgs(AudioDevice device) => Device = device;
}

public class OutputRouteLevelEventArgs : EventArgs
{
    public AudioDevice Device { get; }
    public float Level { get; }
    public OutputRouteLevelEventArgs(AudioDevice device, float level)
    {
        Device = device;
        Level = level;
    }
}

/// <summary>
/// A wave provider that monitors peak levels while passing through audio
/// </summary>
public class VolumeMeteringProvider : IWaveProvider
{
    private readonly IWaveProvider _source;
    private float _peakLevel;
    private int _sampleCount;
    private const int SamplesPerUpdate = 4410; // ~100ms at 44.1kHz

    public WaveFormat WaveFormat => _source.WaveFormat;
    public event EventHandler<float>? PeakLevelChanged;

    public VolumeMeteringProvider(IWaveProvider source)
    {
        _source = source;
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        int bytesRead = _source.Read(buffer, offset, count);

        if (bytesRead > 0 && WaveFormat.BitsPerSample == 32)
        {
            // Calculate peak for 32-bit float samples
            int samples = bytesRead / 4;
            for (int i = 0; i < samples; i++)
            {
                float sample = Math.Abs(BitConverter.ToSingle(buffer, offset + i * 4));
                if (sample > _peakLevel)
                    _peakLevel = sample;
            }

            _sampleCount += samples;
            if (_sampleCount >= SamplesPerUpdate)
            {
                PeakLevelChanged?.Invoke(this, Math.Min(_peakLevel, 1f));
                _peakLevel = 0;
                _sampleCount = 0;
            }
        }

        return bytesRead;
    }
}

using NAudio.CoreAudioApi;
using NAudio.Wave;
using AudioRouter.Models;

namespace AudioRouter.Services;

/// <summary>
/// Manages audio routing from multiple source devices to multiple destination devices
/// </summary>
public class AudioRouterService : IDisposable
{
    private readonly AudioDeviceService _deviceService;
    private readonly Dictionary<string, SourceCapture> _sources = new();
    private readonly Dictionary<string, OutputRoute> _routes = new();
    private readonly object _sourceLock = new();
    private readonly object _routeLock = new();
    private AudioMixer? _mixer;
    private bool _disposed;
    private bool _isRouting;
    
    // Volume providers - set by ViewModel
    private Func<string, float>? _sourceVolumeProvider;
    private float _masterVolume = 1.0f;
    
    // Latency settings
    private LatencyMode _latencyMode = LatencyMode.Medium;
    private int _outputLatencyMs = 50;
    private int _bufferMs = 500;
    
    // Aggregated stats
    private int _totalCallbacks;
    private long _totalBytes;
    private int _nonSilentCallbacks;

    public bool IsRouting => _isRouting;
    public int CaptureCallbackCount => _totalCallbacks;
    public long CaptureBytesReceived => _totalBytes;
    public int NonSilentCallbacks => _nonSilentCallbacks;
    
    /// <summary>
    /// Master output volume (0.0 to 1.0)
    /// </summary>
    public float MasterVolume
    {
        get => _masterVolume;
        set
        {
            _masterVolume = Math.Clamp(value, 0f, 1f);
            if (_mixer != null)
                _mixer.MasterVolume = _masterVolume;
        }
    }

    /// <summary>
    /// Latency mode - can only be changed when not routing
    /// </summary>
    public LatencyMode LatencyMode
    {
        get => _latencyMode;
        set
        {
            if (_isRouting)
                throw new InvalidOperationException("Cannot change latency while routing is active");
            _latencyMode = value;
            var settings = LatencySettings.GetSettings(value);
            _outputLatencyMs = settings.outputLatencyMs;
            _bufferMs = settings.bufferMs;
        }
    }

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
    }

    /// <summary>
    /// Sets a callback to get the volume for a source device by its ID
    /// </summary>
    public void SetSourceVolumeProvider(Func<string, float> volumeProvider)
    {
        _sourceVolumeProvider = volumeProvider;
    }

    /// <summary>
    /// Adds a source device to capture audio from
    /// </summary>
    public void AddSource(AudioDevice device)
    {
        if (_isRouting)
            throw new InvalidOperationException("Cannot add source while routing is active.");

        lock (_sourceLock)
        {
            if (_sources.ContainsKey(device.Id))
                return;

            var capture = new SourceCapture
            {
                Device = device,
                CaptureService = new AudioCaptureService()
            };
            
            _sources[device.Id] = capture;
        }
    }

    /// <summary>
    /// Removes a source device
    /// </summary>
    public void RemoveSource(AudioDevice device)
    {
        if (_isRouting)
            throw new InvalidOperationException("Cannot remove source while routing is active.");

        lock (_sourceLock)
        {
            if (_sources.TryGetValue(device.Id, out var source))
            {
                source.CaptureService.Dispose();
                _sources.Remove(device.Id);
            }
        }
    }

    /// <summary>
    /// Checks if a device is currently a source
    /// </summary>
    public bool IsSource(string deviceId)
    {
        lock (_sourceLock)
        {
            return _sources.ContainsKey(deviceId);
        }
    }

    /// <summary>
    /// Gets all current source devices
    /// </summary>
    public IEnumerable<AudioDevice> GetSources()
    {
        lock (_sourceLock)
        {
            return _sources.Values.Select(s => s.Device).ToList();
        }
    }

    /// <summary>
    /// Starts routing audio to all configured destinations
    /// </summary>
    public void StartRouting()
    {
        if (_isRouting) return;

        lock (_sourceLock)
        {
            if (_sources.Count == 0)
                throw new InvalidOperationException("No source devices configured.");
        }

        lock (_routeLock)
        {
            if (_routes.Count == 0)
                throw new InvalidOperationException("No destination devices configured.");
        }

        try
        {
            _totalCallbacks = 0;
            _totalBytes = 0;
            _nonSilentCallbacks = 0;

            // Initialize all capture services
            WaveFormat? commonFormat = null;
            lock (_sourceLock)
            {
                foreach (var source in _sources.Values)
                {
                    if (source.Device.MMDevice == null)
                        throw new InvalidOperationException($"Source device {source.Device.FriendlyName} not available.");

                    source.CaptureService.Initialize(source.Device.MMDevice, source.Device.IsInputDevice, _bufferMs);
                    
                    source.CaptureService.PeakLevelChanged += OnSourcePeakLevel;
                    
                    // Use first capture format as the common format
                    if (commonFormat == null && source.CaptureService.CaptureFormat != null)
                    {
                        commonFormat = source.CaptureService.CaptureFormat;
                    }
                }
            }

            if (commonFormat == null)
                throw new InvalidOperationException("Could not determine audio format.");

            // Create mixer with master volume
            _mixer = new AudioMixer(commonFormat);
            _mixer.MasterVolume = _masterVolume;
            
            lock (_sourceLock)
            {
                foreach (var source in _sources.Values)
                {
                    var deviceId = source.Device.Id;
                    // Create a closure that captures the deviceId and calls the volume provider
                    Func<float> volumeFunc = () => _sourceVolumeProvider?.Invoke(deviceId) ?? 1.0f;
                    _mixer.AddInput(source.CaptureService, deviceId, volumeFunc);
                }
            }

            // Start all routes with the mixer as the source
            int routesStarted = 0;
            lock (_routeLock)
            {
                foreach (var route in _routes.Values)
                {
                    StartRoute(route, _mixer);
                    if (route.Output != null)
                        routesStarted++;
                }
            }

            if (routesStarted == 0)
            {
                StopRouting();
                throw new InvalidOperationException("Failed to start any output routes.");
            }

            // Start all captures
            lock (_sourceLock)
            {
                foreach (var source in _sources.Values)
                {
                    source.CaptureService.Start();
                }
            }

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
        if (!_isRouting && _mixer == null) return;

        // Mark as not routing first to prevent callbacks from blocking
        _isRouting = false;

        // Copy lists to avoid holding locks during stop operations
        List<OutputRoute> routesToStop;
        List<SourceCapture> sourcesToStop;

        lock (_routeLock)
        {
            routesToStop = _routes.Values.ToList();
        }

        lock (_sourceLock)
        {
            sourcesToStop = _sources.Values.ToList();
        }

        foreach (var route in routesToStop)
        {
            StopRoute(route);
        }

        foreach (var source in sourcesToStop)
        {
            source.CaptureService.PeakLevelChanged -= OnSourcePeakLevel;
            try
            {
                source.CaptureService.Stop();
            }
            catch { }
        }

        _mixer?.Dispose();
        _mixer = null;

        RoutingStopped?.Invoke(this, EventArgs.Empty);
    }

    private void OnSourcePeakLevel(object? sender, float level)
    {
        if (!_isRouting) return;
        
        List<SourceCapture>? sourceSnapshot = null;
        lock (_sourceLock)
        {
            sourceSnapshot = _sources.Values.ToList();
        }
        
        _totalCallbacks = sourceSnapshot.Sum(s => s.CaptureService.CallbackCount);
        _totalBytes = sourceSnapshot.Sum(s => s.CaptureService.TotalBytesReceived);
        _nonSilentCallbacks = sourceSnapshot.Sum(s => s.CaptureService.NonSilentCallbacks);
        
        SourceLevelChanged?.Invoke(this, level);
    }

    /// <summary>
    /// Adds a destination device to route audio to
    /// </summary>
    public void AddDestination(AudioDevice device)
    {
        lock (_sourceLock)
        {
            if (_sources.ContainsKey(device.Id))
                throw new InvalidOperationException("Cannot route audio to a source device.");
        }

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

            if (_isRouting && _mixer != null)
            {
                StartRoute(route, _mixer);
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

    private void StartRoute(OutputRoute route, IWaveProvider source)
    {
        if (route.Output != null)
            return;
        
        if (route.Device.MMDevice == null)
        {
            RoutingError?.Invoke(this, new Exception($"Cannot start route to {route.Device.FriendlyName}: device not available"));
            return;
        }

        try
        {
            route.Output = new WasapiOut(route.Device.MMDevice, AudioClientShareMode.Shared, true, _outputLatencyMs);
            
            var volumeProvider = new VolumeMeteringProvider(source);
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
        var outputToDispose = route.Output;
        route.Output = null;
        route.VolumeProvider = null;
        
        if (outputToDispose != null)
        {
            Task.Run(() =>
            {
                try
                {
                    outputToDispose.Stop();
                }
                catch { }
                
                try
                {
                    outputToDispose.Dispose();
                }
                catch { }
            });
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        StopRouting();
        
        lock (_sourceLock)
        {
            foreach (var source in _sources.Values)
            {
                source.CaptureService.Dispose();
            }
            _sources.Clear();
        }

        lock (_routeLock)
        {
            _routes.Clear();
        }

        GC.SuppressFinalize(this);
    }

    private class SourceCapture
    {
        public AudioDevice Device { get; init; } = null!;
        public AudioCaptureService CaptureService { get; init; } = null!;
    }

    private class OutputRoute
    {
        public AudioDevice Device { get; init; } = null!;
        public bool IsEnabled { get; set; }
        public WasapiOut? Output { get; set; }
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

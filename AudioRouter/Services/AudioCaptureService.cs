using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRouter.Services;

/// <summary>
/// Service for capturing audio from devices using WASAPI
/// Supports both loopback capture (output devices) and direct capture (input devices)
/// </summary>
public class AudioCaptureService : IDisposable
{
    private IWaveIn? _capture;
    private MMDevice? _sourceDevice;
    private bool _disposed;
    private bool _isCapturing;
    private bool _isInputDevice;
    private WaveFormat? _captureFormat;

    public MultiConsumerBuffer? Buffer { get; private set; }
    public WaveFormat? CaptureFormat => _captureFormat;
    public bool IsCapturing => _isCapturing;
    public int CallbackCount => _dataCallbackCount;
    public long TotalBytesReceived => _totalBytesReceived;
    public int NonSilentCallbacks => _nonSilentCallbacks;

    public event EventHandler<float>? PeakLevelChanged;
    public event EventHandler? CaptureStarted;
    public event EventHandler? CaptureStopped;
    public event EventHandler<Exception>? CaptureError;

    /// <summary>
    /// Initializes capture from the specified device
    /// </summary>
    /// <param name="sourceDevice">The device to capture from</param>
    /// <param name="isInputDevice">True for input devices (mic/line-in), false for output devices (loopback)</param>
    /// <param name="bufferDurationMs">Buffer duration in milliseconds</param>
    public void Initialize(MMDevice sourceDevice, bool isInputDevice, int bufferDurationMs = 3000)
    {
        Stop();

        _sourceDevice = sourceDevice;
        _isInputDevice = isInputDevice;

        if (isInputDevice)
        {
            // Direct capture from input device (microphone, line-in, audio interface input)
            var wasapiCapture = new WasapiCapture(sourceDevice);
            _capture = wasapiCapture;
            _captureFormat = wasapiCapture.WaveFormat;
        }
        else
        {
            // Loopback capture from output device (captures what Windows plays to the device)
            var loopbackCapture = new WasapiLoopbackCapture(sourceDevice);
            _capture = loopbackCapture;
            _captureFormat = loopbackCapture.WaveFormat;
        }
        
        // Create buffer with the capture format
        Buffer = new MultiConsumerBuffer(_captureFormat, bufferDurationMs);

        _capture.DataAvailable += OnDataAvailable;
        _capture.RecordingStopped += OnRecordingStopped;
    }

    /// <summary>
    /// Starts capturing audio
    /// </summary>
    public void Start()
    {
        if (_capture == null)
            throw new InvalidOperationException("Capture not initialized. Call Initialize first.");

        if (_isCapturing) return;

        try
        {
            System.Diagnostics.Debug.WriteLine($"Starting {(_isInputDevice ? "input" : "loopback")} capture from: {_sourceDevice?.FriendlyName}");
            System.Diagnostics.Debug.WriteLine($"Capture format: {_captureFormat}");
            _capture.StartRecording();
            _isCapturing = true;
            CaptureStarted?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Capture error: {ex.Message}");
            CaptureError?.Invoke(this, ex);
            throw;
        }
    }

    /// <summary>
    /// Stops capturing audio
    /// </summary>
    public void Stop()
    {
        _isCapturing = false;
        
        var captureToDispose = _capture;
        _capture = null;
        
        if (captureToDispose != null)
        {
            // Unsubscribe events first to prevent callbacks during/after stop
            captureToDispose.DataAvailable -= OnDataAvailable;
            captureToDispose.RecordingStopped -= OnRecordingStopped;
            
            Task.Run(() =>
            {
                try
                {
                    captureToDispose.StopRecording();
                }
                catch { }
                
                try
                {
                    captureToDispose.Dispose();
                }
                catch { }
            });
        }

        _captureFormat = null;
        Buffer?.Clear();
    }

    private int _dataCallbackCount;
    private long _totalBytesReceived;
    private int _nonSilentCallbacks;
    
    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        _dataCallbackCount++;
        _totalBytesReceived += e.BytesRecorded;
        
        if (e.BytesRecorded > 0 && Buffer != null)
        {
            Buffer.Write(e.Buffer, 0, e.BytesRecorded);

            float peak = CalculatePeakLevel(e.Buffer, e.BytesRecorded);
            if (peak > 0.001f) 
            {
                _nonSilentCallbacks++;
            }
            PeakLevelChanged?.Invoke(this, peak);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        _isCapturing = false;
        _dataCallbackCount = 0;
        _totalBytesReceived = 0;
        _nonSilentCallbacks = 0;
        
        if (e.Exception != null)
        {
            CaptureError?.Invoke(this, e.Exception);
        }
        
        CaptureStopped?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Calculates the peak audio level (0.0 to 1.0) from the buffer
    /// Assumes 32-bit IEEE float format (standard WASAPI format)
    /// </summary>
    private float CalculatePeakLevel(byte[] buffer, int bytesRecorded)
    {
        if (_captureFormat?.BitsPerSample != 32)
            return 0f;

        float peak = 0f;
        int sampleCount = bytesRecorded / 4; // 4 bytes per float sample

        for (int i = 0; i < sampleCount; i++)
        {
            float sample = Math.Abs(BitConverter.ToSingle(buffer, i * 4));
            if (sample > peak)
                peak = sample;
        }

        return Math.Min(peak, 1f);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        Stop();
        GC.SuppressFinalize(this);
    }
}

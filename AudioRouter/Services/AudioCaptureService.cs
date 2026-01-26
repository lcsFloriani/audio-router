using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRouter.Services;

/// <summary>
/// Service for capturing audio from an output device using WASAPI loopback
/// </summary>
public class AudioCaptureService : IDisposable
{
    private WasapiLoopbackCapture? _capture;
    private MMDevice? _sourceDevice;
    private bool _disposed;
    private bool _isCapturing;

    public MultiConsumerBuffer? Buffer { get; private set; }
    public WaveFormat? CaptureFormat => _capture?.WaveFormat;
    public bool IsCapturing => _isCapturing;

    public event EventHandler<float>? PeakLevelChanged;
    public event EventHandler? CaptureStarted;
    public event EventHandler? CaptureStopped;
    public event EventHandler<Exception>? CaptureError;

    /// <summary>
    /// Initializes capture from the specified device
    /// </summary>
    public void Initialize(MMDevice sourceDevice, int bufferDurationMs = 3000)
    {
        Stop();

        _sourceDevice = sourceDevice;
        _capture = new WasapiLoopbackCapture(sourceDevice);
        
        // Create buffer with the capture format
        Buffer = new MultiConsumerBuffer(_capture.WaveFormat, bufferDurationMs);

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
            _capture.StartRecording();
            _isCapturing = true;
            CaptureStarted?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            CaptureError?.Invoke(this, ex);
            throw;
        }
    }

    /// <summary>
    /// Stops capturing audio
    /// </summary>
    public void Stop()
    {
        if (_capture != null && _isCapturing)
        {
            try
            {
                _capture.StopRecording();
            }
            catch { }
        }

        _isCapturing = false;
        
        if (_capture != null)
        {
            _capture.DataAvailable -= OnDataAvailable;
            _capture.RecordingStopped -= OnRecordingStopped;
            _capture.Dispose();
            _capture = null;
        }

        Buffer?.Clear();
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded > 0 && Buffer != null)
        {
            // Write to the multi-consumer buffer
            Buffer.Write(e.Buffer, 0, e.BytesRecorded);

            // Calculate peak level for visualization
            float peak = CalculatePeakLevel(e.Buffer, e.BytesRecorded);
            PeakLevelChanged?.Invoke(this, peak);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        _isCapturing = false;
        
        if (e.Exception != null)
        {
            CaptureError?.Invoke(this, e.Exception);
        }
        
        CaptureStopped?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Calculates the peak audio level (0.0 to 1.0) from the buffer
    /// Assumes 32-bit IEEE float format (standard WASAPI loopback format)
    /// </summary>
    private float CalculatePeakLevel(byte[] buffer, int bytesRecorded)
    {
        if (_capture?.WaveFormat.BitsPerSample != 32)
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

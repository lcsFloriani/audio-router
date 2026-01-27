using NAudio.Wave;

namespace AudioRouter.Services;

/// <summary>
/// Mixes audio from multiple capture buffers into a single output stream
/// </summary>
public class AudioMixer : IWaveProvider, IDisposable
{
    private readonly List<MixerInput> _inputs = new();
    private readonly object _lock = new();
    private readonly WaveFormat _outputFormat;
    private bool _disposed;

    /// <summary>
    /// Master volume (0.0 to 1.0)
    /// </summary>
    public float MasterVolume { get; set; } = 1.0f;

    public WaveFormat WaveFormat => _outputFormat;

    public AudioMixer(WaveFormat outputFormat)
    {
        _outputFormat = outputFormat;
    }

    /// <summary>
    /// Adds a capture service as an input to the mixer with a volume callback
    /// </summary>
    /// <param name="captureService">The capture service to add</param>
    /// <param name="deviceId">The device ID for volume lookup</param>
    /// <param name="volumeProvider">Function that returns the current volume for this input (0.0 to 1.0)</param>
    public void AddInput(AudioCaptureService captureService, string deviceId, Func<float>? volumeProvider = null)
    {
        if (captureService.Buffer == null || captureService.CaptureFormat == null)
            throw new InvalidOperationException("Capture service must be initialized before adding to mixer");

        lock (_lock)
        {
            var reader = captureService.Buffer.CreateReader();
            var input = new MixerInput
            {
                CaptureService = captureService,
                DeviceId = deviceId,
                Reader = reader,
                VolumeProvider = volumeProvider ?? (() => 1.0f),
                NeedsResampling = !captureService.CaptureFormat.Equals(_outputFormat)
            };
            _inputs.Add(input);
        }
    }

    /// <summary>
    /// Removes all inputs from the mixer
    /// </summary>
    public void ClearInputs()
    {
        lock (_lock)
        {
            foreach (var input in _inputs)
            {
                input.Reader?.Dispose();
            }
            _inputs.Clear();
        }
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        // Clear the output buffer first
        Array.Clear(buffer, offset, count);

        float masterVol = MasterVolume;

        lock (_lock)
        {
            if (_inputs.Count == 0)
                return count;

            // Temporary buffer for reading from each input
            byte[] tempBuffer = new byte[count];

            foreach (var input in _inputs)
            {
                if (input.Reader == null) continue;

                // Get current volume for this input
                float inputVolume = input.VolumeProvider();

                // Read from this input
                int bytesRead = input.Reader.Read(tempBuffer, 0, count);
                
                if (bytesRead > 0)
                {
                    // Mix the samples (assuming 32-bit float format)
                    if (_outputFormat.BitsPerSample == 32)
                    {
                        MixFloat32(buffer, offset, tempBuffer, 0, bytesRead, inputVolume * masterVol);
                    }
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Mixes 32-bit float samples from source into destination with volume applied
    /// </summary>
    private void MixFloat32(byte[] dest, int destOffset, byte[] source, int sourceOffset, int byteCount, float volume)
    {
        int sampleCount = byteCount / 4; // 4 bytes per float

        for (int i = 0; i < sampleCount; i++)
        {
            float destSample = BitConverter.ToSingle(dest, destOffset + i * 4);
            float sourceSample = BitConverter.ToSingle(source, sourceOffset + i * 4);
            
            // Apply volume and mix with clipping
            float mixed = destSample + (sourceSample * volume);
            mixed = Math.Clamp(mixed, -1f, 1f);
            
            byte[] mixedBytes = BitConverter.GetBytes(mixed);
            Buffer.BlockCopy(mixedBytes, 0, dest, destOffset + i * 4, 4);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        ClearInputs();
        GC.SuppressFinalize(this);
    }

    private class MixerInput
    {
        public AudioCaptureService CaptureService { get; init; } = null!;
        public string DeviceId { get; init; } = null!;
        public BufferReader? Reader { get; set; }
        public Func<float> VolumeProvider { get; init; } = () => 1.0f;
        public bool NeedsResampling { get; init; }
    }
}

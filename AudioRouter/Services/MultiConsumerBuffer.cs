using NAudio.Wave;

namespace AudioRouter.Services;

/// <summary>
/// A circular buffer that supports multiple independent readers.
/// Each consumer has its own read position, allowing non-destructive reads.
/// </summary>
public class MultiConsumerBuffer
{
    private readonly byte[] _buffer;
    private readonly int _bufferSize;
    private readonly object _writeLock = new();
    private readonly List<BufferReader> _readers = new();
    
    private long _writePosition;
    private long _oldestDataPosition;

    public WaveFormat WaveFormat { get; }
    public int BufferDurationMs { get; }

    /// <summary>
    /// Creates a new multi-consumer buffer
    /// </summary>
    /// <param name="waveFormat">The audio format</param>
    /// <param name="bufferDurationMs">Buffer duration in milliseconds</param>
    public MultiConsumerBuffer(WaveFormat waveFormat, int bufferDurationMs = 5000)
    {
        WaveFormat = waveFormat;
        BufferDurationMs = bufferDurationMs;
        
        // Calculate buffer size based on duration
        int bytesPerSecond = waveFormat.AverageBytesPerSecond;
        _bufferSize = (bytesPerSecond * bufferDurationMs) / 1000;
        
        // Ensure buffer size is aligned to block alignment
        _bufferSize = (_bufferSize / waveFormat.BlockAlign) * waveFormat.BlockAlign;
        
        _buffer = new byte[_bufferSize];
        _writePosition = 0;
        _oldestDataPosition = 0;
    }

    /// <summary>
    /// Writes audio data to the buffer
    /// </summary>
    public void Write(byte[] data, int offset, int count)
    {
        if (count <= 0) return;

        lock (_writeLock)
        {
            // Handle wraparound
            int writeIndex = (int)(_writePosition % _bufferSize);
            
            if (writeIndex + count <= _bufferSize)
            {
                // Simple case: no wraparound needed
                Buffer.BlockCopy(data, offset, _buffer, writeIndex, count);
            }
            else
            {
                // Wraparound: write in two parts
                int firstPart = _bufferSize - writeIndex;
                int secondPart = count - firstPart;
                
                Buffer.BlockCopy(data, offset, _buffer, writeIndex, firstPart);
                Buffer.BlockCopy(data, offset + firstPart, _buffer, 0, secondPart);
            }

            _writePosition += count;

            // Update oldest data position (data older than buffer size is overwritten)
            if (_writePosition > _bufferSize)
            {
                _oldestDataPosition = _writePosition - _bufferSize;
            }

            // Update any readers that have fallen behind
            lock (_readers)
            {
                foreach (var reader in _readers)
                {
                    reader.UpdateMinPosition(_oldestDataPosition);
                }
            }
        }
    }

    /// <summary>
    /// Creates a new reader for this buffer
    /// </summary>
    public BufferReader CreateReader()
    {
        var reader = new BufferReader(this);
        lock (_readers)
        {
            _readers.Add(reader);
        }
        return reader;
    }

    /// <summary>
    /// Removes a reader from this buffer
    /// </summary>
    internal void RemoveReader(BufferReader reader)
    {
        lock (_readers)
        {
            _readers.Remove(reader);
        }
    }

    /// <summary>
    /// Reads data from the buffer at a specific position
    /// </summary>
    internal int Read(byte[] buffer, int offset, int count, ref long readPosition)
    {
        lock (_writeLock)
        {
            // Calculate available data
            long availableBytes = _writePosition - readPosition;
            
            if (availableBytes <= 0)
            {
                // No data available, fill with silence
                Array.Clear(buffer, offset, count);
                return count;
            }

            int bytesToRead = (int)Math.Min(count, availableBytes);
            int readIndex = (int)(readPosition % _bufferSize);

            if (readIndex + bytesToRead <= _bufferSize)
            {
                // Simple case: no wraparound
                Buffer.BlockCopy(_buffer, readIndex, buffer, offset, bytesToRead);
            }
            else
            {
                // Wraparound: read in two parts
                int firstPart = _bufferSize - readIndex;
                int secondPart = bytesToRead - firstPart;
                
                Buffer.BlockCopy(_buffer, readIndex, buffer, offset, firstPart);
                Buffer.BlockCopy(_buffer, 0, buffer, offset + firstPart, secondPart);
            }

            readPosition += bytesToRead;

            // Fill remaining with silence if we didn't have enough data
            if (bytesToRead < count)
            {
                Array.Clear(buffer, offset + bytesToRead, count - bytesToRead);
            }

            return count;
        }
    }

    /// <summary>
    /// Gets the current write position
    /// </summary>
    public long WritePosition => _writePosition;

    /// <summary>
    /// Clears the buffer and resets all positions
    /// </summary>
    public void Clear()
    {
        lock (_writeLock)
        {
            Array.Clear(_buffer, 0, _bufferSize);
            _writePosition = 0;
            _oldestDataPosition = 0;

            lock (_readers)
            {
                foreach (var reader in _readers)
                {
                    reader.Reset();
                }
            }
        }
    }
}

/// <summary>
/// A reader for the multi-consumer buffer that implements IWaveProvider
/// </summary>
public class BufferReader : IWaveProvider, IDisposable
{
    private readonly MultiConsumerBuffer _buffer;
    private long _readPosition;
    private bool _disposed;

    public WaveFormat WaveFormat => _buffer.WaveFormat;

    internal BufferReader(MultiConsumerBuffer buffer)
    {
        _buffer = buffer;
        _readPosition = buffer.WritePosition; // Start at current write position
    }

    /// <summary>
    /// Reads audio data from the buffer
    /// </summary>
    public int Read(byte[] buffer, int offset, int count)
    {
        if (_disposed) return 0;
        return _buffer.Read(buffer, offset, count, ref _readPosition);
    }

    /// <summary>
    /// Updates the minimum read position (when data is overwritten)
    /// </summary>
    internal void UpdateMinPosition(long minPosition)
    {
        if (_readPosition < minPosition)
        {
            _readPosition = minPosition;
        }
    }

    /// <summary>
    /// Resets the read position to the current write position
    /// </summary>
    internal void Reset()
    {
        _readPosition = _buffer.WritePosition;
    }

    /// <summary>
    /// Gets how far behind the reader is from the writer (in bytes)
    /// </summary>
    public long BytesBehind => _buffer.WritePosition - _readPosition;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _buffer.RemoveReader(this);
        GC.SuppressFinalize(this);
    }
}

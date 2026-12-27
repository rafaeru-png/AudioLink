using System.Buffers.Binary;
using System.Diagnostics;
using System.Threading.Channels;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioLink.Windows.Capture;

/// <summary>
/// Captura PCM nativa de um endpoint WASAPI.
///
/// O modo loopback lê a saída renderizada pelo Windows. Ele inclui o mix do
/// endpoint padrão (browser, player, DAW e outros apps que estejam saindo por
/// esse endpoint) sem precisar de uma aba ou janela do navegador.
/// </summary>
public sealed class WasapiCaptureSource : IDisposable
{
    private readonly object _gate = new();
    private readonly Func<IWaveIn> _captureFactory;
    private readonly IDisposable? _ownedResource;
    private readonly Channel<AudioCaptureFrame> _frames = Channel.CreateBounded<AudioCaptureFrame>(
        new BoundedChannelOptions(32)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = false,
            SingleWriter = true,
        });
    private IWaveIn? _capture;
    private WaveFormat? _format;
    private bool _disposed;
    private int _running;
    private long _droppedFrames;

    private WasapiCaptureSource(
        string sourceId,
        Func<IWaveIn> captureFactory,
        IDisposable? ownedResource = null)
    {
        SourceId = string.IsNullOrWhiteSpace(sourceId)
            ? throw new ArgumentException("O ID da fonte é obrigatório.", nameof(sourceId))
            : sourceId;
        _captureFactory = captureFactory ?? throw new ArgumentNullException(nameof(captureFactory));
        _ownedResource = ownedResource;
    }

    public string SourceId { get; }

    public WaveFormat? Format => _format;

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    public long DroppedFrames => Interlocked.Read(ref _droppedFrames);

    public event EventHandler<Exception>? CaptureFaulted;

    public static WasapiCaptureSource CreateSystemLoopback(string sourceId = "system-loopback") =>
        new(sourceId, static () => new WasapiLoopbackCapture());

    /// <summary>
    /// Cria uma fonte isolada para um aplicativo e seus processos filhos.
    /// Não usa o mix geral do Windows. O Windows precisa oferecer Process
    /// Loopback; em versões antigas o Start falha explicitamente.
    /// </summary>
    public static WasapiCaptureSource CreateProcessLoopback(int processId, string sourceId)
    {
        if (processId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(processId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return new WasapiCaptureSource(sourceId, () => new ProcessLoopbackWaveIn(processId));
    }

    /// <summary>
    /// Cria uma captura de entrada WASAPI para uma interface/microfone ativo.
    /// ASIO nativo não passa por esta classe e será uma integração separada.
    /// </summary>
    public static WasapiCaptureSource CreateInput(string deviceId, string? sourceId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);

        using var enumerator = new MMDeviceEnumerator();
        var device = enumerator.GetDevice(deviceId);
        return new WasapiCaptureSource(
            sourceId ?? $"input:{deviceId}",
            () => new WasapiCapture(device),
            device);
    }

    public void Start()
    {
        ThrowIfDisposed();

        lock (_gate)
        {
            if (IsRunning)
            {
                return;
            }

            var capture = _captureFactory();
            var format = capture.WaveFormat?.AsStandardWaveFormat()
                ?? throw new InvalidOperationException("O dispositivo WASAPI não informou um formato PCM.");

            _format = format;
            _capture = capture;
            capture.DataAvailable += Capture_DataAvailable;
            capture.RecordingStopped += Capture_RecordingStopped;

            try
            {
                Volatile.Write(ref _running, 1);
                capture.StartRecording();
            }
            catch
            {
                Volatile.Write(ref _running, 0);
                capture.DataAvailable -= Capture_DataAvailable;
                capture.RecordingStopped -= Capture_RecordingStopped;
                capture.Dispose();
                _capture = null;
                throw;
            }
        }
    }

    public void Stop()
    {
        IWaveIn? capture;

        lock (_gate)
        {
            capture = _capture;
            _capture = null;
            Volatile.Write(ref _running, 0);
        }

        if (capture is null)
        {
            return;
        }

        try
        {
            capture.StopRecording();
        }
        catch (Exception exception)
        {
            RaiseFault(exception);
        }
        finally
        {
            capture.DataAvailable -= Capture_DataAvailable;
            capture.RecordingStopped -= Capture_RecordingStopped;
            capture.Dispose();
        }
    }

    public bool TryRead(out AudioCaptureFrame? frame) => _frames.Reader.TryRead(out frame);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _frames.Writer.TryComplete();
        _ownedResource?.Dispose();
    }

    private void Capture_DataAvailable(object? sender, WaveInEventArgs e)
    {
        if (!IsRunning || e.BytesRecorded <= 0 || _format is null)
        {
            return;
        }

        try
        {
            var samples = WasapiPcmDecoder.Decode(e.Buffer.AsSpan(0, e.BytesRecorded), _format);
            var frame = new AudioCaptureFrame(
                SourceId,
                samples,
                _format.SampleRate,
                _format.Channels,
                Stopwatch.GetTimestamp());

            if (!_frames.Writer.TryWrite(frame))
            {
                Interlocked.Increment(ref _droppedFrames);
            }
        }
        catch (Exception exception)
        {
            RaiseFault(exception);
        }
    }

    private void Capture_RecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
        {
            RaiseFault(e.Exception);
        }
    }

    private void RaiseFault(Exception exception) => CaptureFaulted?.Invoke(this, exception);

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}

/// <summary>
/// Decodificador pequeno e determinístico para os formatos PCM/IEEE float que
/// os endpoints WASAPI normalmente entregam.
/// </summary>
internal static class WasapiPcmDecoder
{
    public static float[] Decode(ReadOnlySpan<byte> buffer, WaveFormat format)
    {
        var standardFormat = format.AsStandardWaveFormat();
        var bytesPerSample = standardFormat.BitsPerSample / 8;
        var blockAlign = standardFormat.BlockAlign;

        if (standardFormat.Channels <= 0 || blockAlign <= 0 || bytesPerSample <= 0)
        {
            throw new NotSupportedException($"Formato WASAPI inválido: {standardFormat}.");
        }

        var frameCount = buffer.Length / blockAlign;
        var sampleCount = checked(frameCount * standardFormat.Channels);
        var samples = new float[sampleCount];
        var offset = 0;

        for (var index = 0; index < sampleCount; index++)
        {
            samples[index] = standardFormat.Encoding switch
            {
                WaveFormatEncoding.IeeeFloat when standardFormat.BitsPerSample == 32 =>
                    BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(buffer.Slice(offset, 4))),
                WaveFormatEncoding.Pcm when standardFormat.BitsPerSample == 8 =>
                    (buffer[offset] - 128f) / 128f,
                WaveFormatEncoding.Pcm when standardFormat.BitsPerSample == 16 =>
                    BinaryPrimitives.ReadInt16LittleEndian(buffer.Slice(offset, 2)) / 32768f,
                WaveFormatEncoding.Pcm when standardFormat.BitsPerSample == 24 =>
                    DecodePcm24(buffer.Slice(offset, 3)),
                WaveFormatEncoding.Pcm when standardFormat.BitsPerSample == 32 =>
                    BinaryPrimitives.ReadInt32LittleEndian(buffer.Slice(offset, 4)) / 2147483648f,
                _ => throw new NotSupportedException(
                    $"Formato WASAPI não suportado: {standardFormat.Encoding}, {standardFormat.BitsPerSample} bits."),
            };

            offset += bytesPerSample;
        }

        return samples;
    }

    private static float DecodePcm24(ReadOnlySpan<byte> sample)
    {
        var value = sample[0] | sample[1] << 8 | sample[2] << 16;
        if ((value & 0x0080_0000) != 0)
        {
            value |= unchecked((int)0xFF00_0000);
        }

        return value / 8388608f;
    }
}

public sealed record WasapiDeviceInfo(string Id, string Name, bool IsInput, bool IsDefault);

public static class WasapiDeviceCatalog
{
    public static IReadOnlyList<WasapiDeviceInfo> EnumerateInputs()
    {
        using var enumerator = new MMDeviceEnumerator();
        string? defaultId = null;
        try
        {
            defaultId = enumerator
                .GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console)
                .ID;
        }
        catch (NAudio.MmException)
        {
            // Um computador pode não ter uma entrada padrão, embora ainda
            // possua endpoints de captura ativos.
        }

        return enumerator
            .EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active)
            .Select(device => new WasapiDeviceInfo(
                device.ID,
                device.FriendlyName,
                true,
                string.Equals(device.ID, defaultId, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    public static WasapiDeviceInfo GetDefaultOutput()
    {
        using var enumerator = new MMDeviceEnumerator();
        var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
        return new WasapiDeviceInfo(device.ID, device.FriendlyName, false, true);
    }
}

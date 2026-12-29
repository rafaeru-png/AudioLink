using System.Runtime.InteropServices;
using System.Threading;
using NAudio.Wave;

namespace AudioLink.Windows.Capture;

/// <summary>
/// Captura a árvore de áudio de um processo usando a API Process Loopback do
/// Windows. A API é nativa e só existe a partir do Windows 10 build 20348.
/// </summary>
internal sealed class ProcessLoopbackWaveIn : IWaveIn
{
    private const string ProcessLoopbackDevice = "VAD\\Process_Loopback";
    private const uint StreamLoopback = 0x00020000;
    private const ushort VariantBlob = 65;
    private static readonly Guid AudioClientIid = new("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
    private static readonly Guid CaptureClientIid = new("C8ADBD64-E71E-48a0-A4DE-185C395CD317");

    private readonly uint _processId;
    private readonly TaskCompletionSource<IAudioClientNative> _activation = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IAudioClientNative? _client;
    private IAudioCaptureClientNative? _captureClient;
    private CancellationTokenSource? _lifetime;
    private Task? _worker;

    public ProcessLoopbackWaveIn(int processId)
    {
        if (processId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(processId));
        }

        _processId = (uint)processId;
    }

    public WaveFormat WaveFormat { get; set; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
    public int BufferMilliseconds { get; set; } = 50;
    public int DeviceNumber { get; set; }
    public event EventHandler<WaveInEventArgs>? DataAvailable;
    public event EventHandler<StoppedEventArgs>? RecordingStopped;

    public void StartRecording()
    {
        if (_worker is not null)
        {
            return;
        }

        if (!OperatingSystem.IsWindows() || Environment.OSVersion.Version.Build < 20348)
        {
            throw new PlatformNotSupportedException("A captura por aplicativo exige Windows build 20348 ou superior.");
        }

        _lifetime = new CancellationTokenSource();
        _worker = Task.Run(() => CaptureAsync(_lifetime.Token));
    }

    public void StopRecording()
    {
        var lifetime = Interlocked.Exchange(ref _lifetime, null);
        lifetime?.Cancel();
        try
        {
            _worker?.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _worker = null;
            lifetime?.Dispose();
            _captureClient = null;
            _client = null;
        }
    }

    public void Dispose() => StopRecording();

    private async Task CaptureAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ActivateAsync(cancellationToken).ConfigureAwait(false);
            var client = _client ?? throw new InvalidOperationException("A API não retornou um cliente de áudio.");
            // Process Loopback (VAD\Process_Loopback) does not support GetMixFormat;
            // initialize explicitly with the requested IEEE float capture format.
            var format = MarshalToWaveFormat(WaveFormat);
            var formatPointer = Marshal.AllocHGlobal(Marshal.SizeOf<WaveFormatEx>());
            try
            {
                Marshal.StructureToPtr(format, formatPointer, false);
                client.Initialize(0, StreamLoopback, 10_000_000, 0, formatPointer, Guid.Empty);
            }
            finally
            {
                Marshal.FreeHGlobal(formatPointer);
            }
            client.GetService(CaptureClientIid, out var capturePointer);
            _captureClient = (IAudioCaptureClientNative)Marshal.GetObjectForIUnknown(capturePointer);
            Marshal.Release(capturePointer);
            client.Start();
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    _captureClient.GetNextPacketSize(out var packetFrames);
                    if (packetFrames == 0)
                    {
                        await Task.Delay(3, cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    while (packetFrames > 0)
                    {
                        _captureClient.GetBuffer(out var data, out var frames, out var flags, out _, out _);
                        try
                        {
                            var bytesPerFrame = format.nBlockAlign;
                            var bytes = checked((int)(frames * bytesPerFrame));
                            var managed = new byte[bytes];
                            if ((flags & 2) == 0)
                            {
                                Marshal.Copy(data, managed, 0, bytes);
                            }

                            DataAvailable?.Invoke(this, new WaveInEventArgs(managed, bytes));
                        }
                        finally
                        {
                            _captureClient.ReleaseBuffer(frames);
                        }

                        _captureClient.GetNextPacketSize(out packetFrames);
                    }
                }
            }
            finally
            {
                client.Stop();
            }

            RecordingStopped?.Invoke(this, new StoppedEventArgs(null));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            RecordingStopped?.Invoke(this, new StoppedEventArgs(null));
        }
        catch (Exception exception)
        {
            RecordingStopped?.Invoke(this, new StoppedEventArgs(exception));
        }
    }

    private async Task ActivateAsync(CancellationToken cancellationToken)
    {
        var parameters = new AudioClientActivationParams
        {
            ActivationType =  ProcessLoopbackActivationType,
            ProcessLoopbackParams = new AudioClientProcessLoopbackParams
            {
                TargetProcessId = _processId,
                ProcessLoopbackMode = IncludeProcessTree,
            },
        };
        var parameterSize = Marshal.SizeOf<AudioClientActivationParams>();
        var parameterPointer = Marshal.AllocHGlobal(parameterSize);
        var variantPointer = Marshal.AllocHGlobal(Marshal.SizeOf<PropVariantBlob>());
        try
        {
            Marshal.StructureToPtr(parameters, parameterPointer, false);
            Marshal.StructureToPtr(new PropVariantBlob
            {
                VariantType = VariantBlob,
                BlobSize = (uint)parameterSize,
                BlobData = parameterPointer,
            }, variantPointer, false);
            var handler = new ActivationHandler(_activation);
            var result = ActivateAudioInterfaceAsync(ProcessLoopbackDevice, AudioClientIid, variantPointer, handler, out var operation);
            Marshal.ThrowExceptionForHR(result);
            Marshal.Release(operation);
            _client = await _activation.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Marshal.FreeHGlobal(variantPointer);
            Marshal.FreeHGlobal(parameterPointer);
        }
    }

    private static WaveFormatEx MarshalToWaveFormat(WaveFormat format) => new()
    {
        wFormatTag = format.Encoding == WaveFormatEncoding.IeeeFloat ? (ushort)3 : (ushort)1,
        nChannels = (ushort)format.Channels,
        nSamplesPerSec = (uint)format.SampleRate,
        nAvgBytesPerSec = (uint)format.AverageBytesPerSecond,
        nBlockAlign = (ushort)format.BlockAlign,
        wBitsPerSample = (ushort)format.BitsPerSample,
        cbSize = 0,
    };

    private const int ProcessLoopbackActivationType = 1;
    private const int IncludeProcessTree = 0;

    [DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode)]
    private static extern int ActivateAudioInterfaceAsync(
        string deviceInterfacePath,
        [In] Guid riid,
        IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IntPtr operation);

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioClientActivationParams
    {
        public int ActivationType;
        public AudioClientProcessLoopbackParams ProcessLoopbackParams;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioClientProcessLoopbackParams
    {
        public uint TargetProcessId;
        public int ProcessLoopbackMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariantBlob
    {
        public ushort VariantType;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public uint BlobSize;
        public IntPtr BlobData;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [ComImport, Guid("41D1D2BC-5E6B-4b9c-9F3B-9E6F3F6E0F3E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler
    {
        void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClientNative
    {
        void Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, IntPtr format, Guid audioSessionGuid);
        void GetBufferSize(out uint bufferSize);
        void GetStreamLatency(out long latency);
        void GetCurrentPadding(out uint padding);
        void IsFormatSupported(int shareMode, WaveFormatEx format, out IntPtr closestMatch);
        void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr eventHandle);
        void GetService(Guid service, out IntPtr servicePointer);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioCaptureClientNative
    {
        void GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        void ReleaseBuffer(uint frames);
        void GetNextPacketSize(out uint frames);
    }

    private sealed class ActivationHandler(TaskCompletionSource<IAudioClientNative> completion) : IActivateAudioInterfaceCompletionHandler
    {
        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation)
        {
            try
            {
                operation.GetActivateResult(out var result, out var activated);
                Marshal.ThrowExceptionForHR(result);
                completion.TrySetResult((IAudioClientNative)activated);
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        }
    }
}

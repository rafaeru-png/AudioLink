using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace AudioLink.Windows.Capture;

/// <summary>
/// Envia os blocos float32 capturados pelo Windows para o servidor local do
/// AudioLink. A ponte não faz mixagem nem codec: o servidor local encaminha o
/// PCM diretamente ao celular pareado. A página de prévia continua podendo
/// receber os mesmos blocos, mas não é necessária no fluxo normal.
/// </summary>
public sealed class NativeAudioBridgeClient : IAsyncDisposable
{
    private const int MaxPacketBytes = 16 * 1024;
    private readonly Channel<byte[]> _packets = Channel.CreateBounded<byte[]>(
        new BoundedChannelOptions(48)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private ClientWebSocket? _socket;
    private CancellationTokenSource? _lifetime;
    private Task? _senderTask;
    private Task? _receiverTask;
    private int _disposed;

    public event EventHandler<Exception>? Faulted;
    public event EventHandler<NativeCaptureControl>? ControlReceived;

    public bool IsConnected => _socket?.State == WebSocketState.Open;

    public async Task ConnectAsync(
        Uri serverBaseUri,
        string sourceId,
        int sampleRate,
        int channels,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serverBaseUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        if (sampleRate <= 0 || channels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "O formato PCM precisa ser positivo.");
        }
        if (!IsLoopback(serverBaseUri.Host))
        {
            throw new InvalidOperationException("A ponte de áudio só pode usar o servidor local do próprio computador.");
        }

        var endpoint = CreateEndpoint(serverBaseUri);
        var socket = new ClientWebSocket();
        if (endpoint.Scheme == "wss" && IsLoopback(endpoint.Host))
        {
            // O script de desenvolvimento usa um certificado autoassinado. A
            // exceção é restrita ao loopback; uma instalação publicada deve
            // usar certificado confiável e remover esta permissão de dev.
            socket.Options.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        await socket.ConnectAsync(endpoint, timeout.Token).ConfigureAwait(false);

        var lifetime = new CancellationTokenSource();
        var previousSocket = Interlocked.Exchange(ref _socket, socket);
        var previousLifetime = Interlocked.Exchange(ref _lifetime, lifetime);
        previousLifetime?.Cancel();
        previousSocket?.Dispose();

        var hello = JsonSerializer.Serialize(new
        {
            type = "hello",
            sourceId,
            sampleRate,
            channels,
            encoding = "float32le",
        });
        var helloBytes = Encoding.UTF8.GetBytes(hello);
        await _sendGate.WaitAsync(lifetime.Token).ConfigureAwait(false);
        try
        {
            await socket.SendAsync(helloBytes, WebSocketMessageType.Text, true, lifetime.Token).ConfigureAwait(false);
        }
        finally
        {
            _sendGate.Release();
        }
        _senderTask = Task.Run(() => SendLoopAsync(socket, lifetime.Token), CancellationToken.None);
        _receiverTask = Task.Run(() => ReceiveLoopAsync(socket, lifetime.Token), CancellationToken.None);
    }

    public async Task<bool> SendCaptureModeAsync(string mode, CancellationToken cancellationToken = default)
    {
        if (mode is not ("computer" or "computer-mic") || _socket is not { State: WebSocketState.Open } socket)
        {
            return false;
        }

        var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            type = "capture-mode",
            mode,
        }));

        await _sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await socket.SendAsync(payload, WebSocketMessageType.Text, true, cancellationToken).ConfigureAwait(false);
            return true;
        }
        finally
        {
            _sendGate.Release();
        }
    }

    public bool TryEnqueue(AudioCaptureFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!IsConnected || Volatile.Read(ref _disposed) == 1 || frame.Samples.Length == 0)
        {
            return false;
        }

        var bytesPerSampleFrame = Math.Max(1, frame.Channels) * sizeof(float);
        var maxChunkBytes = Math.Max(bytesPerSampleFrame, (MaxPacketBytes / bytesPerSampleFrame) * bytesPerSampleFrame);
        var sourceBytes = MemoryMarshal.AsBytes(frame.Samples.AsSpan());
        var enqueued = false;

        for (var offset = 0; offset < sourceBytes.Length; offset += maxChunkBytes)
        {
            var length = Math.Min(maxChunkBytes, sourceBytes.Length - offset);
            var packet = new byte[length];
            sourceBytes.Slice(offset, length).CopyTo(packet);
            enqueued |= _packets.Writer.TryWrite(packet);
        }

        return enqueued;
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _packets.Writer.TryComplete();
        var lifetime = Interlocked.Exchange(ref _lifetime, null);
        lifetime?.Cancel();

        var socket = Interlocked.Exchange(ref _socket, null);
        if (socket is not null)
        {
            try
            {
                if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Encerrado", CancellationToken.None)
                        .ConfigureAwait(false);
                }
            }
            catch (WebSocketException)
            {
                // A desconexão já em andamento não precisa propagar ao
                // fechamento da janela.
            }
            finally
            {
                socket.Dispose();
            }
        }

        if (_senderTask is not null)
        {
            try
            {
                await _senderTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        if (_receiverTask is not null)
        {
            try
            {
                await _receiverTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        lifetime?.Dispose();
        _sendGate.Dispose();
    }

    private async Task SendLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var packet in _packets.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                if (socket.State != WebSocketState.Open)
                {
                    return;
                }

                await _sendGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    await socket.SendAsync(packet, WebSocketMessageType.Binary, true, cancellationToken)
                        .ConfigureAwait(false);
                }
                finally
                {
                    _sendGate.Release();
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Faulted?.Invoke(this, exception);
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();

        try
        {
            while (!cancellationToken.IsCancellationRequested
                && (socket.State is WebSocketState.Open or WebSocketState.CloseReceived))
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken)
                    .ConfigureAwait(false);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                if (result.MessageType != WebSocketMessageType.Text)
                {
                    continue;
                }

                if (message.Length + result.Count > 64 * 1024)
                {
                    throw new InvalidOperationException("O controle recebido excedeu o tamanho permitido.");
                }

                message.Write(buffer, 0, result.Count);
                if (result.EndOfMessage)
                {
                    HandleControlMessage(message.GetBuffer().AsSpan(0, checked((int)message.Length)));
                    message.SetLength(0);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (WebSocketException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            Faulted?.Invoke(this, exception);
        }
    }

    private void HandleControlMessage(ReadOnlySpan<byte> payload)
    {
        using var document = JsonDocument.Parse(payload.ToArray());
        var root = document.RootElement;
        if (!root.TryGetProperty("type", out var type)
            || !string.Equals(type.GetString(), "capture-mode", StringComparison.Ordinal))
        {
            return;
        }

        if (!root.TryGetProperty("mode", out var modeElement))
        {
            return;
        }

        var mode = modeElement.GetString();
        if (mode is not ("computer" or "computer-mic"))
        {
            return;
        }

        ControlReceived?.Invoke(this, new NativeCaptureControl(mode));
    }

    private static Uri CreateEndpoint(Uri serverBaseUri)
    {
        var scheme = serverBaseUri.Scheme switch
        {
            "http" => "ws",
            "https" => "wss",
            "ws" or "wss" => serverBaseUri.Scheme,
            _ => throw new ArgumentException("A URL do servidor precisa usar http, https, ws ou wss.", nameof(serverBaseUri)),
        };
        var path = serverBaseUri.AbsolutePath.TrimEnd('/') + "/native-audio";
        var builder = new UriBuilder(serverBaseUri)
        {
            Scheme = scheme,
            Path = path,
            Query = "role=native",
        };
        return builder.Uri;
    }

    private static bool IsLoopback(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "::1", StringComparison.OrdinalIgnoreCase);
}

public sealed record NativeCaptureControl(string Mode);

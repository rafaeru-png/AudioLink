using System.Diagnostics;
using AudioLink.Windows.Capture;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

using var capture = WasapiCaptureSource.CreateSystemLoopback("capture-probe");
capture.CaptureFaulted += (_, exception) => Console.Error.WriteLine($"capture-error: {exception.Message}");
capture.Start();

NativeAudioBridgeClient? bridge = null;
var bridgeIndex = Array.FindIndex(args, argument => string.Equals(argument, "--bridge", StringComparison.OrdinalIgnoreCase));
if (bridgeIndex >= 0 && bridgeIndex + 1 < args.Length)
{
    if (!Uri.TryCreate(args[bridgeIndex + 1], UriKind.Absolute, out var serverUri))
    {
        throw new UriFormatException("URL de ponte invÃ¡lida.");
    }

    var bridgeFormat = capture.Format ?? throw new InvalidOperationException("Formato WASAPI indisponÃ­vel.");
    bridge = new NativeAudioBridgeClient();
    bridge.Faulted += (_, exception) => Console.Error.WriteLine($"bridge-error: {exception.Message}");
    await bridge.ConnectAsync(serverUri, capture.SourceId, bridgeFormat.SampleRate, bridgeFormat.Channels);
    Console.WriteLine($"bridge=connected:{serverUri}");
}

WaveOutEvent? output = null;
if (args.Contains("--tone", StringComparer.OrdinalIgnoreCase))
{
    var tone = new SignalGenerator(48000, 2)
    {
        Gain = 0.08,
        Frequency = 440,
        Type = SignalGeneratorType.Sin,
    };
    output = new WaveOutEvent();
    output.Init(tone);
    output.Play();
}

var stopwatch = Stopwatch.StartNew();
var blockCount = 0;
var sampleCount = 0L;
var peak = 0f;
while (stopwatch.Elapsed < TimeSpan.FromSeconds(4))
{
    while (capture.TryRead(out var frame))
    {
        if (frame is null)
        {
            continue;
        }

        blockCount++;
        sampleCount += frame.Samples.Length;
        bridge?.TryEnqueue(frame);
        foreach (var sample in frame.Samples)
        {
            peak = Math.Max(peak, Math.Abs(sample));
        }
    }

    Thread.Sleep(20);
}

capture.Stop();
if (bridge is not null)
{
    await Task.Delay(200);
    await bridge.DisposeAsync();
}
output?.Stop();
output?.Dispose();
var format = capture.Format is null
    ? "unknown"
    : $"{capture.Format.SampleRate} Hz / {capture.Format.Channels} ch / {capture.Format.BitsPerSample} bit / {capture.Format.Encoding}";
Console.WriteLine($"format={format}");
Console.WriteLine($"blocks={blockCount}; samples={sampleCount}; peak={peak:0.000000}; dropped={capture.DroppedFrames}");
return blockCount > 0 ? 0 : 2;

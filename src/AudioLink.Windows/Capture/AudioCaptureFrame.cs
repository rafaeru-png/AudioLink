namespace AudioLink.Windows.Capture;

/// <summary>
/// Um bloco de PCM já convertido para float32 intercalado.
/// A captura nativa produz blocos curtos; o consumidor é responsável por
/// enfileirar, mixar ou encaminhar os blocos sem bloquear o callback do WASAPI.
/// </summary>
public sealed record AudioCaptureFrame(
    string SourceId,
    float[] Samples,
    int SampleRate,
    int Channels,
    long TimestampTicks);

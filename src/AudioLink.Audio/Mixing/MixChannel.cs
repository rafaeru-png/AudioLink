namespace AudioLink.Audio.Mixing;

/// <summary>
/// Bloco PCM intercalado em float32. Todas as fontes de um mix precisam ter o
/// mesmo sample rate e número de canais; a conversão/resampling pertence à
/// camada de captura, não ao callback de mixagem.
/// </summary>
public sealed record MixChannel(
    string Id,
    ReadOnlyMemory<float> Samples,
    int SampleRate,
    int Channels,
    float Gain,
    bool IsMuted);

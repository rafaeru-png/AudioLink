namespace AudioLink.Audio.Mixing;

public sealed record MixResult(
    float[] Samples,
    IReadOnlyDictionary<string, MeterReading> PreFader,
    IReadOnlyDictionary<string, MeterReading> PostFader,
    MeterReading MasterPreProtection,
    MeterReading MasterPostProtection,
    int ClippedSamples,
    int SampleRate,
    int Channels);

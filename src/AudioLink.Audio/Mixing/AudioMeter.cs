namespace AudioLink.Audio.Mixing;

public readonly record struct MeterReading(float Peak, double DbFs, double VisualPercent)
{
    public bool IsSilent => Peak <= float.Epsilon;
}

public static class AudioMeter
{
    public const double MinimumDbFs = -60d;

    public static MeterReading Measure(ReadOnlySpan<float> samples)
    {
        var peak = 0f;

        foreach (var sample in samples)
        {
            if (!float.IsFinite(sample))
            {
                continue;
            }

            peak = Math.Max(peak, Math.Abs(sample));
        }

        var dbFs = peak <= float.Epsilon
            ? double.NegativeInfinity
            : 20d * Math.Log10(peak);
        var visualPercent = double.IsNegativeInfinity(dbFs)
            ? 0d
            : Math.Clamp((dbFs - MinimumDbFs) / -MinimumDbFs * 100d, 0d, 100d);

        return new MeterReading(peak, dbFs, visualPercent);
    }
}

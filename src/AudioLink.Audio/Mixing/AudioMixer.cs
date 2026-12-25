namespace AudioLink.Audio.Mixing;

/// <summary>
/// Motor determinístico de soma PCM. Não altera volume global do Windows e não
/// conhece UI, rede ou captura de dispositivo.
/// </summary>
public static class AudioMixer
{
    public static MixResult Mix(IReadOnlyList<MixChannel> channels, float masterGain = 1f)
    {
        ArgumentNullException.ThrowIfNull(channels);

        if (channels.Count == 0)
        {
            return new MixResult(
                Array.Empty<float>(),
                new Dictionary<string, MeterReading>(),
                new Dictionary<string, MeterReading>(),
                new MeterReading(0f, double.NegativeInfinity, 0d),
                new MeterReading(0f, double.NegativeInfinity, 0d),
                0,
                0,
                0);
        }

        var first = channels[0];
        if (first.SampleRate <= 0 || first.Channels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(channels), "Sample rate e canais precisam ser positivos.");
        }

        foreach (var channel in channels)
        {
            if (channel.SampleRate != first.SampleRate || channel.Channels != first.Channels)
            {
                throw new ArgumentException("Todas as fontes precisam estar no mesmo formato PCM antes da mixagem.", nameof(channels));
            }
        }

        var length = channels.Max(channel => channel.Samples.Length);
        var summed = new float[length];
        var preFader = new Dictionary<string, MeterReading>(StringComparer.Ordinal);
        var postFader = new Dictionary<string, MeterReading>(StringComparer.Ordinal);

        foreach (var channel in channels)
        {
            var input = channel.Samples.Span;
            var pre = AudioMeter.Measure(input);
            var effectiveGain = channel.IsMuted ? 0f : Math.Clamp(channel.Gain, 0f, 1.5f);
            var postPeak = 0f;

            for (var index = 0; index < input.Length; index++)
            {
                var sample = float.IsFinite(input[index]) ? input[index] : 0f;
                var processed = sample * effectiveGain;
                postPeak = Math.Max(postPeak, Math.Abs(processed));
                summed[index] += processed;
            }

            preFader[channel.Id] = pre;
            postFader[channel.Id] = CreateReading(postPeak);
        }

        var safeMasterGain = Math.Clamp(masterGain, 0f, 1.5f);
        var output = new float[length];
        var masterPrePeak = 0f;
        var masterPostPeak = 0f;
        var clippedSamples = 0;

        for (var index = 0; index < summed.Length; index++)
        {
            var raw = summed[index] * safeMasterGain;
            var finiteRaw = float.IsFinite(raw) ? raw : 0f;
            var absolute = Math.Abs(finiteRaw);
            masterPrePeak = Math.Max(masterPrePeak, absolute);
            if (absolute > 1f)
            {
                clippedSamples++;
            }

            var safe = Math.Clamp(finiteRaw, -1f, 1f);
            output[index] = safe;
            masterPostPeak = Math.Max(masterPostPeak, Math.Abs(safe));
        }

        return new MixResult(
            output,
            preFader,
            postFader,
            CreateReading(masterPrePeak),
            CreateReading(masterPostPeak),
            clippedSamples,
            first.SampleRate,
            first.Channels);
    }

    private static MeterReading CreateReading(float peak)
    {
        var dbFs = peak <= float.Epsilon
            ? double.NegativeInfinity
            : 20d * Math.Log10(peak);
        var visualPercent = double.IsNegativeInfinity(dbFs)
            ? 0d
            : Math.Clamp((dbFs - AudioMeter.MinimumDbFs) / -AudioMeter.MinimumDbFs * 100d, 0d, 100d);
        return new MeterReading(peak, dbFs, visualPercent);
    }
}

namespace AudioLink.Audio.Mixing;

/// <summary>
/// Fixtures determinísticas para testes e para a tela de demonstração. Nunca
/// são usadas como fallback silencioso da captura normal.
/// </summary>
public static class AudioFixtures
{
    public static float[] SineWave(int sampleRate, double frequency, int sampleCount, double phase = 0d)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (frequency <= 0) throw new ArgumentOutOfRangeException(nameof(frequency));
        if (sampleCount < 0) throw new ArgumentOutOfRangeException(nameof(sampleCount));

        var output = new float[sampleCount];
        var increment = 2d * Math.PI * frequency / sampleRate;
        for (var index = 0; index < output.Length; index++)
        {
            output[index] = (float)Math.Sin(phase + index * increment);
        }

        return output;
    }

    public static float[] Silence(int sampleCount)
    {
        if (sampleCount < 0) throw new ArgumentOutOfRangeException(nameof(sampleCount));
        return new float[sampleCount];
    }
}

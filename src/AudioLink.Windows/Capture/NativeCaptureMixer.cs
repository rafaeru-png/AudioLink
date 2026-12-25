namespace AudioLink.Windows.Capture;

/// <summary>
/// Combina a saída geral do computador com uma entrada física opcional.
/// O loopback do Windows é a referência temporal do mix; a entrada é
/// convertida para o mesmo formato e mantida em uma fila curta para evitar
/// que uma diferença de tamanho de bloco introduza silêncio ou atraso grande.
/// </summary>
public sealed class NativeCaptureMixer
{
    private readonly object _gate = new();
    private readonly int _sampleRate;
    private readonly int _channels;
    private readonly Queue<float> _inputSamples = new();
    private readonly int _maxQueuedSamples;
    private bool _includeInput;

    public NativeCaptureMixer(int sampleRate, int channels)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        }

        if (channels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(channels));
        }

        _sampleRate = sampleRate;
        _channels = channels;
        _maxQueuedSamples = checked(sampleRate * channels / 4);
    }

    public bool IncludeInput
    {
        get
        {
            lock (_gate)
            {
                return _includeInput;
            }
        }
        set
        {
            lock (_gate)
            {
                _includeInput = value;
                if (!value)
                {
                    _inputSamples.Clear();
                }
            }
        }
    }

    public void AddInput(AudioCaptureFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        lock (_gate)
        {
            if (!_includeInput)
            {
                return;
            }

            foreach (var sample in ConvertToTarget(frame))
            {
                _inputSamples.Enqueue(sample);
            }

            while (_inputSamples.Count > _maxQueuedSamples)
            {
                _inputSamples.Dequeue();
            }
        }
    }

    public AudioCaptureFrame Mix(AudioCaptureFrame computerFrame, float masterGain = 1f)
    {
        ArgumentNullException.ThrowIfNull(computerFrame);

        if (computerFrame.SampleRate != _sampleRate || computerFrame.Channels != _channels)
        {
            throw new ArgumentException("A saída do computador mudou de formato durante a captura.", nameof(computerFrame));
        }

        var safeMasterGain = Math.Clamp(float.IsFinite(masterGain) ? masterGain : 1f, 0f, 1.5f);

        lock (_gate)
        {
            if ((!_includeInput || _inputSamples.Count == 0) && Math.Abs(safeMasterGain - 1f) < 0.0001f)
            {
                return computerFrame;
            }

            var output = new float[computerFrame.Samples.Length];
            for (var index = 0; index < output.Length; index++)
            {
                var input = _inputSamples.Count > 0 ? _inputSamples.Dequeue() : 0f;
                var computer = computerFrame.Samples[index];
                var summed = ((float.IsFinite(computer) ? computer : 0f)
                    + (float.IsFinite(input) ? input : 0f)) * safeMasterGain;
                output[index] = Math.Clamp(summed, -1f, 1f);
            }

            return computerFrame with
            {
                SourceId = _includeInput ? "computer-and-input" : "computer",
                Samples = output,
            };
        }
    }

    public void ClearInput()
    {
        lock (_gate)
        {
            _inputSamples.Clear();
        }
    }

    private float[] ConvertToTarget(AudioCaptureFrame frame)
    {
        if (frame.SampleRate <= 0 || frame.Channels <= 0 || frame.Samples.Length == 0)
        {
            return Array.Empty<float>();
        }

        var sourceFrames = frame.Samples.Length / frame.Channels;
        if (sourceFrames == 0)
        {
            return Array.Empty<float>();
        }

        var targetFrames = Math.Max(1, (int)Math.Round(sourceFrames * (double)_sampleRate / frame.SampleRate));
        var converted = new float[checked(targetFrames * _channels)];

        for (var targetFrame = 0; targetFrame < targetFrames; targetFrame++)
        {
            var sourcePosition = targetFrame * (double)frame.SampleRate / _sampleRate;
            var sourceIndex = Math.Min((int)sourcePosition, sourceFrames - 1);
            var nextIndex = Math.Min(sourceIndex + 1, sourceFrames - 1);
            var fraction = (float)(sourcePosition - sourceIndex);

            for (var channel = 0; channel < _channels; channel++)
            {
                var first = ReadChannel(frame.Samples, frame.Channels, sourceIndex, channel);
                var next = ReadChannel(frame.Samples, frame.Channels, nextIndex, channel);
                converted[targetFrame * _channels + channel] = first + (next - first) * fraction;
            }
        }

        return converted;
    }

    private static float ReadChannel(float[] samples, int sourceChannels, int frameIndex, int targetChannel)
    {
        if (sourceChannels == 1)
        {
            return samples[frameIndex];
        }

        if (targetChannel < sourceChannels)
        {
            return samples[frameIndex * sourceChannels + targetChannel];
        }

        var sum = 0f;
        for (var channel = 0; channel < sourceChannels; channel++)
        {
            sum += samples[frameIndex * sourceChannels + channel];
        }

        return sum / sourceChannels;
    }
}

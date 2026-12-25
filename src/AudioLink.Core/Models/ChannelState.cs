using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AudioLink.Core.Models;

public sealed class ChannelState : INotifyPropertyChanged
{
    private float _gain = 1f;
    private bool _isMuted;

    public ChannelState(SourceDescriptor source)
    {
        Source = source ?? throw new ArgumentNullException(nameof(source));
    }

    public SourceDescriptor Source { get; }

    /// <summary>
    /// Ganho linear. 1.0 = ganho unitário; 1.5 = +3.5 dB aproximadamente.
    /// </summary>
    public float Gain
    {
        get => _gain;
        set
        {
            var next = Math.Clamp(value, 0f, 1.5f);
            if (Math.Abs(_gain - next) < 0.0001f)
            {
                return;
            }

            _gain = next;
            OnPropertyChanged();
        }
    }

    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (_isMuted == value)
            {
                return;
            }

            _isMuted = value;
            OnPropertyChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

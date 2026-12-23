using System.ComponentModel;
using System.Runtime.CompilerServices;
using GamerDeck.Audio;

namespace GamerDeck;

/// <summary>One line on screen: an input, or the AI's voice.</summary>
public class Row : INotifyPropertyChanged
{
    private bool _muted;
    private KeyBind? _key;
    private string _status = "";
    private double _level;
    private bool _waitingForKey;

    public string Name { get; init; } = "";
    public AudioDevice? Device { get; init; } // null for the AI voice row
    public InputCapture? Capture { get; set; }
    public bool IsInput => Device is not null;

    public bool Muted
    {
        get => _muted;
        set { _muted = value; Changed(); Changed(nameof(MuteText)); }
    }

    public KeyBind? Key
    {
        get => _key;
        set { _key = value; Changed(); Changed(nameof(KeyText)); }
    }

    public bool WaitingForKey
    {
        get => _waitingForKey;
        set { _waitingForKey = value; Changed(); Changed(nameof(KeyText)); }
    }

    public string MuteText => Muted ? "Unmute" : "Mute";
    public string KeyText => WaitingForKey ? "Press keys (Esc cancels)" : Key is null ? "Set key" : $"Key: {Key.Text}";

    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; Changed(); } }
    }

    public double Level
    {
        get => _level;
        set { _level = value; Changed(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

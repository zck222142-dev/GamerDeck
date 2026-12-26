// Push to talk: hold a key, speak, let go.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GamerDeck.Audio;
using GamerDeck.Voice;

namespace GamerDeck;

public partial class MainWindow
{
    private const int LongestTalk = 60 * 16000; // one minute

    private readonly DispatcherTimer _talkTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private InputCapture? _talk;
    private bool _talkIsTemporary, _settingTalkKey, _keyWasDown, _finishing;

    private void SetUpTalk()
    {
        var mics = new List<AudioDevice>();
        try { mics = AudioDevices.List().Where(d => !d.IsDesktop).ToList(); }
        catch (Exception e) { Message.Text = "Could not list microphones: " + e.Message; }

        TalkMicBox.ItemsSource = mics;
        TalkMicBox.SelectedItem =
            mics.FirstOrDefault(m => m.Id == _settings.TalkMicId)
            ?? mics.FirstOrDefault(m => m.Name.Contains("Microphone", StringComparison.OrdinalIgnoreCase))
            ?? mics.FirstOrDefault();
        TalkMicBox.SelectionChanged += (_, _) =>
        {
            if (TalkMicBox.SelectedItem is AudioDevice mic) { _settings.TalkMicId = mic.Id; _settings.Save(); }
        };
        ShowTalkKey();

        PreviewKeyDown += TalkKeyPressed;
        PreviewMouseDown += TalkMousePressed;
        _talkTimer.Tick += async (_, _) => await CheckTalkKey();
        _talkTimer.Start();
    }

    // Reading the key's state (not claiming it) means the game still gets the key too.
    private async Task CheckTalkKey()
    {
        if (_settingTalkKey || _finishing || _settings.TalkKey == 0) return;
        bool down = (GetAsyncKeyState((int)_settings.TalkKey) & 0x8000) != 0;
        bool pressed = down && !_keyWasDown;
        _keyWasDown = down;

        if (_talk is null) { if (pressed) StartTalking(); return; }
        if (down && _talk.RecordedSamples < LongestTalk) return;
        await StopTalking();
    }

    private void StartTalking()
    {
        if (TalkMicBox.SelectedItem is not AudioDevice mic) { Message.Text = "Pick your mic on the SETUP tab."; return; }
        var row = _rows.FirstOrDefault(r => r.Device?.Id == mic.Id);
        if (row is { Muted: true }) { Message.Text = "Your mic is muted on the INPUTS tab."; return; }

        _speaker.Stop();
        _talk = row?.Capture;
        _talkIsTemporary = _talk is null;
        _talk ??= new InputCapture(mic);
        _talk.StartRecording();
        Busy.Text = "Listening... let go when you're done.";
        Message.Text = "";
    }

    private async Task StopTalking()
    {
        var capture = _talk!;
        _finishing = true;
        try
        {
            await Task.Delay(200); // catch the end of the last word
            var samples = capture.StopRecording();
            if (_talkIsTemporary) capture.Dispose();
            _talk = null;
            Busy.Text = "";

            // Muting while talking throws the recording away.
            var mic = TalkMicBox.SelectedItem as AudioDevice;
            if (_rows.Any(r => r.Device?.Id == mic?.Id && r.Muted)) return;
            if (samples.Length < 16000 / 3) { Message.Text = "Hold the key while you talk."; return; }
            if (!samples.Any(s => Math.Abs((int)s) > 500))
            {
                Message.Text = "I heard only silence. Check your mic on the SETUP tab.";
                return;
            }
            if (!SendButton.IsEnabled) { Message.Text = "I'm still thinking. Try again in a moment."; return; }

            string heard;
            SendButton.IsEnabled = false;
            Busy.Text = "Working out what you said...";
            try { heard = await _local.TranscribeAsync(Wav.FromSamples(samples)); }
            finally { SendButton.IsEnabled = true; Busy.Text = ""; }

            if (heard.Length == 0) { Message.Text = "I didn't catch that."; return; }
            _ = Send(heard, typed: false); // don't block the talk key while it thinks
        }
        catch (Exception e) { Say("GamerDeck", "I couldn't understand that: " + e.Message); }
        finally { _finishing = false; }
    }

    private void ShowTalkKey() => TalkKeyButton.Content =
        _settingTalkKey ? "Press a key or side mouse button (Esc cancels)"
        : _settings.TalkKey == 0 ? "Set talk key"
        : "Hold to talk: " + KeyName(_settings.TalkKey);

    private static string KeyName(uint key) => key switch
    {
        0x05 => "Mouse button 4",
        0x06 => "Mouse button 5",
        _ => KeyInterop.KeyFromVirtualKey((int)key).ToString()
    };

    private void SetTalkKey_Click(object sender, RoutedEventArgs e)
    {
        _settingTalkKey = true;
        ShowTalkKey();
    }

    private void TalkKeyPressed(object sender, KeyEventArgs e)
    {
        if (!_settingTalkKey) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        FinishTalkKey(key == Key.Escape ? null : (uint)KeyInterop.VirtualKeyFromKey(key));
    }

    private void TalkMousePressed(object sender, MouseButtonEventArgs e)
    {
        if (!_settingTalkKey || e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2)) return;
        e.Handled = true;
        FinishTalkKey(e.ChangedButton == MouseButton.XButton1 ? 0x05u : 0x06u);
    }

    private void FinishTalkKey(uint? key)
    {
        _settingTalkKey = false;
        if (key is { } chosen)
        {
            _settings.TalkKey = chosen;
            _settings.Save();
            _keyWasDown = true; // don't start recording from the press that set it
        }
        ShowTalkKey();
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
}

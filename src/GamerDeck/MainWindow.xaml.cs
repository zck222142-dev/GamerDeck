using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using GamerDeck.Audio;
using GamerDeck.Update;

namespace GamerDeck;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<Row> _rows = new();
    private readonly Settings _settings = Settings.Load();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Row _ai;
    private readonly Updater _updater = new();
    private Hotkeys? _hotkeys;
    private Row? _waiting;

    public MainWindow()
    {
        InitializeComponent();
        _ai = new Row { Name = "AI voice", Muted = _settings.AiMuted, Key = _settings.AiKey };
        _rows.Add(_ai);
        foreach (var saved in _settings.Inputs)
        {
            var device = new AudioDevice(saved.DeviceId, saved.Name, saved.IsDesktop);
            AddRow(device, saved.Muted, saved.Key);
        }
        Rows.ItemsSource = _rows;
        RefreshDevices();

        SourceInitialized += (_, _) =>
        {
            _hotkeys = new Hotkeys(new WindowInteropHelper(this).Handle);
            RegisterKeys();
        };
        PreviewKeyDown += OnKey;
        _timer.Tick += (_, _) => UpdateMeters();
        _timer.Start();
        SetUpChat();
        SetUpTalk();
        UpdateText.Text = "Version " + Updater.FullVersion;
        Loaded += async (_, _) =>
        {
            await CheckForUpdate();
            if (Updater.UpdateProblem is not null) UpdateText.Text = Updater.UpdateProblem;
        };
    }

    private void AddRow(AudioDevice device, bool muted, KeyBind? key)
    {
        var row = new Row { Name = device.Label, Device = device, Muted = muted, Key = key };
        if (!muted) row.Capture = new InputCapture(device);
        _rows.Add(row);
    }

    private void RefreshDevices()
    {
        try
        {
            Devices.ItemsSource = AudioDevices.List();
            Devices.SelectedIndex = Devices.Items.Count > 0 ? 0 : -1;
        }
        catch (Exception e) { Message.Text = "Could not list audio devices: " + e.Message; }
    }

    private void UpdateMeters()
    {
        foreach (var row in _rows)
        {
            if (!row.IsInput) { row.Status = row.Muted ? "Muted" : "On"; continue; }
            // Square root makes quiet speech visible on the bar.
            row.Level = Math.Sqrt(row.Capture?.Level ?? 0);
            row.Status = row.Muted ? "Muted"
                : row.Capture?.Working == true ? "Listening"
                : "Can't hear this device. Retrying...";
        }
    }

    private void ToggleMute(Row row)
    {
        row.Muted = !row.Muted;
        if (row == _ai && row.Muted) _speaker.Stop();
        if (row.Device is not null)
        {
            row.Capture?.Dispose();
            row.Capture = row.Muted ? null : new InputCapture(row.Device);
        }
        Save();
    }

    private void RegisterKeys()
    {
        if (_hotkeys is null) return;
        _hotkeys.Clear();
        var failed = new List<string>();
        foreach (var row in _rows)
            if (row.Key is not null && !_hotkeys.Add(row.Key, () => ToggleMute(row)))
                failed.Add(row.Key.Text);
        Message.Text = failed.Count == 0 ? ""
            : "These keys are already taken, pick others: " + string.Join(", ", failed);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_waiting is null) return;
        e.Handled = true;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape) { StopWaiting(); return; }

        var bind = Hotkeys.FromPress(key, Keyboard.Modifiers, out string? problem);
        if (problem is not null) Message.Text = problem;
        if (bind is null) return;
        _waiting.Key = bind;
        StopWaiting();
        Save();
    }

    private void StopWaiting()
    {
        if (_waiting is null) return;
        _waiting.WaitingForKey = false;
        _waiting = null;
        RegisterKeys();
    }

    private async Task CheckForUpdate()
    {
        UpdateButton.IsEnabled = false;
        var status = await _updater.CheckAsync();
        UpdateText.Text = status.Error
            ?? (status.Available ? $"Version {status.Latest} is ready. You have {status.Current}."
                                 : $"Version {status.Current}. You're up to date.");
        UpdateButton.Content = status.Available ? "Update now" : "Check for updates";
        UpdateButton.IsEnabled = true;
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (!_updater.Status.Available) { await CheckForUpdate(); return; }
        UpdateButton.IsEnabled = false;
        UpdateText.Text = "Downloading the update...";
        if (await _updater.ApplyAsync()) { Close(); return; }
        UpdateText.Text = "Update failed: " + _updater.Status.Error;
        UpdateButton.IsEnabled = true;
    }

    private static Row RowOf(object sender) => (Row)((FrameworkElement)sender).DataContext;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (Devices.SelectedItem is not AudioDevice device) return;
        if (_rows.Any(r => r.Device?.Id == device.Id)) { Message.Text = "That input is already added."; return; }
        AddRow(device, false, null);
        Message.Text = "";
        Save();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshDevices();
    private void Mute_Click(object sender, RoutedEventArgs e) => ToggleMute(RowOf(sender));

    private void SetKey_Click(object sender, RoutedEventArgs e)
    {
        StopWaiting();
        _waiting = RowOf(sender);
        _waiting.WaitingForKey = true;
        _hotkeys?.Clear(); // so a key that is already bound can still be pressed here
    }

    private void ClearKey_Click(object sender, RoutedEventArgs e)
    {
        StopWaiting();
        RowOf(sender).Key = null;
        RegisterKeys();
        Save();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        StopWaiting();
        var row = RowOf(sender);
        row.Capture?.Dispose();
        _rows.Remove(row);
        RegisterKeys();
        Save();
    }

    private void Save()
    {
        _settings.AiMuted = _ai.Muted;
        _settings.AiKey = _ai.Key;
        _settings.Inputs = _rows.Where(r => r.Device is not null).Select(r => new InputSetting
        {
            DeviceId = r.Device!.Id, Name = r.Device.Name, IsDesktop = r.Device.IsDesktop,
            Muted = r.Muted, Key = r.Key
        }).ToList();
        _settings.Save();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _timer.Stop();
        _talkTimer.Stop();
        if (_talkIsTemporary) _talk?.Dispose();
        _speaker.Dispose();
        _settings.Game = GameBox.Text.Trim();
        _settings.Save();
        _hotkeys?.Clear();
        foreach (var row in _rows) row.Capture?.Dispose();
        base.OnClosing(e);
    }
}

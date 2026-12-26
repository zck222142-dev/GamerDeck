using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using GamerDeck.Ai;
using GamerDeck.Vision;
using GamerDeck.Voice;

namespace GamerDeck;

public record ChatLine(string Who, string Text);

public partial class MainWindow
{
    private readonly ObservableCollection<ChatLine> _chat = new();
    private readonly Claude _claude = new();
    private readonly Local _local = new();
    private readonly Speaker _speaker = new();
    private double _spent;

    private void SetUpChat()
    {
        Chat.ItemsSource = _chat;
        Say("GamerDeck", "Hi! Pick a brain on the SETUP tab, then talk to me here.");

        ModelBox.ItemsSource = Claude.Brains;
        ModelBox.SelectedItem = Claude.Brains.FirstOrDefault(b => b.Id == _settings.Brain) ?? Claude.Brains[0];
        ModelBox.SelectionChanged += (_, _) =>
        {
            _settings.Brain = ((BrainChoice)ModelBox.SelectedItem).Id;
            _settings.Save();
            ShowBrainSetup();
        };
        LocalBox.ItemsSource = Local.Models;
        LocalBox.SelectedItem = Local.Models.FirstOrDefault(l => l.Name == _settings.LocalModel) ?? Local.Models[0];
        LocalBox.SelectionChanged += (_, _) => { _settings.LocalModel = ((LocalModel)LocalBox.SelectedItem).Name; _settings.Save(); };
        ShowBrainSetup();

        GameBox.Text = _settings.Game;
        KeyText.Text = KeyStore.Load() is null ? "No key saved yet." : "A key is saved.";

        VoiceBox.ItemsSource = _speaker.Voices;
        VoiceBox.SelectedItem = _speaker.Voices.Contains(_settings.VoiceName) ? _settings.VoiceName : _speaker.Voices.FirstOrDefault();
        VoiceBox.SelectionChanged += (_, _) => { _settings.VoiceName = VoiceBox.SelectedItem as string ?? ""; _settings.Save(); };

        Tabs.SelectionChanged += (_, e) => { if (e.Source == Tabs) ShowNotes(); };
        Loaded += async (_, _) => await ListCameras();
    }

    private async Task ListCameras()
    {
        try
        {
            var cameras = await CaptureCard.ListAsync();
            CameraBox.ItemsSource = cameras;
            CameraBox.SelectedItem = cameras.FirstOrDefault(c => c.Id == _settings.CameraId) ?? cameras.FirstOrDefault();
            CameraBox.SelectionChanged += (_, _) =>
            {
                if (CameraBox.SelectedItem is Camera camera) { _settings.CameraId = camera.Id; _settings.Save(); }
            };
        }
        catch (Exception e) { Message.Text = "Could not list capture devices: " + e.Message; }
    }

    private async Task<byte[]> Look()
    {
        if (CameraBox.SelectedItem is not Camera camera)
            throw new InvalidOperationException("No capture card picked on the SETUP tab.");
        try { return await CaptureCard.LookAsync(camera.Id); }
        catch (Exception e)
        {
            throw new InvalidOperationException(
                $"I couldn't see the game. Another app (Discord?) may be using {camera.Name}. ({e.Message})");
        }
    }

    private void Say(string who, string text)
    {
        _chat.Add(new ChatLine(who, text));
        if (_chat.Count > 200) _chat.RemoveAt(0);
        ChatScroll.ScrollToEnd();
    }

    private async Task Send(string? spoken = null, bool typed = true)
    {
        var question = (spoken ?? Input.Text).Trim();
        if (question.Length == 0 || !SendButton.IsEnabled) return;
        var brain = (BrainChoice)ModelBox.SelectedItem;
        bool local = brain.Id == "local";
        var key = local ? null : KeyStore.Load();
        if (!local && key is null) { Say("GamerDeck", "I need an API key first. It goes on the SETUP tab."); return; }

        SendButton.IsEnabled = false;
        _speaker.Stop();
        Say("You", question);
        if (typed) Input.Clear();
        try
        {
            byte[]? picture = null;
            if (LookBox.IsChecked == true) { Busy.Text = "Looking..."; picture = await Look(); }
            Busy.Text = "Thinking...";
            var game = GameBox.Text.Trim();
            var reply = local
                ? await _local.AskAsync(((LocalModel)LocalBox.SelectedItem).Name, game, question, picture)
                : await _claude.AskAsync(key!, brain, game, question, picture);
            _spent += reply.Cost;
            CostText.Text = _spent > 0 ? $"About ${_spent:0.000} spent since opening" : "Free: running on this PC";
            Say("GamerDeck", reply.Text);
            if (!_ai.Muted) _speaker.Say(reply.Text.Split("\n\nSources:")[0], _settings.VoiceName);
        }
        catch (Exception e)
        {
            Say("GamerDeck", "Something went wrong: " + e.Message);
            if (typed) Input.Text = question;
        }
        finally
        {
            Busy.Text = "";
            SendButton.IsEnabled = true;
            if (typed) Input.Focus();
        }
    }

    private void ShowBrainSetup()
    {
        bool local = ((BrainChoice)ModelBox.SelectedItem).Id == "local";
        LocalPanel.Visibility = local ? Visibility.Visible : Visibility.Collapsed;
        ClaudePanel.Visibility = local ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void InstallOllama_Click(object sender, RoutedEventArgs e)
    {
        OllamaButton.IsEnabled = false;
        try
        {
            if (await _local.IsRunningAsync())
            {
                DownloadText.Text = "Ollama is already installed and running. Press Download model.";
                return;
            }
            var yes = MessageBox.Show(this,
                "This downloads Ollama's own install script from ollama.com and runs it " +
                "in a PowerShell window:\n\nirm https://ollama.com/install.ps1 | iex\n\nInstall Ollama now?",
                "Install Ollama", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (yes != MessageBoxResult.Yes) return;

            // Full path, so no other "powershell.exe" can be picked up by mistake.
            var shell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            Process.Start(new ProcessStartInfo(shell,
                "-NoProfile -NoExit -Command \"irm https://ollama.com/install.ps1 | iex\"") { UseShellExecute = true });
            DownloadText.Text = "Installing in the PowerShell window. When it's done, press Download model.";
        }
        catch (Exception ex) { DownloadText.Text = "Could not start the install: " + ex.Message; }
        finally { OllamaButton.IsEnabled = true; }
    }

    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        DownloadButton.IsEnabled = false;
        try
        {
            await _local.DownloadAsync(((LocalModel)LocalBox.SelectedItem).Name,
                new Progress<string>(text => DownloadText.Text = text));
            // Let the last progress message land before replacing it.
            await Task.Yield();
            DownloadText.Text = "Ready. Go to the CHAT tab and say hello.";
        }
        catch (Exception ex) { DownloadText.Text = ex.Message; }
        finally { DownloadButton.IsEnabled = true; }
    }

    private void ShowNotes()
    {
        try
        {
            var notes = Notes.Load(GameBox.Text.Trim());
            NotesBox.Text = notes.Count == 0
                ? "No notes yet. Ask me to remember something."
                : string.Join("\n\n", notes.AsEnumerable().Reverse().Select(n => $"{n.When:MMM d, h:mm tt}\n{n.Text}"));
        }
        catch (Exception e) { NotesBox.Text = "Could not read the notes: " + e.Message; }
    }

    private async void Send_Click(object sender, RoutedEventArgs e) => await Send();

    private async void Input_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; await Send(); }
    }

    private void Hush_Click(object sender, RoutedEventArgs e) => _speaker.Stop();

    private void SaveKey_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            KeyStore.Save(KeyBox.Password.Trim());
            KeyText.Text = KeyBox.Password.Trim().Length == 0 ? "Key removed." : "Key saved.";
            KeyBox.Clear();
        }
        catch (Exception ex) { KeyText.Text = "Could not save: " + ex.Message; }
    }

    private void Game_Changed(object sender, RoutedEventArgs e)
    {
        _settings.Game = GameBox.Text.Trim();
        _settings.Save();
    }

    private async void TestLook_Click(object sender, RoutedEventArgs e)
    {
        try { LookPreview.Source = Picture.Load(await Look()); Message.Text = ""; }
        catch (Exception ex) { Message.Text = ex.Message; }
    }

    private void TestVoice_Click(object sender, RoutedEventArgs e) =>
        _speaker.Say("Hello. This is how I sound.", _settings.VoiceName);
}

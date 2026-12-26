using System.IO;
using System.Text.Json;

namespace GamerDeck;

public class KeyBind
{
    public uint Modifiers { get; set; }
    public uint VirtualKey { get; set; }
    public string Text { get; set; } = "";
}

public class InputSetting
{
    public string DeviceId { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsDesktop { get; set; }
    public bool Muted { get; set; }
    public KeyBind? Key { get; set; }
}

public class Settings
{
    public List<InputSetting> Inputs { get; set; } = new();
    public bool AiMuted { get; set; }
    public string Brain { get; set; } = "local";
    public uint TalkKey { get; set; } = 0x77; // F8
    public string TalkMicId { get; set; } = "";
    public string LocalModel { get; set; } = "gemma4:e2b";
    public string Game { get; set; } = "Fallout 4";
    public string VoiceName { get; set; } = "";
    public string CameraId { get; set; } = "";
    public KeyBind? AiKey { get; set; }

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GamerDeck");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

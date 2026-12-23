using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace GamerDeck.Ai;

public record Note(DateTime When, string Text);

/// <summary>Notes per game, compressed. Pictures are small and capped in total size.</summary>
public static class Notes
{
    private const long PictureLimit = 500L * 1024 * 1024;

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GamerDeck", "notes");

    private static string Safe(string game)
    {
        var clean = string.Concat(game.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        return clean.Length == 0 ? "General" : clean;
    }

    public static List<Note> Load(string game)
    {
        var path = Path.Combine(Folder, Safe(game) + ".json.gz");
        if (!File.Exists(path)) return new();
        using var file = File.OpenRead(path);
        using var zip = new GZipStream(file, CompressionMode.Decompress);
        return JsonSerializer.Deserialize<List<Note>>(zip) ?? new();
    }

    public static void Add(string game, string text, byte[]? picture)
    {
        var notes = Load(game); // throws on a damaged file, so it is never overwritten
        var now = DateTime.Now;
        notes.Add(new Note(now, text));
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, Safe(game) + ".json.gz");
        using (var file = File.Create(path + ".tmp"))
        using (var zip = new GZipStream(file, CompressionLevel.SmallestSize))
            JsonSerializer.Serialize(zip, notes);
        File.Move(path + ".tmp", path, overwrite: true);
        if (picture is not null) SavePicture(game, now, picture);
    }

    private static void SavePicture(string game, DateTime when, byte[] picture)
    {
        var folder = Path.Combine(Folder, "pictures");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, $"{Safe(game)} {when:yyyy-MM-dd HH-mm-ss}.jpg"), picture);

        long total = 0;
        foreach (var file in new DirectoryInfo(folder).GetFiles("*.jpg").OrderByDescending(f => f.LastWriteTimeUtc))
        {
            total += file.Length;
            if (total > PictureLimit) file.Delete();
        }
    }
}

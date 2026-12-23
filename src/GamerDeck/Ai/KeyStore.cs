using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace GamerDeck.Ai;

/// <summary>Keeps the API key encrypted so only this Windows account can read it.</summary>
public static class KeyStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GamerDeck", "api.key");

    public static void Save(string key)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        if (key.Length == 0) { File.Delete(FilePath); return; }
        File.WriteAllBytes(FilePath,
            ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
    }

    public static string? Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser))
                : null;
        }
        catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException) { return null; }
    }
}

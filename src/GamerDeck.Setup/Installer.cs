using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace GamerDeck.Setup;

public sealed record InstallOptions(bool DesktopShortcut, bool StartWithWindows);

/// <summary>
/// Installs GamerDeck for the current user into %LOCALAPPDATA%\Programs\GamerDeck
/// (no admin needed, and the app can update itself there).
/// </summary>
public static class Installer
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GamerDeck";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "GamerDeck");
    public static string AppExe => Path.Combine(InstallDir, "GamerDeck.exe");
    public static string UninstallerExe => Path.Combine(InstallDir, "uninstall.exe");
    public static string SettingsDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GamerDeck");
    public static string SettingsFile => Path.Combine(SettingsDir, "settings.json");
    public static string StartMenuLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "GamerDeck.lnk");
    public static string DesktopLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "GamerDeck.lnk");

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            int cut = v.IndexOf('+');
            return cut >= 0 ? v[..cut] : v;
        }
    }

    public static bool HasPayload => Assembly.GetExecutingAssembly().GetManifestResourceInfo("payload.zip") != null;

    public static string? InstalledVersion
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return File.Exists(AppExe) ? key?.GetValue("DisplayVersion") as string ?? "?" : null;
        }
    }

    public static bool DesktopShortcutExists => File.Exists(DesktopLink);

    public static bool StartsWithWindows
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            return run?.GetValue("GamerDeck") != null;
        }
    }

    public static void Install(InstallOptions opts, IProgress<(int Percent, string Text)> progress)
    {
        progress.Report((2, "Closing GamerDeck if it's open…"));
        CloseRunningApp();

        progress.Report((5, "Copying files…"));
        Directory.CreateDirectory(InstallDir);
        var root = Path.GetFullPath(InstallDir) + Path.DirectorySeparatorChar;
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")
                            ?? throw new InvalidOperationException("This setup file is missing GamerDeck's files. Download it again."))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            int total = Math.Max(1, zip.Entries.Count), done = 0;
            foreach (var entry in zip.Entries)
            {
                var dest = Path.GetFullPath(Path.Combine(InstallDir, entry.FullName));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // never write outside the folder
                if (string.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(dest); }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    Retry(() => entry.ExtractToFile(dest, overwrite: true));
                }
                done++;
                progress.Report((5 + 80 * done / total, $"Copying files… ({done}/{total})"));
            }
        }

        progress.Report((88, "Adding shortcuts…"));
        var self = Environment.ProcessPath;
        if (self != null && !string.Equals(Path.GetFullPath(self), Path.GetFullPath(UninstallerExe), StringComparison.OrdinalIgnoreCase))
            Retry(() => File.Copy(self, UninstallerExe, overwrite: true));

        Directory.CreateDirectory(Path.GetDirectoryName(StartMenuLink)!);
        ShellLink.Create(StartMenuLink, AppExe, InstallDir, "Your gaming buddy");
        if (opts.DesktopShortcut) ShellLink.Create(DesktopLink, AppExe, InstallDir, "Your gaming buddy");
        else if (File.Exists(DesktopLink)) File.Delete(DesktopLink);

        progress.Report((94, "Registering with Windows…"));
        RegisterUninstaller();
        SetStartWithWindows(opts.StartWithWindows);

        progress.Report((100, "Done!"));
    }

    public static void Launch()
    {
        Process.Start(new ProcessStartInfo(AppExe) { UseShellExecute = true, WorkingDirectory = InstallDir });
    }

    public static void Uninstall(bool deleteSettings)
    {
        CloseRunningApp();

        TryDelete(StartMenuLink);
        TryDelete(DesktopLink);
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (run?.GetValue("GamerDeck") != null) run.DeleteValue("GamerDeck");
        }
        catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false); } catch { }

        // Delete everything except this running uninstaller, then remove the folder after we exit.
        var self = Environment.ProcessPath ?? "";
        if (Directory.Exists(InstallDir))
        {
            foreach (var f in Directory.GetFiles(InstallDir, "*", SearchOption.AllDirectories))
                if (!string.Equals(f, self, StringComparison.OrdinalIgnoreCase)) TryDelete(f);
        }
        if (deleteSettings) { try { Directory.Delete(SettingsDir, true); } catch { } }

        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"{InstallDir}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath(),
        });
    }

    /// <summary>Asks a running GamerDeck to close, then makes sure it's gone.</summary>
    private static void CloseRunningApp()
    {
        foreach (var p in Process.GetProcessesByName("GamerDeck"))
        {
            try
            {
                if (!p.CloseMainWindow() || !p.WaitForExit(5000)) { p.Kill(); p.WaitForExit(3000); }
            }
            catch { }
            p.Dispose();
        }
    }

    private static void RegisterUninstaller()
    {
        long bytes = 0;
        try { bytes = Directory.GetFiles(InstallDir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); } catch { }

        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", "GamerDeck");
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", "zck222142-dev");
        key.SetValue("DisplayIcon", AppExe);
        key.SetValue("InstallLocation", InstallDir);
        key.SetValue("UninstallString", $"\"{UninstallerExe}\" --uninstall");
        key.SetValue("URLInfoAbout", "https://github.com/zck222142-dev/GamerDeck");
        key.SetValue("HelpLink", "https://github.com/zck222142-dev/GamerDeck/issues");
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        key.SetValue("EstimatedSize", (int)(bytes / 1024), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    private static void SetStartWithWindows(bool on)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) run.SetValue("GamerDeck", $"\"{AppExe}\"");
            else if (run.GetValue("GamerDeck") != null) run.DeleteValue("GamerDeck");
        }
        catch { }
    }

    private static void Retry(Action a)
    {
        for (int i = 0; ; i++)
        {
            try { a(); return; }
            catch (IOException) when (i < 40) { Thread.Sleep(500); }
            catch (UnauthorizedAccessException) when (i < 40) { Thread.Sleep(500); }
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
}

/// <summary>Creates .lnk shortcuts using Windows' own ShellLink object.</summary>
internal static class ShellLink
{
    public static void Create(string linkPath, string target, string workingDir, string description)
    {
        var type = Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046"), throwOnError: true)!;
        var link = (IShellLinkW)Activator.CreateInstance(type)!;
        try
        {
            link.SetPath(target);
            link.SetWorkingDirectory(workingDir);
            link.SetDescription(description);
            link.SetIconLocation(target, 0);
            ((IPersistFile)link).Save(linkPath, true);
        }
        finally { Marshal.ReleaseComObject(link); }
    }

    // Method order must match the Windows header (shobjidl_core.h).
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr findData, uint flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int showCmd);
        void SetShowCmd(int showCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int cch, out int iconIndex);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relPath, uint reserved);
        void Resolve(IntPtr hwnd, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}

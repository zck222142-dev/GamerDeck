using System.Threading;
using System.Windows;

namespace GamerDeck;

public partial class App : Application
{
    private Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, error) =>
        {
            MessageBox.Show(error.Exception.Message, "GamerDeck ran into a problem");
            error.Handled = MainWindow is { IsLoaded: true };
            if (!error.Handled) Shutdown();
        };
        // The update script passes the version it meant to install, so a failed update gets explained.
        int i = Array.IndexOf(e.Args, "--updated-to");
        if (i >= 0 && i + 1 < e.Args.Length && e.Args[i + 1] != Update.Updater.FullVersion)
            Update.Updater.UpdateProblem =
                $"The update to {e.Args[i + 1]} didn't finish. Close GamerDeck and run the installer.";
        _single = new Mutex(true, "GamerDeck.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show("GamerDeck is already open.", "GamerDeck");
            Shutdown();
            return;
        }
        new MainWindow().Show();
    }
}

using System.Threading;
using System.Windows;

namespace GamerDeck;

public partial class App : Application
{
    private Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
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

namespace GamerDeck.Setup;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        bool uninstall = args.Contains("--uninstall")
            || Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "").Equals("uninstall", StringComparison.OrdinalIgnoreCase);

        if (uninstall) return RunUninstall();

        Application.Run(new SetupForm());
        return 0;
    }

    private static int RunUninstall()
    {
        if (MessageBox.Show("Remove GamerDeck from this PC?", "Uninstall GamerDeck",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return 1;

        bool deleteSettings = MessageBox.Show(
            "Also delete your GamerDeck settings (your inputs and keybinds)?\n\n" +
            "Choose No to keep them in case you install GamerDeck again.",
            "Uninstall GamerDeck", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        try
        {
            Installer.Uninstall(deleteSettings);
            MessageBox.Show("GamerDeck was removed.", "Uninstall GamerDeck", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception e)
        {
            MessageBox.Show($"Something went wrong while removing GamerDeck:\n\n{e.Message}", "Uninstall GamerDeck",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 2;
        }
    }
}

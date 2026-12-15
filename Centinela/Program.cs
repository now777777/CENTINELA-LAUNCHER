namespace Centinela;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Una sola instancia del launcher.
        using var mutex = new Mutex(true, @"Local\CENTINELA_Launcher", out bool first);
        if (!first)
        {
            MessageBox.Show("MOHAAX Centinela ya está abierto.", "MOHAAX Centinela", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

namespace TaskbarToggler;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, "TaskbarToggler.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Taskbar Toggler is already running (check the system tray).", "Taskbar Toggler");
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

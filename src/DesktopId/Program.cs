namespace DesktopId;

internal static class Program
{
    private const string SingleInstanceMutexName = @"Local\DesktopId_SingleInstance";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(
            initiallyOwned: true,
            name: SingleInstanceMutexName,
            out bool createdNew);

        if (!createdNew)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);
        Application.Run(new TrayApplicationContext());
    }
}

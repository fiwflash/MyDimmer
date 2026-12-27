using MyDimmer.Core;

namespace MyDimmer.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var mutex = new Mutex(initiallyOwned: true, AppInfo.MutexName, out bool createdNew);
        if (!createdNew)
        {
            try
            {
                CliClient.Send(new CliRequest { Command = "show-window" }, 1500);
            }
            catch
            {
            }
            return;
        }
        var host = new AppHost();
        host.Run();
    }
}

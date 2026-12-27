namespace MyDimmer.Setup;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var options = SetupOptions.Parse(args);
        if (options.Silent)
        {
            try
            {
                var result = Installer.Install(options, null);
                if (options.Launch) Installer.Launch(result.AppPath, Path.GetDirectoryName(result.AppPath)!);
                return 0;
            }
            catch
            {
                return 1;
            }
        }
        Application.Run(new SetupForm(options));
        return 0;
    }
}

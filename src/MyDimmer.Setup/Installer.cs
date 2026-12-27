using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace MyDimmer.Setup;

internal sealed class SetupOptions
{
    public string InstallDir { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "MyDimmer");
    public bool DesktopShortcut { get; set; } = true;
    public bool Launch { get; set; } = true;
    public bool Silent { get; set; }

    public static SetupOptions Parse(string[] args)
    {
        var options = new SetupOptions();
        bool? launch = null;
        bool? desktop = null;
        foreach (string raw in args)
        {
            string arg = raw.Trim();
            if (arg.Length == 0) continue;
            if (Is(arg, "/S", "/silent", "--silent", "-s"))
            {
                options.Silent = true;
                continue;
            }
            if (arg.StartsWith("/Dir=", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
            {
                string dir = arg[(arg.IndexOf('=') + 1)..].Trim('"');
                if (dir.Length > 0) options.InstallDir = dir;
                continue;
            }
            if (Is(arg, "/NoDesktopShortcut", "--no-desktop-shortcut"))
            {
                desktop = false;
                continue;
            }
            if (Is(arg, "/DesktopShortcut", "--desktop-shortcut"))
            {
                desktop = true;
                continue;
            }
            if (Is(arg, "/NoLaunch", "--no-launch"))
            {
                launch = false;
                continue;
            }
            if (Is(arg, "/Launch", "--launch"))
            {
                launch = true;
            }
        }
        options.DesktopShortcut = desktop ?? true;
        options.Launch = launch ?? !options.Silent;
        return options;
    }

    private static bool Is(string arg, params string[] names)
    {
        foreach (string name in names)
        {
            if (arg.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}

internal sealed record InstallResult(string AppPath, string IconLocation, string Version);

internal static class Installer
{
    private const string PayloadResource = "MyDimmer.Setup.payload.zip";

    public static string Version
    {
        get
        {
            var v = typeof(Installer).Assembly.GetName().Version ?? new Version(1, 0, 0);
            return $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }

    public static void ValidateInstallDir(string installDir)
    {
        string dir = Path.GetFullPath(installDir).TrimEnd('\\');
        string? root = Path.GetPathRoot(dir)?.TrimEnd('\\');
        if (dir.Length <= 3 || string.Equals(dir, root, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(dir, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(dir, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(dir, Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), StringComparison.OrdinalIgnoreCase) ||
            string.Equals(dir, Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Refusing to install into an unsafe directory: " + dir);
        }
    }

    public static InstallResult Install(SetupOptions options, Action<int, string>? progress)
    {
        string installDir = Path.GetFullPath(options.InstallDir).TrimEnd('\\');
        ValidateInstallDir(installDir);
        string version = Version;

        progress?.Invoke(8, "Stopping running MyDimmer...");
        StopRunningMyDimmer(installDir);

        Directory.CreateDirectory(installDir);
        progress?.Invoke(25, "Copying files...");
        long totalBytes = ExtractPayload(installDir);

        string appPath = Path.Combine(installDir, "MyDimmer.exe");
        string icoPath = Path.Combine(installDir, "MyDimmer.ico");
        string uninstallPath = Path.Combine(installDir, "uninstall.ps1");
        if (!File.Exists(appPath)) throw new InvalidOperationException("MyDimmer.exe was not extracted.");
        if (!File.Exists(uninstallPath)) throw new InvalidOperationException("uninstall.ps1 was not extracted.");
        string iconLocation = File.Exists(icoPath) ? icoPath + ",0" : appPath + ",0";

        progress?.Invoke(65, "Creating shortcuts...");
        string startMenuDir = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        CreateShortcut(Path.Combine(startMenuDir, "MyDimmer.lnk"), appPath, installDir, iconLocation);
        if (options.DesktopShortcut)
        {
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            CreateShortcut(Path.Combine(desktopDir, "MyDimmer.lnk"), appPath, installDir, iconLocation);
        }

        progress?.Invoke(85, "Registering in Settings > Apps...");
        RegisterUninstall(version, installDir, uninstallPath, iconLocation, totalBytes);
        progress?.Invoke(100, "MyDimmer is installed.");
        return new InstallResult(appPath, iconLocation, version);
    }

    public static void Launch(string appPath, string installDir)
    {
        Process.Start(new ProcessStartInfo(appPath) { WorkingDirectory = installDir, UseShellExecute = true });
    }

    private static void StopRunningMyDimmer(string installDir)
    {
        if (Process.GetProcessesByName("MyDimmer").Length == 0) return;
        string cli = Path.Combine(installDir, "MyDimmer.Cli.exe");
        if (File.Exists(cli))
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo(cli, "--exit-app --timeout 2000")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                p?.WaitForExit(4000);
            }
            catch
            {
            }
        }
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline && Process.GetProcessesByName("MyDimmer").Length > 0) Thread.Sleep(200);
        foreach (var p in Process.GetProcessesByName("MyDimmer"))
        {
            try
            {
                p.Kill();
                p.WaitForExit(2000);
            }
            catch
            {
            }
        }
        Thread.Sleep(300);
    }

    private static long ExtractPayload(string installDir)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResource)
            ?? throw new InvalidOperationException("Installer payload is missing. Rebuild the installer with installer\\build-installer.ps1.");
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        long bytes = 0;
        string prefix = installDir + Path.DirectorySeparatorChar;
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            string dest = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
            if (!dest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Unexpected payload entry: " + entry.FullName);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, overwrite: true);
            bytes += entry.Length;
        }
        return bytes;
    }

    private static void CreateShortcut(string linkPath, string targetPath, string workingDir, string iconLocation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(linkPath)!);
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell is unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(linkPath);
        link.TargetPath = targetPath;
        link.WorkingDirectory = workingDir;
        link.Description = "MyDimmer display dimmer";
        link.IconLocation = iconLocation;
        link.Save();
    }

    private static void RegisterUninstall(string version, string installDir, string uninstallPath, string iconLocation, long totalBytes)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\MyDimmer")
            ?? throw new InvalidOperationException("Could not open the uninstall registry key.");
        string uninstallCommand = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"" + uninstallPath + "\"";
        key.SetValue("DisplayName", "MyDimmer", RegistryValueKind.String);
        key.SetValue("DisplayVersion", version, RegistryValueKind.String);
        key.SetValue("Publisher", "MyDimmer", RegistryValueKind.String);
        key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
        key.SetValue("DisplayIcon", iconLocation, RegistryValueKind.String);
        key.SetValue("UninstallString", uninstallCommand, RegistryValueKind.String);
        key.SetValue("QuietUninstallString", uninstallCommand + " -Quiet", RegistryValueKind.String);
        key.SetValue("EstimatedSize", (int)Math.Ceiling(totalBytes / 1024.0), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }
}

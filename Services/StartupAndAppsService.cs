using System.Diagnostics;
using System.IO;
using Calcium.Models;
using Microsoft.Win32;

namespace Calcium.Services;

/// <summary>
/// Fast native Registry & filesystem scanner for Windows Startup items and Installed Desktop Apps.
/// Uses Windows' official StartupApproved keys for reversible enable/disable (just like Task Manager).
/// </summary>
public static class StartupAndAppsService
{
    private const string RunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string Run32Path = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedRunPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ApprovedRun32Path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
    private const string ApprovedFolderPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";

    private static readonly string[] HighImpactKeywords =
    {
        "steam", "epic", "discord", "teams", "onedrive", "adobe", "creative",
        "spotify", "riot", "vanguard", "battlenet", "ubisoft", "eaapp", "origin",
        "icue", "armoury", "razer", "synapse", "ghub", "lghub", "docker", "edge", "chrome"
    };

    private static readonly string[] MediumImpactKeywords =
    {
        "update", "updater", "helper", "launcher", "tray", "sync", "cloud",
        "dropbox", "google", "nvidia", "amd", "realtek", "logi", "corsair", "steelseries"
    };

    public static List<StartupEntry> ScanStartupItems()
    {
        var list = new List<StartupEntry>();

        ReadRunKey(Registry.CurrentUser, RunPath, ApprovedRunPath, "HKCU", requiresAdmin: false, list);
        ReadRunKey(Registry.LocalMachine, RunPath, ApprovedRunPath, "HKLM", requiresAdmin: true, list);
        ReadRunKey(Registry.LocalMachine, Run32Path, ApprovedRun32Path, "HKLM32", requiresAdmin: true, list);
        ReadStartupFolder(list);

        return list
            .OrderByDescending(s => s.Impact == "High" ? 2 : s.Impact == "Medium" ? 1 : 0)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadRunKey(RegistryKey root, string runPath, string approvedPath, string location, bool requiresAdmin, List<StartupEntry> list)
    {
        try
        {
            using var runKey = root.OpenSubKey(runPath);
            if (runKey == null) return;

            using var approvedKey = root.OpenSubKey(approvedPath);
            foreach (var name in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = runKey.GetValue(name)?.ToString() ?? "";
                var isEnabled = ReadApprovedEnabled(approvedKey, name);

                list.Add(new StartupEntry
                {
                    Name = name,
                    Command = cmd,
                    Location = location,
                    RequiresAdmin = requiresAdmin,
                    IsEnabled = isEnabled,
                    Impact = EstimateImpact(name, cmd)
                });
            }
        }
        catch { }
    }

    private static void ReadStartupFolder(List<StartupEntry> list)
    {
        try
        {
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (!Directory.Exists(folder)) return;

            using var approvedKey = Registry.CurrentUser.OpenSubKey(ApprovedFolderPath);
            foreach (var file in Directory.GetFiles(folder))
            {
                var fileName = Path.GetFileName(file);
                if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;

                list.Add(new StartupEntry
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    Command = file,
                    Location = "Startup Folder",
                    RequiresAdmin = false,
                    IsEnabled = ReadApprovedEnabled(approvedKey, fileName),
                    Impact = EstimateImpact(fileName, file)
                });
            }
        }
        catch { }
    }

    private static bool ReadApprovedEnabled(RegistryKey? approvedKey, string valueName)
    {
        try
        {
            if (approvedKey?.GetValue(valueName) is byte[] bytes && bytes.Length > 0)
            {
                // First byte 0x02 or 0x06 = enabled; 0x03 or odd = disabled in Windows Task Manager
                return (bytes[0] % 2) == 0;
            }
        }
        catch { }
        return true;
    }

    public static (bool Success, string Message) SetStartupEnabled(StartupEntry entry, bool enabled)
    {
        try
        {
            RegistryKey root;
            string approvedPath;
            string valueName = entry.Location == "Startup Folder" ? Path.GetFileName(entry.Command) : entry.Name;

            switch (entry.Location)
            {
                case "HKLM":
                    root = Registry.LocalMachine;
                    approvedPath = ApprovedRunPath;
                    break;
                case "HKLM32":
                    root = Registry.LocalMachine;
                    approvedPath = ApprovedRun32Path;
                    break;
                case "Startup Folder":
                    root = Registry.CurrentUser;
                    approvedPath = ApprovedFolderPath;
                    break;
                default:
                    root = Registry.CurrentUser;
                    approvedPath = ApprovedRunPath;
                    break;
            }

            using var key = root.CreateSubKey(approvedPath, writable: true);
            if (key == null) return (false, "Could not open StartupApproved registry key.");

            var payload = new byte[12];
            payload[0] = enabled ? (byte)0x02 : (byte)0x03;
            key.SetValue(valueName, payload, RegistryValueKind.Binary);
            return (true, enabled ? "Enabled at startup." : "Disabled at startup.");
        }
        catch (UnauthorizedAccessException)
        {
            return (false, "Needs administrator rights.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static string EstimateImpact(string name, string cmd)
    {
        var hay = $"{name} {cmd}".ToLowerInvariant();
        if (HighImpactKeywords.Any(k => hay.Contains(k))) return "High";
        if (MediumImpactKeywords.Any(k => hay.Contains(k))) return "Medium";
        return "Low";
    }

    public static List<InstalledAppEntry> ScanInstalledApps()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<InstalledAppEntry>();

        ReadUninstallKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "Machine", seen, list);
        ReadUninstallKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", "Machine", seen, list);
        ReadUninstallKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", "User", seen, list);

        return list
            .OrderByDescending(a => a.SizeKb)
            .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void ReadUninstallKey(RegistryKey root, string path, string scope, HashSet<string> seen, List<InstalledAppEntry> list)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            if (key == null) return;

            foreach (var subName in key.GetSubKeyNames())
            {
                try
                {
                    using var sub = key.OpenSubKey(subName);
                    if (sub == null) continue;

                    var name = sub.GetValue("DisplayName")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    if (sub.GetValue("SystemComponent") is int sc && sc == 1) continue;
                    if (!string.IsNullOrWhiteSpace(sub.GetValue("ParentKeyName")?.ToString())) continue;

                    var uninstall = sub.GetValue("UninstallString")?.ToString()?.Trim() ?? "";
                    var quiet = sub.GetValue("QuietUninstallString")?.ToString()?.Trim() ?? "";
                    if (string.IsNullOrWhiteSpace(uninstall) && string.IsNullOrWhiteSpace(quiet)) continue;

                    if (!seen.Add(name)) continue;

                    long sizeKb = 0;
                    var rawSize = sub.GetValue("EstimatedSize");
                    if (rawSize is int szInt && szInt > 0) sizeKb = szInt;
                    else if (rawSize is long szLong && szLong > 0) sizeKb = szLong;

                    list.Add(new InstalledAppEntry
                    {
                        Name = name,
                        Publisher = sub.GetValue("Publisher")?.ToString()?.Trim() ?? "",
                        Version = sub.GetValue("DisplayVersion")?.ToString()?.Trim() ?? "",
                        SizeKb = sizeKb,
                        UninstallCommand = uninstall,
                        QuietUninstallCommand = quiet,
                        Scope = scope
                    });
                }
                catch { }
            }
        }
        catch { }
    }

    public static async Task<(bool Success, string Message)> UninstallAppAsync(InstalledAppEntry app)
    {
        var raw = !string.IsNullOrWhiteSpace(app.QuietUninstallCommand)
            ? app.QuietUninstallCommand
            : app.UninstallCommand;

        if (string.IsNullOrWhiteSpace(raw))
            return (false, "No uninstall command registered.");

        try
        {
            // Launch via cmd.exe /c so both MsiExec and quoted exe paths with args work reliably
            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c {raw}",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Normal
            };

            using var proc = Process.Start(psi);
            if (proc == null) return (false, "Could not start uninstaller.");

            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            await proc.WaitForExitAsync(cts.Token);
            return proc.ExitCode == 0
                ? (true, "Uninstalled.")
                : (false, $"Exited with code {proc.ExitCode}.");
        }
        catch (OperationCanceledException)
        {
            return (false, "Uninstaller still running in background.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}

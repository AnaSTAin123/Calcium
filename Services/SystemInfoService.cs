using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Calcium.Models;
using Microsoft.Win32;

namespace Calcium.Services;

public static class SystemInfoService
{
    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static SystemSnapshot Collect()
    {
        var snapshot = new SystemSnapshot
        {
            MachineName = Environment.MachineName,
            IsAdmin = IsAdministrator()
        };

        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var product = cv?.GetValue("ProductName")?.ToString() ?? "Windows";
            var displayVersion = cv?.GetValue("DisplayVersion")?.ToString() ?? "";
            var currentBuild = cv?.GetValue("CurrentBuild")?.ToString() ?? "";

            // Windows 11 reports "Windows 10" in ProductName for compatibility; detect via build >= 22000
            if (int.TryParse(currentBuild, out var buildNum) && buildNum >= 22000)
                product = product.Replace("Windows 10", "Windows 11");

            snapshot.OsName = product;
            snapshot.OsBuild = string.IsNullOrEmpty(displayVersion)
                ? $"Build {currentBuild}"
                : $"{displayVersion} · Build {currentBuild}";
        }
        catch { }

        try
        {
            using var cpu = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            snapshot.CpuName = (cpu?.GetValue("ProcessorNameString")?.ToString() ?? "Unknown CPU").Trim();
        }
        catch { }

        try
        {
            var mem = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(mem))
            {
                var totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                snapshot.RamTotal = $"{Math.Round(totalGb)} GB RAM";
            }
        }
        catch { }

        try
        {
            var cDrive = new DriveInfo("C");
            if (cDrive.IsReady)
            {
                var freeGb = cDrive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                var totalGb = cDrive.TotalSize / (1024.0 * 1024.0 * 1024.0);
                snapshot.SystemDriveFree = $"{freeGb:0} / {totalGb:0} GB free";
            }
        }
        catch { }

        return snapshot;
    }

    public static bool RestartAsAdmin()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;

            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = true,
                Verb = "runas"
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private class MEMORYSTATUSEX
    {
        public uint dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);
}

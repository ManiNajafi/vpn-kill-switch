using System.Diagnostics;

namespace KillSwitch.App.Services;

/// <summary>
/// Starts the protection service when the dashboard finds it stopped (e.g. ended from Task Manager), so the
/// user is never left with switches that do nothing. The installer lets interactive users start the service;
/// if that right is missing, Windows asks for administrator approval instead.
/// </summary>
public static class ServiceStarter
{
    /// <summary>Must match KillSwitchIds.ServiceName (the dashboard does not reference KillSwitch.Core).</summary>
    public const string ServiceName = "VPNKillSwitch";

    /// <returns>true when a start was requested (or it was already running).</returns>
    public static async Task<bool> EnsureStartedAsync()
    {
        var code = await RunScAsync("start", ServiceName);
        if (code is 0 or 1056) return true; // started / already running
        if (code == 5)                        // access denied: ask for elevation
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo("sc.exe", $"start {ServiceName}")
                {
                    UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
                });
                if (p is null) return false;
                await p.WaitForExitAsync();
                return p.ExitCode is 0 or 1056;
            }
            catch (System.ComponentModel.Win32Exception) { return false; } // UAC declined
        }
        return false;
    }

    private static async Task<int> RunScAsync(string verb, string service)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("sc.exe", $"{verb} {service}")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            })!;
            await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Exception) { return -1; }
    }
}

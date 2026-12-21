using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using KillSwitch.Wfp.Engine;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

/// <summary>
/// Manual, user-launched repairs for "no internet although the kill switch is off".
/// Never removes other software's firewall filters; it only names them.
/// </summary>
internal static class NetworkRepair
{
    public static void Run(IWfpEngine eng, ILogger log)
    {
        Console.WriteLine("\nChecking other causes of a blocked connection...");

        // 1. Other software's kill switches (OpenVPN, FortiClient, security suites). Report only.
        try
        {
            var blockers = eng.EnumerateForeignBlockers();
            if (blockers.Count == 0)
                Console.WriteLine("  Other firewall blocks : none found");
            else
            {
                Console.WriteLine("  Other firewall blocks : FOUND (not removed; they belong to other programs)");
                foreach (var b in blockers) Console.WriteLine($"      - {b}");
                Console.WriteLine("    Disconnect/close that program or turn off its own kill switch / 'block internet' option.");
            }
        }
        catch (Exception ex) { log.LogWarning("Could not list other firewall filters: {Msg}", ex.Message); }

        // 2. A system proxy pointing at a local VPN port where nothing listens (VPN core crashed/restarting).
        FixDeadLocalProxy(log);

        // 3. Stale DNS answers and DHCP lease after a connection drop.
        Console.WriteLine($"  Flush DNS cache       : exit {RunTool("ipconfig.exe", "/flushdns", 15_000)}");
        Console.WriteLine($"  Renew IP address      : exit {RunTool("ipconfig.exe", "/renew", 45_000)}");
    }

    private static void FixDeadLocalProxy(ILogger log)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", writable: true);
            if (key is null || key.GetValue("ProxyEnable") is not int enabled || enabled == 0)
            {
                Console.WriteLine("  System proxy          : off");
                return;
            }
            var server = key.GetValue("ProxyServer") as string ?? "";
            if (!TryLocalPort(server, out var port))
            {
                Console.WriteLine($"  System proxy          : {server} (not local, left unchanged)");
                return;
            }
            var listening = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);
            if (listening)
            {
                Console.WriteLine($"  System proxy          : {server} (VPN app is listening; left unchanged)");
                return;
            }
            key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
            InternetSetOption(IntPtr.Zero, 39 /*SETTINGS_CHANGED*/, IntPtr.Zero, 0);
            InternetSetOption(IntPtr.Zero, 37 /*REFRESH*/, IntPtr.Zero, 0);
            Console.WriteLine($"  System proxy          : {server} had nothing listening -> TURNED OFF");
            Console.WriteLine("    (Your VPN app turns it back on when it reconnects.)");
        }
        catch (Exception ex) { log.LogWarning("Could not check the system proxy: {Msg}", ex.Message); }
    }

    /// <summary>Accepts "127.0.0.1:10808", "localhost:1080" and "http=127.0.0.1:10809;https=...".</summary>
    internal static bool TryLocalPort(string server, out int port)
    {
        port = 0;
        foreach (var part in server.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var hostPort = part.Contains('=') ? part[(part.IndexOf('=') + 1)..] : part;
            var i = hostPort.LastIndexOf(':');
            if (i <= 0) continue;
            var host = hostPort[..i].Trim('[', ']');
            if (host is not ("127.0.0.1" or "localhost" or "::1")) continue;
            if (int.TryParse(hostPort[(i + 1)..], out port)) return true;
        }
        return false;
    }

    public static int RunTool(string file, string args, int timeoutMs)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, args)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            })!;
            _ = p.StandardOutput.ReadToEndAsync();
            _ = p.StandardError.ReadToEndAsync();
            return p.WaitForExit(timeoutMs) ? p.ExitCode : -1;
        }
        catch (Exception) { return -2; }
    }

    [DllImport("wininet.dll", SetLastError = true)]
    private static extern bool InternetSetOption(IntPtr hInternet, int option, IntPtr buffer, int length);
}

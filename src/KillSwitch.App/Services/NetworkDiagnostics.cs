using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace KillSwitch.App.Services;

/// <summary>While the kill switch is OFF: explains what else may be blocking the internet.</summary>
public static class NetworkDiagnostics
{
    public static string? Describe(IReadOnlyList<string>? foreignBlockers)
    {
        var lines = new List<string>();
        if (foreignBlockers is { Count: > 0 })
            lines.Add("Another program is blocking internet access (not this kill switch): " + string.Join(", ", foreignBlockers) +
                      ". Disconnect it or turn off its own kill switch.");
        if (DeadLocalProxy() is { } proxy)
            lines.Add($"Windows sends traffic to the proxy {proxy}, but nothing is listening there (the VPN app's core stopped). " +
                      "Reconnect the VPN app or clear its system proxy.");
        return lines.Count == 0 ? null : string.Join("\n\n", lines);
    }

    private static string? DeadLocalProxy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            if (key?.GetValue("ProxyEnable") is not int on || on == 0) return null;
            var server = key.GetValue("ProxyServer") as string ?? "";
            var hostPort = server.Split(';')[0];
            if (hostPort.Contains('=')) hostPort = hostPort[(hostPort.IndexOf('=') + 1)..];
            var i = hostPort.LastIndexOf(':');
            if (i <= 0 || hostPort[..i] is not ("127.0.0.1" or "localhost") || !int.TryParse(hostPort[(i + 1)..], out var port)) return null;
            return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port) ? null : server;
        }
        catch (Exception) { return null; }
    }
}

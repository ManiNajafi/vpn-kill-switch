using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace KillSwitch.App.Services;

public enum CloseBehavior
{
    /// <summary>Closing the window hides it to the tray; protection is unchanged.</summary>
    MinimizeToTray,
    /// <summary>Closing the window asks to turn protection OFF (verified) and exits.</summary>
    ExitAndDisable,
}

/// <summary>Per-user dashboard preferences (%AppData%). Nothing here affects enforcement.</summary>
public sealed record GuiSettings
{
    public CloseBehavior CloseBehavior { get; init; } = CloseBehavior.MinimizeToTray;
    public bool StartMinimized { get; init; } = true;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VPNKillSwitch", "gui.json");

    public static GuiSettings Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<GuiSettings>(File.ReadAllText(FilePath), Json) ?? new() : new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }
}

/// <summary>
/// The installer registers the dashboard for every user at logon (HKLM Run, "--tray"), because the service also starts
/// with Windows and the user must always be able to see and turn off protection. The old per-user entry is removed
/// so the dashboard does not start twice.
/// </summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "VPNKillSwitch";

    public static bool IsEnabled() => true;

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

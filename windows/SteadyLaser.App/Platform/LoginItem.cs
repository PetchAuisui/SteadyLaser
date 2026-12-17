using System.Security;
using Microsoft.Win32;

namespace SteadyLaser.App;

/// <summary>"Open at login": a line in the user's own Run key, pointing at
/// this copy of the app.</summary>
internal static class LoginItem
{
    /// <summary>Told to the app when Windows opens it at login, so it stays quiet.</summary>
    public const string Argument = "--login";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "Steady Laser";

    private static string Command => $"\"{Environment.ProcessPath}\" {Argument}";

    public static bool IsOn
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is string s && s.Equals(Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Returns what went wrong, or null.</summary>
    public static string? Set(bool on)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) key.SetValue(Name, Command);
            else key.DeleteValue(Name, throwOnMissingValue: false);
            return null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            Log.Error("open at login", e);
            return e.Message;
        }
    }
}

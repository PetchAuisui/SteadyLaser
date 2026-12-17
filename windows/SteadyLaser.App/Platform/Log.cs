namespace SteadyLaser.App;

/// <summary>A short log in %LOCALAPPDATA%\SteadyLaser for when something goes
/// wrong. Never what is typed, nor any file's name.</summary>
internal static class Log
{
    private const int MaxLength = 256 * 1024;
    private static readonly Lock Gate = new();

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteadyLaser", "log.txt");

    public static void Write(string line)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                if (File.Exists(FilePath) && new FileInfo(FilePath).Length > MaxLength)
                    File.Move(FilePath, FilePath + ".old", overwrite: true);
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {line}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public static void Error(string what, Exception e) => Write($"! {what}: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}");
}

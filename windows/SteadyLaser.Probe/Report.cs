using System.IO;
using System.Diagnostics;

namespace SteadyLaser.Probe;

/// <summary>What the probe found, written to a text file on the desktop as it
/// goes, so a crash keeps what came before it.</summary>
internal static class Report
{
    private static readonly Lock Gate = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly List<string> Lines = [];

    public static string FilePath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "steadylaser-probe.txt");

    public static double Now => Clock.Elapsed.TotalSeconds;

    public static string Text
    {
        get { lock (Gate) return string.Join(Environment.NewLine, Lines); }
    }

    public static void Section(string title) => Add($"{Environment.NewLine}== {title}");
    public static void Log(string line) => Add($"{Now,8:0.000}  {line}");
    public static void Answer(string question, string answer) => Add($"{Now,8:0.000}  ? {question} -> {answer}");
    public static void Error(string what, Exception e) => Add($"{Now,8:0.000}  ! {what}: {e.GetType().Name} 0x{e.HResult:X8} {e.Message}");

    private static void Add(string line)
    {
        lock (Gate)
        {
            Lines.Add(line);
            try { File.WriteAllLines(FilePath, Lines); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // still on the clipboard at the end
        }
    }
}

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SteadyLaser.Core;

/// <summary>The user's settings, with the Mac app's names and defaults, kept in
/// a JSON file. Anything missing or unreadable in it falls back to its default.</summary>
public sealed class Settings
{
    private readonly string? _path;
    private readonly JsonObject _values;

    /// <param name="path">The file they're kept in; null keeps them in memory
    /// only (tests, snapshots).</param>
    public Settings(string? path = null)
    {
        _path = path;
        _values = Read(path);
    }

    /// <summary>After any setting changes.</summary>
    public event Action? Changed;

    /// <summary>The file couldn't be written. The setting still holds until the app quits.</summary>
    public event Action<Exception>? SaveFailed;

    public LaserMode Mode
    {
        get => Get("laserMode", LaserMode.Moving);
        set
        {
            if (value != LaserMode.Off) Put("lastActiveMode", value);
            Set("laserMode", value);
        }
    }

    /// <summary>The mode the hotkey returns to when turning the laser back on.</summary>
    public LaserMode LastActiveMode => Get("lastActiveMode", LaserMode.Moving) is var m && m == LaserMode.Off ? LaserMode.Moving : m;

    public PointerKind Kind { get => Get("pointerKind", PointerKind.Laser); set => Set("pointerKind", value); }

    /// <summary>The remote fires its own physical laser instead of the app
    /// showing <see cref="Kind"/>. Only where the dongle can tell it to.</summary>
    public bool PhysicalLaser { get => Get("physicalLaser", false); set => Set("physicalLaser", value); }

    /// <summary>What Pointer shows. Without the dongle the physical laser can't
    /// be told to fire, so it's the app's pointer whatever was picked.</summary>
    public PointerChoice Pointer(bool physicalAvailable) =>
        physicalAvailable && PhysicalLaser ? PointerChoice.Physical
        : Kind == PointerKind.Spotlight ? PointerChoice.Spotlight : PointerChoice.Laser;

    /// <summary>Picks what Pointer shows. Laser or spotlight also turns the
    /// physical laser off, in one change, so the dongle is told once.</summary>
    public void SetPointer(PointerChoice choice)
    {
        if (choice == PointerChoice.Physical)
        {
            PhysicalLaser = true;
            return;
        }
        _values["physicalLaser"] = false;
        Kind = choice == PointerChoice.Spotlight ? PointerKind.Spotlight : PointerKind.Laser;
    }

    public LaserStyle Style { get => Get("laserStyle", LaserStyle.Comet); set => Set("laserStyle", value); }
    public LaserSize Size { get => Get("laserSize", LaserSize.Medium); set => Set("laserSize", value); }
    public SpotlightSize SpotlightSize { get => Get("spotlightSize", SpotlightSize.Medium); set => Set("spotlightSize", value); }
    public SpotlightShade SpotlightShade { get => Get("spotlightShade", SpotlightShade.Medium); set => Set("spotlightShade", value); }
    public LaserColor Color { get => Get("laserColor", LaserColor.Red); set => Set("laserColor", value); }
    public Stability Stability { get => Get("stability", Stability.Medium); set => Set("stability", value); }

    /// <summary>The button that shows the laser; null is the Norwii Pointer key.</summary>
    public LaserButton? LaserButton
    {
        get => Core.LaserButton.FromJson(_values["laserButton"]);
        set
        {
            if (value is null) _values.Remove("laserButton");
            else _values["laserButton"] = value.ToJson();
            Save();
        }
    }

    /// <summary>While the laser button shows the laser, the overlay takes the
    /// mouse so the hidden cursor doesn't hover, point at or click anything
    /// underneath.</summary>
    public bool DetachCursor { get => Get("detachCursor", true); set => Set("detachCursor", value); }

    /// <summary>Have a Norwii USB dongle send the Pointer key straight to the
    /// app instead of as Ctrl+L / Ctrl+A.</summary>
    public bool UseDongle { get => Get("useDongle", true); set => Set("useDongle", value); }

    public bool HideCursor { get => Get("hideCursor", true); set => Set("hideCursor", value); }

    /// <summary>Seconds without movement before the laser fades in "moving" mode.</summary>
    public const double IdleDelay = 1.5;

    /// <summary>How long the comet tail lasts, in seconds.</summary>
    public const double TrailDuration = 0.12;

    // The file

    private T Get<T>(string key, T fallback) where T : struct, Enum =>
        // TryParse also takes numbers; only names are written, so only names count.
        Json.String(_values[key]) is { Length: > 0 } s && char.IsLetter(s[0]) && Enum.TryParse<T>(s, true, out var v) ? v : fallback;

    private bool Get(string key, bool fallback) => Json.Bool(_values[key]) ?? fallback;

    private void Put<T>(string key, T value) where T : struct, Enum => _values[key] = value.ToString().ToLowerInvariant();

    private void Set<T>(string key, T value) where T : struct, Enum
    {
        Put(key, value);
        Save();
    }

    private void Set(string key, bool value)
    {
        _values[key] = value;
        Save();
    }

    private static JsonObject Read(string? path)
    {
        if (path is null) return [];
        try
        {
            // Allowed, a name that's there twice would only fail when first read.
            return JsonNode.Parse(File.ReadAllText(path), documentOptions: new() { AllowDuplicateProperties = false }) as JsonObject ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private static readonly JsonSerializerOptions Readable = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // Thai button names stay readable
    };

    private void Save()
    {
        if (_path is not null)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                // Written next to it first: a crash mid-write can't lose them all.
                var temporary = _path + ".new";
                File.WriteAllText(temporary, _values.ToJsonString(Readable));
                File.Move(temporary, _path, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                SaveFailed?.Invoke(e);
            }
        }
        Changed?.Invoke();
    }
}

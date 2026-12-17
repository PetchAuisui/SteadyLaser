namespace SteadyLaser.Core.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("steadylaser").FullName;
    private string File_ => Path.Combine(_folder, "nested", "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void DefaultsAreTheMacApps()
    {
        var s = new Settings(File_);
        Assert.Equal((LaserMode.Moving, PointerKind.Laser, LaserStyle.Comet, LaserSize.Medium, LaserColor.Red, Stability.Medium),
            (s.Mode, s.Kind, s.Style, s.Size, s.Color, s.Stability));
        Assert.Equal((SpotlightSize.Medium, SpotlightShade.Medium), (s.SpotlightSize, s.SpotlightShade));
        Assert.Equal((true, true, true, false), (s.HideCursor, s.DetachCursor, s.UseDongle, s.PhysicalLaser));
        Assert.Null(s.LaserButton);
        Assert.False(File.Exists(File_));   // nothing written until something is set
    }

    [Fact]
    public void EverythingComesBack()
    {
        var button = new LaserButton.Key(0xE05D, KeyModifiers.Ctrl, "Ctrl+ปุ่ม", new InputDevice(0x046D, 0xC53F, "Other Presenter"));
        _ = new Settings(File_)
        {
            Mode = LaserMode.Hold, Kind = PointerKind.Spotlight, PhysicalLaser = true, Style = LaserStyle.Glow,
            Size = LaserSize.Large, SpotlightSize = SpotlightSize.XLarge, SpotlightShade = SpotlightShade.Darkest,
            Color = LaserColor.Green, Stability = Stability.High, LaserButton = button,
            DetachCursor = false, UseDongle = false, HideCursor = false,
        };
        var s = new Settings(File_);
        Assert.Equal((LaserMode.Hold, PointerKind.Spotlight, true, LaserStyle.Glow), (s.Mode, s.Kind, s.PhysicalLaser, s.Style));
        Assert.Equal((LaserSize.Large, SpotlightSize.XLarge, SpotlightShade.Darkest), (s.Size, s.SpotlightSize, s.SpotlightShade));
        Assert.Equal((LaserColor.Green, Stability.High, button), (s.Color, s.Stability, s.LaserButton));
        Assert.Equal((false, false, false), (s.DetachCursor, s.UseDongle, s.HideCursor));
        s.LaserButton = null;
        Assert.Null(new Settings(File_).LaserButton);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1, 2]")]
    [InlineData("")]
    [InlineData("""{ "laserSize": "large", "laserSize": "small" }""")]
    [InlineData("""{ "laserMode": "disco", "laserSize": 2, "laserStyle": "1", "hideCursor": "yes", "laserButton": { "kind": "joystick" } }""")]
    public void UnreadableValuesFallBack(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File_)!);
        File.WriteAllText(File_, content);
        var s = new Settings(File_);
        Assert.Equal((LaserMode.Moving, LaserSize.Medium, LaserStyle.Comet, true), (s.Mode, s.Size, s.Style, s.HideCursor));
        Assert.Null(s.LaserButton);
    }

    [Fact]
    public void AFileThatCannotBeWrittenStillSets()
    {
        File.WriteAllText(Path.Combine(_folder, "nested"), "a file where the folder should be");
        var s = new Settings(File_);
        var failures = 0;
        s.SaveFailed += _ => failures++;
        s.Size = LaserSize.Large;
        Assert.Equal((LaserSize.Large, 1), (s.Size, failures));
    }

    [Fact]
    public void TheHotkeyReturnsToTheLastMode()
    {
        var s = new Settings { Mode = LaserMode.Always };
        s.Mode = LaserMode.Off;
        Assert.Equal(LaserMode.Always, s.LastActiveMode);
    }

    // The physical laser

    [Fact]
    public void DoubleClickGoesRoundAllThree()
    {
        var s = new Settings();
        var seen = new List<PointerChoice>();
        for (var i = 0; i < 4; i++)
        {
            seen.Add(s.Pointer(physicalAvailable: true));
            s.SetPointer(s.Pointer(physicalAvailable: true).Next());
        }
        Assert.Equal([PointerChoice.Laser, PointerChoice.Spotlight, PointerChoice.Physical, PointerChoice.Laser], seen);
    }

    /// <summary>Without the dongle the remote can't be told to fire it: the
    /// app's own pointer shows, and the choice is kept for when it's back.</summary>
    [Fact]
    public void ThePhysicalLaserNeedsTheDongle()
    {
        var s = new Settings { Kind = PointerKind.Spotlight };
        s.SetPointer(PointerChoice.Physical);
        Assert.Equal(PointerChoice.Spotlight, s.Pointer(physicalAvailable: false));
        Assert.Equal(PointerChoice.Physical, s.Pointer(physicalAvailable: true));
        Assert.Equal(2, Options.PointerChoices(physical: false).Count);
        Assert.Equal(3, Options.PointerChoices(physical: true).Count);
    }

    /// <summary>Announced once, so the dongle is told once.</summary>
    [Fact]
    public void PickingTheAppsPointerTurnsThePhysicalLaserOff()
    {
        var s = new Settings();
        s.SetPointer(PointerChoice.Physical);
        var changes = 0;
        s.Changed += () => changes++;
        s.SetPointer(PointerChoice.Spotlight);
        Assert.Equal((false, PointerKind.Spotlight, 1), (s.PhysicalLaser, s.Kind, changes));
    }

    // Options

    [Fact]
    public void SpotlightOptionsGrowInMenuOrder()
    {
        var radii = Enum.GetValues<SpotlightSize>().Select(s => s.Radius()).ToList();
        Assert.Equal(radii.Distinct().Order(), radii);
        var shades = Enum.GetValues<SpotlightShade>().Select(s => s.Alpha()).ToList();
        Assert.Equal(shades.Distinct().Order(), shades);
        Assert.All(shades, a => Assert.InRange(a, 0.01, 0.99));   // the slide must stay a little visible
        Assert.Equal("กลาง (70%)", SpotlightShade.Medium.Title());
    }
}

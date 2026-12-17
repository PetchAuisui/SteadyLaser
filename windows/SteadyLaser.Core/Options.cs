namespace SteadyLaser.Core;

public enum LaserMode { Off, Moving, Hold, Always }

/// <summary>What the pointer shows: a laser dot (looking like <see cref="LaserStyle"/>) or a spotlight.</summary>
public enum PointerKind { Laser, Spotlight }

/// <summary>What the remote's Pointer shows: the app's own pointer or the
/// remote's physical laser, which is there only through a Norwii dongle.</summary>
public enum PointerChoice { Laser, Spotlight, Physical }

/// <summary>How the laser dot looks.</summary>
public enum LaserStyle { Dot, Glow, Comet }

public enum LaserSize { Small, Medium, Large }

/// <summary>Size of the clear circle the spotlight leaves around the pointer.</summary>
public enum SpotlightSize { XSmall, Small, Medium, Large, XLarge }

/// <summary>How dark the screen gets outside the spotlight circle.</summary>
public enum SpotlightShade { Lightest, Light, Medium, Dark, Darkest }

public enum LaserColor { Red, Green, Blue, Magenta, Orange }

/// <summary>How hard the One Euro filter smooths hand tremor.</summary>
public enum Stability { Low, Medium, High }

/// <summary>The numbers and the Thai names behind the options, the same as the Mac app's.</summary>
public static class Options
{
    public static string Title(this LaserMode v) => v switch
    {
        LaserMode.Off => "ปิด",
        LaserMode.Moving => "แสดงเมื่อขยับเมาส์",
        LaserMode.Hold => "แสดงเมื่อกดปุ่มเลเซอร์บนรีโมต",
        _ => "เปิดตลอด",
    };

    public static string Title(this PointerChoice v) => v switch
    {
        PointerChoice.Laser => "เลเซอร์ (Laser)",
        PointerChoice.Spotlight => "สปอตไลต์ หรี่จอรอบวงกลม (Spotlight)",
        _ => "เลเซอร์จริงของรีโมต (Physical Laser)",
    };

    /// <summary>For a segment in the settings window.</summary>
    public static string ShortTitle(this PointerChoice v) => v switch
    {
        PointerChoice.Laser => "เลเซอร์",
        PointerChoice.Spotlight => "สปอตไลต์",
        _ => "เลเซอร์จริง",
    };

    /// <summary>Pointer's double click through the dongle goes round them in
    /// this order, the way Norwii Presenter does with Physical Laser last.</summary>
    public static PointerChoice Next(this PointerChoice v) => v switch
    {
        PointerChoice.Laser => PointerChoice.Spotlight,
        PointerChoice.Spotlight => PointerChoice.Physical,
        _ => PointerChoice.Laser,
    };

    /// <summary>The choices there are: the physical laser only with the dongle.</summary>
    public static IReadOnlyList<PointerChoice> PointerChoices(bool physical) => physical
        ? [PointerChoice.Laser, PointerChoice.Spotlight, PointerChoice.Physical]
        : [PointerChoice.Laser, PointerChoice.Spotlight];

    public static string Title(this LaserStyle v) => v switch
    {
        LaserStyle.Dot => "จุด (Dot)",
        LaserStyle.Glow => "เรืองแสง (Glow)",
        _ => "ดาวหาง มีหาง (Comet)",
    };

    /// <summary>For a segment in the settings window.</summary>
    public static string ShortTitle(this LaserStyle v) => v switch
    {
        LaserStyle.Dot => "จุด",
        LaserStyle.Glow => "เรืองแสง",
        _ => "ดาวหาง",
    };

    public static string Title(this LaserSize v) => v switch
    {
        LaserSize.Small => "เล็ก",
        LaserSize.Medium => "กลาง",
        _ => "ใหญ่",
    };

    /// <summary>Radius of the solid core, in unscaled units.</summary>
    public static double Radius(this LaserSize v) => v switch
    {
        LaserSize.Small => 6,
        LaserSize.Medium => 9,
        _ => 13,
    };

    public static string Title(this SpotlightSize v) => v switch
    {
        SpotlightSize.XSmall => "เล็กมาก",
        SpotlightSize.Small => "เล็ก",
        SpotlightSize.Medium => "กลาง",
        SpotlightSize.Large => "ใหญ่",
        _ => "ใหญ่มาก",
    };

    /// <summary>Radius of the clear circle, in unscaled units.</summary>
    public static double Radius(this SpotlightSize v) => v switch
    {
        SpotlightSize.XSmall => 60,
        SpotlightSize.Small => 90,
        SpotlightSize.Medium => 135,
        SpotlightSize.Large => 195,
        _ => 280,
    };

    public static string Title(this SpotlightShade v)
    {
        var name = v switch
        {
            SpotlightShade.Lightest => "จางมาก",
            SpotlightShade.Light => "จาง",
            SpotlightShade.Medium => "กลาง",
            SpotlightShade.Dark => "เข้ม",
            _ => "เข้มมาก",
        };
        return $"{name} ({Math.Round(v.Alpha() * 100):0}%)";
    }

    /// <summary>Opacity of the black outside the circle.</summary>
    public static double Alpha(this SpotlightShade v) => v switch
    {
        SpotlightShade.Lightest => 0.3,
        SpotlightShade.Light => 0.5,
        SpotlightShade.Medium => 0.7,
        SpotlightShade.Dark => 0.85,
        _ => 0.95,
    };

    public static string Title(this LaserColor v) => v switch
    {
        LaserColor.Red => "แดง",
        LaserColor.Green => "เขียว",
        LaserColor.Blue => "น้ำเงิน",
        LaserColor.Magenta => "ชมพู",
        _ => "ส้ม",
    };

    public static Rgba Color(this LaserColor v) => v switch
    {
        LaserColor.Red => new(1.00, 0.10, 0.08),
        LaserColor.Green => new(0.20, 1.00, 0.30),
        LaserColor.Blue => new(0.20, 0.55, 1.00),
        LaserColor.Magenta => new(1.00, 0.20, 0.85),
        _ => new(1.00, 0.55, 0.08),
    };

    public static string Title(this Stability v) => v switch
    {
        Stability.Low => "ต่ำ (ตอบสนองไว)",
        Stability.Medium => "กลาง",
        _ => "สูง (นิ่งที่สุด)",
    };

    /// <summary>For a segment in the settings window.</summary>
    public static string ShortTitle(this Stability v) => v switch
    {
        Stability.Low => "ต่ำ",
        Stability.Medium => "กลาง",
        _ => "สูง",
    };

    /// <summary>Cutoff (Hz) when the hand is still: lower is steadier.</summary>
    public static double MinCutoff(this Stability v) => v switch
    {
        Stability.Low => 4.0,
        Stability.Medium => 1.8,
        _ => 0.8,
    };

    /// <summary>How fast the cutoff opens up with speed: higher lags less on fast moves.</summary>
    public static double Beta(this Stability v) => v switch
    {
        Stability.Low => 0.010,
        Stability.Medium => 0.006,
        _ => 0.004,
    };
}

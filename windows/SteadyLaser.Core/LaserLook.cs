namespace SteadyLaser.Core;

/// <summary>sRGB, 0–1, not premultiplied.</summary>
public readonly record struct Rgba(double R, double G, double B, double A = 1)
{
    public Rgba WithAlpha(double a) => this with { A = a };

    public Rgba BlendedWithWhite(double fraction) => new(
        R + (1 - R) * fraction, G + (1 - G) * fraction, B + (1 - B) * fraction, A);
}

public readonly record struct ColorStop(double Offset, Rgba Color);

/// <summary>A radial gradient centred on the laser. Past <paramref name="Radius"/>
/// the last stop's color goes on.</summary>
public sealed record RadialLook(double Radius, IReadOnlyList<ColorStop> Stops);

/// <summary>
/// What the laser is made of, shared by the overlay and the settings window's
/// preview:
///
///   dim   — Spotlight: darkens the whole screen except a soft-edged circle
///   glow  — wide, faint radial halo (Glow / Comet)
///   tail  — one tapered ribbon along the recent path, fading toward the end (Comet)
///   spot  — the dot: white-hot center, saturated body, soft edge
/// </summary>
public static class LaserLook
{
    /// <param name="hole">Radius of the clear circle.</param>
    /// <param name="shade">How dark it gets outside, 0–1.</param>
    public static RadialLook Dim(double hole, double shade)
    {
        var edge = hole * 1.25;
        return new(edge, [
            new(0, new Rgba(0, 0, 0, 0)),
            new(hole / edge, new Rgba(0, 0, 0, 0)),
            new(1, new Rgba(0, 0, 0, shade)),
        ]);
    }

    /// <param name="radius">The laser dot's.</param>
    public static RadialLook Glow(double radius, Rgba c) => new(radius * 3.4, [
        new(0, c.WithAlpha(0.50)),
        new(0.3, c.WithAlpha(0.20)),
        new(1, c.WithAlpha(0)),
    ]);

    /// <summary>A bit larger than the core radius so the edge can fade out
    /// softly instead of ending in a hard ring.</summary>
    public static RadialLook Spot(double radius, Rgba c) => new(radius * 1.2, [
        new(0, new Rgba(1, 1, 1)),
        new(0.2, c.BlendedWithWhite(0.55)),
        new(0.6, c),
        new(0.8, c.WithAlpha(0.85)),
        new(1, c.WithAlpha(0)),
    ]);

    /// <summary>Along the tail, from its end to the dot.</summary>
    public static IReadOnlyList<ColorStop> Tail(Rgba c) => [
        new(0, c.WithAlpha(0)),
        new(0.45, c.WithAlpha(0.25)),
        new(1, c.WithAlpha(0.7)),
    ];
}

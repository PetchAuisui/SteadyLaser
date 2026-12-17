using System.Globalization;

namespace SteadyLaser.Core.Tests;

/// <summary>A hand-held air mouse at 120 Hz with ±3 px tremor, then a 1500 px/s sweep.</summary>
public class OneEuroFilterTests
{
    private record Result(double JitterLeft, double LagMs);

    private static Result Run(Stability stability, double scale = 1)
    {
        // Fixed tremor pattern so the numbers don't change between runs.
        ulong seed = 0x5EED;
        double Tremor()
        {
            seed = unchecked(seed * 6364136223846793005 + 1442695040888963407);
            return (int)(seed >> 33) % 7 - 3;
        }

        var f = new OneEuroFilter2D(stability.MinCutoff(), stability.Beta()) { Scale = scale };
        const double dt = 1.0 / 120.0;
        double t = 0, inSpread = 0, outSpread = 0;
        Point2 prevIn = new(500 * scale, 500 * scale), prevOut = prevIn;
        for (var i = 0; i < 240; i++)
        {
            var p = new Point2((500 + Tremor()) * scale, (500 + Tremor()) * scale);
            var o = f.Filter(p, t);
            if (i > 30)
            {
                inSpread += p.DistanceTo(prevIn);
                outSpread += o.DistanceTo(prevOut);
            }
            (prevIn, prevOut) = (p, o);
            t += dt;
        }

        double x = 500, lag = 0;
        for (var i = 0; i < 60; i++)
        {
            x += 1500 * dt;
            lag = x - f.Filter(new Point2(x * scale, 500 * scale), t).X / scale;
            t += dt;
        }
        return new Result(outSpread / inSpread, lag / 1500 * 1000);
    }

    [Fact]
    public void MediumRemovesMostTremorWithLittleLag()
    {
        var r = Run(Stability.Medium);
        Assert.True(r.JitterLeft < 0.15, "medium should remove at least 85% of tremor");
        Assert.True(r.LagMs < 15, "medium should trail a fast sweep by under 15 ms");
    }

    [Fact]
    public void SteadierSettingsSmoothMore()
    {
        Result low = Run(Stability.Low), medium = Run(Stability.Medium), high = Run(Stability.High);
        Assert.True(medium.JitterLeft < low.JitterLeft);
        Assert.True(high.JitterLeft < medium.JitterLeft);
        Assert.True(high.LagMs < 40, "even the steadiest setting must keep up with a sweep");
    }

    [Fact]
    public void FirstSampleAndResetPassThrough()
    {
        var f = new OneEuroFilter2D(1.8, 0.006);
        Assert.Equal(new Point2(10, 20), f.Filter(new Point2(10, 20), 0));
        f.Filter(new Point2(15, 20), 0.01);
        f.Reset();
        Assert.Equal(new Point2(900, 40), f.Filter(new Point2(900, 40), 0.02));
    }

    /// <summary>The same hand movement is twice as many pixels on a 200%
    /// screen; the laser must feel just as steady there.</summary>
    [Theory, InlineData(1.5), InlineData(2)]
    public void FeelsTheSameAtEveryDisplayScale(double scale)
    {
        Result plain = Run(Stability.Medium), scaled = Run(Stability.Medium, scale);
        Assert.Equal(plain.JitterLeft, scaled.JitterLeft, 9);
        Assert.Equal(plain.LagMs, scaled.LagMs, 9);
    }

    /// <summary>The same numbers as the Mac app's filter (Fixtures/one-euro.swift wrote them).</summary>
    [Fact]
    public void MatchesTheMacApp()
    {
        OneEuroFilter2D? f = null;
        var stability = "";
        var index = 0;
        var rows = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "one-euro.csv")).Skip(1).ToList();
        Assert.Equal(1200, rows.Count);
        foreach (var row in rows)
        {
            var c = row.Split(',');
            double Number(int i) => double.Parse(c[i], CultureInfo.InvariantCulture);
            if (c[0] != stability)
            {
                stability = c[0];
                index = 0;
                var s = Enum.Parse<Stability>(stability, true);
                f = new OneEuroFilter2D(s.MinCutoff(), s.Beta());
            }
            var o = f!.Filter(new Point2(Number(2), Number(3)), Number(1));
            Assert.True(Math.Abs(o.X - Number(4)) < 1e-9 && Math.Abs(o.Y - Number(5)) < 1e-9, $"{row} -> {o}");
            if (index++ == 350) f.Reset();
        }
    }
}

using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>
/// The pointer as it's set now, on a made-up slide in the settings window. Its
/// shapes and colours are the overlay's, to scale: the slide stands for one
/// filling the main screen. With the mouse over it, it follows the mouse
/// through the same filter.
/// </summary>
internal sealed class LaserPreview : FrameworkElement
{
    /// <summary>The slide is drawn in this space.</summary>
    private static readonly Size Slide = new(640, 360);

    /// <summary>Just above the tallest bar, where the pointer rests.</summary>
    private static readonly Point2 Rest = new(568, 96);

    private readonly OneEuroFilter2D _filter = new(1.8, 0.006);
    private readonly List<TrailPoint> _trail = [];
    private PointerChoice _pointer;
    private Settings? _settings;
    private Point2? _following;

    public void Show(PointerChoice pointer, Settings settings)
    {
        (_pointer, _settings) = (pointer, settings);
        _filter.MinCutoff = settings.Stability.MinCutoff();
        _filter.Beta = settings.Stability.Beta();
        Cursor = settings.HideCursor && pointer != PointerChoice.Physical ? Cursors.None : null;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? Slide.Width : available.Width;
        return new Size(width, width * Slide.Height / Slide.Width);
    }

    // Following the mouse

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        _filter.Reset();
        _trail.Clear();
        CompositionTarget.Rendering += Step;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        CompositionTarget.Rendering -= Step;
        _following = null;
        _trail.Clear();
        InvalidateVisual();
    }

    private void Step(object? sender, EventArgs e)
    {
        if (!IsMouseOver)   // the window closed with the mouse here
        {
            CompositionTarget.Rendering -= Step;
            return;
        }
        var mouse = Mouse.GetPosition(this);
        var now = Clock.Now;
        var p = _filter.Filter(new Point2(mouse.X, mouse.Y), now);
        if (_trail.Count == 0 || p.DistanceTo(_trail[^1].Point) >= 0.05) _trail.Add(new TrailPoint(p, now));
        _trail.RemoveAll(t => now - t.Time > Settings.TrailDuration);
        _following = p;
        InvalidateVisual();
    }

    // Drawing

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || _settings is not { } s) return;
        var size = new Rect(0, 0, ActualWidth, ActualHeight);
        var clip = new RectangleGeometry(size, 6, 6);
        dc.PushClip(clip);
        var zoom = ActualWidth / Slide.Width;
        dc.PushTransform(new ScaleTransform(zoom, zoom));
        DrawSlide(dc);
        dc.Pop();
        // Preview units per unscaled screen unit.
        var scale = ActualWidth / SystemParameters.PrimaryScreenWidth;
        var at = _following ?? new Point2(Rest.X * zoom, Rest.Y * zoom);
        if (_pointer == PointerChoice.Spotlight)
            dc.DrawRectangle(Radial(LaserLook.Dim(s.SpotlightSize.Radius() * scale, s.SpotlightShade.Alpha()), at), null, size);
        else if (_pointer == PointerChoice.Laser)
            DrawLaser(dc, at, s.Size.Radius() * scale, s.Style, s.Color.Color());
        dc.Pop();
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)), 1), clip);
    }

    private void DrawLaser(DrawingContext dc, Point2 at, double radius, LaserStyle style, Rgba color)
    {
        if (style != LaserStyle.Dot) Circle(LaserLook.Glow(radius, color));
        if (style == LaserStyle.Comet && Tail.Build(at, _trail, Clock.Now, Settings.TrailDuration, radius) is { } tail)
        {
            var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var path = shape.Open())
            {
                path.BeginFigure(Convert(tail.Outline[0]), true, true);
                path.PolyLineTo([.. tail.Outline.Skip(1).Select(Convert)], false, false);
            }
            dc.DrawGeometry(new LinearGradientBrush(Stops(LaserLook.Tail(color)), Convert(tail.End), Convert(tail.Head))
            {
                MappingMode = BrushMappingMode.Absolute,
            }, null, shape);
        }
        Circle(LaserLook.Spot(radius, color));

        void Circle(RadialLook look) => dc.DrawEllipse(Radial(look, at), null, Convert(at), look.Radius, look.Radius);
    }

    private static void DrawSlide(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(Slide));
        var title = new FormattedText("Quarterly results", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 30, new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x1A)), 1.5);
        dc.DrawText(title, new Point(40, 28));
        var line = new SolidColorBrush(Color.FromRgb(0x8C, 0x8C, 0x8C));
        double[] lines = [260, 220, 280, 180], bars = [90, 140, 120, 190];
        Color[] colors = [Color.FromRgb(0x2F, 0x80, 0xED), Color.FromRgb(0x34, 0xC7, 0x59), Color.FromRgb(0xFF, 0x9F, 0x0A), Color.FromRgb(0xFF, 0x3B, 0x30)];
        for (var i = 0; i < 4; i++)
        {
            dc.DrawRectangle(line, null, new Rect(40, 100 + i * 44, lines[i], 14));
            dc.DrawRectangle(new SolidColorBrush(colors[i]), null, new Rect(380 + i * 56, 300 - bars[i], 40, bars[i]));
        }
    }

    private static RadialGradientBrush Radial(RadialLook look, Point2 at) => new(Stops(look.Stops))
    {
        MappingMode = BrushMappingMode.Absolute,
        Center = Convert(at), GradientOrigin = Convert(at), RadiusX = look.Radius, RadiusY = look.Radius,
    };

    private static GradientStopCollection Stops(IEnumerable<ColorStop> stops) =>
        new(stops.Select(s => new GradientStop(Convert(s.Color), s.Offset)));

    private static Point Convert(Point2 p) => new(p.X, p.Y);

    public static Color Convert(Rgba c) => Color.FromArgb(Byte(c.A), Byte(c.R), Byte(c.G), Byte(c.B));

    private static byte Byte(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
}

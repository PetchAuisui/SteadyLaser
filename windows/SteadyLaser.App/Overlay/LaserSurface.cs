using System.Numerics;
using Microsoft.Win32.SafeHandles;
using SteadyLaser.Core;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DXGI;
using Vortice.Mathematics;
using AlphaMode = Vortice.DXGI.AlphaMode;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;
using FillMode = Vortice.Direct2D1.FillMode;

namespace SteadyLaser.App;

/// <summary>
/// Draws the laser over one window: Direct2D onto a transparent swap chain
/// that DirectComposition puts on the window. The whole picture is redrawn by
/// the GPU each frame, and only on the screen the laser is on.
/// </summary>
internal sealed class LaserSurface : IDisposable
{
    /// <summary>Everything to let go of, the last made first.</summary>
    private readonly Stack<IDisposable> _owned = [];
    private readonly IDXGISwapChain2 _swapChain;
    private readonly SafeWaitHandle _frameReady;
    private readonly ID2D1Factory1 _factory;
    private readonly ID2D1DeviceContext _context;
    private readonly Rect2 _bounds;
    private readonly double _scale;

    private ID2D1RadialGradientBrush? _dim, _glow, _spot;
    private ID2D1GradientStopCollection? _tail;
    private double _radius;
    private bool _blank, _ready;

    public string Adapter { get; }

    public LaserSurface(nint hwnd, Rect2 bounds, double scale)
    {
        (_bounds, _scale) = (bounds, scale);
        try
        {
            var device = Own(CreateDevice());
            using var dxgi = device.QueryInterface<IDXGIDevice>();
            using var adapter = dxgi.GetParent<IDXGIAdapter>();
            Adapter = adapter.Description.Description;

            _swapChain = Own(CreateSwapChain(device, adapter));
            // One frame in flight: the cursor is read as late as it can be.
            _swapChain.MaximumFrameLatency = 1;
            _frameReady = Own(new SafeWaitHandle(_swapChain.FrameLatencyWaitableObject, ownsHandle: true));

            _factory = Own(D2D1.D2D1CreateFactory<ID2D1Factory1>(FactoryType.MultiThreaded, DebugLevel.None));
            _context = Own(Own(_factory.CreateDevice(dxgi)).CreateDeviceContext(DeviceContextOptions.None));
            using (var buffer = _swapChain.GetBuffer<IDXGISurface>(0))
                _context.Target = Own(_context.CreateBitmapFromDxgiSurface(buffer, new BitmapProperties1(
                    new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), 96, 96,
                    BitmapOptions.Target | BitmapOptions.CannotDraw)));

            PutOnWindow(hwnd, dxgi);
        }
        catch
        {
            // It's tried again every second until it works: nothing may be left behind.
            Dispose();
            throw;
        }
    }

    private T Own<T>(T thing) where T : IDisposable
    {
        _owned.Push(thing);
        return thing;
    }

    private static ID3D11Device CreateDevice()
    {
        FeatureLevel[] levels = [FeatureLevel.Level_11_1, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0];
        if (D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, levels, out var device).Failure)
            D3D11.D3D11CreateDevice((IDXGIAdapter?)null, DriverType.Warp, DeviceCreationFlags.BgraSupport, levels, out device).CheckError();
        return device!;
    }

    private IDXGISwapChain2 CreateSwapChain(ID3D11Device device, IDXGIAdapter adapter)
    {
        var description = new SwapChainDescription1
        {
            Width = (uint)_bounds.Width,
            Height = (uint)_bounds.Height,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = 2,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipSequential,
            AlphaMode = AlphaMode.Premultiplied,
            Flags = SwapChainFlags.FrameLatencyWaitableObject,
        };
        using var factory = adapter.GetParent<IDXGIFactory2>();
        using var swapChain = factory.CreateSwapChainForComposition(device, description, null);
        return swapChain.QueryInterface<IDXGISwapChain2>();
    }

    private void PutOnWindow(nint hwnd, IDXGIDevice dxgi)
    {
        var composition = Own(DComp.DCompositionCreateDevice<IDCompositionDevice>(dxgi));
        composition.CreateTargetForHwnd(hwnd, true, out var target).CheckError();
        Own(target);
        var visual = Own(composition.CreateVisual());
        visual.SetContent(_swapChain).CheckError();
        target.SetRoot(visual).CheckError();
        composition.Commit().CheckError();
    }

    /// <summary>Waits until the last frame has left the queue. Windows counts
    /// each wait against a frame, so it waits once per frame drawn.</summary>
    public void WaitForFrame()
    {
        if (!_ready) Native.WaitForSingleObject(_frameReady, 100);
        _ready = true;
    }

    public void Configure(Settings s)
    {
        ReleaseBrushes();
        _radius = s.Size.Radius() * _scale;
        var color = s.Color.Color();
        if (s.Kind == PointerKind.Spotlight)
        {
            _dim = Radial(LaserLook.Dim(s.SpotlightSize.Radius() * _scale, s.SpotlightShade.Alpha()));
            return;
        }
        _spot = Radial(LaserLook.Spot(_radius, color));
        if (s.Style != LaserStyle.Dot) _glow = Radial(LaserLook.Glow(_radius, color));
        if (s.Style == LaserStyle.Comet) _tail = Stops(LaserLook.Tail(color));
    }

    private ID2D1GradientStopCollection Stops(IReadOnlyList<ColorStop> stops) =>
        _context.CreateGradientStopCollection([.. stops.Select(s => new GradientStop
        {
            Position = (float)s.Offset,
            Color = new Color4((float)s.Color.R, (float)s.Color.G, (float)s.Color.B, (float)s.Color.A),
        })], ExtendMode.Clamp);

    private ID2D1RadialGradientBrush Radial(RadialLook look)
    {
        using var stops = Stops(look.Stops);
        return _context.CreateRadialGradientBrush(new RadialGradientBrushProperties
        {
            RadiusX = (float)look.Radius, RadiusY = (float)look.Radius,
        }, stops);
    }

    /// <summary>Whether the laser, glow included, reaches this screen.</summary>
    public bool Shows(Frame frame)
    {
        if (frame.Opacity <= 0.001) return false;
        var margin = 80 * _scale;
        return new Rect2(_bounds.X - margin, _bounds.Y - margin, _bounds.Width + 2 * margin, _bounds.Height + 2 * margin)
            .Contains(frame.Position);
    }

    /// <summary>False when there was nothing to draw and nothing to clear.</summary>
    public bool Draw(Frame frame, IReadOnlyList<TrailPoint> trail, double now)
    {
        var shows = Shows(frame);
        if (!shows && _blank) return false;
        _blank = !shows;

        _context.BeginDraw();
        _context.Clear(new Color4(0, 0, 0, 0));
        if (shows)
        {
            var center = Local(frame.Position);
            var opacity = (float)frame.Opacity;
            if (_dim is not null)
            {
                Place(_dim, center, opacity);
                _context.FillRectangle(new Rect(0, 0, (float)_bounds.Width, (float)_bounds.Height), _dim);
            }
            Fill(_glow, center, opacity);
            if (_tail is not null) DrawTail(_tail, frame.Position, trail, now, opacity);
            Fill(_spot, center, opacity);
        }
        _context.EndDraw().CheckError();
        _swapChain.Present(1, PresentFlags.None).CheckError();
        _ready = false;
        return true;
    }

    private Vector2 Local(Point2 p) => new((float)(p.X - _bounds.X), (float)(p.Y - _bounds.Y));

    private static void Place(ID2D1RadialGradientBrush brush, Vector2 center, float opacity)
    {
        brush.Center = center;
        brush.Opacity = opacity;
    }

    private void Fill(ID2D1RadialGradientBrush? brush, Vector2 center, float opacity)
    {
        if (brush is null) return;
        Place(brush, center, opacity);
        _context.FillEllipse(new Ellipse(center, brush.RadiusX, brush.RadiusY), brush);
    }

    private void DrawTail(ID2D1GradientStopCollection stops, Point2 head, IReadOnlyList<TrailPoint> trail, double now, float opacity)
    {
        if (Tail.Build(head, trail, now, Settings.TrailDuration, _radius, _scale) is not { } tail) return;
        using var path = _factory.CreatePathGeometry();
        using (var sink = path.Open())
        {
            sink.SetFillMode(FillMode.Winding);
            sink.BeginFigure(Local(tail.Outline[0]), FigureBegin.Filled);
            sink.AddLines([.. tail.Outline.Skip(1).Select(Local)]);
            sink.EndFigure(FigureEnd.Closed);
            sink.Close();
        }
        using var brush = _context.CreateLinearGradientBrush(
            new LinearGradientBrushProperties { StartPoint = Local(tail.End), EndPoint = Local(tail.Head) }, stops);
        brush.Opacity = opacity;
        _context.FillGeometry(path, brush);
    }

    private void ReleaseBrushes()
    {
        _dim?.Dispose();
        _glow?.Dispose();
        _spot?.Dispose();
        _tail?.Dispose();
        (_dim, _glow, _spot, _tail) = (null, null, null, null);
    }

    public void Dispose()
    {
        ReleaseBrushes();
        while (_owned.TryPop(out var thing)) thing.Dispose();
    }
}

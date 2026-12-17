using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SteadyLaser.Probe;

/// <summary>The probe's whole interface: a small panel in the corner that
/// stays above the slideshow and never takes the keyboard from it.</summary>
internal sealed class Panel : Window
{
    private readonly TextBlock _step = Text(12, 0.6), _title = Text(19, 1, FontWeights.SemiBold), _body = Text(14.5, 0.92), _live = Text(13, 0.8);
    private readonly WrapPanel _buttons = new() { Margin = new Thickness(0, 14, 0, 0) };
    private TaskCompletionSource<string>? _answer;

    public event Action<nint>? RawInput;
    public event Action<int>? HotKey;
    public nint Handle { get; private set; }

    /// <summary>The small line on top: how far along this is.</summary>
    public string Progress { set => _step.Text = value; }

    public Panel()
    {
        Title = "Steady Laser: ทดสอบ";
        Width = 430;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowActivated = false;
        FontFamily = new FontFamily("Segoe UI, Leelawadee UI");
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 20;
        Top = area.Top + 20;

        _live.FontFamily = new FontFamily("Consolas, Leelawadee UI");
        _live.Margin = new Thickness(0, 10, 0, 0);
        _title.Margin = new Thickness(0, 2, 0, 8);
        var stack = new StackPanel();
        foreach (var e in new UIElement[] { _step, _title, _body, _live, _buttons }) stack.Children.Add(e);
        var card = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x26)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x4E, 0x5A)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(20, 16, 20, 18),
            Child = stack,
        };
        card.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Content = card;
    }

    private static TextBlock Text(double size, double opacity, FontWeight? weight = null) => new()
    {
        FontSize = size, Opacity = opacity, FontWeight = weight ?? FontWeights.Normal,
        Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.5,
    };

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        var style = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE);
        Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, style | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
        HwndSource.FromHwnd(Handle)!.AddHook(Hook);
    }

    private nint Hook(nint hwnd, int message, nint w, nint l, ref bool handled)
    {
        switch (message)
        {
            case Native.WM_INPUT:
                RawInput?.Invoke(l);
                break;
            case Native.WM_HOTKEY:
                HotKey?.Invoke((int)w);
                break;
            case Native.WM_MOUSEACTIVATE:
                handled = true;
                return Native.MA_NOACTIVATE;
        }
        return 0;
    }

    /// <summary>Back above the overlays.</summary>
    public void Raise() => Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
        Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);

    public void Show(string title, string body)
    {
        (_title.Text, _body.Text) = (title, body);
        Live("");
        _buttons.Children.Clear();
    }

    public void Live(string text)
    {
        _live.Text = text;
        _live.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Waits for one of the buttons and returns its text.</summary>
    public async Task<string> Ask(params string[] choices)
    {
        var answer = _answer = new TaskCompletionSource<string>();
        _buttons.Children.Clear();
        for (var i = 0; i < choices.Length; i++)
        {
            var choice = choices[i];
            var button = new Button
            {
                Content = choice, FontSize = 14, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand, Focusable = false,
            };
            button.Click += (_, _) => answer.TrySetResult(choice);
            _buttons.Children.Add(button);
        }
        var chosen = await answer.Task;
        _buttons.Children.Clear();
        return chosen;
    }

    /// <summary>Answers the question on screen for the user: the step saw all it needed.</summary>
    public void Choose(string choice) => _answer?.TrySetResult(choice);
}

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>Everything in the tray menu, in a window. It opens with the app,
/// from the tray and when the app is opened again; closing it leaves the app
/// running next to the clock.</summary>
internal sealed partial class SettingsWindow : Window
{
    /// <param name="Swatch">Only the colours have one.</param>
    private sealed record Choice(object Value, string Title, Brush? Swatch = null);

    private readonly LaserApp _app;
    private readonly Action _learnButton, _quit;
    private readonly List<Action> _refresh = [];
    private bool _refreshing;

    private Settings Settings => _app.Settings;

    public SettingsWindow(LaserApp app, Action learnButton, Action quit)
    {
        (_app, _learnButton, _quit) = (app, learnButton, quit);
        InitializeComponent();
        // A laptop at 150% has about 670 of height to give. Taller than that,
        // the title bar would be above the screen, out of reach.
        var screen = SystemParameters.WorkArea;
        (Width, Height) = (Math.Min(Width, screen.Width), Math.Min(Height, screen.Height));

        Choices(PointerList, () => Options.PointerChoices(app.PhysicalLaserAvailable), v => new(v, v.ShortTitle()), () => app.Pointer, (s, v) => s.SetPointer(v));
        Choices(StyleList, Enum.GetValues<LaserStyle>, v => new(v, v.ShortTitle()), () => Settings.Style, (s, v) => s.Style = v);
        Choices(ColorList, Enum.GetValues<LaserColor>, v => new(v, v.Title(), new SolidColorBrush(LaserPreview.Convert(v.Color()))),
            () => Settings.Color, (s, v) => s.Color = v);
        Choices(SizeList, Enum.GetValues<LaserSize>, v => new(v, v.Title()), () => Settings.Size, (s, v) => s.Size = v);
        Choices(ModeList, Enum.GetValues<LaserMode>, v => new(v, v.Title()), () => Settings.Mode, (s, v) => s.Mode = v);
        Choices(StabilityList, Enum.GetValues<Stability>, v => new(v, v.ShortTitle()), () => Settings.Stability, (s, v) => s.Stability = v);
        Steps(SpotlightSizeSlider, () => Settings.SpotlightSize, (s, v) => s.SpotlightSize = v);
        Steps(SpotlightShadeSlider, () => Settings.SpotlightShade, (s, v) => s.SpotlightShade = v);
        Switch(DongleSwitch, () => Settings.UseDongle, v => app.Edit(s => s.UseDongle = v));
        Switch(HideCursorSwitch, () => Settings.HideCursor, v => app.Edit(s => s.HideCursor = v));
        Switch(DetachSwitch, () => Settings.DetachCursor, v => app.Edit(s => s.DetachCursor = v));
        Switch(LoginSwitch, () => LoginItem.IsOn, SetLogin);

        Refresh();
        app.Changed += Refresh;
        Activated += (_, _) =>
        {
            Refresh();   // "open at login" may have been changed in the menu
            LookForNorwiiPresenter();
        };
        LookForNorwiiPresenter();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _app.Changed -= Refresh;
    }

    private void Refresh()
    {
        _refreshing = true;
        foreach (var refresh in _refresh) refresh();
        _refreshing = false;

        var s = Settings;
        var pointer = _app.Pointer;
        LaserSection.Visibility = Visible(pointer == PointerChoice.Laser);
        SpotlightSection.Visibility = Visible(pointer == PointerChoice.Spotlight);
        PhysicalSection.Visibility = Visible(pointer == PointerChoice.Physical);
        PointerRow.Description = "ระหว่างนำเสนอ " + Texts.SwitchHint(_app);
        SpotlightSizeRow.Description = s.SpotlightSize.Title();
        SpotlightShadeRow.Description = s.SpotlightShade.Title();
        ModeRow.Description = _app.HasHotKey ? "เปิดหรือปิดได้ทุกเมื่อด้วย Ctrl+Alt+L" : "Ctrl+Alt+L ใช้ไม่ได้ เพราะแอปอื่นจองไว้";
        ButtonRow.Description = Texts.Button(s);
        PointerButton.Visibility = Visible(s.LaserButton is not null);
        DongleRow.Description = Texts.Dongle(_app);
        Preview.Show(pointer, s);
    }

    private static Visibility Visible(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Goes through every process there is, so not at each change.</summary>
    private void LookForNorwiiPresenter()
    {
        var found = false;
        foreach (var p in Process.GetProcesses())
        {
            found |= p.ProcessName.Contains("norwii", StringComparison.OrdinalIgnoreCase);
            p.Dispose();
        }
        PresenterWarning.Visibility = Visible(found);
    }

    // Controls to settings and back

    private void Choices<T>(Selector list, Func<IReadOnlyList<T>> all, Func<T, Choice> show, Func<T> get, Action<Settings, T> set) where T : struct, Enum
    {
        _refresh.Add(() =>
        {
            var values = all();
            if (list.ItemsSource is not List<Choice> shown || !shown.Select(c => (T)c.Value).SequenceEqual(values))
                list.ItemsSource = values.Select(show).ToList();
            list.SelectedIndex = values.ToList().IndexOf(get());
        });
        list.SelectionChanged += (_, e) =>
        {
            e.Handled = true;
            if (_refreshing || list.SelectedItem is not Choice choice) return;
            var value = (T)choice.Value;
            if (!value.Equals(get())) _app.Edit(s => set(s, value));
        };
    }

    /// <summary>One slider step per choice.</summary>
    private void Steps<T>(Slider slider, Func<T> get, Action<Settings, T> set) where T : struct, Enum
    {
        var all = Enum.GetValues<T>();
        (slider.Minimum, slider.Maximum, slider.TickFrequency, slider.SmallChange, slider.LargeChange) = (0, all.Length - 1, 1, 1, 1);
        (slider.IsSnapToTickEnabled, slider.TickPlacement) = (true, TickPlacement.BottomRight);
        _refresh.Add(() => slider.Value = Array.IndexOf(all, get()));
        slider.ValueChanged += (_, e) =>
        {
            if (_refreshing) return;
            var value = all[Math.Clamp((int)Math.Round(e.NewValue), 0, all.Length - 1)];
            if (!value.Equals(get())) _app.Edit(s => set(s, value));
        };
    }

    private void Switch(CheckBox box, Func<bool> get, Action<bool> set)
    {
        _refresh.Add(() => box.IsChecked = get());
        box.Click += (_, _) => set(box.IsChecked == true);
    }

    private void SetLogin(bool on)
    {
        if (LoginItem.Set(on) is { } error)
            MessageBox.Show(this, error, "ตั้งค่าเปิดอัตโนมัติไม่สำเร็จ", MessageBoxButton.OK, MessageBoxImage.Warning);
        Refresh();
    }

    private void LearnButton(object sender, RoutedEventArgs e) => _learnButton();
    private void UsePointer(object sender, RoutedEventArgs e) => _app.ClearButton();
    private void Quit(object sender, RoutedEventArgs e) => _quit();
}

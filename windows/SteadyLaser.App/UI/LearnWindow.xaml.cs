using System.Windows;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>"Press the button you want", around a <see cref="ButtonLearner"/>.</summary>
internal sealed partial class LearnWindow : Window
{
    private readonly LaserApp _app;
    private bool _done;

    public LearnWindow(LaserApp app)
    {
        _app = app;
        InitializeComponent();
        var learner = new ButtonLearner(RawInput.NameOf, () => Clock.Now);
        learner.Chosen += Use;
        learner.Refused += Refuse;
        learner.Cancelled += Close;
        app.Learn(learner);
        Closed += (_, _) =>
        {
            _done = true;
            app.StopLearning();
        };
    }

    private void Use(LaserButton? button)
    {
        if (_done) return;   // Pointer was already on its way when the window closed
        Close();
        _app.SetButton(button);
    }

    private void Refuse(string name)
    {
        Warning.Text = $"ปุ่ม {name} มีหน้าที่อยู่แล้ว ใช้เป็นปุ่มเลเซอร์ไม่ได้ ให้กดปุ่ม Pointer หรือปุ่มอื่นแทน";
        Warning.Visibility = Visibility.Visible;
    }

    private void Cancel(object sender, RoutedEventArgs e) => Close();
}

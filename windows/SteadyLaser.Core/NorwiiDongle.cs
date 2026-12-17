namespace SteadyLaser.Core;

/// <summary>
/// The app's side of the conversation with a Norwii USB dongle, apart from the
/// HID device itself: the host passes on what the device reports and sends
/// what <paramref name="send"/> is given.
///
/// The dongle is told <see cref="Mode"/> and passes it on to the remote, which
/// misses it while asleep, so it's told again whenever it (re)appears, when the
/// remote reports in, after the PC comes back, and when the remote is caught
/// sending Ctrl+L / Ctrl+A anyway (<see cref="Remind"/>). It's told the app is
/// gone on <see cref="Stop"/>, so the remote goes back to sending those by itself.
/// </summary>
public sealed class NorwiiDongle(Action<byte[]> send, Func<double> clock)
{
    private double _lastTold = double.NegativeInfinity;

    public event Action<DongleEvent>? Event;

    /// <summary>A dongle came or went.</summary>
    public event Action? ConnectionChanged;

    public bool IsConnected { get; private set; }

    /// <summary>Name of the dongle, for the menu.</summary>
    public string ProductName { get; private set; } = "";

    /// <summary>The remote answered the last time it was told (the dongle only
    /// passes it on: a sleeping remote doesn't answer).</summary>
    public bool RemoteAnswered { get; private set; }

    /// <summary>What the remote's Pointer should do.</summary>
    public DongleMode Mode
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            Tell();
        }
    }

    /// <summary>The device is open. Follow with <see cref="Remind"/> 50 ms
    /// later, as Norwii Presenter does: whatever an app left it at, it's set to
    /// what this one wants.</summary>
    public void Attached(string productName)
    {
        ProductName = string.IsNullOrEmpty(productName) ? "Norwii" : productName;
        IsConnected = true;
        ConnectionChanged?.Invoke();
    }

    public void Removed()
    {
        if (!IsConnected) return;
        IsConnected = false;
        RemoteAnswered = false;
        ConnectionChanged?.Invoke();
    }

    public void Received(ReadOnlySpan<byte> report)
    {
        if (DongleProtocol.Parse(report) is not { } e) return;
        if (e is DongleEvent.AppFlag(var flag)) RemoteAnswered = flag == DongleProtocol.AppFlag(Mode);
        // It missed being told while asleep: tell it when it shows up, unless it already answered.
        if (e is DongleEvent.RemoteStatus) Remind(now: !RemoteAnswered);
        Event?.Invoke(e);
    }

    /// <summary>Tells the dongle again, at most every few seconds unless <paramref name="now"/>.</summary>
    public void Remind(bool now = false)
    {
        if (now || clock() - _lastTold > 3) Tell();
    }

    /// <summary>Tells the dongle the app is gone, so the remote isn't left reporting to no one.</summary>
    public void Stop()
    {
        if (IsConnected) send(DongleProtocol.AppCommand(DongleMode.None));
    }

    private void Tell()
    {
        if (!IsConnected) return;
        _lastTold = clock();
        RemoteAnswered = false;
        send(DongleProtocol.AppCommand(Mode));
    }
}

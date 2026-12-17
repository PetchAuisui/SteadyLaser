namespace SteadyLaser.Core;

/// <summary>What the Norwii dongle reports on its vendor interface.</summary>
public abstract record DongleEvent
{
    private DongleEvent() { }

    /// <summary><c>03 31 00 08</c>: the Pointer key is being held (the remote
    /// decides it's a hold, not a tap, a moment after it goes down).</summary>
    public sealed record PointerDown : DongleEvent;

    /// <summary><c>03 31 00 00 00 00</c>: the key that was down came back up.</summary>
    public sealed record PointerUp : DongleEvent;

    /// <summary><c>03 31 00 00 00 01</c>: Pointer pressed and let go quickly,
    /// followed by a <see cref="PointerUp"/>.</summary>
    public sealed record PointerTap : DongleEvent;

    /// <summary><c>03 31 00 01</c>: Pointer double clicked.</summary>
    public sealed record PointerDoubleClick : DongleEvent;

    /// <summary><c>03 61 …</c>: how far the remote turned since the last
    /// report, in counts, y down. Sent about 100 times a second while Pointer
    /// is held; the remote doesn't move the cursor itself then.</summary>
    public sealed record Motion(int Dx, int Dy) : DongleEvent;

    /// <summary><c>03 51 4B 52 03 MM</c>: the remote took the "is there an
    /// app" flag MM. It's the remote that answers: asleep, it doesn't.</summary>
    public sealed record AppFlag(byte Flag) : DongleEvent;

    /// <summary><c>03 41 00 SS</c>: the remote connected, woke or went away
    /// (Norwii Presenter's "transmitter status"; not seen from the N95s yet).</summary>
    public sealed record RemoteStatus(byte Status) : DongleEvent;

    /// <summary>Anything else (replies to queries, other keys), as hex.</summary>
    public sealed record Other(string Report) : DongleEvent;
}

/// <summary>What the dongle is told about the app, which decides what the
/// remote's Pointer key does.</summary>
public enum DongleMode
{
    /// <summary>No app: Pointer sends Ctrl+L / Ctrl+A and the remote moves the
    /// cursor, or, after the remote's own double click, fires its physical laser.</summary>
    None,

    /// <summary>Pointer comes to the app as its own press, motion and release,
    /// and the remote leaves the cursor alone.</summary>
    Pointer,

    /// <summary>The remote fires its own physical laser while Pointer is held.
    /// A double click still comes to the app, to switch back.</summary>
    PhysicalLaser,
}

/// <summary>The Norwii vendor HID protocol, as Norwii Presenter speaks it (read
/// from its binary, then checked on a real N95s and its "BLE Presenter Dongle",
/// 3243:0382). Reports are 8 bytes, byte 0 the report ID: 0x03 in, 0x81 out.</summary>
public static class DongleProtocol
{
    public const int VendorId = 0x3243;
    /// <summary>The dongle's third HID interface, next to its keyboard and mouse.</summary>
    public const int UsagePage = 0xFF00;
    public const int ReportLength = 8;

    /// <summary>An output report: <paramref name="payload"/> padded to 7 bytes,
    /// then the low byte of their sum, which the dongle checks.</summary>
    public static byte[] Command(params ReadOnlySpan<byte> payload)
    {
        var r = new byte[ReportLength];
        payload[..Math.Min(payload.Length, ReportLength - 1)].CopyTo(r);
        var sum = 0;
        foreach (var b in r) sum += b;
        r[^1] = (byte)sum;
        return r;
    }

    /// <summary>Tells the dongle what the app wants the Pointer key to do: the
    /// "is there an app" flag Norwii Presenter sends.</summary>
    public static byte[] AppCommand(DongleMode mode) =>
        Command(0x81, 0x4B, 0x52, 0x03, AppFlag(mode), 0x02, 0x00);

    /// <summary>The flag byte of the app command, echoed by the remote's answer.
    /// Bit 0 is "an app is there". Norwii Presenter sends 0x03 for its on-screen
    /// effects, 0x11 for its Physical Laser mode and 0x00 when it quits.</summary>
    public static byte AppFlag(DongleMode mode) => mode switch
    {
        DongleMode.Pointer => 0x03,
        DongleMode.PhysicalLaser => 0x11,
        _ => 0x00,
    };

    public static DongleEvent? Parse(ReadOnlySpan<byte> r)
    {
        if (r.Length < 6 || r[0] != 0x03) return null;
        return (r[1], r[2], r[3]) switch
        {
            (0x31, 0x00, 0x08) => new DongleEvent.PointerDown(),
            (0x31, 0x00, 0x01) => new DongleEvent.PointerDoubleClick(),
            (0x31, 0x00, 0x00) when r[4] == 0 && r[5] == 0 => new DongleEvent.PointerUp(),
            (0x31, 0x00, 0x00) when r[4] == 0 && r[5] == 1 => new DongleEvent.PointerTap(),
            (0x61, _, _) => new DongleEvent.Motion(
                Axis(r[3] | (r[4] & 0x0F) << 8),
                Axis(r[4] >> 4 | r[5] << 4)),
            (0x51, 0x4B, 0x52) when r[4] == 0x03 => new DongleEvent.AppFlag(r[5]),
            (0x41, 0x00, _) => new DongleEvent.RemoteStatus(r[3]),
            _ => new DongleEvent.Other(Hex(r)),
        };
    }

    /// <summary>A 12-bit two's complement axis, shrunk toward zero by one count
    /// the way Norwii Presenter reads it. The remote sends ±1 all the time while
    /// the hand is still; counted, they'd drift the pointer.</summary>
    public static int Axis(int v) => (v & 0x800) != 0 ? v - 0xFFF : Math.Max(v - 1, 0);

    public static string Hex(ReadOnlySpan<byte> bytes)
    {
        var parts = new string[bytes.Length];
        for (var i = 0; i < bytes.Length; i++) parts[i] = bytes[i].ToString("X2");
        return string.Join(' ', parts);
    }
}

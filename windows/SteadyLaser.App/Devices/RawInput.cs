using System.ComponentModel;
using System.Runtime.InteropServices;
using SteadyLaser.Core;

namespace SteadyLaser.App;

/// <summary>
/// Keys and mouse buttons with the device each came from, whichever app is in
/// front. Nothing is kept: whoever listens looks for the laser button and lets
/// the rest go. Other apps still get every key.
/// </summary>
internal sealed class RawInput(nint hwnd) : IDisposable
{
    private const ushort MouseUsage = 2, KeyboardUsage = 6;
    private readonly Dictionary<nint, (string? Path, InputDevice Device)> _devices = [];
    private bool _mouse;

    /// <summary>Device, set 1 scan code (with 0xE000 added for an extended key), down.</summary>
    public event Action<InputDevice, int, bool>? Key;

    /// <summary>Device, button (3 is the middle one, 4 and 5 the side ones), down.</summary>
    public event Action<InputDevice, int, bool>? MouseButton;

    public void Start() => Register(KeyboardUsage, on: true);

    /// <summary>Only while a mouse button can matter: a mouse reports up to
    /// thousands of times a second.</summary>
    public bool WatchesMouse
    {
        get => _mouse;
        set
        {
            if (_mouse == value) return;
            _mouse = value;
            Register(MouseUsage, on: value);
        }
    }

    private void Register(ushort usage, bool on)
    {
        Native.RAWINPUTDEVICE[] device =
            [new() { UsagePage = 1, Usage = usage, Flags = on ? Native.RIDEV_INPUTSINK : Native.RIDEV_REMOVE, Target = on ? hwnd : 0 }];
        if (!Native.RegisterRawInputDevices(device, 1, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>()))
            Log.Write($"raw input registration failed: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
    }

    /// <summary>For WM_INPUT.</summary>
    public void Input(nint handle)
    {
        const int header = 24;   // RAWINPUTHEADER on 64-bit Windows
        uint size = 0;
        Native.GetRawInputData(handle, Native.RID_INPUT, null, ref size, header);
        if (size < header) return;
        var data = new byte[size];
        if (Native.GetRawInputData(handle, Native.RID_INPUT, data, ref size, header) != size) return;

        var from = (nint)BitConverter.ToInt64(data, 8);
        if (from == 0) return;   // typed by another program
        const uint keyboard = 1;
        if (BitConverter.ToUInt32(data, 0) == keyboard) KeyboardInput(from, data.AsSpan(header));
        else MouseInput(from, data.AsSpan(header));
    }

    /// <param name="data">RAWKEYBOARD: MakeCode, Flags, Reserved, VKey, …</param>
    private void KeyboardInput(nint from, ReadOnlySpan<byte> data)
    {
        const int up = 1, extended = 2;
        int scanCode = BitConverter.ToUInt16(data), flags = BitConverter.ToUInt16(data[2..]), vk = BitConverter.ToUInt16(data[6..]);
        if (vk == 0xFF || scanCode is 0 or 0xFF) return;   // part of another key's sequence, or too many keys at once
        Key?.Invoke(Device(from), scanCode | ((flags & extended) != 0 ? 0xE000 : 0), (flags & up) == 0);
    }

    /// <param name="data">RAWMOUSE: usFlags, padding, usButtonFlags, usButtonData, …</param>
    private void MouseInput(nint from, ReadOnlySpan<byte> data)
    {
        const int anyOfThese = 0x3F0;
        var flags = BitConverter.ToUInt16(data[4..]);
        if ((flags & anyOfThese) == 0) return;
        foreach (var (button, down, up) in new[] { (3, 0x10, 0x20), (4, 0x40, 0x80), (5, 0x100, 0x200) })
        {
            if ((flags & down) != 0) MouseButton?.Invoke(Device(from), button, true);
            if ((flags & up) != 0) MouseButton?.Invoke(Device(from), button, false);
        }
    }

    private InputDevice Device(nint handle)
    {
        if (_devices.TryGetValue(handle, out var known)) return known.Device;
        var path = PathOf(handle);
        var device = path is not null && HidCollection.Read(path) is { } c
            ? new InputDevice(c.Vendor, c.Product, c.Name) : new InputDevice(0, 0, "");
        _devices[handle] = (path, device);
        return device;
    }

    /// <summary>Null for one that's gone.</summary>
    private static string? PathOf(nint handle)
    {
        uint length = 0;
        Native.GetRawInputDeviceInfoW(handle, Native.RIDI_DEVICENAME, null, ref length);
        if (length == 0) return null;
        var path = new char[length];
        return Native.GetRawInputDeviceInfoW(handle, Native.RIDI_DEVICENAME, path, ref length) == uint.MaxValue
            ? null : new string(path).TrimEnd('\0');
    }

    /// <summary>Devices came or went, and a handle may be another one's now.
    /// Returns those that went.</summary>
    public IReadOnlyCollection<InputDevice> ForgetDevices()
    {
        var gone = _devices.Where(d => PathOf(d.Key) != d.Value.Path).Select(d => d.Value.Device).ToList();
        _devices.Clear();
        return gone;
    }

    /// <summary>The key's name on the keyboard layout in use.</summary>
    public static string NameOf(int scanCode)
    {
        var name = new char[64];
        var extended = (scanCode & 0xE000) == 0xE000;
        var n = Native.GetKeyNameTextW((scanCode & 0xFF) << 16 | (extended ? 1 << 24 : 0), name, name.Length);
        return n > 0 ? new string(name, 0, n) : $"ปุ่ม {scanCode:X}";
    }

    public void Dispose()
    {
        WatchesMouse = false;
        Register(KeyboardUsage, on: false);
    }
}
